// A dedicated page owns the study, so changing the material caches cannot affect the spectator.
import {fileURLToPath} from 'node:url';
export async function captureModels(browser,out) {
 const page=await browser.newPage({viewport:{width:1024,height:704}});
 page.on('pageerror',console.error);
 await page.goto(new URL('Live.html?capture&pause&t=1.65&tone=A',out).href);
 await page.waitForFunction(()=>document.body.dataset.rendered==='A');
 const photos=await page.evaluate(()=>{
   const studio=new T.Scene(),lens=new T.PerspectiveCamera(30,1024/704,.15,800);
   studio.background=new T.Color('#445669');
   const key=new T.DirectionalLight(sun.color,sun.intensity);
   key.position.copy(sun.position);key.castShadow=true;
   Object.assign(key.shadow.camera,{left:-5,right:5,top:5,bottom:-5,near:1,far:180});
   key.shadow.mapSize.set(2048,2048);key.shadow.bias=-.00014;key.shadow.normalBias=.004;
   studio.add(key,new T.HemisphereLight(hemi.color,hemi.groundColor,hemi.intensity));
   const floor=new T.Mesh(new T.PlaneGeometry(160,160),new T.MeshLambertMaterial({color:'#617383'}));
   floor.rotation.x=-Math.PI/2;floor.receiveShadow=true;floor.position.y=-.02;studio.add(floor);
   const clay=new T.MeshLambertMaterial({color:'#aab3bc',side:T.DoubleSide});
   const t=1.65;
   lens.position.set(6.1,6.5,7.9);lens.lookAt(0,1.12,0);
   const views=[];
   for(const [kind,id] of [['atlas',0],['lattice',4],['amalgam',5]]){
     colors[id]=colors[0];models.delete(kind+id);flows.delete(id+'-'+kind+'0');
     const soft=kind==='amalgam'?softUnit(kind,id,0):null;
     const obj=soft?soft.body:model(kind,id).clone();studio.add(obj);
     if(soft)updateFlow({soft},600,1,t);else poseParts({obj},t);
     if(kind==='lattice')obj.position.y=.17+.123*Math.sin(2*t);
     if(kind==='atlas')obj.getObjectByName('Atlas FX').rotation.z=.075;
     setModelPaint(t,1);
     const snap=()=>{finishScene(studio,lens,.65);return renderer.domElement.toDataURL()};
     const full=snap();
     obj.traverse(n=>{if(n.isSprite)n.visible=false;if(n.isMesh)n.material=clay});
     views.push([full,snap()]);
     studio.remove(obj);
   }
   return views;
 });
 const board=await browser.newPage({viewport:{width:1536,height:886}});
 await board.setContent(`<meta charset=utf-8><style>
 *{box-sizing:border-box}body{background:#101820;margin:0;padding:24px 30px;color:#f1f6fb;font:16px 'Segoe UI','Microsoft YaHei',sans-serif}
 header{display:flex;align-items:center;justify-content:space-between;margin-bottom:14px}
 h1{margin:0;font-size:24px;letter-spacing:1px}span{color:#a7bbca;font-size:15px}
 section{display:grid;grid-template-columns:repeat(3,1fr);gap:12px}
 img{width:100%;border-radius:4px;display:block}b{font-size:17px}aside{display:flex;justify-content:space-between;align-items:center;margin:0 0 9px}
 h2{font-size:15px;color:#afc7dc;font-weight:500;margin:12px 0 8px}
 </style>
 <header><h1>双海峡　/　阵营造型对照</h1><span>同一镜头与光源　 ·　 统一青色席位标记　 ·　 现有观战原型</span></header>
 <section>${['Atlas','Lattice','Amalgam'].map((n,i)=>'<div><aside><b>'+n+'</b><span>'+['重型装甲','悬浮单位','融聚子体'][i]+'</span></aside><img src="'+photos[i][0]+'"></div>').join('')}</section>
 <h2>统一灰模　 /　保留几何与投影，关闭材质特效和光晕</h2>
 <section>${photos.map(p=>'<img src="'+p[1]+'">').join('')}</section>`);
 await board.screenshot({path:fileURLToPath(new URL('Models.jpg',out)),quality:96});
 await board.close();await page.close();
}
