// Local review harness. Uses an isolated headless Chrome session on the generated file only.
const {chromium}=require('playwright-core');
const path=require('node:path');
const {pathToFileURL}=require('node:url');
const assert=require('node:assert/strict');
const target=process.argv[2]||'Batch2';
const root=path.resolve(__dirname,'../../..');
const url=pathToFileURL(path.join(root,'Builds/AtlasBatch2/Gallery/Atlas-'+target+'-3D.html')).href;
const output=path.join(root,'Logs/AtlasBatch2');
(async()=>{
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
   const page=await chrome.newPage({viewport:{width:1450,height:884}});
   const errors=[];
   page.on('pageerror',e=>{errors.push(e.message);console.error(e.message)});
   page.on('console',m=>{if(m.type()==='error'){errors.push(m.text());console.error(m.text())}});
   await page.goto(url);
   await page.waitForFunction(()=>document.getElementById('loading').hidden&&!document.getElementById('view').hidden,null,{timeout:25000});
   const shot=async(name)=>{
      await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve(true)))));
      await page.screenshot({path:path.join(output,target+'-'+name+'.png')});
   };
   await shot('board');
   const result=await page.evaluate(()=>({codes:layout().map(i=>i.code),a:state.yaw,info:document.querySelector('#stats').innerText}));
   console.log(result);
   const box=await page.locator('#view').boundingBox();
   const point=await page.evaluate(()=>{
      const item=layout().find(i=>i.model.study),cam=frame(canvas.width/canvas.height),b=cam.b;
      const [x,y,z]=item.pos;
      return [canvas.clientWidth*.5+canvas.clientHeight*(x*b[0]+y*b[3]+cam.x)/cam.span,
        canvas.clientHeight*(.5-(x*b[1]+y*b[4]+(z+item.model.size*.29)*b[7]+cam.y)/cam.span),item.code];
   });
   await page.mouse.click(box.x+point[0],box.y+point[1]);
   assert.equal(await page.locator('#choice').inputValue(),point[2]);
   const a=await page.evaluate(()=>state.yaw);
   await page.mouse.move(box.x+300,box.y+290);
   await page.mouse.down();
   await page.mouse.move(box.x+490,box.y+365,{steps:4});
   await page.mouse.up();
   assert.notEqual(a,await page.evaluate(()=>state.yaw));
   await page.locator('#seats button').nth(4).click();
   await page.locator('#keys button').nth(1).click();
   await shot('turn');
   await page.locator('#camera button').last().click();
   await shot('belly');
   await page.keyboard.press('Escape');
   assert.equal(await page.locator('#choice').inputValue(),await page.evaluate(()=>meta.start));
   if(target==='Batch2'){
     const settle=async()=>page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true)))));
     await settle();
     const ids=await page.locator('#markers button:visible').allTextContents();
     assert.deepEqual(ids,result.codes);
     const camera=()=>page.evaluate(()=>{
       const {x,y,span}=frame(canvas.width/canvas.height);
       return [state.id,state.yaw,state.pitch,state.zoom,state.phase,state.level,state.seat,x,y,span];
     });
     const compare=async()=>{
       const baseline=await camera();
       const visible=()=>page.evaluate(()=>layout().map(t=>[t.code,t.k,t.model.version]));
       const second=await visible();
       await page.keyboard.press('v');
       await settle();
       const first=await visible();
       assert.deepEqual(await camera(),baseline);
       assert.equal(await page.locator('#revision button').first().getAttribute('aria-pressed'),'true');
       assert.ok(page.url().endsWith('/first'));
       assert.deepEqual(first,second.map(([code,key,v])=>v>1?[code,'old'+code,v-1]:[code,key,v]));
       assert.equal(await page.evaluate(()=>canvas.getContext('webgl2').getError()),0);
       await page.locator('#revision button').last().click();
       await settle();
       assert.deepEqual(await visible(),second);
       assert.deepEqual(await camera(),baseline);
     };
     await compare();
     await page.locator('#markers button',{hasText:'139'}).click();
     assert.equal(await page.locator('#choice').inputValue(),'139');
     await page.locator('#keys button').nth(3).click();
     await page.locator('#camera button').nth(2).click();
     await compare();
     await shot('load');
     await page.locator('#power button').last().click();
     assert.ok(await page.evaluate(()=>!layout()[0].lod.some(p=>p.name==='Indicator')));
     await page.locator('#power button').first().click();
     await page.keyboard.press('Escape');
     for(const [index,name] of [[1,'front'],[2,'side'],[3,'top']]){
       await page.locator('#camera button').nth(index).click();
       await shot(name);
     }
     await page.locator('#ids').click();
     await page.locator('#choice').selectOption('apron');
     await shot('apron');
     await page.locator('#camera button').nth(3).click();
     await shot('apron-top');
     await page.locator('#choice').selectOption('pair');
     await page.locator('#camera button').nth(2).click();
     await shot('pair');
     for(const code of ids){
       await page.locator('#choice').selectOption(code);
       await page.locator('#level button').nth(2).click();
       await page.locator('#keys button').nth(['129','133','139'].includes(code)?3:2).click();
       await settle();
       const check=await page.evaluate(()=>[state.id,layout()[0].code,state.level,state.phase,canvas.getContext('webgl2').getError()]);
       assert.deepEqual(check,[code,code,2,['129','133','139'].includes(code)?.265:.5,0]);
     }
     for(const code of ids){
       await page.locator('#choice').selectOption(code);
       await page.locator('#keys button').nth(1).click();
       if(['128','132','138'].includes(code))assert.ok(await page.locator('#revision').isHidden());
       else await compare();
     }
     await page.locator('#choice').selectOption('140');
     await page.locator('#level button').first().click();
     await page.locator('#keys button').nth(2).click();
     await page.locator('#camera button').nth(1).click();
     await shot('pods');
     await compare();
     await page.locator('#choice').selectOption('134');
     await page.locator('#power button').last().click();
     await page.locator('#keys button').nth(1).click();
     const offline=await page.evaluate(()=>{
       const item=layout()[0],radar=item.lod.find(p=>p.name==='Radar'),optic=item.lod.find(p=>p.name==='Optic');
       const m=transform(item,radar)[0],n=transform(item,optic)[0];
       return [item.lod.some(p=>p.name==='Indicator'),Math.abs(m[1])<1e-5,Math.abs(n[1])>.001];
     });
     assert.deepEqual(offline,[false,true,true]);
     await page.locator('#choice').selectOption('138');
     await page.locator('#camera button').last().click();
     await page.locator('#level button').first().click();
     await page.locator('#keys button').nth(2).click();
     await shot('bay');
     await page.setViewportSize({width:390,height:850});
     await page.locator('#choice').selectOption('141');
     await page.locator('#camera button').last().click();
     await compare();
     await shot('phone');
     assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
     assert.ok(await page.evaluate(()=>[...document.querySelectorAll('.hud button')].every(b=>b.hidden||b.getBoundingClientRect().right<=innerWidth)));
     console.log('PASS matched cameras and previous meshes on all 13 revisions');
     console.log('PASS 16 ids, all LOD2 key poses, offline indicator, radar vs optics, 3 aligned views, apron, belly, phone');
   }
   assert.deepEqual(errors,[]);
   console.log('PASS offline select, drag, orange, pose, belly, Esc');
 }finally{await chrome.close()}
})().catch(error=>{console.error(error);process.exitCode=1});
