function deckCheck(models,mode){
 const hero=mode==='service',options=hero?['','131','aft']:['131','aft','138'];
 const W=paper.width=2160,rh=hero?774:764,margin=36,gap=20,c=(W-2*margin-gap)/2;
 const height=paper.height=142+rh*options.length+82,scale=hero?83:90;
 fill(0,0,W,height,'#101c28');
 text('ATLAS   /   03     +     DECK  STUDY',margin,43,20,sea,700);
 text(hero?'维修臂和尾舱     /     同尺度斜视':'舰载机原尺寸对照     /     舰艏向左',margin,99,38,fg,700);
 text('ARACHNE     ·     造型审阅     +     第 2 批机体',W-margin,51,22,fg,700,true);
 text('正交投影　 / 　'+scale+' px  =  1 世界单位　 / 　原模型展示半径',W-margin,95,21,sub,500,true);
 const rows={'131':'131    战斗机      ·      翼展 2.589','aft':'138    战略轰炸机      ·      翼展 5.137','138':'138    战略轰炸机      ·      翼展 5.137','':'展开状态'};
 for(let col=0;col<models.length;col++){
  const m=models[col],obj=ship(m);
  s.scene.add(obj);
  for(let r=0;r<options.length;r++){
   const key=options[r],air=key?embarked(m,key):null;
   if(air)obj.add(air);
   const b=extents(m,air);
   const x=margin+col*(c+gap),y=142+rh*r,h=rh-19;
   fill(x,y,c,h,'#213746');
   const name=m.spec.id+'    '+m.spec.version;
   text(name,x+23,y+42,23,sea,700);
   text(rows[key],x+c-23,y+42,22,fg,600,true);
   const px=x+c/2,py=y+h/2;
   const ox=key==='138'?.83:0;
   for(let j=-5;j<=5;j++)line(px+j*scale,y+72,px+j*scale,y+h-75,'#2a4355');
   for(let j=-3;j<=3;j++)line(x+19,py+j*scale,x+c-19,py+j*scale,'#2a4355');
   obj.userData.pose(hero?1:0);
   s.draw(c,h,c/scale,hero?[.85,1.07,-.68]:[0,1,0],hero?[0,.51,0]:[ox,0,0],hero?[0,1,0]:[-1,0,0]);
   ctx.drawImage(screen,x,y);
   if(hero){
    text(key?(key==='aft'?'138 居中停靠':'131 停靠')+'    ·    姿态示意':'空甲板    ·    关键姿态',x+23,y+h-28,21,fg,600)
   }else{
    const over=Math.max(0,b[0][1]-Math.max(...m.spec.flightOutline.map(p=>p[0])));
    const x0=air.position.x;
    text(key==='131'?'沿甲板灯带':key==='aft'?'居中停靠   ·   仅看后甲板':'向左舷偏移   '+x0.toFixed(3),x+23,y+h-28,21,fg,600);
    const planeEdge=air.position.x+air.userData.data.bounds[0][1];
    const edge=Math.max(...m.spec.flightOutline.map(p=>p[0]));
    text('翼尖超出左舷甲板   '+Math.max(0,planeEdge-edge).toFixed(3),x+c-23,y+h-28,21,planeEdge>edge?'#ffc179':sea,600,true);
    if(planeEdge>edge){
     const low=py+(planeEdge-ox)*scale,top=py+(edge-ox)*scale,bar=px+4.62*scale;
     for(const yy of [top,low])line(px+3.25*scale,yy,bar+9,yy,'#ffc179',1.5,[6,4]);
     line(bar,top,bar,low,'#ffc179',2)
    }
   }
   if(air)obj.remove(air)
  }
  s.scene.remove(obj)
 }
 line(39,height-39,39+scale,height-39,fg,3);text('1.0',55+scale,height-32,21,fg);
 text(hero?'关键帧用于检查动作空间，未接入游戏。':'机体采用已定稿 LOD0。居中停靠与偏置直行是两个独立场景。',W-40,height-33,21,sub,500,true)
}
