"""Three visual arrangements of the same 3 mines, 12 stores and optional frontline core.
Coordinates are cell centers. The blue shelf only illustrates an edge between land and water.
"""
PLANS = [
    ('cluster', [(-3,-3), (0,-3), (3,-3)], (0,3), None),
    ('spread', [(-6,1), (0,-5), (6,1)], (0,1), None),
    ('coast', [(-4,-3), (0,-3), (4,-3)], (0,3), -3.5),
]


def field(plan):
    label,centers,base,edge=plan
    layout=[]
    occupied=set()

    def add(code,x,y):
        size=5 if code==175 else 1
        tiled={(x+i-size//2,y+j-size//2) for i in range(size) for j in range(size)}
        assert not occupied.intersection(tiled)
        occupied.update(tiled)
        water=edge is not None and y<edge
        if water:assert code==172
        if edge is not None:assert all((p[1]<edge)==water for p in tiled)
        layout.append([code,x,y,water])

    for x,y in centers:
        add(107,x,y)
        for i,j in [(-1,0),(1,0),(0,1),(0,-1)]:add(172,x+i,y+j)
    add(175,*base)
    assert len(occupied)==40 and len(layout)==16
    # Reserve two clear rows in front of the ordinary core's doors in every plate.
    for row in (base[1]-3,base[1]-4):
        assert all((x,row) not in occupied for x in range(base[0]-2,base[0]+3))
    assert sum(1 for row in layout if row[3])==(3 if label=='coast' else 0)
    return dict(name=label,edge=edge,buildings=layout)


FIELDS=[field(p) for p in PLANS]


def stage(data):
    """Use a T2 core and the same framing for each Cycles plate."""
    items=[(str(u)+'-2'+('-water' if wet else ''),x,y) for u,x,y,wet in data['buildings']]
    return items,6,56,23.38,(0,0,1.11),(1728,1296)


def survey(bpy,field,cell,pigment,swatch):
    """Thin cell lines and an illustrative waterline for the inspection floor only."""
    floor=bpy.data.objects['Slate']
    collection=floor.users_collection[0]
    def sheet(name,rects,color,height,rough=.69):
        vertices=[]
        faces=[]
        for x0,y0,x1,y1 in rects:
            idx=len(vertices)
            vertices.extend((x*cell,y*cell,height) for x,y in ((x0,y0),(x1,y0),(x1,y1),(x0,y1)))
            faces.append((idx,idx+1,idx+2,idx+3))
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata(vertices,[],faces)
        mesh.materials.append(pigment(name,color,.06,rough))
        collection.objects.link(bpy.data.objects.new(name,mesh))
    edge=field['edge']
    if edge is not None:
        sea=swatch('CoastChannel').lerp(swatch('CoastLagoon'),.43)
        sheet('Water / plan',[(-80,-80,80,edge)],sea,-.00145,.41)
        sheet('Water / edge',[(-80,edge-.069,80,edge)],swatch('CoastFoam').lerp(sea,.42),-.00115)
        sheet('Water / edge breaks',[(i/4,edge-.185,i/4+.139,edge-.167) for i in range(-60,60)],
              swatch('CoastLagoon'),-.00115)
    guide=swatch('AtlasHullBase').lerp(swatch('CoastRim'),.29)
    for reverse in (False,True):
        strips=[(v+.494,-18,v+.506,18) for v in range(-19,20)]
        if reverse:strips=[(b,a,d,c) for a,b,c,d in strips]
        sheet('Building cells',strips,guide,-.00041 if reverse else -.00079)
