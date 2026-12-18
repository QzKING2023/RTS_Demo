"""Unarmed optics, compact planar array and long-wing airborne radar."""
from airframe import *

def pivots(code):
    result=[('Hull',None,(0,0,.214)),('Optic','Hull',(0,-1.032,.129))]
    if code!=130:
        origin=(0,.067,.694)
        result.extend([('Radar','Hull',origin),('Indicator','Radar',origin)])
    for k,s in SIDES:
        result.append(('Tab'+k,'Hull',(s*.982,{130:.194,134:.254,121:.279}[code],{130:.241,134:.244,121:.252}[code])))
    return result

def build(code,l):
    little=code==130
    big=code==121
    part('Hull')
    marker('Keel',(0,-1.032,0))
    marker('Center',(0,0,.214))
    marker('Wreck',(0,.033,.241))
    if l==2:
        body('Spindle',GREY,0,[(-1.207,.183,.21,.314),(-.643,.404,.097,.455),(.262,.452,.092,.426),
            (1.223,.165,.136,.326)],0)
    else:
        body('Spindle',DARK,0,[(-1.142,.245,.249,.332),(-.861,.297,.18,.352),
            (-.634,.381,.122,.429),(-.241,.47,.058,.422),(.283,.441,.068,.395),
            (.713,.291,.133,.366),(1.105,.193,.122,.322)])
        body('Cowl',WHITE,0,[(-1.244,.129,.273,.337),(-.962,.359,.238,.424),
            (-.42,.399,.262,.47),(-.048,.375,.236,.463),(.437,.316,.242,.408),(.854,.228,.189,.354)])
        body('Chin fairing',IRON,0,[(-.811,.319,.136,.298),(-.531,.388,.091,.303),(-.071,.422,.073,.348)])
        cover('Reference slit',GUN,0,-1.189,.311,.194,.144,.063,.022,.004)
        face('Altimeter',ION,0,-1.263,.311,.127,.028,.006)
        if not l:
            for s in (-1,1):
                rod('Vane',ALLOY,(s*.111,-1.139,.307),(s*.176,-.72,.285),.017)
                rod('Pitot',GOLD,(s*.111,-1.284,.314),(s*.111,-1.139,.307),.009,6)
                box('Doppler pod',GREY,s*.192,-.128,.139,.123,.529,.102,.032,.005,True)
                under_hatch(s*.192,-.128,.088,.093,.311)
            label_top('Stripe',TEAM,0,-.346,.474,.185,.06,.009)
    pane(0,-1.013,.391,.282 if little else .324,.659 if little else .553,.149)
    for k,s in SIDES:
        part('Hull')
        if little:
            wingblade(s,[(.132,-.216,.149),(1.603,-.083,.184),(1.735,-.022,.158)],.309,.103)
            aero_light(s,1.726,.071,.335,.269)
            marker('Trail'+k,(s*1.726,.223,.261))
            # Outboard V tail is visually separate from every combat wing.
            canted_fin(code,s,.059,.557,.243,.787,.466,48)
            if l!=2:
                body('Cheek duct',GREY,s*.222,[(-.415,.161,.157,.333),
                    (-.175,.21,.126,.375),(.412,.116,.176,.317)])
                face('Port',GUN,s*.222,-.418,.249,.122,.147,.018)
                face('Lip',ALLOY,s*.222,-.42,.263,.112,.023)
                if not l:
                    for j in range(4):label_top('Outrigger index',GUN,s*.509,-.107+j*.054,.312,.188,.024)
            part('Tab'+k)
            piston(s,.47,.194,.241,.88,.088)
        elif big:
            wingblade(s,[(.134,-.391,.259),(1.011,-.411,.256),(2.051,-.173,.259),
                      (2.184,-.069,.191)],.346,.128)
            aero_light(s,2.17,.051,.351,.322)
            marker('Trail'+k,(s*2.157,.242,.253))
            turbine(s*.589,-.488,.494,.234,.163,'Jet'+k)
            if l!=2:
                deck('Range panel',GREY,s,[(1.066,-.306),(2.02,-.091),(2.028,.013),(1.059,-.112)],.369,.045,.005)
                wing_id(s,1.523,1.876,lambda u:.225*u-.536,lambda u:.131*u-.265,.369)
                for j in range(3):
                    label_top('Recess',IRON,s*(1.217+j*.054),.108,.348,.023,.134)
                if not l:
                    for i in (-1,1):
                        box('Spoiler',GREY,s*(.869+.044*i),-.084,.344,.044,.365,.046,.011,.003)
                        box('Static wick',GUN,s*(1.934+.052*i),.236,.27,.029,.227,.028)
            body('Tail boom',IRON,s*.328,[(-.206,.123,.144,.29),(.271,.149,.143,.36),
                (1.147,.101,.176,.318),(1.328,.073,.241,.297)])
            canted_fin(code,s,.326,.84,.237,.596,.378,19)
            deck('Bridge',WHITE,s,[(0,.894),(.464,.948),(.49,1.146),(.004,1.114)],.32,.062,.006)
            part('Tab'+k)
            piston(s,.803,.279,.252,1.016,.138)
        else:
            wingblade(s,[(.134,-.463,.241),(.612,-.331,.235),(1.675,-.041,.244),
                (1.801,.078,.19)],.335,.133)
            aero_light(s,1.767,.13,.355,.268)
            marker('Trail'+k,(s*1.769,.257,.26))
            deck('Tailplane',GREY,s,[(.021,.712),(.527,1.068),(.49,1.193),(.036,1.101)],.304,.072,.005)
            if l!=2:
                decal('Tail marker',TEAM,s,[(.231,.912),(.338,.988),(.338,1.146),(.228,1.127)],.306)
                body('Side radiator',DARK,s*.303,[(-.533,.18,.131,.349),(-.244,.31,.111,.39),
                     (.256,.22,.102,.354),(.494,.163,.167,.296)])
                face('Inlet',GUN,s*.303,-.535,.264,.143,.107,.016)
                box('Dorsal',WHITE,s*.331,-.096,.394,.223,.579,.089,.039,.006,True)
                wrap(s*.331,-.203,.439,.196,.173,0)
                slotted(s*.331,.014,.439,.137,.11,3)
            part('Tab'+k)
            piston(s,.611,.254,.244,.918,.129)
    part('Hull')
    if not big:exhaust(0,1.251,.211,.122,'Jet')
    else:
        body('Tail fairing',GREY,0,[(.723,.268,.136,.366),(1.084,.24,.126,.361),(1.291,.106,.214,.277)])
        if not l:
            label_top('Tail check',GOLD,0,1.049,.364,.136,.053)
            face('Tail flash',TAIL,0,1.293,.249,.082,.031,.008,False)
    if code==134:fin(code,0,.591,.279,.703,.401)
    if little:
        if l!=2:
            box('Cold sink',GREY,0,.107,.423,.281,.72,.111,.051,.006,True)
            wrap(0,.134,.479,.251,.174,0)
            slotted(0,.344,.479,.179,.163,4)
            badge(0,-.218,.479,.016,.479,.169)
    else:array(code,l,big)
    part('Optic')
    optics(l)

def optics(l):
    y=-1.032
    marker('Sight',(0,y-.186,.101))
    # Z pivot sweeps below the nose, preserving a gap even in the far silhouette.
    if l==2:
        box('Optic',DARK,0,y,.106,.231,.264,.212)
        face('Glass',ION,0,y-.135,.104,.164,.099)
        return
    disc('Gimbal',[GUN,ALLOY,IRON,DARK],(0,y,0),[(.193,.084),(.221,.104),(.264,.092)],n=12)
    cover('Sensor',IRON,0,y,.105,.283,.236,.21,.062,.008,True)
    disc('Objective',[GREY,GUN,ALLOY,DARK,IRON,RUB],(0,y,.106),
         [(.065,.102),(.124,.103),(.147,.094),(.173,.094),(.181,.079)],'Y',10 if l else 16)
    dot('Glass',TEAM,(0,y-.183,.106),.066,'Y',12)
    dot('Spot',ION,(0,y-.184,.106),.039,'Y',10)
    if not l:
        dot('Catchlight',LED,(.018,y-.185,.136),.014,'Y',8)
        for s in (-1,1):
            disc('Trunnion',ALLOY,(0,y,.107),[(s*.115,.072),(s*.158,.069)],'X',10)
            dot('Axis',GUN,(s*.159,y,.107),.046,'X',8,s)
            dot('Nut',GOLD,(s*.16,y,.107),.027,'X',6,s)


def array(code,l,big):
    ctr=(0,.067,0)
    for s in (-1,1):
        side('Truss',GREY,s*.123,.081,[(-.308,.376),(.365,.346),(.229,.544),
            (.178,.648),(-.045,.648),(-.071,.514)],.009,True)
        if not l:
            rod('Brace',ALLOY,(s*.157,-.187,.431),(s*.157,.052,.587),.026)
            rod('Brace',ALLOY,(s*.157,.279,.418),(s*.157,.15,.582),.026)
            dot('Bearing nut',GOLD,(s*.169,.098,.599),.032,'X',8,s)
    disc('Bearing',IRON,ctr,[(.568,.163),(.664,.167)],n=8 if l==2 else 16)
    if l!=2:
        disc('Seal',ALLOY,ctr,[(.608,.18),(.642,.18)],n=12)
        for j in (-1,1):
            label_side('Feed',GOLD,j*.176,.088,.638,.079,.028)
    part('Radar')
    marker('Survey',(0,.067,.913))
    disc('Carrier',GREY,ctr,[(.656,.139),(.705,.174)],n=8 if l else 16)
    if big:
        if l==2:
            disc('Disc',WHITE,ctr,[(.691,.549),(.854,.595)],n=16)
            label_top('Index',TEAM,0,.067,.856,.187,1.035)
        else:
            n=20 if l else 36
            disc('Airborne radar',[DARK,IRON,GUN,ALLOY,WHITE,IRON,WHITE],ctr,[(.679,.301),
                (.723,.564),(.744,.641),(.793,.641),(.812,.608),(.862,.467)],n=n)
            disc('Azimuth cover',WHITE,ctr,[(.853,.469),(.874,.426)],n=n)
            for x,d in [(-.088,.14),(.098,.069)]:
                label_top('Median',GUN,x,.067,.875,d+.043,.731,.015)
                label_top('Scan stripe',TEAM,x,.067,.877,d,.692,.014)
            disc('Azimuth axis',[ALLOY,GREY,IRON,DARK],ctr,[(.863,.154),(.893,.157),(.91,.112)],n=14)
            badge(0,-.016,.91,.143,.91,.142)
            if not l:
                for j in range(24):
                    a=2*pi*j/24
                    rig.space=Matrix.Translation((0,.067,0))@Matrix.Rotation(a,4,'Z')
                    mark('Seam',GREY,[(u,r,.866-(r-.467)*.354) for u,r in
                         [(-.009,.468),(.009,.468),(.017,.597),(-.017,.597)]],(0,1,1))
                    if not j%3:dot('Calibration',DARK,(0,.39,.876),.017,n=8)
                    if not j%6:label_top('Index mark',GOLD,0,.341,.879,.084,.039)
                rig.space=Matrix.Identity(4)
        part('Indicator')
        if l==2:label_top('Lamp',ION,0,-.484,.858,.278,.064)
        else:
            for j in (-1,1):
                for a in range(-2,3):
                    rig.space=Matrix.Translation((0,.067,0))@Matrix.Rotation(pi*(.5+j*.5)+a*2*pi/(20 if l else 36),4,'Z')
                    face('Pulse',ION,0,-.643,.769,.144 if l else .087,.025)
            rig.space=Matrix.Identity(4)
            dot('Power',ION,(0,.067,.913),.029,n=8)
    else:
        cover('Phased array',WHITE,0,.067,.776,1.083,.206,.212,.062 if l!=2 else 0,.008,True)
        for s in (-1,1):
            y=.067+s*.106
            face('Aperture',GUN,0,y,.778,.948,.126,.027,s<0)
            if l!=2:
                for j in range(8):
                    face('Tile',IRON,(j-3.5)*.109,y+s*.003,.778,.092,.09,.009,s<0)
                label_top('Band',TEAM,s*.319,.067,.884,.131,.166,.022)
                if not l:
                    cover('Clasp',DARK,s*.446,.067,.773,.053,.223,.229,.017,.006)
                    label_top('Catch',GOLD,s*.446,.067,.89,.034,.08)
        part('Indicator')
        face('Light bar',ION,0,-.047,.777,.812,.03)
        label_top('Power',ION,0,.067,.885,.32,.057,.01)

