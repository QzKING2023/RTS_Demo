const $=id=>document.getElementById(id),clamp=(v,a,b)=>Math.min(b,Math.max(a,v)),deg=Math.PI/180;
const push=(el,ok)=>el.setAttribute('aria-pressed',String(ok));
const presets={base:[100,100],small:[55,100],mixed:[75,145],large:[100,190]};
const angles={fleet:[180,63],plan:[180,89.9999],side:[90,0],front:[61,26],bottom:[120,-39]};
const modeNames={center:'居中停靠',lane:'沿引导线',offset:'138 偏置'};
const scopes={trio:[143,144,119],pair:[143,144],fleet:[114,117,142,143,144,119]};
const names={143:'航母',144:'重航母',119:'战列舰',114:'轻驱',117:'驱逐舰',142:'重驱'};
const airNames={131:'战斗机',138:'战略轰炸机'};
const pressed=(group,id)=>{for(const b of $(group).children)push(b,b.dataset.k===id)};
const buttons=(id,fn)=>{for(const b of $(id).children)b.onclick=()=>fn(b.dataset.k)};
const defaults={set:'trio',a:55,x:100,y:100,p:'131',q:'138',pos:'lane',angle:'fleet',pose:0,ocean:1,seat:0,tie:1};
const state={...defaults};
const fromURL=new URLSearchParams(location.hash.slice(1));
for(const k of Object.keys(state))if(fromURL.has(k)){
 const t=fromURL.get(k);
 if(k==='a'||k==='x'||k==='y'){
  if(Number.isFinite(+t))state[k]=k==='a'?clamp(Math.round(+t),15,130):clamp(Math.round(+t),70,260);
 }else if(k==='p'||k==='q'){if(['131','138','0'].includes(t))state[k]=t}
 else if(k==='set'){if(Object.hasOwn(scopes,t)||Object.hasOwn(names,t))state[k]=t}
 else if(k==='angle'){if(Object.hasOwn(angles,t))state[k]=t}
 else if(k==='pos'){if(Object.hasOwn(modeNames,t))state[k]=t}
 else state[k]=+t===1?1:0;
}
if(state.x!==state.y)state.tie=0;
const act=async()=>{
 const data=await unpack(),canvas=$('gl'),st=stage(canvas);
 const {scene,camera,renderer}=st;
 const map=new Map();
 const active=()=>scopes[state.set]||[+state.set];
 const isMulti=()=>!!scopes[state.set];
 const vesselRatio=(i,base=false)=>base?1:i===143?state.x/100:i===144?state.y/100:1;
 const airRatio=(base=false)=>base?1:state.a/100;
 const picked=i=>i===143?state.p:i===144?state.q:'0';
 function setup(o){o.traverse(t=>{if(t.isMesh){t.castShadow=true;t.receiveShadow=true}});return o}
 for(const m of data){
  const id=m.spec.id,root=new T.Group(),body=setup(ship(m)),planes={};
  root.add(body);scene.add(root);
  if(m.spec.deckY){
   for(const k of ['131','138']){
    const a=setup(ship(aircraft[k]));planes[k]=a;root.add(a)
   }
  }
  map.set(id,{m,root,body,planes})
 }
 const sun=scene.children[1];renderer.shadowMap.enabled=true;
 renderer.shadowMap.type=T.PCFShadowMap;
 sun.castShadow=true;sun.position.set(8,26,-11);
 sun.shadow.normalBias=.006;sun.shadow.bias=-.00017;sun.shadow.mapSize.set(2048,2048);
 Object.assign(sun.shadow.camera,{left:-18,right:18,top:18,bottom:-18,near:.1,far:75});
 sun.shadow.camera.updateProjectionMatrix();
 const water=new T.Mesh(new T.PlaneGeometry(112,112),new T.MeshLambertMaterial({color:0x173b50,opacity:.64,transparent:true,side:T.DoubleSide,depthWrite:false}));
 water.rotation.x=-Math.PI/2;water.receiveShadow=true;
 const gridGeo=new T.BufferGeometry(),gridV=[],gridI=[];
 for(let j=-38;j<=38;j++)for(let axis=0;axis<2;axis++){
  const n=gridV.length/3;
  for(const [x,z] of [[j-.005,-38],[j+.005,-38],[j+.005,38],[j-.005,38]])gridV.push(axis?x:z,0,axis?z:x);
  gridI.push(n,n+1,n+2,n,n+2,n+3)
 }
 gridGeo.setAttribute('position',new T.Float32BufferAttribute(gridV,3));gridGeo.setIndex(gridI);gridGeo.computeVertexNormals();
 const grid=new T.Mesh(gridGeo,new T.MeshLambertMaterial({color:0x92b7c4,side:T.DoubleSide,transparent:true,opacity:.115,depthWrite:false}));
 grid.position.y=.0001;grid.renderOrder=1;scene.add(water,grid);
 let [yaw,pitch]=angles[state.angle],zoom=1,orig=false,queued=false,urlTimer;
 let previousScope=isMulti()?state.set:'trio',labelMap=new Map(),pan=[0,0];
 function dims(){return [state.a,state.x,state.y]}
 function renderLabels(){
  $('ids').replaceChildren();labelMap.clear();
  for(const i of active()){
   const {m}=map.get(i),btn=document.createElement('button');
   btn.className='ship';btn.dataset.id=i;
   btn.innerHTML=(isMulti()?'':'← ')+'<b>'+i+'</b><span>'+names[i]+'</span><small>'+m.spec.version+'</small>';
   btn.title=isMulti()?'单独查看 '+m.name:'返回同屏';
   btn.onclick=()=>choose(isMulti()?String(i):previousScope);
   $('ids').append(btn);
   const wl=document.createElement('div');
   wl.style.cssText='position:absolute;height:0;border-top:1px dashed #75d9e8;opacity:.72;pointer-events:none';
   $('ids').append(wl);labelMap.set(i,{btn,wl})
  }
 }
 function configLabel(){
  const a=dims();
  return '甲板飞机显示 '+a[0]+'%，143 v02 航母 '+a[1]+'%，144 v02 重型航母 '+a[2]+'%，119 v02 战列舰和三艘 v03 驱逐舰维持原比例。143 '+(state.p==='0'?'空甲板':'搭载 '+state.p)+'，144 '+(state.q==='0'?'空甲板':'搭载 '+state.q)+'，'+modeNames[state.pos]+'。'
 }
 function refresh(){
  const mode=Object.keys(presets).find(k=>presets[k][0]===state.a&&presets[k][1]===state.x&&state.x===state.y);
  $('air').value=state.a;$('ao').textContent=state.a+'%';
  for(const [i,k] of [[143,'x'],[144,'y']]){
   $('s'+i).value=state[k];$('b'+i).textContent=state[k]+'%';
   $('p'+i).value=picked(i)
  }
  $('tie').checked=!!state.tie;$('more').hidden=!!state.tie;
  $('label143').textContent=state.tie?'143 + 144 · 航母':'143 · 航空母舰';
  pressed('scopes',state.set);pressed('angles',state.angle);pressed('berth',state.pos);pressed('recipes',mode);
  push($('ocean'),state.ocean===1);push($('pose'),!!state.pose);push($('seat'),!!state.seat);
  push($('original'),orig);
  $('seat').textContent='席位 '+(state.seat?'B1':'A1');
  const approved=mode==='small'&&state.pos==='lane'&&state.p==='131'&&state.q==='138';
  $('mode').textContent=orig?'原比例对照':approved?'已选比例　飞机 55%　航母 100%':mode==='base'?'原始比例':'试排　飞机 '+state.a+'%　航母 '+state.x+'%'+(state.x!==state.y?' / '+state.y+'%':'');
  $('mode').classList.toggle('hold',orig);
  $('metrics').innerHTML='';
  for(const i of [143,144]){
   const {m}=map.get(i),s=picked(i),outline=m.spec.flightOutline.map(p=>p[0]);
   const plan=aircraft[s],span=s==='0'?0:plan.size[0]*airRatio(orig),beam=(Math.max(...outline)-Math.min(...outline))*vesselRatio(i,orig),fraction=span/beam;
   $('metrics').insertAdjacentHTML('beforeend','<div class="mrow"><strong>'+i+'</strong><span class="dim">'+(s==='0'?'空甲板':s+'　'+span.toFixed(2))+' / '+beam.toFixed(2)+'</span><span class="pc '+(fraction>1?'warn':'')+'">'+(s==='0'?'—':(fraction*100).toFixed(1)+'%')+'</span></div><div class="track"><div style="width:'+Math.min(100,fraction*100/1.5)+'%;'+(fraction>1?'background:var(--gold)':'')+'"></div><i class="mark"></i></div>')
  }
  $('note').textContent=state.pose&&state.pos==='offset'&&state.q==='138'?'偏置通行保持收臂。':'白线为最宽处的甲板宽度。试排不检查翼尖净空或飞行轨迹。';
  $('airkey').textContent=active().filter(i=>i===143||i===144).map(i=>i+'  ·  '+(picked(i)==='0'?'空甲板':picked(i)+' '+airNames[picked(i)])).join('　  /　  ');
  $('caption').textContent=isMulti()?'同一尺度　 / 　'+active().length+' 艘':map.get(+state.set).m.name;
  $('fallback').hidden=true;$('msg').textContent='把比例发回对话即可。此页不会提交确认或修改模型。';
  for(const [i,entry] of map){
   const {m,root,body,planes}=entry;
   root.visible=active().includes(i);if(!root.visible)continue;
   const r=vesselRatio(i,orig),mode=picked(i),ac=airRatio(orig);
   body.scale.setScalar(r);
   body.userData.pose(state.pose,mode==='138'&&state.pos==='offset');
   body.userData.finish(state.seat?'SEAT_B':null);
   entry.bounds=m.bounds.map(row=>row.map(d=>d*r));
   for(const [s,plane] of Object.entries(planes)){
    plane.visible=s===mode;if(!plane.visible)continue;
    let anchor=m.markers.Stop.position;
    let x=state.pos==='center'?0:(state.pos==='offset'&&s==='138')?m.markers.WideStop.position[0]:anchor[0];
    let pos=[x*r,(anchor[1]+.022)*r-aircraft[s].bounds[1][0]*ac,anchor[2]*r];
    plane.position.set(...pos);plane.scale.setScalar(ac);
    plane.userData.finish(state.seat?'SEAT_B':null);
    entry.bounds=entry.bounds.map(([a,b],j)=>[Math.min(a,pos[j]+aircraft[s].bounds[j][0]*ac),Math.max(b,pos[j]+aircraft[s].bounds[j][1]*ac)])
   }
  }
  if(!orig){
   const params=new URLSearchParams();
   for(const [k,v] of Object.entries(state))if(defaults[k]!==v&&v!=='free')params.set(k,String(v));
   clearTimeout(urlTimer);
   urlTimer=setTimeout(()=>history.replaceState(null,'',location.href.split('#')[0]+'#'+params.toString()),140)
  }
  requestDraw()
 }
 function requestDraw(){if(!queued){queued=true;requestAnimationFrame(draw)}}
 function draw(){
  queued=false;const w=canvas.clientWidth,h=canvas.clientHeight;if(!w||!h)return;
  const a=yaw*deg,b=pitch*deg,dir=V(Math.cos(b)*Math.sin(a),Math.sin(b),Math.cos(b)*Math.cos(a));
  const right=V(Math.cos(a),0,-Math.sin(a)),up=dir.clone().cross(right).normalize();
  const ids=active(),many=ids.length>1;
  const stack=many&&(Math.abs(Math.sin(a))>.748&&Math.abs(Math.sin(b))<.78);
  const narrow=w<625,small=w<490;
  const tr=small?47:narrow?51:62,bt=small?38:52;
  const availW=w-(small?16:42),availH=h-tr-bt;
  const layout=ids.map(id=>{
    const {root,bounds}=map.get(id);
    const mid=V(...bounds.map(v=>(v[0]+v[1])/2)),size=V(...bounds.map(v=>v[1]-v[0]));
    const along=v=>Math.abs(v.x*size.x)+Math.abs(v.y*size.y)+Math.abs(v.z*size.z);
    return {id,root,mx:mid.dot(right),my:mid.dot(up),width:along(right),height:along(up)}
  });
  let space=0;
  const gap=many?(ids.length>4?.46:.68):0;
  for(const d of layout){
   const span=stack?d.height:d.width;
   d.center=space+span/2;space+=span+gap
  }
  space-=gap;
  const paired=stack&&ids.length===6&&w>675&&Math.abs(pitch)>10;
  const blocks=paired?[layout.slice(0,3),layout.slice(3)]:[layout];
  let cw=stack?Math.max(...layout.map(d=>d.width)):space;
  let ch=stack?space:Math.max(...layout.map(d=>d.height));
  if(paired){
   const widths=blocks.map(l=>Math.max(...l.map(d=>d.width)));
   const heights=blocks.map(l=>l.reduce((h,d)=>h+d.height+gap,-gap));
   cw=widths[0]+widths[1]+2.8;
   ch=Math.max(...heights);
   blocks.forEach((l,i)=>{
    let edge=-heights[i]/2;
    for(const d of l){d.center=edge+d.height/2+space/2;edge+=d.height+gap;d.mid=(i?1:-1)*(widths[1-i]+2.8)/2;d.blockWidth=widths[i]}
   })
  }
  const banner=many&&stack?(small?62:128):0;
  const fit=Math.max(.04,Math.min((availW-banner)/cw,(availH-(stack?4:34))/ch)*.973)*zoom;
  const size=w/fit,scale=Math.min(devicePixelRatio||1,2);
  const isPlane=state.ocean&&pitch>2&&!stack;
  grid.visible=water.visible=!!isPlane;
  const offsetY=(bt-tr-(stack?0:22))/2;
  const occupied=[];
  for(const d of layout){
   const cx=stack?banner/(2*fit)+(d.mid||0):d.center-space/2,cy=stack?space/2-d.center:0;
   const mx=cx-d.mx,my=stack?cy-d.my:0;
   d.root.position.copy(right).multiplyScalar(mx).addScaledVector(up,my);
   const {btn,wl}=labelMap.get(d.id);
   const xpix=w/2+(stack?(d.mid||0)-(d.blockWidth||cw)/2:cx)*fit+pan[0],ypix=h/2-offsetY-(stack?cy:ch/2)*fit+pan[1];
   const isBusy=ids.length>4;
   btn.querySelector('span').hidden=isBusy||w<875&&many||stack&&w<780;
   btn.querySelector('small').hidden=isBusy&&(!stack||w<900||paired)||small&&stack;
   btn.hidden=many&&(zoom>1.48||ypix<0||ypix>h+10);
   const pad=btn.offsetWidth/2+3;
   btn.style.left=clamp(many?xpix:w/2,pad,w-pad)+'px';
   btn.style.top=clamp(many?ypix-(stack?0:22):tr+4,24,h-21)+'px';
   if(many&&!btn.hidden)occupied.push({btn,pairedCol:d.mid||0});
   wl.hidden=!(stack&&state.ocean&&Math.abs(pitch)<.1);
   if(!wl.hidden){
    const y=h/2-offsetY-my*fit+pan[1];
    wl.style.left=(banner+8)+'px';wl.style.right='12px';wl.style.top=y+'px'
   }
  }
  if(many){
   const prop=stack?'top':'left',lim=stack?h-24:w;
   for(const set of new Set(occupied.map(p=>p.pairedCol))){
    const labels=occupied.filter(p=>p.pairedCol===set).map(p=>p.btn);
    const half=b=>(stack?b.offsetHeight:b.offsetWidth)*.5+2;
    let edge=stack?30:2;
    for(const btn of labels){
     const p=Math.max(parseFloat(btn.style[prop]),edge+half(btn));
     btn.style[prop]=p+'px';edge=p+half(btn)
    }
    edge=lim-2;
    for(const btn of labels.reverse()){
     const p=Math.min(parseFloat(btn.style[prop]),edge-half(btn));
     btn.style[prop]=p+'px';edge=p-half(btn)
    }
   }
  }
  let midV=0;
  if(!stack)midV=(Math.max(...layout.map(d=>d.my+d.height/2))+Math.min(...layout.map(d=>d.my-d.height/2)))/2;
  const target=right.clone().multiplyScalar(-pan[0]/fit).addScaledVector(up,midV-(offsetY-pan[1])/fit);
  st.draw(Math.round(w*scale),Math.round(h*scale),size,dir.toArray(),target.toArray());
  const unit=[.1,.25,.5,1,2,5,10,20].filter(n=>n*fit<(small?56:110)).at(-1)||.1;
  $('ruler').style.width=(unit*fit)+'px';$('distance').textContent=unit+' 世界单位';
  $('spinner').hidden=true;
  window.reviewReady=true
 }
 function cameraMode(k){
  state.angle=k;[yaw,pitch]=angles[k];zoom=1;pan=[0,0];refresh()
 }
 function choose(k){
  if(isMulti())previousScope=state.set;
  state.set=k;renderLabels();cameraMode(isMulti()?'fleet':'front')
 }
 buttons('scopes',choose);buttons('angles',cameraMode);
 buttons('recipes',k=>{const [a,s]=presets[k];state.a=a;state.x=state.y=s;zoom=1;pan=[0,0];refresh()});
 buttons('berth',k=>{state.pos=k;refresh()});
 for(const [i,k] of [[143,'p'],[144,'q']]){
  const sel=$('p'+i);
  sel.innerHTML='<option value="131">131 战斗机</option><option value="138">138 战略轰炸机</option><option value="0">空甲板</option>';
  sel.onchange=()=>{state[k]=sel.value;refresh()}
 }
 $('air').oninput=e=>{state.a=+e.target.value;refresh()};
 $('s143').oninput=e=>{state.x=+e.target.value;if(state.tie)state.y=state.x;refresh()};
 $('s144').oninput=e=>{state.y=+e.target.value;refresh()};
 $('tie').onchange=e=>{state.tie=+e.target.checked;if(state.tie)state.y=state.x;refresh()};
 for(const id of ['pose','seat','ocean'])$(id).onclick=()=>{state[id]=1-state[id];refresh()};
 $('reset').onclick=()=>{orig=false;Object.assign(state,defaults);choose('trio')};
 $('copy').onclick=async()=>{
  const msg=configLabel();
  try{await navigator.clipboard.writeText(msg);$('msg').textContent='比例已复制，可粘贴到对话里。'}
  catch{const box=$('fallback');box.hidden=false;box.value=msg;box.select();$('msg').textContent='已选中参数。请用 Ctrl+C 复制。'}
 };
 const hold=on=>{if(orig===on)return;orig=on;refresh()};
 $('original').onpointerdown=e=>{e.currentTarget.setPointerCapture(e.pointerId);hold(true)};
 $('original').onpointerup=$('original').onpointercancel=$('original').onlostpointercapture=()=>hold(false);
 window.addEventListener('blur',()=>hold(false));
 document.addEventListener('keydown',e=>{
   if(e.target.matches('input,select,textarea')||e.ctrlKey||e.altKey||e.repeat)return;
   const k=e.key.toLowerCase();
   if(k==='o')hold(true);
   if(k===' '){e.preventDefault();$('pose').click()}
   if(k==='escape'&&!isMulti())choose(previousScope)
 });
 document.addEventListener('keyup',e=>{if(e.key.toLowerCase()==='o')hold(false)});
 let touch=new Map(),drag=null,d0=0;
 const dist=()=>{const [p,q]=[...touch.values()];return Math.hypot(q.x-p.x,q.y-p.y)};
 canvas.onpointerdown=e=>{
  touch.set(e.pointerId,{x:e.clientX,y:e.clientY});
  canvas.setPointerCapture(e.pointerId);
  drag={x:e.clientX,y:e.clientY,a:yaw,b:pitch,p:pan.slice(),pan:e.shiftKey||e.button!==0};
  if(touch.size===2){d0=dist();drag.zoom=zoom}
 };
 canvas.onpointermove=e=>{
  if(!drag||!touch.has(e.pointerId))return;
  touch.set(e.pointerId,{x:e.clientX,y:e.clientY});
  if(touch.size===2){zoom=clamp(drag.zoom*dist()/Math.max(1,d0),.58,6)}
  else if(drag.pan){pan=[drag.p[0]+e.clientX-drag.x,drag.p[1]+e.clientY-drag.y]}
  else{
    yaw=drag.a-(e.clientX-drag.x)*.48;pitch=clamp(drag.b+(e.clientY-drag.y)*.4,-89.99,89.99);
    state.angle='free';pressed('angles','free')
  }
  requestDraw()
 };
 canvas.onpointerup=canvas.onpointercancel=canvas.onlostpointercapture=e=>{touch.delete(e.pointerId);drag=null};
 canvas.oncontextmenu=e=>e.preventDefault();
 canvas.onwheel=e=>{e.preventDefault();zoom=clamp(zoom*Math.exp(-e.deltaY*.0012),.52,6);requestDraw()};
 canvas.ondblclick=()=>cameraMode('fleet');
 renderLabels();refresh();new ResizeObserver(requestDraw).observe($('frame'))
};
act().catch(e=>{console.error(e);$('spinner').textContent='请用支持 WebGL 2 的 Edge 或 Chrome 打开此离线页面。'+e.message})
