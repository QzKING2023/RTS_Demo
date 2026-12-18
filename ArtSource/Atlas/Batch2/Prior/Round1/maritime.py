"""Low-level, twin float-beam torpedo aircraft. The store is visible through the gap ahead of the bridge."""
from airframe import *

def pivots(code):
    h=code==141
    result=[('Hull',None,(0,0,.393)),('Torpedo','Hull',(0,-.332,.192 if h else .172))]
    for k,s in SIDES:
        result.extend([('Latch'+k,'Hull',(s*(.193 if h else .158),-.224,.382)),
                       ('Flap'+k,'Hull',(s*1.139,.394 if h else .36,.435))])
    return result

def build(code,l):
    h=code==141
    x=.521 if h else .399
    f=-1.399 if h else -1.331
    part('Hull')
    marker('Wreck',(0,.047,.418))
    marker('Center',(0,0,.393))
    marker('Keel',(0,0,0))
    # A high wing bridges the centre. Leave an open 0.36 / 0.53 corridor below.
    body('Bridge',GREY,0,[(-.742,.196,.39,.539),(-.457,.493,.351,.607),
         (.214,.593,.351,.605),(.606,.424,.397,.556),(.811,.146,.436,.525)],.009)
    if l!=2:
        body('Nose',WHITE,0,[(-.788,.251,.418,.51),(-.554,.47,.392,.583),
              (-.352,.529,.416,.589)])
        cover('Drop sight',GUN,0,-.755,.454,.215,.139,.089,.027,.004)
        face('Lens',ION,0,-.827,.456,.138,.036,.006)
        badge(0,-.737,.528,-.607,.575,.167)
        body('Turtle deck',WHITE,0,[(.001,.431,.496,.702),(.216,.457,.533,.748),
            (.423,.341,.496,.693),(.724,.193,.467,.556)])
        if not l:
            for j in range(5):
                y=.482+j*.043
                mark('Cooler',DARK,[(u,y+v,.7-.461*(y+v-.423)) for u,v in octagon(.146,.026,.007)],(0,1,1))
        face('Return light',TAIL,0,.813,.492,.098,.036,.004,False)
    pane(0,-.606,.564,.393 if h else .36,.658,.207 if h else .199)
    z=.192 if h else .172
    r=.139 if h else .113
    rack(0,-.052,.4,z+.954*r,.727)
    # A single continuous horizontal stabilizer joins the booms behind the drop line.
    deck('Rear bridge',WHITE,1,[(-x-.057,.893),(x+.057,.893),(x+.057,1.18),
              (x*.55,1.201),(-x*.55,1.201),(-x-.057,1.18)],.462,.081,.008)
    if l!=2:
        label_top('Elevator',GREY,0,1.143,.465,x*1.75,.086,.021)
        for s in (-1,1):
            label_top('Guide',TEAM,s*x*.503,1.013,.465,.097,.174)
            if not l:
                for a in (-1,1):dot('Key',IRON,(s*x*.503,1.02+a*.111,.467),.012,n=6)
    for k,s in SIDES:
        part('Hull')
        beam(code,s,x,f,k,l)
        span=1.681 if h else 1.489
        if h:
            wingblade(s,[(.174,-.391,.352),(.902,-.532,.369),(1.628,-.34,.373),
                         (1.736,-.269,.291)],.545,.219,GREY)
            if l!=2:
                deck('Splash guard',WHITE,s,[(.733,-.445),(.898,-.465),(1.654,-.254),
                    (1.649,-.07),(.747,-.217)],.583,.064,.005)
                wing_id(s,1.098,1.394,lambda a:.267*a-.683,lambda a:.16*a-.32,.583)
                if not l:
                    for j in range(4):
                        label_top('Vane',IRON,s*(.855+j*.053),.114,.548,.026,.196)
                    for j in range(2):
                        box('Pylon',GUN,s*1.453,-.087+j*.244,.369,.21,.13,.163,.037,.007)
                        face('Leading light',LED,s*1.453,-.155+j*.244,.37,.142,.041,.007)
        else:
            wingblade(s,[(.183,-.393,.335),(.651,-.39,.34),(1.514,-.125,.341)],.544,.196)
            if l!=2:
                decal('Wing root',GREY,s,[(.719,-.291),(.869,-.241),(.864,.302),(.717,.302)],.548)
                slotted(s*.787,.032,.549,.105,.31,4)
        marker('Trail'+k,(s*span,.337,.461))
        aero_light(s,span,.079,.576,.454,.079)
        part('Flap'+k)
        piston(s,.801 if h else .693,.394 if h else .36,.435,.731 if h else .703,.134)
        part('Latch'+k)
        u=.193 if h else .158
        box('Release clamp',IRON,u*s,-.224,.31,.057,.214,.169,.014 if l<2 else 0,.004)
        box('Clamp blade',GOLD,u*s,-.224,.243,.048,.264,.055)
        marker('Grip'+k,(s*u,-.224,.243))
        if not l:
            disc('Hinge',ALLOY,(s*u,-.224,.382),[(-.128,.039),(.128,.039)],'Y',8)
            dot('Pin',GOLD,(s*u,-.354,.382),.026,'Y',8)
    part('Torpedo')
    store(0,-.332,z,2.381 if h else 2.192,r,'torpedo')
    marker('Nose',(0,-.332-(2.381 if h else 2.192)*.509,z))

def beam(code,s,x,f,k,l):
    h=code==141
    w=.398 if h else .318
    u=s*x
    marker('Float'+k,(u,-.181,0))
    if l==2:
        body('Float',GREY,u,[(f,.086,.178,.385),(-.891,w,0,.479),
             (.379,w,0,.462),(1.29,w*.345,.209,.384)],0)
        box('Shoulder',WHITE,u,-.77,.451,w*.906,.727,.112)
        wrap(u,-.788,.507,w*.89,.25,0)
    else:
        body('Keel shoe',GUN,u,[(f,.054,.193,.31),(f+.247,w*.771,.037,.262),(-.809,w*.846,0,.249),
             (.344,w*.811,0,.209),(.526,w*.667,.084,.278),(.907,w*.456,.13,.319)])
        body('Sponson',GREY,u,[(f,.091,.248,.356),(f+.213,w*.836,.128,.469),
             (-.87,w,.084,.498),(.254,w,.087,.496),(.833,.219,.172,.422),
             (1.317,.119,.291,.427)])
        body('Bow',WHITE,u,[(f-.047,.117,.264,.358),(f+.182,w*.829,.236,.483),
             (-.918,w,.212,.536),(-.522,w,.191,.536)])
        wrap(u,-.75,.536,w*.803,.257,0)
        cover('Pilot light',IRON,u,f-.032,.315,.143,.107,.079,.029,.006)
        face('Running light',LED,u,f-.086,.317,.091,.038,.007)
        if not l:
            for j in range(3):
                y=f+.058+j*.038
                mark('Leading slit',DARK,[(u+v,y+a,.363+.545*(y+a-f+.047)) for v,a in octagon(.09,.019,.005)],(0,-1,1))
            label_side('Chine trim',TEAM,s*(x+w*.5+.003),-.269,.217,.779,.043)
            for j in range(2):
                box('Tie down',ALLOY,u+s*w*.495,-.287+j*.261,.272,.047,.041,.124,.012,.004)
            for j in (-1,1):
                rod('Runner',ALLOY,(u+j*w*.29,-.942,.041),(u+j*w*.29,.281,.041),.018)
        if h:
            for i in range(3):
                label_top('Stop',GUN,u,-.596+i*.024,.539,.138,.012)
    canted_fin(code,s,x,.579,.352,.803,.471 if h else .491,13 if h else 0)
    if l==2:
        box('Engine',IRON,u,.094,.568,w,.791,.251)
        marker('Jet'+k,(u,.74,.546))
    else:
        body('Engine',DARK,u,[(-.471,w*.754,.472,.626),(-.263,w*1.152,.285,.715),
             (.299,w*.926,.282,.686),(.542,w*.799,.392,.62)])
        cover('Scoop',IRON,u,-.413,.591,w*.986,.217,.207,.046,.008,True)
        face('Inlet',RUB,u,-.524,.586,w*.831,.154,.023)
        for j in range(3):face('Louvre',ALLOY,u,-.527,.534+j*.047,w*.728,.016)
        box('Insulation',WHITE,u,.031,.701,w,.496,.081,.044,.007,True)
        slotted(u,.07,.742,w*.689,.261,5)
        label_top('Stripe',TEAM,u,-.139,.742,w*.757,.08,.011)
        exhaust(u,.74,.546,w*.389,'Jet'+k)
        if not l:
            bolts(u,.07,.743,w*.853,.359,.01)
            for j in range(2):
                box('Inspection tab',GOLD,u+s*w*.474,-.279+j*.092,.593,.032,.039,.107,.008,.003)

