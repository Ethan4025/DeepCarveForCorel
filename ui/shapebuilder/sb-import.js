/* DeepCarve Shape Builder: reading DXF and SVG files into a shape.
 * Moved out of sb-app.js on 2026-12-07 with no change to the code (tech debt F20). Each SB.<name> below is called by sb-app.js
 * where the code used to be, with the names it uses from the builder; it gives back the names the rest of the builder uses.
 * Values of the builder that are changed after the start (the piece P, the page, the selection) are read and set through
 * LIVE, so they are always the current ones.
 * Loaded before sb-app.js (shapebuilder.html). */
(function(){
'use strict';
const SB=window.SB=window.SB||{};

SB.makeImport=function({$,h,ap,V,add,sub,mul,lerp,dist,norm,clone,catOf,SET_DEFAULT,reversePath,sampleNodes,errText,storeSet,encodeType,jobTypes,
  itemsFor,memberOf,groupsFor,MAXDIM,newPiece,eff,buildParts,ensureFaces,fmtIn,drawFront,refresh,row,sizeLabel,multiPick,LIB,DRAWN,APPL,LIVE}){
/* ---------- reading DXF and SVG ---------- */
function arcSegs(cx,cy,r,a0,a1){
  const out=[], n=Math.max(1,Math.ceil(Math.abs(a1-a0)/(Math.PI/2)-1e-9)), da=(a1-a0)/n, k=4/3*Math.tan(da/4);
  for(let i=0;i<n;i++){const s=a0+da*i,t=s+da,p0=V(cx+r*Math.cos(s),cy+r*Math.sin(s)),p1=V(cx+r*Math.cos(t),cy+r*Math.sin(t));
    out.push({a:p0,b:p1,c1:V(p0.x-k*r*Math.sin(s),p0.y+k*r*Math.cos(s)),c2:V(p1.x+k*r*Math.sin(t),p1.y-k*r*Math.cos(t))});}
  return out;
}
function svgArc(p0,rx,ry,phi,fa,fs,p1){
  rx=Math.abs(rx);ry=Math.abs(ry); if(!rx||!ry) return [{a:p0,b:p1}];
  const cp=Math.cos(phi),sp=Math.sin(phi),dx=(p0.x-p1.x)/2,dy=(p0.y-p1.y)/2,x1=cp*dx+sp*dy,y1=-sp*dx+cp*dy;
  const l=x1*x1/(rx*rx)+y1*y1/(ry*ry); if(l>1){rx*=Math.sqrt(l);ry*=Math.sqrt(l);}
  const den=rx*rx*y1*y1+ry*ry*x1*x1, sg=(fa!==fs?1:-1)*Math.sqrt(Math.max(0,(rx*rx*ry*ry-den)/(den||1)));
  const cxp=sg*rx*y1/ry, cyp=-sg*ry*x1/rx, cx=cp*cxp-sp*cyp+(p0.x+p1.x)/2, cy=sp*cxp+cp*cyp+(p0.y+p1.y)/2;
  const ang=(ux,uy,vx,vy)=>Math.atan2(ux*vy-uy*vx,ux*vx+uy*vy), th=ang(1,0,(x1-cxp)/rx,(y1-cyp)/ry);
  let dth=ang((x1-cxp)/rx,(y1-cyp)/ry,(-x1-cxp)/rx,(-y1-cyp)/ry); if(!fs&&dth>0)dth-=2*Math.PI; if(fs&&dth<0)dth+=2*Math.PI;
  const m=q=>V(cx+cp*rx*q.x-sp*ry*q.y,cy+sp*rx*q.x+cp*ry*q.y);
  return arcSegs(0,0,1,th,th+dth).map(s=>({a:m(s.a),b:m(s.b),c1:m(s.c1),c2:m(s.c2)}));
}
function pathSegs(d){
  const tk=String(d||'').match(/[a-zA-Z]|-?\d*\.?\d+(?:[eE][-+]?\d+)?/g)||[], segs=[]; let i=0,cmd='',cur=V(0,0),start=V(0,0),prevC=null;
  const num=()=>parseFloat(tk[i++])||0;
  while(i<tk.length){
    if(/^[a-zA-Z]$/.test(tk[i])) cmd=tk[i++]; else if(!cmd){i++;continue;}
    const rel=cmd===cmd.toLowerCase(), C=cmd.toUpperCase(), pt=()=>{const x=num(),y=num();return rel?V(cur.x+x,cur.y+y):V(x,y);};
    if(C==='M'){cur=pt();start=cur;cmd=rel?'l':'L';prevC=null;}
    else if(C==='L'){const p=pt();segs.push({a:cur,b:p});cur=p;prevC=null;}
    else if(C==='H'){const x=num(),p=V(rel?cur.x+x:x,cur.y);segs.push({a:cur,b:p});cur=p;prevC=null;}
    else if(C==='V'){const y=num(),p=V(cur.x,rel?cur.y+y:y);segs.push({a:cur,b:p});cur=p;prevC=null;}
    else if(C==='C'){const c1=pt(),c2=pt(),p=pt();segs.push({a:cur,b:p,c1,c2});cur=p;prevC=c2;}
    else if(C==='S'){const c1=prevC?V(2*cur.x-prevC.x,2*cur.y-prevC.y):cur,c2=pt(),p=pt();segs.push({a:cur,b:p,c1,c2});cur=p;prevC=c2;}
    else if(C==='Q'||C==='T'){const q=C==='Q'?pt():cur,p=pt();segs.push({a:cur,b:p,c1:lerp(cur,q,2/3),c2:lerp(p,q,2/3)});cur=p;prevC=null;}
    else if(C==='A'){const rx=num(),ry=num(),rot=num(),fa=num(),fs=num(),p=pt();svgArc(cur,rx,ry,rot*Math.PI/180,!!fa,!!fs,p).forEach(s=>segs.push(s));cur=p;prevC=null;}
    else if(C==='Z'){if(dist(cur,start)>1e-9)segs.push({a:cur,b:start});cur=start;prevC=null;cmd='';}
    else i++;
  }
  return segs;
}
function parseSVG(text){
  const doc=new DOMParser().parseFromString(text,'image/svg+xml'), root=doc.documentElement;
  if(!root||root.nodeName.toLowerCase()!=='svg') throw new Error('This does not look like an SVG file.');
  const node=document.importNode(root,true), wa=node.getAttribute('width')||'', phys=/(in|mm|cm|pt)\s*$/.test(wa), vb=(node.getAttribute('viewBox')||'').split(/[\s,]+/).map(parseFloat);
  if(!wa&&vb.length===4){node.setAttribute('width',vb[2]);node.setAttribute('height',vb[3]);}
  const holder=h('div',{style:'position:absolute;left:-99999px;top:0;width:10px;height:10px;overflow:hidden'},node); document.body.append(holder);
  const segs=[];
  try{
    node.querySelectorAll('path,polyline,polygon,line,rect,circle,ellipse').forEach(el=>{
      if(el.closest('defs,clipPath,mask,pattern,symbol')) return;
      const tag=el.tagName.toLowerCase(), f=n=>parseFloat(el.getAttribute(n))||0; let d='';
      if(tag==='path') d=el.getAttribute('d');
      else if(tag==='polyline'||tag==='polygon'){const n=(el.getAttribute('points')||'').trim().split(/[\s,]+/).map(parseFloat);for(let i=0;i+1<n.length;i+=2)d+=(i?'L':'M')+n[i]+' '+n[i+1];if(tag==='polygon')d+='Z';}
      else if(tag==='line') d=`M${f('x1')} ${f('y1')}L${f('x2')} ${f('y2')}`;
      else if(tag==='rect') d=`M${f('x')} ${f('y')}h${f('width')}v${f('height')}h${-f('width')}Z`;
      else{const rx=tag==='circle'?f('r'):f('rx'),ry=tag==='circle'?f('r'):f('ry'),cx=f('cx'),cy=f('cy');d=`M${cx-rx} ${cy}A${rx} ${ry} 0 1 0 ${cx+rx} ${cy}A${rx} ${ry} 0 1 0 ${cx-rx} ${cy}Z`;}
      const m=(el.getCTM&&el.getCTM())||{a:1,b:0,c:0,d:1,e:0,f:0}, tp=p=>V(m.a*p.x+m.c*p.y+m.e,-(m.b*p.x+m.d*p.y+m.f));
      pathSegs(d).forEach(s=>segs.push({a:tp(s.a),b:tp(s.b),c1:s.c1&&tp(s.c1),c2:s.c2&&tp(s.c2)}));
    });
  } finally { holder.remove(); }
  return {segs,unit:phys?'px':'in'};
}
/* ---- exact curves from DXF splines: the file's own points and handles, not a redrawn approximation ---- */
/* a B-spline (degree 1 to 3, not weighted) as Bezier pieces that trace exactly the same curve; the joints fall on the spline's own knots */
function splineBeziers(cp,kn,deg){
  let P=cp.map(q=>V(q.x,q.y)), U=kn.slice(); const p=deg, tol=1e-9*Math.max(1,Math.abs(U[U.length-1]-U[0]));
  if(p<1||p>3||P.length<p+1||U.length<P.length+p+1) return null;
  const insert=u=>{
    /* the span the new knot falls in; at the very end of the curve it is the last span, entered from the left */
    let k=-1; for(let i=0;i<U.length-1;i++) if(u>=U[i]-tol&&u<U[i+1]-tol) k=i;
    if(k>=P.length||k<0){k=-1;for(let i=0;i<P.length;i++) if(U[i]<u-tol) k=i;}
    if(k<p||k>=P.length) return false;
    const Q=[]; for(let i=0;i<=k-p;i++) Q.push(P[i]);
    for(let i=k-p+1;i<=k;i++){const a=(u-U[i])/((U[i+p]-U[i])||1);Q.push(lerp(P[i-1],P[i],a));}
    for(let i=k;i<P.length;i++) Q.push(P[i]);
    P=Q; U.splice(k+1,0,u); return true;
  };
  const lo=U[p], hi=U[P.length], vals=[]; U.forEach(u=>{if(u>=lo-tol&&u<=hi+tol&&!vals.some(v=>Math.abs(v-u)<=tol))vals.push(u);});
  for(const u of vals){let guard=0;while(U.filter(x=>Math.abs(x-u)<=tol).length<p&&guard++<p+1){if(!insert(u))break;}}
  const segs=[];
  for(let k=p;k<U.length-p-1&&k<P.length;k++){
    if(U[k+1]-U[k]<=tol||U[k]<lo-tol||U[k+1]>hi+tol) continue;
    const b=P.slice(k-p,k+1); if(b.length<p+1) continue;
    if(p===3) segs.push({a:b[0],c1:b[1],c2:b[2],b:b[3]});
    else if(p===2) segs.push({a:b[0],c1:lerp(b[0],b[1],2/3),c2:lerp(b[2],b[1],2/3),b:b[2]});
    else segs.push({a:b[0],b:b[1]});
  }
  return segs.length?segs:null;
}
/* a smooth curve through points, with a node on every point (for splines saved only as fit points) */
function throughPoints(pts,t0,t1){
  const n=pts.length; if(n<2) return []; if(n===2) return [{a:pts[0],b:pts[1]}];
  const d=[]; for(let i=0;i<n-1;i++) d.push(dist(pts[i],pts[i+1])||1e-9);
  const T=pts.map((q,i)=>{
    if(i===0) return t0&&Math.hypot(t0.x,t0.y)>1e-9?norm(t0):mul(sub(pts[1],pts[0]),1/d[0]);
    if(i===n-1) return t1&&Math.hypot(t1.x,t1.y)>1e-9?norm(t1):mul(sub(pts[n-1],pts[n-2]),1/d[n-2]);
    const a=mul(sub(pts[i],pts[i-1]),1/d[i-1]), b=mul(sub(pts[i+1],pts[i]),1/d[i]), w=d[i-1]+d[i];
    return add(mul(a,d[i]/w),mul(b,d[i-1]/w));
  });
  const out=[]; for(let i=0;i<n-1;i++) out.push({a:pts[i],b:pts[i+1],c1:add(pts[i],mul(T[i],d[i]/3)),c2:sub(pts[i+1],mul(T[i+1],d[i]/3))});
  return out;
}
function parseDXF(text){
  const ln=text.split(/\r?\n/), pr=[]; for(let i=0;i+1<ln.length;i+=2) pr.push([parseInt(ln[i].trim(),10),ln[i+1].trim()]);
  let unit='in'; for(let i=0;i<pr.length-1;i++) if(pr[i][0]===9&&pr[i][1]==='$INSUNITS'){unit=({1:'in',2:'ft',4:'mm',5:'cm',6:'m'})[parseInt(pr[i+1][1],10)]||'in';break;}
  let s=pr.findIndex(p=>p[0]===2&&p[1]==='ENTITIES'); if(s<0) throw new Error('This DXF file has no drawing entities.');
  const ents=[]; let cur=null;
  for(let i=s+1;i<pr.length;i++){const [c,v]=pr[i]; if(c===0){if(v==='ENDSEC')break;cur={type:v,c:[]};ents.push(cur);} else if(cur) cur.c.push([c,v]);}
  const segs=[], g=(e,code,dflt)=>{const f=e.c.find(x=>x[0]===code);return f?parseFloat(f[1]):(dflt==null?0:dflt);}, all=(e,code)=>e.c.filter(x=>x[0]===code).map(x=>parseFloat(x[1]));
  const bulge=(a,b,bu)=>{
    if(!bu||Math.abs(bu)<1e-9){segs.push({a,b});return;}
    const th=4*Math.atan(bu), ch=dist(a,b), r=ch/(2*Math.sin(Math.abs(th)/2)), mid=lerp(a,b,0.5), dx=(b.x-a.x)/ch, dy=(b.y-a.y)/ch, hgt=r*Math.cos(Math.abs(th)/2)*(bu>0?1:-1);
    const cx=mid.x-dy*hgt, cy=mid.y+dx*hgt, a0=Math.atan2(a.y-cy,a.x-cx); arcSegs(cx,cy,r,a0,a0+th).forEach(q=>segs.push(q));
  };
  const poly=(vs,closed)=>{for(let i=0;i<vs.length-1;i++)bulge(vs[i].p,vs[i+1].p,vs[i].b);if(closed&&vs.length>1)bulge(vs[vs.length-1].p,vs[0].p,vs[vs.length-1].b);};
  let pl=null;
  ents.forEach(e=>{
    if(e.type==='LINE') segs.push({a:V(g(e,10),g(e,20)),b:V(g(e,11),g(e,21))});
    else if(e.type==='ARC'){let a0=g(e,50)*Math.PI/180,a1=g(e,51)*Math.PI/180;if(a1<=a0)a1+=2*Math.PI;arcSegs(g(e,10),g(e,20),g(e,40),a0,a1).forEach(q=>segs.push(q));}
    else if(e.type==='CIRCLE') arcSegs(g(e,10),g(e,20),g(e,40),0,2*Math.PI).forEach(q=>segs.push(q));
    else if(e.type==='LWPOLYLINE'){const vs=[];e.c.forEach(([c,v])=>{if(c===10)vs.push({p:V(parseFloat(v),0),b:0});else if(c===20&&vs.length)vs[vs.length-1].p.y=parseFloat(v);else if(c===42&&vs.length)vs[vs.length-1].b=parseFloat(v);});poly(vs,(g(e,70)&1)===1);}
    else if(e.type==='POLYLINE') pl={vs:[],closed:(g(e,70)&1)===1};
    else if(e.type==='VERTEX'&&pl) pl.vs.push({p:V(g(e,10),g(e,20)),b:g(e,42)});
    else if(e.type==='SEQEND'&&pl){poly(pl.vs,pl.closed);pl=null;}
    else if(e.type==='ELLIPSE'){const cx=g(e,10),cy=g(e,20),mx=g(e,11),my=g(e,21),ra=g(e,40,1),t0=g(e,41,0);let t1=g(e,42,2*Math.PI);if(t1<=t0)t1+=2*Math.PI;const rx=Math.hypot(mx,my),ph=Math.atan2(my,mx),m=q=>V(cx+Math.cos(ph)*rx*q.x-Math.sin(ph)*rx*ra*q.y,cy+Math.sin(ph)*rx*q.x+Math.cos(ph)*rx*ra*q.y);arcSegs(0,0,1,t0,t1).forEach(q=>segs.push({a:m(q.a),b:m(q.b),c1:m(q.c1),c2:m(q.c2)}));}
    else if(e.type==='SPLINE'){
      const has=c=>e.c.some(x=>x[0]===c), fx=all(e,11),fy=all(e,21),cx=all(e,10),cy=all(e,20),kn=all(e,40),wt=all(e,41),deg=g(e,71,3)||3;
      const cp=cx.map((x,i)=>V(x,cy[i])), plain=!wt.length||wt.every(w=>Math.abs(w-wt[0])<1e-9);
      /* first choice: the spline's own control points, converted exactly */
      let out=plain?splineBeziers(cp,kn,deg):null;
      /* saved as fit points only: a node on every fit point */
      if(!out&&fx.length>1) out=throughPoints(fx.map((x,i)=>V(x,fy[i])),has(12)?V(g(e,12),g(e,22)):null,has(13)?V(g(e,13),g(e,23)):null);
      /* weighted or higher-order splines cannot be copied point for point, so they are traced closely and kept smooth */
      if(!out&&cx.length>deg&&kn.length>=cx.length+deg+1){
        const W=cx.map((_,i)=>wt[i]>0?wt[i]:1), H=cp.map((q,i)=>[q.x*W[i],q.y*W[i],W[i]]), lo=kn[deg], hi=kn[cx.length], N=Math.max(16,cx.length*4), pts=[];
        for(let q=0;q<=N;q++){const u=Math.min(hi-1e-9,lo+(hi-lo)*q/N);let k=deg;while(k<cx.length-1&&u>=kn[k+1])k++;const dd=[];for(let j=0;j<=deg;j++)dd.push(H[j+k-deg].slice());
          for(let r=1;r<=deg;r++)for(let j=deg;j>=r;j--){const i2=j+k-deg,al=(u-kn[i2])/((kn[i2+deg+1-r]-kn[i2])||1);dd[j]=dd[j].map((v,m)=>dd[j-1][m]+(v-dd[j-1][m])*al);}
          pts.push(V(dd[deg][0]/dd[deg][2],dd[deg][1]/dd[deg][2]));}
        out=throughPoints(pts);
      }
      if(!out) out=throughPoints(cp);
      out.forEach(q=>segs.push(q));
    }
  });
  return {segs,unit};
}
function chainSegs(segs){
  segs=segs.filter(s=>dist(s.a,s.b)>1e-9||s.c1); if(!segs.length) throw new Error('No outline was found in the file.');
  const all=segs.flatMap(s=>[s.a,s.b]), xs=all.map(p=>p.x), ys=all.map(p=>p.y), tol=Math.hypot(Math.max(...xs)-Math.min(...xs),Math.max(...ys)-Math.min(...ys))*2e-4+1e-9;
  const rev=s=>({a:s.b,b:s.a,c1:s.c2,c2:s.c1}), len=ch=>ch.reduce((t,s)=>t+dist(s.a,s.b),0), pool=segs.slice(); let best=[], parts=0;
  while(pool.length){
    const ch=[pool.shift()]; let grew=true; parts++;
    while(grew){grew=false;for(let i=0;i<pool.length;i++){const s=pool[i],end=ch[ch.length-1].b,st=ch[0].a;
      if(dist(s.a,end)<tol)ch.push(s);else if(dist(s.b,end)<tol)ch.push(rev(s));else if(dist(s.b,st)<tol)ch.unshift(s);else if(dist(s.a,st)<tol)ch.unshift(rev(s));else continue;
      pool.splice(i,1);grew=true;break;}}
    if(len(ch)>len(best)) best=ch;
  }
  const closed=dist(best[0].a,best[best.length-1].b)<tol, nodes=[];
  best.forEach((s,i)=>{const pv=best[i-1];nodes.push({x:s.a.x,y:s.a.y,hi:pv&&pv.c2?[pv.c2.x-s.a.x,pv.c2.y-s.a.y]:null,ho:s.c1?[s.c1.x-s.a.x,s.c1.y-s.a.y]:null,smooth:false});});
  const last=best[best.length-1];
  if(closed){if(last.c2)nodes[0].hi=[last.c2.x-nodes[0].x,last.c2.y-nodes[0].y];}
  else nodes.push({x:last.b.x,y:last.b.y,hi:last.c2?[last.c2.x-last.b.x,last.c2.y-last.b.y]:null,ho:null,smooth:false});
  nodes.forEach(n=>{if(n.hi&&n.ho){const a=norm(V(n.hi[0],n.hi[1])),b=norm(V(n.ho[0],n.ho[1]));n.smooth=(a.x*b.x+a.y*b.y)<-0.995;}});
  return {nodes,closed,parts};
}
const UNIT={in:1,ft:12,mm:1/25.4,cm:1/2.54,m:39.3701,pt:1/72,px:1/96};
const tfNodes=(nodes,fp,fv)=>nodes.map(n=>{const p=fp(V(n.x,n.y)),v=a=>{if(!a)return null;const q=fv(V(a[0],a[1]));return [q.x,q.y];};return {x:p.x,y:p.y,hi:v(n.hi),ho:v(n.ho),smooth:n.smooth};});
/* fit an uploaded outline, drawn at real size in inches, to the frame its category stretches in */
function normalizeUpload(kind,src,closed,drawnFor){
  let nodes=clone(src);
  const sample=()=>sampleNodes(closed?nodes.concat([Object.assign({},nodes[0],{ho:null})]):nodes,p=>p);
  const box=()=>{const s=sample(),xs=s.map(p=>p.x),ys=s.map(p=>p.y);return {x0:Math.min(...xs),x1:Math.max(...xs),y0:Math.min(...ys),y1:Math.max(...ys)};};
  const openLoop=()=>{ /* open a closed outline along its flat bottom, or at its lowest point */
    const b=box(), tol=(b.y1-b.y0)*0.01+1e-6, n=nodes.length; let cut=-1;
    for(let i=0;i<n;i++){const a=nodes[i],c=nodes[(i+1)%n];if(Math.abs(a.y-b.y0)<tol&&Math.abs(c.y-b.y0)<tol&&!a.ho&&!c.hi&&Math.abs(a.x-c.x)>tol){cut=i;break;}}
    if(cut>=0){nodes=nodes.slice(cut+1).concat(nodes.slice(0,cut+1));nodes[0]=Object.assign({},nodes[0],{hi:null});nodes[nodes.length-1]=Object.assign({},nodes[nodes.length-1],{ho:null});}
    else{let k=0;nodes.forEach((q,i)=>{if(q.y<nodes[k].y)k=i;});nodes=nodes.slice(k).concat(nodes.slice(0,k));nodes.push(Object.assign({},nodes[0],{ho:null}));nodes[0]=Object.assign({},nodes[0],{hi:null});}
    closed=false;
  };
  if(kind==='extra'){
    if(!closed){nodes.push(Object.assign({},nodes[0],{ho:null,hi:null}));} else {nodes.push(Object.assign({},nodes[0],{ho:null}));nodes[0]=Object.assign({},nodes[0],{hi:null});}
    closed=false; const b=box(), w=(b.x1-b.x0)||1, hh=(b.y1-b.y0)||1;
    return {nodes:tfNodes(nodes,p=>V((p.x-b.x0)/w,(p.y-b.y0)/hh),v=>V(v.x/w,v.y/hh)),def:{w:+w.toFixed(3),h:+hh.toFixed(3)}};
  }
  if(closed){if(kind==='outline'||kind==='profile')openLoop();else{nodes.push(Object.assign({},nodes[0],{ho:null}));nodes[0]=Object.assign({},nodes[0],{hi:null});closed=false;}}
  const f=nodes[0], l=nodes[nodes.length-1], b=box(), W=(b.x1-b.x0)||1, H=(b.y1-b.y0)||1;
  if(kind==='top'){
    if(f.x>l.x) nodes=reversePath(nodes);
    const a=nodes[0], z=nodes[nodes.length-1], w=(z.x-a.x)||W, base=Math.min(a.y,z.y), rise=(b.y1-base)>1e-6?(b.y1-base):1;
    return {nodes:tfNodes(nodes,p=>V((p.x-a.x)/w,(p.y-base)/rise),v=>V(v.x/w,v.y/rise)),def:{w:+w.toFixed(3),rise:+(b.y1-base).toFixed(3)}};
  }
  if(kind==='side'){
    if(f.y>l.y) nodes=reversePath(nodes);
    const a=nodes[0], z=nodes[nodes.length-1], hh=(z.y-a.y)||H, sg=drawnFor==='left'?-1:1, dev=Math.max(...sample().map(p=>Math.abs(p.x-a.x))), amt=dev>1e-6?dev:1;
    return {nodes:tfNodes(nodes,p=>V(sg*(p.x-a.x)/amt,(p.y-a.y)/hh),v=>V(sg*v.x/amt,v.y/hh)),def:{amt:+dev.toFixed(3),h:+hh.toFixed(3)},noAmount:dev<=1e-6};
  }
  if(kind==='corner'){
    const mx=(drawnFor==='tl'||drawnFor==='bl')?-1:1, my=(drawnFor==='bl'||drawnFor==='br')?-1:1;
    nodes=tfNodes(nodes,p=>V(mx*p.x,my*p.y),v=>V(mx*v.x,my*v.y)); const c=box(), w=(c.x1-c.x0)||1, d=(c.y1-c.y0)||1;
    nodes=tfNodes(nodes,p=>V((c.x1-p.x)/w,(c.y1-p.y)/d),v=>V(-v.x/w,-v.y/d));
    if(dist(V(nodes[0].x,nodes[0].y),V(0,1))>dist(V(nodes[nodes.length-1].x,nodes[nodes.length-1].y),V(0,1))) nodes=reversePath(nodes);
    nodes[0].x=0;nodes[0].y=1;nodes[nodes.length-1].x=1;nodes[nodes.length-1].y=0;
    return {nodes,def:{w:+w.toFixed(3),h:+d.toFixed(3),d:+d.toFixed(3)},sizing:'wd'};
  }
  if(kind==='edge') return {nodes:tfNodes(nodes,p=>V((p.x-b.x0)/W,(b.y1-p.y)/H),v=>V(v.x/W,-v.y/H)),def:{w:+W.toFixed(3),h:+H.toFixed(3)}};
  /* outline and end profile: from the left end of the bottom, over the top, to the right end */
  if(nodes[0].x>nodes[nodes.length-1].x) nodes=reversePath(nodes);
  else if(Math.abs(nodes[0].x-nodes[nodes.length-1].x)<1e-9){let ar=0;const s=sample();for(let i=0;i<s.length-1;i++)ar+=s[i].x*s[i+1].y-s[i+1].x*s[i].y;if(ar>0)nodes=reversePath(nodes);}
  nodes=tfNodes(nodes,p=>V((p.x-b.x0)/W,(p.y-b.y0)/H),v=>V(v.x/W,v.y/H));
  nodes[0].y=0; nodes[nodes.length-1].y=0;
  if(kind==='profile'){nodes[0].x=0;nodes[nodes.length-1].x=1;}
  return {nodes,def:{w:+W.toFixed(3),h:+H.toFixed(3)}};
}
const UPKINDS=[['top','Top Shape'],['side','Side Shape'],['corner','Corner'],['edge','Edge (cross-section)'],['profile','End Profile'],['extra','Extra'],['outline','Shape (whole outline)']];
const UNITS=[['in','Inches'],['mm','Millimetres'],['cm','Centimetres'],['ft','Feet'],['pt','Points (72 per inch)'],['px','Pixels (96 per inch)']];
/* the outline exactly as drawn, at true proportions, with its start and end marked */
function asDrawn(nodes,closed,w,hh){
  const pts=sampleNodes(closed?nodes.concat([Object.assign({},nodes[0],{ho:null})]):nodes,p=>V(p.x,-p.y)), xs=pts.map(p=>p.x), ys=pts.map(p=>p.y);
  const x0=Math.min(...xs),x1=Math.max(...xs),y0=Math.min(...ys),y1=Math.max(...ys), bw=Math.max(x1-x0,1e-6), bh=Math.max(y1-y0,1e-6), pad=26, sc=Math.min((w-pad*2)/bw,(hh-pad*2)/bh);
  const ox=(w-bw*sc)/2-x0*sc, oy=(hh-bh*sc)/2-y0*sc, Q=p=>`${(p.x*sc+ox).toFixed(1)},${(p.y*sc+oy).toFixed(1)}`, a=pts[0], z=pts[pts.length-1];
  return `<svg viewBox="0 0 ${w} ${hh}" role="img" aria-label="The outline as drawn"><rect x="${(x0*sc+ox).toFixed(1)}" y="${(y0*sc+oy).toFixed(1)}" width="${(bw*sc).toFixed(1)}" height="${(bh*sc).toFixed(1)}" fill="none" stroke="var(--grid)" stroke-dasharray="4 3"/>
    <path d="M${pts.map(Q).join('L')}${closed?'Z':''}" fill="${closed?'var(--mb-100)':'none'}" stroke="var(--pen)" stroke-width="2" stroke-linejoin="round"/>
    ${closed?'':`<circle cx="${Q(a).split(',')[0]}" cy="${Q(a).split(',')[1]}" r="5" fill="var(--pen)"/><circle cx="${Q(z).split(',')[0]}" cy="${Q(z).split(',')[1]}" r="5" fill="var(--node)" stroke="var(--pen)" stroke-width="2"/>`}
    <text x="${w/2}" y="${hh-6}" text-anchor="middle" font-size="12" fill="var(--muted)" font-family="var(--mono)">${fmtIn(+bw.toFixed(2))} wide</text>
    <text x="8" y="${hh/2}" font-size="12" fill="var(--muted)" font-family="var(--mono)" transform="rotate(-90 12 ${hh/2})" text-anchor="middle">${fmtIn(+bh.toFixed(2))} tall</text></svg>`;
}
/* the uploaded shape on a plain sample tablet, so its fit can be judged before it is saved */
function samplePiece(svg,t){
  const keep=LIVE.P, id='job:preview';
  try{
    const p=newPiece('tablet'), d=t.def||{}; LIVE.P=null; jobTypes[id]=Object.assign({},t,{id});
    if(t.kind==='top'){p.top=id;p.rise=d.rise>0?Math.min(d.rise,16):4;if(d.w>0)p.dims.length=Math.min(MAXDIM,Math.max(12,Math.round(d.w)));}
    else if(t.kind==='side'){p.leftType=id;p.leftAmt=d.amt>0?d.amt:1;if(d.h>0)p.dims.height=Math.min(MAXDIM,Math.max(12,Math.round(d.h)+p.rise));}
    else if(t.kind==='corner'){p.corners.tl.type=id;p.corners.tl.w=d.w||2;p.corners.tl.d=d.d||d.h||2;p.corners.tl.r=d.w||2;}
    else if(t.kind==='outline'){p.outlineMode='special';p.outline=id;if(d.w>0){p.dims.length=Math.min(MAXDIM,Math.round(d.w));p.dims.height=Math.min(MAXDIM,Math.round(d.h||d.w));}}
    else if(t.kind==='extra'){p.extras=[{uid:'pv',type:id,x:18,y:11,w:Math.min(d.w||8,24),h:Math.min(d.h||8,16)}];}
    else return false;
    LIVE.P=p; const e=eff(), parts=buildParts(e); ensureFaces(parts); drawFront(eff(),buildParts(eff()),svg); return true;
  }catch(err){return false;}
  finally{LIVE.P=keep;delete jobTypes[id];}
}
function openUpload(kind0){
  const dlg=$('#dlg'), st={kind:kind0||'top',unit:'in',name:'',drawnFor:'',group:'',set:'',tags:'',items:[],appl:null,flip:true,place:'inset',inset:1,depth:'through',recess:0.5,rot:0,mirror:false,parsed:null,err:'',file:null,result:null};
  const close=()=>{dlg.classList.remove('wide');dlg.close();};
  dlg.addEventListener('close',()=>dlg.classList.remove('wide'),{once:true});
  const read=file=>{
    if(!file) return; const rd=new FileReader();
    rd.onload=()=>{
      try{const txt=String(rd.result), isSvg=/<svg[\s>]/i.test(txt), p=isSvg?parseSVG(txt):parseDXF(txt), ch=chainSegs(p.segs);
        st.parsed=ch;st.unit=p.unit;st.err='';st.rot=0;st.mirror=false;st.file={name:file.name,kind:isSvg?'SVG':'DXF',size:file.size};
        if(!st.name)st.name=file.name.replace(/\.[^.]+$/,'').replace(/[_-]+/g,' ');}
      catch(err){st.parsed=null;st.file=null;st.err=err&&err.message?err.message:'This file could not be read.';}
      draw();};
    rd.readAsText(file);
  };
  const sel=(k,opts,redraw)=>h('select',{value:st[k],onchange:ev=>{st[k]=ev.target.value;if(redraw)draw();}},opts.map(o=>h('option',{value:o[0]},o[1])));
  const txt=(k,ph)=>h('input',{type:'text',value:st[k],placeholder:ph,oninput:ev=>{st[k]=ev.target.value;}});
  const num=k=>h('input',{type:'number',step:0.25,min:0,value:st[k],oninput:ev=>{st[k]=parseFloat(ev.target.value)||0;}});
  const draw=()=>{
    dlg.innerHTML=''; let src=null, info='', fit=true;
    const df=st.drawnFor||(DRAWN[st.kind]?DRAWN[st.kind][0][0]:''); st.result=null;
    if(st.parsed){
      const sc=UNIT[st.unit]||1, rot=p=>{let q=V(p.x,p.y);for(let i=0;i<st.rot;i++)q=V(-q.y,q.x);return st.mirror?V(-q.x,q.y):q;};
      src=tfNodes(st.parsed.nodes,p=>{const q=rot(p);return V(q.x*sc,q.y*sc);},v=>{const q=rot(v);return V(q.x*sc,q.y*sc);});
      try{st.result=normalizeUpload(st.kind,src,st.parsed.closed,df);}catch(err){st.result=null;fit=false;}
      if(st.result){const d=st.result.def;info=st.kind==='top'?`${fmtIn(d.w)} shoulder to shoulder, ${fmtIn(d.rise)} rise.`:st.kind==='side'?`${fmtIn(d.h)} tall, ${fmtIn(d.amt)} of taper or bow.`:`${fmtIn(d.w)} × ${fmtIn(d.h)}.`;}
    }
    const mem=memberOf(st.group), sizeNote=!st.group?'No finishing type, so any piece using this shape goes out as a request for quote.':mem?({stretch:'This finishing type stretches to fit the piece.',fixed:'This finishing type is one size, as drawn.',sizes:`This finishing type comes in a choice of sizes: ${(mem.sizes||[]).map(sizeLabel).join(', ')||'none set yet'}.`})[mem.sizing]:'';
    const pvA=h('div',{class:'pv'},h('h3',{style:'margin:0 0 6px',text:'As Drawn'})), pvB=h('div',{class:'pv'},h('h3',{style:'margin:0 0 6px',text:'On a Sample Tablet'}));
    if(src){const box=h('div');box.innerHTML=asDrawn(src,st.parsed.closed,520,210);ap(pvA,box,
        h('div',{class:'sub',text:(st.parsed.closed?'A closed outline. ':'An open line, drawn from the solid dot to the hollow dot. ')+info+` ${st.parsed.nodes.length} points, copied from the file with their curves.`+(st.parsed.parts>1?` The file held ${st.parsed.parts} separate outlines, so the longest was used.`:'')+(fit?'':' It could not be fitted to this category.')}),
        h('div',{style:'display:flex;gap:8px;margin-top:8px'},h('button',{type:'button',onclick:()=>{st.rot=(st.rot+1)%4;draw();}},'Rotate'),h('button',{type:'button',onclick:()=>{st.mirror=!st.mirror;draw();}},'Mirror')));}
    else ap(pvA,h('div',{class:'pv-empty',text:'Choose a file to see its outline here, with its real size.'}));
    if(st.result){const sv=document.createElementNS('http://www.w3.org/2000/svg','svg');ap(pvB,sv);
      if(!samplePiece(sv,{kind:st.kind,name:'Preview',nodes:st.result.nodes,sizing:st.result.sizing||null,def:st.result.def,noAmount:!!st.result.noAmount,group:'',depth:st.depth,place:'any'})){sv.remove();ap(pvB,h('div',{class:'pv-empty',text:st.kind==='edge'||st.kind==='profile'?'Edges and end profiles are checked on the End view after upload.':'This shape could not be shown on a sample piece.'}));}}
    else ap(pvB,h('div',{class:'pv-empty',text:'The shape appears here on a plain tablet so you can judge the fit.'}));
    const drop=h('label',{class:'drop'},h('input',{type:'file',accept:'.dxf,.svg,image/svg+xml','aria-label':'Shape file',style:'display:none',onchange:ev=>read(ev.target.files[0])}),
      h('strong',{text:st.file?st.file.name:'Drop a DXF or SVG here, or choose a file'}),
      h('small',{text:st.file?`${st.file.kind} file, ${Math.max(1,Math.round(st.file.size/1024))} KB. Choose another to replace it.`:'One shape or outline per file, drawn at real size.'}));
    drop.addEventListener('dragover',ev=>{ev.preventDefault();drop.classList.add('over');});
    drop.addEventListener('dragleave',()=>drop.classList.remove('over'));
    drop.addEventListener('drop',ev=>{ev.preventDefault();drop.classList.remove('over');read(ev.dataTransfer.files[0]);});
    const applOpts=APPL[st.kind]||null; if(applOpts&&!st.appl) st.appl=applOpts.map(o=>o[0]);
    const left=h('div',{class:'up-left'},h('h2',{style:'margin:0;font-size:16px;color:var(--heading)',text:'Upload a Shape'}),drop,st.err?h('div',{class:'banner',style:'margin:0',text:st.err}):null,pvA,pvB);
    const right=h('div',{class:'up-right'},
      h('section',null,h('h2',{text:'1. File'}),row('File Units',sel('unit',UNITS,true)),h('div',{class:'sub',text:'Check the size under As Drawn. If it is wrong, the units are wrong.'})),
      h('section',null,h('h2',{text:'2. Name and Library'}),row('Name',txt('name','Shape name')),row('Category',h('select',{value:st.kind,onchange:ev=>{st.kind=ev.target.value;st.drawnFor='';st.group='';st.appl=null;st.items=[];draw();}},UPKINDS.map(k=>h('option',{value:k[0]},k[1])))),
        row('Group',txt('set',SET_DEFAULT[st.kind])),row('Tags',txt('tags','Commas between tags'))),
      h('section',null,h('h2',{text:'3. Where It Fits'}),
        row('Applicable To',multiPick(itemsFor(st.kind),()=>st.items,a=>{st.items=a;},{all:'All item types',label:'Applicable to item types'})),
        h('div',{class:'sub',text:'The item types this shape can be added to. Only item types that can take this category are listed.'}),
        DRAWN[st.kind]?row('Drawn For',h('select',{value:df,onchange:ev=>{st.drawnFor=ev.target.value;draw();}},DRAWN[st.kind].map(k=>h('option',{value:k[0]},k[1])))):null,
        applOpts?row('Fits On',h('div',{style:'display:flex;flex-wrap:wrap;gap:4px 12px'},applOpts.map(o=>h('label',{class:'check',style:'margin:0'},h('input',{type:'checkbox',checked:(st.appl||[]).includes(o[0]),onchange:ev=>{const a=new Set(st.appl||[]);if(ev.target.checked)a.add(o[0]);else a.delete(o[0]);st.appl=[...a];}}),o[1])))):null,
        ['extra','edge','profile'].includes(st.kind)?null:row('Can Be Flipped',h('select',{value:st.flip?'yes':'no',onchange:ev=>{st.flip=ev.target.value==='yes';}},h('option',{value:'yes'},'Yes, the system flips it'),h('option',{value:'no'},'No, only as drawn')))),
      h('section',null,h('h2',{text:'4. Size and Price'}),row('Finishing Type',h('select',{value:st.group,onchange:ev=>{st.group=ev.target.value;draw();}},[['','Priced in DeepCarve']].concat(groupsFor(st.kind).filter(x=>x[0])).map(k=>h('option',{value:k[0]},k[1])))),
        h('div',{class:'sub',text:sizeNote}),h('div',{class:'sub',text:'Finishing types, their sizes and their prices are set under Admin.'})),
      st.kind==='extra'?h('section',null,h('h2',{text:'5. Placement and Depth'}),
        row('Placement',sel('place',[['any','Anywhere on the face'],['inset','A set distance in from the edge'],['edge','On an edge only'],['corner','On a corner only']],true)),
        st.place==='inset'?row('From Edge',num('inset')):null,
        row('Depth',sel('depth',[['through','Cut all the way through'],['recess','Recessed'],['surface','Surface only']],true)),
        st.depth==='recess'?row('Recess Depth',num('recess')):null):null,
      h('div',{class:'up-foot'},h('span',{class:'sub',id:'dlgNote',style:'margin:0 auto 0 0',text:'New shapes go straight into the shared Shape Builder folder.'}),h('button',{type:'button',onclick:close},'Cancel'),
        h('button',{type:'button',class:'primary',disabled:!st.result,onclick:async()=>{
          if(!st.name.trim()){$('#dlgNote').textContent='Give the shape a name first.';return;}
          const r=st.result;
          const t={kind:st.kind,name:st.name.trim().slice(0,60),nodes:r.nodes,sizing:r.sizing||null,group:st.group,add:0,def:r.def,noAmount:!!r.noAmount,drawnFor:df,appl:st.appl||[],items:st.items||[],flip:st.flip,status:'approved',ver:1,lineage:'',
            set:st.set.trim(),tags:st.tags.split(',').map(x=>x.trim()).filter(Boolean),place:st.place,inset:st.inset,depth:st.depth,recess:st.depth==='recess'?st.recess:0};
          try{await storeSet('types',null,encodeType(t));close();LIB.msg=`“${t.name}” was added to the library.`;LIB.cat=catOf(t);refresh(true);}
          catch(err){$('#dlgNote').textContent=errText(err,'The shape could not be saved.');}
        }},'Add to Library')));
    ap(dlg,h('div',{class:'up'},left,right));
  };
  dlg.classList.add('wide'); draw(); dlg.showModal();
}
return {openUpload};
};
})();
