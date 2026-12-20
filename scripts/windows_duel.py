"""离线核验 Windows 单挑和同进程再战。需 Python 3.10 以上和 Pillow。"""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path, PureWindowsPath
import re
import sys
import xml.etree.ElementTree as ET

from PIL import Image


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def check_match(match, seed):
    require((match['Seed'], match['Map'], match['Coordinates'], match['Scenario'], match['Opening'],
             match['Revision'], match['TickRate']) ==
            (seed, 'CanisFjord', 821674728, 'Ordinary', 'Encounters', 'encounters-core-v2', 30),
            '开局、种子、地图坐标或规则版本不符。')
    end, winner = match['Tick'], match['Winner']
    require(match['Finished'] is True and 0 < end <= 216000 and winner in (0, 1) and match['Shots'] > 0,
            '未在观察期限内分出正式胜负。')
    require(len(match['Seats']) == 2, '双方席位不完整。')
    for team, seat in enumerate(match['Seats']):
        require((seat['Index'], seat['Team'], seat['Faction'], seat['Id'], seat['Unit'],
                 seat['X'], seat['Z'], seat['InitialMass'], seat['InitialEnergy']) ==
                (4*team, team, 'Atlas', team+1, 101, 54+228*team, 110+20*team, 210, 720),
                '初始席位、机动指挥官（101）或资源不符。')
        require(0 < seat['FirstIncome'] <= min(end, 1800) and
                all(0 < seat[key] <= end for key in ('FirstLoss', 'FirstDamage')) and
                all(math.isfinite(seat[key]) and seat[key] > 0 for key in ('Mined', 'Built', 'Damage', 'Lost'))
                and 0 <= seat['Killed'] <= match['Seats'][1-team]['Lost'], '缺少采矿、出兵、交战或战损记录。')
        core = seat['Health']
        require(len(core) >= 2 and core[0] == {'Tick': 0, 'Health': 2240} and core[-1]['Tick'] == end and
                all(a['Tick'] < b['Tick'] and a['Health'] > 0 and math.isfinite(b['Health'])
                    for a, b in zip(core, core[1:])), '指挥核心变化记录缺失或乱序。')
        if team == winner:
            require(seat['LiveCores'] == 1 and seat['Eliminated'] == 0 and core[-1]['Health'] > 0,
                    '胜方没有存活核心。')
        else:
            require(seat['LiveCores'] == 0 and seat['Eliminated'] == end and core[-1]['Health'] == 0,
                    '败方最后一座指挥核心被毁与正式淘汰时间不一致。')


def check_victory(frame, match):
    winner = ('ALPHA', 'BRAVO')[match['Winner']]
    expect = f"TEAM {winner} VICTORY · {frame['Clock']}"
    require(frame['Title'] == expect and frame['Tick'] == frame['HudTick'] == match['Tick'] and
            frame['Settings'] == f"1v1 · Canis Fjord · SEED {match['Seed']} · ASSASSINATION",
            '结算页的胜者、用时或原设置与实际对局不一致。')
    for name, seat in zip(('Alpha', 'Bravo'), match['Seats']):
        damage = f"{seat['Damage']:,.2f}".rstrip('0').rstrip('.')
        expected = (f"{name.upper()} S{seat['Index']+1} ATLAS CORES {seat['LiveCores']} · "
                    f"KILLS {seat['Killed']} · LOST {seat['Lost']} · DAMAGE {damage}")
        require(' '.join(frame[name].split()) == expected, f'{name} 结算行与本席账目不一致。')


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
        require(0 <= opening['Tick'] < min(s['FirstIncome'] for s in game['Seats']) and
                max(s['FirstIncome'] for s in game['Seats']) <= mining['Tick'] < battle['Tick'] and
                max(s['FirstLoss'] for s in game['Seats']) <= battle['Tick'] < game['Tick'],
                '开局、采矿和战损画面与实际时序不符。')
        require(mining['Speed'] == 4 and not mining['Paused'] and battle['View'] == 'FullMap' and
                battle['Team'] == -1 and labels[f'{i}-core.png']['View'] == 'Tactical', '倍速、全图或战术镜头不符。')
        core = labels[f'{i}-core.png']
        hit = min(seat['Health'][1]['Tick'] for seat in game['Seats'])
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


def compare_reference(directory, match, commit):
    def rows(key):
        with (directory / f'{key}.csv').open(encoding='utf-8-sig', newline='') as stream:
            return list(csv.DictReader(stream))

    root = directory.parent.parent
    if (root / 'run.json').is_file():
        run = read(root / 'run.json')
        require(run['commit'] == commit and not run['changes'] and run['passed'], '普通和固定批量验收版本不符。')
    else:
        require((root / 'commit.txt').read_text(encoding='utf-8-sig').strip() == commit, '普通对局提交不符。')
    seed, tick = match['Seed'], match['Tick']
    name = f'RtsDemo.Tests.AtlasDuelTests.BothEntriesAgreeThroughElimination({seed})'
    require(any(test.get('result') == 'Passed' and test.get('fullname') == name and
                f'duelReplay,{seed},0,{tick},{tick+1}' in test.findtext('output', '').splitlines()
                for xml in root.glob('*.xml') for test in ET.parse(xml).iter('test-case')),
            '缺少通过的普通观战与固定批量逐刻对照。')
    config, summary, ledger, cores = map(rows, ('config', 'summary', 'playerLedger', 'cores'))
    require(all([row['seat'] for row in table] == ['0', '4'] for table in (config, summary, ledger)),
            '普通对局缺少双方席位。')
    for seat, cfg, stats, totals in zip(match['Seats'], config, summary, ledger):
        require(cfg['map'] == match['Map'] and cfg['seed'] == str(match['Seed']) and
                cfg['opening'] == match['Opening'] and cfg['scenario'] == match['Scenario'] and
                cfg['revision'] == match['Revision'] and cfg['faction'] == seat['Faction'] and
                cfg['team'] == str(seat['Team']) and cfg['tickRate'] == '30' and cfg['limit'] == '216000',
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
    hits = rows('coreHits')
    require(any(int(h['hitTick']) == match['Tick'] and h['destroyed'] == 'True' and
                int(h['core']) == match['Seats'][1-match['Winner']]['Id'] for h in hits),
            '普通对局缺少终局核心被毁的命中记录。')


def verify(args):
    folder = args.directory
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
            and request['Seed'] == args.seed, '提交或种子不符。')
    command = request['Arguments']
    require(len(command) == 12 and command[:9] == ['-screen-fullscreen', '0', '-screen-width', '1920',
            '-screen-height', '1080', '-atlasDuel', str(args.seed), '-atlasDuelEvidence'] and
            command[10] == '-logFile' and PureWindowsPath(command[9]).name == 'evidence' and
            PureWindowsPath(command[11]).name == 'player.log', '启动命令不符。')
    require('Initialize engine version: ' + report['UnityVersion'] in log and
            'Atlas duel camera + panel 1920x1080' in log and not re.search(r'\w+Exception:', log),
            '缺少实机初始化记录或运行时出现异常。')
    hashes = request['Sha256']
    files = {'RTS_Demo.exe', 'UnityPlayer.dll', 'RtsDemo.AI.dll', 'RtsDemo.Map.dll', 'RtsDemo.Units.dll',
             'RtsDemo.Core.dll', 'RtsDemo.Simulation.dll', 'RtsDemo.Presentation.dll'}
    for file in files:
        require(re.fullmatch('[A-F0-9]{64}', hashes[file]), f'缺少 {file} 的构建摘要。')
    if args.build:
        build = read(args.build)
        require(build['commit'] == args.commit and build['target'] == 'StandaloneWindows64' and
                build['development'] is False and build['exit'] == 0 and
                build['scene'] == 'Assets/Scenes/Spectator.unity', '构建清单不符。')
        expected = {PureWindowsPath(path).name: digest for path, digest in build['sha256'].items()}
        require(all(expected.get(key) == hashes[key] for key in files), '实际运行文件与构建清单不同。')
    require(len(report['Matches']) == 2, '缺少首局或同进程再战。')
    for match in report['Matches']:
        check_match(match, args.seed)
    check_controls(report)
    check_frames(folder, report, log)
    if args.reference:
        compare_reference(args.reference, report['Matches'][0], args.commit)
    return report


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path, help='run-windows-duel.ps1 的输出目录')
    parser.add_argument('--seed', type=int, choices=(17, 73), required=True)
    parser.add_argument('--commit', required=True, help='受测完整提交号')
    parser.add_argument('--build', type=Path, help='同一独立包的 build.json')
    parser.add_argument('--reference', type=Path, help='同提交的 records-duels/duel-<种子> 目录')
    return parser.parse_args()


if __name__ == '__main__':
    options = arguments()
    try:
        data = verify(options)
        game = data['Matches'][0]
        print(f"通过。构建 {data['Build']}，种子 {options.seed}，两局均在第 {game['Tick']:,} 刻由"
              f"{'甲乙'[game['Winner']]}队取胜。")
        if options.reference:
            print('普通观战与固定批量验收的记录已对照。')
        else:
            print('未提供普通对局记录，仅核对 Windows 实机。')
    except (ValueError, OSError, KeyError, TypeError, IndexError, SyntaxError) as error:
        sys.exit(f'核对失败。{error}')
