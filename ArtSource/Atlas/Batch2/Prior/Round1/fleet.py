"""Batch 2. Art review dimensions from Q435. All file stems except Picket and Osprey are local."""
from pathlib import Path

HERE=Path(__file__).resolve().parent
ART=HERE.parent
ROOT=ART.parents[1]
OUT=ROOT/'Logs/AtlasBatch2'
BUILDS=ROOT/'Builds/AtlasBatch2'
DOC=ROOT/'docs/replays/atlas/batch2'
# ID: folder, name, tier, radius, full simulation height, band, study family
PRODUCTS={
    105:('Picket','轻型战斗机',1,.55,.6,'low','fighters'),
    128:('Kestrel','轻型轰炸机',1,.75,.8,'low','bombers'),
    129:('Porter','轻型运输机',1,.9,1.1,'low','lifters'),
    130:('Swift','侦察机',1,.45,.5,'low','scouts'),
    131:('Lancer','战斗机',2,.75,.8,'high','fighters'),
    132:('Harrier','战术轰炸机',2,1.,1.,'high','bombers'),
    133:('Hauler','运输机',2,1.25,1.4,'low','lifters'),
    134:('Watcher','高级侦察机',2,.7,.7,'high','scouts'),
    135:('Shrike','对地攻击炮艇',2,.95,1.1,'low','gunships'),
    136:('Petrel','鱼雷轰炸机',2,.95,.9,'low','maritime'),
    137:('Rapier','制空战斗机',3,.95,1.,'high','fighters'),
    138:('Albatross','战略轰炸机',3,1.35,1.3,'high','bombers'),
    139:('Overland','重型运输机',3,1.65,1.8,'low','lifters'),
    121:('Osprey','战略侦察机',3,.9,.9,'high','scouts'),
    140:('Goshawk','重型对地攻击炮艇',3,1.2,1.4,'low','gunships'),
    141:('Cormorant','重型鱼雷轰炸机',3,1.2,1.1,'low','maritime'),
}
IDS=tuple(PRODUCTS)
REFERENCES={111:('Linebacker','轻型坦克',1,.6),118:('Taskmaster','攻城机甲',3,1.45),
            108:('UniversalFactory','通用母厂',0,2.),106:('Engineer','工程兵',1,.6)}
ALL={**PRODUCTS,**REFERENCES}
MODEL={i:v[0] for i,v in ALL.items()}
def tier(i):return ALL[i][2]
def radius(i):return ALL[i][3]
def title(i):return (f'T{tier(i)} ' if tier(i) else '')+ALL[i][1]
def source(i):return ART/MODEL[i]/(MODEL[i]+'.blend')
def folder(i):return ROOT/'Assets/RtsDemo/Presentation'/MODEL[i]
def family(i):return PRODUCTS[i][-1]
def ids(key):return [i for i in IDS if family(i)==key]
def version(i):return 3 if i in FREIGHT else 2 if i in (131,137) else 1


# Cabin width, nose, rear, lift centre X, pod Y stations, pod chord, service weapon Y.
FREIGHT={
    129:(.802,-1.031,1.01,.847,(.071,),1.013,None),
    133:(.904,-1.244,1.245,.901,(-.457,.652),.872,.099),
    139:(.982,-1.589,1.507,.958,(-.886,.086,1.058),.77,-.401)
}
def transfer(code):
    gates={129:(('R',1,.195),),
           133:(('L',-1,.596),('R',1,.596)),
           139:(('ForeL',-1,.066),('ForeR',1,.066),('RearL',-1,.968),('RearR',1,.968))}
    return gates[code]
def blades(code):
    for k,s in [('L',-1),('R',1)]:
        for j,y in enumerate(FREIGHT[code][4]):
            yield k+str(j+1),s,y


def ducts(code):
    for key,s in [('L',-1),('R',1)]:
        if code==135:yield key,s,.863,-.137,.564,.559
        else:
            yield 'Fore'+key,s,.909,-.433,.574,.464
            yield 'Aft'+key,s,.762,.584,.701,.421

