async function aligned(models,mode){
 const bytes=Uint8Array.from(atob('RECEIVE_GZ'),q=>q.charCodeAt(0));
 const data=await new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).json();
 const W=paper.width=2096,rh=556,H=paper.height=178+models.length*rh+63;
 const active=mode==='receipt';
 fill(0,0,W,H,'#101c28');
 text('ATLAS    /    03     +     TRANSFER',46,48,21,sea,700);
 text(active?'关键姿态     /     分件与枢轴':'基准姿态     /     吃水和布局',44,101,39,fg,700);
 text('同机位   ·   同一观察材质与光照   ·   各行独立定尺',W-39,95,21,sub,500,true);
 for(let c=0;c<2;c++)text(c?'Blender     /     接收稿重开读取':'Arachne     /     确认稿注册网格',45+W*c/2,151,23,fg,600);
 for(let j=0;j<models.length;j++){
  const original=models[j],uid=original.spec.id,rec=data[uid][active?'pose':'rest'];
  if(rec.spec.version!==original.spec.version)throw Error('Review version mismatch');
  const other={groups:{Received:{parent:null,pivot:[0,0,0]}},colors:{},meshes:[]};
  for(const [n,k,vs,rgb] of rec.parts){
   other.colors[k]=rgb;
   other.meshes.push(['Received.'+n,k,vs,Array.from({length:vs.length/3},(_,i)=>i)])
  }
  for(const c of [0,1]){
   const w=W/2-42,x=31+c*(W/2-15),y=177+rh*j,h=rh-15,scale=(w-125)/original.size[2];
   const b=original.bounds,dy=(b[1][1]+b[1][0])/2;
   const o=ship(c?other:original);s.scene.add(o);
   if(!c)o.userData.pose(active?1:0);
   fill(x,y,w,h,'#243949');
   s.draw(w,h,w/scale,active?[1.3,.81,.75]:[1,0,0],[0,dy,(b[2][0]+b[2][1])/2]);
   ctx.drawImage(screen,x,y);
   text(uid+'    /    '+original.spec.version,x+22,y+39,21,sea,600);
   text(rec.parts.length+' 个节点',x+w-22,y+39,19,sub,500,true);
   if(!active){
    const lineY=y+h/2+dy*scale;
    line(x+15,lineY,x+w-15,lineY,sea,1.4,[9,6]);
    text(original.spec.depth?'艇体中心':'WL',x+17,lineY-8,15,sea,600)
   }
   s.scene.remove(o)
  }
 }
 text('右列来自 receiver.blend 中的实际变换和顶点。保留原始材质色，未作 Unity 精修。',42,H-33,20,sub);
}
