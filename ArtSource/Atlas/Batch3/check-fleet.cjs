// Test the unpacked package directly over file://. Never reaches a development server.
const path=require('node:path'),fs=require('node:fs'),assert=require('node:assert/strict');
const {chromium}=require('playwright-core'),{pathToFileURL,fileURLToPath}=require('node:url');
const base=path.resolve(__dirname,'../../../Builds/AtlasBatch3');
const dest=path.resolve(process.argv[2]||path.join(base,'Gallery'));
const out=path.join(base,'Work/Views');fs.mkdirSync(out,{recursive:true});
const source=arg=>pathToFileURL(path.join(dest,arg)).href;
const model=JSON.parse(fs.readFileSync(path.join(dest,'Atlas-Fleet-3D.json'),'utf8'));
(async()=>{
 const b=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
  const tab=await b.newPage({viewport:{width:1440,height:900}});
  const errors=[];
  tab.on('pageerror',e=>errors.push(e.message));
  tab.on('console',m=>{if(m.type()==='error')errors.push(m.text().slice(0,240))});
  tab.on('request',r=>{if(/^https?:/.test(r.url()))errors.push(r.url())});
  const frame=()=>tab.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r()))));
  async function view(file,hash){
   await tab.goto(source(file)+'#'+hash);
   await tab.waitForFunction(()=>window.reviewReady||document.querySelector('#error')?.textContent.includes('未能'),null,{timeout:45000});
   assert.equal(await tab.locator('#error').isHidden(),true,await tab.locator('#error').textContent());
  }
  await tab.goto(source('index.html'));
  const home=await tab.evaluate(async()=>{
   const pictures=Array.from(document.images);
   await Promise.all(pictures.map(img=>{img.loading='eager';return img.decode()}));
   return {hrefs:Array.from(document.links,a=>a.href),images:pictures.length,ships:document.querySelectorAll('article').length}
  });
  assert.equal(home.ships,8);assert.equal(home.images,9);assert.equal(home.hrefs.length,50);
  for(const url of home.hrefs){
   const file=fileURLToPath(url);
   assert.ok(file.startsWith(dest+path.sep)&&fs.statSync(file).isFile(),url);
  }
  for(const [width,height] of [[390,844],[1440,900]]){
   await tab.setViewportSize({width,height});await frame();
   assert.ok(await tab.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
  }
  console.log('Index: 50 links and 9 images offline. Desktop and phone widths.');
  await view(model.page,'fleet');
  const checks=await tab.evaluate(async units=>{
   const click=id=>document.querySelector(id).click();
   const show=()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r())));
   const ids=Object.keys(units);const errors=[];let loads=0;
   for(const k of ids){
    click('[data-pick="'+k+'"]');click('#active');await show();
    if(document.querySelector('#revision').value!==units[k].version)errors.push(k+' default');
    const pose=document.querySelector('#pose');
    const level=document.querySelector('#grade');
    const before=document.querySelector('#viewinfo').textContent;
    for(const j of [0,1,2]){
     level.selectedIndex=j;level.dispatchEvent(new Event('change'));await show();
     if(!document.querySelector('#status').textContent.includes(units[k].counts[j].toLocaleString('en-US')))errors.push(k+' lod '+j);
     if(pose.value!=='100'||level.hidden)errors.push(k+' moving assembly');loads++
    }
    for(const j of [1,0]){
     document.querySelector('#viewport').dispatchEvent(new KeyboardEvent('keydown',{key:'v',bubbles:true}));await show();
     if(document.querySelector('#viewinfo').textContent!==before||pose.value!=='100'||level.hidden!==!!j)errors.push(k+' comparison')
    }
    click('#team');click('#mono');click('#reset')
   }
   level0();
   function level0(){let g=document.querySelector('#grade');g.selectedIndex=0;g.dispatchEvent(new Event('change'))}
   click('[data-pick="carriers"]');click('#active');await show();
   if(document.querySelector('#traffic').value!=='selected'||document.querySelector('#traffic').hidden)errors.push('deck');
   click('[data-pick="fleet"]');await show();return {loads,errors}
  },model.units);
  assert.deepEqual(checks,{loads:24,errors:[]});
  for(const [width,height] of [[1440,900],[1024,768],[768,1024],[390,844],[360,740]]){
   await tab.setViewportSize({width,height});await frame();
   const metrics=await tab.evaluate(()=>[document.body.scrollWidth,document.documentElement.scrollHeight,document.querySelector('#viewport').clientHeight]);
   assert.ok(metrics[0]<=width+1&&metrics[1]<=height+1&&metrics[2]>210,JSON.stringify({width,height,metrics}));
   if(width===1440||width===390)await tab.screenshot({path:path.join(out,'fleet-'+width+'.png')})
  }
  console.log('FBX',checks.loads,'detail levels. Pose retained on comparison. 5 viewports.');
  await tab.setViewportSize({width:1280,height:800});
  await view('Atlas-Batch3-3D.html','subs');
  assert.match(await tab.locator('#serial').textContent(),/104 v03.*120 v03/);
  await tab.locator('#active').click();await frame();
  await tab.goto(source('Atlas-URP.html')+'#120/bow');
  assert.equal(await tab.locator('#views img').count(),4);
  const review=await tab.evaluate(async()=>{
   const checked=new Set();
   for(const a of document.querySelectorAll('nav button')){
    a.click();
    for(const btn of Array.from(document.querySelectorAll('#tools button'))){
     btn.click();
     for(const img of document.images){
      if(checked.has(img.src))continue;await img.decode();
      if(img.naturalWidth!==2560||img.naturalHeight!==1440)throw Error(img.src);
      checked.add(img.src)
     }
    }
   }
   return [checked.size,document.querySelectorAll('nav button').length]
  });
  assert.deepEqual(review,[83,13]);console.log('URP 83 frames and 13 selections.');
  await tab.goto(source('Atlas-Surface-Review.html'));
  await tab.waitForFunction(()=>document.querySelector('canvas')?.width>350,null,{timeout:20000});
  assert.deepEqual(errors,[]);console.log('No remote requests or browser errors.')
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
