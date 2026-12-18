"""175 · Core Base. Bridge above a recessed service hangar with four lifting pods."""
from architecture import *

pods = [('FL',-1,-1), ('FR',1,-1), ('AL',-1,1), ('AR',1,1)]
pivots = [
    ('Foundation', None, (0,0,5)),
    ('Upper', 'Foundation', (0,0,5)),
    ('Bridge', 'Upper', (0,.42,2.86)),
    ('Mast', 'Bridge', (-1.27,1.21,4.86)),
    ('WestDoor', 'Upper', (-.62,-3.35,1.15)),
    ('EastDoor', 'Upper', (.62,-3.35,1.15)),
] + [(key, 'Upper', (3.48*s,3.52*t,1.92)) for key,s,t in pods]
focus_z = .496
magnification = 1.00


def build(l):
    if l == 2:
        tactical()
        return
    close = l==0
    part('Foundation')
    # Deep recess for the engineer bay. The floor slopes down to the ground in front.
    box("Heel", GUN,0,1.77,.293,8.38,5.43,.586,.98)
    box("Jacking skirt", DARK,0,1.826,.568,8.71,5.443,.492,.81,.063)
    box("Service floor", IRON,0,-2.69,.093,3.68,3.60,.186,.15)
    for s in SIGNS:
        box("Side runner",GUN,2.794*s,-1.42,.389,2.887,3.718,.767,.379)
    side("Apron", GREY,0,2.67,[(-4.86,.006),(-4.38,.006),(-4.38,.19),(-4.57,.19)])
    label_top("Gate bed", DARK,0,-2.78,.192,2.59,3.57,.081)
    for s in SIGNS:
        x=.831*s
        label_top("Guide", GUN,x,-2.79,.197,.42,3.54)
        label_top("Guide", ALLOY,x,-2.79,.20,.196,3.54)
        if close:
            for k in range(21):
                label_top("Tread plate", IRON,x,-4.488+k*.17,.204,.367,.062)
        label_top("Outboard", GOLD,1.217*s,-3.93,.20,.05,1.19)
    hazard(0,-4.423,.2,.948,.147,5,top=True)
    marker("Dispatch",(0,-4.83,.04))
    for s in SIGNS:
        for t in SIGNS:
            x,y=s*3.457,t*3.507
            box("Landing pad",RUB,x,y,.164,2.48,2.477,.328,.573,.053,True)
            box("Shoe",DARK,x,y,.426,2.604,2.661,.348,.584,.053,True)
            box("Strut",IRON,x,y,.828,2.09,2.08,.7,.454)
            box("Jack band",ALLOY,x,y,.754,2.124,2.119,.135,.444)
            if close:
                for k in [-1,0,1]:
                    box("Toe",GUN,x+k*.386,y+t*1.32,.408,.24,.08,.303,.028,.02)
                    box("Toe",GUN,x+s*1.307,y+k*.392,.408,.08,.24,.303,.028,.02)
                for u in SIGNS:
                    disc("Damper",GUN,(x+s*.677,y+u*.52,.555),[(0,.19),(.5,.19)],n=8)
                    label_side("Strip",ALLOY,x+s*1.313,y+u*.61,.452,.091,.158)

    part('Upper')
    # Upper works only bridge the entrance above the header.
    box("Mantle",DARK,0,1.799,1.659,4.28,5.408,2.05,.414,.045)
    box("Cross deck",GREY,0,.027,2.386,7.68,6.847,.616,2.346,.07,True)
    box("Main girders",DARK,0,.61,1.684,7.44,3.037,1.867,.277)
    for s in SIGNS:
        box("Portal wing",IRON,s*1.761,-1.815,1.349,1.013,4.256,1.884,.199)
        box("Door pocket",GUN,s*1.676,-3.19,1.171,.841,1.609,1.91,.1)
        box("Rail",SILVER,s*1.283,-3.64,1.123,.081,.32,1.863,.029)
        box("Jamb",ALLOY,s*1.641,-3.947,1.115,.606,.33,1.917,.082,.032,True)
        face("Box",GUN,s*1.64,-4.115,1.14,.397,1.39,.065)
        for j in range(3):
            face("Tube light",LED,s*1.64,-4.122,.72+j*.43,.131,.354,.022)
        box("Post",DARK,s*1.67,-4.061,.355,.767,.499,.485,.112,.021)
        label_top("Foot",GOLD,s*1.656,-4.22,.601,.364,.06)
        if close:
            for j in range(6):
                box("Recess trim",GUN,s*1.225,-2.987+j*.362,1.17,.066,.052,1.932)
                box("Floor light",TAIL,s*1.202,-2.987+j*.362,.351,.04,.091,.037)
    box("Bay recess",RUB,0,-.939,1.133,2.516,.126,1.99)
    box("Spandrel",IRON,0,-3.625,2.287,4.221,1.337,.481,.236,.044,True)
    face("Bay identification",TEAM,0,-4.301,2.281,1.157,.137,.049)
    for s in SIGNS:
        hazard(s*1.329,-4.298,2.273,1.224,.212,6)
        if close:
            box("Flood",RUB,s*.929,-3.922,2.049,.415,.264,.11,.042,.011)
            face("Flood light",LED,s*.929,-4.06,2.043,.315,.043)
    plate("Entry brow",WHITE,0,[(2.472,4.176,-4.193,-2.728,.224),(2.918,3.694,-3.746,-2.496,.214)],.047,True)
    plate("Entry inset",DARK,0,[(2.478,1.05,-4.206,-3.474,.031),(2.933,1.05,-3.75,-3.376,.031)])
    badge(0,-4.189,2.515,-3.761,2.945,.816)
    for s in SIGNS:
        stripes(1.265*s,-3.232,2.919,.624,.927)
        slits(1.727*s,-3.074,2.918,.113,.556,4)
        if close:
            for j in range(3):
                x=s*(1.063+j*.236)
                mark("Brow intake",GUN,[(x+u,-4.18+v,2.494+v) for u,v in
                     [(-.053,.074),(.053,.074),(.053,.333),(-.053,.333)]],(0,-1,1))
    for s in SIGNS:
        part("WestDoor" if s<0 else "EastDoor")
        x=s*.625
        box("Sliding door",DARK,x,-3.35,1.153,1.239,.176,1.936,0,.019)
        cover("Shutter casing",GREY,x,-3.454,1.175,1.105,.097,1.7,.108,.023)
        face("Glass",RUB,x,-3.508,1.464,.773,.213,.049)
        face("Status strip",ION,x,-3.512,1.469,.615,.067)
        if close:
            for j in range(4):
                face("Rebate",IRON,x,-3.508,.567+j*.163,.846,.031)
            face("Opening lock",ALLOY,x-s*.429,-3.51,1.227,.079,.619)
    flanks(l)
    bridge(l)
    outriggers(l)

def flanks(l):
    part('Upper')
    for s in SIGNS:
        x=s*3.69
        box("Flank",IRON,x,0,1.124,1.735,4.383,1.042,.309,.064)
        box("Slotted side",DARK,x,0,1.707,1.71,4.465,.887,.254,.032)
        plate("Cheek", WHITE, x,[(2.091,1.794,-2.225,2.225,.239),
              (2.355,1.794,-2.225,2.225,.239),(2.881,1.575,-1.921,1.921,.215,-.106*s)],.06,True)
        # Wrap both recognition bands down the outer wall.
        for dy,depth,mat in [(0,1.782,GUN),(-.334,.867,TEAM),(.502,.526,TEAM)]:
            v=.006 if mat==GUN else .012
            section=[(2.811,2.88+v),(4.376+v,2.88+v),(4.589+v,2.35),(4.589+v,2.114)]
            for (a,b),(c,d) in zip(section,section[1:]):
                mark("Shoulder band",mat,[(s*u,dy+k*depth,z) for u,z,k in
                     [(a,b,-.5),(c,d,-.5),(c,d,.5),(a,b,.5)]],(s,0,1))
        box("Sill cap",GUN,x,0,2.078,1.876,4.338,.157,.189,.028)
        for t in SIGNS:
            coolant(x-s*.14,t*1.421,2.878,.963,.846,.091,4)
            box("Cheek liner",GUN,x+s*.857,t*1.463,1.51,.13,.75,1.054,.045)
            for i in range(3):
                box("Service louvres",ALLOY,x+s*.944,t*1.465,1.193+.31*i,.127,.579,.145,.031)
            if not l:
                rivets(x-s*.073,1.311*t,2.879,1.276,.511)
                box("Armature",GREY,x+s*.778,t*.858,1.394,.341,.223,1.438,.057,.019)
                warning(4.643*s,.86*t,1.009,1,.125)
        box("ID recess",GUN,4.567*s,0,1.551,.125,1.432,.826,.036)
        label_side("Underscore",TEAM,s*4.637,0,1.268,1.183,.055)
        stencil(175,s*4.636,-.071,1.629,.41)
        if not l:
            pipe([(s*4.51,-.94,.75),(s*4.687,-.759,.75),(s*4.687,.759,.75),(s*4.51,.94,.75)],.074)
            pipe([(s*4.2,-2.824,1.723),(s*4.443,-2.501,1.723),(s*4.443,-1.66,1.723)],.084)
            for t in SIGNS:
                # Keep pipe bends inboard of the rotor sweep.
                pipe([(s*2.735,t*1.615,2.63),(s*2.735,t*2.132,2.747),
                      (s*2.218,t*2.649,2.747),(s*1.619,t*2.649,2.63)],.082,SILVER)
                box("Cleat",IRON,s*2.064,t*2.66,2.753,.152,.273,.196,.038,.019)
                label_top("Check mark",GOLD,s*2.064,t*2.66,2.854,.075,.16)
            # Rear-facing utility plugs and a step in the maintenance deck.
            box("Battery",DARK,s*.936,4.443,1.529,1.738,.51,1.691,.141,.058)
            face("Service bay",GUN,s*.94,4.703,1.55,1.353,1.273,.184,False)
            for j in range(5):
                cover("Service fin",ALLOY,s*.94,4.745,1.113+.214*j,1.092,.11,.111,.041)
            face("Status",TAIL,s*.948,4.704,.837,.984,.046,0,False)
    box("Backplane",IRON,0,3.799,2.16,3.875,1.515,1.257,.157,.051)
    box("Spine",ALLOY,0,3.676,2.785,3.677,1.676,.283,.246,.064,True)
    for s in SIGNS:
        coolant(s*.826,3.665,2.919,1.373,1.426,.153,6)
        if not l:
            pipe([(s*1.862,3.744,1.362),(s*2.157,3.744,1.654),
                  (s*2.157,3.744,2.212),(s*1.793,3.744,2.52)],.102,GOLD)


def outriggers(l):
    for key,s,t in pods:
        part("Upper")
        x,y=s*3.48,t*3.52
        w=2.67
        box("Landing collar",GUN,x,y,1.132,w,w,.654,.644,.056,True)
        box("Lift jacket", GREY,x,y,1.603,2.641,2.637,.521,.622,.05)
        box("Raised flange",IRON,x,y,1.892,2.588,2.577,.142,.635,.031)
        box("Deck",DARK,x,y,1.945,2.423,2.413,.09,.617)
        for side_axis in [True,False]:
            if side_axis:
                label_side("Seat patch",TEAM,s*4.807,y,1.599,1.061,.27,.058)
                label_side("Recess",IRON,s*4.819,y,1.178,.965,.293,.053)
            else:
                face("Seat patch",TEAM,x,t*4.844,1.601,1.06,.272,.054,t<0)
                face("Light bezel",RUB,x,t*4.862,1.165,1.034,.274,.051,t<0)
                face("Guidance",LED if t<0 else TAIL,x,t*4.868,1.165,.729,.097,.018,t<0)
        if not l:
            for u in SIGNS:
                box("Hinge",SILVER,x+s*1.337,y+u*.53,1.139,.087,.087,.362,.02,.016)
                box("Hinge",SILVER,x+u*.598,y+t*1.336,1.139,.087,.087,.367,.02,.016)
            warning(s*4.823,y,1.17,4,.158)
            for j in range(8):
                a=j*pi/4
                dot("Bolt",ALLOY,(x+cos(a)*1.128,y+sin(a)*1.128,1.995),.04,n=6)
            beacon(x+s*.757,y+t*.749,1.984,.073,.206)
        ring("Pod shroud",[DARK,ALLOY,WHITE,IRON],(x,y,1.98),
             [(.907,-.093),(1.081,-.093),(1.041,.132),(.908,.132)],16 if not l else 12)
        part(key)
        impeller(x,y,2,.892,10,s*t<0)
        marker("Lift"+key,(x,y,.063))

def bridge(l):
    part('Bridge')
    # Setbacks and a wide cantilevered ribbon of glass separate the bridge from a hangar roof.
    plate("Citadel",DARK,0,[(2.58,5.374,-2.908,3.151,.833),
          (2.922,5.295,-2.829,3.072,.83),(3.525,4.21,-2.087,2.756,.754)],.063,True)
    box("Bridge gasket",GUN,0,.261,3.545,4.535,4.698,.331,.712,.044)
    for s in SIGNS:
        side("Strake",ALLOY,s*1.615,.342,[(-2.861,2.897),(-2.061,3.515),(-1.741,3.515),(-1.7,2.702)])
        mark("Daylight",TEAM,[(s*(1.615+u),-2.86+.8*v,2.927+.618*v)
             for u,v in [(-.091,.09),(.091,.09),(.091,.79),(-.091,.79)]],(0,-1,1))
        mark("Rear windows",ION,[(s*u,2.386+.308*v,3.769+.686*v)
             for u,v in [(.06,.38),(1.288,.38),(1.288,.77),(.06,.77)]],(0,1,0))
        if not l:
            box("Upper rail",GUN,s*.77,2.614,4.031,1.444,.149,.076,.033)
            for k in range(3):
                box("Threshold",SILVER,s*(.257+k*.49),2.632,3.767,.07,.125,.537,.025)
    if not l:
        for i in range(11):
            x=(i-5)*.193
            mark("Filter",GUN,[(x+u,-2.823+.742*v,2.943+.603*v)
                 for u,v in [(-.062,.07),(.062,.07),(.062,.72),(-.062,.72)]],(0,-1,1))
    box("Observation sill",ALLOY,0,.24,3.707,4.689,4.717,.176,.825,.044,True)
    plate("Continuous visor",GUN,0,[(3.77,4.262,-1.934,2.374,.721),
          (4.456,4.932,-2.242,2.682,.891)],.022)
    for s in SIGNS:
        # Windows are on the canted front and sides, behind the thick brow.
        for a,b in [(0.06,.777),(.977,1.317)]:
            mark("Glazing",ION,[(s*u,-1.948-.308*v,3.769+.686*v)
                 for u,v in [(a,.335),(b,.335),(b+.102,.77),(a,.77)]],(0,-1,0))
        for i in range(4):
            q=-.98+i*.601
            mark("Side ribbon",ION,[(s*(2.146+.335*v),y,3.768+.686*v)
                 for y,v in [(q,.365),(q+.482,.365),(q+.482,.743),(q,.743)]],(s,0,0))
        box("Aft support",ALLOY,s*1.735,2.193,3.714,.788,1.107,1.84,.173,.046)
        if not l:
            for i in range(3):
                face("Service",GUN,s*1.735,2.753,3.341+i*.182,.498,.087,.016,False)
            for y in [-1.082,.162,1.413]:
                rod("Mullion",IRON,(s*2.136,y,3.765),(s*2.482,y,4.469),.053)
        box("Cooling stack",GREY,s*2.363,1.288,3.292,.805,2.082,1.187,.196,.052)
        box("Heatshield",WHITE,s*2.365,1.514,3.461,.901,1.527,1.346,.185,.045,True)
        coolant(s*2.45,1.474,4.122,.593,1.101,.137,5)
        label_side("Guard",GUN,s*2.824,1.547,3.467,.947,.859,.119)
        for j in range(4):
            label_side("Gills",ALLOY,s*2.829,1.227+.208*j,3.485,.112,.638)
    box("Brow",IRON,0,.219,4.494,5.279,5.228,.273,.966,.047,True)
    plate("Crown",WHITE,0,[(4.586,5.27,-2.376,2.809,.958),(4.738,5.27,-2.376,2.809,.958),
          (5.034,4.533,-2.033,2.465,.769)],.048,True)
    box("Inlaid crest",GUN,0,-.234,5.043,2.746,2.674,.071,.466,.023,True)
    label_top("Seal",DARK,0,-.234,5.081,2.49,2.413,.381)
    badge(.064,-1.434,5.085,.97,5.085,1.91)
    if not l:
        for s in SIGNS:
            label_top("Inlay",ION,s*.433,-1.5,5.086,.707,.046)
            label_top("Inlay",TEAM,s*.432,1.034,5.086,.712,.046)
        rivets(0,-.234,5.082,2.05,1.835,.046)
    for s in SIGNS:
        stripes(s*1.798,-.136,5.035,.621,2.374)
        if not l:
            slits(s*1.789,1.327,5.035,.506,.409,4)
            rivets(s*1.792,-.136,5.035,.471,2.556,.031)
            for i in range(3):
                face("Regulator",IRON,s*(.757+.167*i),-2.384,4.675,.081,.117)
            face("Bridge flood",LED,s*1.295,-2.405,4.49,.384,.067,.015)
    box("Aft array",DARK,.406,1.819,5.13,2.31,.686,.237,.125,.034)
    coolant(.498,1.83,5.24,1.66,.423,.075,3)
    beacon(1.22,2.14,5.042,.082,.278)
    box("Aerial base",IRON,-1.212,1.763,5.132,.869,.879,.228,.157,.036)
    part("Mast")
    box("Aerial spine",ALLOY,-1.292,1.763,5.503,.368,.458,.889,.059,.028,True)
    box("Aerial blade",IRON,-1.281,1.77,6.164,.156,.213,.674,.026,.016)
    box("Lens",TEAM,-1.292,1.517,5.527,.192,.053,.51)
    beacon(-1.281,1.77,6.506,.066,.16)
    disc("Whip",DARK,(-.935,1.865,5.245),[(0,.041),(.889,.03)],n=6)
    disc("Antenna collar",GOLD,(-.935,1.865,5.245),[(0,.066),(.164,.066)],n=6)
    marker("Beacon",(-1.281,1.77,6.666))


def pose():
    for s in SIGNS:
        rig.mounts[0,'WestDoor' if s<0 else 'EastDoor'].location.x+=s*1.245/5
    rig.mounts[0,'Mast'].location.z+=.029
    for key,s,t in pods:
        rig.mounts[0,key].rotation_euler.z=.412*s*t

def tactical():
    part("Foundation")
    # Keep the bay hollow even in silhouette. The doors use the same stroke at all distances.
    box("Skirt",GUN,0,1.644,.453,8.51,5.282,.905,1.094)
    box("Apron",IRON,0,-2.89,.095,2.72,3.922,.19)
    for key,s,t in pods:
        box("Foot",GUN,s*3.48,t*3.52,.523,2.557,2.52,1.046,.6)
    part("Upper")
    box("Mantle",DARK,0,1.49,1.714,4.47,4.96,1.849,.366)
    box("Deck",DARK,0,.602,1.624,7.81,3.044,2.031,.34)
    box("Header",DARK,0,-2.72,2.358,4.43,1.726,.604)
    box("Rear",GREY,0,3.775,1.777,3.722,1.644,2.284,.326)
    box("Spandrel",ALLOY,0,-3.441,2.48,4.114,1.617,.883,.369)
    face("Portal light",TEAM,0,-4.255,2.424,1.986,.229)
    box("Recess",RUB,0,-.998,1.15,2.68,.092,2.12)
    for s in SIGNS:
        box("Side girder",DARK,s*2.872,-1.423,1.624,2.051,1.394,2.031)
        box("Portal",GUN,s*1.774,-2.188,1.213,.93,3.566,2.394,.149)
        box("Cheek",WHITE,s*3.64,0,2.218,1.798,4.389,1.313,.34)
        stripes(3.64*s,0,2.881,1.792,1.791,True)
        label_side("Seat",TEAM,4.546*s,0,2.39,1.681,.81)
        box("Jamb",ALLOY,s*1.652,-3.855,1.188,.59,.58,1.98)
    for key,s,t in pods:
        box("Pod",GREY,s*3.48,t*3.52,1.533,2.634,2.642,1.13,.602)
        face("Seat",TEAM,s*3.48,t*4.851,1.624,1.29,.33,0,t<0)
        part(key)
        impeller(s*3.48,t*3.52,2.106,1.04)
        part("Upper")
    for s in SIGNS:
        part("WestDoor" if s<0 else "EastDoor")
        box("Gate",GREY,s*.623,-3.35,1.15,1.213,.162,1.913)
        face("Window",ION,s*.623,-3.44,1.47,.716,.139)
    part("Bridge")
    plate("Tower",[DARK,GUN,GREY,GUN],0,[(2.511,5.552,-2.811,3.101,.823),
          (3.622,4.393,-2.177,2.697,.66),(4.528,5,-2.236,2.71,.84)])
    face("Glass",ION,0,-2.232,4.176,2.89,.257)
    box("Crown",WHITE,0,.19,4.747,5.112,5.161,.556,.918)
    label_top("Crest",GUN,0,-.232,5.035,2.756,2.698,.46)
    mark("Foundry",GOLD,[(-1.13,-.945,5.044),(-.91,-.945,5.044),(-.342,.196,5.044),(-.56,.196,5.044)],(0,0,1))
    mark("Foundry",CHALK,[(-.746,-.945,5.044),(-.29,-.945,5.044),(.46,.48,5.044),(.006,.48,5.044)],(0,0,1))
    mark("Foundry",CHALK,[(-.017,-.945,5.044),(.887,-.945,5.044),(.476,.152,5.044)],(0,0,1))
    for s in SIGNS:
        stripes(1.806*s,-.18,5.03,.671,2.51)
    box("Aerial base",IRON,-1.281,1.76,5.09,.628,.649,.287)
    part("Mast")
    box("Aerial",ALLOY,-1.281,1.76,5.747,.297,.369,1.531)


profile_z=.659
