const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const {chromium}=require('playwright-core'),{pathToFileURL}=require('node:url');
const folder=path.resolve(__dirname,'../../../Builds/AtlasBatch3');
const out=path.join(folder,'Work/Views');fs.mkdirSync(out,{recursive:true});
(async()=>{
 const b=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
 const page=await b.newPage({viewport:{width:1450,height:900}});
 const bad=[];
 page.on('pageerror',e=>{console.error(e);bad.push(e.message)});
 page.on('console',m=>{if(m.type()==='error'){console.error(m.text());bad.push(m.text())}});
 await page.goto(pathToFileURL(path.join(folder,'Gallery/Atlas-Batch3-3D.html')).href+'#'+(process.argv[2]||'destroyers'));
 await page.waitForFunction(()=>window.reviewReady||document.querySelector('#error').innerText.includes('未能'),null,{timeout:16000});
 assert.equal(await page.locator('#error').isHidden(),true);
 const frame=()=>page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
 const cap=async name=>{await frame();await page.screenshot({path:path.join(out,name+'.png')});console.log(name,await page.locator('#serial').textContent())};
 await cap('group');
 await page.locator('#active').click();await cap('active');
 await page.locator('[data-view=top]').click();await cap('active-top');
 if(process.argv[3]==='brief')return;
 if(process.argv[2]==='carriers'){
  await page.locator('[data-pick="144"]').click();await page.locator('#reset').click();
  for(const mode of ['aft','138','131']){
   await page.locator('#traffic').selectOption(mode);
   await page.locator('#active').click();await frame();
   assert.equal(await page.locator('#traffic').inputValue(),mode);
   await cap('144-'+mode);
  }
  await page.locator('[data-pick="carriers"]').click();await page.locator('#reset').click();
 }
 await page.locator('#labels button').first().click();
 const stamp=()=>page.locator('#viewport').evaluate(c=>c.toDataURL().slice(-95000));
 await frame();const before=await stamp(),r=await page.locator('#viewport').boundingBox();
 await page.mouse.move(r.x+r.width/2,r.y+r.height/2);await page.mouse.down();await page.mouse.move(r.x+r.width*.8,r.y+r.height*.65,{steps:3});await page.mouse.up();await frame();
 assert.notEqual(await stamp(),before);
 await page.mouse.wheel(0,-110);await frame();await page.locator('#reset').click();await page.locator('#water').click();await cap('water');
 await page.locator('#team').click();await page.locator('[data-view=side]').click();await cap('side');
 await page.locator('#mono').click();await frame();await page.locator('#reset').click();
 const ids=await page.locator('#units button:not(.type)').evaluateAll(nodes=>nodes.map(x=>x.dataset.pick).filter(x=>/^\d+$/.test(x)));
 for(const id of ids){
  await page.locator('[data-pick="'+id+'"]').click();await frame();
  await page.locator('#rest').click();await frame();const rest=await stamp();
  await page.locator('#active').click();await cap(id+'-pose');
  assert.notEqual(await stamp(),rest,id+' pose unchanged');
  if(await page.locator('#revision').isVisible()){
    let old=await page.locator('#revision').inputValue();await page.keyboard.press('v');await frame();assert.notEqual(await page.locator('#revision').inputValue(),old)
  }
 }
 await page.setViewportSize({width:410,height:820});await cap('narrow');assert.equal(bad.length,0);console.log('PASS')
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
