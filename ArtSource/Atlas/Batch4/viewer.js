'use strict';
// Geometry and local transforms are exported from the isolated Unity player project.
const T=THREE, $=k=>document.getElementById(k), root=$('stage'), canvas=$('canvas');
const PI=Math.PI, rad=PI/180, V=(...xyz)=>new T.Vector3(...xyz), P=ASSET.palette;
const limit=(x,a,b)=>Math.max(a,Math.min(b,x)), mix=(x,y,a)=>x+(y-x)*a;
const smooth=t=>{t=limit(t,0,1);return t*t*(3-2*t)};
const colors=Object.fromEntries(Object.entries(P).map(([k,v])=>[k,'#'+v]));
const seatKeys=['SeatA1','SeatA2','SeatA3','SeatA4','SeatB1','SeatB2','SeatB3','SeatB4','TurretHighlight'];
function palette(seat){
 const c=k=>new T.Color(colors[k]), blend=(a,b,t)=>a.lerp(b,t);
 const steel=c('WreckageNeutral'),base=c('AtlasHullBase'),rim=c('CoastRim'),ice=c('TurretHighlight');
 const amber=blend(c('AlertDanger'),c('EnergyAccent'),.71),ink=c(seatKeys[seat]);
 return [c('UnitInkOutline'),base,blend(base.clone(),steel,.42),steel,rim,blend(rim.clone(),ice,.59),ice,
      ink.clone().multiplyScalar(.81),amber,c('CoastFoam').multiplyScalar(1.48),ink.multiplyScalar(1.41),
      amber.clone().multiplyScalar(1.35),blend(base.clone(),steel,.19),blend(steel.clone(),rim,.55)];
}
const domLoad=message=>document.querySelector('#load b').textContent=message;
async function binary(text){
 const bytes=Uint8Array.from(atob(text),x=>x.charCodeAt(0));
 const buffer=await new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer();
 const view=new DataView(buffer);
 let at=0;
 const u8=()=>view.getUint8(at++),u16=()=>{const i=at;at+=2;return view.getUint16(i,true)};
 const int=()=>{const i=at;at+=4;return view.getInt32(i,true)},f=()=>{const i=at;at+=4;return view.getFloat32(i,true)};
 const word=()=>{const n=u8(),i=at;at+=n;return new TextDecoder().decode(new Uint8Array(buffer,i,n))};
 const pt=()=>V(f(),f(),f());
 function mesh(){
   const n=int(),p=new Float32Array(n*3),uv=new Float32Array(n*2),ink=new Uint8Array(n),edge=new Uint8Array(n),link=new Uint8Array(n);
   for(let k=0;k<n;k++){
     p[3*k]=f();p[3*k+1]=f();p[3*k+2]=f();uv[2*k]=u16()/65535;uv[2*k+1]=u16()/65535;
     ink[k]=u8();edge[k]=u8();link[k]=u8();
   }
   const count=int(),indices=new Array(count);
   for(let k=0;k<count;k++)indices[k]=u16();
   const g=new T.BufferGeometry();
   g.setAttribute('position',new T.Float32BufferAttribute(p,3));g.setAttribute('uv',new T.Float32BufferAttribute(uv,2));
   g.setAttribute('color',new T.Float32BufferAttribute(new Float32Array(n*3),3));
   g.setIndex(indices);g.computeVertexNormals();g.computeBoundingSphere();
   g.userData={ink,edge,link,rest:p};
   return g;
 }
 function finish(){if(at!==buffer.byteLength)throw Error('网格文件长度不符')}
 return {u8,u16,int,f,word,pt,mesh,finish};
}
function paint(g,paints){
 const {ink,edge}=g.userData, color=g.attributes.color;
 for(let k=0;k<ink.length;k++){
    const c=paints[ink[k]]||paints[3], b=edge[k]===2?1.15:1;
    color.setXYZ(k,c.r*b,c.g*b,c.b*b);
 }
 color.needsUpdate=true;
}
function solid(geom,mat){
 const n=new T.Mesh(geom,mat);n.castShadow=n.receiveShadow=true;return n;
}
const simple=new T.MeshLambertMaterial({flatShading:true,vertexColors:true});
async function machine(spec){
 const read=await binary(spec.model),group=new T.Group(),pivots=[],sockets={},poses={},travel=[];
 const ao=new Image();ao.src='data:image/png;base64,'+spec.ao;await ao.decode();
 const map=new T.CanvasTexture(ao);map.anisotropy=4;
 const closeMat=new T.MeshLambertMaterial({flatShading:true,vertexColors:true,map});
 if(read.int()!==12204)throw Error('版本号不符');
 const n=read.int(),tri=[0,0,0];
 for(let k=0;k<n;k++){
    const name=read.word(),parent=read.int(),position=read.pt();
    const part=new T.Group();part.name=name;part.position.copy(position);
    (parent<0?group:pivots[parent].part).add(part);
    const variants=[0,1,2].map(i=>{
      const g=read.mesh();tri[i]+=g.index.count/3;
      if(i<2&&name.startsWith('Tread')){
        if(new Set(g.userData.link).size!==spec.shoes)throw Error('履带节数不符');
        travel.push({index:i,g,s:name.endsWith('L')?-1:1});
      }
      const item=solid(g,i?simple:closeMat);
      part.add(item);item.visible=i===0;
      return item;
    });
    pivots.push({name,part,variants});
 }
 if(tri.some((q,i)=>q!==spec.counts[i]))throw Error('网格校验失败');
 for(let i=read.int();i>0;i--){
    const name=read.word(),parent=read.int(),obj=new T.Group();
    obj.position.copy(read.pt());pivots[parent].part.add(obj);sockets[name]=obj;
 }
 const modes=read.int(),frames=read.int(),stride=2+7*n;
 for(let k=0;k<modes;k++){
    const key=read.word(),a=new Float32Array(frames*stride);
    for(let i=0;i<a.length;i++)a[i]=read.f();
    poses[key]=a;
 }
 read.finish();
 const straight=spec.straight,R=.575,L=2*straight+2*PI*R,pitch=L/spec.shoes;
 // The Unity mesh's third UV set assigns one link index to each rigid group.
 function path(i,offset){
    const u=(i*pitch+offset+L)%L;
    let a=0,y,z=-.623;
    if(u<=straight)y=u-straight/2;
    else if(u<straight+PI*R){a=(u-straight)/R;y=straight/2+R*Math.sin(a);z+=R*(1-Math.cos(a))}
    else if(u<2*straight+PI*R){a=PI;y=straight/2-u+straight+PI*R;z+=2*R}
    else{a=PI+(u-2*straight-PI*R)/R;y=-straight/2+R*Math.sin(a);z+=R*(1-Math.cos(a))}
    return {y:z,z:-y,a};
 }
 const home=Array.from({length:spec.shoes},(_,i)=>path(i,0));
 function tread(g,d){
    const {rest,link}=g.userData;
    if(g.userData.last===d)return;
    g.userData.last=d;
    const phase=((d%pitch)+pitch)%pitch;
    const tran=home.map((o,i)=>{
      const p=path(i,phase),c=Math.cos(p.a-o.a),s=Math.sin(p.a-o.a);
      return {c,s,dy:p.y-c*o.y+s*o.z,dz:p.z-s*o.y-c*o.z};
    });
    const pos=g.attributes.position,v=pos.array;
    for(let i=0;i<link.length;i++){
      const q=tran[link[i]],j=i*3+1,y=rest[j],z=rest[j+1];
      v[j]=q.c*y-q.s*z+q.dy;v[j+1]=q.s*y+q.c*z+q.dz;
    }
    pos.needsUpdate=true;
 }
 group.position.y=spec.radius;
 let current=-1;
 const quat=new T.Group().quaternion;
 function sample(name,t,lod,move,submerged){
    const a=poses[name],pos=limit(t,0,1)*(frames-1),row=Math.floor(pos),k=row*stride,b=Math.min(row+1,frames-1)*stride,
      f=pos-row,at=i=>mix(a[k+i],a[b+i],f);
    for(let i=0;i<pivots.length;i++){
      const {part,variants}=pivots[i],j=2+7*i;
      part.position.set(at(j),at(j+1),at(j+2));
      part.quaternion.fromArray(a,k+j+3).slerp(quat.fromArray(a,b+j+3),f);
      if(current!==lod)variants.forEach((ob,h)=>ob.visible=h===lod);
    }
    current=lod;
    const s=move?at(0):(submerged?30*pitch*t:0);
    for(const belt of travel)if(belt.index===lod)tread(belt.g,s+(move?belt.s*3.02*at(1):0));
 }
 return {group,spec,sample,sockets,pivots,frames,colors:p=>pivots.forEach(q=>q.variants.forEach(v=>paint(v.geometry,p)))};
}
async function vehicle(row){
 const data=await binary(row.model),root=new T.Group(),body=new T.Group();
 root.add(body);body.position.y=row.radius;body.scale.setScalar(row.radius);
 for(let n=data.int();n>0;n--)body.add(solid(data.mesh(),simple));
 data.finish();
 return {group:root,row,colors:p=>body.children.forEach(q=>paint(q.geometry,p))};
}
const modes={
 operation:['整车动作','Operation','四座三联装主炮独立俯仰。每侧一座双联机炮，两根炮管交替后坐。'],
 drive:['履带与转向','Formation','每组 44 节履带。两侧根据行程和转向差速，镜头跟随车体中心。'],
 work:['车间装配','Assembly','双扇顶盖滑开，横梁带动机械臂进退。转向车尾可查看轨道。'],
 exit:['尾舱放行','Launch','轨迹取自车辆网格与坡道的接触检查。切换车型或拖动时间轴查看离舱姿态。'],
 dive:['跨海剖面','Sealed','收炮封舱，履带贴底。剖面线表示水面与海床，整车可以完全没入水中。'],
 scale:['同屏比例','Formation','同一世界比例下对照 111、115、124 和 108。点选编号可聚焦，双击空白处复位。']
};
const lineup={111:[-7,-4,-15],115:[-7,.25,-15],124:[-7,3.99,-15],108:[8.95,0,-11]};
const modelNames={111:'轻型坦克',115:'机动火炮',124:'轻型防空车',108:'通用工厂',122:'巨像'};

async function main(){
 const renderer=new T.WebGLRenderer({canvas,alpha:true,antialias:true,powerPreference:'high-performance',preserveDrawingBuffer:true});
 renderer.setClearColor(0,0);renderer.shadowMap.enabled=true;renderer.shadowMap.type=T.PCFShadowMap;
 const scene=new T.Scene(),camera=new T.OrthographicCamera(-1,1,1,-1,.01,140);
 scene.add(new T.HemisphereLight(colors.TurretHighlight,colors.CoastStone,1.77));
 for(const [color,intensity,x,y,z,key] of [[colors.CoastSun,2.12,9,18,11,true],[colors.CoastHaze,1.43,-5,9,-12,false],[colors.CoastFoam,.34,3,3,-5,false]]){
    const lamp=new T.DirectionalLight(color,intensity);lamp.position.set(x,y,z);scene.add(lamp);
    if(key){
       lamp.castShadow=true;lamp.shadow.mapSize.set(2048,2048);lamp.shadow.bias=-.00026;lamp.shadow.normalBias=.018;
       Object.assign(lamp.shadow.camera,{left:-17,right:17,top:17,bottom:-17,near:.5,far:55});lamp.shadow.camera.updateProjectionMatrix();
    }
 }
 const floorGroup=new T.Group();scene.add(floorGroup);
 const base=new T.Mesh(new T.PlaneGeometry(150,150),new T.MeshLambertMaterial({color:colors.WreckageNeutral}));
 base.rotation.x=-PI/2;base.position.y=-.027;base.receiveShadow=true;floorGroup.add(base);
 const linePoints=[];
 for(let i=-25;i<=25;i++)linePoints.push(-25,-.021,i,25,-.021,i,i,-.021,-25,i,-.021,25);
 const grid=new T.BufferGeometry();grid.setAttribute('position',new T.Float32BufferAttribute(linePoints,3));
 const gridObj=new T.LineSegments(grid,new T.LineBasicMaterial({color:colors.CoastHaze,transparent:true,opacity:.065,depthWrite:false}));
 floorGroup.add(gridObj);
 // Contact darkening is local to each footprint. Ground grid spacing is one world unit.
 function shadow(x,z,w,d,angle=0){
   const geometry=new T.PlaneGeometry(w,d,36,54);
   const values=[],p=geometry.attributes.position;
   for(let i=0;i<p.count;i++){
      const dist=Math.pow(Math.abs(p.getX(i)*2/w),4)+Math.pow(Math.abs(p.getY(i)*2/d),4);
      values.push(.002,.008,.016,.55*Math.max(0,1-Math.pow(dist,.55))**2);
   }
   geometry.setAttribute('color',new T.Float32BufferAttribute(values,4));
   const shape=new T.Mesh(geometry,new T.MeshBasicMaterial({transparent:true,vertexColors:true,depthWrite:false}));
   shape.rotation.order='YXZ';shape.rotation.set(-PI/2,angle,0);shape.position.set(x,-.014,z);floorGroup.add(shape);
   return shape;
 }
 const contact=shadow(0,0,13,20);
 const models={},cars={},spots={},tags={};
 let active='v03',mode='operation',seat=0,depth=6,vehicleId=115,lod=0,frame=0,playing=false,speed=1;
 let dirty=true,angle=40,tilt=27,zoom=1,view='iso',focus=0,last=performance.now(),w=0,h=0;
 const target=V(0,3,0),pan=V(0,0,0);
 let manualSpan=0,manualTarget=V();
 domLoad('正在读取两版网格与动作');
 await Promise.all(Object.keys(ASSET.revisions).map(async key=>{
    const m=await machine(ASSET.revisions[key]);models[key]=m;scene.add(m.group);
 }));
 await Promise.all(Object.entries(ASSET.vehicles).map(async ([id,data])=>{
   const obj=await vehicle(data);cars[id]=obj;scene.add(obj.group);
   spots[id]=shadow(0,0,data.radius*3.12,data.radius*4.1);
 }));
 function select(group,key){
    for(const el of $(group).querySelectorAll('button'))el.setAttribute('aria-pressed',el.dataset.key===String(key));
 }
 function menu(group,fn){
    $(group).onclick=e=>{
      const btn=e.target.closest('button');if(!btn)return;
      fn(btn.dataset.key);dirty=true;
    };
 }
 function changePaint(no){
    seat=+no;const list=palette(seat);
    for(const m of [...Object.values(models),...Object.values(cars)])m.colors(list);
    $('seat').textContent=seat===8?'公用色':seatKeys[seat].slice(4);
    select('paint',seat);
 }
 for(let i=0;i<9;i++){
   const b=document.createElement('button');b.dataset.key=i;b.style.setProperty('--swatch',colors[seatKeys[i]]);
   b.title=i===8?'公用色':seatKeys[i].slice(4);b.setAttribute('aria-label',b.title);$('paint').appendChild(b);
 }
 for(const [id,label] of Object.entries(modelNames)){
   const b=document.createElement('button');b.hidden=true;tags[id]=b;
   b.textContent=id;
   const span=document.createElement('span');span.textContent='　'+label;b.appendChild(span);b.title=label;
   b.onclick=()=>{if(focus==id){reset();return}focus=Number(id);pan.set(0,0,0);zoom=1;dirty=true;view='iso';angle=35;tilt=25;select('views',view)};
   $('tags').appendChild(b);
 }
 function controls(){
    const m=models[active],b=m.spec.bounds;
    $('length').textContent=(b[1][1]-b[0][1]).toFixed(2);$('width').textContent=(b[1][0]-b[0][0]).toFixed(2);
    $('height').textContent=m.spec.height.toFixed(2);$('version').textContent=m.spec.revision;
    $('step').textContent=active.toUpperCase()+'  /  0'+(Object.keys(modes).indexOf(mode)+1);
    $('title').textContent=modes[mode][0];$('tri').textContent=m.spec.counts[lod].toLocaleString('en-US')+' 三角面';
    $('context').textContent=mode==='operation'&&active==='v02'?'v02 的两座单管机炮位于指挥台前后。按 V 在同一机位查看 v03 的侧置双联装。':
       mode==='drive'&&lod===2?'战术档以简化履带表现轮廓。切换近景或中景可检查独立履带板。':modes[mode][2].replace('44',m.spec.shoes);
    select('lod',lod);select('versions',active);select('modes',mode);select('depth',depth);select('views',view);
    $('product').hidden=mode!=='exit';$('depth').hidden=mode!=='dive';
    $('readout').textContent=mode==='exit'?'车辆 '+vehicleId:mode==='dive'?
     (depth>=m.spec.height?'车顶低于水面 '+(depth-m.spec.height).toFixed(2):'车顶高出水面 '+(m.spec.height-depth).toFixed(2)):
     mode==='scale'?'同一比例　1∶1':mode==='drive'?m.spec.shoes+' 节 × 4 组':mode==='work'?'双扇顶盖  /  双臂':active==='v03'?'4 × 3 主炮　2 × 2 防空':'4 × 3 主炮　2 × 1 防空';
    if(mode==='dive' && active==='v02')$('context').textContent='早期指挥塔高 8 个世界单位。切到 v03，观察新版在相同水深下的露出情况。';
    root.classList.toggle('sea',mode==='dive');floorGroup.visible=mode!=='dive';
    contact.scale.y=active==='v03'?1:.78;
    for(const key in models)models[key].group.visible=key===active;
    for(const key in cars){
       const on=(mode==='scale'&&key in lineup)||(mode==='exit'&&+key===vehicleId);
       cars[key].group.visible=spots[key].visible=on;
       if(on&&mode==='scale'){
          const [x,z,yaw]=lineup[key];
          const c=cars[key].group;c.position.set(x,0,-z);c.rotation.set(0,yaw*rad,0);
          spots[key].position.set(x,-.014,-z);spots[key].rotation.y=yaw*rad;
       }
    }
    for(const key in tags)tags[key].hidden=mode!=='scale';
    dirty=true;
 }
 function point(v){
   focus=0;pan.set(0,0,0);zoom=1;
   if(v==='home'){
     
     v=({operation:'iso',drive:'iso',work:'work',exit:'door',dive:'side',scale:'team'})[mode];
   }
   view=v;
   [angle,tilt]=({iso:[40,27],front:[0,5],side:[90,mode==='dive'?0:4],rear:[180,6],top:[0,89.998],aa:[73,24],door:[151,18],work:[158,63],team:[9,36]})[v];
   select('views',v);dirty=true;
 }
 function reset(){point('home');controls()}
 function play(on){
    playing=on;last=performance.now();
    $('play').setAttribute('aria-pressed',playing);
    $('play').innerHTML='<svg viewBox="0 0 12 12" aria-hidden="true"><path fill="currentColor" d="'+(playing?'M2 1h3v10H2zm5 0h3v10H7z':'M2 1L11 6 2 11Z')+'"/></svg>'+(playing?'暂停':'播放');
    dirty=true;
 }
 function switchMode(newMode){
    mode=newMode;
    frame=({drive:0,operation:0,work:100,exit:210,dive:0,scale:0})[mode];
    reset();
 }
 function toggleVersion(key){active=key;controls()}
 function resize(){
    const a=canvas.clientWidth,b=canvas.clientHeight;
    if(!a||!b)return;
    if(w!==a||h!==b){w=a;h=b;renderer.setPixelRatio(Math.min(devicePixelRatio||1,2));renderer.setSize(w,h,false);dirty=true}
 }
 function frameCamera(){
    const multi=mode==='scale',wet=mode==='dive';
    const top=Math.abs(Math.sin(rad*tilt)),side=Math.abs(Math.sin(angle*rad));
    const rearFocus=mode==='exit'&&view==='door';
    const depthLength=mode==='exit'?20.5:17.65;
    const long=multi?27:depthLength;
    const tall=multi?17.8:Math.max(12,9+Math.min(1,top*1.2)*(depthLength-8.5));
    let width=multi?Math.max(long,Math.abs(Math.cos(angle*rad))*24+side*16):Math.max(11.7+side*7.2,Math.abs(Math.cos(angle*rad))*11.4+side*depthLength);
    let height=tall;
    target.set(multi ? .96 : 0,3.1,mode==='exit'?-1.92:0);
    if(wet){
       target.set(0,depth*.5,0);width=20;height=Math.max(10.7,depth+4.4);
       if(view!=='side')height+=top*12;
    }else if(view==='iso'&&!multi&&mode!=='exit'){
       width=20.5;height=14.45;target.set(0,2.53,0);
    }else if(rearFocus){
       width=20.9;height=12.88;target.set(0,2.04,-2.21);
    }else if(view==='work'){
       width=13.6;height=10.32;target.set(0,2.71,-4.25);
    }
    if(view==='aa'){
       width=6.2;height=4.1;
       if(active==='v03')target.set(3.35,3.29,0);else target.set(0,5.75,1.924);
    }
    if(focus){
       const u=focus===122?models[active].group:cars[focus].group;
       if(focus===122){width=20.5;height=14.45;target.set(0,2.53,0)}
       else {const r=cars[focus].row.radius;width=6*r;height=4.7*r;target.copy(u.position);target.y=.83*r}
    }
    const a=w/h;
    if(!wet&&['side','front','rear'].includes(view))target.y=3.92;
    if(view==='manual')target.copy(manualTarget);
    const span=(view==='manual'?manualSpan:Math.max(width,height*a))/zoom;
    target.add(pan);
    camera.left=-span/2;camera.right=span/2;camera.top=span/(2*a);camera.bottom=-camera.top;
    const yaw=angle*rad,pitch=tilt*rad;
    camera.position.set(Math.sin(yaw)*Math.cos(pitch),Math.sin(pitch),Math.cos(yaw)*Math.cos(pitch)).multiplyScalar(52).add(target);
    camera.lookAt(target);camera.updateProjectionMatrix();camera.updateMatrixWorld();
    const ortho=wet&&view==='side';
    $('gauge').hidden=!ortho;
    if(ortho){
       const y=(q)=>(1-V(0,q,0).project(camera).y)*h/2;
       $('floor').style.top=y(0)+'px';$('water').style.top=y(depth)+'px';
       $('waterFill').style.top=y(depth)+'px';$('waterFill').style.height=(y(0)-y(depth))+'px';
       $('water').firstElementChild.textContent='水面　0';
       $('floor').firstElementChild.textContent='海床　−'+depth;
    }
    if(multi){
       const nodes=[];
       for(const [id,tag] of Object.entries(tags)){
         tag.hidden=focus!==0;
         if(tag.hidden)continue;
         const obj=+id===122?models[active].group:cars[id].group;
         const r=+id===122?4:cars[id].row.radius;
         const p=V(obj.position.x,0,obj.position.z+1.54*r).project(camera);
         const x=limit((1+p.x)*w/2,tag.offsetWidth*.5+5,w-tag.offsetWidth*.5-5);
         let y=limit((1-p.y)*h/2+3,66,h-83);
         tag.style.left=x+'px';tag.style.top=y+'px';
         nodes.push({tag,x,y});
       }
       const used=[];
       for(const a of nodes.sort((a,b)=>a.y-b.y)){
         const overlaps=()=>used.some(b=>Math.abs(b.x-a.x)<(a.tag.offsetWidth+b.tag.offsetWidth)/2+4&&Math.abs(b.y-a.y)<32);
         for(let n=0;n<6&&overlaps();n++)a.y+=32;
         if(a.y>h-78){a.y=h-78;for(let n=0;n<7&&overlaps();n++)a.y-=32}
         a.tag.style.top=a.y+'px';used.push(a);
       }
    }
 }

 function render(){
    const m=models[active],t=frame/360,walk=mode==='drive',wet=mode==='dive';
    m.sample(modes[mode][1],t,lod,walk,wet);
    const turn=walk?-.34*Math.sin(2*PI*t):0;
    m.group.rotation.y=turn;contact.rotation.y=turn;
    m.group.position.z=wet?1.18*Math.sin(2*PI*t):0;
    const spec=m.spec,pitch=(2*spec.straight+2*PI*.575)/spec.shoes;
    gridObj.position.z=walk?-(60*pitch*t%1):0;
    if(mode==='exit'){
       const car=cars[vehicleId],route=car.row.stations;
       const k=smooth((t-.075)/.85)*(route.length-1),i=Math.floor(k),j=Math.min(i+1,route.length-1);
       const d=n=>mix(route[i][n],route[j][n],k-i);
       const y=d(1),z=-d(0)+(active==='v02'?1.76:0);
       car.group.position.set(0,y,z);car.group.rotation.order='YXZ';car.group.rotation.set(d(2)*rad,PI,0);
       spots[vehicleId].position.set(0,-.014,z);spots[vehicleId].visible=y<.02;
    }
    $('time').textContent=(t*12).toFixed(2).padStart(5,'0')+' / 12s';
    $('seek').value=Math.round(frame);
    frameCamera();
    renderer.render(scene,camera);
    dirty=false;
 }
 function tick(now){
    const delta=limit(now-last,0,120);last=now;
    if(playing&&!document.hidden){frame=(frame+delta*.03*speed)%360;dirty=true}
    if(dirty)render();
    requestAnimationFrame(tick);
 }
 function seek(f){play(false);frame=limit(f,0,360);dirty=true}
 function adjust(a){zoom=limit(zoom*a,.45,5.5);dirty=true}
 function orbit(dx,dy){
    angle-=dx*.32;tilt=limit(tilt+dy*.31,1.25,89.998);
    if(view!=='manual'){
       manualSpan=camera.right*2*zoom;manualTarget.copy(target).sub(pan);view='manual';
    }
    select('views',view);dirty=true;
 }
 menu('views',point);menu('modes',switchMode);menu('lod',k=>{lod=+k;controls()});
 menu('paint',changePaint);menu('versions',toggleVersion);menu('depth',k=>{depth=+k;reset()});
 $('seek').oninput=e=>seek(+e.target.value);$('play').onclick=()=>play(!playing);
 $('vehicle').onchange=e=>{vehicleId=+e.target.value;controls()};$('speed').onchange=e=>speed=+e.target.value;
 $('reset').onclick=reset;$('out').onclick=()=>adjust(.84);$('in').onclick=()=>adjust(1/.84);
 const pointers=new Map();
 const pinch=()=>{const [a,b]=[...pointers.values()];return Math.hypot(a.x-b.x,a.y-b.y)};
 const xy=e=>({x:e.clientX,y:e.clientY});
 canvas.oncontextmenu=e=>e.preventDefault();
 canvas.onpointerdown=e=>{
   canvas.setPointerCapture(e.pointerId);pointers.set(e.pointerId,xy(e));
 };
 canvas.onpointermove=e=>{
   const last=pointers.get(e.pointerId);if(!last)return;
   const p=xy(e),d=pointers.size===2?pinch():0;pointers.set(e.pointerId,p);
   if(d>0)adjust(pinch()/d);
   else if(pointers.size===1){
      if((e.buttons&2)||e.shiftKey){
         const a=-camera.right*2/w;
         pan.add(V((p.x-last.x)*a,-(p.y-last.y)*a,0).applyQuaternion(camera.quaternion));
         dirty=true;
      }else orbit(p.x-last.x,p.y-last.y);
   }
 };
 canvas.onpointerup=canvas.onpointercancel=canvas.onlostpointercapture=e=>pointers.delete(e.pointerId);
 canvas.ondblclick=reset;
 canvas.addEventListener('wheel',e=>{e.preventDefault();adjust(Math.exp(-e.deltaY*.0013))},{passive:false});
 document.addEventListener('keydown',e=>{
    if(e.ctrlKey||e.metaKey||e.altKey||e.target.tagName==='SELECT')return;
    if(e.key===' '){e.preventDefault();play(!playing)}
    else if(e.key.toLowerCase()==='v')toggleVersion(active==='v03'?'v02':'v03');
    else if(e.key==='Escape'||e.key==='Home')reset();
    else if(e.key==='ArrowLeft'||e.key==='ArrowRight'){e.preventDefault();seek(Math.round(frame)+(e.key==='ArrowLeft'?-1:1))}
    else if(e.key==='ArrowUp'||e.key==='ArrowDown'){e.preventDefault();orbit(0,e.key==='ArrowUp'?15:-15)}
    else if(e.key==='+'||e.key==='=')adjust(1.15);
    else if(e.key==='-')adjust(.87);
 });
 const params=new URLSearchParams(location.hash.slice(1));
 if(params.get('v')==='v02')active='v02';
 if(params.get('mode') in modes)mode=params.get('mode');
 if([6,8,14].includes(+params.get('depth')))depth=+params.get('depth');
 if(cars[params.get('car')]&&params.get('car')!=='108'){$('vehicle').value=params.get('car');vehicleId=+params.get('car')}
 resize();new ResizeObserver(resize).observe(canvas);
 changePaint(0);switchMode(mode);
 if(params.get('camera')&&[...$('views').children].some(b=>b.dataset.key===params.get('camera')))point(params.get('camera'));
 play(params.get('play')==='1');render();$('load').hidden=true;window.reviewReady=true;
 window.inspectModel=()=>({active,mode,frames:models[active].frames,parts:models[active].pivots.length,
   sockets:Object.keys(models[active].sockets).length,triangles:renderer.info.render.triangles,
   seat,lod,view,vehicleId,depth,frame,zoom,playing,angle,tilt});
 requestAnimationFrame(tick);
}
main().catch(e=>{
   $('error').hidden=false;$('error').textContent='请在支持 WebGL 2 的 Edge 或 Chrome 中打开。'+e.message;
   domLoad('三维模型未能载入');console.error(e);
});
