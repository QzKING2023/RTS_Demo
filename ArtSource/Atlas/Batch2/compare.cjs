// Render the matching camera pairs directly from the two meshes in the local viewer.
// Skips identical bombers. No post-processing of artwork or network dependencies.
const {chromium}=require('playwright-core');
const path=require('node:path'),fs=require('node:fs');
const {pathToFileURL}=require('node:url'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../../..');
const site=path.join(root,'Builds/AtlasBatch2/Gallery/Atlas-Batch2-3D.html');
const out=path.join(root,'Logs/AtlasBatch2/Comparisons');
fs.mkdirSync(out,{recursive:true});
const captions={
  maritime:['双浮梁夹持外露鱼雷','前掠翼半埋挂架　/　回折翼内置重雷舱'],
  gunships:['环形风扇与下颌机炮','串列座舱长尾梁　/　四发短机身与双火箭巢'],
  lifters:['两、四、六座升力风扇','短舱穿梭机　/　错列翼　/　双纵梁重运'],
  fighters:['短三角翼　/　双尾后掠翼　/　长箭翼','单尾截击机　/　宽肩双尾　/　双叉炮梁'],
  scouts:['机鼻镜组　/　短雷达板　/　实心背盘','折翼小侦察机　/　端板横阵列　/　闭合翼环形雷达']
};
(async()=>{
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
   const view=await chrome.newPage({viewport:{width:1450,height:880}});
   const plate=await chrome.newPage({viewport:{width:2164,height:652}});
   const errors=[];
   for(const page of [view,plate])page.on('pageerror',e=>errors.push(e.message));
   await view.goto(pathToFileURL(site).href);
   await view.waitForFunction(()=>document.getElementById('loading').hidden);
   await view.addStyleTag({content:'#view{width:1080px!important;height:496px!important}'});
   await plate.setContent(`<!doctype html><html lang="zh-CN"><meta charset="utf-8"><style>
    *{box-sizing:border-box}body{margin:0;display:grid;grid-template-columns:1fr 1fr;gap:4px;background:#071018;color:#ebf3fa;font:26px "Microsoft YaHei",sans-serif}
    article{background:#152330;--accent:#ccd5df}article+article{--accent:#5de5f1}
    header{height:86px;display:flex;align-items:center;gap:21px;padding:0 36px;border-top:5px solid var(--accent)}
    b{color:var(--accent);font-weight:600;font-size:31px}i{font:26px Consolas,monospace;margin-left:auto;color:#bed0dd}
    span{padding-left:22px;border-left:1px solid #647889}img{display:block;width:1080px;height:496px}
    footer{height:70px;padding:0 37px;display:flex;align-items:center;color:#d3e0e9;font-size:25px}
    </style><body><article></article><article></article></body></html>`);
   for(const [group,notes] of Object.entries(captions))for(const top of [false,true]){
     const shots=await view.evaluate(({group,top})=>{
        choose(group);preset(top?3:0);
        state.silhouette=top;
        state.level=0;state.phase=0;state.seat=0;state.grid=false;
        return [true,false].map(first=>{
          state.prior=first;
          render();
          if(canvas.getContext('webgl2').getError())throw Error(group);
          const labels=layout().map(row=>row.code+' v'+row.model.version).join('   /   ');
          const cam=frame(canvas.width/canvas.height);
          return {labels,title:meta.plans[group].label,cam:[cam.span,cam.x,cam.y],
            data:canvas.toDataURL('image/png')};
        });
     },{group,top});
     assert.deepEqual(shots[0].cam,shots[1].cam);
     assert.ok(shots.every(s=>s.data.length>10000)&&shots[0].data!==shots[1].data);
     await plate.evaluate(async({shots,notes})=>{
        await Promise.all([...document.querySelectorAll('article')].map(async(p,i)=>{
          const shot=shots[i];
          p.innerHTML='<header><b>'+(i?'本轮':'首轮')+'</b><span>'+shot.title+'</span><i>'+shot.labels+'</i></header><img><footer>'+notes[i]+'</footer>';
          const img=p.querySelector('img');
          img.src=shot.data;
          await img.decode();
        }));
        await document.fonts.ready;
     },{shots,notes});
     const key='compare-'+group+(top?'-top':'');
     await plate.screenshot({path:path.join(out,key+'.png')});
     console.log('PAIR',key,shots[0].labels,'to',shots[1].labels);
   }
   assert.deepEqual(errors,[]);
 }finally{await chrome.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
