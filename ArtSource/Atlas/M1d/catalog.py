"""M1d Q435 art-only catalogue. Each item is a separate ground building."""
from pathlib import Path

FOLDER = Path(__file__).resolve().parent
ART = FOLDER.parent
ROOT = ART.parents[1]
OUT = ROOT / 'Logs/AtlasM1d'
BUILDS = ROOT / 'Builds/AtlasM1d'
DOC = ROOT / 'docs/replays/atlas/m1d'
IDS = range(160,168)
GROUPS = ('arc', 'vault', 'sentinel', 'halo')
MODEL = dict(zip(IDS, ('LongRangeT2','LongRangeT3','MissileSilo','StrategicSilo',
                       'MissileDefenseT2','MissileDefenseT3','ShieldGeneratorT2','ShieldGeneratorT3')))
LABELS = ('长程火炮','长程火炮','导弹井','核弹井','导弹防御','导弹防御','护盾发生器','护盾发生器')
SIZES = dict(zip(IDS, (3,5,3,5,2,3,2,3)))
CELL = 4/3

def family(i): return (i-160)//2
def tier(i): return (i-160)%2+2
def title(i): return LABELS[i-160]+' T'+str(tier(i))
def source(i): return ART / MODEL[i] / (MODEL[i]+'.blend')
def folder(i): return ROOT / 'Assets/RtsDemo/Presentation' / MODEL[i]
def radius(i): return SIZES[i]*CELL/2
