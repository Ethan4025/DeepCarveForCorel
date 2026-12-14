/* DeepCarve Shape Builder: the 3D view (three.js), rock pitch and the real cuts in 3D.
 * Moved out of sb-app.js on 2026-12-07 with no change to the code (tech debt F20). Each SB.<name> below is called by sb-app.js
 * where the code used to be, with the names it uses from the builder; it gives back the names the rest of the builder uses.
 * Values of the builder that are changed after the start (the piece P, the page, the selection) are read and set through
 * LIVE, so they are always the current ones.
 * Loaded before sb-app.js (shapebuilder.html). */
(function(){
'use strict';
const SB=window.SB=window.SB||{};

SB.make3D=function({$,h,V,mul,lerp,dist,norm,plen,normals,rng,sampleNodes,graniteId,tileIn,tileOf,finishes,lookOf,ED,joinPts,capEdge,ringWidths,
  insetRing,bandEnds,gOf,lookForKey,select,refresh,sbFinishOfKey,LIVE,baseOf,moveHooks,stretchHooks}){
/* ---------- 3D view ----------
   Back in the CorelDRAW add-on on 2026-12-05 at the owner's request, as in the web page: the granite-textured model of every part,
   click a face to set its finish, drag to turn, scroll to zoom. The granite pictures are the same files the 2D views use (tileOf). */
/* Move3D (owner, 2026-12-14; docs\Move3D-Plan.md): pan, the wheel-drag offset added to the aim (tgt); drag, 'move' while a
   piece is being moved (no refit of the camera, no exact 3D, no undo step until the drop); refit, set by the builder when the
   camera should take in the stone again (a new stone, a new item type) */
const T3={ok:false,theta:0.62,phi:1.2,zoom:1,meshes:[],tex:{},lib:{},hover:null,fit:60,tgt:null,pan:null,drag:null,refit:true};
function tex(g){
  if(T3.tex[g]){const t0=T3.tex[g];if(t0._tile!==tileIn(g)){t0._tile=tileIn(g);t0.repeat.set(1/tileIn(g),1/tileIn(g));}return t0;}
  const img=new Image(), t=new THREE.Texture(img); t._tile=tileIn(g);
  img.crossOrigin='anonymous';   /* owner, 2026-12-09: a library picture from the add-on's own host (dcart.local) is another origin: WebGL needs CORS */
  t.wrapS=t.wrapT=THREE.RepeatWrapping; t.repeat.set(1/tileIn(g),1/tileIn(g)); t.encoding=THREE.sRGBEncoding;
  try{t.anisotropy=T3.r.capabilities.getMaxAnisotropy();}catch(err){}
  img.onload=()=>{t.needsUpdate=true;render3D();}; img.src=tileOf(g);
  return T3.tex[g]=t;
}
/* DeepCarve for CorelDRAW (2026-12-05, the owner's request): a face shows the granite library picture CorelDRAW fills it with
   when the piece is put on the page (SBX.libFill, sb-corel.js, Bridge 3.12): the same granite, the same finish file (Rock Pitch
   on a base Horizontal.fil on a face wider than tall, else Vertical.fil; on a top piece the rock face photo, owner 2026-12-10)
   and the same size: Polished, Steeled and Sawn repeat in tiles of the granite's size in inches, laid out from the middle of
   each face; Rock Pitch and Starburst are one picture over the face's box (a top piece's rock face photo in its own proportion). A base's strip has one scale along a piece's sides (owner, 2026-12-14: stripPart; an end shows the middle of it, not all of it squeezed). A face CorelDRAW gives no picture shows its finish's plain gray (SBX.libInfo { gray, k }). Outside CorelDRAW and until the
   picture is in, the face keeps the builder's own look. */
/* the shop gray of a finish (CMYK K 0-100) on screen */
// a finish's flat shade: the color CorelDRAW uses (SBX.shadeHex: blue grays since 2026-12-06, or gray), else a gray from k
const libGray=k=>{const s=window.SBX&&window.SBX.shadeHex&&window.SBX.shadeHex(+k);if(s)return s;const v=Math.round(255*(100-Math.max(0,Math.min(100,+k||0)))/100).toString(16).padStart(2,'0');return '#'+v+v+v;};
/* the finish of a surface; a surface drawn in a look of its own (the inside of a through cut-out is sawn) takes that look's finish */
function libFin(e,key,look){
  const f=key?sbFinishOfKey(e,key):null;
  if(f&&lookOf(f)===look) return f;
  const o=finishes().find(x=>(x.look||'polished')===look); return o?o.id:(f||look);
}
/* how a stretched picture lies on a surface: its box across and up (the uv direction that climbs most in the model is up) */
function fitUV(geo){
  const P=geo.attributes.position&&geo.attributes.position.array, U=geo.attributes.uv&&geo.attributes.uv.array; if(!P||!U||U.length<6) return null;
  let u0=1e9,u1=-1e9,v0=1e9,v1=-1e9;
  for(let i=0;i<U.length;i+=2){u0=Math.min(u0,U[i]);u1=Math.max(u1,U[i]);v0=Math.min(v0,U[i+1]);v1=Math.max(v1,U[i+1]);}
  if(!(u1-u0>1e-6&&v1-v0>1e-6)) return null;
  const ix=geo.index?geo.index.array:null, nt=Math.floor((ix?ix.length:U.length/2)/3), stp=Math.max(1,Math.floor(nt/400));
  let su=0,sv=0,au=0,av=0,ny=0,na=0;
  for(let t=0;t<nt;t+=stp){
    const a=ix?ix[t*3]:t*3, b=ix?ix[t*3+1]:t*3+1, c=ix?ix[t*3+2]:t*3+2;
    const e1x=P[b*3]-P[a*3], e1y=P[b*3+1]-P[a*3+1], e1z=P[b*3+2]-P[a*3+2], e2x=P[c*3]-P[a*3], e2y=P[c*3+1]-P[a*3+1], e2z=P[c*3+2]-P[a*3+2];
    /* how much the triangle faces up or down (its area seen from above), against its own area */
    const cx=e1y*e2z-e1z*e2y, cy=e1z*e2x-e1x*e2z, cz=e1x*e2y-e1y*e2x; ny+=Math.abs(cy); na+=Math.hypot(cx,cy,cz);
    const a1u=U[b*2]-U[a*2], a1v=U[b*2+1]-U[a*2+1], a2u=U[c*2]-U[a*2], a2v=U[c*2+1]-U[a*2+1];
    const det=a1u*a2v-a2u*a1v; if(Math.abs(det)<1e-9) continue;
    const yu=(e1y*a2v-e2y*a1v)/det, yv=(e2y*a1u-e1y*a2u)/det, w=Math.abs(det);
    su+=yu*w; sv+=yv*w; au+=Math.abs(yu)*w; av+=Math.abs(yv)*w;
  }
  /* a face that lies mostly flat (a top) is measured along the outline and across the depth, as its uv already runs: the chips of
     a rock pitch top or a curved top must not tip it into "tall" (the 2D top view and CorelDRAW's wider-than-tall rule agree) */
  if(na>0&&ny/na>0.5) return {W:u1-u0,H:v1-v0,flat:true,map:(u,v)=>[(u-u0)/(u1-u0),(v-v0)/(v1-v0)]};
  const rot=au>av*1.2, W=rot?v1-v0:u1-u0, H=rot?u1-u0:v1-v0;
  return {W,H,rot,map:rot?(u,v)=>[(v-v0)/W,su>=0?(u-u0)/H:(u1-u)/H]:(u,v)=>[(u-u0)/W,sv>=0?(v-v0)/H:(v1-v)/H]};
}
function libTex(pic){
  const k=pic.url+(pic.stretch?'|fit':'|tile'); (T3.libUsed||(T3.libUsed=new Set())).add(k); let t=T3.lib[k]; if(t) return t;
  t=new THREE.Texture(pic.img); t.encoding=THREE.sRGBEncoding;
  try{t.anisotropy=T3.r.capabilities.getMaxAnisotropy();}catch(err){}
  if(pic.stretch){t.wrapS=t.wrapT=THREE.ClampToEdgeWrapping;}
  else{t.wrapS=t.wrapT=THREE.RepeatWrapping;t.repeat.set(1/pic.tileIn,1/pic.tileH);}
  t.needsUpdate=true; return T3.lib[k]=t;
}
/* free the library textures the model no longer uses (each is a full-size picture on the graphics card) */
function libSweep(){
  const used=T3.libUsed||new Set();
  Object.keys(T3.lib).forEach(k=>{if(!used.has(k)){try{T3.lib[k].dispose();}catch(err){}delete T3.lib[k];}});
}
/* repeated tiles start from the middle of the face's box (uv in inches): a tile is centered on the face */
function centerUV(geo,pic){
  const U=geo.attributes.uv&&geo.attributes.uv.array; if(!U||!U.length) return;
  let u0=1e9,u1=-1e9,v0=1e9,v1=-1e9; for(let i=0;i<U.length;i+=2){u0=Math.min(u0,U[i]);u1=Math.max(u1,U[i]);v0=Math.min(v0,U[i+1]);v1=Math.max(v1,U[i+1]);}
  const du=pic.tileIn/2-(u0+u1)/2, dv=pic.tileH/2-(v0+v1)/2; for(let i=0;i<U.length;i+=2){U[i]+=du;U[i+1]+=dv;}
  geo.attributes.uv.needsUpdate=true;
}
/* what CorelDRAW fills a surface of granite g in finish fin with: { map } (the library texture), { gray: k } (no picture: the
   finish's plain gray) or null (the builder's own look); a stretched picture gets the surface's own uv (0..1 over its box).
   base (owner, 2026-12-10): the surface is on a base, sub-base or columbarium base part (Rock Pitch: the base strip); else a
   top piece, whose Rock Pitch is the rock face photo laid over the face in its own proportion (pic.cover: the uv is the
   face's box inside the photo's square, centred, as coverUV) */
function coverUV(q,W,H,aspect){const S=Math.max(W,H/(aspect||1)), T=S*(aspect||1);return [0.5+(q[0]-0.5)*W/S,0.5+(q[1]-0.5)*H/T];}
function libFace(g,fin,geo,base){
  if(!SBX.libInfo) return null;
  const gid=graniteId(g), info=SBX.libInfo(gid,fin); if(!info) return null;
  if(info.gray) return {gray:info.k};
  if(!info.stretch){const pic=SBX.libFill(gid,fin,1,1,!!base); if(!pic) return null; if(pic.gray) return {gray:pic.k}; centerUV(geo,pic); return {map:libTex(pic)};}
  const fit=fitUV(geo); if(!fit) return null;
  const pic=SBX.libFill(gid,fin,fit.W,fit.H,!!base); if(!pic) return null; if(pic.gray) return {gray:pic.k};
  const asp=pic.tileIn>0&&pic.tileH>0?pic.tileH/pic.tileIn:1;
  const U=geo.attributes.uv.array; for(let i=0;i<U.length;i+=2){let q=fit.map(U[i],U[i+1]);if(pic.cover)q=coverUV(q,fit.W,fit.H,asp);U[i]=q[0];U[i+1]=q[1];}
  geo.attributes.uv.needsUpdate=true;
  /* a side laid with a base's long strip (stretched, not cover): kept so stripPart lays it at its piece's scale */
  if(!pic.cover&&!fit.flat&&!fit.rot&&fit.W>fit.H) geo.userData.strip={W:fit.W,url:pic.url};
  return {map:libTex(pic)};
}
/* owner, 2026-12-14: "The left and right ends of rock pitch on bases and flushes need work". A base's Rock Pitch strip
   (Horizontal.fil) was stretched over each side's own box, so a 14 in end showed the whole 48 in strip squeezed into long
   streaks. Now the strip has one scale along every side of a piece: the longest side keeps the whole picture as CorelDRAW
   lays it, a shorter side (an end) shows the middle of it, as much as its length at that scale. list: [{U: the side's uv
   (u 0..1 along it), W: its length, url: its picture}] -> how many sides were changed */
function stripScale(list){
  const big={}; list.forEach(s=>{if(!(big[s.url]>=s.W))big[s.url]=s.W;});
  let n=0;
  list.forEach(s=>{const k=s.W/big[s.url]; if(!(k<0.999)) return; for(let i=0;i<s.U.length;i+=2)s.U[i]=0.5+(s.U[i]-0.5)*k; n++;});
  return n;
}
/* the strip sides of one part (meshes of G whose key starts with pref), each laid once */
function stripPart(G,pref){
  const list=[];
  G.children.forEach(o=>{const g=o.isMesh&&o.geometry, s=g&&g.userData&&g.userData.strip;
    if(!s||s.done||!String(o.userData.key||'').startsWith(pref)) return; s.done=true; list.push({U:g.attributes.uv.array,W:s.W,url:s.url,g});});
  if(stripScale(list)) list.forEach(s=>{s.g.attributes.uv.needsUpdate=true;});
}
/* a mesh's face key with a hole wall's '~hole' taken off (review, owner 2026-12-08). A slope of a ridge or apex top
   ('<part>.t_front' ...; owner, 2026-12-10) is picked and lit as the Top: the whole top has one finish */
function faceKey3(k){return k?String(k).replace(/~hole$/,'').replace(/\.t_(front|back|left|right)$/,'.top').replace(/\.t_flat$/,'.top'):k;}
function setMat(mesh){
  /* review, owner 2026-12-08: a hole's walls ('<part>.front~hole') light up with their face, as they did before they had their own key */
  const m=mesh.material, look=mesh.userData.look, key=faceKey3(mesh.userData.key);
  m.flatShading=look==='rock';
  /* a polished face shows the stone as it is in its swatch; the other finishes are lighter and duller, as broken or frosted stone is.
     Owner, 2026-12-10: Steeled is a little brighter than Sawn (it was the other way round);
     2026-12-11: only a little, it was too white */
  if(look==='polished'){m.roughness=0.3;m.color.set(0xffffff);m.emissive.set(0x000000);m.emissiveIntensity=0;}
  else if(look==='steeled'){m.roughness=0.95;m.color.set(0xffffff);m.emissive.set(0xb6babd);m.emissiveIntensity=0.68;}
  else if(look==='sawn'){m.roughness=1;m.color.set(0xffffff);m.emissive.set(0xaeb2b5);m.emissiveIntensity=0.66;}
  else if(look==='starburst'){m.roughness=0.8;m.color.set(0xffffff);m.emissive.set(0xb8b3a8);m.emissiveIntensity=0.55;}
  else{m.roughness=1;m.color.set(0xffffff);m.emissive.set(0x8f8d88);m.emissiveIntensity=0.3;}
  /* the library picture already shows the finish: no tint over it */
  if(mesh.userData.lib){m.color.set(mesh.userData.gray!=null?libGray(mesh.userData.gray):0xffffff);m.emissive.set(0x000000);m.emissiveIntensity=0;}
  /* the chips' own shading would darken the library picture: off on a picture, on for the builder's own look and, since
     2026-12-07 (owner Q17), on a Rock Pitch face with no picture (the plain gray), so its chips still show */
  m.vertexColors=look==='rock'&&!!mesh.geometry.attributes.color&&(!mesh.userData.lib||mesh.userData.gray!=null);
  if(mesh.userData.dim){m.color.set(0x8c8c8c);m.emissiveIntensity*=0.3;}
  if(key&&key===LIVE.SEL){m.emissive.set(0x0b85ec);m.emissiveIntensity=0.42;}
  else if(key&&key===T3.hover){m.emissive.set(0x36a1fa);m.emissiveIntensity=0.26;}
  m.needsUpdate=true;
}
function geoFrom(pos,uv,idx){
  const g=new THREE.BufferGeometry();
  g.setAttribute('position',new THREE.Float32BufferAttribute(pos,3));
  g.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2));
  g.setIndex(idx); g.computeVertexNormals();
  /* review 2026-12-09: a surface with shared corners keeps its own normals in Export 3D (a curve stays round), also after a
     cut has redrawn it with corners of their own (trimMesh keeps userData) */
  g.userData.smooth=true; return g;
}
/* owner, 2026-12-09 (the iPhone showed through the stone): which way a flat face's map turns its drawing over. +1 when a
   triangle that runs counter-clockwise on the drawing points along nrm (the way out of the stone), -1 when it points back */
function mapSign(map3,nrm){
  if(!nrm) return 1;
  const o=map3(V(0,0)),a=map3(V(1,0)),b=map3(V(0,1)),u=[a[0]-o[0],a[1]-o[1],a[2]-o[2]],w=[b[0]-o[0],b[1]-o[1],b[2]-o[2]];
  return (u[1]*w[2]-u[2]*w[1])*nrm[0]+(u[2]*w[0]-u[0]*w[2])*nrm[1]+(u[0]*w[1]-u[1]*w[0])*nrm[2]>=0?1:-1;
}
const ccw2=(a,b,c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
/* nrm: the way out of the stone (owner, 2026-12-09): every triangle is wound to point that way */
/* owner, 2026-12-10 (third review): the triangles of a flat face turned (Lawson flips) until none has a point of its
   neighbour inside its circle, the outline and the holes kept: the most even triangles those points allow. An ear cut
   along a long straight side (a face's top with the two points where an edge that runs part of it stops, 0.02" apart)
   made a needle to a corner point nearly on the same line: its point lay 0.00005" off a side, the export took it to be
   on that side and the stone was open there (3 to 16 edges: a run on a stone with round or OG corners and polished sides) */
function evenTris(all,tris,rings){
  const T=tris.map(t=>ccw2(all[t[0]],all[t[1]],all[t[2]])<0?[t[0],t[2],t[1]]:t.slice()), K=all.length+1, key=(a,b)=>a<b?a*K+b:b*K+a, fixed=new Set();
  rings.forEach(r=>r.forEach((v,i)=>fixed.add(key(v,r[(i+1)%r.length]))));
  const inC=(a,b,c,d)=>{const A=all[a],B=all[b],C=all[c],D=all[d],ax=A.x-D.x,ay=A.y-D.y,bx=B.x-D.x,by=B.y-D.y,cx=C.x-D.x,cy=C.y-D.y;
    return (ax*ax+ay*ay)*(bx*cy-cx*by)-(bx*bx+by*by)*(ax*cy-cx*ay)+(cx*cx+cy*cy)*(ax*by-bx*ay);};
  for(let pass=0;pass<50;pass++){
    const E=new Map(); T.forEach((t,ti)=>{for(let k=0;k<3;k++){const kk=key(t[k],t[(k+1)%3]);let u=E.get(kk);if(!u)E.set(kk,u=[]);u.push(ti);}});
    let flips=0; const used=new Set();
    for(const [kk,us] of E){
      if(us.length!==2||fixed.has(kk)||used.has(us[0])||used.has(us[1])) continue;
      const t1=T[us[0]], t2=T[us[1]], k1=[0,1,2].find(k=>key(t1[k],t1[(k+1)%3])===kk), a=t1[k1], b=t1[(k1+1)%3], c=t1[(k1+2)%3], d=t2.find(v=>v!==a&&v!==b);
      const sc=Math.max(1e-12,Math.abs(ccw2(all[a],all[b],all[c]))*Math.abs(ccw2(all[b],all[a],all[d])));
      if(!(inC(a,b,c,d)>1e-9*sc)) continue;
      /* only where the four points make a shape the new side lies inside */
      if(!(ccw2(all[c],all[a],all[d])>1e-12&&ccw2(all[d],all[b],all[c])>1e-12)) continue;
      T[us[0]]=[c,a,d]; T[us[1]]=[d,b,c]; used.add(us[0]); used.add(us[1]); flips++;
    }
    if(!flips) break;
  }
  return T;
}
function capGeo(poly,holes,map3,nrm){
  const c=poly.map(p=>new THREE.Vector2(p.x,p.y)), hs=(holes||[]).map(hh=>hh.map(p=>new THREE.Vector2(p.x,p.y)));
  const all=poly.concat(...(holes||[])), pos=[],uv=[],idx=[], sg=mapSign(map3,nrm);
  const rings=[poly.map((_,i)=>i)]; let at=poly.length; (holes||[]).forEach(hh=>{rings.push(hh.map((_,i)=>at+i));at+=hh.length;});
  const tris=evenTris(all,THREE.ShapeUtils.triangulateShape(c,hs),rings);
  all.forEach(p=>{const q=map3(p);pos.push(q[0],q[1],q[2]);uv.push(p.x,p.y);});
  tris.forEach(t=>{if(ccw2(all[t[0]],all[t[1]],all[t[2]])*sg<0)idx.push(t[0],t[2],t[1]);else idx.push(t[0],t[1],t[2]);});
  const g=geoFrom(pos,uv,idx); g.userData.cap=true; return g;
}
/* ---------- rock pitch ----------
   A pitched face is broken back from a straight line at each edge, so it stays tight along its edges and
   bulges out between them in large chips with sharp ridges. The surface is built from flat facets.          */
function rockNoise(seed){
  const hsh=(x,y)=>{let h=Math.imul(x,374761393)+Math.imul(y,668265263)+Math.imul(seed|0,1274126177);h=Math.imul(h^(h>>>13),1274126177);return((h^(h>>>16))>>>0)/4294967296;};
  return (x,y)=>{const xi=Math.floor(x),yi=Math.floor(y),fx=x-xi,fy=y-yi,sx=fx*fx*(3-2*fx),sy=fy*fy*(3-2*fy);
    const a=hsh(xi,yi),b=hsh(xi+1,yi),c=hsh(xi,yi+1),d=hsh(xi+1,yi+1);return a+(b-a)*sx+(c-a)*sy+(a-b-c+d)*sx*sy;};
}
/* how far the stone stands out at a point: u, v in inches on the face; edge is 0 on a pitch line and 1 well inside */
function rockDisp(nz,u,v,edge){
  const big=nz(u/3.6,v/3.6), mid=nz(u/1.5+31.7,v/1.5+11.3), fine=nz(u/0.55+7.1,v/0.55+53.9);
  const ridge=1-Math.abs(2*big-1), chip=1-Math.abs(2*mid-1);
  return Math.max(0,Math.pow(edge,0.6)*(0.25+0.9*ridge+0.4*chip)+Math.pow(edge,0.3)*0.18*(fine-0.35));
}
/* unshare the corners so every facet is flat and carries its own tone */
function rockGeo(pos,uv,idx,rnd){
  const P=[],U=[],C=[];
  for(let i=0;i<idx.length;i+=3){
    const sh=0.8+rnd()*0.34, warm=0.985+rnd()*0.03;
    for(let k=0;k<3;k++){const j=idx[i+k];P.push(pos[j*3],pos[j*3+1],pos[j*3+2]);U.push(uv[j*2],uv[j*2+1]);C.push(sh*warm,sh,sh*(2-warm));}
  }
  const g=new THREE.BufferGeometry();
  g.setAttribute('position',new THREE.Float32BufferAttribute(P,3));
  g.setAttribute('uv',new THREE.Float32BufferAttribute(U,2));
  g.setAttribute('color',new THREE.Float32BufferAttribute(C,3));
  g.computeVertexNormals(); g.userData.rock=true; return g;
}
/* add points along a line or outline without losing its corners */
function densify(pl,step,closed){
  const out=[], n=pl.length, m=closed?n:n-1;
  for(let i=0;i<m;i++){const a=pl[i],b=pl[(i+1)%n],k=Math.max(1,Math.ceil(dist(a,b)/step));for(let j=0;j<k;j++)out.push(lerp(a,b,j/k));}
  if(!closed) out.push(pl[n-1]);
  return out;
}
const pip=(p,poly)=>{let c=false;for(let i=0,j=poly.length-1;i<poly.length;j=i++){const a=poly[i],b=poly[j];if((a.y>p.y)!==(b.y>p.y)&&p.x<(b.x-a.x)*(p.y-a.y)/((b.y-a.y)||1e-12)+a.x)c=!c;}return c;};
const segDist=(p,a,b)=>{const dx=b.x-a.x,dy=b.y-a.y,l=dx*dx+dy*dy,t=l?Math.max(0,Math.min(1,((p.x-a.x)*dx+(p.y-a.y)*dy)/l)):0;return Math.hypot(p.x-a.x-dx*t,p.y-a.y-dy*t);};
const loopDist=(p,loops)=>{let d=1e9;loops.forEach(lp=>{for(let i=0;i<lp.length;i++)d=Math.min(d,segDist(p,lp[i],lp[(i+1)%lp.length]));});return d;};
/* triangles over a scatter of points (Bowyer-Watson) */
function delaunay(P){
  const n=P.length; if(n<3) return [];
  let x0=1e9,y0=1e9,x1=-1e9,y1=-1e9; P.forEach(p=>{x0=Math.min(x0,p.x);y0=Math.min(y0,p.y);x1=Math.max(x1,p.x);y1=Math.max(y1,p.y);});
  const d=Math.max(x1-x0,y1-y0,1)*12, cx=(x0+x1)/2, cy=(y0+y1)/2, pts=P.concat([V(cx-d,cy-d),V(cx+d,cy-d),V(cx,cy+d)]);
  const tri=(a,b,c)=>{const A=pts[a],B=pts[b],C=pts[c],D=2*(A.x*(B.y-C.y)+B.x*(C.y-A.y)+C.x*(A.y-B.y));
    if(Math.abs(D)<1e-12) return {a,b,c,x:0,y:0,r:Infinity};
    const a2=A.x*A.x+A.y*A.y,b2=B.x*B.x+B.y*B.y,c2=C.x*C.x+C.y*C.y,ux=(a2*(B.y-C.y)+b2*(C.y-A.y)+c2*(A.y-B.y))/D,uy=(a2*(C.x-B.x)+b2*(A.x-C.x)+c2*(B.x-A.x))/D;
    return {a,b,c,x:ux,y:uy,r:(A.x-ux)*(A.x-ux)+(A.y-uy)*(A.y-uy)};};
  let tris=[tri(n,n+1,n+2)];
  for(let i=0;i<n;i++){
    const p=pts[i], edges=new Map(), keep=[];
    for(const t of tris){
      if((p.x-t.x)*(p.x-t.x)+(p.y-t.y)*(p.y-t.y)<t.r-1e-9){[[t.a,t.b],[t.b,t.c],[t.c,t.a]].forEach(([u,v])=>{const k=u<v?u*100000+v:v*100000+u;edges.set(k,edges.has(k)?null:[u,v]);});}
      else keep.push(t);
    }
    edges.forEach(ed=>{if(ed)keep.push(tri(ed[0],ed[1],i));});
    tris=keep;
  }
  /* every triangle counter-clockwise on the drawing (owner, 2026-12-09: the faces were wound at random) */
  return tris.filter(t=>t.a<n&&t.b<n&&t.c<n).map(t=>ccw2(P[t.a],P[t.b],P[t.c])<0?[t.a,t.c,t.b]:[t.a,t.b,t.c]);
}
/* a flat end or face in rock pitch: tight to its outline, broken in the middle.
   o (a border's band, owner 2026-12-10): {sink, step, reach}. sink: the chips go back INTO the stone by this share of their
   size, so the band is level with the face along both its lines and never stands in front of the panel beside it; step: the
   size of a chip; reach: how far from a line the chips are full size.
   {flat:true} (the panel inside a band): no chips at all, a level face of any finish cut into the same small triangles,
   so it has the band's own points along the interior contour and the two meet point for point. */
function rockCap(poly,holes,map3,nrm,seed,o){
  holes=holes||[]; const loops=[poly].concat(holes), rnd=rng(seed*7919+13), nz=rockNoise(seed*131+7), reach=(o&&o.reach)||2.2, out=o&&o.sink?-o.sink:1, fq=(o&&o.freq)||1;
  let x0=1e9,y0=1e9,x1=-1e9,y1=-1e9, area=0; poly.forEach((p,i)=>{const q=poly[(i+1)%poly.length];area+=p.x*q.y-q.x*p.y;x0=Math.min(x0,p.x);y0=Math.min(y0,p.y);x1=Math.max(x1,p.x);y1=Math.max(y1,p.y);});
  const hstep=(o&&o.step)||Math.max(1.05,Math.sqrt(Math.abs(area)/2/620)), pts=[], edge=[];
  /* a hole that is only partly on this face (a cutout across a band's interior contour): only its points on the face */
  loops.forEach((lp,li)=>densify(lp,hstep*0.9,true).forEach(p=>{if(li&&!pip(p,poly)&&loopDist(p,[poly])>1e-6)return;pts.push(p);edge.push(0);}));
  for(let r=0,y=y0+hstep*0.5;y<y1;y+=hstep*0.87,r++) for(let x=x0+(r%2?hstep*0.5:0);x<x1;x+=hstep){
    const p=V(x+(rnd()-0.5)*hstep*0.55,y+(rnd()-0.5)*hstep*0.55);
    if(!pip(p,poly)||holes.some(hh=>pip(p,hh))) continue;
    const dB=loopDist(p,loops); if(dB<hstep*0.55) continue;
    pts.push(p); edge.push(Math.min(1,dB/reach));
  }
  const pos=[],uv=[],idx=[];
  const level=!!(o&&o.flat);
  pts.forEach((p,i)=>{const b=map3(p),dsp=edge[i]&&!level?out*rockDisp(nz,p.x*fq,p.y*fq,edge[i]):0;pos.push(b[0]+nrm[0]*dsp,b[1]+nrm[1]*dsp,b[2]+nrm[2]*dsp);uv.push(p.x,p.y);});
  const sg=mapSign(map3,nrm);
  delaunay(pts).forEach(t=>{const c=V((pts[t[0]].x+pts[t[1]].x+pts[t[2]].x)/3,(pts[t[0]].y+pts[t[1]].y+pts[t[2]].y)/3);if(pip(c,poly)&&!holes.some(hh=>pip(c,hh)))idx.push(t[0],sg>0?t[1]:t[2],sg>0?t[2]:t[1]);});
  if(level){const g=geoFrom(pos,uv,idx);g.userData.cap=true;return g;}
  return rockGeo(pos,uv,idx,rnd);
}
const faceGeo=(look,poly,holes,map3,nrm,seed)=>look==='rock'&&poly.length>2?rockCap(poly,holes,map3,nrm,seed):capGeo(poly,holes,map3,nrm);
const tv=(t,i)=>Array.isArray(t)?t[i]:t;
/* a crown top (ridge, apex): the slope down to the front edge, the slope down to the back edge, and what is left between
   them at each end, each its own mesh under its own key (owner, 2026-12-10: the same faces the Engraving step lays flat,
   SB.crownFaces in sb-flatten.js, so a design drawn on a slope's page lands on that slope). zF, zB: the front and back edge;
   map(x,h,z) gives the point in the view. -> [{tag, geo}] */
function crownGeo(cr,zF,zB,map){
  return SB.crownFaces(cr,zF,zB).map(cf=>{
  const pos=[],uv=[],idx=[];
  /* one flat piece of the face (three points or more, SB.crownFaces), wound to point the way up does */
  const quad=(P,up)=>{
    const n=[0,0,0]; P.forEach((a,k)=>{const b=P[(k+1)%P.length];n[0]+=(a[1]-b[1])*(a[2]+b[2]);n[1]+=(a[2]-b[2])*(a[0]+b[0]);n[2]+=(a[0]-b[0])*(a[1]+b[1]);});
    if(Math.hypot(n[0],n[1],n[2])<1e-7) return;
    const i=pos.length/3, flip=n[0]*up[0]+n[1]*up[1]+n[2]*up[2]<0;
    P.forEach(p=>{const m=map(p[0],p[1],p[2]);pos.push(m[0],m[1],m[2]);uv.push(p[0],p[2]);});
    for(let k=1;k<P.length-1;k++){if(flip) idx.push(i,i+k+1,i+k); else idx.push(i,i+k,i+k+1);}
  };
  cf.quads.forEach(q=>quad(q.p,q.up));
  if(!idx.length) return null;
  const g=geoFrom(pos,uv,idx); g.userData.smooth=false; return {tag:cf.tag,geo:g};
  }).filter(Boolean);
}
function wallGeo(pl,across,outv,t0,t1,rock,seed,span){
  if(!rock){
    const nr=normals(pl).map(n=>mul(n,-1)), pos=[],uv=[],idx=[]; let s=0;
    pl.forEach((p,i)=>{if(i)s+=dist(pl[i-1],p);[tv(t0,i),tv(t1,i)].forEach(t=>{const b=across(p,t);pos.push(b[0],b[1],b[2]);uv.push(s,t*span);});});
    /* owner, 2026-12-09: each strip of the wall wound to point out (outv of its own outline normal) */
    for(let i=0;i<pl.length-1;i++){
      const a=i*2, o=outv(norm(lerp(nr[i],nr[i+1],0.5))), A=pos.slice(a*3,a*3+3), B=pos.slice(a*3+6,a*3+9), C=pos.slice(a*3+3,a*3+6), D=pos.slice(a*3+9,a*3+12);
      const n1=sideOf(A,B,C,o), n2=sideOf(C,B,D,o);
      if(n1+n2<0) idx.push(a,a+1,a+2,a+1,a+3,a+2); else idx.push(a,a+2,a+1,a+1,a+2,a+3);
    }
    return geoFrom(pos,uv,idx);
  }
  /* scatter points over the face (u along the outline, v across it) so the chips fall at random, not in rows */
  const S0=[0]; for(let i=1;i<pl.length;i++) S0.push(S0[i-1]+dist(pl[i-1],pl[i]));
  const tu=(t,u)=>{if(!Array.isArray(t))return t;let i=1;while(i<pl.length-1&&S0[i]<u)i++;const k=(S0[i]-S0[i-1])?(u-S0[i-1])/(S0[i]-S0[i-1]):0;return t[i-1]+(t[i]-t[i-1])*Math.max(0,Math.min(1,k));};
  const len=plen(pl), depth=Math.max(...pl.map((_,i)=>Math.abs(tv(t1,i)-tv(t0,i))))*span, rnd=rng(seed*977+5), nz=rockNoise(seed*53+11);
  const h=Math.max(1.0,Math.sqrt(len*depth/700)), line=densify(pl,h*0.9,false), nrl=normals(line).map(n=>mul(n,-1)), S=[0];
  for(let i=1;i<line.length;i++) S.push(S[i-1]+dist(line[i-1],line[i]));
  const at=u=>{let i=1;while(i<line.length-1&&S[i]<u)i++;const k=(S[i]-S[i-1])?(u-S[i-1])/(S[i]-S[i-1]):0;return {p:lerp(line[i-1],line[i],k),n:norm(lerp(nrl[i-1],nrl[i],k))};};
  const pts=[], nv=Math.max(2,Math.ceil(depth/(h*0.9)));
  S.forEach(u=>{pts.push(V(u,0));pts.push(V(u,depth));});
  for(let j=1;j<nv;j++){pts.push(V(0,depth*j/nv));pts.push(V(len,depth*j/nv));}
  for(let r=0,v=h*0.5;v<depth;v+=h*0.87,r++) for(let u=(r%2?h*0.5:0)+h*0.25;u<len;u+=h){
    const q=V(u+(rnd()-0.5)*h*0.6,v+(rnd()-0.5)*h*0.6);
    if(Math.min(q.x,len-q.x,q.y,depth-q.y)<h*0.5) continue;
    pts.push(q);
  }
  const pos=[],uv=[],idx=[], thin=Math.min(1,depth/3);
  pts.forEach(q=>{
    const w=at(q.x), ta=tu(t0,q.x), tb=tu(t1,q.x), t=ta+(tb-ta)*(depth?q.y/depth:0), b=across(w.p,t), o=outv(w.n), dB=Math.min(q.x,len-q.x,q.y,depth-q.y);
    const dsp=dB>1e-6?rockDisp(nz,q.x,q.y,Math.min(1,dB/2.2)*thin):0;
    pos.push(b[0]+o[0]*dsp,b[1]+o[1]*dsp,b[2]+o[2]*dsp); uv.push(q.x,t*span);
  });
  /* owner, 2026-12-09: the chips wound to point out (the drawing's u, v turn the same way over the whole wall) */
  const tw=delaunay(pts); let side=0;
  tw.forEach(t=>{const P0=pos.slice(t[0]*3,t[0]*3+3),P1=pos.slice(t[1]*3,t[1]*3+3),P2=pos.slice(t[2]*3,t[2]*3+3),w=at((pts[t[0]].x+pts[t[1]].x+pts[t[2]].x)/3);side+=sideOf(P0,P1,P2,outv(w.n));});
  tw.forEach(t=>side<0?idx.push(t[0],t[2],t[1]):idx.push(t[0],t[1],t[2]));
  return rockGeo(pos,uv,idx,rnd);
}
/* how much a triangle's winding points along o (its area times the cosine) */
function sideOf(A,B,C,o){const u=[B[0]-A[0],B[1]-A[1],B[2]-A[2]],w=[C[0]-A[0],C[1]-A[1],C[2]-A[2]];return (u[1]*w[2]-u[2]*w[1])*o[0]+(u[2]*w[0]-u[0]*w[2])*o[1]+(u[0]*w[1]-u[1]*w[0])*o[2];}
/* an edge surface between the outline (outer) and its inset (inner), in the edge's own cross-section */
function loftEdge(outer,inner,ed,cap,dep,place,m){
  const capPrim=ed.p1===cap, rows=sampleNodes(ed.t.nodes,p=>p).map(p=>capPrim?[p.x,p.y]:[p.y,p.x]), R=rows.length, pos=[],uv=[],idx=[]; let sl=0;
  outer.forEach((o,i)=>{if(i)sl+=dist(outer[i-1],o);rows.forEach((r,j)=>{const v=place(lerp(o,inner[i],Math.max(0,Math.min(1,r[0]))),Math.max(0,Math.min(1,r[1]))*dep*(m?m[i]:1));pos.push(v[0],v[1],v[2]);uv.push(sl,(j/(R-1))*Math.hypot(dist(o,inner[i]),dep*(m?m[i]:1)));});});
  for(let i=0;i<outer.length-1;i++)for(let j=0;j<R-1;j++){const a=i*R+j,b=a+1,c=a+R,d=c+1;idx.push(a,c,b,b,c,d);}
  return geoFrom(pos,uv,idx);
}
function flatLoft(outer,inner,dep,place){
  const pos=[],uv=[],idx=[]; let sl=0;
  outer.forEach((o,i)=>{if(i)sl+=dist(outer[i-1],o);const a=place(o,dep),b=place(inner[i],0);pos.push(a[0],a[1],a[2],b[0],b[1],b[2]);uv.push(sl,0,sl,Math.hypot(dist(o,inner[i]),dep));});
  for(let i=0;i<outer.length-1;i++){const k=i*2;idx.push(k,k+2,k+1,k+1,k+2,k+3);}
  return geoFrom(pos,uv,idx);
}
/* add a point part-way along a line, unless one is already close by */
function addPointAt(p,s){
  const len=plen(p); if(!(s>0.08&&s<len-0.08)) return p; let acc=0;
  for(let i=0;i<p.length-1;i++){const d=dist(p[i],p[i+1]);if(s<=acc+d){if(s-acc<0.12||acc+d-s<0.12)return p;return p.slice(0,i+1).concat([lerp(p[i],p[i+1],(s-acc)/d)],p.slice(i+1));}acc+=d;}
  return p;
}
/* Everything needed to build the edges round one flat end of a piece (cap). For each piece of the outline:
   p     its points, with one added a short way in from a corner where the neighbouring edge is a different size
   inner where the edge ends on the flat end
   D     how deep the edge is at each point. At a corner both pieces use the deeper of the two, so they meet cleanly.
   own   how deep the piece's own edge is along its length
   pre, post, sw   where a border's band ends against a plain side (bandEnds in sb-app.js) */
/* (merge, 2026-12-10) a profile part's long edge with a finish per segment is one piece per segment (sb-app.js cutProfile:
   'e_<id>', 'e_<id>#n'). An edge round the end of the part (a Bevel on the Top / Left Edge) takes its width and depth
   across such a piece from the sides before and after it, so the segments of one edge are one piece here, cut back into
   the segments' pieces after: as separate pieces each took nothing from its neighbour segment, the end edge pinched to
   nothing between them and the stone was not sound (a model's bevelled cap, or a base, with a 2" Ogee in two finishes
   and Bevels on its ends: 2 to 113 edges shared by more than two faces). Pieces of no such edge are as before. */
function capRing(e,pt,cap,pieces,maxDep,noInsert){
  const base=t=>t&&t.startsWith('e_')?t.split('#')[0]:null, gs=[];
  pieces.forEach(pc=>{const b=base(pc.tag||''), g=gs[gs.length-1];
    if(b&&g&&g.b===b&&pc.p.length&&dist(g.p[g.p.length-1],pc.p[0])<1e-6){g.parts.push(pc);g.p=g.p.concat(pc.p.slice(1));}
    else gs.push({b,tag:pc.tag,p:pc.p.slice(),parts:[pc]});});
  if(gs.every(g=>g.parts.length<2)) return capRingOne(e,pt,cap,pieces,maxDep,noInsert);
  const rows=capRingOne(e,pt,cap,gs.map(g=>({tag:g.tag,p:g.p})),maxDep,noInsert), out=[];
  rows.forEach((r,k)=>{
    const g=gs[k]; if(g.parts.length<2){out.push(r);return;}
    const n=r.p.length; let a=0;
    g.parts.forEach((pc,j)=>{
      let b=n-1;
      if(j<g.parts.length-1){const E=pc.p[pc.p.length-1];let bd=1e9;for(let i=a+1;i<n-1;i++){const d=dist(r.p[i],E);if(d<bd){bd=d;b=i;}}}
      const s=Object.assign({},r,{tag:pc.tag,ed:capEdge(e,pt,cap,pc.tag)});
      Object.keys(r).forEach(key=>{const v=r[key];if(!Array.isArray(v))return;if(v.length===n)s[key]=v.slice(a,b+1);else if(v.length===n-1)s[key]=v.slice(a,b);});
      s.has=s.D.some(v=>v>1e-6)||s.p.some((q,i)=>dist(q,s.inner[i])>1e-6);
      out.push(s); a=b;
    });
  });
  return out;
}
/* (integrate, 2026-12-10) a profile piece of a long edge ('e_<id>') that is small beside the edge round the end next to it
   (a Margin's 1/16" round between the plain top and a front with a 1" Bevel round the end) is taken as the sharp corner it
   nearly is: the end edge's inner line goes on to where it meets the plain side's line (X), and each point of the piece is
   as deep as the end edge is that far from the side it is on, as at a sharp corner. As a corner piece it took the end edge
   from nothing to its full width over its 0.06" round, its inner line turned back on itself along the top and the stone
   was not sound there (a base, a columbarium cap or a bench seat with a Margin on the Front / Top and a Bevel on the
   Front / Left: 1 to 2 edges shared by more than two faces, in one finish or a finish per segment). -> null, or
   {a: the plain side, b: the side with the edge, aEnd: the plain side's end at the piece (its last point or 0), X, s(p):
   how far p is in from the edged side's line, w, d: the edged side's width and depth, fwd: the plain side comes first} */
function sharpJoin(rows,k,conn){
  const n=rows.length, J=rows[k]; if(n<3||!J.join||!J.tag.startsWith('e_')||J.p.length<2) return null;
  const pk=(k-1+n)%n, nk=(k+1)%n;
  for(const [ia,ib] of [[pk,nk],[nk,pk]]){
    const A=rows[ia], B=rows[ib], fwd=ia===pk; if(A.join||B.join||A.p.length<2||B.p.length<2) continue;
    if(!(fwd?conn(A,J)&&conn(J,B):conn(B,J)&&conn(J,A))) continue;
    if(A.w0>1e-9||A.d0>1e-9||!(B.w0>1e-6&&B.d0>1e-6)||(B.ed&&(B.ed.run||B.ed.taper||B.ed.band))) continue;
    const bL=B.p.length-1, b0=fwd?B.p[0]:B.p[bL], b1=fwd?B.p[1]:B.p[bL-1], t=norm(V((fwd?1:-1)*(b1.x-b0.x),(fwd?1:-1)*(b1.y-b0.y))), nB=V(-t.y,t.x);
    const s=p=>(p.x-b0.x)*nB.x+(p.y-b0.y)*nB.y, w=B.w0, d=B.d0;
    if(!J.p.every(p=>s(p)>-1e-6&&s(p)<0.25*w)) continue;
    const aL=A.p.length-1, aEnd=fwd?aL:0, ae=A.p[aEnd], an=A.p[fwd?aL-1:1], ad=norm(V(an.x-ae.x,an.y-ae.y)), sl=ad.x*nB.x+ad.y*nB.y;
    if(!(sl>0.2)) continue;
    const tx=(w-s(ae))/sl; if(!(tx>0&&tx<0.9*dist(ae,an))) continue;
    return {a:ia,b:ib,aEnd,X:V(ae.x+ad.x*tx,ae.y+ad.y*tx),s,w,d,fwd};
  }
  return null;
}
function capRingOne(e,pt,cap,pieces,maxDep,noInsert){
  const isJoin=t=>t.startsWith('c_')||t.startsWith('e_');
  const base=pieces.map(pc=>{const tag=pc.tag||'', ed=capEdge(e,pt,cap,tag), j=isJoin(tag);return {tag,p:pc.p,ed,join:j,w0:ed&&!j?Math.max(ed.on[cap],0.02):0,d0:ed&&!j?Math.min(maxDep,ed.on[ed.p1===cap?ed.p2:ed.p1]):0};});
  const n=base.length, conn=(a,b)=>dist(a.p[a.p.length-1],b.p[0])<1e-4;
  if(!noInsert&&n>1) base.forEach((r,k)=>{
    if(r.join) return;
    const pv=base[(k-1+n)%n], nx=base[(k+1)%n], len=plen(r.p), dif=o=>!o.join&&(Math.abs(o.d0-r.d0)>1e-6||Math.abs(o.w0-r.w0)>1e-6), zone=o=>Math.min(len*0.45,Math.max(0.4,1.6*Math.max(r.d0,o.d0,r.w0,o.w0)));
    /* a plain side next to a small profile piece is given the point a sharp corner would give it (sharpJoin) */
    const sj=j=>{const x=sharpJoin(base,j,conn);return x&&base[x.a]===r?base[x.b]:null;}, sn=sj((k+1)%n), sp=sj((k-1+n)%n);
    let q=r.p; if(conn(r,nx)&&(dif(nx)||sn)) q=addPointAt(q,len-zone(sn||nx)); if(conn(pv,r)&&(dif(pv)||sp)) q=addPointAt(q,zone(sp||pv)); r.p=q;
  });
  const rows=ringWidths(base,r=>r.ed,false); rows.forEach((r,k)=>{r.w=base[k].w0;});
  insetRing(rows);
  bandEnds(rows);
  const endD=(k,atEnd)=>base[k].join?0:base[k].d0*(rows[k].m?rows[k].m[atEnd?rows[k].p.length-1:0]:1);
  rows.forEach((r,k)=>{
    const last=r.p.length-1, pk=(k-1+n)%n, nk=(k+1)%n; r.o=r.p;
    if(r.join&&r.mix){
      /* a corner piece goes from the depth of the side before it to the depth of the side after it
         (none: a leg left with no edge has no depth either; insetRing in sb-app.js, owner 2026-12-10) */
      const dA=endD(pk,true), dB=endD(nk,false), sd=r.mix.map((t,i)=>r.none&&r.none[i]?0:dA+(dB-dA)*t);
      r.D=r.p.map((_,i)=>i===0?dA:i===last?dB:(sd[i-1]+sd[i])/2);
    } else {
      r.D=r.p.map((_,i)=>base[k].d0*(r.m?r.m[i]:1));
      if(n>1&&conn(rows[pk],r)) r.D[0]=Math.max(r.D[0],endD(pk,true));
      if(n>1&&conn(r,rows[nk])) r.D[last]=Math.max(r.D[last],endD(nk,false));
    }
    r.has=r.D.some(v=>v>1e-6)||r.p.some((q,i)=>dist(q,r.inner[i])>1e-6);
    /* own: how deep this piece's own edge is along its length (not what a neighbour cuts out of its two ends) */
    r.own=base[k].join||!r.ed?0:(r.m?Math.max(...r.D):base[k].d0);
  });
  /* a small profile piece between a plain side and an end edge is a sharp corner (sharpJoin): its inner line runs from X,
     on the plain side's line, to where the edged side's begins, and each point is as deep as the end edge is there */
  if(n>2) rows.forEach((r,k)=>{
    const x=sharpJoin(base,k,conn); if(!x) return;
    const A=rows[x.a], B=rows[x.b], L=r.p.length-1, bi=x.fwd?0:B.p.length-1, ia=x.fwd?0:L, ib=x.fwd?L:0, P0=r.p[ia], P1=r.p[ib];
    const dep=p=>x.d*Math.max(0,Math.min(1,1-x.s(p)/x.w)), seg=V(P1.x-P0.x,P1.y-P0.y), ll=seg.x*seg.x+seg.y*seg.y, Bi=B.inner[bi];
    r.p.forEach((p,i)=>{const t=ll>1e-12?Math.max(0,Math.min(1,((p.x-P0.x)*seg.x+(p.y-P0.y)*seg.y)/ll)):0;r.inner[i]=i===ib?Bi:lerp(x.X,Bi,t);r.D[i]=i===ib?B.D[bi]:dep(p);});
    A.inner[x.aEnd]=x.X; A.D[x.aEnd]=r.D[ia];
    [A,r].forEach(q=>{q.has=q.D.some(v=>v>1e-6)||q.p.some((p,i)=>dist(p,q.inner[i])>1e-6);});
  });
  /* owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4" to 3/8"". S: how far below the
     face the stone is at each point because a border's band lies there (bandEdge: sink), on the band's pieces and on the
     points of a plain piece the band has taken at its end (bandEnds: tk); null on every other piece, so they are as before */
  const sk=Math.max(0,...rows.filter(r=>r.ed&&r.ed.band).map(r=>+r.ed.sink||0));
  rows.forEach(r=>{r.S=null;if(!(sk>0))return;
    if(r.ed&&r.ed.band){if(+r.ed.sink>0)r.S=r.p.map(()=>+r.ed.sink);}
    else if(r.tk&&r.tk.length===r.p.length&&r.tk.some(Boolean)) r.S=r.p.map((_,m)=>r.tk[m]?sk:0);});
  return rows;
}
/* A border's band on a flat end (Shell Rock; owner, 2026-12-10: "where the rock pitch comes onto the face of the granite by
   x amount"). rows: that end's capRing. Each run of band pieces is one surface from the outline in to the interior contour,
   so nothing shows where the top turns into a side. In rock pitch it is chipped back into the stone, tight to the outline
   (where the sides start) and to the interior contour (where the panel starts), so there is no gap and nothing overlaps.
   Any other finish, or a run that a neighbouring edge cuts into, is the plain strip of an edge (ringLoft).
   add(key, geo, look) takes each surface. -> the rows it made (so the caller does not make them again), each with the size
   of its chips, or 0 for a plain strip: the panel is given the same points along the interior contour (bandInner), so the
   two surfaces meet point for point. */
/* a through cutout (holes) can lie in the band, or across its interior contour: the band is cut out round it too, and
   where a hole crosses the contour that point is put on the contour (r.cx) and on the hole (done.holes), so the band,
   the panel and the hole all have it. (The band used to be made with no holes at all and covered the cutout.) */
const segX=(a,b,c,d)=>{const r=V(b.x-a.x,b.y-a.y), s=V(d.x-c.x,d.y-c.y), den=r.x*s.y-r.y*s.x; if(Math.abs(den)<1e-12) return null;
  const t=((c.x-a.x)*s.y-(c.y-a.y)*s.x)/den, u=((c.x-a.x)*r.y-(c.y-a.y)*r.x)/den; return t>1e-9&&t<1-1e-9&&u>-1e-9&&u<1+1e-9?t:null;};
const cutInto=(line,closed,others)=>{const out=[], n=line.length, m=closed?n:n-1;
  for(let i=0;i<m;i++){const a=line[i], b=line[(i+1)%n], ts=[];
    others.forEach(o=>{for(let k=0;k<o.n;k++){const t=segX(a,b,o.p[k],o.p[(k+1)%o.p.length]);if(t!=null)ts.push(t);}});
    out.push(a); ts.sort((x,y)=>x-y).forEach((t,k)=>{if(!k||t-ts[k-1]>1e-9)out.push(lerp(a,b,t));});}
  if(!closed) out.push(line[n-1]); return out;};
/* owner, 2026-12-14: a full ring's panel contour is the whole closed loop. It densifies the raw interior contour the same
   way the band's hole and its step do (rockCap, bandStep), so the three meet point for point round the closed seam. */
const bandInner=(rows,done)=>done.ring?densify(joinPts(...rows.map(r=>r.cx||r.inner)),(done.ringStep||1)*0.9,true)
  :joinPts(...rows.map((r,i)=>done.get(i)?densify(r.cx||r.inner,done.get(i)*0.9,false):r.inner));
const bandPanel=(look,rows,done,holes,map3,nrm,seed)=>{const poly=bandInner(rows,done), chip=[...done.values()].some(v=>v>0);
  return chip&&look!=='rock'&&poly.length>2?rockCap(poly,done.holes||holes,map3,nrm,seed,{flat:true}):faceGeo(look,poly,holes,map3,nrm,seed);};
function bandRuns(rows,cap,map3,nrm,place,seed,add,holes){
  const n=rows.length, is=r=>!!(r.ed&&r.ed.band&&r.has), done=new Map();
  if(!rows.some(is)) return done;
  holes=(holes||[]).filter(hh=>hh&&hh.length>2);
  if(holes.length){
    const lines=rows.filter(is).map(r=>({p:r.inner,n:r.inner.length-1})); done.cl=lines;
    rows.forEach(r=>{if(is(r))r.cx=cutInto(r.inner,false,holes.map(hh=>({p:hh,n:hh.length})));});
    done.holes=holes.map(hh=>cutInto(hh,true,lines));
  }
  /* where a band runs out to nothing against a plain side (a top-only band, round a shaped corner), its two lines are
     brought together at the end, and the side's with them, so no sliver a hundredth of an inch wide is left there */
  rows.forEach((r,i)=>{
    if(!is(r)) return; const pv=rows[(i-1+n)%n], nx=rows[(i+1)%n], e=r.p.length-1, pe=pv.p.length-1;
    if(!is(pv)&&r.D[0]<1e-6&&dist(r.inner[0],r.p[0])<0.05){if(dist(pv.p[pe],r.p[0])<1e-4&&dist(pv.inner[pe],r.inner[0])<1e-6)pv.inner[pe]=pv.p[pe];r.inner[0]=r.p[0];}
    if(!is(nx)&&r.D[e]<1e-6&&dist(r.inner[e],r.p[e])<0.05){if(dist(nx.p[0],r.p[e])<1e-4&&dist(nx.inner[0],r.inner[e])<1e-6)nx.inner[0]=nx.p[0];r.inner[e]=r.p[e];}
  });
  let s=0; while(s<n&&is(rows[s])) s++; if(s===n) s=0;
  for(let k=0;k<n;k++){
    const i=(s+k)%n; if(!is(rows[i])||done.has(i)) continue;
    const run=[], at=[]; for(let j=i;is(rows[j])&&!done.has(j);j=(j+1)%n){run.push(rows[j]);at.push(j);done.set(j,0);}
    const ed=run[0].ed, w=Math.max(0.25,+ed.on[cap]||0), level=run.every(r=>r.D.every(v=>v<1e-6)), step=Math.max(0.3,Math.min(0.8,w/4));
    /* owner, 2026-12-14: a band picked on every edge is a full ring round the panel: it takes the whole outline and leaves
       the interior contour as a hole (an annulus), the panel is the closed shape inside it, and the step runs the loop. */
    const ring=run.length===n&&rows.every(is);
    /* with the outline the band takes at each end (bandEnds): from where its contour meets the outline, round to there again */
    const outer=ring?joinPts(...run.map(r=>r.o)):joinPts(run[0].pre||[],...run.map(r=>r.o),run[run.length-1].post||[]);
    const line=joinPts(...run.map(r=>r.cx||r.inner)), poly=ring?outer:joinPts(outer,line.slice().reverse());
    const holes=ring?[line].concat(done.holes||[]):(done.holes||[]);
    if(ring){done.ring=true;done.ringStep=step;}
    /* owner, 2026-12-10: below the polish by sink (bandEdge): the band's surface is that far down, its chips further in */
    const sink=+ed.sink||0; if(sink>0) done.sink=Math.max(done.sink||0,sink);
    /* owner, 2026-12-10: with no add (bandLine, for the exact solid), only each run's interior contour, and the band itself
       (outer: the outline it takes, from where its contour leaves the outline to where it comes back) */
    if(!add){(done.lines=done.lines||[]).push({key:ed.key,line,outer,sink,ring});continue;}
    /* the step runs along the contour, and on to the outline where the band is cut across at an end (bandEnds: the cut
       down the wall of a notch ends a little way from the outline); a ring's step runs the closed loop (first point again) */
    const pre=run[0].pre, post=run[run.length-1].post;
    const stepPts=ring?(ds=>ds.concat([ds[0]]))(densify(line,step*0.9,true))
      :densify(joinPts(pre&&pre.length?[pre[0]]:[],line,post&&post.length?[post[post.length-1]]:[]),step*0.9,false);
    /* the step runs ALONG the interior contour, so only a real cut-out (done.holes) breaks it, never the ring's own
       contour (which is the band's hole for the annulus, not the step's) */
    const stepHoles=done.holes||[];
    /* owner, 2026-12-14: the band wants a real rock-pitch texture (chunky, like a rock-pitch end), not a smooth dish. It still
       lies below the polish and chips back from there: a short reach (the chips reach full depth quickly, so the floor is
       broken all across, not ramped into a bowl) and a finer step and freq (smaller, denser chips) make it read as chiselled. */
    if(ed.look==='rock'&&level&&poly.length>2){
      const g=rockCap(poly,holes,sink>0&&place?p=>place(p,sink):map3,nrm,seed,{sink:Math.min(0.35,0.18*w),step,reach:Math.max(0.35,0.28*w),freq:1.7});
      add(ed.key,sink>0&&place?bandStep(g,stepPts,sink,place,stepHoles):g,ed.look);at.forEach(j=>done.set(j,step));}
    else{run.forEach(r=>add(ed.key,ringLoft(r,cap,place),ed.look));
      if(sink>0&&place){const g=bandStep(null,stepPts,sink,place,stepHoles);if(g)add(ed.key,g,ed.look);}}
  }
  return done;
}
/* owner, 2026-12-10: the step down along a band's interior contour (line) from the face to sink below it, part of the band
   (its key and finish). Not where a cut-out lies across the contour. g: the band's chipped surface (rockGeo, corners of
   its own), which gets the step's triangles; null: the step alone (a plain strip) -> the geometry */
function bandStep(g,line,sink,place,holes){
  const P=[],U=[]; let s=0;
  for(let i=0;i<line.length-1;i++){
    const a=line[i], b=line[i+1], l=dist(a,b); if(!(l>1e-9)) continue;
    const m=lerp(a,b,0.5); if(holes.some(hh=>pip(m,hh))){s+=l;continue;}
    const A0=place(a,0),B0=place(b,0),A1=place(a,sink),B1=place(b,sink);
    P.push(...A0,...B0,...B1,...A0,...B1,...A1); U.push(s,0,s+l,0,s+l,sink,s,0,s+l,sink,s,sink); s+=l;
  }
  if(!P.length) return g;
  if(!g){const pos=[],uv=[],idx=[];for(let k=0;k<P.length/3;k++){pos.push(P[k*3],P[k*3+1],P[k*3+2]);uv.push(U[k*2],U[k*2+1]);idx.push(k);}
    const o=geoFrom(pos,uv,idx);o.userData.nolines=true;return o;}
  const at=n=>g.attributes[n]?Array.from(g.attributes[n].array):[], pos=at('position').concat(P), uv=at('uv').concat(U), col=at('color');
  for(let k=0;k<P.length/3;k++) col.push(0.92,0.92,0.92);
  const o=new THREE.BufferGeometry();
  o.setAttribute('position',new THREE.Float32BufferAttribute(pos,3)); o.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2));
  if(g.attributes.color) o.setAttribute('color',new THREE.Float32BufferAttribute(col,3));
  o.computeVertexNormals(); o.userData=Object.assign({},g.userData); g.dispose(); return o;
}
/* the cross-section an edge is cut to, from the flat end (inner) out to the side (outer): pairs of [how far across, how deep] */
function ringSection(r,cap){
  if(!r.ed) return [[1,0],[0,1]];
  const prim=r.ed.p1===cap, sec=sampleNodes(r.ed.t.nodes,p=>p).map(p=>prim?[p.x,p.y]:[p.y,p.x]); if(!prim) sec.reverse();
  return sec.map(q=>[Math.max(0,Math.min(1,q[0])),Math.max(0,Math.min(1,q[1]))]);
}
/* (owner, 2026-12-10) S: a border's band below the polish lowers its pieces (capRingOne) */
const ringCurve=(r,cap,place,i)=>ringSection(r,cap).map(q=>place(lerp(r.o[i],r.inner[i],q[0]),(r.S?r.S[i]:0)+q[1]*r.D[i]));
/* the surface of the edge on one piece (or the trimmed corner of a plain side), with the stone grain at its true size */
function ringLoft(r,cap,place){
  const sec=ringSection(r,cap), cols=r.p.map((o,i)=>sec.map(q=>place(lerp(r.o[i],r.inner[i],q[0]),(r.S?r.S[i]:0)+q[1]*r.D[i])));
  const g=gridGeo(cols); g.userData.nolines=true; return g;
}
/* owner, 2026-12-10: the surface of the edge on one piece, as add(key, geo, look) takes it. An edge that uses neither of
   the two below is ringLoft, as before. An edge that runs part of its side (r.ed.run, sb-app.js runWidths) is built only
   where it runs; a profile with a finish per segment (r.ed.segs) is one surface per segment, a segment in another finish
   under its own key ('<edge key>#n'). Outside its run, where the edge on the next side still cuts into this one at a
   corner, that bit is the face's (key), as it is when this side has no edge. Triangles with two corners at one point
   (where the edge comes to nothing) are left out. */
function edgeSurf(r,cap,place,add,key,look){
  const ed=r.ed;
  if(!ed||(!ed.run&&!ed.segs)){add(ed?ed.key:key,ringLoft(r,cap,place),ed?ed.look:look);return;}
  const sec=ringSection(r,cap), S=sec.length, cols=r.p.map((o,i)=>sec.map(q=>place(lerp(r.o[i],r.inner[i],q[0]),q[1]*r.D[i])));
  const prim=ed.p1===cap, cut=i=>r.D[i]>1e-9||dist(r.p[i],r.inner[i])>1e-9, spans=[], other=[];
  if(ed.run&&r.m){for(let i=0;i<r.p.length-1;i++){
    const to=r.m[i]>1e-9||r.m[i+1]>1e-9?spans:cut(i)||cut(i+1)?other:null; if(!to) continue;
    const l=to[to.length-1]; if(l&&l[1]===i) l[1]=i+1; else to.push([i,i+1]);}}
  else spans.push([0,r.p.length-1]);
  /* each segment's points in the section as ringSection has it (turned round when the edge's first face is not this cap) */
  const parts=ed.segs?ed.spans.map((sp,i)=>({a:prim?sp[0]:S-1-sp[1],b:prim?sp[1]:S-1-sp[0],key:ed.segs[i]===ed.fin?ed.key:ed.key+'#'+(i+1),look:ed.segLooks[i]})):[{a:0,b:S-1,key:ed.key,look:ed.look}];
  const d3=(x,y)=>Math.hypot(x[0]-y[0],x[1]-y[1],x[2]-y[2]);
  if(other.length) parts.push({a:0,b:S-1,key,look,other:true});
  /* owner, 2026-12-10 (third review): a span is cut where the edge comes to its full size (the end of a square end or a
     run-out), each part with points of its own, so the steep end does not bend the normals of the long flat strip beside it.
     The export took a planar strip with a bent corner normal for two surfaces, split the side between them and left the
     stone open there (4 edges: a 1" Bevel from 6" to the end of a 36" top, polished sides) */
  const cutAt=sp=>{if(!(ed.run&&r.m))return [sp];const out=[];let s0=sp[0];for(let k=sp[0]+1;k<sp[1];k++){const f=i=>r.m[i]>1-1e-9;if(f(k)!==f(k-1)||f(k)!==f(k+1)){out.push([s0,k]);s0=k;}}out.push([s0,sp[1]]);return out;};
  parts.forEach(sp=>{
    const pos=[],uv=[],idx=[];
    [].concat(...(sp.other?other:spans).map(cutAt)).forEach(([i0,i1])=>{
      const rows=cols.slice(i0,i1+1).map(c=>c.slice(sp.a,sp.b+1)), n=rows.length, m=rows[0].length, base=pos.length/3, U=[0];
      for(let i=1;i<n;i++){let t=0;for(let j=0;j<m;j++)t+=d3(rows[i][j],rows[i-1][j]);U.push(U[i-1]+t/m);}
      rows.forEach((row,i)=>{let v=0;row.forEach((q,j)=>{if(j)v+=d3(q,row[j-1]);pos.push(q[0],q[1],q[2]);uv.push(U[i],v);});});
      const P=k=>rows[Math.floor(k/m)][k%m], tri=(a,b,c)=>{if(d3(P(a),P(b))>1e-9&&d3(P(b),P(c))>1e-9&&d3(P(a),P(c))>1e-9)idx.push(base+a,base+b,base+c);};
      for(let i=0;i<n-1;i++)for(let j=0;j<m-1;j++){const a=i*m+j,b=a+1,c=a+m,d=c+1;tri(a,c,b);tri(b,c,d);}
    });
    if(!idx.length) return;
    const g=geoFrom(pos,uv,idx); g.userData.nolines=true; add(sp.key,g,sp.look);
  });
}
/* where two different edges meet at a corner, their cross-sections differ: this closes the small face between them */
function cornerPatch(a,b,cap,place){
  const A=ringCurve(a,cap,place,a.p.length-1), B=ringCurve(b,cap,place,0), d3=(x,y)=>Math.hypot(x[0]-y[0],x[1]-y[1],x[2]-y[2]);
  if(A.length===B.length&&A.every((q,i)=>d3(q,B[i])<1e-4)) return null;
  /* (owner, 2026-12-10) where a band below the polish meets an edge, the two sections need not share their ends: the ends
     that differ are kept, so the patch closes the step between them. Beside a plain side the band's step (bandStep) and
     the side's wall close it, as before */
  let Bm=B.slice(1,-1); const lowered=(a.S||b.S)&&a.ed&&b.ed;
  if(lowered){Bm=B.slice();if(Bm.length&&d3(Bm[Bm.length-1],A[A.length-1])<1e-6)Bm.pop();if(Bm.length&&d3(Bm[0],A[0])<1e-6)Bm.shift();}
  const poly=A.concat(Bm.reverse()); if(poly.length<3) return null;
  if(lowered){const n=[0,0,0];poly.forEach((p,k)=>{const q=poly[(k+1)%poly.length];n[0]+=(p[1]-q[1])*(p[2]+q[2]);n[1]+=(p[2]-q[2])*(p[0]+q[0]);n[2]+=(p[0]-q[0])*(p[1]+q[1]);});
    if(Math.hypot(n[0],n[1],n[2])<1e-9) return null;}   /* points in one line (the band's end along a plain side): no face */
  const pos=[],uv=[],idx=[], o=poly[0], ex=A[A.length-1], ux=d3(ex,o)||1, X=[(ex[0]-o[0])/ux,(ex[1]-o[1])/ux,(ex[2]-o[2])/ux];
  poly.forEach(q=>{const r=[q[0]-o[0],q[1]-o[1],q[2]-o[2]],t=r[0]*X[0]+r[1]*X[1]+r[2]*X[2],w=Math.hypot(r[0]-t*X[0],r[1]-t*X[1],r[2]-t*X[2]);pos.push(q[0],q[1],q[2]);uv.push(t,w);});
  for(let i=1;i<poly.length-1;i++) idx.push(0,i,i+1);
  const g=geoFrom(pos,uv,idx); g.userData.nolines=true; return g;
}
/* under the corner of a crown top (ridge, apex): an edge on the side arris cuts the corner of the stone away below the
   shoulder, and the crown's slopes still start at the full front (or back) line. The small level face under that corner,
   from the corner (k: 0 or the last point of the top piece q) to the end of the neighbour's edge (nb), is closed here. */
function crownUnder(q,k,nb,cap,place){
  if(!(q.D[k]>1e-6)||!nb) return null;
  const c=ringCurve(nb,cap,place,k===0?nb.p.length-1:0), o=place(q.p[k],0), d3=(x,y)=>Math.hypot(x[0]-y[0],x[1]-y[1],x[2]-y[2]);
  if(c.length<2||d3(c[0],c[c.length-1])<1e-6) return null;
  const pos=o.slice(), uv=[0,0], idx=[];
  c.forEach(v=>{pos.push(v[0],v[1],v[2]);uv.push(v[0]-o[0],v[2]-o[2]);});
  for(let i=1;i<c.length;i++) idx.push(0,i,i+1);
  const g=geoFrom(pos,uv,idx); g.userData.nolines=true; return g;
}
/* under a crown top that has an edge of its own (owner, 2026-12-10): a bigger edge on the side arris cuts the top's edge
   deeper towards that corner (capRing: both use the deeper of the two), and the crown's slope still starts at the edge's
   own depth all the way along. The small level face between those two lines, at the shoulder, is closed here (a Bevel on
   the top with a 2" Bevel on a side arris left the stone open there). */
function crownStep(q,place){
  const pos=[],uv=[],idx=[];
  for(let i=0;i<q.p.length-1;i++){
    const a=Math.abs(q.D[i]-q.own)>1e-6, b=Math.abs(q.D[i+1]-q.own)>1e-6; if(!a&&!b) continue;
    const P=[place(q.p[i],q.own),place(q.p[i+1],q.own)]; if(b) P.push(place(q.p[i+1],q.D[i+1])); if(a) P.push(place(q.p[i],q.D[i]));
    const k=pos.length/3; P.forEach(v=>{pos.push(v[0],v[1],v[2]);uv.push(v[0],v[2]);});
    for(let j=1;j<P.length-1;j++) idx.push(k,k+j,k+j+1);
  }
  if(!idx.length) return null;
  const g=geoFrom(pos,uv,idx); g.userData.nolines=true; return g;
}
/* a surface through rows of points (one row per station), with the stone grain at its true size */
function gridGeo(rows){
  const n=rows.length, m=rows[0].length, pos=[],uv=[],idx=[], d3=(x,y)=>Math.hypot(x[0]-y[0],x[1]-y[1],x[2]-y[2]), U=[0];
  for(let i=1;i<n;i++){let t=0;for(let j=0;j<m;j++)t+=d3(rows[i][j],rows[i-1][j]);U.push(U[i-1]+t/m);}
  rows.forEach((row,i)=>{let v=0;row.forEach((q,j)=>{if(j)v+=d3(q,row[j-1]);pos.push(q[0],q[1],q[2]);uv.push(U[i],v);});});
  for(let i=0;i<n-1;i++)for(let j=0;j<m-1;j++){const a=i*m+j,b=a+1,c=a+m,d=c+1;idx.push(a,c,b,b,c,d);}
  return geoFrom(pos,uv,idx);
}
/* the same surface in rock pitch (a face along the length of a shaped-top slant or bevel): points are scattered over it as on
   a wall (u along the length, v across the rows), tight on its four edges and pushed out away from ctr in between */
function rockGrid(rows,seed,ctr){
  const n=rows.length, m=rows[0].length; if(n<2||m<2) return gridGeo(rows);
  const d3=(x,y)=>Math.hypot(x[0]-y[0],x[1]-y[1],x[2]-y[2]), L3=(a,b,k)=>[a[0]+(b[0]-a[0])*k,a[1]+(b[1]-a[1])*k,a[2]+(b[2]-a[2])*k], U=[0];
  for(let i=1;i<n;i++){let t=0;for(let j=0;j<m;j++)t+=d3(rows[i][j],rows[i-1][j]);U.push(U[i-1]+t/m);}
  const C=rows.map(row=>{const c=[0];for(let j=1;j<m;j++)c.push(c[j-1]+d3(row[j],row[j-1]));const T=c[m-1];return {c:c.map(x=>T>1e-9?x/T:0),T};});
  const len=U[n-1], depth=C.reduce((s,r)=>s+r.T,0)/n; if(len<1e-6||depth<1e-6) return gridGeo(rows);
  const seg=(A,x)=>{let i=1;while(i<A.length-1&&A[i]<x)i++;return [i,(A[i]-A[i-1])>1e-12?Math.max(0,Math.min(1,(x-A[i-1])/(A[i]-A[i-1]))):0];};
  const onRow=(i,t)=>{const [j,k]=seg(C[i].c,t);return L3(rows[i][j-1],rows[i][j],k);};
  const at=(u,v)=>{const [i,k]=seg(U,u), t=Math.max(0,Math.min(1,v/depth));return L3(onRow(i-1,t),onRow(i,t),k);};
  const h=Math.max(1.0,Math.sqrt(len*depth/700)), rnd=rng(seed*977+5), nz=rockNoise(seed*53+11), pts=[], put=(u,v)=>{const l=pts[pts.length-1];if(!l||Math.abs(l.x-u)>1e-6||Math.abs(l.y-v)>1e-6)pts.push(V(u,v));};
  /* the edges: every station and every row point, with more points between them */
  const along=(A,sc)=>{const o=[A[0]*sc];for(let i=1;i<A.length;i++){const k=Math.max(1,Math.ceil((A[i]-A[i-1])*sc/(h*0.9)));for(let s=1;s<=k;s++){const x=(A[i-1]+(A[i]-A[i-1])*s/k)*sc;if(x>o[o.length-1]+1e-6)o.push(x);}}return o;};
  const us=along(U,1); us.forEach(u=>put(u,0)); us.forEach(u=>put(u,depth));
  along(C[0].c,depth).slice(1,-1).forEach(v=>put(0,v)); along(C[n-1].c,depth).slice(1,-1).forEach(v=>put(len,v));
  for(let r=0,v=h*0.5;v<depth;v+=h*0.87,r++) for(let u=(r%2?h*0.5:0)+h*0.25;u<len;u+=h){
    const q=V(u+(rnd()-0.5)*h*0.6,v+(rnd()-0.5)*h*0.6);
    if(Math.min(q.x,len-q.x,q.y,depth-q.y)<h*0.5) continue;
    pts.push(q);
  }
  /* which way is out: the surface's own normal, turned to face away from ctr */
  const e=Math.min(0.05,len/4,depth/4), nrm=q=>{const a=at(Math.min(len,q.x+e),q.y),b=at(Math.max(0,q.x-e),q.y),c=at(q.x,Math.min(depth,q.y+e)),d=at(q.x,Math.max(0,q.y-e));
    const du=[a[0]-b[0],a[1]-b[1],a[2]-b[2]], dv=[c[0]-d[0],c[1]-d[1],c[2]-d[2]], x=[du[1]*dv[2]-du[2]*dv[1],du[2]*dv[0]-du[0]*dv[2],du[0]*dv[1]-du[1]*dv[0]], l=Math.hypot(x[0],x[1],x[2])||1;return [x[0]/l,x[1]/l,x[2]/l];};
  const B=pts.map(q=>at(q.x,q.y)), N=pts.map(nrm); let side=0; B.forEach((b,i)=>{side+=N[i][0]*(b[0]-ctr[0])+N[i][1]*(b[1]-ctr[1])+N[i][2]*(b[2]-ctr[2]);});
  const sg=side<0?-1:1, pos=[],uv=[],idx=[], thin=Math.min(1,depth/3);
  pts.forEach((q,i)=>{
    const b=B[i], dB=Math.min(q.x,len-q.x,q.y,depth-q.y), dsp=dB>1e-6?sg*rockDisp(nz,q.x,q.y,Math.min(1,dB/2.2)*thin):0;
    pos.push(b[0]+N[i][0]*dsp,b[1]+N[i][1]*dsp,b[2]+N[i][2]*dsp); uv.push(q.x,q.y);
  });
  /* owner, 2026-12-09: the chips wound to point away from ctr */
  const tw=delaunay(pts); let out=0;
  tw.forEach(t=>{const P0=pos.slice(t[0]*3,t[0]*3+3),P1=pos.slice(t[1]*3,t[1]*3+3),P2=pos.slice(t[2]*3,t[2]*3+3);out+=sideOf(P0,P1,P2,[(P0[0]+P1[0]+P2[0])/3-ctr[0],(P0[1]+P1[1]+P2[1])/3-ctr[1],(P0[2]+P1[2]+P2[2])/3-ctr[2]]);});
  tw.forEach(t=>out<0?idx.push(t[0],t[2],t[1]):idx.push(t[0],t[1],t[2]));
  return rockGeo(pos,uv,idx,rnd);
}
const edgeDepth=(ed,cap,max)=>ed?Math.min(max,ed.on[ed.p1===cap?ed.p2:ed.p1]):0;
/* owner, 2026-12-09 ("the 3D export did not render right on iPhone Quick Look"): many faces of a piece pointed into the stone
   (the back made from the front, the right end from the left, the edges, the chips), which the view hid by drawing both sides
   of every face and Quick Look does not. Every surface of the piece in group G is turned to point out of the stone
   (P3Mesh.orient: one winding spread over each surface, its side found by rays), so the 3D Proof and Export 3D start from faces
   that point out. The view still draws both sides, so it looks as before. -> how many triangles were turned */
function orientPiece(G){
  if(!G||!window.P3Mesh) return 0;
  G.updateMatrixWorld(true);
  const inv=new THREE.Matrix4().copy(G.matrixWorld).invert(), v=new THREE.Vector3(), ms=[], xyz=[], ref=[], nrm=[], nm=new THREE.Matrix3();
  G.traverse(o=>{if(o.isMesh&&o.userData&&o.userData.key&&!o.userData.p3art&&o.geometry&&o.geometry.attributes.position)ms.push(o);});
  ms.forEach((o,mi)=>{
    const g=o.geometry, P=g.attributes.position, ix=g.index, nt=Math.floor((ix?ix.count:P.count)/3), to=new THREE.Matrix4().multiplyMatrices(inv,o.matrixWorld);
    const N=g.attributes.normal; nm.getNormalMatrix(to);
    for(let t=0;t<nt;t++){let sx=0,sy=0,sz=0;for(let k=0;k<3;k++){const i=ix?ix.getX(t*3+k):t*3+k;v.fromBufferAttribute(P,i).applyMatrix4(to);xyz.push(v.x,v.y,v.z);if(N){v.fromBufferAttribute(N,i);sx+=v.x;sy+=v.y;sz+=v.z;}}
      /* the way the builder meant the face to point, for a loose sheet no ray can judge (review 2026-12-09) */
      if(N){v.set(sx,sy,sz).applyMatrix3(nm);nrm.push([v.x,v.y,v.z]);}else nrm.push(null);ref.push(mi,t);}
  });
  if(!ref.length) return 0;
  const w=P3Mesh.weld(xyz), F=[]; for(let t=0;t<ref.length/2;t++) F.push([w.map[t*3],w.map[t*3+1],w.map[t*3+2]]);
  const fl=P3Mesh.orient(w.P,F,{normals:nrm}); if(!fl.length) return 0;
  const by=new Map(); fl.forEach(t=>{const mi=ref[t*2];if(!by.has(mi))by.set(mi,[]);by.get(mi).push(ref[t*2+1]);});
  by.forEach((ts,mi)=>{
    const g=ms[mi].geometry;
    if(g.index){const a=g.index.array;ts.forEach(t=>{const s=a[t*3+1];a[t*3+1]=a[t*3+2];a[t*3+2]=s;});g.index.needsUpdate=true;g.computeVertexNormals();return;}
    /* corners of their own (rock pitch, cut surfaces): corners 2 and 3 swapped in every attribute, the normals turned */
    Object.keys(g.attributes).forEach(n=>{const at=g.attributes[n],s=at.itemSize,a=at.array;ts.forEach(t=>{for(let c=0;c<s;c++){const i1=(t*3+1)*s+c,i2=(t*3+2)*s+c,x=a[i1];a[i1]=a[i2];a[i2]=x;}if(n==='normal')for(let c=0;c<9;c++)a[t*9+c]=-a[t*9+c];});at.needsUpdate=true;});
  });
  return fl.length;
}
function init3D(){
  const host=$('#view3d');
  try{
    if(!window.THREE) throw new Error('no three');
    const r=new THREE.WebGLRenderer({antialias:true});
    r.setPixelRatio(Math.min(window.devicePixelRatio||1,2)); r.outputEncoding=THREE.sRGBEncoding;
    host.append(r.domElement);
    T3.r=r; T3.scene=new THREE.Scene(); T3.scene.background=new THREE.Color(0xf0f0f0);
    T3.cam=new THREE.PerspectiveCamera(32,1,1,6000);
    T3.scene.add(new THREE.HemisphereLight(0xffffff,0x9aa0a8,0.78));
    T3.sun=new THREE.DirectionalLight(0xffffff,0.62); T3.scene.add(T3.sun);
    T3.group=new THREE.Group(); T3.scene.add(T3.group);
    T3.tgt=new THREE.Vector3(); T3.pan=new THREE.Vector3(); T3.ray=new THREE.Raycaster(); T3.ok=true;
  }catch(err){
    host.append(h('div',{class:'nogl',text:'The 3D view is not available on this device. Use the 2D view.'}));
    return;
  }
  const el=T3.r.domElement, ptrs=new Map(); let down=null, pinch=0, lastMid=null;
  /* the add-on: the graphics card can drop the 3D view (the PC slept, the driver restarted, a remote desktop switched).
     Say so while it is gone; three.js uploads the model and the granite pictures again when it comes back. */
  const lost=h('div',{class:'nogl gone',text:'The 3D view stopped. It comes back by itself in a moment; if it does not, use the 2D view or close and open the Shape Builder.'});
  host.append(lost);
  el.addEventListener('webglcontextlost',ev=>{ev.preventDefault();T3.ok=false;lost.classList.remove('gone');refresh();});
  el.addEventListener('webglcontextrestored',()=>{T3.ok=true;lost.classList.add('gone');refresh();});
  const ndc=ev=>{const b=el.getBoundingClientRect();return new THREE.Vector2((ev.clientX-b.left)/b.width*2-1,-((ev.clientY-b.top)/b.height*2-1));};
  const hitOf=ev=>{T3.ray.setFromCamera(ndc(ev),T3.cam);return T3.ray.intersectObjects(T3.meshes,false)[0]||null;};
  const pick=ev=>{
    const hit=hitOf(ev);
    /* review, owner 2026-12-08: clicking a hole's wall picks the face it goes through, not a face key the panel does not know */
    return hit?faceKey3(hit.object.userData.key):null;
  };
  /* Move3D (owner, 2026-12-14; docs\Move3D-Plan.md): each mouse button has its own job. Left: turn the view (a click picks a
     face, as before). Wheel: pan the view in every direction, like CorelDRAW; a double click of the wheel centres the stone
     again. Right: move a piece and everything that sits on it (moveHooks, sb-app.js: Set or Free mode). Only the button that
     started a drag counts. The browser's own wheel autoscroll and right-click menu never show over the view. Escape puts a
     piece being moved back where it was. */
  const tip=h('div',{class:'mv3tip gone','aria-hidden':'true'}); host.append(tip);
  let tipT=0;
  const tipAt=(ev,text,ms)=>{clearTimeout(tipT);if(!text){tip.classList.add('gone');return;}const b=host.getBoundingClientRect();tip.textContent=text;tip.style.left=Math.round(ev.clientX-b.left+14)+'px';tip.style.top=Math.round(ev.clientY-b.top+14)+'px';tip.classList.remove('gone');if(ms)tipT=setTimeout(()=>tip.classList.add('gone'),ms);};
  const pieceOfObj=o=>{while(o&&!(o.userData&&o.userData.piece))o=o.parent;return o?o.userData.piece:null;};
  const onPlane=(ev,pl)=>{T3.ray.setFromCamera(ndc(ev),T3.cam);const p=new THREE.Vector3();if(!T3.ray.ray.intersectPlane(pl,p))return null;return p.distanceTo(T3.cam.position)>T3.cam.far?null:p;};
  const panBy=(dx,dy)=>{
    const hh=el.clientHeight||1, R=T3.cam.position.distanceTo(aim3D()), s=2*R*Math.tan(THREE.MathUtils.degToRad(T3.cam.fov/2))/hh, m=T3.cam.matrixWorld.elements;
    T3.pan.addScaledVector(new THREE.Vector3(m[0],m[1],m[2]),-dx*s).addScaledVector(new THREE.Vector3(m[4],m[5],m[6]),dy*s); render3D();
  };
  const moveStart=ev=>{
    const hit=hitOf(ev), id=hit&&pieceOfObj(hit.object); if(!id||!moveHooks) return null;
    const ok=moveHooks.can(id); if(ok!==true){if(ok)tipAt(ev,ok,2500);return null;}
    const from=moveHooks.start(id); if(!from) return null;
    T3.drag='move'; el.style.cursor='grabbing';
    return {grab:new THREE.Vector3(hit.point.x-from.x,hit.point.y-from.y,hit.point.z-from.z),at:{x:from.x,y:from.y,z:from.z}};
  };
  const moveOn=(ev,mv)=>{
    let want=null;
    if(ev.shiftKey&&moveHooks.free&&moveHooks.free()){
      // Free mode with Shift: up and down only, on the upright plane through the grab point that faces the camera
      const n=new THREE.Vector3(); T3.cam.getWorldDirection(n); n.y=0; if(n.lengthSq()<1e-9)n.set(0,0,1); n.normalize();
      const p=onPlane(ev,new THREE.Plane().setFromNormalAndCoplanarPoint(n,new THREE.Vector3(mv.at.x+mv.grab.x,mv.at.y+mv.grab.y,mv.at.z+mv.grab.z)));
      if(p) want={x:mv.at.x,y:p.y-mv.grab.y,z:mv.at.z};
    } else {
      // on the level plane through the grab point, so the piece stays under the mouse
      const p=onPlane(ev,new THREE.Plane(new THREE.Vector3(0,1,0),-(mv.at.y+mv.grab.y)));
      if(p) want={x:p.x-mv.grab.x,y:mv.at.y,z:p.z-mv.grab.z};
    }
    if(!want) return;
    const r=moveHooks.drag(want,!!ev.shiftKey); if(r){mv.at={x:r.x,y:r.y,z:r.z};tipAt(ev,r.label||'');}
    render3D();
  };
  const moveEnd=(drop)=>{T3.drag=null;tipAt(null,'');el.style.cursor='grab';if(moveHooks){if(drop)moveHooks.drop();else moveHooks.cancel();}};
  /* Move3D step 3 (owner, 2026-12-14): a left press on the stretch arrow (arrow3D) drags the face out or in along its line;
     stretchHooks (sb-app.js) snap it to 2 in steps and rebuild the stone. Escape puts it back. */
  const arrowHit=ev=>{if(!T3.arrow||!T3.arrow.visible||!stretchHooks)return false;T3.ray.setFromCamera(ndc(ev),T3.cam);return T3.ray.intersectObject(T3.arrow,true).length>0;};
  // inches along the arrow's line to the point nearest the mouse's ray (null when looking straight down the line)
  const alongArrow=(ev,st)=>{T3.ray.setFromCamera(ndc(ev),T3.cam);const r=T3.ray.ray,w=r.origin.clone().sub(st.o),a=r.direction.dot(r.direction),b=r.direction.dot(st.d),c=st.d.dot(st.d),d=r.direction.dot(w),e=st.d.dot(w),den=a*c-b*b;return Math.abs(den)<1e-6?null:(a*e-b*d)/den;};
  const stretchStart=ev=>{
    const key=T3.arrowKey; if(!key||!T3.arrowAt||!stretchHooks.start(key)) return null;
    const st={o:T3.arrowAt.clone(),d:new THREE.Vector3(T3.arrowDir[0],T3.arrowDir[1],T3.arrowDir[2]).normalize()}; st.t0=alongArrow(ev,st);
    if(st.t0==null){stretchHooks.cancel();return null;}
    T3.drag='stretch'; return st;
  };
  const stretchOn=(ev,st)=>{const t=alongArrow(ev,st);if(t==null)return;const w=stretchHooks.drag(t-st.t0);if(w!=null)tipAt(ev,w);};
  const stretchEnd=(drop)=>{T3.drag=null;tipAt(null,'');arrowTint(false);el.style.cursor='grab';if(stretchHooks){if(drop)stretchHooks.drop();else stretchHooks.cancel();}};
  el.addEventListener('contextmenu',ev=>ev.preventDefault());
  el.addEventListener('auxclick',ev=>{if(ev.button===1)ev.preventDefault();});
  el.addEventListener('mousedown',ev=>{if(ev.button===1)ev.preventDefault();});
  el.addEventListener('pointerdown',ev=>{
    if(ev.button===1) ev.preventDefault();
    if(down&&ev.pointerType==='mouse') return;   // a second button pressed during a drag does nothing
    ptrs.set(ev.pointerId,{x:ev.clientX,y:ev.clientY});el.setPointerCapture(ev.pointerId);
    const btn=ev.pointerType==='mouse'?ev.button:0;
    down={x:ev.clientX,y:ev.clientY,moved:0,btn,mode:btn===1?'pan':btn===2?'none':'orbit'};
    if(btn===2){const mv=moveStart(ev);if(mv){down.mode='move';down.mv=mv;}}
    else if(btn===0&&arrowHit(ev)){const st=stretchStart(ev);if(st){down.mode='stretch';down.st=st;}}
    else if(btn===1) el.style.cursor='move';
    if(ptrs.size===2){const a=[...ptrs.values()];pinch=Math.hypot(a[0].x-a[1].x,a[0].y-a[1].y);}});
  el.addEventListener('pointermove',ev=>{
    if(ptrs.has(ev.pointerId)){
      const prev=ptrs.get(ev.pointerId), dx=ev.clientX-prev.x, dy=ev.clientY-prev.y; ptrs.set(ev.pointerId,{x:ev.clientX,y:ev.clientY});
      if(ptrs.size===2){const a=[...ptrs.values()],dd=Math.hypot(a[0].x-a[1].x,a[0].y-a[1].y);if(pinch){T3.zoom=Math.min(3,Math.max(0.35,T3.zoom*pinch/dd));}pinch=dd;if(down)down.moved=99;render3D();return;}
      if(!down) return;
      down.moved+=Math.abs(dx)+Math.abs(dy);
      if(down.mode==='orbit'){T3.theta-=dx*0.008;T3.phi=Math.min(Math.PI-0.12,Math.max(0.12,T3.phi-dy*0.008));render3D();}
      else if(down.mode==='pan') panBy(dx,dy);
      else if(down.mode==='move'&&T3.drag==='move') moveOn(ev,down.mv);
      else if(down.mode==='stretch'&&T3.drag==='stretch') stretchOn(ev,down.st);
    } else {
      // the stretch arrow first: it lightens and the cursor says which way it goes
      const onA=arrowHit(ev); if(onA!==!!T3.arrowHot){arrowTint(onA);render3D();}
      if(onA){el.style.cursor=T3.arrowDir&&T3.arrowDir[1]?'ns-resize':'ew-resize';return;}
      const k=pick(ev); if(k!==T3.hover){T3.hover=k;T3.meshes.forEach(setMat);render3D();} el.style.cursor=k?'pointer':'grab';
    }
  });
  /* leaving the view clears the hover tint */
  el.addEventListener('pointerleave',()=>{if(T3.hover&&!down){T3.hover=null;T3.meshes.forEach(setMat);el.style.cursor='grab';render3D();}});
  const up=ev=>{
    const was=down;ptrs.delete(ev.pointerId);if(ptrs.size<2)pinch=0;if(ptrs.size===0)down=null;
    if(!was) return;
    if(was.mode==='move'){if(T3.drag==='move')moveEnd(ev.type==='pointerup');return;}
    if(was.mode==='stretch'){if(T3.drag==='stretch')stretchEnd(ev.type==='pointerup');return;}
    if(was.mode==='pan'){
      el.style.cursor='grab';
      if(was.moved<6&&ev.type==='pointerup'){
        // a double click of the wheel: the stone in the middle of the view again
        const t=Date.now();
        if(lastMid&&t-lastMid.t<350&&Math.hypot(ev.clientX-lastMid.x,ev.clientY-lastMid.y)<6){lastMid=null;recentre3D();}
        else lastMid={t,x:ev.clientX,y:ev.clientY};
      }
      return;
    }
    if(was.mode==='orbit'&&was.moved<6&&ev.type==='pointerup'){select(pick(ev));}
  };
  el.addEventListener('pointerup',up); el.addEventListener('pointercancel',up);
  document.addEventListener('keydown',ev=>{if(ev.key!=='Escape')return;if(T3.drag==='move'){ev.preventDefault();down=null;ptrs.clear();moveEnd(false);}else if(T3.drag==='stretch'){ev.preventDefault();down=null;ptrs.clear();stretchEnd(false);}});
  el.addEventListener('wheel',ev=>{ev.preventDefault();T3.zoom=Math.min(3,Math.max(0.35,T3.zoom*Math.exp(ev.deltaY*0.0012)));render3D();},{passive:false});
  new ResizeObserver(()=>render3D()).observe(host);
}
/* Move3D step 3 (owner, 2026-12-14): the stretch arrow. arrow3D(key, dir) stands it on the middle of that face of the piece
   being worked on (the face's meshes, at their outside along dir), pointing out; arrow3D(null) hides it. Navy, drawn over
   the stone (no depth test), its length from the view's size; it is not in T3.meshes (never picked as a face). A wider
   see-through sleeve round it makes it easy to grab. */
function arrowMake(){
  const g=new THREE.Group(), mat=new THREE.MeshBasicMaterial({color:0x1f3a5a,depthTest:false,transparent:true,opacity:0.95});
  const shaft=new THREE.Mesh(new THREE.CylinderGeometry(0.045,0.045,0.74,12),mat); shaft.position.y=0.37;
  const head=new THREE.Mesh(new THREE.ConeGeometry(0.13,0.26,18),mat); head.position.y=0.87;
  const grab=new THREE.Mesh(new THREE.CylinderGeometry(0.18,0.18,1,8),new THREE.MeshBasicMaterial({transparent:true,opacity:0,depthWrite:false,depthTest:false})); grab.position.y=0.5;
  [shaft,head,grab].forEach(m=>{m.renderOrder=999;m.userData={arrow:true};g.add(m);});
  g.userData={arrow:true,mat}; g.name='Stretch arrow'; g.visible=false; return g;
}
function arrowTint(on){T3.arrowHot=!!on;if(T3.arrow)T3.arrow.userData.mat.color.setHex(on?0x4a7bb0:0x1f3a5a);}
function arrow3D(key,dir){
  if(!T3.ok||!T3.scene||!T3.group) return;
  if(!T3.arrow){T3.arrow=arrowMake();T3.scene.add(T3.arrow);}
  const A=T3.arrow; A.visible=false; T3.arrowKey=null;
  if(key&&dir){
    T3.group.updateMatrixWorld(true);
    const box=new THREE.Box3(), fk=faceKey3(key); T3.meshes.forEach(m=>{if(faceKey3(m.userData.key)===fk)box.expandByObject(m);});
    if(!box.isEmpty()){
      const p=box.getCenter(new THREE.Vector3()), ax=['x','y','z'];
      ax.forEach((a,i)=>{if(dir[i]>0)p[a]=box.max[a];else if(dir[i]<0)p[a]=box.min[a];});
      A.position.copy(p); A.scale.setScalar(Math.min(18,Math.max(4,(T3.fit||60)*0.08)));
      A.quaternion.setFromUnitVectors(new THREE.Vector3(0,1,0),new THREE.Vector3(dir[0],dir[1],dir[2]).normalize());
      A.visible=true; T3.arrowKey=key; T3.arrowDir=dir.slice(); T3.arrowAt=p.clone();
    }
  }
  arrowTint(T3.arrowHot&&A.visible); render3D();
}
/* Move3D: where the camera looks, the stone's centre plus the wheel-drag pan */
function aim3D(){return T3.pan?T3.tgt.clone().add(T3.pan):T3.tgt.clone();}
/* the camera takes in every piece (the stone's box); a double click of the wheel also drops the pan */
function fitView(n){
  T3.group.updateMatrixWorld(true);
  const box=new THREE.Box3().setFromObject(T3.group), size=new THREE.Vector3(); box.getSize(size); box.getCenter(T3.tgt);
  T3.fit=Math.max(12,size.length()*0.5/Math.sin(THREE.MathUtils.degToRad(16))*1.08);
  T3.fitR=size.length()*0.5; if(n!=null) T3.fitN=n; T3.refit=false;
}
function recentre3D(){if(!T3.ok)return;if(T3.pan)T3.pan.set(0,0,0);fitView();render3D();}
function render3D(){
  if(!T3.ok||LIVE.VIEW!=='3d'||ED.open&&false) return;
  const host=$('#view3d'), w=host.clientWidth, hh=host.clientHeight; if(!w||!hh) return;
  const cv=T3.r.domElement;
  if(cv.width!==Math.floor(w*T3.r.getPixelRatio())||cv.height!==Math.floor(hh*T3.r.getPixelRatio())) T3.r.setSize(w,hh,false);
  T3.cam.aspect=w/hh;
  const R=T3.fit*T3.zoom*(w/hh<1?1/Math.max(0.55,w/hh):1), sp=Math.sin(T3.phi);
  const A=aim3D();
  T3.cam.position.set(A.x+R*sp*Math.sin(T3.theta),A.y+R*Math.cos(T3.phi),A.z+R*sp*Math.cos(T3.theta));
  T3.cam.near=Math.max(0.5,R/200); T3.cam.far=R*10; T3.cam.lookAt(A); T3.cam.updateProjectionMatrix();
  T3.sun.position.copy(T3.cam.position).add(new THREE.Vector3(R*0.3,R*0.6,0));
  T3.r.render(T3.scene,T3.cam);
}
/* rebuild3D(e, parts) builds one piece, as before. Assemblies (round 14, owner, 2026-12-08): rebuild3D([{e, parts, off, pre}])
   builds every piece of the stone, each in a group of its own moved to off (x, y, z in inches: where sb-place.js puts it), so
   the 3D Proof's copy of T3.group has the typed places baked in. pre: '' for the piece being worked on (its keys are as
   before, so picking and finishes work as they always have); for the others their uid, and their surfaces' keys read
   '<uid>|<key>' (picking one makes that piece the one being worked on, sb-app.js select). T3.pg is the group of the piece
   being worked on: its additions are cut there (marks3D). */
function rebuild3DMesh(e,parts,name){
  if(!T3.ok) return;
  const list=Array.isArray(e)?e:[{e,parts,off:[0,0,0],pre:'',name}];
  const drop=o=>{while(o.children.length){const c=o.children.pop();drop(c);if(c.geometry)c.geometry.dispose();if(c.material)c.material.dispose();}};
  drop(T3.group);
  T3.meshes=[]; T3.libUsed=new Set(); T3.pg=null;
  list.forEach(item=>{
  const e=item.e, parts=item.parts, off=item.off||[0,0,0], pre=item.pre||'', G=new THREE.Group();
  G.position.set(+off[0]||0,+off[1]||0,+off[2]||0); G.userData={piece:pre||'active',name:item.name||null}; T3.group.add(G); if(!pre) T3.pg=G;
  let map=tex(e.granite), gid=e.granite, stone=null, onBase=false;
  const addMesh=(key,geo,look,pickable)=>{
    const lib=libFace(gid,libFin(e,key,look),geo,onBase);
    const mesh=new THREE.Mesh(geo,new THREE.MeshStandardMaterial({map:lib?(lib.map||null):map,side:THREE.DoubleSide,metalness:0,polygonOffset:true,polygonOffsetFactor:1,polygonOffsetUnits:1}));
    mesh.userData={key:pre?pre+'|'+key:key,look,lib:!!lib,gray:lib&&lib.gray!=null?lib.gray:null}; if(stone)mesh.userData.stone=stone; setMat(mesh); G.add(mesh); if(pickable!==false) T3.meshes.push(mesh);
    if(!geo.userData.rock&&!geo.userData.nolines){const ln=new THREE.LineSegments(new THREE.EdgesGeometry(geo,35),new THREE.LineBasicMaterial({color:0x4c5257,transparent:true,opacity:0.45}));ln.userData={};G.add(ln);mesh.userData.line=ln;}
  };
  parts.forEach((pt,pi)=>{
    const d=pt.dims, L=d.length, W=d.width, px=pt.pos[0], py=pt.pos[1], pz=pt.pos[2];
    gid=gOf(e,pt.id); map=tex(gid); onBase=!!(baseOf&&baseOf(e,pt,pre));
    /* owner, 2026-12-10 (review): each part of a model is a stone of its own (a door, a wall, a bench leg are separate pieces of
       granite), so Export 3D makes each one closed on its own instead of welding parts that meet edge to edge */
    stone=pt.tid?pt.id:null;
    if(pt.kind==='upright'){
      const wg=pt.front.wings, fr=wg&&wg.faces!=='back', bkR=wg&&wg.faces!=='front', F=p=>[p.x-L/2+px,p.y+py,W/2+pz], B=p=>[p.x-L/2+px,p.y+py,-W/2+pz];
      /* the same points are used for the front and the back edge of each side, so the side between them is one clean surface */
      let rF,rB;
      if(wg){const flat=()=>insetRing(ringWidths(pt.front.pieces,pc=>capEdge(e,pt,'front',pc.tag),false).map(r=>Object.assign(r,{w:0})));rF=flat();rB=flat();}
      else{const pass1=capRing(e,pt,'front',pt.front.pieces,0.4*W);rB=capRing(e,pt,'back',pass1.map(r=>({tag:r.tag,p:r.p})),0.4*W);rF=capRing(e,pt,'front',rB.map(r=>({tag:r.tag,p:r.p})),0.4*W);}
      const pF=(q,dp)=>[q.x-L/2+px,q.y+py,W/2-dp+pz], pB=(q,dp)=>[q.x-L/2+px,q.y+py,-W/2+dp+pz];
      /* a border's band (Shell Rock) on the front, and on the back when it is on both; the face inside it is the panel */
      const bF=wg?new Map():bandRuns(rF,'front',F,[0,0,1],pF,pi*11+3,addMesh,pt.holes), bB=wg?new Map():bandRuns(rB,'back',B,[0,0,-1],pB,pi*11+4,addMesh,pt.holes);
      if(wg&&fr){addMesh(pt.id+'.front',faceGeo(lookForKey(e,pt.id+'.front'),wg.main,pt.holes,F,[0,0,1],pi*11+1),lookForKey(e,pt.id+'.front'));wg.polys.forEach((w,wi)=>addMesh(pt.id+'.'+w.key,faceGeo(lookForKey(e,pt.id+'.'+w.key),w.poly,[],p=>[p.x-L/2+px,p.y+py,W/2-w.rd+pz],[0,0,1],pi*11+5+wi),lookForKey(e,pt.id+'.'+w.key)));}
      else addMesh(pt.id+'.front',wg?faceGeo(lookForKey(e,pt.id+'.front'),pt.front.poly,pt.holes,F,[0,0,1],pi*11+1):bandPanel(lookForKey(e,pt.id+'.front'),rF,bF,pt.holes,F,[0,0,1],pi*11+1),lookForKey(e,pt.id+'.front'));
      if(wg&&bkR){addMesh(pt.id+'.back',faceGeo(lookForKey(e,pt.id+'.back'),wg.main,pt.holes,B,[0,0,-1],pi*11+2),lookForKey(e,pt.id+'.back'));wg.polys.forEach((w,wi)=>addMesh(pt.id+'.back',faceGeo(lookForKey(e,pt.id+'.back'),w.poly,[],p=>[p.x-L/2+px,p.y+py,-W/2+w.rd+pz],[0,0,-1],pi*11+7+wi),lookForKey(e,pt.id+'.back')));}
      else addMesh(pt.id+'.back',wg?faceGeo(lookForKey(e,pt.id+'.back'),pt.front.poly,pt.holes,B,[0,0,-1],pi*11+2):bandPanel(lookForKey(e,pt.id+'.back'),rB,bB,pt.holes,B,[0,0,-1],pi*11+2),lookForKey(e,pt.id+'.back'));
      const across=(p,t)=>[p.x-L/2+px,p.y+py,W/2-t*W+pz], outv=n=>[n.x,n.y,0];
      if(!wg){
        const cF=rF, cB=rB, np=cF.length;
        /* a plain side beside a band is trimmed to nothing on the face (the band has no depth): no surface with no size */
        /* nor has a plain side where the band has taken the top of it (bandEnds: sw) */
        const thin=r=>!r.ed&&r.D.every(v=>v<1e-6)&&(r.sw||Math.abs(joinPts(r.p,r.inner.slice().reverse()).reduce((t,q,k,a)=>{const z=a[(k+1)%a.length];return t+q.x*z.y-z.x*q.y;},0))<1e-6);
        cF.forEach((r,i)=>{
          const key=pt.id+'.'+r.tag, look=lookForKey(e,key), rb=cB[i], nx=(i+1)%np, pv=(i-1+np)%np;
          /* a ridge or apex top sits on this piece of the top (its own length of the crown, when a notch cuts the top) */
          const crn=r.tag==='top'?SB.crownPart(pt.front.crown,r.p):null;
          /* under a crown a top with no edge of its own has no level corners: the crown covers them. What an edge on the
             side arris cuts away under the crown's corner is closed instead (crownUnder) */
          const cover=q=>!!(q.tag==='top'&&!q.ed&&SB.crownPart(pt.front.crown,q.p));
          if(r.has&&!bF.has(i)&&!thin(r)&&!cover(r)) edgeSurf(r,'front',pF,addMesh,key,look);
          if(rb.has&&!bB.has(i)&&!thin(rb)&&!cover(rb)) edgeSurf(rb,'back',pB,addMesh,key,look);
          if(np>1&&(r.has||cF[nx].has)&&!cover(r)&&!cover(cF[nx])){const g=cornerPatch(r,cF[nx],'front',pF), own=r.ed||cF[nx].ed;if(g)addMesh(own?own.key:key,g,own?own.look:look,false);}
          if(np>1&&(rb.has||cB[nx].has)&&!cover(rb)&&!cover(cB[nx])){const g=cornerPatch(rb,cB[nx],'back',pB), own=rb.ed||cB[nx].ed;if(g)addMesh(own?own.key:key,g,own?own.look:look,false);}
          if(crn&&np>1) [[r,cF,'front',pF],[rb,cB,'back',pB]].forEach(([q,rows,cap,place])=>{if(!cover(q))return;
            [[rows[pv],0],[rows[nx],q.p.length-1]].forEach(([nb,k])=>{const g=crownUnder(q,k,nb,cap,place);if(g)addMesh(nb.ed?nb.ed.key:pt.id+'.'+nb.tag,g,nb.ed?nb.ed.look:lookForKey(e,pt.id+'.'+nb.tag),false);});});
          if(crn) [[r,pF],[rb,pB]].forEach(([q,place])=>{if(!q.ed||cover(q))return;const g=crownStep(q,place);if(g)addMesh(q.ed.key,g,q.ed.look,false);});
          /* owner, 2026-12-10: under a band below the polish the crown starts that much in, as the band's surface does */
          if(crn) crownGeo(crn,W/2-r.own-sinkOf(r),-W/2+rb.own+sinkOf(rb),(x,hh,z)=>[x-L/2+px,crn.y0+hh+py,z+pz]).forEach(c=>addMesh(pt.id+'.'+c.tag,c.geo,look));
          else if(!r.S&&!rb.S) addMesh(key,wallGeo(r.p,across,outv,r.p.map((_,k)=>r.D[k]/W),r.p.map((_,k)=>1-rb.D[k]/W),look==='rock',i*7+3,W),look);
          /* owner, 2026-12-10: where a band below the polish lies, the side starts that far in (each stretch its own wall) */
          else wallRuns(r,rb).forEach((w,k)=>{const pl=r.p.slice(w.a,w.b+1), sf=w.f?sinkOf(r):0, sb=w.bk?sinkOf(rb):0;
            addMesh(key,wallGeo(pl,across,outv,pl.map((_,j)=>(sf+r.D[w.a+j])/W),pl.map((_,j)=>1-(sb+rb.D[w.a+j])/W),look==='rock',i*7+3+k*101,W),look);});
        });
      } else
      pt.front.pieces.forEach((pc,i)=>{
        const key=pt.id+'.'+pc.tag, look=lookForKey(e,key), rock=look==='rock', rd=pc.wing&&wg?wg.rd[pc.wing]/W:0, t0=fr?rd:0, t1=1-(bkR?rd:0);
        const ed=rF[i].ed, eb=rB[i].ed, np=pt.front.pieces.length, last=pc.p.length-1;
        /* a side with no edge of its own is still trimmed where its neighbours are cut */
        const nb=(r,cap)=>{if(wg)return 0;if(dist(r[i].inner[0],pc.p[0])<1e-6&&dist(r[i].inner[last],pc.p[last])<1e-6)return 0;return Math.max(edgeDepth(r[(i-1+np)%np].ed,cap,0.4*W),edgeDepth(r[(i+1)%np].ed,cap,0.4*W));};
        const dF=ed?edgeDepth(ed,'front',0.4*W):nb(rF,'front'), dB=eb?edgeDepth(eb,'back',0.4*W):nb(rB,'back'), m=dF/W, mb=dB/W;
        const mF=ed?rF[i].m:null, mB=eb?rB[i].m:null, TF=mF?pc.p.map((_,k)=>t0+m*mF[k]):t0+m, TB=mB?pc.p.map((_,k)=>t1-mb*mB[k]):t1-mb;
        if(dF>0) addMesh(ed?ed.key:key,wg?wallGeo(pc.p,across,outv,t0,TF,false,1,W):(ed?loftEdge(pc.p,rF[i].inner,ed,'front',dF,pF,mF):flatLoft(pc.p,rF[i].inner,dF,pF)),ed?ed.look:look);
        if(dB>0) addMesh(eb?eb.key:key,wg?wallGeo(pc.p,across,outv,TB,t1,false,1,W):(eb?loftEdge(pc.p,rB[i].inner,eb,'back',dB,pB,mB):flatLoft(pc.p,rB[i].inner,dB,pB)),eb?eb.look:look);
        /* a ridge or apex top over a stone with wings sits on the middle part, as deep as the stone */
        const crn=pc.tag==='top'&&!pc.wing?SB.crownPart(pt.front.crown,pc.p):null;
        if(crn) crownGeo(crn,W/2,-W/2,(x,hh,z)=>[x-L/2+px,crn.y0+hh+py,z+pz]).forEach(c=>addMesh(pt.id+'.'+c.tag,c.geo,look));
        else addMesh(key,wallGeo(pc.p,across,outv,TF,TB,rock,i*7+3,W),look);
      });
      if(wg) wg.steps.forEach((st,si)=>{const r=wg.rd[st.w]/W;if(r<=0)return;const lk=lookForKey(e,pt.id+'.'+st.side), rk=lk==='rock';if(fr)addMesh(pt.id+'.'+st.side,wallGeo(st.p,across,outv,0,r,rk,pi*31+si*7+90,W),lk);if(bkR)addMesh(pt.id+'.'+st.side,wallGeo(st.p,across,outv,1-r,1,rk,pi*31+si*7+91,W),lk);});
      (pt.extras||[]).filter(x=>x.t.depth!=='through').forEach(x=>{
        const g=capGeo(x.poly,[],p=>[p.x-L/2+px,p.y+py,W/2+0.05+pz],[0,0,1]);
        const mesh=new THREE.Mesh(g,new THREE.MeshBasicMaterial({color:0x14171a,side:THREE.DoubleSide,transparent:true,opacity:x.t.depth==='recess'?0.45:0.16}));
        mesh.userData={}; G.add(mesh);
      });
      /* owner, 2026-12-08: a hole's walls are keyed '<part>.front~hole' (not the front): they run the stone's whole depth, and under
         the front's key they made its box that deep, so a design on a holed front never lined up (P3Map.keyInfo skips them) */
      (pt.holes||[]).forEach(hh=>{
        /* owner, 2026-12-10: where a hole lies in a band below the polish its wall starts that far in */
        const parts=wg?null:holeRuns(hh,[[bF,rF],[bB,rB]]);
        if(!parts) addMesh(pt.id+'.front~hole',wallGeo(hh.concat([hh[0]]),across,n=>[-n.x,-n.y,0],0,1,false,1,W),'sawn',false);
        else parts.forEach(w=>addMesh(pt.id+'.front~hole',wallGeo(w.p,across,n=>[-n.x,-n.y,0],w.f?(bF.sink||0)/W:0,1-(w.bk?(bB.sink||0)/W:0),false,1,W),'sawn',false));
      });
      (pt.flutes||[]).forEach(f=>{
        const back=f.face.endsWith('.back'), z=(back?-1:1)*(W/2+0.04)+pz, x0=f.x-f.w/2-L/2+px, x1=x0+f.w;
        const g=geoFrom([x0,f.y0+py,z,x1,f.y0+py,z,x1,f.y1+py,z,x0,f.y1+py,z],[0,0,1,0,1,1,0,1],back?[0,2,1,0,3,2]:[0,1,2,0,2,3]);
        const mesh=new THREE.Mesh(g,new THREE.MeshBasicMaterial({color:0x14171a,side:THREE.DoubleSide,transparent:true,opacity:0.8}));
        mesh.userData={}; G.add(mesh);
      });
    } else if(pt.lift){
      /* shaped-top slant or bevel: every surface is lofted along the top profile, one cross-section per point of the top.
         Edges that run the length are already cut into each cross-section; edges round the two ends are cut here. */
      const lf=pt.lift, X=x=>x-L/2+px, Z=z=>W/2-z+pz, K=k=>pt.id+'.'+k, lk=k=>lookForKey(e,K(k)), P3=(x,p)=>[X(x),p.y+py,Z(p.x)];
      const cache=new Map(), secAt=x=>{const k=Math.round(x*1000);if(!cache.has(k))cache.set(k,lf.section(lf.hAt(x)));return cache.get(k);};
      const strip=(A,B)=>{const pos=[],uv=[],idx=[];let sl=0;A.forEach((a,i)=>{if(i)sl+=Math.hypot(a[0]-A[i-1][0],a[1]-A[i-1][1]);pos.push(a[0],a[1],a[2],B[i][0],B[i][1],B[i][2]);uv.push(sl,0,sl,Math.hypot(a[1]-B[i][1],a[2]-B[i][2]));});
        for(let i=0;i<A.length-1;i++){const k=i*2;idx.push(k,k+2,k+1,k+1,k+2,k+3);}return geoFrom(pos,uv,idx);};
      const endL=secAt(0), endR=secAt(L), np=endL.pieces.length;
      /* the middle of the cross-section half way along: rock pitch faces along the length are pushed out away from it */
      const midP=[].concat(...secAt(L/2).pieces.map(s=>s.p)), ctr=P3(L/2,V(midP.reduce((s,q)=>s+q.x,0)/Math.max(1,midP.length),midP.reduce((s,q)=>s+q.y,0)/Math.max(1,midP.length)));
      const cL=capRing(e,pt,'left',endL.pieces,0.4*L,true), cR=capRing(e,pt,'right',endR.pieces,0.4*L,true), pL=(q,dp)=>[X(dp),q.y+py,Z(q.x)], pR=(q,dp)=>[X(L-dp),q.y+py,Z(q.x)];
      /* the top is at a different height a little way in from each end, so the outer line of an end edge is taken there */
      cL.forEach((r,k)=>{r.o=r.p.map((q,j)=>{const sc=secAt(r.D[j]).pieces[k];return sc&&sc.p[j]?sc.p[j]:q;});});
      cR.forEach((r,k)=>{r.o=r.p.map((q,j)=>{const sc=secAt(L-r.D[j]).pieces[k];return sc&&sc.p[j]?sc.p[j]:q;});});
      addMesh(K('left'),faceGeo(lk('left'),joinPts(...cL.map(x=>x.inner)),[],p=>[X(0),p.y+py,Z(p.x)],[-1,0,0],pi*11+3),lk('left'));
      addMesh(K('right'),faceGeo(lk('right'),joinPts(...cR.map(x=>x.inner)),[],p=>[X(L),p.y+py,Z(p.x)],[1,0,0],pi*11+4),lk('right'));
      endL.pieces.forEach((pc,k)=>{
        const key=K(pc.tag), look=lookForKey(e,key), rl=cL[k], rr=cR[k], nx=(k+1)%np, m=pc.p.length;
        const lo=Math.max(...rl.D), hi=L-Math.max(...rr.D), mids=lf.top.map(q=>q.x).filter(x=>x>lo+1e-6&&x<hi-1e-6), ok=x=>{const sc=secAt(x).pieces[k];return sc&&sc.tag===pc.tag&&sc.p.length===m;};
        if(![0,L].concat(mids).every(ok)) return;
        /* one surface per face: a row of points at each station along the length */
        const rows=[rl.o.map((q,j)=>P3(rl.D[j],q))].concat(mids.map(x=>secAt(x).pieces[k].p.map(q=>P3(x,q))),[rr.o.map((q,j)=>P3(L-rr.D[j],q))]);
        addMesh(key,look==='rock'&&!pc.tag.startsWith('e_')?rockGrid(rows,pi*31+k*7+3,ctr):gridGeo(rows),look);
        if(rl.has) edgeSurf(rl,'left',pL,addMesh,key,look);
        if(rr.has) edgeSurf(rr,'right',pR,addMesh,key,look);
        if(rl.has||cL[nx].has){const g=cornerPatch(rl,cL[nx],'left',pL), own=rl.ed||cL[nx].ed;if(g)addMesh(own?own.key:key,g,own?own.look:look,false);}
        if(rr.has||cR[nx].has){const g=cornerPatch(rr,cR[nx],'right',pR), own=rr.ed||cR[nx].ed;if(g)addMesh(own?own.key:key,g,own?own.look:look,false);}
      });
    } else {
      const X0=-L/2+px, X1=L/2+px, Zp=p=>W/2-p.x+pz, pL=(q,dp)=>[X0+dp,q.y+py,Zp(q)], pR=(q,dp)=>[X1-dp,q.y+py,Zp(q)];
      const pass1=capRing(e,pt,'left',pt.prof.pieces,0.4*L), cR=capRing(e,pt,'right',pass1.map(r=>({tag:r.tag,p:r.p})),0.4*L), cL=capRing(e,pt,'left',cR.map(r=>({tag:r.tag,p:r.p})),0.4*L), np=cL.length;
      addMesh(pt.id+'.left',faceGeo(lookForKey(e,pt.id+'.left'),joinPts(...cL.map(x=>x.inner)),[],p=>[X0,p.y+py,Zp(p)],[-1,0,0],pi*11+3),lookForKey(e,pt.id+'.left'));
      addMesh(pt.id+'.right',faceGeo(lookForKey(e,pt.id+'.right'),joinPts(...cR.map(x=>x.inner)),[],p=>[X1,p.y+py,Zp(p)],[1,0,0],pi*11+4),lookForKey(e,pt.id+'.right'));
      const across=(p,t)=>[X0+t*L,p.y+py,Zp(p)], outv=n=>[0,n.y,-n.x];
      cL.forEach((r,i)=>{
        const key=pt.id+'.'+r.tag, look=lookForKey(e,key), isEdge=r.tag.startsWith('e_'), rr=cR[i], nx=(i+1)%np;
        if(r.has) edgeSurf(r,'left',pL,addMesh,key,look);
        if(rr.has) edgeSurf(rr,'right',pR,addMesh,key,look);
        if(np>1&&(r.has||cL[nx].has)){const g=cornerPatch(r,cL[nx],'left',pL), own=r.ed||cL[nx].ed;if(g)addMesh(own?own.key:key,g,own?own.look:look,false);}
        if(np>1&&(rr.has||cR[nx].has)){const g=cornerPatch(rr,cR[nx],'right',pR), own=rr.ed||cR[nx].ed;if(g)addMesh(own?own.key:key,g,own?own.look:look,false);}
        addMesh(key,wallGeo(r.p,across,outv,r.p.map((_,k)=>r.D[k]/L),r.p.map((_,k)=>1-rr.D[k]/L),look==='rock'&&!isEdge,pi*31+i*7+3,L),look);
      });
    }
  });
  /* owner, 2026-12-14: the base strip at one scale along each part's sides (stripPart) */
  parts.forEach(pt=>stripPart(G,(pre?pre+'|':'')+pt.id+'.'));
  /* owner, 2026-12-09: every face of the piece points out of it (the 3D Proof and Export 3D read these meshes) */
  try{orientPiece(G);}catch(err){console.warn('Shape Builder 3D: the faces were not turned out',err);}
  /* Move3D step 2 (owner, 2026-12-14): the spot joint (setting pads) that fills the gap under a piece set on the highest
     point of a rock pitch face (sb-place.js placeAll: item.joints, each pad {x, y, z, w, d, t} from the piece's place).
     Setting compound grey; no key: not picked, no finish, no face page, no carving; a stone of its own in Export 3D. */
  (item.joints||[]).forEach(j=>(j.pads||[]).forEach(pd=>{
    if(!(pd.w>0&&pd.t>0&&pd.d>0)) return;
    const g=new THREE.BoxGeometry(pd.w,pd.t,pd.d); g.translate(+pd.x||0,(+pd.y||0)+pd.t/2,+pd.z||0);
    const m=new THREE.Mesh(g,new THREE.MeshStandardMaterial({color:0xc9c4b8,metalness:0,roughness:0.95}));
    m.userData={joint:true,stone:'spot-joint'}; m.name='Spot joint'; G.add(m);
  }));
  });
  if(!T3.pg) T3.pg=T3.group.children[0]||null;
  /* the camera takes in every piece. Move3D: only when the number of pieces changed, the builder asks (a new stone or item
     type), or the stone no longer fits the view or became much smaller; never while a piece is being moved, so the view does
     not jump at each move */
  T3.group.updateMatrixWorld(true);
  if(!T3.drag){
    const box=new THREE.Box3().setFromObject(T3.group), sph=box.isEmpty()?null:box.getBoundingSphere(new THREE.Sphere()), r0=T3.fitR||0;
    if(T3.refit||list.length!==T3.fitN||!r0||!sph||sph.radius<r0*0.6||sph.center.distanceTo(T3.tgt)+sph.radius>r0*1.15) fitView(list.length);
  }
  render3D();
}
/* ---------- exact 3D (OpenCascade, branch opencascade, owner 2026-12-09: "you can start rebuilding the 3D model") ----------
   rebuild3D always builds the standard mesh first (rebuild3DMesh, unchanged), so the view is there at once. With the setting
   "Exact 3D (OpenCascade)" on (OccClient, proof3d/occ-load.js), each part is then sent to the OpenCascade worker as a plain
   spec (OccSpec.partSpec); when its exact solid comes back it is kept by the spec's signature and the builder refreshes,
   and the next rebuild swaps the part's meshes for the exact ones at once (same group, keys, looks and pickable list, so
   picking, finishes, the face designs, the carving and Export 3D work as before). Rock pitch faces keep the builder's own
   chipped surface. A part the worker cannot build exactly (slant tops, wings, diminishing edges, a refused solid, a face
   missing) keeps the standard mesh, and the reason is noted (T3.occNotes, shown under the view and by the 3D Proof). */
/* (review 2026-12-09) A part with a rock pitch face keeps the standard mesh as a whole (OccSpec.hasRock): the chipped
   surface bulges past the outline, so an exact face next to it left the stone open at the seam. A signature already being
   built is not sent again (T3.occFlight). Each request holds the 3D Proof once (__p3.pending) and lets go of only its own
   hold, after the rebuild that swaps its solids in has run (a frame after the refresh), or when it fails. */
/* owner, 2026-12-10: rock pitch is built exactly too (OccSpec rockOf): the solid has the nominal faces, and the worker chips
   the exact face itself on its own edges (occ/occ-rock.js), so the stone stays closed and the chips still show. */
T3.occNotes=[]; T3.occItems=[]; T3.occFlight=new Map(); T3.occWant=new Set();
/* owner, 2026-12-10: a border's band below the polish (bandEdge: sink; capRingOne: S). sinkOf: how far below the face the
   piece of the outline r is where the band has it. wallRuns: the stretches of a side (r on the front, rb on the back, the
   same points) where the front and the back are each lowered or not: [{a, b (its first and last point), f, bk}] */
const sinkOf=r=>r&&r.S?Math.max(0,...r.S):0;
function wallRuns(r,rb){
  const n=r.p.length-1, same=rb&&rb.p.length===r.p.length, cl=(S,i)=>!!S&&(S[i]>0||S[i+1]>0), out=[];
  for(let i=0;i<n;i++){const f=cl(r.S,i), bk=same&&cl(rb.S,i), l=out[out.length-1];if(l&&l.f===f&&l.bk===bk)l.b=i+1;else out.push({a:i,b:i+1,f,bk});}
  return out;
}
/* a hole's wall where a band below the polish lies over part of it: the hole's points with those where each band's contour
   crosses it, cut into stretches lowered on the front (f) and on the back (bk) or not -> [{p, f, bk}], or null when no
   band below the polish touches it (the wall is as before). caps: [[done, rows]] for the front and the back (bandRuns) */
function holeRuns(hh,caps){
  let lp=hh; const pan=caps.map(([d,rows])=>d&&d.sink>0?bandInner(rows,d):null);
  if(!pan.some(Boolean)) return null;
  caps.forEach(([d])=>{if(d&&d.sink>0&&d.cl)lp=cutInto(lp,true,d.cl);});
  const n=lp.length, cls=[];
  for(let k=0;k<n;k++){const m=lerp(lp[k],lp[(k+1)%n],0.5);cls.push((pan[0]&&!pip(m,pan[0])?1:0)+(pan[1]&&!pip(m,pan[1])?2:0));}
  if(cls.every(c=>!c)) return null;
  const s0=cls.findIndex((c,k)=>c!==cls[(k-1+n)%n]);
  if(s0<0) return [{p:lp.concat([lp[0]]),f:!!(cls[0]&1),bk:!!(cls[0]&2)}];
  const out=[];
  for(let j=0;j<n;j++){const k=(s0+j)%n, c=cls[k], l=out[out.length-1];
    if(l&&l.c===c) l.p.push(lp[(k+1)%n]); else out.push({c,p:[lp[k],lp[(k+1)%n]],f:!!(c&1),bk:!!(c&2)});}
  return out;
}
/* owner, 2026-12-10: the interior contour of a border's band (Shell Rock) on the front or back of an upright, from the same
   capRing and bandRuns the standard mesh draws it with, for the exact solid (OccSpec bandsOf) -> {runs:[{key,line}], panel} */
function bandLine(e,pt,cap){
  if(pt.kind!=='upright'||pt.front.wings) return null;
  const W=pt.dims.width, p1=capRing(e,pt,'front',pt.front.pieces,0.4*W), rB=capRing(e,pt,'back',p1.map(r=>({tag:r.tag,p:r.p})),0.4*W), rF=capRing(e,pt,'front',rB.map(r=>({tag:r.tag,p:r.p})),0.4*W), rows=cap==='back'?rB:rF;
  const done=bandRuns(rows,cap,null,null,null,0,null,pt.holes);
  return done.lines?{runs:done.lines,panel:bandInner(rows,new Map())}:null;
}
const occHold=()=>{const P=window.__p3;let held=!!P;if(P)P.pending=(P.pending|0)+1;
  return ()=>{if(!held)return;held=false;const Q=window.__p3;if(Q)Q.pending=Math.max(0,(Q.pending|0)-1);};};
// the refresh's own frame was asked for first, so this one runs after the rebuild it does
const afterFrame=f=>{if(typeof requestAnimationFrame==='function')requestAnimationFrame(()=>f());else setTimeout(f,16);};
function occNoteShow(){
  const el=typeof document!=='undefined'&&document.getElementById?document.getElementById('occNote'):null; if(!el) return;
  const t=T3.occNotes.length?'Exact 3D: '+T3.occNotes.join(' '):''; if(t&&t!==T3.occNoteLogged){T3.occNoteLogged=t; try{console.info(t);}catch(e){}} el.textContent=''; el.classList.add('gone');
}
function occMesh(G,e,pt,pre,key,geo,look){
  const gid=gOf(e,pt.id), lib=libFace(gid,libFin(e,key,look),geo,!!(baseOf&&baseOf(e,pt,pre)));
  const mesh=new THREE.Mesh(geo,new THREE.MeshStandardMaterial({map:lib?(lib.map||null):tex(gid),side:THREE.DoubleSide,metalness:0,polygonOffset:true,polygonOffsetFactor:1,polygonOffsetUnits:1}));
  mesh.userData={key:pre?pre+'|'+key:key,look,lib:!!lib,gray:lib&&lib.gray!=null?lib.gray:null,occ:true}; if(pt.tid)mesh.userData.stone=pt.id; setMat(mesh); G.add(mesh); T3.meshes.push(mesh);
  if(geo.userData.rock) return;   // chipped rock pitch: no lines, as the standard mesh's
  const ln=new THREE.LineSegments(new THREE.EdgesGeometry(geo,35),new THREE.LineBasicMaterial({color:0x4c5257,transparent:true,opacity:0.45}));ln.userData={};G.add(ln);mesh.userData.line=ln;
}
/* the part's standard meshes swapped for the exact ones -> '' or why not. The finish of each face is the one of now (spec:
   this rebuild's spec; the solid is kept by its shape only, so a finish change does not build it again) */
function occSwap(G,item,pt,res,spec){
  const pre=item.pre||'', P=pre?pre+'|':'', pref=P+pt.id+'.', mine=o=>o.isMesh&&o.userData&&o.userData.key&&String(o.userData.key).startsWith(pref);
  const old=G.children.filter(mine);
  const got=new Set(res.meshes.map(m=>P+m.key)), miss=[...new Set(old.map(o=>o.userData.key))].filter(k=>!got.has(k));
  if(miss.length) return 'the face '+miss[0].replace(/^[^|]*|/,'')+' did not come out';
  const looks=(spec&&spec.looks)||{}, lookOfKey=k=>Object.prototype.hasOwnProperty.call(looks,k)&&looks[k]?looks[k]:(lookForKey(item.e,k)||null);
  old.forEach(o=>{G.remove(o);if(o.userData.line){G.remove(o.userData.line);o.userData.line.geometry.dispose();o.userData.line.material.dispose();}o.geometry.dispose();o.material.dispose();});
  const gone=new Set(old); T3.meshes=T3.meshes.filter(m=>!gone.has(m));
  res.meshes.forEach(m=>{occMesh(G,item.e,pt,pre,m.key,OccThree.geometry(THREE,m),lookOfKey(m.key)||m.look);});
  stripPart(G,pref);
  return '';
}
function occBuild(list){
  const O=window.OccClient, S=window.OccSpec; T3.occNotes=[]; T3.occItems=[]; T3.occWant=new Set();
  if(!O||!S||!window.OccThree||!T3.ok) return;
  if(!O.enabled()){if(O.note)T3.occNotes.push('off ('+O.note+'); shown with the standard mesh.');occNoteShow();return;}
  /* owner, 2026-12-10: crownSide, the side line of a ridge or apex top, so the exact top is the one drawn here; crownFaces,
     so its faces get the names they have here */
  const want=[], why=new Map(), kit={capEdge,lookForKey,crownSide:SB.crownSide,crownFaces:SB.crownFaces,bandLine};
  list.forEach((item,gi)=>{
    const G=T3.group.children[gi]; if(!G) return;
    item.parts.forEach(pt=>{
      const r=S.partSpec(item.e,pt,kit), label=(item.name||'stone')+' '+pt.id;
      if(!r.spec){why.set(label,r.why);return;}
      const sig=S.sig(r.spec);
      // the STEP file has every part's exact solid (rock pitch is a finish, not a shape)
      T3.occItems.push({sig,spec:r.spec,off:item.off||[0,0,0],name:item.name||pt.name||pt.id});
      // owner, 2026-12-10: a spec with a why (a scalloped border's margin, an edge that runs part of its side) is in the STEP
      // file but not shown exactly. Rock pitch is no longer a why (the exact view chips the exact face, occ\occ-rock.js)
      if(r.why){why.set(label,r.why);return;}
      T3.occWant.add(sig);
      const hit=O.cached(sig);
      if(!hit){if(!T3.occFlight.has(sig)&&!want.some(w=>w.sig===sig))want.push({sig,spec:r.spec});return;}
      if(!hit.ok){why.set(label,hit.why);return;}
      let w=''; try{w=occSwap(G,item,pt,hit,r.spec);}catch(err){w=(err&&err.message)||String(err);}
      if(w) why.set(label,w);
    });
  });
  why.forEach((w,k)=>T3.occNotes.push(k+': '+w+'; shown with the standard mesh.'));
  occNoteShow();
  if(!want.length) return;
  /* the 3D Proof waits for the exact stone (p3-engine.js settle: __p3.pending): this request's own hold */
  const release=occHold();
  want.forEach(w=>T3.occFlight.set(w.sig,true));
  const done=()=>want.forEach(w=>T3.occFlight.delete(w.sig));
  O.build(want).then(()=>{
    done();
    // a rebuild only when the stone of now still has one of these solids; the hold goes after that rebuild has run
    if(want.some(w=>T3.occWant.has(w.sig))){refresh();afterFrame(release);}else release();
  },err=>{
    done();
    if(want.some(w=>T3.occWant.has(w.sig))&&!(err&&err.stopped)){T3.occNotes.push('off ('+((err&&err.message)||err)+'); shown with the standard mesh.');occNoteShow();}
    release();
  });
}
function rebuild3D(e,parts,name){
  rebuild3DMesh(e,parts,name);
  if(!T3.ok) return;
  /* Move3D: the exact solids are asked once the piece is put down, not at each step of a move */
  if(!T3.drag) try{occBuild(Array.isArray(e)?e:[{e,parts,off:[0,0,0],pre:'',name}]);}catch(err){console.warn('Shape Builder 3D: exact 3D not used',err);}
  render3D();
}
return {T3,tex,libGray,libFin,libSweep,libFace,setMat,capRing,ringCurve,init3D,render3D,rebuild3D,rebuild3DMesh,orientPiece,recentre3D,arrow3D};
};

SB.make3DCuts=function({lookOf,gOf,T3,tex,libFace,setMat,render3D,polyArea,holeDepth,isEdgeCut,addFinish,addKey,LIVE,orientPiece,baseOf}){
/* ---- real cuts in 3D ----
   Each cut is a solid shape (or a few) with flat sides. Every triangle of the stone that falls inside it is trimmed away, so the
   stone's own surfaces really have the hole, and the new surfaces of the cut (floor, walls, the chamfer face) are added as
   surfaces of their own that can be picked and finished like any face. */
const v3={sub:(a,b)=>[a[0]-b[0],a[1]-b[1],a[2]-b[2]],add:(a,b)=>[a[0]+b[0],a[1]+b[1],a[2]+b[2]],mul:(a,k)=>[a[0]*k,a[1]*k,a[2]*k],dot:(a,b)=>a[0]*b[0]+a[1]*b[1]+a[2]*b[2],
  cross:(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]],len:a=>Math.hypot(a[0],a[1],a[2]),norm:a=>{const l=Math.hypot(a[0],a[1],a[2])||1;return [a[0]/l,a[1]/l,a[2]/l];},
  mean:ps=>ps.reduce((s,p)=>[s[0]+p[0]/ps.length,s[1]+p[1]/ps.length,s[2]+p[2]/ps.length],[0,0,0])};
/* a flat side of a cutting shape: everything on the side of `inside` is cut away */
function cutPlane(p0,n,inside,rec){n=v3.norm(n);if(v3.dot(n,v3.sub(inside,p0))>0)n=v3.mul(n,-1);return {n,d:v3.dot(n,p0),rec:rec!==false};}
function cutterBox(pts,planes){const lo=[1e9,1e9,1e9],hi=[-1e9,-1e9,-1e9];pts.forEach(p=>{for(let k=0;k<3;k++){lo[k]=Math.min(lo[k],p[k]);hi[k]=Math.max(hi[k],p[k]);}});return {planes,lo:lo.map(x=>x-0.05),hi:hi.map(x=>x+0.05)};}
/* trim one mesh by the cutters; returns the new open rims that lie on a cutter's side, for closing up proud Rock Pitch */
function trimMesh(mesh,cutters){
  const g=mesh.geometry, pos=g.attributes.position, uv=g.attributes.uv, col=g.attributes.color, nor=g.attributes.normal, idx=g.index, nT=(idx?idx.count:pos.count)/3, EPS=1e-5;
  const vert=i=>({p:[pos.getX(i),pos.getY(i),pos.getZ(i)],u:uv?[uv.getX(i),uv.getY(i)]:null,c:col?[col.getX(i),col.getY(i),col.getZ(i)]:null,n:nor?[nor.getX(i),nor.getY(i),nor.getZ(i)]:null});
  const mix=(a,b,t)=>{const l=(x,y)=>x&&y?x.map((v,k)=>v+(y[k]-v)*t):null;return {p:l(a.p,b.p),u:l(a.u,b.u),c:l(a.c,b.c),n:l(a.n,b.n)};};
  let polys=[]; for(let t=0;t<nT;t++){const i=t*3;polys.push([vert(idx?idx.getX(i):i),vert(idx?idx.getX(i+1):i+1),vert(idx?idx.getX(i+2):i+2)]);}
  const rims=[]; let changed=false;
  cutters.forEach((ct,ci)=>{
    const out=[];
    polys.forEach(pl=>{
      let lo=[1e9,1e9,1e9],hi=[-1e9,-1e9,-1e9];pl.forEach(v=>{for(let k=0;k<3;k++){lo[k]=Math.min(lo[k],v.p[k]);hi[k]=Math.max(hi[k],v.p[k]);}});
      if(lo[0]>ct.hi[0]||hi[0]<ct.lo[0]||lo[1]>ct.hi[1]||hi[1]<ct.lo[1]||lo[2]>ct.hi[2]||hi[2]<ct.lo[2]){out.push(pl);return;}
      let rest=pl; const kept=[];
      for(const pn of ct.planes){
        if(!rest||rest.length<3) break;
        const ds=rest.map(v=>v3.dot(pn.n,v.p)-pn.d);
        if(ds.every(x=>x>=-EPS)){kept.push(rest);rest=null;break;}
        if(ds.every(x=>x<=EPS)) continue;
        const fr=[],bk=[];
        rest.forEach((v,i)=>{const w=rest[(i+1)%rest.length],dv=ds[i],dw=ds[(i+1)%rest.length];
          if(dv>=-EPS)fr.push(v); if(dv<=EPS)bk.push(v);
          if((dv>EPS&&dw<-EPS)||(dv<-EPS&&dw>EPS)){const m=mix(v,w,dv/(dv-dw));fr.push(m);bk.push(m);}});
        if(fr.length>=3) kept.push(fr); rest=bk.length>=3?bk:null;
      }
      if(rest&&rest.length>=3){
        /* what is left lies inside the cutter and goes; its sides that lie on the cutter become open rims */
        changed=true; kept.forEach(k=>out.push(k));
        /* one rim per side, even where several flat sides of the cutter lie in the same plane */
        rest.forEach((v,i)=>{const w=rest[(i+1)%rest.length];if(v3.len(v3.sub(v.p,w.p))<=1e-4)return;const pn=ct.planes.find(q=>Math.abs(v3.dot(q.n,v.p)-q.d)<1e-4&&Math.abs(v3.dot(q.n,w.p)-q.d)<1e-4);if(pn&&pn.rec)rims.push({n:pn.n,p:v.p,q:w.p});});
      } else out.push(pl);
    });
    polys=out;
  });
  if(!changed) return rims;
  const P=[],U=[],C=[],N=[]; polys.forEach(pl=>{for(let i=1;i<pl.length-1;i++)[pl[0],pl[i],pl[i+1]].forEach(v=>{P.push(...v.p);if(uv)U.push(...v.u);if(col)C.push(...v.c);if(nor)N.push(...v.n);});});
  const ng=new THREE.BufferGeometry(); ng.setAttribute('position',new THREE.Float32BufferAttribute(P,3)); if(uv)ng.setAttribute('uv',new THREE.Float32BufferAttribute(U,2)); if(col)ng.setAttribute('color',new THREE.Float32BufferAttribute(C,3));
  if(nor)ng.setAttribute('normal',new THREE.Float32BufferAttribute(N,3)); else ng.computeVertexNormals();
  ng.userData=g.userData; g.dispose(); mesh.geometry=ng;
  if(mesh.userData.line){mesh.userData.line.geometry.dispose();mesh.userData.line.geometry=new THREE.EdgesGeometry(ng,35);}
  return rims;
}
function marks3D(){
  if(!T3.ok||!LIVE.LAST||!LIVE.LAST.marks) return;
  const e=LIVE.LAST.e;
  /* the additions of the piece being worked on, cut in its own group (an assembly's pieces each have one, rebuild3D) */
  const PG=T3.pg||T3.group;
  const geo=(pts,tris)=>{const g=new THREE.BufferGeometry(), P=[], U=[];
    tris.forEach(t=>{const a=pts[t[0]],b=pts[t[1]],c=pts[t[2]],n=v3.cross(v3.sub(b,a),v3.sub(c,a)),ax=Math.abs(n[0]),ay=Math.abs(n[1]),az=Math.abs(n[2]);
      [a,b,c].forEach(p=>{P.push(...p);if(ay>=ax&&ay>=az)U.push(p[0],p[2]);else if(ax>=az)U.push(p[2],p[1]);else U.push(p[0],p[1]);});});
    g.setAttribute('position',new THREE.Float32BufferAttribute(P,3));g.setAttribute('uv',new THREE.Float32BufferAttribute(U,2));g.computeVertexNormals();return g;};
  const strip=(n,o1,o2)=>{const t=[];for(let i=0;i<n-1;i++){t.push([o1+i,o2+i,o2+i+1],[o1+i,o2+i+1,o1+i+1]);}return t;};
  const surface=(m,pts,tris,dim)=>{
    if(!tris.length) return; const look=lookOf(addFinish(m.a)), g=geo(pts,tris), lib=libFace(gOf(e,m.f.partId),addFinish(m.a),g,!!(baseOf&&baseOf(e,m.f.partId,'')));
    const mesh=new THREE.Mesh(g,new THREE.MeshStandardMaterial({map:lib?(lib.map||null):tex(gOf(e,m.f.partId)),side:THREE.DoubleSide,metalness:0,polygonOffset:true,polygonOffsetFactor:1,polygonOffsetUnits:1}));
    mesh.userData={key:addKey(m),look,dim:!!dim,lib:!!lib,gray:lib&&lib.gray!=null?lib.gray:null}; setMat(mesh); PG.add(mesh); T3.meshes.push(mesh);
    const ln=new THREE.LineSegments(new THREE.EdgesGeometry(g,35),new THREE.LineBasicMaterial({color:0x4c5257,transparent:true,opacity:0.45}));ln.userData={};PG.add(ln);
  };
  /* review 2026-12-09: the loose sheet just off the face is wound to point the face's way out (w.n): no ray can tell which way
     it faces, and Export 3D draws one side of each face only */
  const skin=(m,pl,wp)=>{let tris;try{tris=THREE.ShapeUtils.triangulateShape(pl.map(p=>new THREE.Vector2(p.x,p.y)),[]);}catch(err){return;}
    const pts=wp.map(w=>[w.p[0]+w.n[0]*0.02,w.p[1]+w.n[1]*0.02,w.p[2]+w.n[2]*0.02]);
    tris=tris.map(t=>{const n=[0,1,2].map(k=>wp[t[0]].n[k]+wp[t[1]].n[k]+wp[t[2]].n[k]);return v3.dot(v3.cross(v3.sub(pts[t[1]],pts[t[0]]),v3.sub(pts[t[2]],pts[t[0]])),n)<0?[t[0],t[2],t[1]]:t;});
    surface(m,pts,tris);};
  /* trim every surface of that part of the stone, then close the gap where proud Rock Pitch meets the true face */
  const carve=(m,cutters,planeOf)=>{
    const extra=[], tri=[];
    PG.children.filter(o=>o.isMesh&&o.userData.key&&o.userData.key.split('.')[0]===m.f.partId&&!o.userData.key.includes('.a_')).forEach(mesh=>{
      const rims=trimMesh(mesh,cutters), pl=planeOf(mesh.userData.key); if(!pl||!rims.length) return;
      rims.forEach(r=>{
        const h1=v3.dot(v3.sub(r.p,pl.o),pl.n), h2=v3.dot(v3.sub(r.q,pl.o),pl.n); if(Math.max(h1,h2)<0.03) return;
        /* come down to the true face along the cut's own direction where it has one, so neighbouring pieces land on the same point */
        let u=pl.dir&&Math.abs(v3.dot(pl.dir,r.n))<1e-3?pl.dir:v3.add(v3.mul(pl.n,-1),v3.mul(r.n,v3.dot(pl.n,r.n))); const ul=v3.len(u); if(ul<1e-4) return; u=v3.mul(u,1/ul); const k=v3.dot(u,pl.n); if(Math.abs(k)<1e-4) return;
        const p0=v3.add(r.p,v3.mul(u,-Math.max(0,h1)/k)), q0=v3.add(r.q,v3.mul(u,-Math.max(0,h2)/k)), o=extra.length; extra.push(r.p,r.q,q0,p0); tri.push([o,o+1,o+2],[o,o+2,o+3]);
      });
    });
    if(tri.length) surface(m,extra,tri);
  };
  LIVE.LAST.marks.forEach(m=>{
    if(isEdgeCut(m.d)){
      if(!m.edge||[m.edge.A,m.edge.Fi,m.edge.Ga,m.edge.Gi].some(l=>l.some(x=>!x))){m.dense.forEach((pl,k)=>skin(m,pl,m.world[k]));return;}
      const {A,Fi,Ga,Gi,sq}=m.edge, n=A.length, a=A.map(w=>w.p), f=Fi.map(w=>w.p), g=Gi.map(w=>w.p), mid=Math.floor(n/2), nF=A[mid].n, nG=Ga[mid].n, t=v3.norm(v3.sub(a[n-1],a[0]));
      const down=m.d.draw==='chamfer'?v3.mul(v3.norm(v3.add(nF,nG)),-1):null;
      const planeOf=key=>key===m.f.key?{o:a[mid],n:nF,dir:down}:key===m.near[0].f.key?{o:a[mid],n:nG,dir:down}:null, cutters=[];
      if(m.d.draw==='notch'){
        const c=a.map((p,i)=>v3.sub(v3.add(f[i],g[i]),p)), out=v3.add(a[mid],v3.mul(v3.add(nF,nG),3));
        cutters.push(cutterBox([].concat(a,f,g,c,[out]),[cutPlane(f[0],v3.cross(v3.sub(f[n-1],f[0]),v3.sub(c[0],f[0])),a[mid]),cutPlane(g[0],v3.cross(v3.sub(g[n-1],g[0]),v3.sub(c[0],g[0])),a[mid]),cutPlane(a[0],t,a[mid]),cutPlane(a[n-1],t,a[mid])]));
        carve(m,cutters,planeOf);
        const pts=[].concat(f,g,c,a); surface(m,pts,[].concat(strip(n,0,2*n),strip(n,n,2*n),[[3*n,0,2*n],[3*n,2*n,n],[4*n-1,n-1,3*n-1],[4*n-1,3*n-1,2*n-1]]));
      } else {
        const dOut=v3.norm(v3.add(nF,nG)), prism=(A,B,C,recs)=>{
          const nc=v3.cross(v3.sub(B,A),v3.sub(C,A)); if(v3.len(nc)<1e-6) return;
          const cen=v3.mean([A,B,C]), ins=v3.add(cen,v3.mul(dOut,0.05));
          cutters.push(cutterBox([A,B,C].concat([A,B,C].map(q=>v3.add(q,v3.mul(dOut,8)))),[cutPlane(A,nc,ins,true)].concat([[A,B],[B,C],[C,A]].map((ed,k)=>cutPlane(ed[0],v3.cross(v3.sub(ed[1],ed[0]),dOut),ins,recs[k])))));
        };
        for(let i=0;i<n-1;i++){
          /* each strip of the chamfer is two triangles; only its outer sides (along each face, and a square end) are real edges of the cut */
          const t1=v3.len(v3.cross(v3.sub(f[i+1],f[i]),v3.sub(g[i],f[i])))>1e-6, t2=v3.len(v3.cross(v3.sub(g[i+1],f[i+1]),v3.sub(g[i],f[i+1])))>1e-6;
          prism(f[i],f[i+1],g[i],[true,!t2,sq&&i===0]);
          prism(f[i+1],g[i+1],g[i],[sq&&i===n-2,true,!t1]);
        }
        carve(m,cutters,planeOf);
        const tri2=[];for(let i=0;i<n-1;i++){tri2.push([i,i+1,n+i],[i+1,n+i+1,n+i]);}
        const pts=[].concat(f,g,a); surface(m,pts,sq?tri2.concat([[2*n,0,n],[3*n-1,2*n-1,n-1]]):tri2);
      }
      return;
    }
    const rock=m.look==='rock', depth=m.d.draw==='hole'?holeDepth(m.a,m.d):m.d.draw==='spot'?(rock?0:0.03):m.d.id==='stipple'?0.03:(m.a.depth>0?m.a.depth:0.5);
    m.dense.forEach((pl,k)=>{
      const wp=m.world[k]; if(!wp||wp.some(w=>!w)) return;
      let tris;try{tris=THREE.ShapeUtils.triangulateShape(pl.map(p=>new THREE.Vector2(p.x,p.y)),[]);}catch(err){return;} if(!tris.length)return;
      const n=wp.length, mouth=wp.map(w=>w.p), nA=v3.norm(wp.reduce((s,w)=>v3.add(s,w.n),[0,0,0])), c0=v3.mean(mouth), floor=wp.map(w=>v3.add(w.p,v3.mul(w.n,-depth))), inPt=v3.add(c0,v3.mul(nA,-depth/2-0.001));
      /* a shape with no dents is cut in one piece; a dented pen shape is cut triangle by triangle */
      const area=polyArea(pl), convex=pl.every((p,i)=>{const q=pl[(i+1)%n],r=pl[(i+2)%n];return ((q.x-p.x)*(r.y-q.y)-(q.y-p.y)*(r.x-q.x))*area>=-1e-9;});
      const midPt=v3.add(c0,v3.mul(nA,(2.6-depth)/2)), lid=[cutPlane(v3.add(c0,v3.mul(nA,-depth)),nA,midPt,false),cutPlane(v3.add(c0,v3.mul(nA,2.6)),nA,midPt,false)], side=(i,j,rec)=>cutPlane(mouth[i],v3.cross(v3.sub(mouth[j],mouth[i]),nA),inPt,rec);
      const cutters=convex?[cutterBox(mouth.concat(floor,[v3.add(c0,v3.mul(nA,2.6))]),mouth.map((p,i)=>side(i,(i+1)%n,true)).concat(lid))]
        :tris.map(t=>{const cen=v3.add(v3.mean(t.map(i=>mouth[i])),v3.mul(nA,-depth/2-0.001));return cutterBox(t.map(i=>mouth[i]).concat(t.map(i=>floor[i]),t.map(i=>v3.add(mouth[i],v3.mul(nA,2.6)))),[0,1,2].map(q=>{const i=t[q],j=t[(q+1)%3],edge=Math.abs(i-j)===1||Math.abs(i-j)===n-1;return cutPlane(mouth[i],v3.cross(v3.sub(mouth[j],mouth[i]),nA),cen,edge);}).concat(lid));});
      carve(m,cutters,key=>key===m.f.key?{o:c0,n:nA}:null);
      const walls=[]; if(depth>0.001) for(let i=0;i<n;i++){const j=(i+1)%n;walls.push([i,n+i,n+j],[i,n+j,j]);}
      surface(m,mouth.concat(floor),walls.concat(tris.map(t=>[n+t[0],n+t[1],n+t[2]])),m.d.draw==='hole');
    });
  });
  /* owner, 2026-12-09: the cut surfaces point out of the stone too */
  if(orientPiece&&LIVE.LAST.marks.length){try{orientPiece(PG);}catch(err){console.warn('Shape Builder 3D: the cut faces were not turned out',err);}}
  render3D();
}
return {v3,marks3D};
};
})();
