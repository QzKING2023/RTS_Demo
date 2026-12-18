"""115 Hammer and 126 Anvil. Recessed travelling carriages above two or four deployable jacks."""
from motor import *
import outriggers

def dimensions(code):
    return (1.314,.374,1.148,10,2.597) if code==115 else (1.386,.409,1.194,9,2.878)

def pivots(code):
    _,y,z,_,_=dimensions(code)
    return BASE+[('Crown','Hull',(0,y,.781)),('Cradle','Crown',(0,y,z)),
                 ('Spine','Cradle',(0,y,z))]+list(outriggers.origins(code))

def pose(code):
    outriggers.spread(code)
    rig.mounts[0,'Cradle'].rotation_euler.x=radians(-28 if code==115 else -34)
def platform(code,l,b,big):
    w=.457 if big else .395
    x=.739 if big else .682
    trackbed(code,b,x+.5*w-.042,w-.049,7)
    bow(b)
    shoulder(code,b,w,x,-.373,big)
    if l==2:
        box('Controller',IRON,0,-.64,.711,.85,.49,.108)
        label_top('Leading line',TEAM,0,-.586,.767,.617,.071)
        return
    # A recessed service deck separates the pale bow and the raised rear mount.
    lid=.738 if big else .704
    plate('Service lid',DARK,0,[(.653,.91,-b+.386,-.234,.066),(lid,.798,-b+.548,-.26,.072)],.01,True)
    for s in SIGNS:
        q=s*.207
        if big:
            # A continuous recessed centre slit between two long armoured rails.
            plate('Cowl',GREY,s*.229,[(.704,.333,-.821,-.146,.075),
                  (.753,.308,-.754,-.209,.057)],.008,True)
            label_top('Chase',GUN,s*.203,-.48,.755,.153,.436,.029)
            label_top('Thin sash',TEAM,s*.203,-.426,.757,.082,.273,.011)
            if not l:
                for j in range(4):
                    label_top('Heat vent',GUN,s*.335,-.579+.069*j,.755,.053,.043)
                label_top('Index',GOLD,s*.203,-.635,.757,.083,.043)
        else:
            grille(q,-.492,lid,.308,.357,5)
        if not l:
            box('Sill',GREY,s*.403,-.563,lid-.005,.062,.428,.061,.014,.006)
            for j in range(2):
                box('Hood latch',ALLOY,s*.407,-.634+.209*j,lid+.024,.096,.04,.055,.013,.006)
            for j in range(4):
                label_top('Deck rib',IRON,s*.348,.98+j*.053,.66,.069,.022)
        edge=x+.5*w
        cover('Service plate',GUN,s*(edge+.042),.245,.522,.081,.49,.174,.024,.008)
        label_side('Rail',TEAM,s*(edge+.085),.243,.46,.418,.022)
        if not l:
            stencil(code,s*(edge+.086),.239,.545,.098)
            for j in SIGNS:
                dot('Stud',ALLOY,(s*(edge+.087),.241+j*.185,.561),.014,'X',6,s)
        if big and not l:
            box('Plate',IRON,s*.536,.825,.697,.096,.434,.071,.021,.005)
def trunnion(x,y,z,r,l):
    s=1 if x>0 else -1
    if l==2:
        dot('Hinge',GUN,(x+s*.002,y,z),r,'X',8,s)
        dot('Key',TEAM,(x+s*.005,y,z),.58*r,'X',6,s)
        return
    n=16 if not l else 10
    disc('Escutcheon',[IRON,ALLOY,GUN,GUN,GUN],(x,y,z),
         [(-s*.055,r),(s*.032,r),(s*.061,.867*r),(s*.061,.746*r)],'X',n)
    disc('Sector',[TEAM,DARK,TEAM,IRON,IRON],(x,y,z),
         [(s*.059,.683*r),(s*.07,.683*r),(s*.087,.551*r),(s*.092,.399*r)],'X',n)
    dot('Index',GOLD,(x+s*.095,y,z),.221*r,'X',6,s)
    if l:return
    dot('Lock',GUN,(x+s*.098,y,z),.112*r,'X',6,s)
    for i in range(8):
        a=i*pi/4
        dot('Pin',IRON,(x+s*.064,y+.8*r*cos(a),z+.8*r*sin(a)),.012,'X',6,s)
        if i%2==0:
            label_side('Key',GUN,x+s*.095,y+.534*r*cos(a),z+.534*r*sin(a),.032,.032)

def brackets(l,y,z,big):
    # Open cheeks on Hammer. Anvil has a continuous low, swept rear magazine.
    w=.282 if big else .186
    x=.405 if big else .327
    plinth(y,.423 if big else .389,.799,l)
    if l==2:
        box('Bed',IRON,0,y,.839,1.096 if big else .856,.858,.083)
    else:
        plate('Saddle',IRON,0,[(.786,.811,y-.342,y+.324,.092),
             (.843,1.124 if big else .883,y-.444,y+.482,.109),
             (.866,1.08 if big else .852,y-.408,y+.471,.086)],.007,True)
    if big:
        # Faceted, swept back silhouette is recognizable even with the barrel hidden.
        if l==2:
            box('Bustle',GREY,0,y+.547,1.039,1.023,.315,.346)
        else:
            plate('Rear deck',DARK,0,[(.817,.89,y+.39,y+.63,.034),
                  (.927,1.027,y+.392,y+.738,.042),(1.191,.938,y+.419,y+.679,.056)],.014,True)
            face('Rear bevel',IRON,0,y+.734,.936,.739,.084,.017,False)
            for s in SIGNS:
                face('Rear lamp',TAIL,.33*s,y+.742,.937,.174,.034,.007,False)
        # The heavy carrier has a single transverse back with a pair of recessed radiators.
        if l==2:
            box('Transom',WHITE,0,y+.522,1.285,1.152,.437,.196)
            label_top('Transom stripe',TEAM,0,y+.565,1.385,.394,.257)
        else:
            plate('Transom joint',GUN,0,[(1.148,.981,y+.342,y+.713,.051),
                  (1.287,1.233,y+.293,y+.799,.075)],.011)
            plate('Transom',WHITE,0,[(1.251,1.234,y+.312,y+.794,.068),
                  (1.322,1.242,y+.297,y+.789,.072),(1.39,1.113,y+.379,y+.735,.079)],.011,True)
            for s in SIGNS:
                grille(s*.361,y+.558,1.39,.263,.251,5)
                if not l:
                    face('Return lamp',TAIL,s*.436,y+.79,1.296,.153,.022,.008,False)
                    for j in SIGNS:
                        dot('Seat lock',DARK,(s*.194,y+.561+.102*j,1.392),.017,n=6)
            label_top('Strip',GUN,0,y+.556,1.392,.305,.335,.024)
            label_top('Identity',TEAM,0,y+.509,1.395,.263,.172)
            label_top('Identity',TEAM,0,y+.649,1.395,.263,.064)
    for s in SIGNS:
        q=s*x
        tip=y-(.504 if big else .422)
        if l==2:
            side('Slope',WHITE,q,w,[(tip,.854),(y+.59,.854),(y+.403,z+.125),(y-.161,z+.125),(tip,z-.089)])
            label_top('Accent',TEAM,q,y,z+.127,w*.96,.187)
        else:
            side('Articulated cheek',DARK,q,w+.015,[(tip,.912),(tip+.046,.839),(y+.467,.839),
                 (y+.498,1.033),(y+.142,z+.098),(y-.096,z+.113),(tip,z-.115)],.011,True)
            if big:
                plate('Haunch',IRON,q,[(.894,w+.038,y+.068,y+.627,.046),
                     (1.186,w+.023,y+.081,y+.72,.061),(1.276,w-.037,y+.23,y+.576,.024)],.011,True)
                side('Swept cheek',WHITE,q,w,[(tip,.964),(tip+.021,.932),(y+.399,1.003),
                     (y+.616,1.196),(y+.493,z+.146),(y-.165,z+.146),(tip,z-.088)],.014,True)
                label_top('Step',DARK,q,y+.201,z+.148,w-.076,.094,.012)
                label_side('Pale fin',GREY,s*(x+.5*w+.02),y+.319,1.076,.473,.179,.028)
                if not l:
                    for j in range(5):
                        label_side('Louvre',IRON,s*(x+.5*w+.021),y+.299+.049*j,1.084,.022,.111)
                    label_side('Seat key',TEAM,s*(x+.5*w+.023),y+.134,1.028,.111,.033)
            else:
                side('Inclined cheek',WHITE,q,w,[(tip,.947),(y+.282,.947),(y+.32,1.06),
                     (y+.116,z+.136),(y-.128,z+.136),(tip,1.081)],.013,True)
                cover('Skirt',GREY,q,y+.334,.923,w+.019,.312,.109,.024,.006)
                grille(q,y+.408,.978,w-.052,.126,3)
                face('Running light',TAIL,q,y+.492,.931,.097,.037,.006,False)
            cover('Head',GUN,q,tip+.019,1.014,w-.021,.092,.122,.024,.005)
            face('Sight',ION,q,tip-.029,1.014,w-.064,.028,.008)
            h=z+(.146 if big else .136)
            label_top('Band',GUN,q,y,h+.002,w-.023,.19)
            label_top('Seat',TEAM,q,y-.026,h+.004,w-.028,.095)
            label_top('Seat',TEAM,q,y+.056,h+.004,w-.028,.045)
            if not l:
                for j in range(3):
                    label_side('Exhaust',GUN,s*(x+w*.5+.009),tip+.102+.043*j,.986,.023,.052)
                for j in SIGNS:dot('Stud',GUN,(q+j*w*.299,y-.109,h+.002),.011,n=6)
                box('Hinge tag',GOLD,s*(x+w/2+.016),y+.212,.942,.053,.05,.09,.014,.004)
        trunnion(s*(x+w/2),y,z,.163 if big else .139,l)

def moving(l,y,z,tilt,tip,big):
    part('Cradle')
    local((0,y,z),-tilt)
    w=.437 if big else .352
    r=.166 if big else .138
    if l==2:
        cover('Sleeve',DARK,0,-.171,0,w,.721,r*1.794,.034)
        label_top('Stripe',TEAM,0,-.189,r*.9,w*.48,.294)
    else:
        disc('Axle',IRON,(0,0,0),[(-w*.816,.096),(w*.816,.096)],'X',10)
        cover('Guide',IRON,0,-.144,0,w,.568,r*1.787,r*.422,.009,True)
        cover('Carrier',GREY,0,.108,0,w*.911,.203,r*1.55,r*.357,.006,True)
        face('Back cover',DARK,0,.211,0,w*.788,r*1.33,.029,False)
        face('Marker',TEAM,0,.212,0,w*.571,.034,.008,False)
        disc('Jacket',[DARK,ALLOY,IRON,GUN,GUN],(0,0,0),
             [(.254,r),(.454,r),(.512,r*.767),(.571,r*.767)],'Y',12 if not l else 8)
        box('Spine shield',GREY,0,-.142,r*.86,w*.716,.47,.06,.035,.007,True)
        label_top('Fleet stripe',TEAM,0,-.168,r*.86+.032,w*.333,.308)
        if not l:
            for s in SIGNS:
                cover('Recess',SILVER,s*w*.426,-.234,r*.649,.055,.376,.064,.014,.007)
                box('Lock',GOLD,s*w*.422,-.104,r*.699,.066,.047,.046,.009,.004)
            for j in range(3):label_top('Gate',GUN,0,.098+.038*j,r*.776,.145,.017)
    part('Spine')
    local((0,y,z),-tilt)
    marker('Pulse',(0,-tip-.003,0))
    base=.087 if big else .072
    n=[14,10,7][l]
    if l==2:
        disc('Forward line',[DARK,TEAM,IRON,GUN,IRON,IRON,RUB],(0,0,0),[(.388,base*1.327),
              (.714,base*1.327),(.794,base*1.186),(.879,base),(tip-.196,base*.69),(tip,base*.89)],'Y',n)
        return
    disc('Glide',[GUN,TEAM,GREY,IRON,GUN],(0,0,0),
         [(.407,base*1.402),(.641,base*1.402),(.691,base*1.39),(.813,base*1.091)],'Y',n)
    disc('Long line',[IRON,ALLOY,DARK,IRON,GUN],(0,0,0),
         [(.712,base*1.036),(.982,base*1.022),(1.076,base*.849),(tip-.102,base*.646)],'Y',n)
    disc('Index',[GUN,TEAM,DARK,IRON,GUN],(0,0,0),[(tip-.342,.777*base),
         (tip-.284,.772*base),(tip-.229,.77*base),(tip-.16,.778*base)],'Y',n)
    width=base*(2.084 if big else 1.894)
    loft('Bevel',[IRON,DARK,ALLOY,GUN,RUB,IRON],[[(u,-d,v) for u,v in octagon(a*width,b*width,.026)]
         for d,a,b in [(tip-.211,.81,.821),(tip-.168,1,.954),(tip-.023,1,.954),
                       (tip,.842,.808),(tip+.001,.563,.575)]])
    dot('Centre',RUB,(0,-tip-.002,0),base*.533,'Y',n)
    dot('Ring',IRON,(0,-tip-.003,0),base*.44,'Y',n)
    dot('Core',RUB,(0,-tip-.004,0),base*.314,'Y',n)
    if l:return
    for s in SIGNS:
        for j in range(3):
            label_side('Inlay',GUN,s*(width*.5+.001),-tip+.059+.036*j,0,.019,base*.673)
        cover('Rail',GREY,s*base*1.261,-.591,0,.046,.364,.074,.014,.006)
    for j in range(3):
        d=.851+j*.036
        disc('Ferrule',GUN,(0,0,0),[(d,base+.007),(d+.014,base+.007)],'Y',12)
    if big:
        cover('Octagonal cuff',DARK,0,-1.183,0,.156,.177,.163,.042,.008)
        label_top('Index',GOLD,0,-1.18,.083,.052,.101)
def build(code,l):
    b,y,z,tilt,tip=dimensions(code)
    big=code==126
    platform(code,l,b,big)
    outriggers.build(code,l)
    brackets(l,y,z,big)
    moving(l,y,z,tilt,tip,big)
