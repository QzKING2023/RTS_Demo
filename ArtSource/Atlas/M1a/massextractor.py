"""107 · Mass Extractor. Radial jacks around a low, reciprocating wellhead."""
from architecture import *

fit = .915  # Fit the diagonal jacks without moving the committed reference centre.
pivots = [
    ("Foundation",None,(0,0,1/fit)),
    ("Upper","Foundation",(0,0,1/fit)),
    ("Chuck","Upper",(0,0,.443)),
    ("Ram","Upper",(0,0,.787)),
]
focus_z, profile_z, magnification = .505, .574, 1.139


def build(l):
    if l==2:
        tactical()
        return
    n=24 if not l else 12
    part("Foundation")
    box("Mine sill",GUN,0,0,.104,1.561,1.562,.208,.286,.024,True)
    disc("Well ring",[IRON,DARK,ALLOY,IRON,GUN],(0,0,.229),
         [(-.118,.806),(.016,.806),(.067,.706),(.091,.632)],n=n)
    for a in range(4):
        local((0,0,0),45+90*a,'Z')
        box("Foot",RUB,.948,0,.084,.656,.546,.168,.079,.021,True)
        box("Dog",GREY,.96,0,.187,.652,.547,.139,.052,.019,True)
        box("Reinforcement",GUN,.966,0,.277,.519,.441,.093,.061)
        if not l:
            label_side("Toe",IRON,1.29,0,.193,.407,.079,.016)
            warning(1.294,0,.194,4,.055)
            for s in SIGNS:
                dot("Bolt",SILVER,(1.243,.152*s,.262),.034,n=6)
    part("Upper")
    marker("Deposit",(0,0,.01))
    # Four inward raked supports with a clear sight line to the central spindle.
    for a in range(4):
        local((0,0,0),45+90*a,'Z')
        cross("Upright",DARK,0,.401,[(.745,.218),(1.186,.218),(1.168,.431),(.879,.967),
              (.525,.967),(.525,.641)],.023,True)
        cross("Cowling",WHITE,0,.528,[(1.217,.327),(1.217,.486),(.912,1.006),
              (.499,1.006),(.465,.865),(.552,.759),(.859,.664),(.988,.327)],.025,True)
        # One wide and one narrow colour band continue over the rake.
        for u,w,color,d in [(0,.321,IRON,.003),(-.064,.144,TEAM,.006),(.091,.091,TEAM,.006)]:
            mark("Jack bands",color,[(1.217-.305*v+d,u+k*w,.486+.52*v+d)
                  for v,k in [(0,-.5),(0,.5),(1,.5),(1,-.5)]],(1,0,1))
            label_top("Jack bands",color,.789,u,1.006+d,.249,w)
        if not l:
            box("Bumper",GUN,1.209,0,.389,.062,.389,.153,.026,.012)
            label_side("Seat lamp",ION,1.242,0,.396,.236,.039,.01)
            for s in SIGNS:
                rod("Bushing",GUN,(.919,s*.257,.265),(.827,s*.257,.472),.068)
                rod("Rod",SILVER,(.839,s*.257,.457),(.572,s*.257,.877),.04)
                rod("Retainer",GREY,(.61,s*.257,.81),(.554,s*.257,.916),.059)
                dot("Stud",GUN,(.808,s*.209,1.01),.023,n=6)
    part('Upper')
    ring("Crosshead",[DARK,IRON,ALLOY,GREY,IRON],(0,0,0),
         [(.413,.742),(.739,.742),(.739,.867),(.643,.981),(.413,.981)],n)
    ring("Collar",[IRON,SILVER,DARK,GUN],(0,0,0),
         [(.386,.975),(.562,.975),(.54,1.052),(.386,1.052)],n)
    for a in range(4):
        local((0,0,0),a*90,'Z')
        box("Guide",IRON,.717,0,.838,.182,.557,.225,.041,.019)
        label_side("Guide line",TEAM,.812,0,.901,.407,.047)
        if not l:
            for j in range(4):
                label_side("Heat slot",ALLOY,.812,(j-1.5)*.113,.807,.084,.053)
            for j in SIGNS:
                dot("Socket",GUN,(.502,.086*j,1.056),.024,n=6)
        if a in (1,3):
            box("ID",DARK,.791,0,.816,.107,.569,.239,.038,.01)
            label_side("Plate",GUN,.849,0,.814,.482,.173,.034)
            stencil(107,.854,-.017,.813,.129)
        if not l:
            # Static supply lines are outboard of the rotating collar.
            for s in SIGNS:
                pipe([(.729,.178*s,.235),(.821,.178*s,.327),(.821,.178*s,.643),
                      (.721,.178*s,.779)],.039,ALLOY if s==1 else GOLD)
    part("Chuck")
    disc("Chuck",[GUN,ALLOY,DARK,IRON,GUN,GUN],(0,0,0),
         [(.288,.549),(.363,.623),(.446,.623),(.509,.561),(.635,.542)],n=n)
    for j in range(12 if not l else 8):
        local((0,0,0),360*j/(12 if not l else 8),'Z')
        box("Tooth",GREY if j%3 else GOLD,.584,0,.442,.157,.18,.224,.027,.012)
        if not l:
            label_side("Incision",IRON,.665,0,.429,.121,.086,.017)
    part("Ram")
    disc("Stem",[ALLOY,GUN,ALLOY,GUN,IRON],(0,0,0),
         [(.399,.284),(.602,.284),(.68,.34),(1.145,.34)],n=n)
    disc("Plunger",[IRON,TEAM,GUN,GREY,GUN,DARK],(0,0,0),
         [(1.046,.344),(1.075,.383),(1.154,.383),(1.204,.439),(1.253,.397)],n=12)
    dot("Cover",GUN,(0,0,1.256),.351,n=12)
    for s in SIGNS:
        mark("Intake mark",CHALK,[(s*x,y,1.261) for x,y in
             [(0,-.219),(.232,-.048),(.232,.091),(0,-.072)]],(0,0,1))
        label_top("Intake mark",GOLD,s*.074,.156,1.261,.147,.062)
    if not l:
        for j in range(8):
            a=pi*j/4
            dot("Plug",SILVER,(.367*cos(a),.367*sin(a),1.258),.019,n=6)
    marker("Stroke",(0,0,1.267))


def tactical():
    part('Foundation')
    disc("Well",GUN,(0,0,0),[(0,.85),(.286,.85)],n=8)
    for a in range(4):
        local((0,0,0),45+90*a,'Z')
        box("Shoe",GUN,.94,0,.124,.616,.51,.248)
    part("Upper")
    for a in range(4):
        local((0,0,0),45+90*a,'Z')
        cross("Jack",WHITE,0,.472,[(.68,.231),(1.169,.231),(1.169,.446),(.875,1.006),(.511,1.006)])
        mark("Seat",TEAM,[(1.177-.295*v,y,.459+.551*v)
             for v,y in [(0,-.16),(0,.16),(1,.16),(1,-.16)]],(1,0,1))
        label_top("Top",TEAM,.718,0,1.013,.324,.32)
    part("Upper")
    disc("Crosshead",DARK,(0,0,0),[(.712,.79),(.996,.79)],n=10)
    part("Chuck")
    disc("Gear",ALLOY,(0,0,0),[(.25,.607),(.63,.607)],n=10)
    for j in range(4):
        local((0,0,0),90*j,'Z')
        label_side("Bushing",GOLD,.581,0,.443,.234,.322)
    part("Ram")
    disc("Stem",[GUN,TEAM,GUN,GUN,DARK],(0,0,0),
         [(.399,.339),(1.045,.339),(1.144,.383),(1.249,.399)],n=8)
    for s in SIGNS:
        mark("Intake",CHALK,[(s*x,y,1.256) for x,y in
             [(0,-.224),(.24,-.058),(.24,.117),(0,-.049)]],(0,0,1))


def pose():
    rig.mounts[0,"Ram"].location.z+=.191*fit
    rig.mounts[0,"Chuck"].rotation_euler.z=.51
