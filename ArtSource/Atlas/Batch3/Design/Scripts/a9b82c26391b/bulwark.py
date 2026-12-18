"""142 design name Bulwark. Raised second battery, four-face mast and stern launch bay."""
from yard import Vessel,build,rect
from shipfit import *
def grid(v,z0,y,width=.36,n=3,step=.416):
    box=v.box
    length=n*step+.096
    box('Hull.Cells','Mechanism',0,y,z0,2*width+.224,.144,length,.086,.013)
    box('Hull.Cells','Ink',0,y+.066,z0,2*width+.115,.033,length-.05,.038,.007)
    for s,side in SIDES:
        x=s*(width+.045)/2
        for j in range(n):
            z=z0+(j-(n-1)/2)*step
            v.drum('Hull.Cells','Steel',x,y+.087,z,.412*width,.017,12)
            v.drum('Hull.Cells','Gunmetal',x,y+.097,z,.311*width,.014,12)
            v.marker('VLS.'+side+str(j+1),'Hull',(x,y+.114,z),(0,1,0))
        # Only the center pair opens in the review. All covers retain separate object IDs by row.
        for j in range(n):
            z=z0+(j-(n-1)/2)*step
            key='Bay'+side+str(j+1)
            v.group(key,'Hull',(s*(width+.023),y+.116,z),'Z',[-92,0] if s==1 else [0,92],-s*85 if j==n//2 else 0)
            box(key,'Armor',x,y+.133,z,width,.056,step-.044,.039,.009)
            box(key,'Steel',x,y+.168,z,width-.062,.022,step-.115,.026,.005)
            box(key,'Warning',x-s*width*.27,y+.18,z,.033,.007,step*.433,.009)
        for j in range(n+1):
            box('Hull.Cells','Alloy',s*(width+.066),y+.114,z0+(j-n/2)*step,.057,.037,.094,.009)
    return length
def bulwark():
    v=Vessel(142,'v01','Bulwark',1.6,2.2,.8)
    v.cam.update(orthoHeight=4.33,target=[0,.12,0])
    box,drum=v.box,v.drum
    core(v,[(.081,3.19),(.524,2.538),(.733,1.475),(.768,.5),(.768,-2.432),(.633,-2.963),(.514,-3.066)],.377,.8)
    jets(v,-2.966,.328,-.219,.242)
    tubes(v,.718,-.193,.19,.139,3)
    # Armored stem flows into dogleg bulwarks, leaving the foredeck well clear.
    for s,side in SIDES:
        def sidepoints(arr):return [(s*x,z) for x,z in arr]
        for a,b,c,d in [
          ((.081,3.19),(.524,2.538),(.382,2.478),(.078,2.95)),
          ((.524,2.538),(.733,1.475),(.522,1.402),(.382,2.478)),
          ((.733,1.475),(.799,.739),(.518,.736),(.522,1.402))]:
            v.plates('Hull.Cuirass','Armor',[(.18,sidepoints([(x*.985,z-.05) for x,z in [a,b,c,d]])),(.39,sidepoints([a,b,c,d])),(.443,sidepoints([(x*.94,z-.015) for x,z in [a,b,c,d]]))])
        v.plate('Hull.Cuirass','Seat',sidepoints([(.511,2.347),(.61,1.832),(.534,1.787),(.436,2.312)]),.443,.006)
        box('Hull.Eyes','Lamp',s*.642,.445,1.324,.067,.014,.273,.018)
        box('Hull.Shoulder','Gunmetal',s*.617,.334,.657,.451,.312,1.345,.119,.022)
        box('Hull.Shoulder','Ceramic',s*.641,.428,.69,.408,.189,1.179,.104,.019)
        for z in [.687,.977]:
            box('Hull.Stripes','Seat',s*.642,.361,z,.418,.332,.202,.031,.013)
        box('Hull.Stripes','Seat',s*.754,.133,-.512,.038,.072,3.785,.013)
        box('Hull.Shoulder','Alloy',s*.63,.522,.317,.269,.026,.269,.042,.006)
        vents(v,s*.619,.541,.329,.26,.223,4)
        box('Hull.Engine','Steel',s*.642,.315,-.557,.408,.28,1.036,.075,.016)
        box('Hull.Engine','Gunmetal',s*.846,.306,-.523,.033,.173,.781,.016,.006)
        lettering(v,'Hull.Numeral','142',(s*.864,.307,-.518),(0,0,-s),(0,1,0),.137)
        box('Hull.Engine','Armor',s*.584,.416,-1.239,.474,.227,.452,.065,.013)
        box('Hull.Engine','Gunmetal',s*.655,.342,-2.069,.333,.241,1.297,.076,.019)
        box('Hull.Engine','Alloy',s*.641,.45,-2.102,.289,.129,1.097,.061,.009)
        vents(v,s*.629,.515,-2.046,.214,.603,7)
        box('Hull.Engine','Seat',s*.628,.518,-2.478,.206,.016,.164,.023)
        box('Hull.Engine','Warning',s*.636,.48,-1.537,.163,.067,.055,.016)
        box('Hull.Transom','Lamp',s*.427,.277,-3.058,.143,.051,.026,.009)
        box('Hull.Transom','Steel',s*.428,.402,-2.833,.274,.081,.219,.05,.013)
        # Two small independent gun mounts on outboard galleries.
        aa(v,'Guard'+side,s*.618,.462,-.654,1.014,-s*64)
        stack(v,'Hull.Trunks','Alloy',[(.349,s*.26,-1.037,.346,.587,.068),(.763,s*.254,-1.132,.248,.366,.041)])
        vents(v,s*.254,.766,-1.13,.243,.33,5)
        box('Hull.Trunks','Warning',s*.255,.77,-1.326,.138,.019,.048,.01)
    topsign(v,0,.423,2.783,1.27)
    box('Hull.Bow','Gunmetal',0,.403,2.774,.361,.04,.386,.069)
    gun(v,'Fore',0,.389,2.096,1.27,2,1.007,54)
    stack(v,'Hull.Barbettes','Steel',[(.366,0,1.146,.929,.974,.159),(.688,0,1.187,.805,.814,.142)])
    box('Hull.Barbettes','Armor',0,.672,1.188,.815,.106,.852,.131,.013)
    gun(v,'Upper',0,.726,1.176,1.206,2,.948,54)
    # Tall integrated pyramid with fixed faceted radar faces, not the T2 rotating plank.
    for m,levels in [
        ('Gunmetal',[(.379,0,.01,1.077,1.61,.199),(.586,0,-.009,.973,1.45,.179)]),
        ('Alloy',[(.521,0,-.044,1.023,1.52,.201),(.833,0,-.068,.771,1.204,.183)]),
        ('Armor',[(.683,0,.022,.975,1.276,.186),(.777,0,.004,.937,1.241,.203),(.863,0,-.042,.804,1.113,.174)]),
        ('Glass',[(.854,0,-.063,.778,1.11,.188),(.963,0,-.054,.872,1.174,.202)]),
        ('Ceramic',[(.957,0,-.058,.929,1.255,.227),(.99,0,-.061,.948,1.276,.23),(1.036,0,-.086,.833,1.164,.212)]),
        ('Steel',[(1.014,0,-.205,.582,.716,.146),(1.197,0,-.251,.412,.519,.119)]),
        ('Glass',[(1.174,0,-.25,.489,.553,.121),(1.283,0,-.27,.449,.485,.112)]),
        ('Armor',[(1.281,0,-.272,.477,.523,.119),(1.332,0,-.276,.369,.43,.096)])]:
        stack(v,'Hull.Citadel',m,levels)
    for s,_ in SIDES:
        box('Hull.Citadel','Seat',s*.315,1.038,-.002,.094,.009,.598,.019)
        box('Hull.Citadel','Gunmetal',s*.203,.908,.508,.028,.124,.053,.009)
        box('Hull.Citadel','SeatLight',s*.392,.791,.305,.105,.023,.057,.011)
        box('Hull.Citadel','Mechanism',s*.411,.915,-.13,.059,.11,.038,.011)
        box('Hull.Array','Mechanism',s*.24,1.19,-.238,.063,.246,.054,.009)
        box('Hull.Array','Alloy',s*.177,1.257,-.244,.479,.047,.046,.009)
        box('Hull.Array','SeatLight',s*.405,1.256,-.244,.039,.051,.061,.008)
    drum('Hull.Array','Mechanism',0,1.35,-.264,.126,.063,12)
    drum('Hull.Array','Beacon',0,1.389,-.264,.063,.022,10)
    box('Hull.Director','Gunmetal',0,1.083,.269,.279,.108,.224,.045,.013)
    box('Hull.Director','Lamp',0,1.093,.385,.198,.036,.012,.004)
    grid(v,-2.086,.435)
    box('Hull.Transom','Armor',0,.401,-2.843,.527,.059,.228,.046,.008)
    lettering(v,'Hull.Aft','142',(0,.432,-2.844),(-1,0,0),(0,0,1),.162,'Gunmetal')
    return v
if __name__=='__main__':build(bulwark())
