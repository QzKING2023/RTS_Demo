// The same FBX streams and rigid poses as the inspector, sampled at 30 fps.
// `node motion.cjs proof` renders the start, mid-point and end of each shot.
const {chromium}=require('playwright-core');
const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const {spawnSync}=require('node:child_process');
const root=path.resolve(__dirname,'../../..'),gallery=path.join(root,'Builds/AtlasBatch2/Gallery');
const proof=process.argv.includes('proof'),out=path.join(root,'Logs/AtlasBatch2',proof?'Timing':'Motion');
const shots=[
 {id:136,yaw:[-33,-67],pitch:[-25,-8],labels:['半埋挂架','夹臂打开 51°','单雷离架']},
 {id:141,yaw:[31,60],pitch:[-28,-2],labels:['内置重雷舱','舱门打开 90°','重雷离舱']},
 {id:129,yaw:[140,94],pitch:[15,7],labels:['平飞','封闭式发动机转向','喷口垂直向下']},
 {id:140,yaw:[40,-10],pitch:[27,10],labels:['双六联装火箭巢','机炮转向与后坐','火箭巢下俯 18°']}
];
const fps=30,count=5*fps;
fs.mkdirSync(out,{recursive:true});
(async()=>{
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
   const page=await chrome.newPage({viewport:{width:2240,height:1200}});
   const errors=[];
   page.on('pageerror',e=>errors.push(e.message));
   await page.goto(pathToFileURL(path.join(gallery,'Atlas-Batch2-3D.html')).href+'#136');
   await page.waitForFunction(()=>document.getElementById('loading').hidden);
   await page.addStyleTag({content:'#view{width:1920px!important;height:872px!important}'});
   await page.evaluate(async({shots})=>{
     await document.fonts.ready;
     const picture=document.createElement('canvas');
     picture.width=1920;picture.height=1080;
     const ctx=picture.getContext('2d',{alpha:false});
     const W=1920,H=872,original=frame;
     const rgb={navy:'#0e1821',white:'#edf6fd',dim:'#9ab1bf',highlight:'#50e6f6',rule:'#2d4351'};
     function textAt(s,x,y,font,paint=rgb.white,right=false){
        ctx.font=font;ctx.textAlign=right?'right':'left';ctx.textBaseline='middle';ctx.fillStyle=paint;
        ctx.fillText(s,x,y);
     }
     const smooth=t=>{t=clamp(t,0,1);return t*t*(3-2*t)};
     function pose(shot,t){
        const transit=smooth(t),lift=shot.id===129;
        const a=clamp((t-.12)/.752,0,1),angle=([x,y])=>x+(y-x)*transit;
        const phase=a*(lift ? .106 : .5);
        Object.assign(state,{phase,yaw:angle(shot.yaw),pitch:angle(shot.pitch),zoom:1,x:0,y:0});
        return a;
     }
     // Fit the actual animated vertices to a continuous shot. Keep one scale
     // throughout, including the empty space through which the torpedo will pass.
     function fit(shot){
        choose(String(shot.id));
        const cam=original(W/H);
        const row=layout()[0],r=row.model.size;
        const target=[0,-.038*r,row.pos[2]+r*({136:.196,141:.177,129:.561,140:.526}[shot.id])];
        let span=0;
        for(let i=0;i<=40;i++){
            pose(shot,i/40);
            const b=basis(state.yaw,state.pitch);
            for(const part of row.lod){
              const [m,off]=transform(row,part);
              const c=mv(b,off.map((x,j)=>x-target[j])),p=mm(b,m);
              for(let j=part.start*5,end=j+part.count*5;j<end;j+=5){
                const x=coords[j],y=coords[j+1],z=coords[j+2];
                const u=c[0]+p[0]*x+p[3]*y+p[6]*z,v=c[1]+p[1]*x+p[4]*y+p[7]*z;
                span=max(span,Math.abs(u)*2*H/(W*.894),Math.abs(v)*2/.885);
              }
            }
        }
        frame=()=>({...cam,b:basis(state.yaw,state.pitch),x:0,y:0,span,center:target});
     }
     let previous=-1;
     window.recordFrame=(index,t)=>{
       const shot=shots[index];
       if(previous!==index){fit(shot);previous=index}
       const a=pose(shot,t);
       render();
       if(canvas.width!==W||canvas.height!==H||canvas.getContext('webgl2').getError())throw Error('Frame size or GL error');
       ctx.fillStyle=rgb.navy;ctx.fillRect(0,0,1920,1080);
       ctx.drawImage(canvas,0,94);
       const font=(s,w=500)=>w+' '+s+'px "Microsoft YaHei","Segoe UI",sans-serif';
       const mono=(s,w=600)=>w+' '+s+'px Consolas,monospace';
       textAt('ATLAS   /   02',48,49,mono(29),rgb.highlight);
       ctx.fillStyle=rgb.rule;ctx.fillRect(320,26,2,40);
       textAt(String(shot.id),361,48,mono(38));
       textAt(meta.labels[shot.id],459,48,font(33,600));
       textAt('0'+(index+1)+' / 04',1874,49,mono(27),rgb.highlight,true);
       textAt('独立造型预览    ·    WebGL',1646,49,font(23),rgb.dim,true);
       const step=a<.1?0:a>=(shot.id===129 ? .991 : .92)?2:1;
       const who=shot.id===140?'仅演示武器挂载与分件动作':'';
       shot.labels.forEach((name,i)=>{
          const x=49+463*i,paint=i===step?rgb.highlight:rgb.dim;
          textAt('0'+(i+1),x,1020,mono(24),paint);
          textAt(name,x+53,1020,font(29,i===step?600:400),paint);
       });
       if(who)textAt(who,1872,1020,font(21),rgb.dim,true);
       ctx.fillStyle=rgb.rule;ctx.fillRect(0,1073,W,7);
       ctx.fillStyle=rgb.highlight;ctx.fillRect(0,1073,W*t,7);
       return picture.toDataURL('image/png').split(',')[1];
     };
   },{shots});
   for(let i=0;i<shots.length;i++){
     for(const n of proof?[0,Math.floor(count/2),count-1]:Array.from({length:count},(_,n)=>n)){
       const data=await page.evaluate(([i,t])=>window.recordFrame(i,t),[i,n/(count-1)]);
       const file=String(i*count+n).padStart(4,'0')+'.png';
       fs.writeFileSync(path.join(out,file),Buffer.from(data,'base64'));
     }
     console.log('PASS shot',shots[i].id,proof?3:count,'frames');
   }
   assert.deepEqual(errors,[]);
 }finally{await chrome.close()}
 if(proof)return;
 const clip=path.join(out,'Atlas-02-motion.mp4');
 const result=spawnSync('ffmpeg',['-hide_banner','-loglevel','error','-y','-framerate',String(fps),
   '-i',path.join(out,'%04d.png'),'-frames:v',String(shots.length*count),'-an','-c:v','libx264','-preset','fast',
   '-vf','scale=in_range=full:out_range=tv:out_color_matrix=bt709','-colorspace','bt709','-color_primaries','bt709',
   '-color_trc','bt709','-pix_fmt','yuv420p','-crf','15','-movflags','+faststart',clip],{stdio:'inherit'});
 assert.equal(result.status,0);
 fs.copyFileSync(clip,path.join(gallery,'Atlas-02-motion.mp4'));
 console.log('PASS movie',fs.statSync(clip).size);
})().catch(error=>{console.error(error);process.exitCode=1});
