const root=require('node:path').resolve(__dirname,'../../..'),path=require('node:path'),fs=require('node:fs');
const {chromium}=require('playwright-core'),{pathToFileURL}=require('node:url');
(async()=>{
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader']});
 try{
 const page=await chrome.newPage({viewport:{width:1550,height:1050}});
 page.on('pageerror',e=>console.error(e.message));
 await page.goto(pathToFileURL(path.join(root,'Builds/AtlasBatch3/Work/plate.html')).href);
 await page.waitForFunction(()=>window.ready);
 for(const arg of process.argv.slice(2)){
  const [name,list,mode='two']=arg.split(':');
  const png=await page.evaluate(async ([ids,mode])=>{await window.makePlate(ids,mode);return document.querySelector('canvas').toDataURL('image/png').split(',')[1]},[list.split(','),mode]);
  const out=path.join(root,'docs/replays/atlas/batch3',name+'.png');
  const bytes=Buffer.from(png,'base64');
  if(fs.existsSync(out)&&!fs.readFileSync(out).equals(bytes))throw Error('Choose a new plate name: '+name);
  fs.writeFileSync(out,bytes);console.log(name,bytes.length)
 }
 }finally{await chrome.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
