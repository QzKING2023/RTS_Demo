"""151–153. Twin hulls with a cut-out waterline and a rotating, scalloped fairing."""
from castings import *
from catalog import DRAFT

HEIGHT=(.476,.511,.542)


def pivots(t):
    z=HEIGHT[t-1]
    return ROOTS+[('Crown','Upper',(0,0,z)), ('Cap','Crown',(0,.234,z+.339))]


def hull(code,t,l,z):
    part('Foundation')
    marker('Waterline',(0,0,DRAFT))
    for s in SIGNS:
        x=s*.742
        # Dark, deep fluted keel, a hard nickel water stripe and a white rail.
        if l==2:
            box('Hull',GUN,x,0,.175,.453,1.89,.35,.105)
            box('Rail',WHITE,x,0,.356,.444,1.903,.091,.098)
            label_top('Rail band',TEAM,x,-.017,.405,.285,1.574)
            continue
        plate('Sponson',[IRON,GUN,DARK,GUN,IRON],x,[
             (0,.298,-.695,.671,.091),(.108,.428,-.877,.891,.087),
             (.263,.466,-.957,.93,.106),(.343,.427,-.966,.929,.111)],.017,True)
        box('Belt',ALLOY,x,-.012,.229,.479,1.877,.054,.118,.011)
        box('Raised rail',WHITE,x,-.02,.36,.451,1.899,.093,.104,.016,True)
        for k in SIGNS:
            y=k*.633
            box('End plate',GUN,x,y,.416,.374,.511,.045,.078,.014)
            stripes(x,y,.439,.202,.431)
            if not l:
                rivets(x,y,.44,.27,.31,.017)
                box('Buffer',IRON,s*.944,y,.279,.096,.285,.169,.034,.009)
                label_side('Roller',GUN,s*.994,y,.281,.227,.09,.012)
                for j in range(3):
                    label_side('Bumper seam',GREY,s*.997,y+(j-1)*.064,.281,.027,.084)
        face('Bow stripe',GUN,x,-.968,.308,.195,.057,.012)
        face('Bow trim',LED,x,-.971,.309,.139,.022)
        if not l:
            pipe([(s*.908,-.302,.366),(s*.908,-.26,.449),
                  (s*.908,.26,.449),(s*.908,.304,.366)],.019,GOLD)
            box('Side belt',GUN,s*.958,0,.289,.067,.768,.126,.031,.008)
            label_side('Side stripe',TEAM,s*.995,0,.29,.603,.049,.016)
            for j in range(4):
                label_side('Below water',DARK,s*.954,(j-1.5)*.21,.156,.106,.053,.014)
    part('Upper')
    plate('Cross span',DARK,0,[(.201,1.424,-.556,.582,.142),
        (.303,1.454,-.697,.716,.144),(.376,1.414,-.704,.692,.161)],.024,True)
    if l!=2:
        box('Deck trim',GREY,0,0,.367,1.231,1.482,.06,.142,.009)
        cover('Identification',ALLOY,0,-.727,.317,.504,.093,.178,.027,.011)
        number(code,0,-.776,.312,.093)
        hazard(0,-.666,.401,.411,.083,5,True)
        for s in SIGNS:
            box('Stop',GUN,s*.454,-.725,.324,.191,.219,.112,.034,.012)
            face('Stop lamp',GOLD,s*.454,-.837,.324,.139,.042,.009)
            if not l:
                for j in range(3):
                    face('Rung',ALLOY,s*(.169+.09*j),.715,.33,.045,.064,front=False)
    bearings(z,.611,.543)
    marker('Deck',(0,0,z))


def shells(t,l,z):
    part('Crown')
    local((0,0,z))
    n=[22,14,8][l]
    disc('Swivel',[GUN,DARK,IRON,GUN],(0,0,0),[(0,.546),(.084,.612),(.123,.613)],n=n)
    box('Spine',IRON,0,.077,.17,1.039,1.016,.19,.18,.019)
    if t==3:
        for s in SIGNS:
            box('Stabiliser',DARK,s*.589,.351,.189,.28,.419,.223,.088,.017,True)
            box('Stabiliser plate',WHITE,s*.589,.352,.308,.242,.412,.091,.078,.014)
            stripes(s*.589,.373,.354,.145,.212)
    r=[.281,.212,.189][t-1]
    cols=([0],[-.238,.238],[-.408,0,.408])[t-1]
    reach=(.751,.744,.658)[t-1]
    for i,x in enumerate(cols):
        end=-reach-(.136 if t==3 and i==1 else 0)
        mid=r+.119
        length=.272-end
        if l==2:
            disc('Vault',WHITE,(x,0,mid),[(-.259,r),(abs(end),r)],'Y',8)
            dot('Well',GUN,(x,end-.003,mid),r*.897,'Y',8)
            dot('Band',TEAM,(x,end-.006,mid),r*.58,'Y',8)
        else:
            disc('Vault',[DARK,WHITE,ALLOY,IRON,IRON],(x,0,mid),[(-.264,r*.95),(-.121,r),
                 (-end-.149,r),(-end-.055,.941*r)],'Y',16)
            disc('Cuff',[GUN,GREY,GUN,GUN],(x,end,mid),
                 [(-.135,r*1.051),(-.02,r*1.051),(.014,r*.951)],'Y',16)
            for j,(paint,k) in enumerate([(SILVER,.863),(GUN,.803),(TEAM,.69),(IRON,.523),(RUB,.421)]):
                dot('Enamel medallion',paint,(x,end-.015-j*.002,mid),r*k,'Y',16)
            if not l:
                for j in range(8):
                    a=(j+.5)*pi/4
                    dot('Rosette',ALLOY,(x+.739*r*cos(a),end-.019,mid+.739*r*sin(a)),r*.045,'Y',6)
                face('Tab',ION,x,end-.026,mid,.448*r,.16*r,.022*r)
                disc('Brace',GREY,(x,end,mid),[(-.326,1.023*r),(-.261,1.023*r)],'Y',16)
        # Long identity stripes follow a squared ridge, never the curved shell.
        box('Keel ridge',ALLOY,x,end+length*.541,mid+r*.978,r*.981,length*.747,.077,.054,.014,True)
        stripes(x,end+length*.5,mid+r*.978+.039,r*.655,length*.564)
        if l==0:slits(x,end+length*.824,mid+r*.978+.039,r*.688,.103,3)
        marker('Crest'+str(i+1),(x,end-.026,mid))
    side_x=(.488,.616,.699)[t-1]
    for s in SIGNS:
        x=s*side_x
        side('Cheek',WHITE if t!=2 else ALLOY,x,.253,[(-.529,.115),(-.529,.286),(-.278,.479),
             (.165,.458),(.381,.271),(.381,.135)],.019,True)
        rake(x,-.511,.301,-.286,.475,.135)
        if l!=2:
            dial(s*(side_x+.128),-.177,.278,.127)
            if not l:
                for j in range(4):
                    y=-.139+j*.055
                    label_top('Cheek seam',DARK,x,y,.479-(y+.278)*.021/.443+.003,.147,.027)
                for j in range(3):
                    label_side('Cooling',GUN,s*(side_x+.129),.023+.059*j,.288,.031,.127,.008)
            face('Hatch',GUN,x,-.532,.202,.142,.081,.017)
            face('Lip',GOLD,x,-.535,.203,.091,.034)
    # The rear island has its own telescoping sleeve.
    box('Sleeve',DARK,0,.408,.281,.586+t*.054,.471,.379,.076,.018,True)
    if l!=2:
        box('Sleeve lip',SILVER,0,.414,.459,.619+t*.054,.503,.071,.086,.013)
        for s in SIGNS:
            face('Marker',TAIL,s*.211,.647,.288,.118,.049,.013,False)
    part('Cap')
    local((0,0,z))
    box('Lift',GUN,0,.428,.493,.465,.303,.253,.041,.012)
    plate('Island',WHITE,0,[(.543,.74,.281,.663,.082),
        (.673,.673,.303,.629,.065),(.744,.543,.321,.588,.058)],.016,True)
    pips(t,0,.457,.745,.302,.121)
    if l!=2:
        for s in SIGNS:
            label_top('Lock',GUN,s*.216,.461,.745,.034,.129)
            if t==2:beacon(s*.266,.56,.701,.032,.133)
    if t==3:
        for s in SIGNS:
            side('Dorsal',ALLOY,s*.309,.096,[(.331,.589),(.538,.616),(.649,.905),
                 (.547,.905),(.339,.709)],.019,True)
            label_side('Fin',TEAM,s*.359,.546,.816,.063,.053)
    marker('Badge',(0,.457,.748))


def build(code,t,l):
    z=HEIGHT[t-1]
    hull(code,t,l,z)
    shells(t,l,z)
