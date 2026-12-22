"""离线核对指定规模的 Windows 普通对局和同进程再战。需 Python 3.10 以上和 Pillow。"""
import argparse
from collections import defaultdict, deque
import csv
import hashlib
from itertools import groupby, zip_longest
import json
import math
from pathlib import Path, PureWindowsPath
import re
import struct
import sys
import xml.etree.ElementTree as ET

from PIL import Image


# 按甲队、乙队各自的席位顺序列出原图出生格。坐标指纹还包括按原顺序排列的矿点。
MAPS = {
    1: ('CanisFjord', 'Canis Fjord', 821674728, [(13, 27), (70, 32)]),
    2: ('IsisCaldera', 'Isis Caldera', 1536496721, [(14, 57), (14, 19), (89, 57), (89, 19)]),
    3: ('CrossfireCanal', 'Crossfire Canal', 1388308792,
        [(15, 73), (28, 42), (15, 16), (108, 16), (95, 47), (108, 73)]),
    4: ('SetonsIsthmus', "Seton's Isthmus", 3782265787,
        [(29, 68), (45, 48), (21, 44), (27, 23), (114, 35), (98, 55), (122, 59), (116, 80)]),
}
SUPPORT_VERSION = 8


def baseline_revision(version):
    return 'atlas-baseline-v1' + (f'-allies-v{version}' if version else '')


def is_baseline(match):
    return match['Revision'] == baseline_revision(match.get('SupportVersion', 0))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def check_match(match, seed, scale=1, support_version=SUPPORT_VERSION):
    preset, _, fingerprint, anchors = MAPS[scale]
    version = support_version if scale > 1 else 0
    if support_version < 8:
        revision = f'encounters-allies-v{version}' if scale > 1 else 'encounters-core-v3'
    else:
        revision = baseline_revision(version)
    require((match['Seed'], match['Map'], match['Coordinates'], match['Scenario'], match['Opening'],
             match['Revision'], match['TickRate'], match.get('SeatsPerTeam', 1), match.get('SupportVersion', 0)) ==
            (seed, preset, fingerprint, 'Ordinary', 'Encounters', revision, 30, scale, version),
            '开局、种子、地图坐标或规则版本不符。')
    end, winner = match['Tick'], match['Winner']
    require(match['Finished'] is True and 0 < end <= 162000 and winner in (0, 1) and match['Shots'] > 0,
            '未在观察期限内分出正式胜负。')
    seats = match['Seats']
    require(len(seats) == 2 * scale, '双方席位不完整。')
    # 新版每席先创建核心基地，再创建工程兵。升级和要塞专精会改变生命上限。
    baseline = is_baseline(match)
    initial_hp, max_hp = (4400, 28800) if baseline else (2240, 2240)
    for n, (seat, (x, z)) in enumerate(zip(seats, anchors)):
        team, slot = divmod(n, scale)
        require((seat['Index'], seat['Team'], seat['Faction'], seat['Id'], seat['Unit'],
                 seat['X'], seat['Z'], seat['InitialMass'], seat['InitialEnergy']) ==
                (4*team + slot, team, 'Atlas', 2*n+1 if baseline else n+1, 175 if baseline else 101, 4*x+2, 4*z+2, 210, 720),
                '初始席位、指挥核心或资源不符。')
        at = seat['Eliminated']
        income = seat['FirstIncome']
        require(0 <= at <= end and 0 <= income <= (at or end) and
                all(math.isfinite(seat[k]) and seat[k] >= 0 for k in ('Mined', 'Built', 'Killed', 'Damage', 'Lost'))
                and (income > 0) == (seat['Mined'] > 0), '采矿、出兵或战损记录不符。')
        if scale == 1:
            require(0 < income <= 1800 and seat['Built'] > 0, '单挑开局采矿或生产记录不符。')
        else:
            require(0 <= seat['OpeningHit'] <= min(at or end, 1800), '首分钟的受损记录时间不符。')
        for tick, total in (('FirstLoss', 'Lost'), ('FirstDamage', 'Damage')):
            require(0 <= seat[tick] <= end and (seat[tick] > 0) == (seat[total] > 0),
                    f"S{seat['Index']+1} 的首次交战与累计账目不符。")
        core = seat['Health']
        require(len(core) >= 2 and core[0] == {'Tick': 0, 'Health': initial_hp} and core[-1]['Tick'] == end and
                all(a['Tick'] < b['Tick'] and 0 <= b['Health'] <= max_hp for a, b in zip(core, core[1:])),
                '指挥核心变化记录缺失或乱序。')
        zero = [row['Tick'] for row in core if row['Health'] == 0]
        require(seat['LiveCores'] == int(not at) and zero == ([] if not at else [at] if at == end else [at, end])
                and (not at or (seat['FirstLoss'] and seat['FirstLoss'] <= at))
                and seat.get('WreckTick', at if scale == 1 else None) == at, '核心归零、残骸与本席出局时刻不符。')
    for team in (0, 1):
        own = [s for s in seats if s['Team'] == team]
        losses = sum(s['Lost'] for s in seats if s['Team'] != team)
        require(losses > 0 and sum(s['Killed'] for s in own) <= losses and any(s['FirstDamage'] for s in own),
                '队伍缺少交战记录或击杀数超过对方损失。')
        require(any(s['LiveCores'] for s in own) == (team == winner) and
                (team == winner or max(s['Eliminated'] for s in own) == end),
                '胜方存活核心或败方最后一席出局与正式判胜时刻不符。')


def check_assaults(match):
    """只做赛后核对。集火命令不保证开火，开火也不保证命中。"""
    seats = match['Seats']
    end = match['Tick']
    teams = {s['Id']: s['Team'] for s in seats}
    order_ids = set()
    fires = 0
    for seat in seats:
        label = f"S{seat['Index'] + 1}"
        require(all(0 <= seat[key] <= end for key in ('MassStallTicks', 'EnergyStallTicks')),
                f'{label} 的资源受限时长不符。')
        delivered = 0
        for order in seat['FactoryOrders']:
            status = order['Status']
            start, finish = order['Start'], order['End']
            require(order['Id'] > 0 and order['Id'] not in order_ids and order['Factory'] > 0 and
                    0 < start <= end and 0 <= order['BlockedTicks'] <= (finish or end) - start + 1 and
                    ((status in ('Active', 'Paused') and finish == 0) or
                     (status in ('Complete', 'Canceled') and start <= finish <= end)) and
                    ((order['Product'] == 0 and order['Upgrade'] in ('T2', 'T3', 'Experimental')) or
                     (order['Product'] > 0 and not order['Upgrade'])) and
                    all(math.isfinite(order[k]) and order[k] >= 0 for k in ('Mass', 'Energy')),
                    f"{label} 的订单 {order['Id']} 状态、时刻或投入异常。")
            order_ids.add(order['Id'])
            if status == 'Complete' and order['Product'] == 122:
                delivered += 1
        require(delivered == seat['ExperimentalBuilt'], f'{label} 的巨像交付数与战报不符。')
        for row in seat['CoreAttacks']:
            first, last, count = row['FirstFire'], row['LastFire'], row['Fires']
            require(row['Actor'] > 0 and row['Unit'] > 0 and 0 < row['FirstOrder'] <= end and
                    ((count == 0 and first == last == row['FirstTarget'] == 0) or
                     (0 < count <= last - first + 1 and row['FirstOrder'] <= first <= last <= end and
                      teams.get(row['FirstTarget']) == 1 - seat['Team'])),
                    f"{label} 的实例 {row['Actor']} 集火时序或目标不符。")
            fires += count
        if is_baseline(match):
            require(not seat['AssistanceEvents'], f'{label} 出现旧版跨席支援事件。')
        for reply in seat['AssistanceEvents']:
            require(0 < reply['Tick'] <= end and reply['Request'] > 0 and
                    reply['Phase'] in ('Requested', 'Accepted', 'OnSite', 'Arrived', 'Withdrawn') and
                    (reply['Phase'] != 'Accepted' or reply['Actor'] > 0 and reply['Retained'] > 0),
                    f'{label} 的支援请求或实际留守人数不符。')
    require(fires <= match['Shots'], '集火时的开火数超过对局总发射数。')


def check_victory(frame, match):
    scale = match.get('SeatsPerTeam', 1)
    winner = ('ALPHA', 'BRAVO')[match['Winner']]
    expect = f"TEAM {winner} VICTORY · {frame['Clock']}"
    require(frame['Title'] == expect and frame['Tick'] == frame['HudTick'] == match['Tick'] and
            frame['Settings'] == f"{scale}v{scale} · {MAPS[scale][1]} · SEED {match['Seed']} · ASSASSINATION",
            '结算页的胜者、用时或原设置与实际对局不一致。')
    for team, name in enumerate(('Alpha', 'Bravo')):
        own = [s for s in match['Seats'] if s['Team'] == team]
        names = ' '.join(f"S{s['Index'] + 1}" for s in own) + (' ATLAS' if scale == 1 else '')
        totals = {key: sum(s[key] for s in own) for key in ('Damage', 'LiveCores', 'Killed', 'Lost')}
        damage = f"{totals['Damage']:,.2f}".rstrip('0').rstrip('.')
        expected = (f"{name.upper()} {names} CORES {totals['LiveCores']} · "
                    f"KILLS {totals['Killed']} · LOST {totals['Lost']} · DAMAGE {damage}")
        require(' '.join(frame[name].split()) == expected, f'{name} 结算行与本队账目不一致。')


def check_frames(directory, report, log):
    size = (report['Width'], report['Height'])
    require(size == (1920, 1080), '原生窗口尺寸不符。')
    seen = set()
    for f in report['Events']:
        name = f['Name']
        if not name.endswith('.png'):
            continue
        require(re.fullmatch(r'[12]-[a-z]+\.png', name), '截图名称不合法。')
        require(f['CameraFrame'] == f['Frame'], f'{name} 没有同帧主摄像机绘制记录。')
        seconds = f['HudTick'] // 30
        require(0 <= f['HudTick'] <= f['Tick'] and f['Clock'] == f"{seconds // 60:02d}:{seconds % 60:02d}",
                f'{name} 的界面采样或时钟不符。')
        path = directory / 'evidence' / name
        digest = hashlib.sha256(path.read_bytes()).hexdigest().upper()
        require(digest == f['Sha256'] and digest not in seen, f'{name} 与原图不符或重复。')
        seen.add(digest)
        with Image.open(path) as image:
            require(image.format == 'PNG' and image.size == size, f'{name} 格式或尺寸有误。')
            image.verify()
        with Image.open(path) as image:
            image.load()
            # 隐藏窗口下界面曾照常刷新，但相机没绘制地形，整张图的颜色仍然很丰富。
            samples = [image.getpixel((x, y))[:3] for x in range(480, 1440, 16) for y in range(270, 810, 16)]
            require(sum(max(p) > 10 for p in samples) > len(samples) * .8 and len(set(samples)) >= 12,
                    f'{name} 的战场中央为空或缺少地形。')
            header = [image.getpixel((x, y))[:3] for x in range(506, 1354, 4) for y in range(14, 61, 3)]
            require(sum(max(p) < 80 for p in header) > len(header) * .7 and
                    sum(min(p) > 180 for p in header) > 20, f'{name} 的观战顶栏缺少底色或文字。')
        tag = (f"Atlas duel {report['Build']} {report['Matches'][0]['Seed']} {f['Match']} tick={f['Tick']} {name} "
               f"hudTick={f['HudTick']} clock={f['Clock']}")
        require(tag in log, f'播放器日志里没有对应原图记录。{name}')


def check_controls(report):
    first, again = report['Matches']
    require(first['Match'] != again['Match'] and first['Match'] and again['Match'], '重开没有切换到新对局。')
    require({k: v for k, v in first.items() if k != 'Match'} ==
            {k: v for k, v in again.items() if k != 'Match'}, '两局的配置、实际战果或核心变化不同。')
    require(0 <= report['DraftSeed'] <= 4294967295 and report['DraftSeed'] != first['Seed'],
            '缺少更改种子后取消的证据。')
    events = report['Events']
    require(all(a['Frame'] <= b['Frame'] for a, b in zip(events, events[1:])), '画面帧顺序不符。')
    split = next((i for i, event in enumerate(events) if event['Name'] == 'restart'), -1)
    require(split > 0 and events[split-1]['Name'] == 'victory-rematch-btn' and
            events[split-1]['Frame'] == events[split]['Frame'], '未通过结算页按钮重新开局。')
    expected = [
        '1-opening.png pause-btn 1-paused.png pause-btn speed-4-btn intel-alpha-btn view-tactical-btn '
        '1-mining.png intel-bravo-btn view-near-btn 1-bravo.png view-map-btn intel-all-btn '
        '1-battle.png view-tactical-btn 1-core.png intel-bravo-btn 1-victory.png pause-btn '
        'victory-config-btn seed-random-btn 1-draft.png modal-close-btn victory-rematch-btn',
        'restart 2-opening.png 2-mining.png intel-all-btn 2-battle.png view-tactical-btn 2-core.png '
        'intel-bravo-btn 2-victory.png']
    for i, (game, steps) in enumerate(zip((first, again), (events[:split], events[split:])), 1):
        require([e['Name'] for e in steps] == expected[i-1].split(), f'第 {i} 局操作或原图不完整。')
        require(all(e['Match'] == game['Match'] and 0 <= e['Tick'] <= game['Tick'] for e in steps)
                and all(a['Tick'] <= b['Tick'] for a, b in zip(steps, steps[1:])), '操作归属或时序错误。')
        for e in steps:
            if e['Name'].endswith('-btn'):
                require(0 < e['X'] < report['Width'] and 0 < e['Y'] < report['Height'], '缺少按钮拾取位置。')
        labels = {e['Name']: e for e in steps}
        opening = labels[f'{i}-opening.png']
        mining = labels[f'{i}-mining.png']
        battle = labels[f'{i}-battle.png']
        losses = [min(s['FirstLoss'] for s in game['Seats'] if s['Team'] == team and s['FirstLoss'])
                  for team in (0, 1)]
        incomes = [s['FirstIncome'] for s in game['Seats'] if s['FirstIncome']]
        require(incomes and 0 <= opening['Tick'] < min(incomes) and
                min(incomes) <= mining['Tick'] < battle['Tick'] and
                (mining['Tick'] >= 1800 or all(0 < s['FirstIncome'] <= mining['Tick'] for s in game['Seats'])) and
                max(losses) <= battle['Tick'] < game['Tick'],
                '开局、采矿和战损画面与实际时序不符。')
        require(mining['Speed'] == 4 and not mining['Paused'] and battle['View'] == 'FullMap' and
                battle['Team'] == -1 and labels[f'{i}-core.png']['View'] == 'Tactical', '倍速、全图或战术镜头不符。')
        core = labels[f'{i}-core.png']
        hit = min(seat['Health'][1]['Tick'] for seat in game['Seats'])
        if 'FocusSeat' in core or game.get('SeatsPerTeam', 1) > 1:
            require(any(s['Index'] == core['FocusSeat'] and s['Health'][1]['Tick'] <= core['Tick']
                        and (not s['Eliminated'] or core['Tick'] < s['Eliminated'])
                        for s in game['Seats']), '核心受击画面没有对准已受损席位。')
        require(hit <= core['Tick'] < game['Tick'] and core['Team'] == -1 and
                labels[f'{i}-victory.png']['Team'] == 1, '核心受击画面的时间或视角不符。')
        check_victory(labels[f'{i}-victory.png'], game)
    pause, still, resume = events[1:4]
    require(pause['Paused'] and still['Paused'] and not resume['Paused'] and
            pause['Tick'] == still['Tick'] == resume['Tick'] < events[4]['Tick'] and
            pause['Frame'] < still['Frame'] and resume['Speed'] == 1, '暂停或常速恢复未生效。')
    require(events[7]['View'] == 'Tactical' and events[7]['Team'] == 0 and
            events[10]['View'] == 'Near' and events[10]['Team'] == 1 and events[split-2]['Paused'],
            '未切换队伍、近景或未从暂停中重新开局。')
    restart = events[split]
    require(restart['Tick'] == 0 and not restart['Paused'] and restart['Team'] == 1 and
            restart['Speed'] == 4 and restart['View'] == 'FullMap', '重开时没有恢复原设置或清空旧时间。')


def records(directory, key):
    with (directory / f'{key}.csv').open(encoding='utf-8-sig', newline='') as stream:
        for row in csv.DictReader(stream):
            if None in row or None in row.values():
                raise ValueError(f'{key}.csv 的列数有误。')
            yield row


def digest(path):
    sha = hashlib.sha256()
    with path.open('rb') as source:
        for block in iter(lambda: source.read(1024 * 1024), b''):
            sha.update(block)
    return sha.hexdigest().upper()


def check_core_hits(directory, match, units):
    seats = {str(seat['Id']): seat for seat in match['Seats']}
    changes = {}
    for core, seat in seats.items():
        unit = units[core]
        require(unit['core'] == 'True' and int(unit['seat']) == seat['Index'] and
                int(unit['unit']) == seat['Unit'] and unit['tick'] == '0', '指挥核心的归属不符。')
        for old, new in zip(seat['Health'], seat['Health'][1:]):
            if old['Health'] != new['Health']:
                changes[core, new['Tick']] = old['Health'] - new['Health']

    # 一发炮弹可能偏离发射目标，也可能在终局时仍在飞行。只从实际受伤记录提取核心命中。
    launches, collisions = {}, []
    for event in records(directory, 'shots'):
        shot, tick = event['shot'], int(event['tick'])
        require(0 < tick <= match['Tick'], f'弹号 {shot} 的记录超出对局时间。')
        if event['kind'] == 'Launch':
            shooter = units[event['id']]
            require(shot == str(len(launches) + 1) and shooter['seat'] == event['seat'] and
                    int(shooter['tick']) <= tick and event['target'] in units,
                    f'弹号 {shot} 的发射记录或射手有误。')
            launches[shot] = event
            continue
        start = launches.get(shot)
        require(start and int(start['tick']) <= tick and
                all(start[k] == event[k] for k in ('seat', 'id', 'x', 'y')), f'弹号 {shot} 与发射记录不符。')
        if event['kind'] == 'Hit' and event['target'] in seats:
            require(float(event['damage']) > 0 and event['destroyed'] in ('True', 'False') and
                    (event['impact'] == 'Body' or (event['splash'] == 'True' and event['impact'] == 'Terrain')) and
                    all(math.isfinite(float(event[k])) for k in ('px', 'py', 'height')),
                    f'弹号 {shot} 的核心碰撞记录无效。')
            collisions.append((start, event))
    require(len(launches) == match['Shots'], '普通对局与实机的发射数不符。')

    hits = list(records(directory, 'coreHits'))
    require(len(hits) == len(collisions) > 0, '核心命中明细和实际碰撞次数不同。')
    damage, destroyed = defaultdict(float), set()
    for h, (launch, hit) in zip(hits, collisions):
        core, tick = hit['target'], int(hit['tick'])
        require((h['shot'], h['seat'], h['shooter'], h['unitId'], h['launchTick'], h['aim'],
                 h['hitTick'], h['core'], h['amount'], h['destroyed']) ==
                (hit['shot'], hit['seat'], hit['id'], units[hit['id']]['unit'], launch['tick'], launch['target'],
                 hit['tick'], core, hit['damage'], hit['destroyed']), f"弹号 {hit['shot']} 的发射、命中或伤害不符。")
        require(core not in destroyed, '已出局的指挥核心再次受伤。')
        damage[core, tick] += float(hit['damage'])
        if hit['destroyed'] == 'True':
            require(tick == seats[core]['Eliminated'] == match['Tick'], '核心被毁与淘汰时间不同。')
            destroyed.add(core)
    require(damage.keys() == changes.keys() and
            all(math.isclose(damage[k], v, abs_tol=1e-4) for k, v in changes.items()),
            '逐刻核心实伤与实机生命变化不符。')
    loser = match['Seats'][1-match['Winner']]
    require(destroyed == {str(loser['Id'])} and
            [(int(r['id']), int(r['seat']), int(r['tick'])) for r in records(directory, 'losses')
             if r['id'] in seats] == [(loser['Id'], loser['Index'], match['Tick'])], '最后一座核心被毁的记录不符。')
    return hits


def check_tactics(directory, match, units, hits):
    # 指令和候选都按刻写出，序号按席位重新开始。只保留本刻的选择与每名成员最近的任务。
    baseline = is_baseline(match)
    orders = groupby(records(directory, 'orders'), lambda row: int(row['tick']))
    options = groupby(records(directory, 'options'), lambda row: int(row['tick']))
    fields = 'task reason route wave observed mask history ix iy vx vy unit hp height'.split()
    pending = deque(sorted(hits, key=lambda h: int(h['launchTick'])))
    latest = {}

    def check_launches(before):
        while pending and int(pending[0]['launchTick']) < before:
            hit = pending.popleft()
            task = latest.get((hit['seat'], hit['shooter']))
            require(task and task['tick'] == hit['orderTick'] and
                    all(task[k] == hit[k] for k in ('task', 'reason', 'wave')),
                    f"弹号 {hit['shot']} 的发射任务与当时最近一次决策不符。")

    previous = 0
    for decisions, candidates in zip_longest(orders, options):
        require(decisions and candidates and decisions[0] == candidates[0], '任务和候选的决策刻不同。')
        tick, rows = decisions
        require(previous < tick <= match['Tick'], '战术决策缺失或乱序。')
        check_launches(tick)
        previous = tick
        chosen = {}
        for row in rows:
            actor = row['seat'], row['id']
            unit = units[row['id']]
            require(actor not in chosen and unit['seat'] == row['seat'] and int(unit['tick']) <= tick,
                    f'第 {tick} 刻有重复决策或成员归属不符。')
            old = tuple(row[k] for k in ('old', 'ox', 'oy', 'oldPrecise', 'odx', 'ody'))
            new = tuple(row[k] for k in ('goal', 'gx', 'gy', 'precise', 'dx', 'dy'))
            if baseline:
                old += tuple(row[k] for k in ('oldFocus', 'ofx', 'ofy'))
                new += tuple(row[k] for k in ('focus', 'fx', 'fy'))
            require(row['goal'] == 'True' and row['written'] == str(old != new), f'第 {tick} 刻的实际指令不符。')
            latest[actor] = chosen[actor] = row
        ordinal = defaultdict(int)
        for option in candidates[1]:
            seat = option['seat']
            if option['n'] != str(ordinal[seat]):
                raise ValueError(f'第 {tick} 刻席位 {seat} 的候选序号不连续。')
            ordinal[seat] += 1
            actor = seat, option['id']
            decision = chosen.get(actor)
            if decision and option['n'] == decision['n']:
                require(option['eligible'] == 'True' and all(option[k] == decision[k] for k in fields),
                        f'第 {tick} 刻所选候选动作与决策或目标情报不同。')
                del chosen[actor]
        require(not chosen, f'第 {tick} 刻无法查回实际选择。')
    check_launches(match['Tick'] + 1)


def compare_reference(directory, match, commit):
    root = directory.parent.parent
    if (root / 'run.json').is_file():
        run = read(root / 'run.json')
        require(run['commit'] == commit and not run['changes'] and run['passed'], '普通和固定批量验收版本不符。')
    else:
        require((root / 'commit.txt').read_text(encoding='utf-8-sig').strip() == commit, '普通对局提交不符。')
    seed, tick = match['Seed'], match['Tick']
    name = f'RtsDemo.Tests.AtlasDuelTests.BothEntriesAgreeThroughElimination({seed})'
    outputs = [test.findtext('output', '').splitlines()
               for xml in root.glob('*.xml') for test in ET.parse(xml).iter('test-case')
               if test.get('result') == 'Passed' and test.get('fullname') == name]
    replay = f'duelReplay,{seed},0,{tick},{tick+1}'
    require(any(replay in output for output in outputs), '缺少通过的普通观战与固定批量逐刻对照。')
    config, summary, ledger, cores = (list(records(directory, key))
                                     for key in ('config', 'summary', 'playerLedger', 'cores'))
    require(all([row['seat'] for row in table] == ['0', '4'] for table in (config, summary, ledger)),
            '普通对局缺少双方席位。')
    for seat, cfg, stats, totals in zip(match['Seats'], config, summary, ledger):
        require(cfg['map'] == match['Map'] and cfg['seed'] == str(match['Seed']) and
                cfg['opening'] == match['Opening'] and cfg['scenario'] == match['Scenario'] and
                cfg['revision'] == match['Revision'] and cfg['faction'] == seat['Faction'] and
                cfg['team'] == str(seat['Team']) and cfg['tickRate'] == '30' and cfg['limit'] in ('162000', '216000'),
                '实机与普通对局的开局设置不一致。')
        require(all(stats[key] == cfg[key] for key in ('map', 'seed', 'opening', 'revision', 'team', 'faction'))
                and stats['finished'] == 'True' and int(stats['winner']) == match['Winner'] and
                int(stats['end']) == match['Tick'] and int(totals['shots']) == match['Shots'] and
                all(int(stats[key]) == seat[key[0].upper()+key[1:]]
                    for key in ('firstIncome', 'firstDamage', 'firstLoss', 'eliminated')),
                '实机与普通对局的关键事件不同。')
        require(all(math.isclose(float(totals[key]), seat[key.capitalize()], rel_tol=1e-12)
                    for key in ('built', 'killed', 'lost', 'damage', 'mined')), '实机与普通对局的战果不同。')
        history = [{'Tick': int(c['tick']), 'Health': float(c['hp'])} for c in cores
                   if c['seat'] == cfg['seat'] and int(c['id']) == seat['Id']]
        require(history == seat['Health'], '实机与普通对局的逐次核心损伤不同。')
    units = {r['id']: r for r in records(directory, 'units')}
    hits = check_core_hits(directory, match, units)
    check_tactics(directory, match, units, hits)
    # 对照这一场测试留下的原始摘要，未选中的候选和没有造成伤害的弹道也必须完整。
    expected = {replay}
    for key in ('units', 'shots', 'losses', 'cores', 'coreHits', 'orders', 'options'):
        checksum = digest(directory / f'{key}.csv')
        expected.add(f'duelFile,{seed},{key},{checksum}')
    require(any(expected.issubset(output) for output in outputs), '战斗记录与本场逐刻对照的原表摘要不同。')


def compare_allied_reference(directory, match, commit):
    """只读同一提交的多人复盘。拒绝诊断短局、部分采样和事后拼接的胜负。"""
    from ai_checks import ALLIES, ALLIED_LIMIT, allied_result, allied_digests, allied_seats, read_report

    root = directory.parent
    run = read(root / 'run.json')
    require(run['profile'] == 'allies' and run['commit'] == commit and not run['changes'] and run['passed'] is True
            and len(run['stages']) == 1 and run['stages'][0]['exit'] == 0, '多人对照的版本或运行结果不符。')
    require(not any((directory / file).exists() for file in ('error.txt', 'firstDifference.csv')),
            '多人对照留有异常或逐刻差异。')
    scale, seed, tick = match['SeatsPerTeam'], match['Seed'], match['Tick']
    plan = dict(map=match['Map'], scale=scale, seed=seed, limit=ALLIED_LIMIT)
    result = allied_result(directory, plan)
    require(result['status'] == 'official' and result['version'] == match['SupportVersion']
            and result['tick'] == tick and result['winner'] == match['Winner']
            and run['allies'] == {**plan, **result}, '多人复盘的地图、策略、种子、正式终局或逐刻比较数量不符。')
    xml = root / 'allies.xml'
    read_report(xml, ALLIES)
    output = ET.parse(xml).find('.//test-case').findtext('output', '').splitlines()
    require(f"allies,{match['Map']},{seed},{scale},Encounters,{result['version']},{ALLIED_LIMIT}" in output and
            f"alliedReplay,{match['Map']},{seed},0,{tick},{tick+1},official,{match['Winner']}" in output,
            '缺少同一场多人对照的开局和终局记录。')
    allied_digests(directory, tick)
    allied_seats(directory, plan, result)
    batch = read(directory / 'batch.json')['Records'][0]
    require(batch['MapId'] == MAPS[scale][1] and batch['Scenario'] == 'Ordinary' and batch['AtlasOpening'] == 6,
            '固定批量记录使用了其他地图、场景或开局策略。')
    by_seat = {s['SeatIndex']: s for s in batch['Seats']}
    summary = {int(r['seat']): r for r in records(directory, 'summary')}
    history = defaultdict(list)
    for row in records(directory, 'cores'):
        index = int(row['seat'])
        require(index in by_seat and int(row['team']) == by_seat[index]['TeamIndex'],
                '核心变化中存在无效席位。')
        history[index].append((int(row['tick']), int(row['id']), float(row['hp']), int(row['eliminated'])))
    for seat in match['Seats']:
        index = seat['Index']
        end, totals = summary[index], by_seat[index]
        first_hit = int(end['firstHit'])
        require(all(int(end[key]) == seat[key[0].upper() + key[1:]]
                    for key in ('firstIncome', 'firstDamage', 'firstLoss', 'eliminated'))
                and seat['OpeningHit'] == (first_hit if first_hit <= 1800 else 0)
                and math.isclose(float(end['mined']), seat['Mined'], rel_tol=1e-12)
                and (totals['SpawnAnchorX'], totals['SpawnAnchorZ']) == (seat['X']//4, seat['Z']//4)
                and totals['UnitsKilled'] == seat['Killed'] and totals['UnitsLost'] == seat['Lost']
                and totals['UnitsBuilt'] == seat['Built']
                and math.isclose(totals['TotalDamageDealt'], seat['Damage'], rel_tol=1e-12),
                f'S{index+1} 的出生点、战损、生产或采矿与实机不同。')
        # 编辑器在席位出局时停记这座核心，独立包还会在整局终点补一行零值。
        last = seat['Eliminated'] or tick
        samples = [p for p in seat['Health'] if p['Tick'] <= last]
        require(len(samples) == len(history[index]) and all(
            t == sample['Tick'] and unit == seat['Id'] and eliminated == (seat['Eliminated'] if t == last else 0)
            and struct.pack('<f', hp) == struct.pack('<f', sample['Health'])
            for (t, unit, hp, eliminated), sample in zip(history[index], samples)),
            f'S{index+1} 的逐次核心生命变化与实机不同。')
    # 同一刻先记弹体再记光束，弹号允许交错，但每个弹号只应有一次发射。
    launched = set()
    for row in records(directory, 'shots'):
        if row['kind'] not in ('Launch', 'Beam'):
            continue
        shot = int(row['shot'])
        require(1 <= shot <= match['Shots'] and shot not in launched, '发射记录含越界或重复弹号。')
        launched.add(shot)
    require(len(launched) == match['Shots'], '实机与普通入口的发射数量不符。')


def verify(args):
    folder = args.directory
    scale = args.scale
    request = read(folder / 'request.json')
    result = read(folder / 'result.json')
    report = read(folder / 'evidence/report.json')
    log = (folder / 'player.log').read_text(encoding='utf-8-sig')
    require(result['Exit'] == 0 and result['ProcessId'] == report['ProcessId'] > 0 and
            report['Status'] == 'Completed' and not report['Error'], '进程未正常完成或记录来自不同进程。')
    require(report['Platform'] == 'WindowsPlayer' and not report['Development'] and report['Graphics'] != 'Null'
            and re.fullmatch('[0-9a-f]{32}', report['Build']) and report['UnityVersion'] == '6000.7.0f1',
            '不是要求的非开发版 Windows 实机。')
    require(request['Commit'] == report['Commit'] == args.commit and re.fullmatch('[0-9a-f]{40}', args.commit)
            and request['Seed'] == args.seed and request.get('Scale', 1) == scale, '提交、规模或种子不符。')
    command = request['Arguments']
    expected_args = ['-screen-fullscreen', '0', '-screen-width', '1920', '-screen-height', '1080',
                     '-atlasDuel', str(args.seed)]
    if scale > 1:
        expected_args += ['-atlasSeatsPerTeam', str(scale)]
    require(command[:-3] == expected_args + ['-atlasDuelEvidence'] and command[-2] == '-logFile'
            and PureWindowsPath(command[-3]).name == 'evidence' and PureWindowsPath(command[-1]).name == 'player.log'
            and PureWindowsPath(command[-3]).parent == PureWindowsPath(command[-1]).parent, '启动命令不符。')
    require('Initialize engine version: ' + report['UnityVersion'] in log and
            'Atlas duel camera + panel 1920x1080' in log and not re.search(r'\w+Exception:', log),
            '缺少实机初始化记录或运行时出现异常。')
    hashes = request['Sha256']
    files = {'RTS_Demo.exe', 'UnityPlayer.dll', 'RtsDemo.AI.dll', 'RtsDemo.Map.dll', 'RtsDemo.Units.dll',
             'RtsDemo.Core.dll', 'RtsDemo.Simulation.dll', 'RtsDemo.Presentation.dll'}
    candidate = scale > 1 or bool(request.get('Build'))
    if candidate:
        files = {f'RTS_Demo_Data/Managed/{f}' if f.startswith('RtsDemo.') else f for f in files}
        files.update(f'RTS_Demo_Data/{f}' for f in (
            'Managed/Unity.Entities.dll', 'globalgamemanagers', 'level0', 'revision.txt', 'boot.config',
            'ScriptingAssemblies.json', 'RuntimeInitializeOnLoads.json', 'globalgamemanagers.assets',
            'sharedassets0.assets', 'build-guid.txt'))
    for file in files:
        require(re.fullmatch('[A-F0-9]{64}', hashes[file]), f'缺少 {file} 的构建摘要。')
    require(not candidate or args.build, '候选包记录必须与指定的构建清单一起核对。')
    if args.build:
        build = read(args.build)
        require(build['commit'] == args.commit and build['target'] == 'StandaloneWindows64' and
                build['development'] is False and build['exit'] == 0 and
                build['scene'] == 'Assets/Scenes/Spectator.unity', '构建清单不符。')
        if candidate or 'build' in build:
            require(candidate and request['Build'] == report['Build'] == build['build'] != '0' * 32 and
                    build['sha256'] == hashes == result['Sha256'] and
                    all(re.fullmatch('[A-F0-9]{64}', value) for value in hashes.values()),
                    '构建标识、地图资源或程序集与候选清单不同。')
        else:
            expected = {PureWindowsPath(path).name: checksum for path, checksum in build['sha256'].items()}
            require(all(expected.get(key) == hashes[key] for key in files), '实际运行文件与构建清单不同。')
    require(len(report['Matches']) == 2, '缺少首局或同进程再战。')
    for match in report['Matches']:
        check_match(match, args.seed, scale, getattr(args, 'support_version', SUPPORT_VERSION))
        if getattr(args, 'assaults', False) or any('CoreAttacks' in seat for seat in match['Seats']):
            check_assaults(match)
    check_controls(report)
    check_frames(folder, report, log)
    if args.reference:
        compare = compare_allied_reference if scale > 1 else compare_reference
        compare(args.reference, report['Matches'][0], args.commit)
    return report


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path, help='run-windows-duel.ps1 的输出目录')
    parser.add_argument('--seed', type=int, choices=(17, 73), required=True)
    parser.add_argument('--scale', type=int, choices=tuple(MAPS), default=1, help='每队席位数，默认单挑')
    parser.add_argument('--support-version', type=int, choices=(6, 7, SUPPORT_VERSION), default=SUPPORT_VERSION,
                        help='预期策略版本。仅核对旧候选包时显式指定 6 或 7')
    parser.add_argument('--commit', required=True, help='受测完整提交号')
    parser.add_argument('--build', type=Path, help='同一独立包的 build.json')
    parser.add_argument('--assaults', action='store_true', help='必须含逐席集火、生产与支援记录')
    parser.add_argument('--reference', type=Path, help='同提交的单挑记录目录或多人对照的 records 目录')
    return parser.parse_args()


if __name__ == '__main__':
    options = arguments()
    try:
        data = verify(options)
        game = data['Matches'][0]
        print(f"实机记录通过。{game['Map']}，{game['Revision']}，构建 {data['Build']}，种子 {options.seed}，两局均在第 {game['Tick']:,} 刻由"
              f"{'甲乙'[game['Winner']]}队取胜。")
        if options.scale > 1:
            for seat in game['Seats']:
                if not 0 < seat['FirstIncome'] <= 1800 or not seat['Built']:
                    print(f"S{seat['Index']+1} 需要复核开局。首次采矿 {seat['FirstIncome']}，首分钟受损 "
                          f"{seat['OpeningHit']}，首次损失 {seat['FirstLoss']}，总交付 {seat['Built']}。时间为零表示未记录到。")
        if options.reference:
            print('普通观战与固定批量验收的记录已对照。')
        else:
            print('未提供普通对局记录，仅核对 Windows 实机。')
    except (ValueError, OSError, KeyError, TypeError, IndexError, SyntaxError, csv.Error, OverflowError, ET.ParseError) as error:
        sys.exit(f'核对失败。{error}')
