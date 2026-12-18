"""148–150. A high Y silhouette on a four-way pedestal. The upper edges stay readable in plan."""
from castings import *

HEIGHT=(.868,.779,.907)
HINGE=.51


def pivots(t):
    z=HEIGHT[t-1]
    return ROOTS+[('Crown','Upper',(0,0,z)),('Leaf','Crown',(0,0,z+HINGE))]


def pedestal(code,t,l,z):
    plinth(code,l,t,narrow=True)
    part('Upper')
    disc('Pillar',[DARK,IRON,GUN,IRON],(0,0,0),[(.255,.757),(.423,.582),(z-.074,.405)],n=[12,10,8][l])
    if l!=2:
        box('Square flare',GREY,0,0,.303,1.546,1.546,.109,.207,.016)
        disc('Gorge',[GUN,ALLOY,GUN,GREY],(0,0,0),
            [(z-.304,.579),(z-.231,.579),(z-.177,.498)],n=[16,12][l])
    for i in range(4):
        local((0,0,0),90*i,'Z')
        top=z-.11
        side('Buttress',WHITE if i%2 or t==1 else ALLOY,0,.368,[
             (-.843,.249),(-.843,.373),(-.54,top),(-.344,top),(-.391,.239)],.027,True)
        rake(0,-.831,.373+.041*(top-.373),-.549,top-.031*(top-.373),.202)
        if l!=2:
            cover('Gate',GUN,0,-.839,.321,.277,.049,.109,.015,.006)
            face('Bar',LED,0,-.866,.328,.169,.028,.005)
            if not l:
                for s in SIGNS:
                    rod('Edge lug',IRON,(s*.188,-.762,.321),(s*.188,-.471,top-.077),.047)
                    rod('Stem',GOLD,(s*.201,-.705,.379),(s*.201,-.508,top-.089),.027)
        if t==1 and l==0:
            local((0,0,0),45+90*i,'Z')
            label_top('Inspection hatch',DARK,0,-.807,.361,.272,.159,.036)
            slits(0,-.807,.362,.166,.113,3,ALLOY)
            for s in SIGNS:dot('Corner pin',SILVER,(s*.188,-.801,.36),.016,n=6)
        if t>1:
            local((0,0,0),45+90*i,'Z')
            y=-.828
            disc('Corner drum',IRON,(0,y,0),[(.302,.177),(.468,.176),(.563,.133)],n=8)
            if l!=2:
                disc('Corner band',GREY,(0,y,0),[(.423,.182),(.493,.182)],n=8)
                dot('Drum lid',ALLOY,(0,y,.565),.117,n=8)
                dot('Clamp',DARK,(0,y,.567),.078,n=6)
                if not l:
                    dot('Boss',GOLD,(0,y,.569),.038,n=6)
                    for j in range(3):
                        face('Fluted drum',RUB,(j-1)*.042,y-.166,.39,.022,.06)
                if t==3:
                    beacon(0,y,.561,.052,.151)
            if t==3:
                rod('Bridge',DARK,(0,-.444,.688),(0,y,.508),.107,6)
    part('Upper')
    bearings(z,.467,.409)
    marker('Deck',(0,0,z))


def fork(t,l,z):
    part('Crown')
    local((0,0,z))
    n=[20,12,8][l]
    disc('Spindle',[GUN,ALLOY,GUN,GREY],(0,0,0),[(0,.411),(.091,.426),(.128,.382)],n=n)
    if l!=2:
        disc('Neck seam',TEAM,(0,0,0),[(.023,.419),(.063,.427)],n=n)
    # Narrow body in the opening of the Y. The two side bays orbit as a single rigid pair.
    plate('Fork',GUN,0,[(.107,.521,-.284,.326,.088),(.319,.388,-.213,.239,.071),
                        (.637,.376,-.171,.21,.061)],.016,True)
    plate('Visor',[ALLOY,WHITE,DARK,WHITE],0,[(.406,.383,-.241,.197,.066),
         (.547,.394,-.281,.203,.063),(.723,.364,-.132,.209,.048)],.016,True)
    rake(0,-.267,.563,-.142,.712,.187)
    pips(t,0,.008,.723,.236,.106)
    if l!=2:
        cover('Eye frame',RUB,0,-.226,.364,.326,.081,.129,.021,.009)
        face('Eye',ION,0,-.269,.362,.204,.058,.012)
        if not l:
            for s in SIGNS:
                face('Latch',GOLD,s*.133,-.269,.363,.021,.071)
            coolant(0,.136,.724,.187,.102,.022,3)
            cover('Cooling bay',DARK,0,.239,.355,.307,.073,.342,.045,.011)
            for j in range(5):face('Fin',ALLOY,0,.277,.257+.052*j,.213,.023,front=False)
    # The axle is part of the stationary cheek. Only its two intentional end bearings meet the leaves.
    disc('Cheek',IRON,(0,0,HINGE),[(-.324,.131),(.324,.131)],'X',n=10 if not l else 8)
    part('Crown')
    marker('Badge',(0,-.272,z+.362))


def vanes(t,l,z):
    part('Leaf')
    angle=[-49,-47,-56][t-1]
    spread=[.39,.476,.519][t-1]
    width=[.264,.392,.517][t-1]
    for s in SIGNS:
        x=s*spread
        local((0,0,z+HINGE),angle)
        wh=width/2
        if l==2:
            box('Cassette',WHITE,x,-.049,0,width,.67,.349,.044)
            label_top('Scale',TEAM,x,-.083,.178,width*.67,.374)
        else:
            plate('Cassette',[GUN,ALLOY,WHITE,IRON,WHITE],x,[
                (-.204,width*.851,-.287,.244,.051),(-.119,width,-.337,.301,.061),
                (.104,width,-.342,.291,.067),(.2,width*.9,-.277,.224,.048)],.017,True)
            stripes(x,-.047,.2,width*.604,.42)
            # The undersides dominate at shallow camera angles.
            for paint,y,depth,d in [(ALLOY,-.047,-.206,.309),(GUN,-.047,-.209,.244),
                                (TEAM,-.119,-.212,.056),(TEAM,-.046,-.212,.034)]:
                mark('Apron',paint,[(x+u,y+v,depth) for u,v in octagon(
                    width*(.647 if paint==ALLOY else .533 if paint==GUN else .414),d,.012)],(0,0,-1))
            dial(x+s*wh,0,0,.134,GOLD)
            cover('Bumper',GUN,x,.277,.002,width*.713,.073,.201,.022,.009)
            face('Rear light',TAIL,x,.316,-.002,width*.438,.042,.008,False)
            if not l:
                for j in range(3):
                    label_side('Relief',IRON,x+s*(wh+.003),-.238+.036*j,.011,.019,.132)
                rivets(x,-.032,.2,width*.664,.408,.012)
        # Each successive shell changes the number and silhouette of the raised tips.
        count=1 if t<3 else 2
        span=.113 if t==3 else 0
        for k in range(count):
            offset=(2*k-1)*span
            a=x+offset*s
            w=[.137,.286,.164][t-1]
            h=.134 if t==1 else .208
            length=(.957,.868,.94 if k else .731)[t-1]
            end=-length
            box('Riser',IRON,a,(end-.25)/2,0,w,length-.25,h,.023,.009,t!=3)
            if l!=2:
                cover('Collar',GREY,a,-.411,0,w*1.142,.174,h*1.19,.026,.012)
                label_top('Line',ALLOY,a,(end-.41)/2,h/2+.003,w*.56,length-.48)
                cover('Nose trim',ALLOY,a,end+.066,0,w*1.1,.152,h*1.139,.028,.009,True)
                face('Throat',GUN,a,end-.013,0,w*.909,h*.922,.022)
                if t==2:
                    for u in SIGNS:
                        face('Square light',TAIL,a+u*w*.211,end-.016,0,w*.256,h*.562,.015)
                    stripes(a,end+.064,h*.57,w*.731,.074,True)
                else:
                    face('Square light',TAIL,a,end-.016,0,w*.496,h*.534,.012)
                    label_top('Cap tag',GOLD,a,end+.076,h*.57+.003,w*.741,.039)
                if not l:
                    for j in range(2):
                        label_side('Grip',SILVER,a+s*(w/2+.002),-.621+.053*j,0,.026,h*.644)
            else:
                face('Flare',GOLD,a,end-.004,0,w*.634,h*.618)
            marker(('West' if s<0 else 'East')+str(k+1),(a,end-.016,0))
        if t>=2:
            # Staggered rear wingtips make the T3 outline legible even with both banks foreshortened.
            side('Spur',GREY,x,width*.684,[(.092,-.151),(.307,-.111),(.365 if t==3 else .335,.018),
                (.331 if t==3 else .31,.158),(.19,.158)],.014,True)
            if not l:
                label_top('End lock',IRON,x,.268,.158,width*.513,.073,.017)
        if t==3:
            box('Keystone',ALLOY,x,.093,.204,.135,.27,.084,.024,.013)
            label_top('Spine',GUN,x,.092,.248,.075,.193,.015)
            label_top('Key',GOLD,x,.046,.251,.047,.076,.01)


def build(code,t,l):
    z=HEIGHT[t-1]
    pedestal(code,t,l,z)
    fork(t,l,z)
    vanes(t,l,z)
