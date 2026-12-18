"""Private Blender Lab endpoint for the Atlas 122 workroom. Use with the isolated Lab venv."""
import asyncio
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import time
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
BUILD = ROOT / 'Builds/AtlasBatch4'
HOME = BUILD / 'Studio'
LAB = ROOT / 'Builds/Atlas122Probe/BlenderLab'
ENDPOINT = HOME / 'current.json'
WORK = HERE/'Design/122/Colossus-work.blend'
BLENDER = os.getenv('ATLAS_BLENDER', r'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe')

def serve():
    HOME.mkdir(parents=True, exist_ok=True)
    (BUILD/'Gallery').mkdir(exist_ok=True)
    WORK.parent.mkdir(parents=True, exist_ok=True)
    if ENDPOINT.exists():
        raise RuntimeError('Inspect the running workroom first')
    config = HOME/'instance'
    if not config.exists():
        shutil.copytree(LAB/'instance', config)
    env = dict(os.environ, BLENDER_USER_RESOURCES=str(config), PYTHONDONTWRITEBYTECODE='1')
    for kind in ('CONFIG', 'SCRIPTS', 'EXTENSIONS', 'DATAFILES'):
        env['BLENDER_USER_'+kind] = str(config/kind.lower())
    with socket.socket() as s:
        s.bind(('127.0.0.1',0))
        port = s.getsockname()[1]
    args = [BLENDER,'-b','--online-mode','--disable-autoexec','--threads','5']
    if WORK.exists():
        args.append(str(WORK))
    args += ['--command','blender_mcp','--host','127.0.0.1','--port',str(port)]
    with (HOME/'studio.log').open('ab') as log:
        p = subprocess.Popen(args, cwd=HOME, env=env, stdout=log, stderr=subprocess.STDOUT,
                             creationflags=subprocess.CREATE_NO_WINDOW)
        flag = HOME/f'{p.pid}.stop'
        try:
            for _ in range(200):
                if p.poll() is not None:
                    raise RuntimeError('See studio.log')
                with socket.socket() as probe:
                    probe.settimeout(.15)
                    if probe.connect_ex(('127.0.0.1',port))==0:
                        break
                time.sleep(.1)
            else:
                raise RuntimeError('Startup failed')
            ENDPOINT.write_text(json.dumps(dict(pid=p.pid, port=port)), encoding='utf8')
            print(ENDPOINT.read_text(),flush=True)
            while p.poll() is None and not flag.exists():
                time.sleep(.5)
        finally:
            if p.poll() is None:
                p.terminate()
            p.wait(timeout=15)
            ENDPOINT.unlink(missing_ok=True)
            flag.unlink(missing_ok=True)

async def invoke(command, argv):
    info = json.loads(ENDPOINT.read_text(encoding='utf8'))
    pid = info['pid']
    params = StdioServerParameters(command=sys.executable, args=['-m','blmcp'],
        env=dict(os.environ,BLENDER_MCP_HOST='127.0.0.1',BLENDER_MCP_PORT=str(info['port'])))
    async with stdio_client(params) as (read,write), ClientSession(read,write) as client:
        await client.initialize()
        assert any(t.name=='execute_blender_code' for t in (await client.list_tools()).tools)
        async def run(code):
            r = await client.call_tool('execute_blender_code',{'code':code})
            if r.isError or not r.structuredContent or r.structuredContent['status']!='ok':
                raise RuntimeError(str(r.content)[-2300:])
            return r.structuredContent['result']
        state = await run("""
import os,bpy
s=bpy.context.scene
result=dict(pid=os.getpid(), file=bpy.data.filepath, dirty=bpy.data.is_dirty,
            scene=s.name, objects=len(s.objects), version=s.get('version',''),
            sample=[o.name for o in list(s.objects)[:6]])
""")
        assert state['pid']==pid
        if state['file']:
            assert Path(state['file']) == WORK and state['scene']=='Atlas • 122 Colossus'
        else:
            assert not WORK.exists()
        if command=='state':
            print(state)
            return
        if command=='stop':
            if state['dirty']:
                raise RuntimeError('Save the work file before stopping')
            (HOME/f'{pid}.stop').touch()
            return
        script=(HERE/command).resolve()
        assert script.parent==HERE and script.suffix=='.py' and script.is_file()
        code=f"""
import os,sys,bpy,runpy
from pathlib import Path
assert os.getpid()=={pid} and bpy.data.filepath=={state['file']!r}
sys.dont_write_bytecode=True
for folder in [{str(HERE)!r},{str(HERE.parent/'T1')!r}]:
    if folder not in sys.path: sys.path.insert(0,folder)
context=dict(HERE=Path({str(HERE)!r}),ROOT=Path({str(ROOT)!r}),WORK=Path({str(WORK)!r}),
             BUILD=Path({str(BUILD)!r}),ARGS={argv!r})
result=runpy.run_path({str(script)!r},init_globals=context)['result']
"""
        print(json.dumps(await run(code), ensure_ascii=False,indent=1))

if __name__=='__main__':
    if sys.argv[1]=='serve':
        serve()
    else:
        asyncio.run(invoke(sys.argv[1],sys.argv[2:]))
