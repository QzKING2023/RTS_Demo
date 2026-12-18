const checks=CHECK_DATA,green='#87ffc7',gold='#ffca7c';
function proof(ms,mode){
 const aft=mode==='stern',W=paper.width=1952,rh=aft?430:396,H=paper.height=ms.length*rh+226;
 fill(0,0,W,H,'#101c28');
 text('ATLAS    /    03     +     DESTROYERS',44,42,19,sea,700);
 text(aft?'舰艉下方    /    推进与舵面':'甲板通行与前向观察    /    基准姿态',42,94,37,fg,700);
 text(aft?'左   v02      /      右   v03':'左   前窗中线与俯角      /      右   两舷通道与发射架',W-45,49,23,fg,600,true);
 text(aft?'每行同倍率    ·    下方斜视    ·    水面隐藏':'每行同倍率    ·    虚线为水平视线    ·    实线指向舰艏外一舰长的海面',W-45,89,19,sub,500,true);
 for(let i=0;i<ms.length;i++){
  const m=ms[i],id=m.spec.id,rec=checks.find(a=>a.id===id&&a.version==='v03'),y=130+rh*i;
  const factor=(W*.5-169)/m.size[2];
  for(let c=0;c<2;c++){
   const current=aft&&!c?window.allShips.find(t=>t.spec.id===id&&t.spec.version==='v02'):m;
   const obj=ship(current);s.scene.add(obj);
   const x=30+W*.5*c,w=W*.5-60,h=rh-15;
   fill(x,y,w,h,'#253846');
   const cx=x+w/2,cy=y+Math.round(h/2);
   const paint=(scale,dir,center,up=[0,1,0])=>{
    s.draw(w,h,w/scale,dir,center,up);ctx.drawImage(screen,x,y)
   };
   if(aft){
    const zTarget=-m.size[2]*.419;
    paint(1.15*factor,[.55,-.48,-1],[0,-m.spec.draft*.79,zTarget]);
    fill(x,y,w,49,'#1c3040');
    text(id+'    /    '+current.spec.version,x+20,y+32,21,fg,650);
    text(c?'双轴   ·   五叶桨   ·   双舵':'外伸筒式推进器',x+w-20,y+32,18,c?green:sub,500,true);
    text('吃水 '+current.spec.draft.toFixed(3),x+20,y+h-18,18,fg,600)
   }else if(!c){
    const base=y+h-46;
    paint(factor,[1,0,0],[0,(base-cy)/factor,0]);
    line(x+10,base,x+w-10,base,sea,1.25,[8,6]);
    const [z,e]=rec.eye,[f]=rec.bow,u=cx-z*factor,t=base-e*factor;
    const end=cx-f*factor, drop=(f-z)/(f+m.size[2]-z)*e*factor;
    line(u,t,end,t,green,2,[8,5]);line(u,t,end,t+drop,green,2.6);
    ctx.fillStyle=green;ctx.beginPath();ctx.arc(u,t,5,0,Math.PI*2);ctx.fill();
    const a=cx-rec.top[0]*factor,b=base-rec.top[1]*factor;line(a,b,a,t,gold,1.6);
    line(a-6,b,a+6,b,gold,1.6);line(a-6,t,a+6,t,gold,1.6);
    text('+'+rec.horizontal.toFixed(3),a-9,t-10,18,gold,600,true);
    text(id+'   /   '+m.spec.version,x+17,y+33,22,fg,600);
    text('主炮低于前窗中线 '+rec.horizontal.toFixed(3),x+w-18,y+33,19,sub,500,true)
   }else{
    const mid=cy+10;
    paint(factor,[0,1,0],[0,0,0],[-1,0,0]);
    for(const {path} of Object.values(rec.walking)){
     if(!path)continue;
     ctx.beginPath();for(let i=0;i<path.length;i++){
       const [q,z]=path[i];ctx[i?'lineTo':'moveTo'](cx-z*factor,mid-10+q*factor);
     }
     ctx.setLineDash([]);ctx.lineJoin='round';ctx.strokeStyle='#143f3e';ctx.lineWidth=7;ctx.stroke();ctx.strokeStyle=green;ctx.lineWidth=3.5;ctx.stroke();
     for(let i of [0,path.length-1]){
       const [q,z]=path[i];ctx.fillStyle=green;ctx.beginPath();ctx.arc(cx-z*factor,cy+q*factor,4,0,2*Math.PI);ctx.fill()
     }
    }
    for(const [q,_,z] of Object.values(rec.launchers)){
     ctx.strokeStyle=gold;ctx.lineWidth=1.7;ctx.beginPath();ctx.arc(cx-z*factor,cy+q*factor,4.5,0,Math.PI*2);ctx.stroke()
    }
    text(id+'   /   '+m.spec.version,x+17,y+33,22,fg,600);
    text('已验证通道宽 ≥ '+(Math.floor(Math.min(...Object.values(rec.walking).map(k=>k.width))*1000)/1000).toFixed(3),x+w-18,y+33,19,green,500,true);
    text('橙圈为甲板发射口',x+w-16,y+h-18,17,gold,400,true)
   }
   s.scene.remove(obj)
  }
 }
 text(aft?'推进器和舵面均在船艉下方，桨叶可绕纵轴旋转。':'路径按静止甲板网格检查，从前系缆区到尾部作业区。未覆盖炮管水平扫过时的人员通行。',44,H-36,20,sub);
 text('ARACHNE    /    造型检查',W-44,H-36,18,sea,600,true)
}
