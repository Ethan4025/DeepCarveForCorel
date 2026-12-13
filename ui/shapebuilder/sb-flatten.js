/* DeepCarve Shape Builder: laying a curved or sloping surface flat for the engraving export.
 * Moved out of sb-app.js on 2026-12-07 with no change to the code (tech debt F20). Each SB.<name> below is called by sb-app.js
 * where the code used to be, with the names it uses from the builder; it gives back the names the rest of the builder uses.
 * Loaded before sb-app.js (shapebuilder.html). */
(function(){
'use strict';
const SB=window.SB=window.SB||{};

/* owner, 2026-12-10 ("the new tops are not exporting their faces and is not then allowing engraving"): the faces of a crown
   top (ridge, apex; sb-app.js crownOf), one list for the 3D view (sb-3d.js crownGeo) and for laying them flat (facetsOf
   below), so a face page and its slope on the stone are the same face under the same key.
   owner, 2026-12-10 ("wouldn't it need a front and side profile?"): a crown top has two drawn lines. The front profile
   (cr.sil) is the top seen from the front; the side profile (cr.side) is the top seen from the end, from the front edge
   over the top to the back edge. The top is the LOWER of the two at every point: height(x, z) = R * min(front(x), side(z)).
   A crown with no side profile falls straight from the middle of the thickness to both edges, as it always did.
     t_front, t_back   where the side profile is the lower one: the slope from the front edge up to the highest line of the
                       side profile, and the one from the back edge up to it. One flat face under a straight side line; under
                       a bent or curved one it is unrolled (its page is as tall as the line is long).
     t_left, t_right   where the front profile is the lower one, on each side of its highest point: the hip of an apex or
                       a ridge top, a curved strip under a curved front line, and the upright end of a top that does not
                       come down to the shoulder at that end.
     t_flat            the level strip on top, where both profiles are at full rise (a ridge front line with a side
                       profile that is flat in the middle). Only then; it has its own page.
   All of them carry the finish of the Top (one finish, priced once). cr: {R, sil:[{x,s}], side:[{x,s}] | null, xa, xb};
   zF, zB: the front and the back edge. Points are [x along the length, height over the shoulder, z].
   -> [{tag, name, quads:[{p:[points], up}], flat:{A,B,zT} | null, dev:{A,B,len,zT,cells} | null, strips:[{A,B}], caps:[{pts, side}]}]
      quads: the face for the 3D view, flat pieces cut exactly along the lines where the two profiles meet. flat: a slope
      under a straight side line, its edge line A and its upper line B. dev: a slope under a bent side line, unrolled (B and
      cells carry the length along the line). strips: a hip, between its front line A and its back line B. caps: an upright
      end, side -1 the left, 1 the right. */
SB.CROWN_FACES=[['t_front','Top Front Slope'],['t_back','Top Back Slope'],['t_left','Top Left Slope'],['t_right','Top Right Slope'],['t_flat','Top Flat']];
SB.crownTag=tag=>SB.CROWN_FACES.some(f=>f[0]===tag);
/* the side profile across the thickness: [{z, t}] from the front edge (zF) to the back edge (zB), t 0 at both edges, rising
   to 1 and falling again; m1, m2: the first and the last point at full rise. The middle of the drawing (x 0.5) is the
   middle of the stone's thickness, so an edge on the front only does not move the ridge. A side that does not come down to
   the shoulder at an edge stands upright there; a dip in it is filled level (the top is cut from above). */
SB.crownSide=function(cr,zF,zB){
  const c01=v=>Math.max(0,Math.min(1,+v||0)), tri=()=>[{u:0,t:0},{u:0.5,t:1},{u:1,t:0}];
  let g=Array.isArray(cr.side)&&cr.side.length>1?cr.side.map(q=>({u:c01(q.x),t:c01(q.s)})):tri();
  let top=Math.max(...g.map(q=>q.t)); if(!(top>1e-6)){g=tri();top=1;}
  g.forEach((q,i)=>{q.t=q.t/top>1-1e-9?1:q.t/top;if(i)q.u=Math.max(q.u,g[i-1].u);});
  g[0].u=0; g[g.length-1].u=1;
  let m1=g.findIndex(q=>q.t===1), m2=g.length-1; while(g[m2].t!==1) m2--;
  for(let i=1;i<m1;i++) g[i].t=Math.max(g[i].t,g[i-1].t);
  for(let i=g.length-2;i>m2;i--) g[i].t=Math.max(g[i].t,g[i+1].t);
  for(let i=m1;i<=m2;i++) g[i].t=1;
  let pts=g.map(q=>({z:q.u<=0.5?zF*(1-2*q.u):zB*(2*q.u-1),t:q.t}));
  if(pts[0].t>1e-9) pts.unshift({z:zF,t:0});
  if(pts[pts.length-1].t>1e-9) pts.push({z:zB,t:0});
  pts=pts.filter((p,i)=>!i||Math.abs(p.z-pts[i-1].z)>1e-9||Math.abs(p.t-pts[i-1].t)>1e-9);
  m1=pts.findIndex(p=>p.t===1); m2=pts.length-1; while(pts[m2].t!==1) m2--;
  return {pts,m1,m2};
};
SB.crownFaces=function(cr,zF,zB){
  const S=cr.sil||[], R=cr.R, n=S.length, E=1e-9, X=x=>cr.xa+(cr.xb-cr.xa)*x, out=SB.CROWN_FACES.map(f=>({tag:f[0],name:f[1],quads:[],flat:null,dev:null,strips:[],caps:[]})), F=tag=>out.find(o=>o.tag===tag);
  if(n<2||!(R>0)||Math.abs(zF-zB)<1e-6) return [];
  const G=SB.crownSide(cr,zF,zB), P=G.pts, d3=(p,q)=>Math.hypot(p[0]-q[0],p[1]-q[1],p[2]-q[2]);
  /* each flank of the side profile from its edge up to the top, with the length along it (a) */
  const flank=a=>{let d=0;return a.map((p,i)=>{if(i)d+=Math.hypot(p.z-a[i-1].z,(p.t-a[i-1].t)*R);return {z:p.z,t:p.t,a:d};});};
  const FF=flank(P.slice(0,G.m1+1)), FB=flank(P.slice(G.m2).reverse());
  /* where a flank reaches the level s. On a level step of the flank: its outer end, or (above) its inner end, which is
     where the front line is when it goes on up from there */
  const at=(fl,s,above)=>{
    const m=fl.length-1, mix=(p,q,k)=>({z:p.z+(q.z-p.z)*k,a:p.a+(q.a-p.a)*k}); let j;
    if(above){j=m;while(j>0&&fl[j].t>s+E)j--;return j===m?fl[m]:mix(fl[j],fl[j+1],Math.max(0,Math.min(1,(s-fl[j].t)/(fl[j+1].t-fl[j].t))));}
    j=0;while(j<m&&fl[j].t<s-E)j++;return j===0?fl[0]:mix(fl[j-1],fl[j],Math.max(0,Math.min(1,(s-fl[j-1].t)/(fl[j].t-fl[j-1].t))));
  };
  /* the front line in pieces: each of its segments, cut where it crosses the level of a point of the side profile, so the
     line where the two profiles meet is straight over every piece. An end that does not come down to the shoulder is an
     upright piece from the shoulder up to it (tag: its face) */
  const lv=[...new Set(FF.concat(FB).map(p=>p.t))].filter(t=>t>E&&t<1-E), pieces=[];
  const seg=(a,b,tag)=>{
    const ds=b.s-a.s, lo=Math.min(a.s,b.s), hi=Math.max(a.s,b.s), cuts=[0].concat(lv.filter(t=>t>lo+E&&t<hi-E).map(t=>(t-a.s)/ds).sort((x,y)=>x-y),[1]);
    for(let i=0;i<cuts.length-1;i++){
      const s0=a.s+ds*cuts[i], s1=a.s+ds*cuts[i+1], x0=a.x+(b.x-a.x)*cuts[i], x1=a.x+(b.x-a.x)*cuts[i+1], u0=s1>s0+E, u1=s0>s1+E;
      pieces.push({x0,x1,s0,s1,F0:at(FF,s0,u0),B0:at(FB,s0,u0),F1:at(FF,s1,u1),B1:at(FB,s1,u1),tag:tag||null,face:null});
    }
  };
  const Sc=S.map(q=>({x:q.x,s:Math.max(0,Math.min(1,q.s))}));
  if(Sc[0].s>1e-6) seg({x:Sc[0].x,s:0},Sc[0],'t_left');
  for(let k=0;k<n-1;k++) seg(Sc[k],Sc[k+1]);
  if(Sc[n-1].s>1e-6) seg(Sc[n-1],{x:Sc[n-1].x,s:0},'t_right');
  const real=pieces.filter(pc=>!pc.tag);
  /* the slopes: from the edge (A) up to the line where the side profile meets the front profile (B: x, height, z, length
     along the side line) */
  [['t_front',zF,FF,'F'],['t_back',zB,FB,'B']].forEach(([tag,zE,fl,key])=>{
    if(Math.abs(zE)<1e-6) return;
    const B=[]; real.forEach(pc=>[[pc.x0,pc.s0,pc[key+'0']],[pc.x1,pc.s1,pc[key+'1']]].forEach(([x,s,w])=>{const q=[X(x),s*R,w.z,w.a], l=B[B.length-1];if(!l||d3(l,q)>E||Math.abs(l[3]-q[3])>E)B.push(q);}));
    const A=S.map(q=>[X(q.x),0,zE]), zT=fl[fl.length-1].z;
    if(fl.length===2) F(tag).flat={A,B,zT}; else F(tag).dev={A,B,zT,len:fl[fl.length-1].a,cells:[]};
  });
  /* between the slopes: runs of the front line, cut where the two slopes meet (the ridge, s = 1), where the level strip on
     top begins and ends, and at a level step of the side profile. A run that climbs to the right is on the left of the
     ridge, one that falls is on the right; a level one goes by where it is, and the one at full rise is the Top Flat */
  const mid=(cr.xa+cr.xb)/2, top=s=>s>1-E, st=(x,s,f,b)=>({x,s,A:[X(x),s*R,f.z],B:[X(x),s*R,b.z],w:Math.abs(f.z-b.z)>1e-6});
  let run=null, runFlat=false, runP=[];
  const close=()=>{if(run&&run.length>1){if(!run[0].w)run.reverse();/* its wide end first */const xs=run.map(q=>q.A[0]), up=(run[0].x<=run[run.length-1].x?1:-1)*(run[run.length-1].s-run[0].s), tag=runFlat?'t_flat':up>1e-6?'t_left':up<-1e-6?'t_right':(Math.min(...xs)+Math.max(...xs))/2<=mid?'t_left':'t_right';
    F(tag).strips.push({A:run.map(q=>q.A),B:run.map(q=>q.B)}); runP.forEach(pc=>{pc.face=tag;});}run=null;runP=[];};
  real.forEach(pc=>{
    const a=st(pc.x0,pc.s0,pc.F0,pc.B0), b=st(pc.x1,pc.s1,pc.F1,pc.B1), lvl=top(pc.s0)&&top(pc.s1);
    if(!a.w&&!b.w){close();return;}
    if(run){const l=run[run.length-1];if(d3(l.A,a.A)>E||d3(l.B,a.B)>E||(top(pc.s0)&&!(runFlat&&lvl))||(runFlat&&!lvl))close();}
    if(!run){run=[a];runFlat=lvl;} run.push(b); runP.push(pc); if(!b.w) close();
  });
  close();
  /* an end that does not come down to the shoulder is closed with an upright end: the side profile up to that height */
  [[Sc[0],-1,'t_left'],[Sc[n-1],1,'t_right']].forEach(([q,side,tag])=>{
    if(q.s<1e-6) return; const x=X(q.x), pts=[];
    P.forEach((p,i)=>{if(p.t<=q.s+E)pts.push([x,p.t*R,p.z]);const nx=P[i+1];if(nx&&((p.t<q.s-E&&nx.t>q.s+E)||(p.t>q.s+E&&nx.t<q.s-E)))pts.push([x,q.s*R,p.z+(nx.z-p.z)*(q.s-p.t)/(nx.t-p.t)]);});
    F(tag).caps.push({pts,side});
  });
  /* the 3D faces, every one flat, cut exactly along the lines where the two profiles meet; together they close the top.
     Under the front profile (a hip, an upright end, the level strip): over each piece of the front line, what lies between
     the front and the back meeting line */
  const flatArea=p=>{let x=0,y=0,z=0;p.forEach((a,i)=>{const b=p[(i+1)%p.length];x+=(a[1]-b[1])*(a[2]+b[2]);y+=(a[2]-b[2])*(a[0]+b[0]);z+=(a[0]-b[0])*(a[1]+b[1]);});return Math.hypot(x,y,z)/2;};
  pieces.forEach(pc=>{
    const x0=X(pc.x0), x1=X(pc.x1), p3=[[x0,pc.s0*R,pc.F0.z],[x1,pc.s1*R,pc.F1.z],[x1,pc.s1*R,pc.B1.z],[x0,pc.s0*R,pc.B0.z]];
    if(flatArea(p3)>1e-10) F(pc.tag||pc.face||'t_left').quads.push({p:p3,up:[pc.s1>pc.s0?-0.001:0.001,1,0]});
  });
  /* under the side profile (a slope): each straight segment of the side line runs along the length as one flat band. Over a
     piece of the front line that is higher than the segment the band is whole (whole pieces in a row are one rectangle);
     over a piece that crosses its heights it is cut along the meeting line, which is straight there */
  const C4=[[0,0],[1,0],[1,1],[0,1]];
  for(let j=0;j<P.length-1;j++){
    if(j>=G.m1&&j<G.m2) continue;
    const a=P[j], b=P[j+1], front=j<G.m1, f=F(front?'t_front':'t_back'), z=q=>a.z+(b.z-a.z)*q, arc=k=>front?FF[k].a:FB[P.length-1-k].a, ar=q=>arc(j)+(arc(j+1)-arc(j))*q; let band=null;
    const emit=(uv,xa,xb)=>{const x=p=>X(xa+(xb-xa)*p), p3=uv.map(c=>[x(c[0]),R*(a.t+(b.t-a.t)*c[1]),z(c[1])]);
      if(uv.length>2&&flatArea(p3)>1e-10){f.quads.push({p:p3,up:[0,1,front?0.001:-0.001]});if(f.dev)f.dev.cells.push({p2:uv.map(c=>[x(c[0]),ar(c[1])]),p3});}};
    const flush=()=>{if(band)emit(C4,band[0],band[1]);band=null;};
    real.forEach(pc=>{
      if(Math.abs(pc.x1-pc.x0)<1e-12) return;
      const d=[pc.s0-a.t,pc.s1-a.t,pc.s1-b.t,pc.s0-b.t]; if(!d.some(v=>v>E)){flush();return;}
      if(d.every(v=>v>=-E)){if(band&&Math.abs(band[1]-pc.x0)<1e-12)band[1]=pc.x1;else{flush();band=[pc.x0,pc.x1];}return;}
      flush();
      const uv=[]; for(let i=0;i<4;i++){const c=C4[i],e=C4[(i+1)%4],dc=d[i],de=d[(i+1)%4];if(dc>=-E)uv.push(c);if((dc>E&&de<-E)||(dc<-E&&de>E)){const k=dc/(dc-de);uv.push([c[0]+(e[0]-c[0])*k,c[1]+(e[1]-c[1])*k]);}}
      emit(uv,pc.x0,pc.x1);
    });
    flush();
  }
  return out.filter(f=>f.quads.length);
};

/* owner, 2026-12-10: a Notch cuts the top in two, and the crown with it. Each piece of the top carries its own length of
   the crown, cut upright where the notch is (the crown used to be put on one piece only and drawn once per piece: the
   same faces twice over half the top, nothing over the other half).
   crownCut: the crown cr between a and b along the length -> {R, y0, xa, xb, sil}, the same line with its ends at a and b.
   crownPart: the piece of the crown that sits on the outline points p (a piece of the top), or null. */
SB.crownCut=function(cr,a,b){
  const S=cr.sil||[], span=(cr.xb-cr.xa)||1, u0=Math.max(0,(a-cr.xa)/span), u1=Math.min(1,(b-cr.xa)/span), out={R:cr.R,y0:cr.y0,xa:a,xb:b,sil:S,side:cr.side||null};
  if(u0<1e-9&&u1>1-1e-9||!(u1-u0>1e-9)||S.length<2) return out;
  const at=u=>{for(let k=1;k<S.length;k++){if(u<=S[k].x+1e-12||k===S.length-1){const p=S[k-1],q=S[k],t=q.x-p.x>1e-12?Math.max(0,Math.min(1,(u-p.x)/(q.x-p.x))):0;return p.s+(q.s-p.s)*t;}}return 0;};
  out.sil=[{x:0,s:at(u0)}].concat(S.filter(q=>q.x>u0+1e-9&&q.x<u1-1e-9).map(q=>({x:(q.x-u0)/(u1-u0),s:q.s})),[{x:1,s:at(u1)}]);
  return out;
};
SB.crownPart=function(cr,p){
  if(!cr||!p||!p.length) return null; let a=1e9,b=-1e9; p.forEach(q=>{a=Math.min(a,q.x);b=Math.max(b,q.x);});
  return (cr.parts||[cr]).find(c=>Math.abs(c.xa-a)<1e-4&&Math.abs(c.xb-b)<1e-4)||null;
};

SB.makeFlatten=function({V,add,sub,mul,dist,norm,itemOf,joinPts,edgeTitle,capRing,ringCurve,engravable,surfaceInfo,layoutFacet}){
/* ---------- laying a surface flat ----------
   A curved or sloping surface is handled as a strip between two edge lines (A and B), cut into narrow quads at the
   points of the curve. Every quad is flat, so its true edge lengths can be measured in 3D: d = sqrt(dx^2 + dy^2 + dz^2).
   The quads are then set down one after another on the page so that every one of those lengths is kept.
   The laid-flat length of a curved side is therefore the length along the curve, the sum of sqrt(dx^2 + dy^2) over its
   points, which is longer than the straight size.                                                                     */
const d3=(p,q)=>Math.hypot(p[0]-q[0],p[1]-q[1],p[2]-q[2]);
function unroll(A,B){
  const a=[V(0,0)], b=[V(0,d3(A[0],B[0]))];
  /* the point r1 from p1 and r2 from p2, on the far side of the line p1-p2 from ref (or to the right when there is none) */
  /* refs: the points to go by, nearest first; one on the line itself is passed over (owner, 2026-12-10 (review): a step
     across the strip, where a band below the polish ends, puts the point before on the line) */
  const place=(p1,p2,r1,r2,refs)=>{
    const dd=dist(p1,p2); if(dd<1e-9) return V(p1.x+r1,p1.y);
    const x=(r1*r1-r2*r2+dd*dd)/(2*dd), hh=Math.sqrt(Math.max(0,r1*r1-x*x)), ux=(p2.x-p1.x)/dd, uy=(p2.y-p1.y)/dd;
    const c1=V(p1.x+ux*x-uy*hh,p1.y+uy*x+ux*hh), c2=V(p1.x+ux*x+uy*hh,p1.y+uy*x-ux*hh);
    const sd=q=>ux*(q.y-p1.y)-uy*(q.x-p1.x), ref=(refs||[]).find(q=>q&&Math.abs(sd(q))>=1e-9);
    if(!ref) return c2;
    return sd(c1)*sd(ref)<=0?c1:c2;
  };
  const back=i=>{const o=[];for(let j=i;j>=0;j--)o.push(a[j],b[j]);return o;};
  for(let i=1;i<A.length;i++){
    const ai=place(a[i-1],b[i-1],d3(A[i-1],A[i]),d3(B[i-1],A[i]),i>1?back(i-2):null);
    a.push(ai); b.push(place(b[i-1],ai,d3(B[i-1],B[i]),d3(A[i],B[i]),[a[i-1]].concat(back(i-2))));
  }
  return {a,b};
}
/* lay a strip flat and turn it the way it is seen from outside the stone, with up at the top. centre: the middle of the piece.
   widen: for an edge with a rounded section, how much longer the section is than the straight line across it. */
function flatStrip(A,B,centre,widen){
  const n=A.length; if(n<2) return null;
  const u=unroll(A,B); let a=u.a, b=u.b;
  if(widen&&Math.abs(widen-1)>1e-4) b=b.map((q,i)=>add(a[i],mul(sub(q,a[i]),widen)));
  /* how a direction on the stone maps onto the page, taken at the middle of the strip */
  const s3=(p,q)=>[p[0]-q[0],p[1]-q[1],p[2]-q[2]], dot3=(p,q)=>p[0]*q[0]+p[1]*q[1]+p[2]*q[2], cr3=(p,q)=>[p[1]*q[2]-p[2]*q[1],p[2]*q[0]-p[0]*q[2],p[0]*q[1]-p[1]*q[0]], nm3=p=>{const l=Math.hypot(p[0],p[1],p[2])||1;return [p[0]/l,p[1]/l,p[2]/l];};
  /* (a quad with no area, a step across the strip, says nothing about the way it faces: passed over) */
  const flatQuad=m=>d3(A[m],B[m])<1e-6||d3(A[m],A[m+1])<1e-6||Math.hypot(...cr3(s3(B[m],A[m]),s3(A[m+1],A[m])))<1e-9;
  let m=Math.min(n-2,Math.floor((n-1)/2)), tries=0; while(tries++<n&&flatQuad(m)) m=(m+1)%(n-1);
  const e1=s3(B[m],A[m]), e2=s3(A[m+1],A[m]), f1=sub(b[m],a[m]), f2=sub(a[m+1],a[m]);
  let N=nm3(cr3(e1,e2)); const mid=[(A[m][0]+B[m][0])/2,(A[m][1]+B[m][1])/2,(A[m][2]+B[m][2])/2]; if(dot3(N,s3(mid,centre))<0) N=[-N[0],-N[1],-N[2]];
  const g11=dot3(e1,e1),g12=dot3(e1,e2),g22=dot3(e2,e2),det=g11*g22-g12*g12||1e-9;
  const img=v=>{const p1=dot3(v,e1),p2=dot3(v,e2),al=(p1*g22-p2*g12)/det,be=(p2*g11-p1*g12)/det;return V(al*f1.x+be*f2.x,al*f1.y+be*f2.y);};
  /* which way is up on the page, seen from outside the stone:
     - a face that looks mostly forward, back, up or down has the length of the stone running across the page, and its
       upper side (or, for a level top, the back of the stone) at the top;
     - a face that looks mostly sideways (an end, a roof slope, a corner) has its own top at the top, or the back of the
       stone at the top when it is nearly level. */
  let up;
  if(Math.abs(N[0])<0.5){
    const rx=nm3([1-N[0]*N[0],-N[0]*N[1],-N[0]*N[2]]); up=cr3(N,rx); if(up[1]<-1e-6) up=[-up[0],-up[1],-up[2]];
  } else {
    up=Math.abs(N[1])>0.5?(N[1]>0?[0,0,-1]:[0,0,1]):[0,1,0]; const k=dot3(up,N); up=[up[0]-k*N[0],up[1]-k*N[1],up[2]-k*N[2]];
    if(Math.hypot(up[0],up[1],up[2])<0.05){up=[0,1,0];const k2=dot3(up,N);up=[up[0]-k2*N[0],up[1]-k2*N[1],up[2]-k2*N[2]];}
  }
  up=nm3(up); const right=cr3(up,N), U=norm(img(up)), Rt=img(right), perp=V(U.y,-U.x), Rx=(perp.x*Rt.x+perp.y*Rt.y)>=0?perp:V(-perp.x,-perp.y);
  const map=q=>V(q.x*Rx.x+q.y*Rx.y,q.x*U.x+q.y*U.y), poly=a.map(map).concat(b.map(map).reverse());
  /* is the surface really curved? compare the direction each strip faces with the first one */
  let curved=false, n0=null; for(let i=0;i<n-1&&!curved;i++){const c=cr3(s3(B[i],A[i]),s3(A[i+1],A[i])), l=Math.hypot(c[0],c[1],c[2]);if(l<1e-9)continue;const q=[c[0]/l,c[1]/l,c[2]/l];if(!n0)n0=q;else if(Math.abs(dot3(q,n0))<0.9998)curved=true;}
  const a2=a.map(map), b2=b.map(map), quads=[]; for(let i=0;i<n-1;i++) quads.push({p2:[a2[i],b2[i],b2[i+1],a2[i+1]],p3:[A[i],B[i],B[i+1],A[i+1]]});
  if(!curved) return {poly,meta:null,quads,C:centre};
  let straight=0, flat=0; const mids=A.map((p,i)=>[(p[0]+B[i][0])/2,(p[1]+B[i][1])/2,(p[2]+B[i][2])/2]);
  for(let i=1;i<n;i++) flat+=d3(mids[i],mids[i-1]); straight=d3(mids[0],mids[n-1]);
  return {poly,meta:{straight,flat},quads,C:centre};
}
const mirrorX=(poly,w)=>poly.map(p=>V(w-p.x,p.y)).reverse();
/* runs of one edge round a flat end: its outer line (at its depth) and its inner line (on the flat end).
   A border's band (Shell Rock; owner, 2026-12-10) is not an edge to lay flat: it is never engraved and has no face page;
   the face laid flat is the panel inside it. */
function edgeRuns(rows,cap,place){
  const out=[]; let cur=null;
  rows.forEach(r=>{
    if(!(r.has&&r.ed)||r.ed.band){cur=null;return;}
    /* owner, 2026-12-10: an edge that runs part of its side is laid flat only where it runs (each stretch its own run). A
       square end (the edge comes up to full size over a few hundredths, sb-app.js runWidths) is the end of the cut, not
       part of the edge's face: left out, so the edge lays flat square-ended and its true length */
    const n=r.p.length, sp=[], end=i=>(r.m[i]<=1e-9||r.m[i+1]<=1e-9)&&dist(r.p[i],r.p[i+1])<0.05;
    if(r.ed.run&&r.m){for(let i=0;i<n-1;i++){if(!(r.m[i]>1e-9||r.m[i+1]>1e-9)||end(i))continue;const l=sp[sp.length-1];if(l&&l[1]===i)l[1]=i+1;else sp.push([i,i+1]);}}
    else sp.push([0,n-1]);
    if(!sp.length){cur=null;return;}
    sp.forEach(([i0,i1])=>{
      if(i0>0) cur=null;
      const ks=[]; for(let k=i0;k<=i1;k++) ks.push(k);
      const A=ks.map(k=>place(r.o[k],r.D[k])), B=ks.map(k=>place(r.inner[k],0)), X=r.ed.segs?ks.map(k=>ringCurve(r,cap,place,k)):null;
      if(cur&&cur.ed.key===r.ed.key&&d3(cur.A[cur.A.length-1],A[0])<1e-3){cur.A.push(...A.slice(1));cur.B.push(...B.slice(1));if(X)cur.X.push(...X.slice(1));cur.rows.push(r);}
      else{cur={ed:r.ed,A,B,X,rows:[r]};out.push(cur);}
      if(i1<n-1) cur=null;
    });
  });
  out.forEach(run=>{
    let best=null; run.rows.forEach(r=>r.D.forEach((dv,k)=>{if(!best||dv>best.d)best={d:dv,r,k};}));
    const c=ringCurve(best.r,cap,place,best.k); let len=0; for(let i=1;i<c.length;i++)len+=d3(c[i],c[i-1]);
    const chord=d3(c[0],c[c.length-1]); run.widen=chord>1e-6?len/chord:1;
  });
  return out;
}
/* every surface of the piece, laid flat at true size (inches, up is +y) */
function facetsOf(e,parts){
  const out=[], it=itemOf(e.itemType), many=parts.length>1;
  parts.forEach(pt=>{
    const start=out.length;
    const d=pt.dims, L=d.length, W=d.width, H=d.height, C=[0,H/2,0];
    const put=(info,shape,meta)=>{
      if(!shape||!shape.poly||shape.poly.length<3) return;
      let f=out.find(x=>x.key===info.key); if(!f){f=Object.assign({item:it.id,itemName:it.name,partId:pt.id,part:many?pt.name:'',pos:pt.pos||[0,0,0],shapes:[],meta:null},pt.tid?{tid:pt.tid}:{},info);out.push(f);}
      f.shapes.push(shape); if(meta) f.meta=f.meta?{straight:f.meta.straight+meta.straight,flat:f.meta.flat+meta.flat}:{straight:meta.straight,flat:meta.flat};
    };
    /* a border's margin (Scalloped; owner, 2026-12-10) is laid flat as the edge it is, under its own key and name */
    const edInfo=ed=>({key:ed.key,name:ed.margin?ed.name:edgeTitle(pt,ed.id)+' Edge',shape:ed.t.id,shapeName:ed.t.name,finish:ed.fin,look:ed.look,faces:ed.id.split('~')});
    const strip=(tag,A,B,widen)=>{const s=flatStrip(A,B,C,widen);if(s)put(surfaceInfo(e,pt,tag),{poly:s.poly,holes:[],quads:s.quads,C:s.C},s.meta);};
    /* an edge strip round a flat end carries its quads too (round 14, owner, 2026-12-08: designs on edges in the 3D Proof).
       exact: the strip is the edge itself, a straight chamfer laid flat at its true width (its section a straight line, no
       widening), so a design can be put on it where it is. A rounded or ogee edge is not exact (widened, the section curves):
       the 3D Proof leaves it unmapped. Only edge strips (edge: true) carry exact; face strips are as before. */
    const straightEdge=t=>!!(t&&Array.isArray(t.nodes)&&t.nodes.length===2&&!t.nodes.some(n=>n&&(n.hi||n.ho)));
    /* owner, 2026-12-10 (third review): a profile with a finish per segment is laid flat a segment at a time, each segment
       in another finish on its own page under its own key ('<edge key>#n', as the 3D view and the quote have it) and in
       its own finish, so a design or an engraving check on it goes by that finish. The segments in the edge's own finish
       stay on the edge's page. (The whole edge was one page in the edge's finish.) */
    const segRuns=r=>{const ed=r.ed, X=r.X, S=X[0].length;
      let at=0,big=-1; X.forEach((c,i)=>{const l=d3(c[0],c[S-1]);if(l>big){big=l;at=i;}});
      ed.spans.forEach((sp,j)=>{const a=r.prim?sp[0]:S-1-sp[1], b=r.prim?sp[1]:S-1-sp[0], c=X[at].slice(a,b+1);
        let len=0; for(let i=1;i<c.length;i++) len+=d3(c[i],c[i-1]); const ch=d3(c[0],c[c.length-1]), widen=ch>1e-6?len/ch:1;
        const s=flatStrip(X.map(q=>q[b]),X.map(q=>q[a]),C,widen); if(!s) return;
        const own=ed.segs[j]===ed.fin, info=Object.assign(edInfo(ed),own?{}:{key:ed.key+'#'+(j+1),name:edInfo(ed).name+', segment '+(j+1),finish:ed.segs[j],look:ed.segLooks[j]});
        put(info,{poly:s.poly,holes:[],quads:s.quads,C:s.C,edge:true,exact:Math.abs(widen-1)<1e-3},s.meta);});};
    const runs=(rows,cap,place)=>edgeRuns(rows,cap,place).forEach(r=>{if(r.X){r.cap=cap;r.prim=r.ed.p1===cap;segRuns(r);return;}const s=flatStrip(r.A,r.B,C,r.widen);if(s)put(edInfo(r.ed),{poly:s.poly,holes:[],quads:s.quads,C:s.C,edge:true,exact:straightEdge(r.ed&&r.ed.t)&&Math.abs((r.widen||1)-1)<1e-3},s.meta);});
    /* a crown top (ridge, apex): each slope and each end is its own face, laid flat in its true shape (SB.crownFaces).
       A slope is as tall on the page as it is long up the slope, not as it looks from the front. All of them take the
       Top's finish and the Top's engraving rules. */
    const crownPut=(cr,zF,zB)=>{
      const P3=p=>[p[0]-L/2,cr.y0+p[1],p[2]], tidy=pl=>{const o=[];pl.forEach(q=>{const l=o[o.length-1];if(!l||dist(l,q)>1e-6)o.push(q);});while(o.length>1&&dist(o[0],o[o.length-1])<=1e-6)o.pop();return o;};
      SB.crownFaces(cr,zF,zB).forEach(cf=>{
        const info=Object.assign(surfaceInfo(e,pt,cf.tag),{name:cf.name});
        if(cf.flat){
          /* the slope is flat: across the page is along the length, up the page is up the slope. Seen from outside, so the
             back slope is turned left to right, as the back face is. zT: where the side profile's highest line is */
          const zE=cf.flat.A[0][2], zT=cf.flat.zT||0, SL=Math.hypot(cr.R,zE-zT), back=zE<0, U=x=>back?L-x:x, A=cf.flat.A, B=cf.flat.B, V2=p=>V(U(p[0]),p[1]/cr.R*SL);
          const poly=tidy(A.map(V2).concat(B.map(V2).reverse()));
          const cap=q=>[U(q.x)-L/2,cr.y0+q.y/SL*cr.R,zE+(zT-zE)*(q.y/SL)], nl=SL||1;
          put(info,{poly:back?poly.slice().reverse():poly,holes:[],cap,n:[0,Math.abs(zE-zT)/nl,(back?-1:1)*cr.R/nl]});
        }
        if(cf.dev){
          /* the slope under a bent or curved side profile, unrolled: across the page is along the length, up the page is
             the length along the side profile from the edge (owner, 2026-12-10). Each flat piece of it keeps its true size */
          const dv=cf.dev, zE=dv.A[0][2], back=zE<0, U=x=>back?L-x:x, quads=[];
          const poly=tidy(dv.A.map(p=>V(U(p[0]),0)).concat(dv.B.map(p=>V(U(p[0]),p[3])).reverse()));
          dv.cells.forEach(c=>{const p2=c.p2.map(q=>V(U(q[0]),q[1])), p3=c.p3.map(P3);
            for(let i=1;i<p2.length-1;i+=2){const k=Math.min(i+2,p2.length-1);quads.push({p2:[p2[0],p2[i],p2[i+1],p2[k]],p3:[p3[0],p3[i],p3[i+1],p3[k]]});}});
          const straight=Math.hypot(cr.R,zE-dv.zT);
          if(quads.length) put(info,{poly:back?poly.slice().reverse():poly,holes:[],quads,C},dv.len>straight+1e-6?{straight,flat:dv.len}:null);
        }
        /* an end of the top, laid flat and then turned as it is seen from outside that end: its low edge along the bottom,
           the front of the stone at the left of a right end and at the right of a left end */
        cf.strips.forEach(s=>{
          const fs=flatStrip(s.A.map(P3),s.B.map(P3),C); if(!fs||!fs.quads.length) return;
          let k=0, wide=-1; s.A.forEach((p,i)=>{const dd=d3(p,s.B[i]);if(dd>wide){wide=dd;k=i;}});
          const nq=fs.quads.length, a2=k<nq?fs.quads[k].p2[0]:fs.quads[nq-1].p2[3], b2=k<nq?fs.quads[k].p2[1]:fs.quads[nq-1].p2[2];
          /* the level strip on top is laid as a level top is: the length across the page, the back of the stone at the top */
          if(cf.tag==='t_flat'){put(info,{poly:tidy(fs.poly),holes:[],quads:fs.quads,C:fs.C},fs.meta);return;}
          const g=norm(sub(b2,a2)), dir=cf.tag==='t_left'?-1:1, c=g.x*dir, sn=-g.y*dir, rot=q=>V(q.x*c-q.y*sn,q.x*sn+q.y*c);
          put(info,{poly:tidy(fs.poly.map(rot)),holes:[],quads:fs.quads.map(q=>({p2:q.p2.map(rot),p3:q.p3})),C:fs.C},fs.meta);
        });
        /* an upright end, seen from outside: the front of the stone is at the left of a right end and at the right of a left end */
        cf.caps.forEach(c=>{const x=c.pts[0][0], U=z=>c.side>0?W/2-z:z+W/2;
          put(info,{poly:tidy(c.pts.map(p=>V(U(p[2]),p[1]))),holes:[],cap:q=>[x-L/2,cr.y0+q.y,c.side>0?W/2-q.x:q.x-W/2],n:[c.side,0,0]});});
      });
    };
    const crownAt=pc=>pt.front.crown&&pc.tag==='top'&&!pc.wing?SB.crownPart(pt.front.crown,pc.p):null;
    const capF=q=>[q.x-L/2,q.y,W/2], capB=q=>[L/2-q.x,q.y,-W/2], capL=q=>[-L/2,q.y,q.x-W/2], capR=q=>[L/2,q.y,W/2-q.x];
    if(pt.kind==='upright'){
      const wg=pt.front.wings, across=(p,t)=>[p.x-L/2,p.y,W/2-t*W], pF=(q,dp)=>[q.x-L/2,q.y,W/2-dp], pB=(q,dp)=>[q.x-L/2,q.y,-W/2+dp], holes=pt.holes||[];
      if(wg){
        const fr=wg.faces!=='back', bk=wg.faces!=='front';
        put(surfaceInfo(e,pt,'front'),{poly:fr?wg.main:pt.front.poly,holes,cap:capF,n:[0,0,1]});
        if(fr) wg.polys.forEach(w=>put(surfaceInfo(e,pt,w.key),{poly:w.poly,holes:[]}));
        put(surfaceInfo(e,pt,'back'),{poly:mirrorX(bk?wg.main:pt.front.poly,L),holes:holes.map(hh=>mirrorX(hh,L)),cap:capB,n:[0,0,-1]});
        pt.front.pieces.forEach(pc=>{const rd=pc.wing?wg.rd[pc.wing]/W:0, t0=fr?rd:0, t1=1-(bk?rd:0);if(crownAt(pc)){crownPut(crownAt(pc),W/2,-W/2);return;}strip(pc.tag,pc.p.map(q=>across(q,t0)),pc.p.map(q=>across(q,t1)));});
      } else {
        const pass1=capRing(e,pt,'front',pt.front.pieces,0.4*W), rB=capRing(e,pt,'back',pass1.map(r=>({tag:r.tag,p:r.p})),0.4*W), rF=capRing(e,pt,'front',rB.map(r=>({tag:r.tag,p:r.p})),0.4*W);
        put(surfaceInfo(e,pt,'front'),{poly:joinPts(...rF.map(x=>x.inner)),holes,cap:capF,n:[0,0,1]});
        put(surfaceInfo(e,pt,'back'),{poly:mirrorX(joinPts(...rB.map(x=>x.inner)),L),holes:holes.map(hh=>mirrorX(hh,L)),cap:capB,n:[0,0,-1]});
        /* the slopes start at the top's own edge (own). An edge on the side arrises only cuts the two corners of the top, not
           its length: the slopes stay their full size (they were set back by that edge's whole depth) */
        /* owner, 2026-12-10: where a border's band lies below the polish (capRing: S) the side and the slopes start that far in.
           (review, 2026-12-10) As the 3D view has it (sb-3d.js wallRuns): a stretch of the side is lowered whole where the
           band has either end of it, with a step across the side where that changes (that point twice), not a slope */
        const sk=r=>r&&r.S?Math.max(0,...r.S):0, low=(S,i)=>!!S&&(S[i]>0||S[i+1]>0);
        const stepped=(r,rb)=>{const n=r.p.length-1, same=rb&&rb.p.length===r.p.length, seg=i=>[low(r.S,i)?sk(r):0,same&&low(rb.S,i)?sk(rb):0], out=[];
          for(let k=0;k<=n;k++){const bf=k>0?seg(k-1):null, af=k<n?seg(k):null;
            if(bf) out.push({k,f:bf[0],b:bf[1]});
            if(af&&(!bf||af[0]!==bf[0]||af[1]!==bf[1])) out.push({k,f:af[0],b:af[1]});}
          return out;};
        rF.forEach((r,i)=>{if(crownAt(r)){crownPut(crownAt(r),W/2-r.own-sk(r),-W/2+rB[i].own+sk(rB[i]));return;}
          const st=stepped(r,rB[i]);
          strip(r.tag,st.map(o=>across(r.p[o.k],(o.f+r.D[o.k])/W)),st.map(o=>across(r.p[o.k],1-(o.b+rB[i].D[o.k])/W)));});
        runs(rF,'front',pF); runs(rB,'back',pB);
      }
    } else if(pt.lift){
      const lf=pt.lift, P3=(x,p)=>[x-L/2,p.y,W/2-p.x], cache=new Map(), secAt=x=>{const k=Math.round(x*1000);if(!cache.has(k))cache.set(k,lf.section(lf.hAt(x)));return cache.get(k);};
      const endL=secAt(0), endR=secAt(L), cL=capRing(e,pt,'left',endL.pieces,0.4*L,true), cR=capRing(e,pt,'right',endR.pieces,0.4*L,true), pL=(q,dp)=>[dp-L/2,q.y,W/2-q.x], pR=(q,dp)=>[L/2-dp,q.y,W/2-q.x];
      cL.forEach((r,k)=>{r.o=r.p.map((q,j)=>{const sc=secAt(r.D[j]).pieces[k];return sc&&sc.p[j]?sc.p[j]:q;});});
      cR.forEach((r,k)=>{r.o=r.p.map((q,j)=>{const sc=secAt(L-r.D[j]).pieces[k];return sc&&sc.p[j]?sc.p[j]:q;});});
      put(surfaceInfo(e,pt,'left'),{poly:mirrorX(joinPts(...cL.map(x=>x.inner)),W),holes:[],cap:capL,n:[-1,0,0]});
      put(surfaceInfo(e,pt,'right'),{poly:joinPts(...cR.map(x=>x.inner)),holes:[],cap:capR,n:[1,0,0]});
      endL.pieces.forEach((pc,k)=>{
        const rl=cL[k], rr=cR[k], m=pc.p.length, lo=Math.max(...rl.D), hi=L-Math.max(...rr.D), mids=lf.top.map(q=>q.x).filter(x=>x>lo+1e-6&&x<hi-1e-6);
        if(![0,L].concat(mids).every(x=>{const sc=secAt(x).pieces[k];return sc&&sc.tag===pc.tag&&sc.p.length===m;})) return;
        const rows=[rl.o.map((q,j)=>P3(rl.D[j],q))].concat(mids.map(x=>secAt(x).pieces[k].p.map(q=>P3(x,q))),[rr.o.map((q,j)=>P3(L-rr.D[j],q))]);
        /* across a rounded edge the strip is as wide as the length round its section */
        let widen=1; if(m>2){const mr=rows[Math.floor(rows.length/2)];let len=0;for(let j=1;j<m;j++)len+=d3(mr[j],mr[j-1]);const ch=d3(mr[0],mr[m-1]);widen=ch>1e-6?len/ch:1;}
        strip(pc.tag,rows.map(r=>r[0]),rows.map(r=>r[m-1]),widen);
      });
      runs(cL,'left',pL); runs(cR,'right',pR);
    } else {
      const pass1=capRing(e,pt,'left',pt.prof.pieces,0.4*L), cR=capRing(e,pt,'right',pass1.map(r=>({tag:r.tag,p:r.p})),0.4*L), cL=capRing(e,pt,'left',cR.map(r=>({tag:r.tag,p:r.p})),0.4*L);
      const pL=(q,dp)=>[dp-L/2,q.y,W/2-q.x], pR=(q,dp)=>[L/2-dp,q.y,W/2-q.x];
      put(surfaceInfo(e,pt,'left'),{poly:mirrorX(joinPts(...cL.map(x=>x.inner)),W),holes:[],cap:capL,n:[-1,0,0]});
      put(surfaceInfo(e,pt,'right'),{poly:joinPts(...cR.map(x=>x.inner)),holes:[],cap:capR,n:[1,0,0]});
      cL.forEach((r,i)=>strip(r.tag,r.p.map((q,k)=>pL(q,r.D[k])),r.p.map((q,k)=>pR(q,cR[i].D[k]))));
      runs(cL,'left',pL); runs(cR,'right',pR);
    }
    /* owner, 2026-12-08: for a profile piece (slant, bevel, flush, base) the main engraved strip is its primary face, so it is
       sent first (the slant face, else the top); every other face keeps its order, and no key changes. Assemblies are not in
       this round (owner, 2026-12-08): their pieces are built as profiles too, but keep their faces' order as before */
    if(pt.kind!=='upright'&&!(it&&it.family==='assembly')){const at=id=>out.findIndex((f,k)=>k>=start&&f.key===pt.id+'.'+id), i=at('face')>=0?at('face'):at('top');if(i>start)out.splice(start,0,out.splice(i,1)[0]);}
  });
  out.forEach(f=>{const g=engravable(f);f.ok=g.ok;f.why=g.why;layoutFacet(f);});
  return out;
}
return {flatStrip,facetsOf};
};
})();
