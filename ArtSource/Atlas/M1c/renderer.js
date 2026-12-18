// Offline WebGL 2 turntable adapted from Atlas M1b. The FBX paint channel, AO and rigid transforms
// are shared with the game. Lighting here is for inspection, distinct from the URP evidence player.
const objectInputs=`
layout(location=0)in vec3 p;
uniform mat3 objectBasis;
uniform vec3 offset;
vec3 position(){return objectBasis*p+offset;}`;
const camera=`
uniform mat3 eye;
uniform vec3 focus;
uniform vec2 pan,extent;
`;
const solar=`
uniform mat3 light;
uniform float radius;
vec3 sunPos(vec3 pt){
 vec3 v=light*pt/radius;
 return vec3(v.xy,-v.z*.65);
}`;
const shade=`
uniform highp sampler2DShadow depth;
float visibility(vec3 pt,float spread){
 vec3 proj=sunPos(pt)*.5+.5;
 if(max(abs(proj.x-.5),abs(proj.y-.5))>.497)return 1.;
 float s=0.;
 for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++){
   s+=texture(depth,vec3(proj.xy+vec2(x,y)*spread,proj.z-.00037));
 }
 return s/9.;
}`;
const depthVertex=`#version 300 es
`+objectInputs+solar+`
void main(){gl_Position=vec4(sunPos(position()),1.);}`;
const depthFragment=`#version 300 es
precision highp float;
void main(){}`;
const solidVertex=`#version 300 es
`+objectInputs+camera+`
layout(location=1)in vec3 n;
layout(location=2)in float coat;
layout(location=3)in vec2 uv;
out vec3 pos,normal;
flat out int finish;
out vec2 st;
void main(){
 pos=position();
 normal=normalize(objectBasis*n);
 finish=int(coat); st=uv;
 vec3 cam=eye*(pos-focus);
 gl_Position=vec4((cam.xy+pan)/extent,-cam.z/40.,1.);
}`;
const solidFragment=`#version 300 es
precision highp float;
precision highp int;
`+camera+solar+shade+`
in vec3 pos,normal;
flat in int finish;
in vec2 st;
out vec4 frag;
uniform vec3 pigments[14],seat;
uniform bool sea;
uniform sampler2D ao;
uniform bool silhouette;
void main(){
 if(sea && pos.z<0.)discard;
 if(silhouette){frag=vec4(.033,.072,.093,1.);return;}
 int index=finish&15;
 bool team=index==7||index==10;
 bool lamp=index>=9&&index<=11;
 float edge=finish>=32?1.:0.;
 float metal=index==4||index>=12?1.:0.;
 vec3 paint=team?seat:pigments[index];
 vec3 n=normalize(normal);
 vec3 front=transpose(eye)*vec3(0,0,1),sun=transpose(light)*vec3(0,0,1);
 float rim=pow(max(0.,1.-abs(dot(n,front))),4.);
 float lambert=max(0.,dot(n,sun));
 float lit=visibility(pos+n*.0006*radius,.00061);
 vec3 diffuse=mix(vec3(.25,.28,.34),vec3(.64,.74,.84),.5+.5*n.z);
 diffuse+=vec3(.83,.79,.72)*lambert*mix(.16,1.,lit);
 diffuse+=vec3(.20,.24,.28)*max(0.,dot(n,normalize(vec3(1.,.6,.35))));
 vec3 color=mix(paint,vec3(.9,.94,1.),.09*edge)*diffuse;
 vec3 reflectDir=normalize(front+sun);
 float glint=pow(max(0.,dot(reflectDir,n)),mix(23.,56.,metal));
 color+=vec3(.96,.94,.9)*glint*(.037+metal*.14+.105*edge)*lit;
 color+=vec3(.68,.85,1.)*rim*(.035+metal*.115);
 if(team)color=mix(color,paint,.36);
 float contact=texture(ao,st).r;
 if(finish>=16)color*=.32+.68*contact;
 if(lamp)color=paint*1.45+vec3(.08,.11,.14);
 float heel=smoothstep(0.,.09*radius,pos.z);
 color*=.84+.16*heel;
 // Soft shoulder retains panel boundaries on the white upper decks.
 vec3 bright=max(color-.72,vec3(0));
 color=min(color,vec3(.72))+.28*bright/(bright+.26);
 frag=vec4(pow(max(vec3(0),color),vec3(1./2.2)),1.);
}`;
const groundVertex=`#version 300 es
out vec2 plane;
void main(){
 plane=vec2(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.);
 gl_Position=vec4(plane,.999,1.);
}`;
const groundFragment=`#version 300 es
precision highp float;
`+camera+solar+shade+`
in vec2 plane;
out vec4 frag;
uniform vec4 sites[20];
uniform bool silhouette;
uniform bool sea;
uniform float shore;
uniform float gridShift;
uniform int size;
uniform bool grid;
void main(){
 vec3 pt=focus+transpose(eye)*vec3(plane*extent-pan,0.);
 vec3 facing=transpose(eye)*vec3(0,0,1);
 vec2 xy=pt.xy-pt.z*facing.xy/facing.z;
 float px=max(.0001,length(fwidth(xy))*.55);
 if(silhouette){frag=vec4(.81,.87,.89,1.);return;}
 float falloff=smoothstep(.35,3.,length(xy)/radius);
 vec3 steel=mix(vec3(.204,.286,.347),vec3(.385,.504,.575),.5+.5*plane.y);
 if(sea||shore!=0.){
    float ripple=sin(6.8*xy.y+sin(3.8*xy.x))*.55+cos(9.2*xy.y+1.5*xy.x)*.35;
    vec3 water=mix(vec3(.076,.264,.347),vec3(.197,.491,.558),.51+.45*plane.y+.079*ripple);
    if(shore!=0.){
       float dy=shore-xy.x;
       water=mix(water,vec3(.24,.63,.74),smoothstep(-3.,0.,dy)*.54);
       steel=mix(water,steel,smoothstep(-px,px,dy));
       steel+=vec3(.26,.34,.34)*(1.-smoothstep(.02,.058+px,abs(dy+.092+.022*ripple)));
    }else steel=water;
 }
 steel*=1.-.143*dot(plane,plane);
 float shade=visibility(vec3(xy,0),.0021);
 float contact=1.,corners=0.;
 for(int i=0;i<20;i++){
    if(i>=size)break;
    vec4 site=sites[i];
    vec2 p=abs(xy-site.xy)/site.z;
    float d=length(max(p-vec2(.69,.7),0.));
    float q=px/site.z;
    contact*=1.-.50*exp(-d*d*4.8);
    if(site.w>.5){
       vec2 tip=p-1.017;
       if(min(tip.x,tip.y)>-.20&&max(tip.x,tip.y)<.004)
          corners=max(corners,1.-smoothstep(.003,.003+q,abs(max(tip.x,tip.y))));
    }
 }
 if(grid){
   vec2 f=xy*.75+gridShift;
   vec2 a=abs(fract(f)-.5);
   vec2 lines=1.-smoothstep(vec2(0.),fwidth(f)*.9,a);
   float guide=max(lines.x,lines.y);
   float mark=max(lines.x*(1.-smoothstep(.035,.055,a.y)),lines.y*(1.-smoothstep(.035,.055,a.x)));
   steel+=vec3(.66,.90,1.)*(.042*guide+.13*mark)*(1.-falloff);
   steel=mix(steel,vec3(.7,.91,.98),corners*.8);
 }
 steel*=contact*(.70+.30*shade);
 frag=vec4(steel,1.);
}`;

function renderer(gl,bytes){
 coords=new Float32Array(bytes.buffer,0,meta.vertexBytes/4);
 const compile=(type,src)=>{
   const shader=gl.createShader(type);
   gl.shaderSource(shader,src);
   gl.compileShader(shader);
   if(!gl.getShaderParameter(shader,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(shader));
   return shader;
 };
 function link(v,f){
   const program=gl.createProgram();
   const vertex=compile(gl.VERTEX_SHADER,v),pixel=compile(gl.FRAGMENT_SHADER,f);
   gl.attachShader(program,vertex);gl.attachShader(program,pixel);gl.linkProgram(program);
   gl.deleteShader(vertex);gl.deleteShader(pixel);
   if(!gl.getProgramParameter(program,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(program));
   const u={program};
   for(let i=0;i<gl.getProgramParameter(program,gl.ACTIVE_UNIFORMS);i++){
     const name=gl.getActiveUniform(program,i).name;
     u[name.split('[')[0]]=gl.getUniformLocation(program,name);
   }
   return u;
 }
 const solid=link(solidVertex,solidFragment),floor=link(groundVertex,groundFragment),shadow=link(depthVertex,depthFragment);
 const vertices=gl.createVertexArray();
 gl.bindVertexArray(vertices);
 gl.bindBuffer(gl.ARRAY_BUFFER,gl.createBuffer());
 gl.bufferData(gl.ARRAY_BUFFER,bytes.subarray(0,meta.vertexBytes),gl.STATIC_DRAW);
 function attr(i,n,type,unit,start){
   gl.enableVertexAttribArray(i);
   gl.vertexAttribPointer(i,n,type,unit,meta.stride,start);
 }
 attr(0,3,gl.FLOAT,false,0);
 attr(1,3,gl.BYTE,true,12);
 attr(2,1,gl.UNSIGNED_BYTE,false,15);
 attr(3,2,gl.UNSIGNED_SHORT,true,16);
 gl.bindVertexArray(null);
 const aoMaps={};
 const tex=gl.TEXTURE_2D;
 function texture(minify){
   const result=gl.createTexture();
   gl.bindTexture(tex,result);
   gl.texParameteri(tex,gl.TEXTURE_MIN_FILTER,minify);
   gl.texParameteri(tex,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
   gl.texParameteri(tex,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
   gl.texParameteri(tex,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
   return result;
 }
 const d=meta.aoSize;
 for(const [key,m] of Object.entries(meta.scene)){
   aoMaps[key]=texture(gl.LINEAR_MIPMAP_LINEAR);
   gl.texImage2D(tex,0,gl.R8,d,d,0,gl.RED,gl.UNSIGNED_BYTE,bytes.subarray(m.ao,m.ao+d*d));
   gl.generateMipmap(tex);
 }
 gl.activeTexture(gl.TEXTURE1);
 const side=Math.min(2048,gl.getParameter(gl.MAX_TEXTURE_SIZE));
 texture(gl.LINEAR);
 gl.texImage2D(tex,0,gl.DEPTH_COMPONENT24,side,side,0,gl.DEPTH_COMPONENT,gl.UNSIGNED_INT,null);
 gl.texParameteri(tex,gl.TEXTURE_COMPARE_MODE,gl.COMPARE_REF_TO_TEXTURE);
 gl.texParameteri(tex,gl.TEXTURE_COMPARE_FUNC,gl.LEQUAL);
 const fbo=gl.createFramebuffer();
 gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);
 gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.DEPTH_ATTACHMENT,tex,gl.getParameter(gl.TEXTURE_BINDING_2D),0);
 gl.drawBuffers([gl.NONE]);
 gl.readBuffer(gl.NONE);
 if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE)throw Error('Depth target unavailable');
 gl.bindFramebuffer(gl.FRAMEBUFFER,null);
 gl.activeTexture(gl.TEXTURE0);
 const sun=basis(-34,58);
 for(const u of [solid,floor,shadow]){
   gl.useProgram(u.program);
   gl.uniformMatrix3fv(u.light,false,sun);
   if(u.depth)gl.uniform1i(u.depth,1);
 }
 gl.useProgram(solid.program);
 gl.uniform1i(solid.ao,0);
 gl.uniform3fv(solid.pigments,meta.pigments.flat());
 function paint(u,items){
   gl.bindVertexArray(vertices);
   for(const item of items){
     if(u===solid)gl.uniform3fv(solid.seat,seatsLinear[state.seat]);
     for(const part of item.lod){
       if(u===solid)gl.bindTexture(tex,aoMaps[part.src||item.k]);
       const [orientation,offset]=transform(item,part);
       gl.uniformMatrix3fv(u.objectBasis,false,orientation);
       gl.uniform3fv(u.offset,offset);
       gl.drawArrays(gl.TRIANGLES,part.start,part.count);
     }
   }
   gl.bindVertexArray(null);
 }
 let stamp;
 return ()=>{
   const resolution=min(2,devicePixelRatio||1,2500/max(1,canvas.clientWidth),2000/max(1,canvas.clientHeight));
   const width=max(1,Math.round(canvas.clientWidth*resolution)),height=max(1,Math.round(canvas.clientHeight*resolution));
   if(canvas.width!==width||canvas.height!==height){canvas.width=width;canvas.height=height}
   const aspect=width/height, cam=frame(aspect), items=layout();
   const r=cam.lightSpan;
   const key=[sceneKey(),state.level,state.phase].join('/');
   if(key!==stamp){
     gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);gl.viewport(0,0,side,side);
     gl.enable(gl.DEPTH_TEST);
     gl.clear(gl.DEPTH_BUFFER_BIT);
     gl.enable(gl.POLYGON_OFFSET_FILL);gl.polygonOffset(1,1);
     gl.useProgram(shadow.program);gl.uniform1f(shadow.radius,r);
     paint(shadow,items);
     gl.disable(gl.POLYGON_OFFSET_FILL);
     gl.bindFramebuffer(gl.FRAMEBUFFER,null);
     stamp=key;
   }
   gl.viewport(0,0,width,height);
   gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
   for(const u of [floor,solid]){
     gl.useProgram(u.program);
     gl.uniform1f(u.radius,r);
     gl.uniformMatrix3fv(u.eye,false,cam.b);
     gl.uniform3fv(u.focus,cam.center);
     gl.uniform2f(u.extent,cam.span*aspect*.5,cam.span*.5);
     gl.uniform2f(u.pan,state.x+cam.x,state.y+cam.y);
     const shore=coastEdge();
     gl.uniform1i(u.sea,+(items[0].sea||u===solid&&shore!==0));
     gl.uniform1i(u.silhouette,+state.silhouette);
     if(u===floor){
       gl.uniform1f(floor.shore,shore);
       gl.disable(gl.DEPTH_TEST);
       gl.uniform1i(floor.size,items.length);
       gl.uniform4fv(floor.sites,items.flatMap(t=>[t.pos[0],t.pos[1],t.model.size,t.model.cells?1:0]));
       gl.uniform1f(floor.gridShift,items.length===1 && items[0].model.cells%2===0 ? .5 : 0);
       gl.uniform1i(floor.grid,+state.grid);
       gl.drawArrays(gl.TRIANGLES,0,3);
     }else{
       gl.enable(gl.DEPTH_TEST);
       paint(solid,items);
     }
   }
 };
}
