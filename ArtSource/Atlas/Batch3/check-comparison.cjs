const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const {chromium}=require('playwright-core');
const dir=path.resolve(__dirname,'../../../Builds/AtlasBatch3'),out=path.join(dir,'Work/Views');
const local=pathToFileURL(path.join(dir,'Gallery/Atlas-Surface-Review.html')).href;
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
  const errors=[],page=await browser.newPage({viewport:{width:1540,height:948}});
  page.on('pageerror',e=>errors.push(e.message));
  page.on('console',m=>{if(m.type()==='error')errors.push(m.text())});
  const go=async url=>{await page.goto(url);await page.waitForFunction(()=>window.reviewReady,null,{timeout:12000})};
  const frame=()=>page.evaluate(()=>new Promise(f=>requestAnimationFrame(()=>requestAnimationFrame(f))));
  const cap=async name=>{await frame();await page.screenshot({path:path.join(out,'Review-'+name+'.png')})};
  const click=q=>page.locator(q).click();
  const val=async (selector,v)=>{await page.locator(selector).fill(String(v));await frame()};
  const shape=async()=>{
    await frame();
    const overlaps=await page.evaluate(()=>{
     const r=[...document.querySelectorAll('.ship')].filter(x=>!x.hidden).map(x=>x.getBoundingClientRect());let bad=[];
     for(let i=0;i<r.length;i++)for(let j=0;j<i;j++){
      if(Math.min(r[i].right,r[j].right)-Math.max(r[i].left,r[j].left)>1&&Math.min(r[i].bottom,r[j].bottom)-Math.max(r[i].top,r[j].top)>1)bad.push([i,j])
     }
     if(document.documentElement.scrollWidth>innerWidth+1)bad.push('horizontal page overflow');
     return bad
    });assert.deepEqual(overlaps,[],page.url())
  };
  await go(process.argv[2]||local);await shape();
  const labels=async()=>page.locator('.ship').allTextContents();
  assert.deepEqual(await labels(),['143航母v02','144重航母v02','119战列舰v02']);
  assert.match(await page.locator('#metrics').textContent(),/70\.2%/);await cap('Chosen');
  await click('#pose');await click('#angles [data-k=front]');await cap('Chosen-pose');
  await click('#reset');await click('[data-k=base]');
  assert.match(await page.locator('#metrics').textContent(),/127\.7%/);await cap('Original');
  await click('[data-k=mixed]');await cap('Mixed');
  assert.equal(await page.locator('#ao').innerText(),'75%');
  await page.keyboard.down('o');await frame();assert.match(await page.locator('#mode').innerText(),/原比例/);
  await page.keyboard.up('o');await frame();assert.match(await page.locator('#mode').innerText(),/75%/);
  await click('#tie');await val('#s144',173);await val('#s143',131);await val('#air',62);
  assert.equal(await page.locator('#b144').innerText(),'173%');
  await page.locator('#p143').selectOption('138');await page.locator('#p144').selectOption('131');
  await click('#berth [data-k=offset]');await click('#pose');await click('#seat');
  await page.waitForFunction(()=>location.hash.includes('y=173')&&location.hash.includes('a=62')&&location.hash.includes('seat=1'));
  const url=page.url();await go(url);
  assert.equal(await page.locator('#p144').inputValue(),'131');
  assert.equal(await page.locator('#s144').inputValue(),'173');
  await click('#copy');await page.waitForFunction(()=>!document.querySelector('#fallback').hidden||document.querySelector('#msg').innerText.includes('已复制'));
  if(await page.locator('#fallback').isVisible())assert.match(await page.locator('#fallback').inputValue(),/173%/);
  await click('[data-id="144"]');assert.equal((await labels()).length,1);
  await page.keyboard.press('Escape');assert.equal((await labels()).length,3);
  await click('#reset');await click('[data-k=pair]');assert.equal((await labels()).length,2);
  await click('#scopes [data-k=fleet]');
  await shape();assert.deepEqual((await labels()).slice(0,3),['114轻驱v03','117驱逐舰v03','142重驱v03']);
  await cap('Fleet');await click('#angles [data-k=front]');await shape();await cap('Oblique');
  await click('#angles [data-k=side]');await shape();await cap('Side');
  for(const [w,h] of [[1280,720],[1024,768],[768,1024],[390,844],[360,740]]){
   await page.setViewportSize({width:w,height:h});await click('#scopes [data-k=fleet]');await shape();
   await click('#recipes [data-k=large]');await shape();
   await click('#angles [data-k=side]');await shape();
   await click('#reset');await shape();
   if(w===390)await cap('Portrait')
  }
  await page.setViewportSize({width:1440,height:900});await click('#reset');await frame();
  const c=page.locator('#gl'),r=await c.boundingBox();
  const stamp=()=>c.evaluate(x=>x.toDataURL().slice(-90000));
  const before=await stamp();
  await page.mouse.move(r.x+r.width*.5,r.y+r.height*.5);await page.mouse.down();await page.mouse.move(r.x+r.width*.61,r.y+r.height*.56,{steps:5});await page.mouse.up();await frame();
  assert.notEqual(await stamp(),before);await page.mouse.wheel(0,-145);await frame();await click('#reset');
  assert.deepEqual(errors,[]);console.log('PASS 6 registered ships, 2 aircraft, 4 presets, adjustments, hold, seat, pose, camera, 5 viewport sizes, restore & copy');
 }finally{await browser.close()}
})().catch(e=>{console.error(e.message);process.exitCode=1})
