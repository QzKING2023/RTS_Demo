"""164 and 165. Symmetrical two-fin and three-fin crowns, with an independent lantern."""
from castings import *

def pivots(t):
    return ROOTS+[('Lantern','Upper',(0,0,.784)),('Beacon','Lantern',(0,0,.784))]

def fin(a,t,l):
    big=t==3
    local((0,0,0),a,'Z')
    z=1.635 if big else 1.459
    # Flared elbow and a heavy plate with one continuous stripe across the rake.
    plate('Buttress',[IRON,GREY,GUN,IRON],0,[(.344,.657,-.922,-.334,.122),
        (.685,.631,-.901,-.377,.111),(.906,.497,-.782,-.419,.095)],.018,True)
    plate('Blade',[GUN,DARK,IRON,IRON],0,[(.718,.435,-.706,-.431,.077),
        (z-.289,.489,-.933,-.524,.086),(z-.032,.494,-.933,-.541,.082)],.016,True)
    plate('Counterfacet',[GREY,WHITE,GUN,WHITE],0,[
        (.748,.446,-.79,-.572,.065),(z-.287,.535,-.964,-.63,.084),
        (z,.49,-.957,-.548,.078)],.019,True)
    face('Brow',IRON,0,-.966,z-.152,.331,.132,.029)
    face('Band',TEAM,0,-.969,z-.152,.237,.057,.011)
    rake(0,-.797,.773,-.959,z-.306,.252)
    stripes(0,-.762,z,.269,.368)
    if l==2:return
    rivets(0,-.756,z,.37,.231,.017)
    label_top('Seal',GUN,0,-.628,z+.007,.342,.078,.011)
    for i in range(t):
        label_top('Notch',GOLD,(i-(t-1)/2)*.088,-.628,z+.01,.052,.043)
    cover('Waist',GUN,0,-.911,.558,.434,.058,.158,.033,.011)
    face('Tab',ALLOY,0,-.943,.558,.312,.071,.011)
    face('Cut',RUB,0,-.946,.558,.229,.036,.008)
    if big:
        for s in SIGNS:
            # Thicker silhouette on the outer pair of ribs.
            side('Brace',DARK,s*.265,.091,[(-.787,.732),(-.53,.737),
               (-.586,z-.193),(-.839,z-.193),(-.857,z-.293)],.012,True)
            label_side('Intaglio',IRON,s*.313,-.711,z-.311,.16,.077,.013)
            warning(s*.316,-.711,z-.311,2,.041)
    if not l:
        for s in SIGNS:
            rod('Spline',ALLOY,(s*.212,-.542,.793),(s*.212,-.631,z-.213),.041)
            label_side('Seam',IRON,s*.317,-.618,.607,.192,.096,.013)
            dot('Lock',GOLD,(s*.321,-.618,.609),.03,'X',6,s)
        for j in range(4):
            face('Cooling fin',GREY,(j-1.5)*.064,-.538,z-.166,.029,.125,front=False)

def build(code,t,l):
    big=t==3
    n=[28,16,10][l]
    plinth(code,l,t)
    part('Upper')
    plate('Apron',[GUN,GREY,GUN,DARK],0,[(.236,1.796,-.896,.896,.363),
        (.352,1.796,-.896,.896,.363),(.483,1.512,-.756,.756,.264)],.016,True)
    ring('Lantern seat',[GUN,GUN,GREY,GREY,IRON],(0,0,0),
         [(.317,.435),(.571,.435),(.532,.574),(.424,.644),(.317,.644)],n)
    if l!=2:
        ring('Collar',[IRON,TEAM,DARK,IRON],(0,0,.56),[(.475,-.031),(.55,-.031),(.543,.018),(.475,.018)],n)
        for u in SIGNS:
            for v in SIGNS:
                x,y=u*.703,v*.704
                box('Clasp',IRON,x,y,.349,.369,.387,.208,.081,.012)
                box('Side plate',GREY,x,y,.457,.362,.391,.106,.096,.011)
                if v<0 or not big: stripes(x,y,.511,.202,.31)
                else:impeller(x,y,.512,.143,7,u>0)
                if l==0:
                    label_side('Buckle',RUB,.887*u,y,.371,.182,.077,.013)
                    label_side('Catch',SILVER,.889*u,y,.372,.121,.029,.005)
    else:
        for s in SIGNS:
            box('Forward clasp',WHITE,s*.688,-.703,.384,.371,.375,.229,.066)
            label_top('Colour',TEAM,s*.688,-.703,.502,.21,.271)
    for a in ((60,180,300) if big else (90,270)):fin(a,t,l)
    local((0,0,0))
    plate('Prow',[DARK,WHITE,IRON,WHITE],0,[(.308,.768,-.925,-.564,.065),
        (.415,.757,-.925,-.564,.065),(.627,.654,-.726,-.503,.043)],.015,True)
    rake(0,-.913,.43,-.742,.61,.471)
    pips(t,0,-.619,.629,.398,.122)
    if not l:
        face('Port',GUN,0,-.928,.376,.433,.081,.014)
        hazard(0,-.93,.376,.353,.049,5)
    if not big and l!=2:
        box('Rear sill',ALLOY,0,.722,.451,.77,.344,.25,.074,.014)
        coolant(0,.753,.58,.494,.215,.051)
    marker('Deck',(0,0,.644))
    # Dramatic light and dark bands, with a vertical reveal in the powered pose.
    part('Lantern')
    z=1.539 if big else 1.248
    disc('Column',[IRON,GREY,GUN,IRON],(0,0,0),[(.497,.263),(.753,.292),(.873,.254)],n=8)
    disc('Lantern',[DARK,GUN,GREY,GUN,ALLOY],(0,0,0),[(.765,.278),(.824,.333),
                (z-.137,.333),(z-.058,.365)],n=8)
    for j in range(t):
        h=z-.207-j*.118
        disc('Nest',GREY,(0,0,h),[(-.021,.353),(.011,.353)],n=8)
    disc('Beacon cap',[GREY,WHITE,DARK,WHITE],(0,0,z),[(-.114,.359),(-.035,.378),(.025,.313)],n=8)
    dot('Index',DARK,(0,0,z+.028),.26,n=8)
    if not l:
        for i in range(8):
            a=(i+.5)*pi/4
            dot('Bolt',IRON,(.28*cos(a),.28*sin(a),z+.03),.013,n=6)
    for a in (0,90,180,270):
        local((0,0,0),a,'Z')
        mark('Inward facet',GOLD,[(-.092,-.186,z+.033),(.092,-.186,z+.033),(0,-.111,z+.033)],(0,0,1))
    local((0,0,0))
    marker('Crest',(0,0,z+.051))
    part('Beacon')
    for j in range(t):
        h=z-.163-j*.118
        disc('Ribbon',ION,(0,0,h),[(-.022,.337),(.018,.337)],n=8)
    dot('Status',TAIL,(0,0,z+.035),.091,n=8)
    marker('Glow',(0,0,z+.036))
