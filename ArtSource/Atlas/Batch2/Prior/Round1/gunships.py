"""Interleaved ducted fans and a belly turret with mechanical azimuth and elevation stops in the review pose."""
from airframe import *
from fleet import ducts

def pivots(code):
    h=code==140
    out=[('Hull',None,(0,0,.491))]
    for k,s,x,y,z,r in ducts(code):out.append(('Fan'+k,'Hull',(s*x,y,z)))
    out.extend([('Crown','Hull',(0,-.794,.198)),('Pitch','Crown',(0,-.794,.167))])
    for k,s in SIDES if h else [('',0)]:out.append(('Tube'+k,'Pitch',(s*.081,-.903,.167)))
    return out

def build(code,l):
    part('Hull')
    marker('Center',(0,0,.491))
    marker('Keel',(0,-.794,0))
    marker('Wreck',(0,0,.415))
    h=code==140
    front=-1.281 if h else -1.164
    if l==2:
        body('Fuselage',GREY,0,[(front,.309,.367,.529),(-.532,.683,.282,.73),
              (.416,.498,.226,.71),(1.205,.169,.467,.627)],0)
    else:
        body('Armoured keel',IRON,0,[(front+.079,.286,.361,.48),(-.817,.53,.303,.536),
            (-.295,.644,.266,.504),(.421,.539,.241,.49),(.753,.332,.319,.615)])
        body('Overflight',GREY,0,[(front,.284,.374,.556),(-.832,.497,.338,.619),
            (-.31,.692,.377,.76),(.335,.544,.355,.731),(.728,.277,.481,.617),
            (1.243,.164,.487,.627)],.01)
        body('Armoured windshield brow',WHITE,0,[(front-.021,.341,.386,.536),(front+.192,.423,.421,.612),
            (-.372,.498,.51,.676)])
        cover('Laser rangefinder',GUN,0,front-.015,.467,.292,.139,.122,.037,.008,True)
        face('Fire control',TEAM,0,front-.086,.466,.227,.073,.018)
        face('Aperture mullion',IRON,0,front-.09,.469,.029,.077)
        badge(0,front-.019,.538,front+.179,.617,.189)
        if not l:
            for j in (-1,1):
                box('Axial rail',DARK,j*.088,.113,.277,.112,.658,.129,.043,.008)
                under_hatch(j*.088,.113,.2125,.087,.482)
                box('Shackle',IRON,j*.147,.552,.288,.083,.161,.12,.02,.004)
    # Low front pilot and a raised, protected observer. No separate air-to-air armament.
    pane(0,front+.073,.575,.382,.593,.234)
    pane(0,front+.557,.734,.418,.531,.222 if h else .197)
    if l!=2:
        body('Spine',DARK,0,[(-.264,.493,.545,.838),(-.105,.513,.581,.903),
             (.346,.432,.539,.899),(.79,.261,.512,.68)],.011)
        box('Intake panel',WHITE,0,.154,.875,.348,.41,.079,.049,.01,True)
        slotted(0,.177,.915,.228,.229,6)
        if not l:
            bolts(0,.176,.914,.298,.307,.011)
            label_top('Stripe',TEAM,0,.017,.918,.214,.041)
            for j in range(5):
                y=.414+j*.043
                mark('Cooling fins',GUN,[(u,y+v,.905-(y+v-.346)*.493) for u,v in octagon(.157,.027,.006)],(0,1,1))
    for key,s in SIDES:
        part('Hull')
        if h:
            canted_fin(code,s,.126,.639,.512,.715,.419,24)
            body('Balance beam',GREY,s*.158,[(.321,.22,.392,.635),(.858,.183,.371,.675),(1.104,.149,.418,.641)])
            exhaust(s*.163,1.203,.493,.103,'Jet'+key)
        else:
            deck('V tail',GREY,s,[(.048,.827),(.497,1.136),(.474,1.266),(.042,1.175)],.602,.078,.008)
            if l!=2:label_top('Tail code',TEAM,.345*s,1.137,.604,.061,.112)
        if l!=2:
            # Intake cheek and cold shoulder carry the same twin mark as the T1 vehicles.
            body('Cheek',GREY,s*.289,[(front+.296,.118,.371,.584),(-.622,.243,.368,.661),
                (-.197,.213,.413,.726),(.17,.184,.414,.611)])
            box('Ammunition rail',WHITE,s*.302,-.515,.636,.216,.485,.156,.046,.009,True)
            wrap(s*.302,-.509,.714,.18,.223,0)
            face('Light',LED,s*.302,-.76,.647,.138,.037,.009)
            if not l:
                for j in range(3):
                    label_top('Slot',GUN,s*.303,-.681+j*.034,.716,.126,.018)
                box('Talon',DARK,s*.226,-.943,.453,.097,.284,.146,.028,.007)
                face('Lamp',GOLD,s*.226,-1.086,.461,.059,.071,.008)
                label_side('Warning',GOLD,s*.277,-.933,.47,.105,.031)
        # The skids are set behind the chin assembly and clear its yaw arc.
        x=s*.318
        box('Keel shoe',IRON,x,.425,.044,.133,.718,.088,.039 if l!=2 else 0,.006,True)
        marker('Foot'+key,(x,.425,0))
        for sign in (-1,1):
            y=.417+sign*.244
            if l==2:
                box('Brace',DARK,x,y,.177,.097,.089,.315)
            else:
                rod('Skid stay',ALLOY,(x,y,.061),(s*.174,y-sign*.116,.317),.048,8)
                if not l:
                    rod('Hydraulic sleeve',IRON,(x,y,.068),(s*.25,y-sign*.063,.185),.059)
                    dot('Index',GOLD,(x+s*.068,y,.043),.023,'X',8,s)
    part('Hull')
    if not h:
        exhaust(0,1.321,.546,.14,'Jet')
        fin(code,0,.599,.563,.802,.454)
    for k,s,x,y,z,r in ducts(code):
        part('Hull')
        duct(k,s,x,y,z,r,l)
        part('Fan'+k)
        rotor(s*x,y,z,r*.731,11 if h else 13)
    gun(l,h)


def duct(k,s,x,y,z,r,l):
    u=x*s
    h=.251 if r<.5 else .291
    # The fan axle lies on the centre line of the four-square stator. Do not run a strut through the swept disk.
    inner=x-r+.062
    box('Winglet',GREY,s*(inner+.154)/2,y,z-.013,inner-.142,r*.675,.158,
        .03 if l!=2 else 0,.009,True)
    shroud(u,y,z,r,h,WHITE)
    marker('Thrust'+k,(u,y,z-.148))
    # Segmented armour arcs are solid pieces. Leave spaces at the four inspection lugs.
    if l==2:
        for t in (-1,1):
            label_top('Colour',TEAM,u,y+t*r*.898,z+h*.5+.004,r*.631,.079)
        return
    for j in range(4):
        a0=j*pi/2
        def arc(name,paint,start,stop,width,depth,r0):
            m=4 if not l else 2
            rings=[]
            for i in range(m+1):
                a=a0+start+(stop-start)*i/m
                rings.append([(u+r*t*cos(a),y+r*t*sin(a),z+v) for t,v in [
                     (r0,h*.266),(r0+width,.32*h),(r0+width,h/2+depth),(r0,h/2+depth)]])
            loft(name,paint,rings,.003 if not l else 0)
        arc('Segment',GREY if not j%2 else WHITE,-.629,.629,.179,.019,.843)
        if j%2==1:
            for m,a,b,d in [(GUN,-.423,.404,.022),(TEAM,-.374,.013,.024),(TEAM,.076,.355,.024)]:
                arc('Fan ID',m,a,b,.145,d,.859)
        if not l:
            for i in (-1,1):
                a=a0+i*.542
                dot('Fastener',IRON,(u+.931*r*cos(a),y+.931*r*sin(a),z+h/2+.021),.017,n=6)
            a=a0+pi/4
            box('Guide',DARK,u+.934*r*cos(a),y+.934*r*sin(a),z+.064,.076,.074,.122,.019,.005)
            dot('Latch',GOLD,(u+.934*r*cos(a),y+.934*r*sin(a),z+.127),.024,n=6)
    if not l:
        for j in range(6):
            a=pi*j/3
            rig.space=Matrix.Translation((u,y,z))@Matrix.Rotation(a,4,'Z')
            box('Guide vane',IRON,0,r*.896,-h*.348,.102,.119,.169,.021,.007)
            dec=-h*.348-.086
            decal('Index',TEAM,1,[(-.029,r*.811),(.029,r*.811),(.029,r*.978),(-.029,r*.978)],dec,-1)
        rig.space=Matrix.Identity(4)
        cover('Pod light',GUN,u,y-r,.583+(z-.564),.173,.076,.088,.026,.005)
        face('Lamp',LED,u,y-r-.04,z+.015,.118,.039,.009)

def gun(l,h):
    part('Hull')
    y=-.794
    half=.177 if h else .098
    disc('Thrust race',DARK,(0,y,0),[(.265,.208),(.337,.212)],n=[18,12,8][l])
    part('Crown')
    marker('Yaw',(0,y,.198))
    if l==2:
        box('Traverse',IRON,0,y,.275,.387,.351,.122)
    else:
        disc('Yaw box',[IRON,GUN,ALLOY,GUN],(0,y,0),[(.228,.206),(.258,.243),(.296,.221)],n=16 if not l else 10)
        if not l:
            for j in range(10):
                a=j*pi/5
                dot('Ring bolt',ALLOY,(.172*cos(a),y+.172*sin(a),.227),.013,n=6,sign=-1)
    for s in (-1,1):
        box('Yoke',GREY,s*(half+.038),y,.172,.097,.219,.27,0 if l==2 else .022,.009,True)
        # The broad heel is the reference plane for all three levels.
        box('Stop',IRON,s*(half+.038),y,.033,.109,.163,.066)
        if l!=2:
            disc('Feed bin',DARK,(0,y,.148),[(s*(half+.042),.127),(s*(half+.151),.137)],'X',12 if not l else 8)
            dot('Drum',ALLOY,(s*(half+.153),y,.148),.102,'X',12,s)
            dot('Disc',GUN,(s*(half+.155),y,.148),.071,'X',10,s)
            dot('Clamp',GOLD,(s*(half+.157),y,.148),.034,'X',8,s)
            if not l:
                for j in range(6):
                    a=j*pi/3
                    dot('Lug',DARK,(s*(half+.155),y+.086*cos(a),.148+.086*sin(a)),.013,'X',6,s)
    part('Pitch')
    marker('Aim',(0,y-.167,.167))
    cover('Gun cradle',IRON,0,y-.013,.167,2*half-.021,.299,.147,0 if l==2 else .036,.009,True)
    if l!=2:
        face('IR sight',TEAM,0,y-.166,.216,half*1.483,.044,.009)
        if not l:
            box('Shell chute',GUN,0,y+.071,.107,half*1.464,.136,.092,.019,.003)
            for j in range(3):
                mark('Slots',GREY,[(x,y-.007+.034*j+q,.058) for x,q in octagon(half*1.182,.024,.005)],(0,0,-1))
    for k,s in SIDES if h else [('',0)]:
        part('Tube'+k)
        barrel(s*.081,y-.132,.167,.622 if h else .57,.046 if h else .049,'Muzzle'+k)

