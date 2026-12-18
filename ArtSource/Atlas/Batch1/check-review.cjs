// Optional offline test. Run with playwright-core on NODE_PATH and Chrome installed.
const { chromium } = require('playwright-core');
const { pathToFileURL } = require('node:url');
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');

const root = path.resolve(process.argv[2] || path.join(__dirname, '../../../Builds/AtlasBatch1/Gallery'));
const url = name => pathToFileURL(path.join(root, name)).href;
async function gallery(page) {
    const image = async block => {
        const el = page.locator('#'+block+' img');
        await el.evaluate(e=>e.decode());
        assert.ok(await el.evaluate(e=>e.naturalWidth>900));
    };
    await page.goto(url('index.html'));
    await image('board');
    assert.equal(await page.locator('#board3d').getAttribute('href'),'Atlas-Batch1-3D.html#site');
    assert.equal(await page.locator('#board img').getAttribute('src'),'jpg/site.jpg');
    assert.match(await page.locator('header .tag').textContent(),/9 款建模已验收/);
    assert.equal(await page.locator('#grid small').filter({hasText:'已通过'}).count(),9);
    assert.equal(await page.locator('#history a').count(),4);
    assert.equal(await page.locator('#boards button').count(),13);
    assert.equal(await page.locator('#deployment .buttons a').count(),5);
    const video=page.locator('#deployment video');
    await video.evaluate(v=>v.play());
    await page.waitForFunction(()=>document.querySelector('video').currentTime>0);
    const movie=await video.evaluate(v=>{v.pause();return [v.videoWidth,v.videoHeight,v.duration]});
    assert.deepEqual(movie.slice(0,2),[2560,1440]);
    assert.ok(Math.abs(movie[2]-8.2)<.01);
    await page.screenshot({path:path.join(__dirname,'../../../Logs/AtlasBatch1/gallery.png')});
    for(const pick of await page.locator('#boards button').all()) {
        await pick.click();
        await image('board');
        const route={'mech-update':'118','mech-side':'118/side','flak-update':'116','flak-front':'116/front',changes:'changes'};
        const key=await pick.getAttribute('data-key');
        if(route[key])
            assert.equal(await page.locator('#board3d').getAttribute('href'),'Atlas-Batch1-3D.html#'+route[key]);
    }
    for(const pick of await page.locator('#families button').all()) {
        await pick.click();
        const key=await pick.getAttribute('data-key');
        const modes=await page.locator('#stills button:visible').all();
        assert.equal(modes.length,({engineers:6,air:7,walker:8})[key]||5);
        for(const button of modes){
            await button.click();
            await image('stage');
            assert.equal(await page.locator('#original').getAttribute('href'),
                await page.locator('#stage .frame').getAttribute('href'));
        }
    }
    assert.equal(await page.locator('#grid article').count(),9);
    for(const link of await page.locator('a').evaluateAll(links=>links.map(a=>a.getAttribute('href'))))
        assert.ok(fs.existsSync(path.join(root,link.split('#')[0])),link);
    for (const width of [1080,820,390,320]) {
        await page.setViewportSize({width,height:800});
        assert.ok(await page.evaluate(()=>document.body.scrollWidth<=innerWidth),'gallery overflow at '+width);
    }
    await page.setViewportSize({width:390,height:844});
    await page.screenshot({path:path.join(__dirname,'../../../Logs/AtlasBatch1/gallery-small.png'),fullPage:true});
    console.log('PASS 13 boards, 31 series images, 9 cards, deployment playback, links and responsive layout');
}
async function versions(page,select,start) {
    const previous=await page.evaluate(()=>Object.keys(meta.prior));
    const expected={site:2,support:0,air:1,walker:1,tanks:0,engineers:0};
    assert.equal(previous.length,expected[start]);
    if (!previous.length) {
        assert.ok(await page.locator('#revisionRow').isHidden());
        return;
    }
    const snapshot=()=>page.evaluate(()=>{
        const {yaw,pitch,zoom,x,y,level,seat,phase}=state;
        return {view:[yaw,pitch,zoom,x,y,level,seat,phase,frame(canvas.width/canvas.height).span],
            models:layout().map(o=>o.k),prior:state.prior};
    });
    for(const id of [...previous,...(start==='site'?['changes','parade']:[start])]) {
        await select.selectOption(id);
        await page.locator('#keys button').last().click();
        const after=await snapshot();
        assert.equal(after.prior,false);
        await page.locator('#revision button').first().click();
        const before=await snapshot();
        assert.equal(before.prior,true);
        assert.deepEqual(before.view,after.view);
        assert.deepEqual(before.models,after.models.map(k=>previous.includes(k)?'old'+k:k));
        assert.ok(await page.locator('#priorFlag').isVisible());
        await page.keyboard.press('v');
        assert.deepEqual(await snapshot(),after);
    }
    if(previous.includes('116')){
        await select.selectOption('116');
        assert.equal(await page.locator('#revision button').last().textContent(),'定稿　v4');
        const keys=page.locator('#keys button');
        const labels=['初始','首管后坐','抬至最高','次管后坐'];
        assert.deepEqual(await keys.allTextContents(),labels);
        for (const j of [1,3,2,0]){
            await keys.nth(j).click();
            assert.equal(await page.evaluate(()=>state.phase),j*.25);
        }
        const motion=await page.evaluate(()=>{
            const item=layout()[0];
            const position=(role,t)=>transform(item,item.lod.find(p=>p.name===role),t)[1];
            return [0,.25,.5,.75].map(t=>['TubeL','TubeR'].map(name=>{
                const offset=position('Flak',t);
                return Math.hypot(...position(name,t).map((q,i)=>q-offset[i]))/item.model.size;
            }));
        });
        for(const [j,pair] of motion.entries())for(const [i,delta] of pair.entries())
            assert.ok(Math.abs(delta-(j===1+2*i ? .069 : 0))<1e-6);
        await page.keyboard.press('v');
        assert.equal(await page.evaluate(()=>layout()[0].lod.filter(p=>p.name.startsWith('Tube')).length),0);
        assert.deepEqual(await keys.allTextContents(),['初始','¼','½','¾']);
        await page.keyboard.press('v');
        assert.deepEqual(await keys.allTextContents(),labels);
        for(const width of [320, 980, 1440]){
            await page.setViewportSize({width,height:940});
            assert.ok(await keys.evaluateAll(nodes=>nodes.every(b=>b.scrollWidth<=b.clientWidth)));
        }
        await page.keyboard.press('Escape');
        await select.selectOption('air');
        await select.selectOption('116');
        assert.deepEqual(await keys.allTextContents(),labels);
    }
    if(previous.includes('118')){
        await select.selectOption('118');
        assert.equal(await page.locator('#revision button').last().textContent(),'定稿　v5');
        const arm=await page.evaluate(()=>{
            const item=layout()[0];
            const at=(role,t)=>transform(item,item.lod.find(p=>p.name===role),t)[1];
            return [.44,.5].map(t=>{
                const base=at('ForeL',t);
                return Math.hypot(...at('Beam',t).map((v,i)=>v-base[i]))/item.model.size;
            });
        });
        assert.ok(arm[0]<1e-6&&Math.abs(arm[1]-.096)<1e-6);
    }
    for (const id of start==='site'?['115','126']:[]) {
        await select.selectOption(id);
        const keys=page.locator('#keys button');
        assert.equal(await keys.count(),5);
        const samples=[];
        for (const key of await keys.all()) {
            await key.click();
            samples.push(await page.evaluate(()=>{
                const item=layout()[0],get=role=>transform(item,item.lod.find(p=>p.name===role));
                return {phase:state.phase,feet:item.lod.filter(p=>p.name.startsWith('Pad')).map(p=>
                    get(p.name)[1].map(v=>v/item.model.size)),barrel:get('Spine')};
            }));
        }
        assert.deepEqual(samples.map(s=>s.phase),[0,.135,.25,.44,.5]);
        const [travel,spread,plant,aim,kick]=samples;
        assert.equal(travel.feet.length,id==='115'?2:4);
        for (const [i,[x,,z]] of travel.feet.entries()) {
            assert.ok(Math.abs(spread.feet[i][0]-x)>.25);
            assert.equal(spread.feet[i][2],z);
            assert.equal(spread.feet[i][0],plant.feet[i][0]);
            assert.ok(Math.abs(plant.feet[i][2]-z+.239)<1e-5);
        }
        assert.deepEqual(plant.feet,aim.feet);
        assert.deepEqual(plant.feet,kick.feet);
        assert.deepEqual(travel.barrel,plant.barrel);
        assert.notDeepEqual(aim.barrel[0],plant.barrel[0]);
        assert.deepEqual(aim.barrel[0],kick.barrel[0]);
        assert.notDeepEqual(aim.barrel[1],kick.barrel[1]);
    }
    await select.selectOption(start);
    console.log('PASS',previous.length,'revised models, matching camera and poses, V shortcut and rig stages');
}
async function alignments(page,select,start) {
    const rows=await page.evaluate(()=>Object.keys(meta.aligned));
    assert.equal(rows.length,start==='site'?8:1);
    for(const id of rows) {
        await select.selectOption(id);
        for(const [index,angle] of [[1,'front'],[2,'side'],[3,'top']]) {
            await page.locator('#camera button').nth(index).click();
            const result=await page.evaluate(()=>{
                const items=layout();
                return [location.hash,state.yaw,state.pitch,items.map(o=>Math.round(o.yaw/rad)),
                    items.every((item,k)=>k===0||items[k-1].pos[0]<item.pos[0])];
            });
            assert.equal(result[0],'#'+id+'/'+angle);
            assert.equal(result[1],0);
            assert.equal(result[2],angle==='top'?90:3);
            assert.ok(result[3].every(yaw=>yaw===(angle==='side'?90:0)));
            assert.ok(result[4]);
        }
        await page.locator('#camera button').first().click();
        assert.equal(await page.evaluate(()=>state.alignment),'');
    }
    if (start==='site'){
        for(const [hash,yaw,pitch] of [['118/side',-90,3],['116/front',0,3],['118/near',0,55],['116/tactical',0,65]]) {
            await page.goto(url('Atlas-Batch1-3D.html')+'#'+hash);
            await page.waitForFunction(([id,y,p])=>state.id===id&&state.yaw===y&&state.pitch===p,[hash.split('/')[0],yaw,pitch]);
            assert.equal(await page.evaluate(()=>location.hash),'#'+hash);
            await page.keyboard.press('v');
            assert.equal(await page.evaluate(()=>state.prior),true);
            await page.keyboard.press('v');
        }
        await page.goto(url('Atlas-Batch1-3D.html')+'#changes/side');
        await page.waitForFunction(()=>state.id==='changes'&&state.alignment==='side');
        const pose=()=>page.evaluate(()=>[state.level,state.pitch,state.yaw,frame(canvas.width/canvas.height).span,
            layout().map(o=>[o.code,o.pos,o.yaw])]);
        const fixed=await pose();
        await page.keyboard.press('v');
        assert.deepEqual(await pose(),fixed);
        assert.equal(await page.evaluate(()=>state.prior),true);
        await select.selectOption('118');
        await page.keyboard.press('Escape');
        assert.deepEqual(await pose(),fixed);
        assert.equal(await page.evaluate(()=>state.prior),true);
        await page.keyboard.press('v');
    }
    await select.selectOption(start);
    console.log('PASS',rows.length,'lineups in front, profile and top projections');
}
async function models(page, keys) {
    await page.setViewportSize({ width:1440, height:940 });
    await page.goto(url(process.argv[3] || 'Atlas-Batch1-3D.html'));
    await page.locator('#loading').waitFor({ state:'hidden' });
    assert.equal(await page.locator('#view').isVisible(), true);
    const select = page.locator('#choice');
    const labels = await select.locator('option').evaluateAll(options => options.map(e => e.value));
    const start=await select.inputValue();
    assert.equal(labels.length, start==='walker'?3:start==='site'?30:4);
    await page.screenshot({path:path.join(__dirname,'../../../Logs/AtlasBatch1/page.png')});
    for (const key of keys) assert.ok(labels.includes(key));
    // Drive the normal click path using the center of each projected rest pose.
    let pickCount=0;
    for (const board of start==='site'?['base','parade','changes',start]:[start]) {
        if (board!==await select.inputValue()){
            await page.goto(url('Atlas-Batch1-3D.html')+'#'+board);
            await page.waitForFunction(id=>document.querySelector('#choice').value===id,board);
            await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
            await page.screenshot({path:path.join(__dirname,'../../../Logs/AtlasBatch1/web-'+board+'.png')});
        }
        const taps = await page.evaluate(() => {
            const box = canvas.getBoundingClientRect(), cam = frame(canvas.width / canvas.height);
            const b=cam.b, scale=box.height/cam.span;
            return layout().map(item => {
                const [x,y]=item.pos,z=item.model.size*(+item.code===118 ? 1.54 : .77);
                return [item.code,box.left+box.width/2+(x*b[0]+y*b[3]+cam.x)*scale,
                    box.top+box.height/2-(x*b[1]+y*b[4]+z*b[7]+cam.y)*scale];
            });
        });
        for (const [code,x,y] of taps) {
            await page.mouse.click(x,y);
            assert.equal(await select.inputValue(),code,board+' -> '+code);
            await page.keyboard.press('Escape');
            assert.equal(await select.inputValue(),board);
        }
        pickCount+=taps.length;
    }
    if(start==='site')assert.equal(pickCount,16+14+2+9);
    await versions(page,select,start);
    await alignments(page,select,start);
    const yaw = await page.evaluate(() => state.yaw);
    const box = await page.locator('#view').boundingBox();
    const cx = box.x + box.width/2, cy = box.y + box.height/2;
    await page.mouse.move(cx, cy);
    await page.mouse.down();
    await page.mouse.move(cx+115,cy-35,{steps:6});
    await page.mouse.up();
    assert.ok(Math.abs(await page.evaluate(() => state.yaw)-yaw) > 25);
    await page.setViewportSize({ width:960, height:700 });
    const count = await page.evaluate(() => {
        const gl = canvas.getContext('webgl2');
        let checks=0;
        for (const id of Object.keys(all)) {
            choose(id);
            for (let level=0;level<3;level++) {
                Object.assign(state,{level,phase:.5,seat:level*4});
                render();
                if(gl.getError()!==gl.NO_ERROR)throw Error(id+' WebGL');
                const items=layout(),cam=frame(canvas.width/canvas.height),b=cam.b;
                for(const item of items) for(const part of item.lod){
                    const [m,[a,d,c]]=transform(item,part);
                    for(let i=part.start*5,end=i+part.count*5;i<end;i+=5){
                        const u=coords[i],v=coords[i+1],w=coords[i+2];
                        const x=a+m[0]*u+m[3]*v+m[6]*w;
                        const y=d+m[1]*u+m[4]*v+m[7]*w;
                        const z=c+m[2]*u+m[5]*v+m[8]*w;
                        const nx=Math.abs(x*b[0]+y*b[3]+cam.x)*2/cam.span*canvas.height/canvas.width;
                        const ny=Math.abs(x*b[1]+y*b[4]+z*b[7]+cam.y)*2/cam.span;
                        if(!(nx<1&&ny<1))throw Error(id+' clipping '+part.name+' '+[nx,ny]);
                    }
                }
                checks++;
            }
        }
        return checks;
    });
    assert.equal(count,labels.length*3);
    if (labels.includes('168')) {
        for (const id of ['168','169']) {
            await select.selectOption(id);
            await page.locator('#power button').last().click();
            const movement = await page.evaluate(() => {
                const item=layout()[0], grab=item.lod.find(p=>p.name.startsWith('Grab'));
                return [item.sea,item.pos[2]/item.model.size,transform(item,grab,.5)[1][2]-transform(item,grab,0)[1][2]];
            });
            assert.equal(movement[0],true);
            assert.ok(Math.abs(movement[1]+.364)<.00001 && movement[2]>.2);
            await page.locator('#power button').first().click();
            assert.equal(await page.evaluate(()=>layout()[0].pos[2]),0);
        }
    }
    const single = await page.evaluate(()=>Object.keys(singles).find(k=>study(k)));
    await select.selectOption(single);
    await page.locator('#level button').first().click();
    await page.locator('#seats button').first().click();
    await page.waitForTimeout(200);
    await page.screenshot({path:path.join(__dirname,'../../../Logs/AtlasBatch1/'+single+'-web.png')});
    await page.locator('#play').click();
    await page.waitForFunction(()=>Number(document.querySelector('#pose').value)>0);
    await page.locator('#play').click();
    await page.locator('#paint button').last().click();
    assert.equal(await page.locator('#seats button').first().isDisabled(),true);
    await page.locator('#paint button').first().click();
    for (const width of [1024,820,390,320]) {
        await page.setViewportSize({width,height:768});
        assert.equal(await page.evaluate(() => document.body.scrollWidth <= innerWidth),true);
    }
    console.log('PASS',labels.length,'choices',pickCount,'picks',count,'views, orbit, poses, silhouette and responsive layout');
}

(async () => {
    const browser = await chromium.launch({channel:'chrome',headless:true});
    try {
        const page = await browser.newPage({ viewport:{width:1440,height:940},locale:'zh-CN' });
        const errors = [];
        page.on('pageerror', e => errors.push(String(e)));
        page.on('console', m => { if (m.type()==='error') errors.push(m.text().slice(0,200)); });
        page.on('request', r => { if (/^https?:/.test(r.url())) errors.push('External dependency'); });
        page.setDefaultTimeout(30000);
        if (!process.argv[3]) await gallery(page);
        await models(page,[]);
        assert.deepEqual(errors,[]);
    } finally { await browser.close(); }
})().catch(e=>{ console.error(e); process.exitCode=1; });
