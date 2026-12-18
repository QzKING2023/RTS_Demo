"""172 and 173. A drawer magazine and a bank of capped cells.
The number of cassettes/positive terminals reads from directly above as well as in profile.
"""
from industrial import *

class Warehouse:
    def __init__(self,tier):
        self.t=tier
        self.deck=.643+.225*(tier-1)
        self.head=.996+.208*(tier-1)

    def profile(self,unit,tier):return (self.deck+.309 if unit==172 else self.head+.208)/2
    def focus(self,unit,tier):return self.profile(unit,tier)-.046
    def lens(self,unit,tier):return (81 if unit==172 else 78)-3*(tier-1)

    def pivots(self,unit):
        parts=[('Foundation',None,(0,0,1)),('Upper','Foundation',(0,0,1))]
        if unit==172:
            return parts+[('Magazine','Upper',(0,0,self.deck))]
        return parts+[('Contact','Upper',(0,0,self.head))]

    def build(self,unit,l):
        bed(1,l,unit)
        marker('Input',(0,.911,.208))
        part('Upper')
        if unit==172:self.mass(l)
        else:self.energy(l)

    def mass(self,l):
        h,t=self.deck,self.t
        plate('Box frame',DARK,0,[(.312,1.788,-.818,.818,.123),
              (h,1.781,-.818,.818,.123),(h+.089,1.674,-.767,.767,.106)],.021,True)
        # The four corners are fixed to the site. The elevator and the goods rise between them.
        for s in SIGNS:
            x=.753*s
            if l==2:
                box('Rail',WHITE,x,0,(h+.586)/2,.316,1.676,h-.066,.071)
                label_top('Seat',TEAM,x,0,h+.269,.258,1.213)
                continue
            box('Outer cage',IRON,s*.804,0,h*.5+.218,.186,1.516,h-.149,.049,.012)
            box('Rail',WHITE,x,0,h+.151,.348,1.684,.229,.063,.019,True)
            stripes(x,0,h+.2655,.266,1.043)
            slits(x,.652,h+.266,.195,.178,3)
            slits(x,-.652,h+.266,.195,.178,3)
            for a in SIGNS:
                plate('Upright',GREY,s*.754,[(.326,.296,a*.707-.172,a*.707+.172,.057),
                      (h+.077,.274,a*.707-.143,a*.707+.143,.044)],.014,True)
                face('Receiver',GUN,s*.751,a*.846,h+.142,.223,.15,.028,a<0)
                face('LED',ION,s*.751,a*.849,h+.155,.146,.044,.009,a<0)
                if not l:
                    label_side('Flange',GUN,s*.932,a*.614,h+.152,.134,.141,.011)
                    dot('Latch',SILVER,(s*.936,a*.614,h+.152),.046,'X',6,s)
                    side('Keeper',ALLOY,.891*s,.081,[(a*.437,.341),(a*.586,.341),
                         (a*.586,h+.066),(a*.437,h+.066)],.008)
            label_side('Shutter',RUB,s*.901,0,h*.5+.213,.828,h-.292,.072)
            for j in range(t):
                z=.504+j*.228
                label_side('Cassette',GREY,s*.904,0,z,.774,.176,.031)
                label_side('Caution bar',GOLD,s*.907,0,z,.463,.043)
                if not l:
                    for a in SIGNS:label_side('Slot',IRON,s*.908,a*.301,z,.048,.106)
        for a in SIGNS:
            for j in range(t):
                z=.484+.225*j
                if l==2:
                    face('Tray',ALLOY,0,a*.829,z,1.14,.146,front=a<0)
                    continue
                cover('Goods drawer',GREY,0,a*.833,z,1.093,.122,.218,.03,.013)
                face('Inset',GUN,0,a*.896,z,.947,.143,.029,a<0)
                face('Grip',ALLOY,0,a*.899,z+.019,.387,.048,.011,a<0)
                if not l:
                    for s in SIGNS:
                        face('Amber clip',GOLD,.382*s,a*.9,z,.056,.09,.011,a<0)
                        face('Lock',RUB,.287*s,a*.901,z,.047,.037,front=a<0)
        box('Lift neck',GUN,0,0,h+.135,1.042,1.338,.26,.094)
        part('Magazine')
        box('Tray head',IRON,0,0,h+.104,1.163,1.611,.138,.063,.013,True)
        pitch=1.554/t
        for j in range(t):
            y=(j-(t-1)/2)*pitch
            length=pitch-.033
            if l==2:
                box('Cargo',GREY,0,y,h+.221,1.084,length,.173)
                label_top('Cover',GUN,0,y,h+.311,.801,length-.065)
            else:
                box('Cargo',GREY,0,y,h+.219,1.104,length,.182,min(.105,pitch*.139),.019,True)
                label_top('Packing lip',SILVER,0,y,h+.312,.886,length-.064,.079)
                label_top('Cover',GUN,0,y,h+.315,.847,length-.102,.058)
                if not l:
                    for s in SIGNS:
                        label_top('Lock',GUN,s*.489,y,h+.313,.062,.59*length,.012)
                        for a in SIGNS:label_top('Clip',GOLD,s*.49,y+a*.212*length,h+.316,.039,.088*length)
                if t==1:
                    for s in SIGNS:
                        label_top('Transport seam',ALLOY,0,y+s*.478,h+.319,.494,.033,.01)
                        for a in SIGNS:
                            dot('Lock',GREY,(s*.358,y+a*.595,h+.319),.026,n=6)
            ingot(0,y,h+.321,(.693,.496,.342)[t-1])
        if not l:
            hazard(0,-.81,h+.108,.684,.072,7)
        marker('CargoLatch',(0,-.783,h+.26))

    def energy(self,l):
        h=self.head
        n=(20,12,8)[l]
        # Each new level re-packs the same square pad instead of scaling the entire building.
        cells=[[(0,0,.643)],[(-.409,0,.399),(.409,0,.399)],
               [(0,.437,.404),(-.436,-.341,.404),(.436,-.341,.404)]][self.t-1]
        plate('Converter block',DARK,0,[(.307,1.784,-.884,.884,.192),
              (.459,1.773,-.877,.877,.174),(.553,1.662,-.809,.809,.159)],.022,True)
        for s in SIGNS:
            # Top and side stripes continue over the cap retainers.
            if self.t==1:
                x=s*.753
                plate('Terminal guard',WHITE,x,[(.339,.411,-.604,.604,.088),
                      (.693,.396,-.554,.554,.077),(.914,.304,-.366,.366,.052)],.02,True)
                stripes(x,0,.914,.237,.575)
                for a in SIGNS:
                    label_side('Fuse',IRON,s*.958,a*.274,.543,.299,.174,.027)
                    label_side('Bus',GOLD,s*.961,a*.274,.543,.195,.047)
            elif self.t==2:
                box('Terminal guard',WHITE,0,s*.656,.699,1.537,.371,.531,.103,.022,True)
                stripes(0,s*.656,.9645,1.204,.297,True)
                face('Vent',GUN,0,s*.844,.698,1.161,.27,.061,s<0)
                if not l:
                    for j in range(7):face('Slat',ALLOY,(j-3)*.146,s*.848,.702,.076,.173,.014,s<0)
            else:
                x=s*.683
                plate('Terminal guard',WHITE,x,[(.467,.498,.122,.828,.081),
                      (.962,.474,.159,.799,.079),(1.18,.381,.186,.723,.061)],.03,True)
                stripes(x,.451,1.18,.296,.419)
                label_side('Breaker',IRON,s*.928,.471,.741,.424,.242,.047)
                for j in range(3):label_side('Element',GOLD,s*.931,.356+.112*j,.741,.059,.169)
            if l!=2:
                lamps(0,s*.866,.434,.713,.139,ION,s>0)
                if not l:
                    for a in SIGNS:
                        face('Cooler',IRON,s*.51,a*.887,.417,.204,.126,.017,a<0)
                        for j in range(3):face('Slat',ALLOY,s*(.448+.06*j),a*.891,.415,.027,.079,front=a<0)
                    if self.t==1:
                        for a in SIGNS:
                            pipe([(.597*s,.611*a,.463),(.572*s,.632*a,.655),
                                  (.381*s,.637*a,.784),(.275*s,.531*a,.785)],.033,GOLD)
                    elif self.t==2:
                        for a in SIGNS:
                            pipe([(.683*s,.656*a,.779),(.85*s,.547*a,.781),
                                  (.86*s,.401*a,.66),(.637*s,.256*a,.618)],.043,ALLOY)
                    else:
                        pipe([(.724*s,.332,.992),(.893*s,.117,.909),(.837*s,-.105,.726),
                              (.741*s,-.216,.671)],.038,GOLD)
        for x,y,r in cells:
            c=(x,y,0)
            part('Upper')
            if l==2:
                disc('Cell',[GUN,GOLD,IRON,TEAM,GUN,GUN,GUN],c,
                     [(.432,r),(.569,r),(.699,r*.929),(h-.196,r*.865),(h-.071,r*.966),(h,r*.972)],n=8)
            else:
                disc('Sleeve',[GUN,GREY,DARK,IRON,TEAM,GUN,TEAM,DARK,GUN,GUN],c,
                     [(.422,r*.96),(.557,r),(.627,r),(.681,r*.914),(h-.241,r*.894),
                      (h-.154,r*.936),(h-.113,r*.936),(h-.062,r*.95),(h,r*.959)],n=n)
                for j in range(self.t):
                    z=.641+j*(h-.868)/self.t
                    disc('Charge stripe',[IRON,TAIL,IRON,GUN,GUN],c,
                         [(z-.037,r*.978),(z-.018,r*.989),(z+.056,r*.989),(z+.073,r*.958)],n=n)
                if not l:
                    for j in range(8):
                        local((x,y,0),45*j,'Z')
                        box('Bridge',IRON,r*.967,0,.5*(.537+h-.227),.056,.122*r,h-.764,.012,.006)
                        label_side('Nickel',SILVER,r*.967+.031,0,.5*(.557+h-.227),.062*r,h-.876)
                part('Upper')
            disc('Stud',DARK,c,[(h-.162,r*.783),(h+.095,r*.782)],n=8)
            part('Contact')
            if l==2:
                disc('Jacket',ALLOY,c,[(h-.009,r),(h+.084,r*.947)],n=8)
            else:
                disc('Jacket',[GUN,WHITE,ALLOY,GUN,WHITE],c,
                    [(h-.052,r*.943),(h-.004,r),(h+.061,r),(h+.102,r*.93)],n=n)
                ring('Terminal rim',[IRON,SILVER,ALLOY,GUN],c,[(r*.45,h+.088),(r*.79,h+.088),
                     (r*.771,h+.149),(r*.588,h+.149)],n)
                if not l:
                    for j in range(8):
                        a=j*pi/4
                        dot('Lock',GUN,(x+.851*r*cos(a),y+.851*r*sin(a),h+.105),.041*r,n=6)
            disc('Insulator',GUN,c,[(h+.076,r*.619),(h+.164,r*.576)],n=n)
            dot('Terminal',GOLD,(x,y,h+.167),r*.512,n=n)
            for w,d in ((.732,.231),(.232,.739)):
                label_top('Positive pole',GUN,x,y,h+.171+.002*w,r*w,r*d)
        marker('Connector',(0,0,h+.188))

    def pose(self,unit):
        rig.mounts[0,'Magazine' if unit==172 else 'Contact'].location.z+=.096
