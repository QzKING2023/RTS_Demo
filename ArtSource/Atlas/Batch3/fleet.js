// A single offline stream, exact topology from the FBX and 1024 px display copies of the AO channel.
let deliveryBytes;
async function decodeDelivery(){
 const encoded=Uint8Array.from(atob("FBX_STREAM"),x=>x.charCodeAt(0));
 deliveryBytes=await new Response(new Blob([encoded]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer()
}
function attachDelivery(m,parts,root){
 const {lods,mapSize,mapStart,offset}=m.delivery,r=m.spec.radius;
 const bytes=new DataView(deliveryBytes),ao=new Uint8Array(deliveryBytes,mapStart,mapSize*mapSize);
 const rgba=new Uint8Array(4*ao.length);
 for(let i=0;i<ao.length;i++){
  const brightness=Math.round(94+161*ao[i]/255);
  rgba[4*i]=rgba[4*i+1]=rgba[4*i+2]=brightness;rgba[4*i+3]=255
 }
 const pixels=document.createElement('canvas');pixels.width=pixels.height=mapSize;
 const context=pixels.getContext('2d');context.putImageData(new ImageData(new Uint8ClampedArray(rgba.buffer),mapSize,mapSize),0,0);
 const map=new T.CanvasTexture(pixels);map.flipY=false;
 map.generateMipmaps=true;map.needsUpdate=true;
 const colors=m.swatches,cache=new Map(),views=[[],[],[]];
 function gear(k,layer){
  const id=k+'-'+layer;
  if(!cache.has(id)){
   const slot=k%16,edge=k>=32;
   const mat=new T.MeshLambertMaterial({
    color:new T.Color(...colors[slot]),map:layer===0?map:null,

   });
   mat.userData={slot,edge};cache.set(id,mat)
  }
  return cache.get(id)
 }
 for(const [level,table] of lods.entries()){
  for(const {start,count,name,pivot} of table){
   const xyz=new Float32Array(count*3),normal=new Float32Array(count*3),uv=new Float32Array(count*2);
   const batches=new Map();
   for(let i=0;i<count;i++){
    const v=(start+i)*20;
    xyz[i*3]=(bytes.getFloat32(v,true)-pivot[0])*r;
    xyz[i*3+1]=(bytes.getFloat32(v+8,true)-pivot[2])*r;
    xyz[i*3+2]=-(bytes.getFloat32(v+4,true)-pivot[1])*r;
    normal[i*3]=bytes.getInt8(v+12)/127;normal[i*3+1]=bytes.getInt8(v+14)/127;normal[i*3+2]=-bytes.getInt8(v+13)/127;
    uv[i*2]=bytes.getUint16(v+16,true)/65535;uv[i*2+1]=bytes.getUint16(v+18,true)/65535;
    if(i%3===0){
     const k=bytes.getUint8(v+15);
     if(k!==bytes.getUint8(v+35)||k!==bytes.getUint8(v+55))throw Error('Mixed paint '+m.spec.id+'/'+name);
     if(!batches.has(k))batches.set(k,[]);
     batches.get(k).push(i,i+1,i+2)
    }
   }
   const g=new T.BufferGeometry(),idx=new Uint32Array(count),mats=[];let cursor=0;
   g.setAttribute('position',new T.Float32BufferAttribute(xyz,3));
   g.setAttribute('normal',new T.Float32BufferAttribute(normal,3));g.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
   for(const [k,indices] of batches){
    idx.set(indices,cursor);g.addGroup(cursor,indices.length,mats.length);cursor+=indices.length;
    mats.push(gear(k,level))
   }
   g.setIndex(Array.from(idx));
   const mesh=new T.Mesh(g,mats);mesh.name=name+' / LOD'+level;
   mesh.visible=level===0;views[level].push(mesh);parts[name].add(mesh)
  }
 }
 root.userData.grade=level=>views.forEach((objects,i)=>objects.forEach(mesh=>mesh.visible=i===level));
 root.userData.finish=(seat,ink)=>{
  for(const mat of cache.values()){
   const {slot,edge}=mat.userData;
   mat.color.setRGB(...colors[slot]);
   if(seat&&(slot===7||slot===10))mat.color.set(seat).multiplyScalar(slot===7?.82:1);
   if(edge)mat.color.multiplyScalar(1.18);
   if(ink)mat.color.setRGB(.012,.021,.036);
   mat.emissive.copy(mat.color).multiplyScalar(ink?0:slot===9?.92:slot===10||slot===11?.55:.03)
  }
 };
}
