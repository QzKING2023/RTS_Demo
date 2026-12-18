"""Unpack the three locally produced archives into a clean room and test the relocated files."""
from pathlib import Path, PurePosixPath
import argparse, shutil, subprocess, sys, tempfile, zipfile
from audit import HERE, ROOT, OUT, digest, read

def matches(folder, manifest):
    rows = {}
    for line in manifest.read_text(encoding='utf8').splitlines():
        expected, name = line.split('  ', 1)
        path = (folder / name).resolve()
        assert path.is_relative_to(folder) and name not in rows and digest(path) == expected, name
        rows[name] = expected
    return rows

def unpack(archive, folder):
    folder.mkdir()
    names = set()
    with zipfile.ZipFile(archive) as source:
        for entry in source.infolist():
            name = entry.filename
            p = PurePosixPath(name)
            file = (folder / name).resolve()
            assert p.as_posix() == name and not p.is_absolute() and '..' not in p.parts, name
            assert '\\' not in name and ':' not in name and file.is_relative_to(folder), name
            file.parent.mkdir(parents=True, exist_ok=True)
            with source.open(entry) as raw, file.open('xb') as dest:
                shutil.copyfileobj(raw, dest)
            names.add(name)
    rows = matches(folder, folder / 'SHA256SUMS.txt')
    assert names == set(rows) | {'SHA256SUMS.txt'}
    print(archive.name, len(names), 'entries unpacked and checked', flush=True)
    return rows

def run(blender, browser):
    # Only run scripts that match the reviewed local checkout.
    checked = matches(OUT, OUT/'SHA256SUMS.txt')
    scratch = (OUT/'Work').resolve()
    assert scratch.is_relative_to(ROOT)
    scratch.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=scratch, prefix='proof-') as name:
        tmp = Path(name).resolve()
        assert tmp.parent == scratch
        hashes = {}
        for key in ('Source','Unity','Review'):
            archive = OUT / f'Atlas-Batch3-{key}.zip'
            assert archive.name in checked
            hashes[key] = unpack(archive, tmp/key)
        source, review, unity = (tmp/tag for tag in ('Source','Review','Unity'))
        for name, actual in hashes['Source'].items():
            if name != 'README.txt':
                assert digest(ROOT/name) == actual, name
        assets = {k:v for k,v in hashes['Unity'].items() if k.startswith('Assets/')}
        assert len(assets) == 114 and all(hashes['Source'][k] == v for k,v in assets.items())
        shared = read(unity/'Shared-Assets.json')
        assert len(shared) == 2
        for guid, dep in shared.items():
            path = dep['path']
            assert hashes['Source'][path] == dep['sha256']
            assert 'guid: '+guid in (ROOT/(path+'.meta')).read_text(encoding='utf-8-sig').splitlines()
        print('Unity: 114 project files and 2 shared dependencies match.', flush=True)
        local = source/HERE.relative_to(ROOT)
        doc = source/'docs/replays/atlas/batch3'
        subprocess.run([sys.executable,'-B',local/'audit.py'], cwd=source, check=True)
        assert digest(review/'Checks/decisions.json') == digest(local/'decisions.json')
        assert digest(review/'Checks/verified.json') == digest(doc/'Checks/verified.json')
        for record in read(local/'decisions.json')['acceptance']:
            tag = record['round']
            for item in ('approval.json','captures.json'):
                assert digest(review/'Checks'/tag/item) == digest(doc/tag/item)
            take = review/'Windows'/tag
            index = read(take/'index.json')
            assert index == read(doc/tag/'captures.json')
            for k,h in index['sha256'].items():
                assert digest(take/k) == h, k
        assert len(list((review/'Windows').rglob('*.png'))) == 83
        for name, actual in hashes['Review'].items():
            if '/' not in name and name != 'README.txt':
                assert digest(OUT/'Gallery'/name) == actual, name
        print('Review: original captures, approval records and pages match.', flush=True)
        if blender:
            subprocess.run([blender,'--background','--factory-startup','--disable-autoexec',
                '--python-exit-code','1','--python',local/'assemble.py','--','verify'],cwd=source,check=True)
        if browser:
            subprocess.run(['node',local/'check-fleet.cjs',review],cwd=source,check=True)
    print('PASS: fresh extraction, sources, previews and Unity delta.', flush=True)

if __name__ == '__main__':
    if not __debug__:raise SystemExit('Run without -O')
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--blender',type=Path,help='Also verify both linked scenes with this Blender executable')
    cli.add_argument('--browser',action='store_true',help='Test file:// pages with Chrome and playwright-core')
    args = cli.parse_args()
    run(args.blender, args.browser)
