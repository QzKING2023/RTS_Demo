"""M1c. Use independent IDs, one source per structure. No match data."""
from pathlib import Path

FOLDER = Path(__file__).resolve().parent
ART = FOLDER.parent
ROOT = ART.parents[1]
OUT = ROOT / 'Logs/AtlasM1c'
BUILDS = ROOT / 'Builds/AtlasM1c'
DOC = ROOT / 'docs/replays/atlas/m1c'
FAMILIES = ('PointDefense', 'AirDefense', 'TorpedoTower', 'RadarStation', 'SonarStation')
LABELS = ('地面点防御', '防空塔', '鱼雷塔', '雷达站', '声呐站')
GROUPS = ('ground', 'air', 'marine', 'radar', 'sonar')
IDS = range(145,160)
MODEL = {i: FAMILIES[(i-145)//3]+'T'+str((i-145)%3+1) for i in IDS}
SIZES = dict(zip(IDS, (2,2,3, 1,2,2, 2,2,3, 1,2,2, 1,2,2)))
WATER = {151,152,153,157,158,159}
CELL = 4/3
# Height from the bottom of the float to the plane of the water in model space.
DRAFT = .18

def family(i): return (i-145)//3
def tier(i): return (i-145)%3+1
def title(i): return LABELS[family(i)]+' T'+str(tier(i))
def source(i): return ART / MODEL[i] / (MODEL[i]+'.blend')
def folder(i): return ROOT / 'Assets/RtsDemo/Presentation' / MODEL[i]
def radius(i): return SIZES[i]*CELL/2
