"""Compare #29 legacy recordings to fresh SpaceReplayTests output. No gameplay simulation."""
import csv
import gzip
import itertools
import math
import re
import struct
import subprocess
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ARCHIVE = ROOT / "docs/replays/50a3830"


def single(x):
    return struct.unpack("f", struct.pack("f", float(x)))[0]


def legacy_radii():
    asset = subprocess.check_output(
        ["git", "show", "50a3830:Assets/RtsDemo/Units/DefaultUnitCatalog.asset"],
        cwd=ROOT, encoding="utf-8")
    radii = {unit: single(radius) for unit, radius in re.findall(
        r"  UnitId: (\d+).*?\n    ChassisRadius: ([\d.]+)", asset, re.S)}
    if len(radii) != 49:
        raise ValueError("Expected the 49 legacy unit definitions")
    return radii


def legacy_center(y, identity, radii):
    unit, domain = identity
    radius = radii[unit]
    # SpatialGrid.Body.Center at 50a3830. Preserve each float32 rounding step.
    if domain == "Submerged":
        return y
    if domain == "Air":
        y = single(max(6, y) + 2 * radius)
    return single(y + radius)


def read_trace(path, radii=None):
    events = defaultdict(list)
    identities = {"1": ("101", "Land"), "2": ("104", "Submerged"),
                  "3": ("105", "Air"), "4": ("201", "Land")}  # controlled.csv
    positions, heights = {}, {}
    opener = gzip.open if path.suffix == ".gz" else open
    with opener(path, "rt", encoding="utf-8-sig") as rows:
        for tick, kind, actor, *fields in csv.reader(rows):
            tick = int(tick)
            if kind == "Spawn":
                identities[actor] = fields[1:]
            if kind != "Movement":
                events[kind].append((tick, actor, *fields))
                continue
            x, z, y = (single(v) for v in fields)
            if radii:
                y = legacy_center(y, identities[actor], radii)
            # Only the match is sparse. A new Y-only row must not shift XZ comparisons.
            if path.suffix != ".gz" or positions.get(actor) != (x, z):
                events["XZ"].append((tick, actor, x, z))
                positions[actor] = (x, z)
            if path.suffix != ".gz" or heights.get(actor) != y:
                events["CenterY"].append((tick, actor, y))
                heights[actor] = y
    if path.suffix == ".gz" and len(events["Winner"]) != 1:
        raise ValueError(f"Expected a completed game in {path}")
    return events


def encounter(moves):
    """Inspect the first changed Health event's pair on the recorded Twin Straits run."""
    positions = {}
    for tick, rows in itertools.groupby(moves, lambda move: move[0]):
        for _, actor, x, z in rows:
            positions[actor] = x, z
        if tick in (829, 830, 916, 917, 918):
            mover, obstacle = ("18", "7") if tick < 900 else ("19", "8")
            if mover in positions and obstacle in positions:
                gap = math.dist(positions[mover], positions[obstacle])
                print(f"  {tick} SimId {mover} {positions[mover]} vs {obstacle}, distance {gap:.8f}")
        if "18" in positions and "19" in positions:
            gap = math.dist(positions["18"], positions["19"])
            if gap <= 16:
                print(f"  {tick} SimIds 18/19 first within 16, distance {gap:.8f}")
                return


def compare(name):
    old = read_trace(ARCHIVE / name, legacy_radii())
    new = read_trace(ROOT / "Logs" / name)
    print(name, "(old -> new)")
    for kind in sorted(old.keys() | new.keys()):
        pairs = itertools.zip_longest(old[kind], new[kind])
        diff = next((f"{a} -> {b}" for a, b in pairs if a != b), "identical")
        print(f"{kind}: {diff}")
    if "Winner" in old:
        for label, events in (("old", old), ("new", new)):
            print(label, "selected XZ samples from #41")
            encounter(events["XZ"])


if __name__ == "__main__":
    compare("controlled.csv")
    compare("twin-straits.csv.gz")
