"""用一份真实实机记录的临时副本逐项检验拒绝条件。保留原件不变。"""
from copy import deepcopy
from pathlib import Path
import hashlib
import json
import shutil
import tempfile

from PIL import Image

from windows_duel import arguments, verify


def main():
    args = arguments()
    verify(args)
    with tempfile.TemporaryDirectory() as tmp:
        # 与正式核验使用同一个入口，禁止用一份本已失败的报告冒充各项反例。
        duplicate = Path(tmp) / 'run'
        shutil.copytree(args.directory, duplicate)
        args.directory = duplicate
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
            ('重开后无采矿收入', lambda x: x['Matches'][1]['Seats'][0].update(Mined=0)),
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
