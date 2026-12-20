"""用一份真实实机记录的临时副本逐项检验拒绝条件。保留原件不变。"""
from contextlib import contextmanager
from copy import deepcopy
import csv
from pathlib import Path
import hashlib
import json
import shutil
import tempfile

from PIL import Image

from windows_duel import arguments, records, verify


def copy_reference(args, tmp):
    source = args.reference
    root = Path(tmp) / 'tests'
    args.reference = root / 'records-duels' / source.name
    args.reference.mkdir(parents=True)
    original = source.parent.parent
    for path in (*original.glob('*.xml'), original / 'commit.txt', original / 'run.json'):
        if path.is_file():
            shutil.copyfile(path, root / path.name)
    for path in source.glob('*.csv'):
        shutil.copyfile(path, args.reference / path.name)
    return source


def damage_reference(folder, original, reject):
    for key in ('orders', 'options', 'shots', 'coreHits', 'units', 'losses', 'cores'):
        path = folder / f'{key}.csv'
        path.unlink()
        reject(f'缺少 {path.name}')
        shutil.copyfile(original / path.name, path)

    # 大表逐行读到要修改的记录，其余原样复制。
    @contextmanager
    def change(key, predicate=lambda r: True, **updates):
        path = folder / f'{key}.csv'
        with (original / path.name).open(encoding='utf-8-sig', newline='') as source, \
                path.open('w', encoding='utf-8', newline='') as target:
            reader = csv.DictReader(source)
            writer = csv.DictWriter(target, reader.fieldnames)
            writer.writeheader()
            for row in reader:
                if predicate(row):
                    if all(row[k] == v for k, v in updates.items()):
                        raise AssertionError(f'{key} 的反例没有改变记录。')
                    row.update(updates)
                    writer.writerow(row)
                    shutil.copyfileobj(source, target)
                    break
                writer.writerow(row)
            else:
                raise AssertionError(f'{key} 中缺少反例所需记录。')
        try:
            yield
        finally:
            shutil.copyfile(original / path.name, path)

    path = folder / 'coreHits.csv'
    lines = path.read_bytes().splitlines(keepends=True)
    assert len(lines) > 2
    path.write_bytes(lines[0] + lines[-1])
    reject('只剩最后一发核心命中')
    shutil.copyfile(original / path.name, path)
    first = next(records(original, 'coreHits'))
    with change('coreHits', amount='1'):
        reject('核心实伤有误')
        with change('shots', lambda r: r['shot'] == first['shot'] and r['kind'] == 'Hit', damage='1'):
            reject('弹道和命中都改成同一伤害但核心生命变化对不上')
    with change('coreHits', lambda r: r['aim'] != r['core'], aim=first['core']):
        reject('偏离目标却记为直接瞄准核心')
    # 同一射手确实领过这个任务，但在发射前已经改派。
    previous = next(r for r in records(original, 'orders') if r['id'] == first['shooter']
                    and int(r['tick']) < int(first['orderTick']))
    with change('coreHits', orderTick=previous['tick'], task=previous['task'],
                reason=previous['reason'], wave=previous['wave']):
        reject('沿用过期的发射任务')
    with change('shots', lambda r: r['shot'] == first['shot'] and r['kind'] == 'Launch', target='0'):
        reject('发射时原目标有误')
    with change('shots', lambda r: r['shot'] == first['shot'] and r['kind'] == 'Hit', damage='1'):
        reject('实际碰撞伤害有误')
    with change('cores', lambda r: r['tick'] != '0', hp='1'):
        reject('第一次核心损伤有误')
    with change('orders', n='-1'):
        reject('选择序号不存在')
    with change('orders', written='False'):
        reject('新指令被记为沿用旧指令')
    with change('options', ix='-1'):
        reject('目标位置被修改')
    with change('options', eligible='False'):
        reject('选择不可用的动作')
    with change('options', lambda r: r['eligible'] == 'False', seconds='12.5'):
        reject('未选中的候选动作被修改')
    with change('losses', lambda r: r['id'] in ('1', '2'), tick='0'):
        reject('核心出局刻有误')


def main():
    args = arguments()
    verify(args)
    with tempfile.TemporaryDirectory() as tmp:
        # 与正式核验使用同一个入口，禁止用一份本已失败的报告冒充各项反例。
        duplicate = Path(tmp) / 'run'
        shutil.copytree(args.directory, duplicate)
        args.directory = duplicate
        source = copy_reference(args, tmp) if args.scale == 1 and args.reference else None
        verify(args)
        evidence = duplicate / 'evidence'
        path = evidence / 'report.json'
        original = json.loads(path.read_text(encoding='utf-8'))
        checked = []

        def reject(name):
            try:
                verify(args)
            except (ValueError, KeyError, OSError) as error:
                checked.append(name)
                print(f'已拒绝{name}。{error}')
            else:
                raise AssertionError(f'错误通过了{name}')

        if source:
            damage_reference(args.reference, source, reject)

        if args.scale > 1:
            for label, change in [
                ('不同构建', lambda x: x.update(Build='0' * 32)),
                ('其他地图', lambda x: x['Matches'][0].update(Map='CanisFjord')),
                ('缺失最后一席', lambda x: x['Matches'][0]['Seats'].pop()),
                ('重开时改变协作版本', lambda x: x['Matches'][1].update(SupportVersion=0)),
                ('重开时最后一席移位', lambda x: x['Matches'][1]['Seats'][-1].update(X=-1)),
                ('出局时无残骸', lambda x: next(s for s in x['Matches'][0]['Seats']
                    if s['Eliminated']).update(WreckTick=0)),
                ('核心受击时选错席位', lambda x: next(e for e in x['Events']
                    if e['Name'] == '1-core.png').update(FocusSeat=-1)),
            ]:
                mutated = deepcopy(original)
                change(mutated)
                path.write_text(json.dumps(mutated), encoding='utf-8')
                reject(label)

        for label, change in [
            ('未决', lambda x: x.update(Status='Unresolved')),
            ('开发版', lambda x: x.update(Development=True)),
            ('进程不同', lambda x: x.update(ProcessId=x['ProcessId'] + 1)),
            ('错误提交', lambda x: x.update(Commit='0' * 40)),
            ('重开时换种子', lambda x: x['Matches'][1].update(Seed=42)),
            ('无正式胜方', lambda x: x['Matches'][0].update(Winner=-1)),
            ('终局仍有两方核心', lambda x: [s.update(LiveCores=1) for s in x['Matches'][0]['Seats']]),
            ('缺少结算按钮事件', lambda x: x.update(Events=[
                e for e in x['Events'] if e['Name'] != 'victory-rematch-btn'])),
            ('两场使用同一对局', lambda x: x['Matches'][1].update(Match=x['Matches'][0]['Match'])),
            ('重开后未推进', lambda x: x['Matches'][1].update(Tick=0)),
            ('重开后采矿总量不同', lambda x: x['Matches'][1]['Seats'][0].update(Mined=-1)),
            ('采矿画面时钟错误', lambda x: next(e for e in x['Events']
                if e['Name'] == '1-mining.png').update(Clock='42:00')),
            ('结算页沿用上一帧', lambda x: next(e for e in x['Events']
                if e['Name'] == '1-victory.png').update(HudTick=x['Matches'][0]['Tick'] - 1)),
            ('没有主相机回调', lambda x: x['Events'][0].update(CameraFrame=-1)),
            ('界面战损与实际不同', lambda x: next(e for e in x['Events']
                if e['Name'] == '1-victory.png').update(Alpha='LOST 0')),
        ]:
            mutated = deepcopy(original)
            change(mutated)
            path.write_text(json.dumps(mutated), encoding='utf-8')
            reject(label)
        path.write_text(json.dumps(original), encoding='utf-8')
        frame = evidence / '1-opening.png'
        frame.unlink()
        reject('缺少截图')

        def update_hash():
            original['Events'][0]['Sha256'] = hashlib.sha256(frame.read_bytes()).hexdigest().upper()
            path.write_text(json.dumps(original), encoding='utf-8')

        frame.write_bytes(b'\x89PNG\r\n\x1a\n')
        update_hash()
        reject('损坏的截图')
        Image.new('RGB', (1920, 1080)).save(frame)
        update_hash()
        reject('摘要匹配但战场全黑')
        path.unlink()
        reject('缺少实机报告')
        print(f'全部 {len(checked)} 项反例均已拒绝。')


if __name__ == '__main__':
    main()
