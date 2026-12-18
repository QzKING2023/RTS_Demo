"""Review dimensions, in world units. No writes to simulation or balance data."""
from pathlib import Path

HERE = Path(__file__).resolve().parent
ART = HERE.parent
ROOT = ART.parents[1]
OUT = ROOT / 'Logs/AtlasBatch1'
BUILDS = ROOT / 'Builds/AtlasBatch1'
DOC = ROOT / 'docs/replays/atlas/batch1'
# Preserve the opening-site scale for 106 and 111 and the matching T1 display set.
# Engineers have no approved gameplay dimensions. The last two radii are art studies.
REFERENCES = {111:('Linebacker','轻型坦克'),123:('Lobber','轻型机动火炮'),
              124:('Skipper','轻型防空车'),106:('Engineer','工程兵'),113:('Surveyor','地面侦察车')}
PRODUCTS = {
    102:('Bastion','主战坦克',2,.85,'tanks'),
    115:('Hammer','机动火炮',2,.9,'carriages'),
    116:('Flakguard','自行防空系统',2,.75,'canopies'),
    118:('Taskmaster','攻城机甲',3,1.45,'walker'),
    125:('Vanguard','重型主战坦克',3,1.15,'tanks'),
    126:('Anvil','重型机动火炮',3,1.25,'carriages'),
    127:('Canopy','高级移动防空系统',3,1.,'canopies'),
    168:('EngineerT2','工程兵',2,.78,'works'),
    169:('EngineerT3','工程兵',3,.96,'works'),
}
IDS = tuple(PRODUCTS)
# Reference buildings have a footprint. The core and factory use ungraded display labels.
BUILDINGS={175:('CoreBase','核心基地',5,None),108:('UniversalFactory','通用母厂',3,None),
           171:('GeneratorT3','电厂',3,3),167:('ShieldGeneratorT3','护盾发生器',3,3),
           147:('PointDefenseT3','地面点防御',3,3)}
ALL = {**REFERENCES,**PRODUCTS,**BUILDINGS}
MODEL = {i:v[0] for i,v in ALL.items()}
def cells(i):return BUILDINGS[i][2] if i in BUILDINGS else 0
def tier(i):
    if i in BUILDINGS:return BUILDINGS[i][3]
    return PRODUCTS[i][2] if i in PRODUCTS else 1
def radius(i): return cells(i)*2/3 if cells(i) else PRODUCTS[i][3] if i in PRODUCTS else .6
def title(i): return (f'T{tier(i)} ' if tier(i) else '')+ALL[i][1]
def source(i): return ART/MODEL[i]/(MODEL[i]+'.blend')
def folder(i): return ROOT/'Assets/RtsDemo/Presentation'/MODEL[i]

def legs(code):
    heavy=code==126
    for suffix,s in (('L',-1),('R',1)):
        for end,y in ([('Rear',.913),('Fore',-.768)] if heavy else [('Rear',.816)]):
            yield (end+suffix,s,y,1.135 if heavy else 1.069,.405 if heavy else .348)
