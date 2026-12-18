"""117 Depthguard, long foredeck and two-step command house."""
from yard import Vessel,build,rect
from shipfit import *
def depthguard():
    v=Vessel(117,'v01','Depthguard',1.2,1.8,.6)
    v.cam.update(orthoHeight=3.25,target=[0,.179,0])
    box,drum=v.box,v.drum
    core(v,[(.022,2.445),(.298,1.86),(.5,1.18),(.577,.56),(.586,-1.46),(.464,-2.12),(.376,-2.248)],.312,.6)
    jets(v,-2.195,.279,-.164,.189)
    tubes(v,.535,-.138,-.26,.097,3)
    # Faceted wave-cutting hull with open foredeck and a brass stem inset.
    for s,side in SIDES:
        def port(arr):return [(s*x,z) for x,z in arr]
        for a,b,c,d in [
            ((.02,2.438),(.299,1.856),(.197,1.801),(.019,2.223)),
            ((.299,1.856),(.506,1.176),(.39,1.106),(.197,1.801)),
            ((.506,1.176),(.577,.535),(.426,.585),(.39,1.106))]:
            v.plates('Hull.Forecastle','Armor',[(.171,port([a,b,c,d])),(.35,port([(x*.979,z-.023) for x,z in [a,b,c,d]]))])
        box('Hull.Eyes','Lamp',s*.463,.348,.927,.043,.015,.244,.017)
        box('Hull.Sponson','Gunmetal',s*.492,.289,.025,.254,.244,1.268,.072,.018)
        box('Hull.Sponson','Ceramic',s*.5,.386,.122,.241,.13,.997,.057,.017)
        for z in [.257,.462]:
            box('Hull.Bands','Seat',s*.5,.364,z,.249,.182,.152,.022,.009)
        box('Hull.Sponson','Mechanism',s*.618,.27,-.127,.027,.117,.536,.009)
        lettering(v,'Hull.ID','117',(s*.633,.27,-.134),(0,0,-s),(0,1,0),.093)
        box('Hull.Strake','Seat',s*.571,.164,-.471,.03,.05,1.783,.01)
        # Broad side intake and folded exhaust sponsons.
        box('Hull.Outrigger','Armor',s*.505,.296,-1.048,.286,.22,.989,.071,.018)
        box('Hull.Outrigger','Gunmetal',s*.541,.318,-1.171,.223,.201,.631,.055,.012)
        vents(v,s*.535,.42,-1.181,.191,.479,6)
        box('Hull.Outrigger','Warning',s*.511,.415,-.721,.204,.017,.049,.008)
        box('Hull.Boatdeck','Alloy',s*.35,.318,-1.789,.239,.131,.602,.052,.017)
        box('Hull.Boatdeck','Seat',s*.351,.386,-1.767,.146,.009,.396,.032)
        box('Hull.Transom','Beacon',s*.271,.216,-2.244,.102,.032,.02,.005)
        box('Hull.Vanes','Steel',s*.445,.457,-.231,.074,.023,.218,.022)
        # Intake cowl rises either side of the radar pedestal.
        stack(v,'Hull.Trunks','Alloy',[(.277,s*.255,-.823,.29,.701,.065),(.631,s*.269,-.971,.222,.41,.052)])
        vents(v,s*.269,.632,-.971,.203,.363,5)
        box('Hull.Trunks','Warning',s*.269,.641,-.776,.115,.016,.037,.006)
    topsign(v,0,.353,2.04,1.11)
    box('Hull.Bow','Mechanism',0,.335,1.967,.21,.03,.351,.039)
    gun(v,'Main',0,.324,1.346,1.145,2,.891)
    # Narrow upper deck set abaft a projecting navigation gallery.
    for m,levels in [
        ('Gunmetal',[(.317,0,-.044,.864,1.241,.147),(.491,0,-.082,.773,1.128,.122)]),
        ('Armor',[(.444,0,-.02,.825,1.102,.112),(.614,0,-.035,.728,1.018,.11)]),
        ('Glass',[(.603,0,-.032,.742,1.019,.116),(.691,0,-.025,.783,1.086,.147)]),
        ('Ceramic',[(.686,0,-.025,.816,1.117,.139),(.726,0,-.026,.843,1.123,.161),(.754,0,-.031,.773,1.046,.127)]),
        ('Steel',[(.741,0,-.242,.571,.632,.102),(.81,0,-.247,.514,.604,.091)]),
        ('Glass',[(.802,0,-.247,.517,.616,.097),(.876,0,-.237,.564,.651,.113)]),
        ('Armor',[(.875,0,-.23,.586,.688,.108),(.925,0,-.238,.526,.623,.104)])]:
        stack(v,'Hull.Bridge',m,levels)
    for s,_ in SIDES:
        box('Hull.Bridge','Seat',s*.25,.757,.273,.085,.009,.339,.016)
        box('Hull.Bridge','Steel',s*.144,.651,.499,.019,.096,.04,.004)
        box('Hull.Bridge','SeatLight',s*.275,.727,.499,.073,.022,.022,.004)
        box('Hull.Bridge','Gunmetal',s*.193,.928,-.209,.053,.021,.289,.012)
        box('Hull.Bridge','Alloy',s*.38,.65,-.012,.043,.107,.039,.007)
    box('Hull.Optics','Gunmetal',0,.782,.29,.222,.081,.157,.034,.01)
    box('Hull.Optics','Lamp',0,.788,.37,.169,.034,.015,.005)
    drum('Hull.RadarSeat','Gunmetal',0,.956,-.334,.157,.083,14)
    drum('Hull.RadarSeat','Alloy',0,1.009,-.334,.094,.063,12)
    v.group('Radar','Hull',(0,1.035,-.334),'Y',[-360,360],73)
    box('Radar','Gunmetal',0,1.113,-.334,.846,.174,.112,.032,.011)
    box('Radar','Glass',0,1.114,-.273,.725,.12,.027,.011)
    for j in range(9):
        box('Radar','Steel',(j-4)*.078,1.114,-.256,.009,.11,.006,.002)
    for s,_ in SIDES:
        box('Radar','Seat',s*.391,1.113,-.334,.062,.174,.123,.011,.005)
        box('Radar','Beacon',s*.42,1.16,-.304,.018,.031,.061,.006)
    box('Hull.Quarterdeck','Steel',0,.364,-1.665,.579,.145,.764,.093,.013)
    box('Hull.Quarterdeck','Armor',0,.445,-1.665,.537,.073,.705,.089,.015)
    aa(v,'AA',0,.482,-1.71,1.24)
    box('Hull.Transom','Gunmetal',0,.334,-2.105,.444,.031,.122,.027)
    for j in range(3):
        box('Hull.Transom','Alloy',(j-1)*.125,.355,-2.105,.092,.02,.082,.009)
    return v
if __name__=='__main__':build(depthguard())
