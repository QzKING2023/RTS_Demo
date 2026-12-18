"""145–147. Low broken octagons, a long centre line and progressively wider wing castings."""
from castings import *

HEIGHT=(.571,.664,.704)
WIDTH=(.162,.298,.344)
OFFSET=(-.146,-.132,-.132)


def pivots(t):
    z=HEIGHT[t-1]
    return ROOTS+[('Crown','Upper',(0,0,z)),('Leaf','Crown',(0,OFFSET[t-1],z+.284))]


def base(code,t,l,z):
    plinth(code,l,t)
    part('Upper')
    a=.881-.026*(t-1)
    if l==2:
        plate('Bunker',DARK,0,[(.238,1.829,-.914,.914,.271),(z-.086,1.458,-.73,.73,.224)])
    else:
        plate('Bunker',[IRON,DARK,GUN,DARK],0,[(.254,1.853,-.924,.924,.199),
              (.33,1.853,-.924,.924,.199),(z-.091,1.488,-.731,.731,.283)],.013,True)
        box('Deck',GREY,0,0,z-.105,1.52,1.52,.054,.317,.012)
        cover('Foothold',GUN,0,-.919,.339,.56,.063,.106,.022,.009)
        hazard(0,-.953,.338,.39,.061,5)
    for s in SIGNS:
        for d in SIGNS:
            local((0,0,0),d*s*45+(180 if s<0 else 0),'Z')
            # A flared brace on each diagonal, with an uninterrupted strip over the bevel.
            side('Lock block',GREY if t==1 else WHITE,0,.432,
                [(-1.151,.287),(-1.153,.367),(-a,z-.036),(-.696,z-.036),(-.696,.288)],.026,True)
            rake(0,-1.138,.367+(z-.403)*.04,-a-.017,z-.036-(z-.403)*.06,.204 if t<3 else .252)
            if l!=2:
                face('Brace gasket',RUB,0,-1.156,.329,.248,.046,.012)
                face('Brace light',LED,0,-1.159,.329,.162,.017)
                slits(0,-.776,z-.036,.213,.104,2)
                if not l:
                    for u in SIGNS:dot('Pin',DARK,(u*.156,-.792,z-.033),.019,n=6)
        local((0,0,0))
        if t>1:
            for k in SIGNS:
                x=s*.829
                y=k*.284
                box('Spaced plate',DARK,x,y,z*.5+.082,.217,.475,z-.377,.051,.017)
                label_side('Relief',RUB,s*.94,y,z*.5+.093,.324,.081,.013)
                if not l:
                    for j in range(4):
                        label_side('Grating',GREY,.943*s,y+(j-1.5)*.077,z*.5+.093,.036,.061)
        if t==3:
            local((0,0,0),s*90,'Z')
            box('Shoulder',ALLOY,0,-.827,z-.148,.731,.278,.233,.068,.018)
            stripes(0,-.828,z-.031,.37,.215,True)
            part('Upper')
    if l==0:
        for s in SIGNS:
            for d in SIGNS:
                for j in range(4):
                    x=s*(.21+.063*j)
                    mark('Gutter',GUN,[(x+u,d*(.731+v),z-.091-v*(z-.421)/.193+.003)
                        for u,v in [(-.017,.033),(.017,.033),(.017,.134),(-.017,.134)]],(0,d,1))
    bearings(z,.645,.57)
    marker('Deck',(0,0,z))


def crown(t,l,z):
    part('Crown')
    r=WIDTH[t-1]
    w=(.59,.693,.779)[t-1]
    n=[24,14,8][l]
    disc('Collar',GUN,(0,0,z),[(0,.555),(.092,.582)],n=n)
    if l!=2:
        disc('Seat band',TEAM,(0,0,z),[(.031,.567),(.064,.577)],n=n)
        if not l:
            for i in range(8):
                local((0,0,z),45*i,'Z')
                cover('Latch',DARK,0,-.567,.066,.13,.044,.087,.018,.005)
                face('Detent',GOLD,0,-.591,.067,.058,.021)
    local((0,0,z))
    # Solid aft spine. The face of each open fork keeps clear of the central rotating graphic.
    box('Bridge',IRON,0,.338,.267,w*1.72,.53,.386,.136,.024,True)
    plate('Cowl',WHITE if t==1 else ALLOY,0,[(.416,w*1.63,.086,.622,.136),
        (.563,w*1.391,.117,.549,.093)],.025,True)
    if l!=2:
        cover('Back strip',RUB,0,.595,.286,w*1.382,.047,.201,.034,.009)
        for s in SIGNS:
            face('Rear marker',TAIL,s*w*.53,.621,.303,.125,.048,.011,False)
            if not l:
                for i in range(3):
                    face('Service seam',GREY,s*(.047+i*.055),.621,.284,.031,.128,.007,False)
        if t>1:
            for s in SIGNS:
                coolant(s*.291,.373,.567,.17,.215,.043,4)
    if t==3:
        plate('Raised bridge',WHITE,0,[(.522,.498,.156,.671,.062),
              (.732,.428,.221,.595,.057)],.015,True)
        if not l:
            for j in range(3):
                mark('Rear step',GOLD,[((j-1)*.087+u,.674-v*.076,.522+v*.21)
                     for u,v in [(-.025,.29),(.025,.29),(.025,.75),(-.025,.75)]],(0,1,.35))
        for s in SIGNS:
            box('Bridge trim',GUN,s*.301,.536,.564,.122,.308,.213,.037,.012)
            label_top('Bridge stripe',TEAM,s*.301,.532,.674,.061,.211)
        label_top('Insignia backing',DARK,0,.408,.735,.346,.295,.044)
        badge(0,.27,.736,.546,.736,.274)
    else:
        label_top('Insignia backing',DARK,0,.335,.566,.346,.319,.044)
        badge(0,.194,.567,.477,.567,.274)
    for s in SIGNS:
        x=s*(r+w+.017)/2
        b=w-r-.017
        h=.55+.039*(t-1)
        fore=(-.463,-.502,-.521)[t-1]
        if l==2:
            box('Mantle',WHITE,x,-.041,.315,b,.852,.483,.062)
            label_top('Band',TEAM,x,-.049,.559,b*.54,.619)
            if t==3:
                box('Wing',ALLOY,s*.701,.217,.61,.188,.346,.194,.042)
                label_top('Wing band',TEAM,s*.701,.213,.709,.123,.164)
            continue
        plate('Knee',GUN,x,[(.074,b*.85,fore+.068,.341,.084),
             (.213,b,fore,.429,.104),(.365,b-.009,fore+.038,.419,.082)],.015)
        plate('Armour',[GREY,WHITE,WHITE,GUN,WHITE],x,[(.201,b+.016,fore-.01,.44,.074),
              (.339,b+.016,fore-.01,.44,.075),(.443,b+.008,fore+.018,.43,.076),
              (h,b-.014,fore+.155,.37,.064)],.02,True)
        rake(x,fore+.033,.456,fore+.143,h-.011,b*.566)
        start=fore+.161
        stripes(x,(.235+start)/2,h,b*.566,.235-start)
        dial(s*(w+.011),-.139,.311,.137,TEAM)
        cover('Front vent',IRON,x,fore-.018,.295,b*.621,.042,.104,.013,.006)
        face('Corner light',LED,x,fore-.041,.31,b*.411,.035,.007)
        if not l:
            for j in range(3):
                label_side('Louvre',IRON,s*(w+.011),.096+.068*j,.347,.038,.109,.01)
            rivets(x,-.051,h,b-.09,.539,.014)
            box('Latch bar',DARK,x,.281,h+.004,b*.7,.041,.021,.007,.004)
            slits(x,.288,h+.016,b*.481,.026,1,SILVER)
        if t==3:
            # T3 outriggers step back and cap the rear shoulders.
            plate('Wing',GREY,s*.701,[(.374,.266,-.012,.451,.042),(.537,.244,.004,.452,.055),
                (.71,.174,.083,.381,.041)],.017,True)
            label_top('Shoulder tip',WHITE,s*.701,.231,.712,.13,.239,.021)
            stripes(s*.701,.213,.713,.113,.136,True)
    part('Crown')
    marker('Badge',(0,.408,z+.738) if t==3 else (0,.335,z+.568))


def leaf(t,l,z):
    part('Leaf')
    local((0,OFFSET[t-1],z+.284))
    r=WIDTH[t-1]
    # A single continuous centre line, twin tracks, then a split outer shell around a broad centre.
    box('Inlay',DARK,0,.011 if t==1 else -.006,0,2*r,.352 if t==1 else .318,.313,.055,.013)
    tracks=([0],[-.143,.143],[0])[t-1]
    for x in tracks:
        w=(.16,.122,.277)[t-1]
        top=w*.436
        if l==2:
            box('Fore line',GUN,x,-.398,0,w,.849,2*top)
            label_top('Chrome',ALLOY,x,-.431,top+.004,w*.573,.668)
            face('Mark',GOLD,x,-.824,0,w*.552,top*.78)
        else:
            side('Fin',IRON,x,w,[(-.812,-top),(-.812,top),(-.124,top*1.213),(-.068,-top*1.182)],.009,True)
            mark('Glint',ALLOY,[(x+i*w,-.812+u*.688,top*(1+u*.213)+.003)
                for i,u in [(-.29,.012),(.29,.012),(.29,.874),(-.29,.874)]],(0,0,1))
            cover('Enamel nose',GREY,x,-.756,0,w*1.23,.15,top*2.31,.032,.009,True)
            face('Inlay',RUB,x,-.833,0,w*1.025,top*1.873,.021)
            face('Cinder',TAIL,x,-.836,0,w*.647,top*.682,.01)
            if not l:
                label_top('Glint',SILVER,x,-.755,top*1.155+.003,w*.728,.067,.012)
                for i in range(2):
                    cover('Band',DARK,x,-.343-i*.046,0,w*1.09,.025,top*2.45,.023,.005)
        if t==3:
            for s in SIGNS:
                box('Prong',GREY,.221*s,-.324,0,.102,.627,.154,.029,.012,True)
                label_top('Prong stripe',TEAM,.221*s,-.386,.08,.057,.383)
                face('Prong trim',GUN,.221*s,-.64,0,.089,.119,.013)
    plate('Shield',WHITE if t==1 else GREY,0,
          [(-.131,r*1.874,-.276,.128,.057),(.099,r*1.874,-.276,.128,.057),
           (.18,r*1.674,-.173,.109,.055)],.016,True)
    pips(t,0,-.054,.18,min(.317,r*1.422),.102)
    if l!=2:
        for s in SIGNS:face('Slot',GUN,s*r*.63,-.279,.051,.028,.057)
    marker('Accent',(0 if t!=2 else tracks[0],-.836,0))
    if t==2:marker('AccentR',(tracks[-1],-.836,0))


def build(code,t,l):
    z=HEIGHT[t-1]
    base(code,t,l,z)
    crown(t,l,z)
    leaf(t,l,z)
