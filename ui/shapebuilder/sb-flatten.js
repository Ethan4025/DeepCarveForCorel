/* DeepCarve Shape Builder: laying a curved or sloping surface flat for the engraving export.
 * Moved out of sb-app.js on 2026-12-07 with no change to the code (tech debt F20). Each SB.<name> below is called by sb-app.js
 * where the code used to be, with the names it uses from the builder; it gives back the names the rest of the builder uses.
 * Loaded before sb-app.js (shapebuilder.html). */
(function(){
'use strict';
const SB=window.SB=window.SB||{};

/* owner, 2026-12-10 ("the new tops are not exporting their faces and is not then allowing engraving"): the faces of a crown
   top (ridge, apex; sb-app.js crownOf), one list for the 3D view (sb-3d.js crownGeo) and for laying them flat (facetsOf
   below), so a face page and its slope on the stone are the same face under the same key:
     t_front, t_back   the slope down to the front edge and to the back edge. Each is one flat face, whatever the front line:
                       every point of it lies on the plane from that edge up to the ridge.
     t_left, t_right   what is left between the two slopes on each side of the ridge: the hip of an apex or a ridge top, a
                       curved strip under a curved front line, and the upright end of a top that does not come down to the
                       shoulder at that end.
   All four carry the finish of the Top (one finish, priced once). cr: {R, sil:[{x,s}], xa, xb}; zF, zB: the front and the
   back edge. Points are [x along the length, height over the shoulder, z].
   -> [{tag, name, quads:[{p:[4 points], up}], flat:{A,B} | null, strips:[{A,B}], caps:[{pts, side}]}]
      quads: the face for the 3D view. flat: a slope, its edge line A and its upper line B. strips: a hip, between its front
      line A and its back line B. caps: an upright end, side -1 the left, 1 the right. */
SB.CROWN_FACES=[['t_front','Top Front Slope'],['t_back','Top Back Slope'],['t_left','Top Left Slope'],['t_right','Top Right Slope']];
SB.crownTag=tag=>SB.CROWN_FACES.some(f=>f[0]===tag);
SB.crownFaces=function(cr,zF,zB){
  const S=cr.sil||[], R=cr.R, n=S.length, X=q=>cr.xa+(cr.xb-cr.xa)*q.x, out=SB.CROWN_FACES.map(f=>({tag:f[0],name:f[1],quads:[],flat:null,strips:[],caps:[]})), F=tag=>out.find(o=>o.tag===tag);
  if(n<2||!(R>0)) return [];
  [['t_front',zF],['t_back',zB]].forEach(([tag,zE])=>{
    const f=F(tag); if(Math.abs(zE)<1e-6) return;
    f.flat={A:S.map(q=>[X(q),0,zE]),B:S.map(q=>[X(q),q.s*R,zE*(1-q.s)])};
    for(let k=0;k<n-1;k++) f.quads.push({p:[f.flat.A[k],f.flat.A[k+1],f.flat.B[k+1],f.flat.B[k]],up:[0,1,zE>0?0.001:-0.001]});
  });
  /* between the slopes: runs of the front line, cut where the two slopes meet (the ridge, s = 1). A run that climbs to the
     right is on the left of the ridge, one that falls is on the right; a level one goes by where it is */
  const mid=(cr.xa+cr.xb)/2, wide=q=>(1-q.s)*Math.abs(zF-zB)>1e-6, line=(q,zE)=>[X(q),q.s*R,zE*(1-q.s)];
  let run=null; const close=()=>{if(run&&run.length>1){if(!wide(run[0]))run.reverse();/* its wide end first */const xs=run.map(X), up=(run[0].x<=run[run.length-1].x?1:-1)*(run[run.length-1].s-run[0].s), f=F(up>1e-6?'t_left':up<-1e-6?'t_right':(Math.min(...xs)+Math.max(...xs))/2<=mid?'t_left':'t_right');
    f.strips.push({A:run.map(q=>line(q,zF)),B:run.map(q=>line(q,zB))});
    for(let k=0;k<run.length-1;k++) f.quads.push({p:[line(run[k],zF),line(run[k+1],zF),line(run[k+1],zB),line(run[k],zB)],up:[0,1,0]});}run=null;};
  for(let k=0;k<n-1;k++){
    const a=S[k], b=S[k+1]; if(!wide(a)&&!wide(b)){close();continue;}
    if(!run) run=[a]; run.push(b); if(!wide(b)) close();
  }
  close();
  /* an end that does not come down to the shoulder is closed with an upright end */
  [[S[0],-1,'t_left'],[S[n-1],1,'t_right']].forEach(([q,side,tag])=>{
    if(q.s<1e-6||Math.abs(zF-zB)<1e-6) return; const x=X(q), pts=[[x,0,zF],[x,q.s*R,zF*(1-q.s)],[x,q.s*R,zB*(1-q.s)],[x,0,zB]];
    F(tag).caps.push({pts,side}); F(tag).quads.push({p:pts,up:[side,0,0]});
  });
  return out.filter(f=>f.quads.length);
};

/* owner, 2026-12-10: a Notch cuts the top in two, and the crown with it. Each piece of the top carries its own length of
   the crown, cut upright where the notch is (the crown used to be put on one piece only and drawn once per piece: the
   same faces twice over half the top, nothing over the other half).
   crownCut: the crown cr between a and b along the length -> {R, y0, xa, xb, sil}, the same line with its ends at a and b.
   crownPart: the piece of the crown that sits on the outline points p (a piece of the top), or null. */
SB.crownCut=function(cr,a,b){
  const S=cr.sil||[], span=(cr.xb-cr.xa)||1, u0=Math.max(0,(a-cr.xa)/span), u1=Math.min(1,(b-cr.xa)/span), out={R:cr.R,y0:cr.y0,xa:a,xb:b,sil:S};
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
  const place=(p1,p2,r1,r2,ref)=>{
    const dd=dist(p1,p2); if(dd<1e-9) return V(p1.x+r1,p1.y);
    const x=(r1*r1-r2*r2+dd*dd)/(2*dd), hh=Math.sqrt(Math.max(0,r1*r1-x*x)), ux=(p2.x-p1.x)/dd, uy=(p2.y-p1.y)/dd;
    const c1=V(p1.x+ux*x-uy*hh,p1.y+uy*x+ux*hh), c2=V(p1.x+ux*x+uy*hh,p1.y+uy*x-ux*hh);
    if(!ref) return c2;
    const sd=q=>ux*(q.y-p1.y)-uy*(q.x-p1.x), sr=sd(ref);
    return Math.abs(sr)<1e-9?c2:(sd(c1)*sr<=0?c1:c2);
  };
  for(let i=1;i<A.length;i++){
    const ai=place(a[i-1],b[i-1],d3(A[i-1],A[i]),d3(B[i-1],A[i]),i>1?a[i-2]:null);
    a.push(ai); b.push(place(b[i-1],ai,d3(B[i-1],B[i]),d3(A[i],B[i]),a[i-1]));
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
  let m=Math.min(n-2,Math.floor((n-1)/2)), tries=0; while(tries++<n&&(d3(A[m],B[m])<1e-6||d3(A[m],A[m+1])<1e-6)) m=(m+1)%(n-1);
  const s3=(p,q)=>[p[0]-q[0],p[1]-q[1],p[2]-q[2]], dot3=(p,q)=>p[0]*q[0]+p[1]*q[1]+p[2]*q[2], cr3=(p,q)=>[p[1]*q[2]-p[2]*q[1],p[2]*q[0]-p[0]*q[2],p[0]*q[1]-p[1]*q[0]], nm3=p=>{const l=Math.hypot(p[0],p[1],p[2])||1;return [p[0]/l,p[1]/l,p[2]/l];};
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
    const A=r.p.map((_,k)=>place(r.o[k],r.D[k])), B=r.inner.map(q=>place(q,0));
    if(cur&&cur.ed.key===r.ed.key&&d3(cur.A[cur.A.length-1],A[0])<1e-3){cur.A.push(...A.slice(1));cur.B.push(...B.slice(1));cur.rows.push(r);}
    else{cur={ed:r.ed,A,B,rows:[r]};out.push(cur);}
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
      let f=out.find(x=>x.key===info.key); if(!f){f=Object.assign({item:it.id,itemName:it.name,partId:pt.id,part:many?pt.name:'',pos:pt.pos||[0,0,0],shapes:[],meta:null},info);out.push(f);}
      f.shapes.push(shape); if(meta) f.meta=f.meta?{straight:f.meta.straight+meta.straight,flat:f.meta.flat+meta.flat}:{straight:meta.straight,flat:meta.flat};
    };
    const edInfo=ed=>({key:ed.key,name:edgeTitle(pt,ed.id)+' Edge',shape:ed.t.id,shapeName:ed.t.name,finish:ed.fin,look:ed.look,faces:ed.id.split('~')});
    const strip=(tag,A,B,widen)=>{const s=flatStrip(A,B,C,widen);if(s)put(surfaceInfo(e,pt,tag),{poly:s.poly,holes:[],quads:s.quads,C:s.C},s.meta);};
    /* an edge strip round a flat end carries its quads too (round 14, owner, 2026-12-08: designs on edges in the 3D Proof).
       exact: the strip is the edge itself, a straight chamfer laid flat at its true width (its section a straight line, no
       widening), so a design can be put on it where it is. A rounded or ogee edge is not exact (widened, the section curves):
       the 3D Proof leaves it unmapped. Only edge strips (edge: true) carry exact; face strips are as before. */
    const straightEdge=t=>!!(t&&Array.isArray(t.nodes)&&t.nodes.length===2&&!t.nodes.some(n=>n&&(n.hi||n.ho)));
    const runs=(rows,cap,place)=>edgeRuns(rows,cap,place).forEach(r=>{const s=flatStrip(r.A,r.B,C,r.widen);if(s)put(edInfo(r.ed),{poly:s.poly,holes:[],quads:s.quads,C:s.C,edge:true,exact:straightEdge(r.ed&&r.ed.t)&&Math.abs((r.widen||1)-1)<1e-3},s.meta);});
    /* a crown top (ridge, apex): each slope and each end is its own face, laid flat in its true shape (SB.crownFaces).
       A slope is as tall on the page as it is long up the slope, not as it looks from the front. All of them take the
       Top's finish and the Top's engraving rules. */
    const crownPut=(cr,zF,zB)=>{
      const P3=p=>[p[0]-L/2,cr.y0+p[1],p[2]], tidy=pl=>{const o=[];pl.forEach(q=>{const l=o[o.length-1];if(!l||dist(l,q)>1e-6)o.push(q);});while(o.length>1&&dist(o[0],o[o.length-1])<=1e-6)o.pop();return o;};
      SB.crownFaces(cr,zF,zB).forEach(cf=>{
        const info=Object.assign(surfaceInfo(e,pt,cf.tag),{name:cf.name});
        if(cf.flat){
          /* the slope is flat: across the page is along the length, up the page is up the slope. Seen from outside, so the
             back slope is turned left to right, as the back face is */
          const zE=cf.flat.A[0][2], SL=Math.hypot(cr.R,zE), back=zE<0, U=x=>back?L-x:x, A=cf.flat.A, B=cf.flat.B, V2=p=>V(U(p[0]),p[1]/cr.R*SL);
          const poly=tidy(A.map(V2).concat(B.map(V2).reverse()));
          const cap=q=>[U(q.x)-L/2,cr.y0+q.y/SL*cr.R,zE*(1-q.y/SL)], nl=Math.hypot(zE,cr.R)||1;
          put(info,{poly:back?poly.slice().reverse():poly,holes:[],cap,n:[0,Math.abs(zE)/nl,(back?-1:1)*cr.R/nl]});
        }
        /* an end of the top, laid flat and then turned as it is seen from outside that end: its low edge along the bottom,
           the front of the stone at the left of a right end and at the right of a left end */
        cf.strips.forEach(s=>{
          const fs=flatStrip(s.A.map(P3),s.B.map(P3),C); if(!fs||!fs.quads.length) return;
          let k=0, wide=-1; s.A.forEach((p,i)=>{const dd=d3(p,s.B[i]);if(dd>wide){wide=dd;k=i;}});
          const nq=fs.quads.length, a2=k<nq?fs.quads[k].p2[0]:fs.quads[nq-1].p2[3], b2=k<nq?fs.quads[k].p2[1]:fs.quads[nq-1].p2[2];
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
        rF.forEach((r,i)=>crownAt(r)?crownPut(crownAt(r),W/2-r.own,-W/2+rB[i].own):strip(r.tag,r.p.map((q,k)=>across(q,r.D[k]/W)),r.p.map((q,k)=>across(q,1-rB[i].D[k]/W))));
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
