// Browser-only finish test. All meshes, animations, the crystal coat and seat colours stay intact.
const studyFinish = { value: 0 };
// Mark the upper lip of each sloped plate. Reuse the prototype's non-indexed
// triangle positions so bevel highlights need no extra silhouette geometry.
function markLips(obj) {
  obj.traverse((node) => {
    if (node.material !== hullPaint || node.geometry.attributes.lip) return;
    const g = node.geometry,
      p = g.attributes.position,
      n = g.attributes.normal;
    const lip = new Float32Array(p.count).fill(1);
    for (let i = 0; i < p.count; i += 3) {
      const up = abs(n.getY(i));
      if (up < 0.1 || up > 0.995) continue;
      const a = p.getY(i),
        b = p.getY(i + 1),
        c = p.getY(i + 2);
      const top = max(a, b, c);
      if (top - min(a, b, c) < 0.024) continue;
      lip[i] = top - a;
      lip[i + 1] = top - b;
      lip[i + 2] = top - c;
    }
    g.setAttribute('lip', new T.Float32BufferAttribute(lip, 1));
  });
}
for (const e of entities) if (faction[e.id] === 'atlas') markLips(e.obj);
function fitFinish(material, soft = false) {
  material.onBeforeCompile = (s) => {
    s.uniforms.studyFinish = studyFinish;
    s.fragmentShader = 'uniform float studyFinish;\n' + s.fragmentShader;
    if (soft) {
      s.fragmentShader = s.fragmentShader.replace(
        'float haze=1.-exp(',
        `
        // Use the direction of A's sunlight on the moving surface. Preserve fluid motion.
        vec3 sunDir=normalize(vec3(-60.,73.,32.));
        float wrap=smoothstep(-.42,.89,dot(N,sunDir));
        float ridge=smoothstep(.31,.52,N.y+.10*flow);
        float shellMix=smoothstep(.48,.88,.64*ridge+.32*wrap-.36*pocket+.11*sin(vein*.85));
        vec3 shadowColor=vec3(.018,.038,.061);
        vec3 brightColor=vec3(.255,.355,.42);
        vec3 tissue=mix(shadowColor,brightColor,shellMix)*(.40+.52*wrap);
        tissue+=skin*.35+vec3(.085,.12,.15)*fres;
        float rimFlow=band(vein*.29+.6*q.y-1.15,.097);
        float streams=band(line,.113)*(.17+.83*pocket);
        vec3 tint=seatTint*(.17*current+.84*streams+.32*rimFlow+.55*band(p.y-.13,.06)+.31*fres);
        float coreLight=band(heat,.21+.012*pulse);
        tissue+=tint+seatTint*.62*band(heat,.40)+vec3(.64,.86,1.)*coreLight;
        tissue=mix(tissue,liquid,.23+.22*coarse);
        tissue*=.48+.52*smoothstep(-.08,.29,p.y);
        liquid=mix(liquid,tissue,studyFinish);
        float haze=1.-exp(`,
      );
    } else {
      s.vertexShader =
        'attribute float lip; varying float vLip;\n' +
        s.vertexShader.replace('#include <begin_vertex>', '#include <begin_vertex>\n vLip=lip;');
      s.fragmentShader =
        'varying float vLip;\n' +
        s.fragmentShader.replace(
          '#include <opaque_fragment>',
          `
        // Satin metal under matte paint, with a broad reflection on the bevels.
        vec3 dir=normalize(vViewPosition);
        vec3 reflection=reflect(-dir,normal);
        float rim=pow(1.-abs(dot(normal,dir)),3.);
        float softbox=exp(-14.*pow(abs(reflection.y-.23*reflection.x-.54),2.));
        float metalMask=smoothstep(.006,.066,vColor.b)*(1.-smoothstep(.25,.6,vColor.b));
        float pale=smoothstep(.21,.64,vColor.b);
        vec3 steel=vec3(.45,.62,.78);
        vec3 satin=outgoingLight*(1.03-.22*pale)+steel*(.003+.014*pale);
        satin+=metalMask*steel*(.026+.16*softbox+.135*rim);
        satin+=pale*vec3(.86,.94,.99)*(.125*softbox+.10*rim);
        float cutoff=1.-smoothstep(14.,40.,length(vViewPosition));
        float glimmer=(1.-smoothstep(.004,.014+min(.018,fwidth(vLip)),vLip))*cutoff;
        satin+=glimmer*vec3(.28,.35,.42)*(.4+.55*metalMask);
        outgoingLight=mix(outgoingLight,satin,studyFinish);
        #include <opaque_fragment>`,
        );
    }
  };
  material.needsUpdate = true;
}
fitFinish(hullPaint);
for (const f of flows.values()) fitFinish(f.material, true);
