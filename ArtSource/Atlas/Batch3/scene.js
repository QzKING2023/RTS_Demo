const T=THREE, V=(x,y,z)=>new T.Vector3(x,y,z);
async function unpack(){
 const bytes=Uint8Array.from(atob("DATA_GZ"),x=>x.charCodeAt(0));
 const gzip=new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'));
 const ships=await new Response(gzip).json();
 window.aircraft=ships[0].aircraft||{};delete ships[0].aircraft;
 return ships
}
function stage(canvas){
 const renderer=new T.WebGLRenderer({canvas,alpha:true,antialias:true,preserveDrawingBuffer:true});
 renderer.setClearColor(0,0);
 const scene=new T.Scene(),camera=new T.OrthographicCamera(-1,1,1,-1,.01,130);
 scene.add(new T.HemisphereLight(0xf1f8ff,0x849baf,1.66));
 for(const [c,p,x,y,z] of [[0xfff4e1,2.05,4,7,2],[0xd0eeff,1.42,-5,2,-4],[0xffffff,.35,2,1,-4]]){
  const l=new T.DirectionalLight(c,p);l.position.set(x,y,z);scene.add(l)
 }
 const draw=(w,h,span,dir,center,up=[0,1,0])=>{
  if(canvas.width!==w||canvas.height!==h)renderer.setSize(w,h,false);
  const a=span/2,b=a*h/w;
  Object.assign(camera,{left:-a,right:a,top:b,bottom:-b});
  camera.up.set(...up);camera.position.copy(V(...dir).normalize().multiplyScalar(40).add(V(...center)));
  camera.lookAt(...center);camera.updateProjectionMatrix();renderer.render(scene,camera)
 };
 return {renderer,scene,camera,draw}
}
function ship(m){
 const root=new T.Group(),parts={},mats={};
 root.userData.data=m;
 for(const [name,{pivot,parent}] of Object.entries(m.groups)){
  const part=new T.Group();part.name=name;parts[name]=part;
  part.position.set(...pivot);
  if(parent)part.position.sub(V(...m.groups[parent].pivot));
  (parent?parts[parent]:root).add(part)
 }
 for(const [name,k,vs,ind] of m.meshes){
  const g=new T.BufferGeometry();
  g.setAttribute('position',new T.Float32BufferAttribute(vs,3));g.setIndex(ind);g.computeVertexNormals();
  if(!mats[k]){
   const color=new T.Color(...m.colors[k]);
   mats[k]=new T.MeshLambertMaterial({color,flatShading:true});
   if(['Lamp','SeatLight','Beacon'].includes(k))mats[k].emissive.copy(color).multiplyScalar(.55)
  }
  const mesh=new T.Mesh(g,mats[k]);mesh.name=name;parts[m.spec?.partRoles?.[name]||name.split('.')[0]].add(mesh)
 }
 root.userData.pose=(f,transit=false)=>{
  for(const [name,{axis,pose}] of Object.entries(m.groups)){
   if(!axis)continue;
   const phase=transit&&name.startsWith('Service')?0:f;
   if(axis.startsWith('linear')){
    const group=m.groups[name],i=axis.at(-1).toLowerCase(),j='xyz'.indexOf(i);
    parts[name].position[i]=group.pivot[j]-m.groups[group.parent].pivot[j]+pose*phase
   }else parts[name].rotation[axis.toLowerCase()]=pose*phase*Math.PI/180
  }
 };
 root.userData.finish=(color,ink=false)=>{
  for(const [k,material] of Object.entries(mats)){
   const c=material.color.setRGB(...m.colors[k]);
   if((k==='Seat'||k==='SeatLight')&&color)c.set(color);
   if(ink)c.setRGB(.015,.024,.038);
   if(['Lamp','SeatLight','Beacon'].includes(k))material.emissive.copy(c).multiplyScalar(ink?0:.55)
  }
 };
 if(m.delivery)attachDelivery(m,parts,root);
 return root
}
function embarked(m,mode){
 const paired=mode==='selected',factor=paired ? .55 : 1;
 const data=window.aircraft[paired?(m.spec.id===143?'131':'138'):mode==='aft'?'138':mode],air=ship(data);
 air.scale.setScalar(factor);
 const p=m.markers[mode==='138'?'WideStop':'Stop'].position;
 air.position.set(mode==='aft'?0:p[0],p[1]+.022-data.bounds[1][0]*factor,p[2]);
 air.traverse(k=>{if(k.isMesh){k.castShadow=true;k.receiveShadow=true}});
 return air
}
function extents(m,air){
 if(!air)return m.bounds;
 const d=air.position.toArray();
 return m.bounds.map(([a,b],i)=>[Math.min(a,air.scale.x*air.userData.data.bounds[i][0]+d[i]),Math.max(b,air.scale.x*air.userData.data.bounds[i][1]+d[i])])
}

