"""Optional Blender Lab MCP check. Run with its own local extension profile and venv."""
import asyncio
import hashlib
import importlib.metadata
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import time

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client
from fixture import OUT, NAMES, STRETCH, check

original = OUT / "Blender-v01.blend"
edited = OUT / "Mcp-v02.blend"
read_state = """
import bpy, os
result = dict(pid=os.getpid(), file=bpy.data.filepath, dirty=bpy.data.is_dirty,
              scene=bpy.context.scene.name, objects=sorted(o.name for o in bpy.context.scene.objects))
"""
read_meshes = """
import bpy
result = {o.name: [v.co[:] for v in o.data.vertices] for o in bpy.context.scene.objects}
"""


async def exercise(pid, port):
    params = StdioServerParameters(command=sys.executable, args=["-m", "blmcp"],
        env={**os.environ, "BLENDER_MCP_HOST":"127.0.0.1", "BLENDER_MCP_PORT":str(port)})
    async with stdio_client(params) as (read, write), ClientSession(read, write) as client:
        await client.initialize()
        tools = await client.list_tools()
        assert any(t.name == "execute_blender_code" for t in tools.tools)

        async def run(code):
            r = await client.call_tool("execute_blender_code", {"code":code})
            if r.isError or not r.structuredContent or r.structuredContent["status"] != "ok":
                raise RuntimeError(str(r.content)[:700])
            return r.structuredContent["result"]

        state = await run(read_state)
        assert state["pid"] == pid and Path(state["file"]) == original and not state["dirty"]
        assert state["objects"] == sorted(NAMES) and not edited.exists()
        before = check((await run(read_meshes)).get, 1)
        await run(f"""
import bpy, os
assert os.getpid() == {pid} and bpy.data.filepath == {str(original)!r}
for name in {NAMES[3:]!r}:
    mesh = bpy.data.objects[name].data
    for v in mesh.vertices:
        v.co.x *= {STRETCH!r}
    mesh.update()
bpy.ops.wm.save_as_mainfile(filepath={str(edited)!r}, copy=True, relative_remap=True)
result = dict(saved=True)
""")
        after = check((await run(read_meshes)).get, 2)
        state2 = await run(read_state)
        assert state2["pid"] == pid and Path(state2["file"]) == original
        reference = json.loads((OUT / "Blender.json").read_text())
        assert before == reference["v1"] and after == reference["v2"]
        return dict(server=importlib.metadata.version("blender-mcp"), sdk=importlib.metadata.version("mcp"),
                    tools=len(tools.tools), sameProcess=True, source=original.name, saved=edited.name,
                    changed=[key for key in NAMES if before[key] != after[key]], matchesBatch=True)


def main():
    assert os.environ.get("BLENDER_USER_CONFIG") and os.environ.get("BLENDER_USER_EXTENSIONS")
    before = hashlib.sha256(original.read_bytes()).hexdigest()
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    with (OUT / "blender-lab.log").open("wb") as log:
        blender = subprocess.Popen([sys.argv[1], "--background", "--online-mode", "--disable-autoexec",
            "--threads", "3", str(original), "--command", "blender_mcp", "--host", "127.0.0.1",
            "--port", str(port)], stdout=log, stderr=subprocess.STDOUT)
        try:
            for _ in range(120):
                if blender.poll() is not None:
                    raise RuntimeError("See blender-lab.log")
                with socket.socket() as probe:
                    probe.settimeout(.1)
                    if probe.connect_ex(("127.0.0.1", port)) == 0:
                        break
                time.sleep(.1)
            else:
                raise RuntimeError("Could not connect to the isolated Blender")
            record = asyncio.run(asyncio.wait_for(exercise(blender.pid, port), timeout=60))
        finally:
            if blender.poll() is None:
                blender.terminate()
            blender.wait(timeout=10)
    assert edited.is_file() and hashlib.sha256(original.read_bytes()).hexdigest() == before
    record["unchangedSource"] = True
    (OUT / "BlenderMcp.json").write_text(json.dumps(record, indent=2), encoding="utf8")
    print(record)


if __name__ == "__main__":
    main()
