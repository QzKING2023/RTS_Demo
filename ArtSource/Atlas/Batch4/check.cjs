const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const {chromium}=require('playwright-core'),{pathToFileURL,fileURLToPath}=require('node:url');
const out=path.resolve(__dirname,'../../../Builds/AtlasBatch4/Studio');
const gallery=path.resolve(process.argv[2]&&process.argv[2]!=='quick'?process.argv[2]:path.join(out,'../Gallery'));
const file=n=>pathToFileURL(path.join(gallery,n)).href;
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
  const page=await browser.newPage({viewport:{width:1440,height:900}}),errors=[];
  page.on('pageerror',e=>{errors.push(e.message);console.error(e.message.slice(0,260))});
  page.on('console',m=>{if(m.type()==='error'){errors.push(m.text());console.error(m.text().slice(0,255))}});
  page.on('request',r=>{if(/^https?:/.test(r.url()))errors.push(r.url())});
  const stable=()=>page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r()))));
  const click=async(group,key)=>{await page.click('#'+group+' [data-key="'+key+'"]');await stable()};
  const state=()=>page.evaluate(()=>window.inspectModel());
  const shot=async name=>{await stable();await page.screenshot({path:path.join(out,name+'.png'),fullPage:true})};
  await page.goto(file('Atlas-Batch4-3D.html'),{timeout:60000});
  await page.waitForFunction(()=>window.reviewReady||!document.getElementById('error').hidden,null,{timeout:45000});
  assert.equal(await page.locator('#error').isHidden(),true,await page.locator('#error').textContent());
  await shot('viewer');const initial=await state();console.log(initial);
  assert.equal(initial.sockets,32);assert.equal(initial.parts,40);assert.ok(initial.triangles>58000);
  await click('views','side');await shot('v03-side');
  const side=await state();await page.keyboard.press('v');await stable();const old=await state();
  assert.equal(old.active,'v02');assert.equal(old.parts,36);assert.equal(old.angle,side.angle);assert.equal(old.zoom,side.zoom);await shot('v02-side');
  await click('versions','v03');await click('modes','exit');await shot('exit');
  await click('modes','scale');await shot('size');
  await click('modes','dive');await shot('dive');
  await page.setViewportSize({width:390,height:844});await click('modes','operation');await shot('mobile');
  if(process.argv[2]==='quick')return;
  for(const id of [115,102,113,111,116,124,123]){
   await click('modes','exit');await page.selectOption('#vehicle',String(id));await stable();
   assert.equal((await state()).vehicleId,id);
  }
  await click('modes','scale');await shot('sizes-mobile');
  await page.locator('#tags button').first().click();await stable();await page.keyboard.press('Escape');
  await page.setViewportSize({width:1366,height:768});await click('modes','operation');await shot('laptop');
  await click('modes','dive');for(const d of [8,14,6]){await click('depth',d);assert.equal((await state()).depth,d)}
  await click('modes','work');await shot('work');await click('modes','drive');await click('views','aa');await shot('aa-close');
  for(const d of [1,2,0]){await click('lod',d);assert.equal((await state()).lod,d)}
  for(const s of [4,8,0]){await click('paint',s);assert.equal((await state()).seat,s)}
  await click('views','iso');const before=await state();
  await page.mouse.move(502,307);await page.mouse.down();await page.mouse.move(682,349,{steps:4});await page.mouse.up();await stable();
  assert.notEqual((await state()).angle,before.angle);
  await page.mouse.wheel(0,-118);await stable();assert.ok((await state()).zoom>1);
  await page.locator('#reset').click();await page.keyboard.press('Space');await stable();await stable();
  assert.ok((await state()).playing);await page.keyboard.press('Space');await stable();const paused=await state();
  assert.ok(!paused.playing&&paused.frame>0);
  await page.keyboard.press('ArrowRight');assert.equal((await state()).frame,Math.round(paused.frame)+1);
  await page.keyboard.press('ArrowLeft');
  for(const [width,height] of [[1920,1080],[1280,720],[390,844],[360,760]]){
     await page.setViewportSize({width,height});await stable();
     assert.ok(await page.evaluate(()=>document.querySelector('canvas').height>10&&document.querySelector('canvas').clientHeight<=innerHeight),'canvas height '+width);
     const off=await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth||Array.from(document.querySelectorAll('button,select')).some(b=>b.offsetWidth&&b.scrollWidth>b.clientWidth+1&&b.tagName!=='SELECT'));
     assert.ok(!off,'horizontal overflow at '+width);
  }
  assert.deepEqual(errors,[]);console.log('Browser proof passed');
 } finally {await browser.close()}
})().catch(e=>{console.error(String(e).slice(0,480));process.exitCode=1})
