"""Sliding work decks and telescoping ground jacks for the two high-tier support vehicles."""
from motor import *

# Positions are authored in vehicle space. Crossbeams leave the chassis before the shoes descend.
from roster import legs
def origins(code):
    for k,s,y,x,span in legs(code):
        yield ('Jack'+k,'Hull',(s*x,y,.539))
        yield ('Pad'+k,'Jack'+k,(s*x,y,.265))

def spread(code):
    for k,s,y,x,span in legs(code):
        rig.mounts[0,'Jack'+k].location.x+=s*span
        rig.mounts[0,'Pad'+k].location.z-=.239

def build(code,l):
    big=code==126
    for k,s,y,x,span in legs(code):
        q=x*s
        w=.257 if big else .218
        depth=.394 if big else .326
        edge=.9675 if big else .8795
        part('Hull')
        # Fixed guide. The two moving members have independent rig origins at all distances.
        if l<2:
            box('Frame channel',GUN,s*(edge-.021),y,.533,.138,depth+.018,.228,.021,.009)
            for j in SIGNS:
                box('Channel lip',ALLOY,s*(edge+.017),y+j*depth*.445,.533,.085,.036,.203,.009)
        part('Jack'+k)
        box('Brace rail',IRON,s*(x-.348),y,.537,.735,depth*.589,.133,.009 if not l else 0,.006)
        if not l:
            for j in SIGNS:
                box('Runner',ALLOY,s*(x-.335),y+j*.074,.606,.587,.025,.024,.006)
            label_top('Rail code',GOLD,s*(x-.304),y,.606,.171,.05)
        if l==2:
            box('Sleeve',WHITE,q,y,.513,.188,depth*.787,.241)
            label_top('Alert',GOLD,q,y,.635,.154,.17)
        else:
            box('Rubber sleeve',GUN,q,y,.46,.168,depth*.718,.156,.034,.004)
            plate('Corner block',GREY,q,[(.448,.177,y-.134,y+.134,.031),
                  (.566,.195,y-.15,y+.15,.038),(.62,.152,y-.14,y+.14,.037)],.007,True)
            box('Jack cap',WHITE,q,y,.617,.167,.259,.072,.033,.006)
            label_top('Cap recess',GUN,q,y,.654,.13,.207,.023)
            label_top('Inspection band',GOLD,q,y,.656,.077,.17,.013)
            label_side('Warning panel',GUN,s*(x+.099),y,.514,.229,.077,.011)
            warning(s*(x+.101),y,.514,3,.048)
            if not l:
                for j in SIGNS:
                    dot('Clamp',ALLOY,(q+j*.05,y,.659),.01,n=6)
                    face('Marker',TAIL,q,y+j*.151,.562,.101,.027,.005,j<0)
        part('Pad'+k)
        marker('Shoe'+k,(q,y,.239))
        if l==2:
            box('Foot',GUN,q,y,.284,w,depth,.09)
            box('Post',ALLOY,q,y,.482,.103,.136,.326)
        else:
            box('Pad',RUB,q,y,.273,w,depth,.068,.031,.007)
            plate('Steel heel',DARK,q,[(.286,w-.008,y-depth*.492,y+depth*.492,.044),
                  (.327,w-.067,y-depth*.381,y+depth*.381,.034)],.007)
            box('Sliding block',ALLOY,q,y,.473,.107,.14,.318,.021,.005)
            box('Jack cuff',GUN,q,y,.33,.147,.181,.043,.028,.006)
            label_side('Warning bar',GOLD,s*(x+w*.5+.001),y,.27,depth*.672,.029)
            if not l:
                for j in SIGNS:
                    dot('Retaining pin',SILVER,(q,y+j*depth*.313,.327),.015,n=6)
                label_side('Inset',IRON,s*(x+.054),y,.451,.063,.175)
