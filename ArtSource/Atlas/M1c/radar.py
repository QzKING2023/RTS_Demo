"""154–156. Signal bar, scalloped visor and split halo. Solid ceramics, vented backs and enamel strips."""
from castings import *

SEAT=(1.001,.888,1.105)
RISE=(.586,.77,.837)
SLANT=(-24,-38,-39)


def pivots(t):
    i=t-1
    return ROOTS+[('Crown','Upper',(0,0,SEAT[i])),('Beacon','Crown',(0,0,SEAT[i]+RISE[i]))]


def pedestal(code,t,l,z):
    plinth(code,l,t,narrow=True)
    part('Upper')
    plate('Base housing',[DARK,GREY,IRON,DARK],0,[(.251,1.549,-.74,.746,.177),
        (.413,1.467,-.722,.726,.213),(.54,1.209,-.554,.57,.122)],.021,True)
    if l!=2:
        box('Shadow seam',GUN,0,0,.547,.533 if t==2 else 1.247,1.08,.051,.085,.011)
        box('Apron',ALLOY,0,0,.581,.521 if t==2 else 1.246,1.074,.043,.079,.008)
        for s in SIGNS:
            cover('Servicing',IRON,.416*s,-.729,.374,.347,.09,.113,.022,.009)
            face('Lamp',GOLD,.416*s,-.778,.376,.206,.042,.013)
            if not l:
                coolant(s*.39,.291,.603,.203,.219,.042,4)
                box('Vent frame',IRON,s*.731,.054,.336,.064,.671,.12,.018,.006)
                label_side('Intake',RUB,s*.765,.054,.34,.628,.063,.013)
                for j in range(6):
                    label_side('Fluting',ALLOY,s*.768,.054+.093*(j-2.5),.34,.044,.046)
        hazard(0,-.735,.372,.285,.061,4)
    disc('Mast',GUN,(0,0,0),[(.535,.366),(z-.06,.284)],n=[16,12,8][l])
    if l!=2:
        for j in range(t):
            disc('Sleeve',GREY,(0,0,z),[(-.205-.056*j,.367),(-.178-.056*j,.362)],n=[20,12][l])
    for s in SIGNS:
        if not l:
            pipe([(s*.644,.338,.45),(s*.644,.507,.641),(s*.226,.408,z-.181),(s*.187,.231,z-.154)],.024,GOLD)
        x=s*(.457 if t<3 else .512)
        b=z-.129
        # Paired white piers with stepped tips, distinct from the four landing legs on a mine.
        plate('Pier',WHITE,x,[(.291,.313,-.736,.311,.056),(.452,.354,-.697,.398,.063),
             (b,.303,-.321,.272,.064,-s*.133)],.019,True)
        rake(x-s*.007,-.679,.452+(b-.452)*.048,-.339,b-(b-.452)*.048,.19,-s*.119)
        stripes(x-s*.133,-.067,b,.192,.459)
        if l==0:
            slits(x-s*.133,.186,b,.173,.082,2)
            for j in range(3):
                dot('Pin',ALLOY,(s*.765,.29-j*.232,.379),.012,'X',6,s)
        if t==3:
            box('Inner rail',GUN,s*.634,.038,.537,.198,.891,.287,.063,.013)
            box('Twin wing',ALLOY,s*.656,.079,.732,.196,.813,.167,.058,.014,True)
            stripes(s*.656,-.046,.816,.135,.446)
            if not l:coolant(s*.658,.321,.818,.143,.226,.044,4)
    pips(t,0,-.454,.603,.384,.131)
    bearings(z,.399,.351)
    marker('Deck',(0,0,z))


def mount(t,l,z,rise):
    part('Crown')
    local((0,0,z))
    n=[20,12,8][l]
    disc('Collar',[GUN,GREY,GUN,GUN],(0,0,0),[(0,.356),(.093,.378),(.166,.31)],n=n)
    if l!=2:
        disc('Identity',TEAM,(0,0,0),[(.022,.366),(.067,.377)],n=n)
    plate('Crane',IRON,0,[(.144,.395,-.168,.227,.051),
         (rise-.049,.326,-.092,.207,.054)],.018,True)
    for s in SIGNS:
        side('Ear',ALLOY,s*.198,.115,[(-.138,.098),(-.044,rise-.023),
             (.204,rise+.016),(.253,.181),(.122,.083)],.017,True)
    part('Crown')


def bar(t,l):
    # Shallow T1 signal box with a louvred back.
    cover('Rail',GUN,0,0,0,1.734,.198,.547,.086,.016,True)
    cover('Ceramic',WHITE,0,-.08,0,1.796,.132,.561,.098,.017,True)
    face('Display',DARK,0,-.149,0,1.48,.437,.047)
    face('Recess',GUN,0,-.152,0,1.391,.361,.026)
    if l!=2:
        for j in range(5):
            x=(j-2)*.252
            face('Segment',GREY,x,-.155,0,.228,.274,.018)
            if l==0:
                for i in range(3):
                    face('Track',IRON,x,-.158,(i-1)*.075,.196,.034)
        for s in SIGNS:
            for dx in (.782,.836):
                face('Wrap',TEAM,s*dx,-.149,0,.041,.323)
            cover('Frame',ALLOY,.543*s,.119,.0,.138,.121,.47,.023,.01)
            face('Tab',TEAM,.543*s,.182,.011,.072,.354,.019,False)
            if not l:
                for j in range(5):
                    face('Grille',GREY,s*.352,.102,(j-2)*.072,.177,.033,front=False)
    stripes(0,-.013,.282,1.411,.15,True)
    marker('Badge',(0,-.153,0))
    rig.key='Beacon'
    for i in range(5 if not l else 3):
        x=(i-(2 if not l else 1))*(.252 if not l else .399)
        face('Pulse',ION,x,-.163,0,.173 if not l else .286,.095 if l else .039)
    marker('Glow',(0,-.164,0))


def visor(t,l):
    # A continuous shallow ellipse with a white skirt. The back shell gets real radial ribs.
    n=[32,18,12][l]
    def arc(r,depth):
        return [(.854*r*cos((i+.5)*2*pi/n),depth,.588*r*sin((i+.5)*2*pi/n)) for i in range(n)]
    loft('Visor',[DARK,GREY,DARK,ALLOY,GUN,DARK if l!=2 else WHITE],
         [arc(.328,.163),arc(.798,.026),arc(1,-.082),arc(1,-.138),arc(.916,-.138)])
    if l!=2:
        # The inset face is slightly proud of the continuous backing disc.
        for i in range(12):
            def pt(r,k,y):return (.854*r*cos((i+k)*pi/6),y,.588*r*sin((i+k)*pi/6))
            mark('Inset',WHITE if i%3 else ALLOY,
                 [pt(r,k,-.142) for r,k in [(.15,.033),(.904,.009),(.904,.991),(.15,.967)]],(0,-1,0))
            if i%3==1:
                mark('Scale',TEAM,[pt(r,k,-.145) for r,k in [(.513,.24),(.887,.302),(.887,.698),(.513,.76)]],(0,-1,0))
            if not l:
                rod('Rib',GUN,pt(.22,0,.152),pt(.789,0,.041),.023,6)
                dot('Pin',GUN,pt(.956,.5,-.143),.013,'Y',6)
        for s in SIGNS:
            cover('Wingtip',DARK,s*.784,-.048,0,.159,.248,.354,.056,.013)
            face('Winglet',TEAM,s*.784,-.175,0,.091,.239,.021)
        for s in SIGNS:
            rod('Yoke',DARK,(s*.682,-.151,0),(0,-.421,0),.026)
    disc('Hood',[GUN,ALLOY,GUN,IRON],(0,0,0),[(.127,.138),(.426,.108),(.468,.087)],'Y',12 if not l else 8)
    dot('Arc',TEAM,(0,-.471,0),.074,'Y',10)
    marker('Badge',(0,-.472,0))
    rig.key='Beacon'
    dot('Pulse',LED,(0,-.475,0),.053,'Y',10)
    for s in SIGNS:
        face('Tick',ION,s*.321,-.148,0,.207,.051,.008)
    marker('Glow',(0,-.478,0))


def halo(t,l):
    # T3 open centre, interrupted white arc and two floating rails suspended from a rear crossbar.
    cover('Axis',GUN,0,.091,0,1.657,.162,.171,.052,.012,True)
    cover('Meridian',DARK,0,.103,0,.142,.112,1.455,.04,.008)
    for s in SIGNS:
        cover('Axle casing',ALLOY,.762*s,.022,0,.236,.276,.451,.066,.019,True)
        face('Boot',GUN,.762*s,-.12,0,.163,.332,.028)
        face('Trim',TEAM,.762*s,-.123,0,.097,.246,.012)
    count=16 if not l else 12
    def petal(r,a,y):
        return (.791*r*cos(a),y,.739*r*sin(a))
    for i in range(count):
        a=i*2*pi/count
        step=2*pi/count
        def cap(r,y,d):
            return [petal(r,a+step*f,y+dy) for f,dy in
                [(.018,-d),(.982,-d),(.982,d),(.018,d)]]
        if l==2:
            loft('Arch',WHITE,[cap(.521,-.052,.051),cap(1,-.13,.049)])
            continue
        loft('Arc block',[DARK,WHITE,ALLOY,GUN,GREY],[cap(.491,-.025,.076),
             cap(.573,-.043,.09),cap(.915,-.141,.093),cap(1,-.195,.104)],.009)
        for r,k,y,finish in [(.471,.547,-.108,TEAM if i%2==0 else GREY),(.947,1,-.306,DARK)]:
            mark('Gasket',finish,[petal(v,a+step*f,y) for v,f in
                [(r,.04),(k,.04),(k,.96),(r,.96)]],(0,-1,0))
        if l==0:
            rod('Rib',GUN,petal(.233,a,.061),petal(.39,a,.133),.029,6)
            rod('Rib',GUN,petal(.39,a,.133),petal(.98,a,-.082),.029,6)
            rod('Stud',ALLOY,petal(.39,a,.133),petal(.39,a,.091),.048,8)
            dot('Outer stitch',SILVER,petal(.966,a+step*.5,-.308),.012,'Y',6)
    if l!=2:
        for i in range(4):
            a=i*pi/2+pi/4
            rod('Bridle',IRON,petal(.61,a,.061),petal(.196,a,-.071),.034)
            rod('Brace',ALLOY,petal(.239,a,-.077),petal(.506,a,.016),.021)
    disc('Oculus',[DARK,WHITE,GREY,IRON,IRON],(0,0,0),
        [(-.201,.174),(.036,.268),(.138,.229),(.187,.187)],'Y',12 if not l else 8)
    dot('Insulator',TEAM,(0,-.19,0),.159,'Y',12)
    dot('Lens shade',GUN,(0,-.193,0),.137,'Y',12)
    marker('Badge',(0,-.194,0))
    rig.key='Beacon'
    dot('Pulse',ION,(0,-.197,0),.11,'Y',12)
    dot('Reflection',LED,(0,-.2,0),.061,'Y',8)
    for s in SIGNS:face('Side light',LED,s*.762,-.128,0,.061,.108,.019)
    marker('Glow',(0,-.201,0))


def build(code,t,l):
    z,rise=SEAT[t-1],RISE[t-1]
    pedestal(code,t,l,z)
    mount(t,l,z,rise)
    local((0,0,z+rise),SLANT[t-1])
    (bar,visor,halo)[t-1](t,l)
