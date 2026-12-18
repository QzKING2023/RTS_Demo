// Optional offline test. Run with playwright-core on NODE_PATH and Chrome installed.
const { chromium } = require('playwright-core');
const { pathToFileURL } = require('node:url');
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');

const root = path.resolve(process.argv[2] || path.join(__dirname, '../../../Builds/AtlasM1d/Gallery'));
const url = name => pathToFileURL(path.join(root, name)).href;
async function stills(page) {
    await page.goto(url('index.html'));
    assert.equal(await page.locator('.status').textContent(), '8 款建模已验收');
    const links = await page.locator('#jump a').evaluateAll(nodes => nodes.map(a => a.getAttribute('href')));
    assert.deepEqual(links, ['tactical.jpg','states.jpg','native.txt','native-43.txt','clearance.txt']);
    for(const file of links) assert.ok(fs.statSync(path.join(root,file)).size > 400, file);
    const listing = await page.evaluate(() => entries.map(({id, frames, thumb, web}) => ({id,frames,thumb,web})));
    assert.equal(listing.length, 20);
    const paths = new Set(listing.flatMap(item => [item.thumb,...item.frames.map(f => f[2])]));
    for (const [prefix,n] of [['art/',18],['urp/',38],['thumb/',20]])
        assert.equal([...paths].filter(p => p.startsWith(prefix)).length, n, prefix);
    for (const file of paths) assert.ok(fs.statSync(path.join(root,file)).size > 1000, file);
    const select = page.locator('#choose');
    for (const item of listing) {
        await select.selectOption(item.id);
        assert.equal(await page.locator('#web').getAttribute('href'), 'Atlas-M1d-3D.html#' + item.web);
        for(const [key,,file] of item.frames) {
            await page.locator('[data-key="'+key+'"]').click();
            const visible = page.locator('#image');
            await visible.evaluate(img => img.decode());
            assert.equal(await visible.getAttribute('src'), file);
            assert.equal(await page.locator('#original').getAttribute('href'), file);
            assert.equal(await page.locator('#err').isVisible(), false);
        }
    }
    await select.selectOption('urp-sentinel');
    await page.locator('[data-key=off]').click();
    await page.locator('#next').click();
    assert.equal(await select.inputValue(), 'urp-halo');
    assert.equal(await page.locator('#image').getAttribute('src'), 'urp/halo-off.png');
    await page.goto(url('index.html')+'#urp-arc/side');
    await page.waitForFunction(() => document.querySelector('#image').getAttribute('src')==='urp/arc-profile-43.png');
    await page.locator('#image').evaluate(img=>img.decode());
    for (const width of [1366,820,390,320]) {
        await page.setViewportSize({width,height:768});
        assert.equal(await page.evaluate(() => document.body.scrollWidth <= innerWidth),true);
    }
    console.log('PASS 20 entries, 18 Blender stills, 38 Windows previews and associated links');
    return new Set(listing.map(item => item.web));
}

async function models(page, keys) {
    await page.setViewportSize({ width:1440, height:940 });
    await page.goto(url('Atlas-M1d-3D.html'));
    await page.locator('#loading').waitFor({ state:'hidden' });
    assert.equal(await page.locator('#view').isVisible(), true);
    const select = page.locator('#choice');
    const labels = await select.locator('option').evaluateAll(options => options.map(e => e.value));
    assert.equal(labels.length, 23);
    for (const key of keys) assert.ok(labels.includes(key));
    // Drive the normal click path using the center of each projected rest pose.
    const taps = await page.evaluate(() => {
        const box = canvas.getBoundingClientRect(), cam = frame(canvas.width / canvas.height);
        const b=cam.b, scale=box.height/cam.span;
        return layout().map(item => {
            const [x,y]=item.pos,z=item.model.size*(+item.code>=166 ? .36 : .69);
            return [item.code,box.left+box.width/2+(x*b[0]+y*b[3]+cam.x)*scale,
                box.top+box.height/2-(x*b[1]+y*b[4]+z*b[7]+cam.y)*scale];
        });
    });
    for (const [code,x,y] of taps) {
        await page.mouse.click(x,y);
        assert.equal(await select.inputValue(),code);
        await page.keyboard.press('Escape');
        assert.equal(await select.inputValue(),'site');
    }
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
    assert.equal(count,69);
    await select.selectOption('167');
    await page.locator('#power button').last().click();
    assert.equal(await page.locator('#pose').isVisible(),false);
    await page.locator('#power button').first().click();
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
    console.log('PASS 23 choices, 8 picks, orbit, 69 scene/LOD views, power, motion and silhouette');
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
        await models(page,await stills(page));
        assert.deepEqual(errors,[]);
    } finally { await browser.close(); }
})().catch(e=>{ console.error(e); process.exitCode=1; });
