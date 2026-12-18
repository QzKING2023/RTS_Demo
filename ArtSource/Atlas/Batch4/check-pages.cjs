const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const {chromium}=require('playwright-core'),{pathToFileURL,fileURLToPath}=require('node:url');
const out=path.resolve(__dirname,'../../../Builds/AtlasBatch4/Studio');
const gallery=path.resolve(process.argv[2]||path.join(out,'../Gallery'));
fs.mkdirSync(out,{recursive:true});
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
  const page=await browser.newPage(),errors=[],deepLinks=new Set(),results=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.on('console',m=>{if(m.type()==='error')errors.push(m.text().slice(0,300))});
  page.on('request',r=>{if(/^https?:/.test(r.url()))errors.push(r.url())});
  for(const name of ['index','Atlas-URP']){
   const href=pathToFileURL(path.join(gallery,name+'.html')).href;
   await page.goto(href,{waitUntil:'domcontentloaded'});
   const links=await page.evaluate(async()=>{
    const photos=Array.from(document.images);
    for(const im of photos)im.loading='eager';
    await Promise.all(photos.map(im=>im.decode()));
    return {urls:Array.from(document.links,a=>a.href),imgs:photos.map(im=>im.naturalWidth)};
   });
   assert.equal(links.imgs.length,name==='index'?11:24);
   assert.ok(links.imgs.every(w=>w>1600));
   for(const str of links.urls){
    const url=new URL(str);
    assert.equal(url.protocol,'file:');
    assert.ok(fs.statSync(fileURLToPath(url)).isFile());
    if(url.hash&&url.hash!=='#top'){
     if(url.pathname.endsWith('/Atlas-Batch4-3D.html'))deepLinks.add(str);
     else if(url.pathname.endsWith('/index.html'))assert.equal(url.hash,'#motion');
     else throw Error(url.href);
    }
   }
   for(const [width,height] of [[1440,900],[1024,768],[768,900],[390,844],[360,740]]){
    await page.setViewportSize({width,height});
    const overflow=await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth||[...document.querySelectorAll('a,button')].some(b=>b.clientWidth&&b.scrollWidth>b.clientWidth+1));
    assert.equal(overflow,false,name+' '+width);
    await page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(done))));
    if(width===1440||width===390)await page.screenshot({path:path.join(out,name+'-'+width+'.png')});
   }
   if(name==='index'){
    assert.equal(await page.locator('#motion').count(),1);
    const video=page.locator('video');
    await page.waitForFunction(()=>document.querySelector('video').readyState>=1);
    assert.deepEqual(await video.evaluate(v=>[v.videoWidth,v.videoHeight,v.duration]),[1920,1080,32]);
    const cuts=await page.locator('[data-t]').evaluateAll(els=>els.map(el=>Number(el.dataset.t)));
    assert.deepEqual(cuts,[0,135,225,313,415,607,709,810]);
    for(const t of cuts){
     await page.locator('[data-t="'+t+'"]').click();
     await page.waitForFunction(t=>{const v=document.querySelector('video');return !v.paused&&!v.seeking&&v.readyState>=2&&v.currentTime>=t/30-.001},t);
     assert.ok(Math.abs((await video.evaluate(v=>{v.pause();return v.currentTime}))-t/30)<1);
    }
   }
   results.push({name,links:links.urls.length,images:links.imgs.length});
  }
  assert.equal(deepLinks.size,3);
  for(const target of deepLinks){
   await page.goto('about:blank');
   await page.goto(target,{timeout:60000});
   await page.waitForFunction(()=>window.reviewReady,null,{timeout:45000});
   const state=await page.evaluate(()=>window.inspectModel());
   const opts=new URLSearchParams(new URL(target).hash.slice(1));
   if(opts.has('mode'))assert.equal(state.mode,opts.get('mode'));
   if(opts.has('camera'))assert.equal(state.view,opts.get('camera'));
   assert.equal(state.active,'v03');assert.equal(state.sockets,32);
  }
  assert.deepEqual(errors,[]);
  console.log(JSON.stringify({results,chapters:8,deepLinks:deepLinks.size,browser:browser.version()}));
 }finally{await browser.close()}
})().catch(e=>{console.error(String(e.stack).slice(0,780));process.exitCode=1});
