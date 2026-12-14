/* DeepCarve Shape Builder for CorelDRAW: the builder itself.
 * Ported on 2026-12-04 from the owner's Shape Builder web page (docs\reference\ShapeBuilder_artifact.html, the script that
 * starts at its line 708). The builder's code is the same, line for line, including all of the model and curve math. Changed:
 *  - the 3D view (three.js) is back (2026-12-05, the owner's request): the 2D/3D switch, the granite model of every part,
 *    click a face to set its finish, real cuts in 3D. three.js r128 is shipped with the add-on (shapebuilder/vendor/three.min.js);
 *    its granite pictures are the same files the 2D views use (tileOf). The STEP/STL export stays out;
 *  - the granite pictures match the drawing (2026-12-05, the owner's request): inside CorelDRAW the 2D views and the 3D model fill
 *    every face with the granite library picture CorelDRAW fills it with when the piece is put on the page (Bridge 3.12 "fills",
 *    SBX.libInfo / SBX.libFill in sb-corel.js; libFin, fitUV, libFace and draw2D's fillOf here): the same granite, the same finish
 *    file (Rock Pitch Horizontal.fil on a face wider than tall, else Vertical.fil), tiles of the granite's inches or one picture
 *    over the face's box (Rock Pitch, Starburst). Rock Pitch keeps its chipped 3D shape. A face CorelDRAW gives no picture (a plain-gray finish, a granite
 *    not in the library or with no picture for the finish) shows that finish's plain shop gray, as on the drawing. The front view
 *    fills each part with the one finish CorelDRAW fills it with (sbDrawnFinish); since 2026-12-08 (owner) the edge bands (margins,
 *    chamfers) and the wings and zones of another finish are drawn over it in their own, on the artboard too (sbBandsOf, SbDraw). Outside CorelDRAW, and until the pictures are in, the builder's own photo or drawn swatch and finish tint are
 *    shown as before. Picker thumbnails are unchanged;
 *  - the Quote panel is taken out (2026-12-05, the owner's request); the Price Engine Hand-Off (handoff) went with it;
 *  - mockup B (2026-12-06, the owner's choice, docs\previews\shape-builder-b.html): a step bar across the top (1 Shape,
 *    2 Granite, 3 Finishing, 4 Engraving) with the price and the one navy button, the stone on the left and a fixed panel of
 *    choices for the step on the right; the big round rail buttons are gone. The builder opens large while a stone is built
 *    and is put away (a small summary view) after Put in CorelDRAW. Copy and Save are gone: Save This Piece, Saved Pieces,
 *    Save All as ZIP, each face's Save and Copy, the SVG text box and Save Designed Faces. The 3D view (init3D, render3D,
 *    rebuild3D, setMat, tex/libTex/libFace, marks3D) is not changed by it: only the box around #view3d moved;
 *  - the granite photos are files (shapebuilder/granites), not text inside the page;
 *  - storage is the shared Shape Builder folder through the add-on (store.list/set/del), not the browser or claude.ai;
 *  - DeepCarve is the only price book: no local rates; every rate comes from DeepCarve (SBX.rateFor, see sb-corel.js);
 *  - no approval step for new shapes;
 *  - window.SBCore at the end lets sb-corel.js (the CorelDRAW side: insert, update prompt, faces to pages, sizes) reach the builder;
 *  - split into files on 2026-12-07 (tech debt F20), code unchanged: the data tables are in sb-data.js, the 3D view, rock pitch
 *    and 3D cuts in sb-3d.js, the Admin pages in sb-admin.js, reading DXF and SVG in sb-import.js, laying a surface flat in
 *    sb-flatten.js and the pen tool editor in sb-pen.js. Each sets one window.SB.<name> (loaded first, shapebuilder.html) that
 *    this file calls where the code was, passing the names it uses and taking back the names it gives; the values that change
 *    after the start (P, SEL, VIEW, LAST, PAGE, ADMIN, ADMSEC, jobCount) go through LIVE. A name a moved part needs must be
 *    added to its call here and to its list there.
 * Contract with the add-on: docs\ShapeBuilder_Bridge.md. Regenerating this file from the web page is a one-off port:
 * make further changes here, by hand. */
(function(){
'use strict';

const $=s=>document.querySelector(s);
function h(tag,attrs,...kids){
  const el=document.createElement(tag); let val;
  if(attrs) for(const k in attrs){const v=attrs[k]; if(v==null||v===false) continue;
    if(k==='class') el.className=v; else if(k==='text') el.textContent=v;
    else if(k.startsWith('on')) el.addEventListener(k.slice(2),v);
    else if(k==='value') val=v; else if(k==='checked') el.checked=!!v; else if(k==='disabled') el.disabled=!!v;
    else el.setAttribute(k,v===true?'':v);}
  kids.flat(9).forEach(c=>{if(c==null||c===false) return; el.append(c.nodeType?c:document.createTextNode(String(c)))});
  if(val!==undefined) el.value=val;
  return el;
}
function ap(el,...kids){kids.flat(9).forEach(c=>{if(c==null||c===false)return;el.append(c.nodeType?c:document.createTextNode(String(c)))});return el;}
/* ---------- vector helpers ---------- */
const V=(x,y)=>({x,y});
const add=(a,b)=>V(a.x+b.x,a.y+b.y), sub=(a,b)=>V(a.x-b.x,a.y-b.y), mul=(a,k)=>V(a.x*k,a.y*k);
const lerp=(a,b,t)=>V(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t);
const dist=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y);
const norm=a=>{const l=Math.hypot(a.x,a.y)||1;return V(a.x/l,a.y/l)};
const plen=p=>{let s=0;for(let i=1;i<p.length;i++)s+=dist(p[i-1],p[i]);return s};
const clone=o=>JSON.parse(JSON.stringify(o));
function cutEnd(p,d){
  let rem=d;
  for(let i=p.length-1;i>0;i--){
    const L=dist(p[i-1],p[i]);
    if(L>=rem){return p.slice(0,i).concat([add(p[i],mul(sub(p[i-1],p[i]),L?rem/L:0))]);}
    rem-=L;
  }
  return [p[0],p[0]];
}
const cutStart=(p,d)=>cutEnd(p.slice().reverse(),d).reverse();
function cubic(a,c1,c2,b,n){const o=[];for(let i=0;i<=n;i++){const t=i/n,u=1-t;o.push(V(u*u*u*a.x+3*u*u*t*c1.x+3*u*t*t*c2.x+t*t*t*b.x,u*u*u*a.y+3*u*u*t*c1.y+3*u*t*t*c2.y+t*t*t*b.y));}return o}
function resample(p,step){
  const L=plen(p); const n=Math.max(2,Math.ceil(L/step)); const out=[];
  let seg=1,acc=0;
  for(let k=0;k<=n;k++){
    const target=L*k/n;
    while(seg<p.length-1 && acc+dist(p[seg-1],p[seg])<target){acc+=dist(p[seg-1],p[seg]);seg++;}
    const sl=dist(p[seg-1],p[seg])||1; const t=Math.min(1,Math.max(0,(target-acc)/sl));
    out.push(add(p[seg-1],mul(sub(p[seg],p[seg-1]),t)));
  }
  return out;
}
function normals(p){return p.map((q,i)=>{const a=p[Math.max(0,i-1)],b=p[Math.min(p.length-1,i+1)];const u=norm(sub(b,a));return V(-u.y,u.x)})}
function offset(p,d){const n=normals(p);return p.map((q,i)=>add(q,mul(n[i],d)))}
function rng(seed){return function(){seed|=0;seed=seed+0x6D2B79F5|0;let t=Math.imul(seed^seed>>>15,1|seed);t=t+Math.imul(t^t>>>7,61|t)^t;return((t^t>>>14)>>>0)/4294967296}}

/* ---------- shape types and their kinds: in shapebuilder/sb-data.js (SB.dataShapes), moved there unchanged on 2026-12-07 ---------- */
const {N,BUILTIN,DEFAULTS,KIND_NAME,KIND_ONE,CATS,catOf,SET_DEFAULT,setOf,DEF_MEMBERS,memberCat}=window.SB.dataShapes();

function mirrorVec(v,kind){ if(!v) return null; return kind==='corner'?[v[1],v[0]]:[-v[0],v[1]]; }
function mirrorNode(n,kind){const p=kind==='corner'?V(n.y,n.x):V(1-n.x,n.y);return {x:p.x,y:p.y,hi:mirrorVec(n.ho,kind),ho:mirrorVec(n.hi,kind),smooth:n.smooth};}
const mirrorPath=(nodes,kind)=>nodes.slice().reverse().map(n=>mirrorNode(n,kind));
const reversePath=nodes=>nodes.slice().reverse().map(n=>({x:n.x,y:n.y,hi:n.ho,ho:n.hi,smooth:n.smooth}));
function isSym(nodes,kind){
  if(!nodes) return true;
  const m=mirrorPath(nodes,kind), e=1e-3;
  const close=(a,b)=>(!a&&!b)||(a&&b&&Math.abs(a[0]-b[0])<e&&Math.abs(a[1]-b[1])<e);
  return m.every((n,i)=>Math.abs(n.x-nodes[i].x)<e&&Math.abs(n.y-nodes[i].y)<e&&close(n.hi,nodes[i].hi)&&close(n.ho,nodes[i].ho));
}
function sampleNodes(nodes,map){
  if(!nodes||nodes.length<2) return [];
  const out=[map(V(nodes[0].x,nodes[0].y))];
  for(let i=0;i<nodes.length-1;i++){
    const a=nodes[i],b=nodes[i+1];
    if(!a.ho&&!b.hi){out.push(map(V(b.x,b.y)));continue;}
    const c1=a.ho?V(a.x+a.ho[0],a.y+a.ho[1]):V(a.x,a.y), c2=b.hi?V(b.x+b.hi[0],b.y+b.hi[1]):V(b.x,b.y);
    const pts=cubic(V(a.x,a.y),c1,c2,V(b.x,b.y),20);
    for(let k=1;k<pts.length;k++) out.push(map(pts[k]));
  }
  return out;
}

/* ---------- item types, finishes, additions, granite colors: in shapebuilder/sb-data.js (SB.dataDefs), moved there unchanged on 2026-12-07 ---------- */
const {BR,FD,STD_UP,STD_FLAT,DEF_ITEMS,PATTERNS,DEF_FIN,DEF_ADDS,DEF_BOOK,PHOTO,slug,GR,GRANITE,GR_TEXT,GR_STD}=window.SB.dataDefs();
/* every defs record for one list item, the one under the file name the shared folder gives it (<cat>_<rid> made safe;
   hide_<area>_<rid> for a hidden item) first. A second file for the same item (a OneDrive conflict copy) comes after it,
   so every screen reads the same one, and Back to standard, Show and Delete take them all off (storeDelRecs). */
function defsRecs(cat,id,area){
  const file=safeId((cat==='hide'?'hide_'+area:cat)+'_'+id);
  const L=(typeof S!=='undefined'&&S.defs||[]).filter(x=>x.rid===id&&(cat==='member'?defCat(x)==='member':x.cat===cat)&&(cat!=='hide'||x.area===area));
  return L.filter(x=>x.id===file).concat(L.filter(x=>x.id!==file));
}
const defsRec=(cat,id,area)=>defsRecs(cat,id,area)[0]||null;
/* a color's pattern size (granite_<id>) and the shop's words for it (color_<id>) are kept apart, so a pattern size
   saved on one PC never writes old words over a color another PC changed */
const grRec=id=>defsRec('granite',id), colorRec=id=>defsRec('color',id);
const grChanged=r=>!!r&&GR_TEXT.some(k=>typeof r[k]==='string');
function applyGraniteEdits(){
  Object.keys(GR_STD).forEach(id=>{const g=GR[id], r=colorRec(id); if(!g) return;
    /* a name or family left empty stays the shipped one; a code, origin or note may be cleared */
    Object.assign(g,overlay(GR_STD[id],r,{keys:GR_TEXT,has:k=>typeof r[k]==='string',val:k=>r[k].trim()||(k==='name'||k==='family'?GR_STD[id][k]:'')}));
    GRANITE[id]=g.name;});
}
/* ---------- the shop's change records over the shipped items: one way to lay a record on, one way to keep only what differs ---------- */
/* the shipped item with a change record laid over it (a copy). Each field the record has (o.keys: only these; o.has: what
   counts as having it, else a value that is not undefined) replaces the shipped one, as o.val reads it (else as it is);
   a field the record does not have stays the shipped one. o.changed marks the copy as changed by the shop. */
function overlay(base,rec,o){
  o=o||{}; const out=Object.assign({},base), has=o.has||(k=>rec[k]!==undefined);
  if(rec) (o.keys||Object.keys(rec)).forEach(k=>{if(has(k))out[k]=o.val?o.val(k):rec[k];});
  if(o.changed) out.changed=true;
  return out;
}
/* JSON with every object's keys in sorted order, so two values compare the same whatever order their keys were set in */
const keyJson=v=>JSON.stringify(v,(k,x)=>x&&typeof x==='object'&&!Array.isArray(x)?Object.keys(x).sort().reduce((o,y)=>{o[y]=x[y];return o;},{}):x);
/* a change record cut down to what differs from the shipped item, so a later release's corrections to the other fields
   still come through. Each field of rec (o.keys: only these; cat and rid always stay) whose value is the shipped one
   (was(k)) is taken out; values are compared with keyJson, after o.norm[k] when the field has one (a value the form shows
   for the shipped item counts as the shipped one). True when anything is left besides cat and rid. */
function diffFromShipped(rec,was,o){
  o=o||{}; const norm=o.norm||{}, keys=()=>(o.keys||Object.keys(rec)).filter(k=>k!=='cat'&&k!=='rid'&&k in rec);
  keys().forEach(k=>{const f=norm[k]||(x=>x);if(keyJson(f(rec[k]))===keyJson(f(was(k))))delete rec[k];});
  return keys().length>0;
}
/* the color family as shown: the stored value 'Grey' stays (filters and saved settings may use it), the label is US spelling */
const famLabel=f=>f==='Grey'?'Gray':f;
const GRANITE_DEFAULT='georgia-grey', GRANITE_OLD={barre:'dark-barre-grey',lite:'barre-grey',mahogany:'indian-mahogany',bouquet:'georgia-grey',green:'ocean-green'};
const graniteId=g=>GR[g]?g:(GRANITE_OLD[g]||(typeof g==='string'&&/^lib-[a-z]{2}./.test(g)&&GR['lib-gt'+g.slice(6)]?'lib-gt'+g.slice(6):GRANITE_DEFAULT));
/* patterned stones repeat over 16", speckled ones over 8", so the repeat does not show on a large face */
/* a photograph is taken to cover 12" of stone */
const PHOTO_IN=12, hasPhoto=g=>!!PHOTO[graniteId(g)];
/* how many inches of stone one repeat of the pattern covers: the admin's own setting for the colour, else the standard */
const tileStd=g=>hasPhoto(g)?PHOTO_IN:(GR[graniteId(g)].style==='speck'?8:16);
/* a pattern size moved in Admin > Colors and not yet saved (setTile): shown and saved as it is, even if the lists are read
   again before the save goes out */
const TILE_PEND={}, TILE_WAIT={};
const tileSet=g=>{const id=graniteId(g);if(TILE_PEND[id]>0)return TILE_PEND[id];const r=grRec(id);return r&&r.scale>0?r.scale:0;};
const tileIn=g=>tileSet(g)||tileStd(g);
/* how much of the tile a small swatch shows */
const thumbSize=g=>hasPhoto(g)?'cover':(tileStd(g)*12.5)+'%';
/* draw a seamless swatch for a color from its note */
const TILE_CACHE={};
function tileOf(g){
  const sp=GR[graniteId(g)]; if(PHOTO[sp.id]) return PHOTO[sp.id]; if(TILE_CACHE[sp.id]) return TILE_CACHE[sp.id];
  const S=tileStd(g)*16, K=(S/128)*(S/128), c=document.createElement('canvas'); c.width=c.height=S; const x=c.getContext('2d');
  let a=0; for(const ch of sp.id) a=(Math.imul(a,31)+ch.charCodeAt(0))|0;
  const R=()=>{a|=0;a=a+0x6D2B79F5|0;let t=Math.imul(a^a>>>15,1|a);t=t+Math.imul(t^t>>>7,61|t)^t;return((t^t>>>14)>>>0)/4294967296;};
  const rgb=(k,al)=>`rgba(${k[0]},${k[1]},${k[2]},${al==null?1:al})`, pick=()=>sp.flecks[(R()*sp.flecks.length)|0];
  const wrap=(px,py,r,fn)=>{for(const dx of [-S,0,S])for(const dy of [-S,0,S]){const u=px+dx,v=py+dy;if(u<-r||u>S+r||v<-r||v>S+r)continue;fn(u,v);}};
  const blob=(px,py,rx,ry,rot,col,al)=>wrap(px,py,Math.max(rx,ry),(u,v)=>{x.beginPath();x.ellipse(u,v,rx,ry,rot,0,6.2832);x.fillStyle=rgb(col,al);x.fill();});
  const shard=(px,py,w,hh,rot,col,al)=>wrap(px,py,Math.max(w,hh),(u,v)=>{x.save();x.translate(u,v);x.rotate(rot);x.beginPath();x.moveTo(-w,-hh*0.6);x.lineTo(w*0.7,-hh);x.lineTo(w,hh*0.5);x.lineTo(-w*0.6,hh);x.closePath();x.fillStyle=rgb(col,al);x.fill();x.restore();});
  x.fillStyle=rgb(sp.base); x.fillRect(0,0,S,S);
  const cloud=sp.style==='cloud';
  for(let i=0;i<(cloud?30*K:0);i++){const f=pick();blob(R()*S,R()*S,10+R()*26,8+R()*20,R()*3.14,f,(cloud?0.13:0.03)*(f[3]!=null?0.4:1));}
  if(sp.style==='wave'){
    /* soft flowing bands, blurred so they read as veining */
    const n=20+((R()*8)|0); x.filter='blur(2.5px)';
    for(let b=0;b<n;b++){
      const f=sp.flecks[b%sp.flecks.length], y0=R()*S, A=3+R()*11, ph=R()*6.28, w=3+R()*18, al=0.1+R()*0.24;
      for(const dy of [-S,0,S]){x.beginPath();for(let px=-8;px<=S+8;px+=4){const py=y0+dy+A*Math.sin(6.2832*px/S+ph)+A*0.3*Math.sin(6.2832*2*px/S+ph*1.7);if(px>-8)x.lineTo(px,py);else x.moveTo(px,py);}x.strokeStyle=rgb(f,al);x.lineWidth=w;x.stroke();}
    }
    x.filter='none';
  }
  const gr=sp.grain, pearl=sp.style==='pearl', count=(sp.style==='wave'?300:(gr===1?1100:gr===2?620:300))*K;
  for(let i=0;i<count;i++){
    const f=pick(), rare=f[3]!=null; if(rare&&R()>f[3]) continue;
    const big=gr===1?0.45+R()*0.85:gr===2?0.8+R()*1.9:1.5+R()*3.6, al=rare?0.9:0.45+R()*0.45;
    if(pearl&&!rare) shard(R()*S,R()*S,big*1.5,big*1.1,R()*6.28,f,al);
    else blob(R()*S,R()*S,rare?big*0.55:big,rare?big*0.55:big*(0.55+R()*0.6),R()*3.14,f,al);
  }
  return TILE_CACHE[sp.id]=c.toDataURL('image/jpeg',0.85);
}


/* ---------- storage: the shared Shape Builder folder, through the add-on (docs\ShapeBuilder_Bridge.md 3.2) ----------
   types = custom shapes, defs = item types, finishing types, finishes, additions, pattern sizes and the old single file of
   engraving rules, rules = the engraving rules, one file per rule (2026-12-07, sb-rules.js).
   There is no books collection: DeepCarve is the only price book. The assets collection (saved designs) is no longer read:
   Save This Piece and Saved Pieces are gone (2026-12-06); a placed stone is opened again with Edit selected. */
const S={types:[],defs:[],rules:[]};
const COLLS=['types','defs','rules'];
let DB=null, storeNote='The shared Shape Builder folder is loading.';
/* each collection counts this page's own saves and deletes. A listing asked for before the latest of them may still hold
   the record as it was before: it is not used and the folder is listed again, so a late answer never puts an old record back */
const WROTE={types:0,defs:0,rules:0};
async function storeLoad(c){
  for(let n=0;;n++){
    const w=WROTE[c], r=await SBHost.call('store.list',{coll:c});
    if(w!==WROTE[c]&&n<5) continue;
    S[c]=((r&&r.records)||[]).filter(x=>x&&typeof x==='object'&&x.id).map(x=>Object.assign({},x));if(c==='defs')defsChanged();return r||{};
  }
}
/* another PC changed one collection (the add-on's store event names it): only that one is listed again */
async function storeReload(c){
  if(!SBHost.inHost) return;
  if(!COLLS.includes(c)) return;   // saved designs (assets) are no longer read
  try{await storeLoad(c);if(c!=='types')await rulesSync(false);}catch(err){storeNote='The shared Shape Builder folder could not be read. '+(err&&err.message||'');}
  quietRefresh();
}
/* a record id as the shared folder keeps it, as a file name (SbStore.SafeId): letters, digits and "-" */
const safeId=s=>String(s==null?'':s).trim().replace(/[^A-Za-z0-9]/g,'-').replace(/-{2,}/g,'-').replace(/^-+|-+$/g,'').slice(0,100);
/* the record id of a list item the shop adds (item type, finish, addition, finishing type): its name made plain the way a
   color's id is (slug), cut to 24 letters (else the fallback), and four random letters so two PCs never pick the same one */
const newRid=(name,fallback)=>(slug(String(name==null?'':name)).slice(0,24)||fallback)+'-'+Math.random().toString(36).slice(2,6);
/* the lists changed (loaded, saved or deleted here, or by another PC): the shop's changes to the standard library are laid on again */
let defsVer=0;
function defsChanged(){defsVer++;applyGraniteEdits();}
async function storeLoadAll(){
  if(!SBHost.inHost){storeNote='Shapes and lists are kept in the shared folder, inside CorelDRAW.';refresh(true);return;}
  try{let folder='';for(const c of COLLS){const r=await storeLoad(c);if(r.folder)folder=r.folder;}storeNote='Saved in the shared folder'+(folder?' '+folder:'')+'.';await rulesSync(true);}
  catch(err){storeNote='The shared Shape Builder folder could not be read. '+(err&&err.message||'');}
  quietRefresh();
}
/* an answer that arrives on its own (a reply, an event) does not rebuild a panel while a size box is being typed in;
   the panel is rebuilt when that box is left (its change handler refreshes) */
function typing(){const a=document.activeElement;return !!(a&&(a.tagName==='INPUT'||a.tagName==='TEXTAREA')&&a.type!=='checkbox'&&a.closest&&a.closest('.winbody,.page'));}
function quietRefresh(){refresh(!typing());}
/* the shared folder's own words (the add-on's message), else a plain fallback */
const errText=(err,fallback)=>(err&&err.message)||fallback;
function sayErr(err,fallback){SBHost.note(errText(err,fallback),err&&err.stop?'':'error');}
/* a yes/no question in the page's own dialog (not the browser's box). Resolves true for yes. */
/* safe: the yes button is a normal (blue) one, for a question whose yes loses nothing; else it is red */
function askYes(question,yes,safe){
  return new Promise(res=>{
    let d=document.getElementById('sbAsk');
    if(!d){d=document.createElement('dialog');d.id='sbAsk';d.className='sbask';document.body.append(d);}
    d.innerHTML=''; let answer=false;
    ap(d,h('p',{text:question}),h('div',{class:'acts'},
      h('button',{type:'button',onclick:()=>d.close()},'Cancel'),
      h('button',{type:'button',class:safe?'primary':'danger',onclick:()=>{answer=true;d.close();}},yes||'Delete')));
    d.addEventListener('close',()=>res(answer),{once:true});
    d.showModal();
  });
}
/* A save sends the record's "updated" stamp as this page read it (since; 0 when it had none). If another PC saved the
   record in between, the add-on refuses (SbStore.ChangedElsewhere): the collection is listed again, so the newest
   version shows, and the message says to make the change again. Saves of one record go one after another, so a quick
   second save sends the stamp of the first. */
const SAVING={};
/* force: no since (a record made the same on every PC: an engraving rule taken in from the old file, sb-rules.js) */
function storeSet(c,id,data,force){
  if(!id) return storeSetNow(c,id,data);
  const key=c+'/'+safeId(id), p=(SAVING[key]||Promise.resolve()).catch(()=>{}).then(()=>storeSetNow(c,id,data,force));
  SAVING[key]=p; p.then(()=>{if(SAVING[key]===p)delete SAVING[key];},()=>{if(SAVING[key]===p)delete SAVING[key];});
  return p;
}
async function storeSetNow(c,id,data,force){
  data=clone(data); delete data.id; data.updated=Date.now();
  const mine=id?S[c].find(x=>x.id===safeId(id)):null, since=id&&!force?(mine&&+mine.updated||0):null;
  const asked=id; let r;
  try{r=await SBHost.call('store.set',{coll:c,id:id||null,data,since});}
  catch(err){
    if(id&&err&&err.stop&&/^Another PC changed this/.test(err.message||'')){try{await storeLoad(c);}catch(e){}quietRefresh();}
    throw err;
  }
  id=(r&&r.id)||id;
  if(!id) throw new Error('The add-on did not give the record a name.');
  WROTE[c]++;
  /* the folder keeps the record under a safe file name (granite_x is kept as granite-x): a copy under the asked name goes */
  if(asked&&asked!==id) S[c]=S[c].filter(x=>x.id!==asked);
  const rec=Object.assign({},data,{id}); const i=S[c].findIndex(x=>x.id===id);
  if(i>=0) S[c][i]=rec; else S[c].push(rec);
  if(c==='defs') defsChanged();
  return id;
}
/* the record is taken off the page by the name the shared folder gave it (item_tablet is kept as item-tablet) */
async function storeDel(c,id){
  await SBHost.call('store.del',{coll:c,id});
  WROTE[c]++;
  const sid=safeId(id); S[c]=S[c].filter(r=>r.id!==id&&r.id!==sid);
  if(c==='defs') defsChanged();
}
/* every file of one list item goes (the one under its own name and any second copy, defsRecs) */
async function storeDelRecs(cat,id,area){
  const ids=[safeId((cat==='hide'?'hide_'+area:cat)+'_'+id)];
  defsRecs(cat,id,area).forEach(r=>{if(!ids.includes(r.id))ids.push(r.id);});
  for(const x of ids) await storeDel('defs',x);
}
/* the engraving rules, one file per rule, with the old single file kept written for an older DeepCarve (sb-rules.js) */
const RULES=window.SBRules.create({
  rules:()=>S.rules, oldRec:()=>defsRec('engrave','rules'), set:storeSet, del:storeDel, load:storeLoad, inHost:()=>!!SBHost.inHost,
  changedElsewhere:err=>!!(err&&err.stop&&/^Another PC changed this/.test(err.message||''))});
/* a failed copy for an older DeepCarve is not shown: it is written again with the next change or the next opening */
/* only an admin PC writes the engraving rules copy for older DeepCarve versions: the add-on refuses a save from any other
   PC (owner, Q11), so a non-admin PC does not try (no refused save and log line at every opening). SBHost.admin is set by
   sb-corel.js from hello and signin; unknown (no answer) tries as before. */
async function rulesSync(full){if(SBHost.admin===false)return;try{await RULES.sync(full);}catch(err){}}

/* a size that follows the piece: {from:'length'|'width'|'height', minus, label}. sizeOf gives its inches on a part. */
const sizeRule=v=>!!v&&typeof v==='object'&&['length','width','height'].includes(v.from);
const sizeOf=(v,pt,minus)=>sizeRule(v)?Math.max(0.05,(+((pt&&pt.dims)||{})[v.from]||0)-(minus!=null&&isFinite(+minus)&&+minus>=0?+minus:(+v.minus||0))):(+v||0);
const edgeRule=t=>t&&t.def?(sizeRule(t.def.h)?t.def.h:sizeRule(t.def.w)?t.def.w:null):null;
const edgeDefSize=t=>{const d=(t&&t.def)||{}, w=sizeRule(d.w)?0:+d.w||0, hh=sizeRule(d.h)?0:+d.h||0;return Math.max(w,hh)||1;};
/* owner, 2026-12-10 (the model builder): a model is data with no points: its settings, values, parts and counts are kept
   as they are (numbers, words and the rule objects sb-place.js reads; nothing in them is ever run as code) */
const MODEL_KEYS=['params','vars','parts','counts'];
function modelData(r){
  const o={}; MODEL_KEYS.forEach(k=>{o[k]=Array.isArray(r&&r[k])?r[k].slice(0,k==='parts'?80:60).filter(x=>x&&typeof x==='object'&&!Array.isArray(x)):[];});
  /* owner, 2026-12-10 (bench units): the faces checked to engrave on a new piece, as 'part.face' ('door.front' is every door's front) */
  o.primary=Array.isArray(r&&r.primary)?r.primary.filter(x=>typeof x==='string'&&/^[A-Za-z][A-Za-z0-9_]*\.[A-Za-z_~0-9]+$/.test(x)).slice(0,20):[];
  try{const j=JSON.stringify(o);return j.length<400000?JSON.parse(j):null;}catch(err){return null;}
}
function decodeModel(r){
  const str=v=>typeof v==='string'?v.slice(0,60):'', num=v=>typeof v==='number'&&isFinite(v)?v:0, d=modelData(r);
  if(!d||!d.parts.length) return null;
  return Object.assign({id:'c:'+r.id,kind:'model',name:str(r.name)||'Untitled',sizing:null,group:str(r.group),add:0,set:str(r.set),tags:Array.isArray(r.tags)?r.tags.map(str).filter(Boolean).slice(0,12):[],
    drawnFor:'',appl:null,items:Array.isArray(r.items)&&r.items.length?r.items.map(str).slice(0,80):null,flip:false,def:{},status:'approved',lineage:str(r.lineage)||r.id,ver:num(r.ver)||1,nodes:null},d);
}
function decodeType(r){
  if(!r||!KIND_NAME[r.kind]) return null;
  if(r.kind==='model') return decodeModel(r);
  if(!Array.isArray(r.nodes)||r.nodes.length<2) return null;
  const num=v=>typeof v==='number'&&isFinite(v)?v:0, str=v=>typeof v==='string'?v.slice(0,60):'', hh=v=>v&&typeof v==='object'?[num(v.dx),num(v.dy)]:null, nd=n=>({x:num(n&&n.x),y:num(n&&n.y),smooth:!!(n&&n.s),hi:hh(n&&n.hi),ho:hh(n&&n.ho)});
  const def={}; if(r.def&&typeof r.def==='object') Object.keys(r.def).slice(0,8).forEach(k=>{const v=r.def[k];def[k]=sizeRule(v)?{from:v.from,minus:num(v.minus),label:str(v.label)}:num(v);});
  return {id:'c:'+r.id,kind:r.kind,name:str(r.name)||'Untitled',sizing:r.sizing==='radius'?'radius':(r.kind==='corner'?'wd':null),group:str(r.group),add:num(r.add),
    set:str(r.set),tags:Array.isArray(r.tags)?r.tags.map(str).filter(Boolean).slice(0,12):[],drawnFor:str(r.drawnFor),appl:Array.isArray(r.appl)&&r.appl.length?r.appl.map(str):null,items:Array.isArray(r.items)&&r.items.length?r.items.map(str).slice(0,80):null,flip:r.flip!==false,
    def,crown:!!r.crown,jitter:Math.max(0,Math.min(1,num(r.jitter))),band:r.band&&typeof r.band==='object'&&num(r.band.w)>0?Object.assign({w:num(r.band.w),finish:str(r.band.finish)||'rock'},typeof r.band.depth==='number'&&isFinite(r.band.depth)&&r.band.depth>=0?{depth:r.band.depth}:{}):null,
    margin:r.margin&&typeof r.margin==='object'&&num(r.margin.w)>0&&num(r.margin.d)>0?{w:num(r.margin.w),d:num(r.margin.d),profile:str(r.margin.profile)||'edge:bevel',finish:str(r.margin.finish)||'polished'}:null,repeat:r.repeat!==false,noAmount:!!r.noAmount,status:'approved',lineage:str(r.lineage)||r.id,ver:num(r.ver)||1,
    place:str(r.place)||'any',inset:num(r.inset),depth:str(r.depth)||'through',recess:num(r.recess),
    /* owner, 2026-12-10: a crown top's side profile (the top seen from the end), points as nodes; none: the straight fall */
    side:r.kind==='top'&&Array.isArray(r.side)&&r.side.length>=2?r.side.slice(0,400).map(nd):null,
    nodes:r.nodes.slice(0,400).map(nd)};
}
const encNode=n=>({x:n.x,y:n.y,s:!!n.smooth,hi:n.hi?{dx:n.hi[0],dy:n.hi[1]}:null,ho:n.ho?{dx:n.ho[0],dy:n.ho[1]}:null});
function encodeType(t){
  if(t.kind==='model') return Object.assign({kind:'model',name:t.name,group:t.group||'',set:t.set||'',tags:t.tags||[],items:t.items||[],status:t.status||'approved',lineage:t.lineage||'',ver:t.ver||1},modelData(t)||{});
  return {kind:t.kind,name:t.name,sizing:t.sizing||null,group:t.group||'',add:t.add||0,set:t.set||'',tags:t.tags||[],drawnFor:t.drawnFor||'',appl:t.appl||[],items:t.items||[],flip:t.flip!==false,
  def:t.def||{},crown:!!t.crown,jitter:t.jitter||0,band:t.band&&+t.band.w>0?Object.assign({w:+t.band.w,finish:t.band.finish||'rock'},t.band.depth!=null&&t.band.depth!==''&&isFinite(+t.band.depth)&&+t.band.depth>=0?{depth:+t.band.depth}:{}):null,
  margin:t.margin&&+t.margin.w>0&&+t.margin.d>0?{w:+t.margin.w,d:+t.margin.d,profile:t.margin.profile||'edge:bevel',finish:t.margin.finish||'polished'}:null,repeat:t.repeat!==false,noAmount:!!t.noAmount,status:t.status||'approved',lineage:t.lineage||'',ver:t.ver||1,place:t.place||'any',inset:t.inset||0,depth:t.depth||'through',recess:t.recess||0,
  side:t.kind==='top'&&Array.isArray(t.side)&&t.side.length>=2?t.side.map(encNode):null,
  nodes:(t.nodes||[]).map(encNode)};}
const jobTypes={}; let jobCount=0;
const customTypes=()=>S.types.map(decodeType).filter(Boolean);
/* ---------- the shop's changes to the standard library (Admin), kept in the defs collection so every PC has them ----------
   {cat:'shape', rid:<standard shape id>, ...the shape's fields}  a standard shape changed in place (file shape-top-oval.json).
       points:true means its points were edited too (then nodes holds them); otherwise the shipped points are kept.
   {cat:'hide', area, rid}  a standard item the shop does not offer (file hide-shape-top-oval.json). area: shape, granite,
       item, finish, add, member. A piece that already uses it keeps it.
   Item types, finishing types, finishes and additions are changed in place by a record with the same rid (merged, below);
   colors by a color record {cat:'color', rid, name, code, family, origin, note} (file color-<id>.json; the pattern size
   stays in its own granite record). Each change record keeps only the fields that differ from the shipped item, so a
   later release's corrections to the other fields still come through. Back to standard deletes the record. */
const STD_KEYS=['name','sizing','group','add','set','tags','drawnFor','appl','items','flip','def','crown','side','jitter','band','margin','repeat','noAmount','place','inset','depth','recess'].concat(MODEL_KEYS,['primary']);
function stdMerge(b,r){
  const pts=!!r.points&&Array.isArray(r.nodes)&&r.nodes.length>=2;
  const d=decodeType(Object.assign({},r,{id:'x',kind:b.kind,nodes:pts?r.nodes:[{x:0,y:0},{x:1,y:0}]}));
  if(!d) return Object.assign({},b,{changed:true});
  const o=overlay(b,r,{keys:STD_KEYS,val:k=>d[k],changed:true});   // a field the record does not have stays the shipped one
  if(b.kind!=='corner') o.sizing=b.sizing;
  if(pts){o.nodes=d.nodes;delete o.geo;}   // edited points are drawn as they are (a round corner no longer drawn as a true arc)
  return o;
}
let STDC={ver:-1,list:BUILTIN};
function stdTypes(){
  if(STDC.ver===defsVer) return STDC.list;
  const ov={}; S.defs.forEach(r=>{if(r.cat==='shape'&&r.rid&&!ov[r.rid])ov[r.rid]=defsRec('shape',r.rid);});
  STDC={ver:defsVer,list:BUILTIN.map(b=>ov[b.id]?stdMerge(b,ov[b.id]):b)};
  return STDC.list;
}
/* dflt: hidden as shipped (a few additions are not offered until the shop shows them); on:false in the record shows it */
const hideRec=(area,id)=>defsRec('hide',id,area);
const isHidden=(area,id,dflt)=>{const r=hideRec(area,id);return r?r.on!==false:!!dflt;};
/* an item hidden as the shop has it, with the item's own hidden default (x.hidden: a few additions are hidden as shipped) */
const hiddenOf=(area,x)=>isHidden(area,x.id,x.hidden);
/* offered: not hidden, or kept (the piece already uses it) */
const visible=(area,x,keep)=>!hiddenOf(area,x)||(keep||[]).includes(x.id);
/* one of the shipped finishes by its id (edges, corners and additions offer sawn, steeled and polished by id) */
const finItem=(id,list)=>(list||finishes()).find(f=>f.id===id)||{id};
/* the standard items the builder falls back on cannot be hidden */
const NOHIDE={shape:['top:flat','top:serp','side:straight','corner:sharp','profile:rect','outline:heart'],item:[DEF_ITEMS[0].id],finish:[DEF_FIN[0].id],granite:['georgia-grey']};
const canHide=(area,id)=>!(NOHIDE[area]||[]).includes(id);
async function setHidden(area,id,on,dflt){
  const rid='hide_'+area+'_'+id;
  try{if(on===!!dflt) await storeDelRecs('hide',id,area); else await storeSet('defs',rid,{cat:'hide',area,rid:id,on:!!on});}
  catch(err){sayErr(err,on?'This could not be hidden.':'This could not be shown again.');}
  LIB.msg=''; refresh(true);
}
async function backToStd(cat,id,name){
  if(!await askYes(`Put “${name}” back to the standard? The shop's changes to it are removed for every PC. Stones already in CorelDRAW are not changed.`,'Back to standard')) return;
  LIB.msg='';
  try{await storeDelRecs(cat,id);}catch(err){sayErr(err,'This could not be put back to the standard.');}
  refresh(true);
}
/* a status: a word with a colored dot */
const stat=(word,color,tip)=>h('span',{class:'sbstatus '+(color||''),title:tip||null},h('i',{class:'sbdot'}),word);
function typeOf(id,kind){
  if(id==='__model'&&MED.open&&MED.draft) return MED.draft;
  if(id==='__edit'&&(ED.open||ED.inplace)) return Object.assign({id:'__edit',kind:ED.kind,name:ED.name||'Custom',nodes:edFront(),crown:edCrownOn(),side:edSide(),sizing:ED.sizing,group:ED.group,custom:true},(ED.kind==='edge'||ED.kind==='extra')&&ED.def&&typeof ED.def==='object'?{def:clone(ED.def)}:{});
  const std=stdTypes();
  return std.find(t=>t.id===id)||customTypes().find(t=>t.id===id)||jobTypes[id]||std.find(t=>t.kind===kind)||null;
}
/* the shape types a model's parts name (a top, an end profile, an edge), so they travel with the stone too */
function modelRefs(t){const out=[];const walk=v=>{if(typeof v==='string'){if(/^(top|profile|edge|side|corner|c|job):/.test(v))out.push(v);}else if(v&&typeof v==='object')Object.keys(v).forEach(k=>walk(v[k]));};
  (t&&t.parts||[]).forEach(p=>{walk(p.shape);walk(p.edges);});return out;}
/* owner, 2026-12-10 (third review): with the edge profile a border's margin is cut in (borderMarginType), so a stone saved
   with a designer's border whose margin is a library or job edge keeps it when it is loaded again */
const borderMarginType=()=>{const t=P&&P.border&&P.border.type?typeOf(P.border.type,'border'):null;return t&&t.id===P.border.type&&t.margin&&+t.margin.w>0?(t.margin.profile||'edge:bevel'):null;};
function usedIds(){return P?[P.model&&P.model.type,...(P.model&&P.model.type?modelRefs(typeOf(P.model.type,'model')):[]),P.border&&P.border.type,borderMarginType(),P.top,P.leftType,P.rightType,P.outline,P.profile,P.wings&&P.wings.L&&P.wings.L.top,P.wings&&P.wings.R&&P.wings.R.top].concat(Object.values(P.edges||{}).map(x=>x&&x.type),Object.values(P.corners).map(c=>c.type),(P.extras||[]).map(x=>x.type)):[];}
function latestCustom(){const best={};customTypes().forEach(t=>{const b=best[t.lineage];if(!b||t.ver>b.ver)best[t.lineage]=t;});return Object.values(best);}
const allTypes=kind=>{
  const u=usedIds(), lat=latestCustom(), ids=lat.map(t=>t.id);
  const old=customTypes().filter(t=>u.includes(t.id)&&!ids.includes(t.id)).map(t=>Object.assign({},t,{name:t.name+' (v'+t.ver+')'}));
  return stdTypes().filter(t=>t.kind===kind&&visible('shape',t,u)).concat(lat.filter(t=>t.kind===kind),old.filter(t=>t.kind===kind),Object.values(jobTypes).filter(t=>t.kind===kind&&u.includes(t.id)));
};
/* Applicable To: the item types a shape may be used on. None listed means every item type. */
const forItem=(t,itemId)=>!t||!t.items||!t.items.length||t.items.includes(itemId);
/* the item types that can take a shape of this category at all */
function itemsFor(kind){
  const can=i=>kind==='edge'?true:kind==='profile'?i.family==='profile'&&!i.fixedProfile:kind==='top'?(i.family==='upright'||i.profile==='profile:slant'||i.profile==='profile:bevel'):i.family==='upright';
  return items().filter(can).map(i=>[i.id,i.name]);
}
const applText=t=>{if(!t.items||!t.items.length)return 'All item types';const n=items().filter(i=>t.items.includes(i.id)).map(i=>i.name);return n.length?n.join(', '):'No current item type';};
/* shapes offered on the piece being built: those for its item type, plus any it already uses */
const typesFor=kind=>{const u=usedIds();return allTypes(kind).filter(t=>forItem(t,P.itemType)||u.includes(t.id));};
/* the list a defs record belongs to. A finishing type keeps its shape category in "for"; one saved before 2026-12-06
   kept it in cat (top, corner ...), and its file name starts with member- */
const MEMBER_FOR=['top','side','corner','edge','extra','outline','profile'];
const defCat=r=>r.cat==='member'||(/^member-/.test(r.id||'')&&MEMBER_FOR.includes(r.cat))?'member':r.cat;
function merged(defs,cat){
  const out=defs.map(d=>Object.assign({},d,{builtIn:true}));
  /* one record per item: the one under its own file name first (defsRecs), so a second copy never wins */
  const seen=new Set();
  S.defs.filter(r=>r.rid&&defCat(r)===cat&&!seen.has(r.rid)&&seen.add(r.rid)).map(r=>defsRec(cat,r.rid)||r).forEach(r=>{const rec=Object.assign({},r,{id:r.rid});delete rec.rid;
    if(cat==='member'){const f=r.for||(r.cat!=='member'?r.cat:'');delete rec.for;if(f)rec.cat=f;else delete rec.cat;}
    const i=out.findIndex(d=>d.id===rec.id);if(i>=0) out[i]=overlay(out[i],rec,{changed:true}); else out.push(rec);});
  return out;
}
const items=()=>merged(DEF_ITEMS,'item'), finishes=()=>merged(DEF_FIN,'finish'), adds=()=>merged(DEF_ADDS,'add'), members=()=>merged(DEF_MEMBERS,'member');
/* what the builder offers: hidden ones left out, except those the piece already uses (keep) */
const offered=(area,list,keep)=>list.filter(x=>visible(area,x,keep));
/* the finishes offered for faces: hidden ones left out, except those kept and those already set on a face of this piece */
const finList=keep=>{const u=P?Object.values(P.faces||{}).map(x=>x&&x.finish):[];return finishes().filter(f=>visible('finish',f,(keep||[]).concat(u)));};
/* the three finishes an edge, corner or addition can have, hidden ones left out except the one already chosen */
const finOpts=cur=>{const all=finishes();return ['sawn','steeled','polished'].filter(x=>visible('finish',finItem(x,all),[cur]));};
const memberOf=id=>members().find(m=>m.id===id)||null;
const groupsFor=(kind,keep)=>offered('member',members(),[keep]).filter(m=>m.cat===memberCat(kind)).map(m=>[m.id,m.name]).concat([['','Priced in DeepCarve']]);
function memberRate(bk,g,size,fin){const m=(bk.members||{})[g]||{}, a=m[size||'_']||m._; if(!a) return undefined; return a[fin]!=null?a[fin]:(a._!=null?a._:undefined);}
/* which slots a shape may be used on: appl lists sides or corners, flip lets the system mirror it */
const MIRROR={left:'right',right:'left',tl:'tr',tr:'tl',bl:'br',br:'bl'};
const fits=(t,where)=>!where||!t.appl||!t.appl.length||t.appl.includes(where)||(t.flip!==false&&t.appl.includes(MIRROR[where]));
const itemOf=id=>items().find(i=>i.id===id)||items()[0];
/* the faces an item type has, from how it is built. Only these can carry a standard finish or an engraving choice. */
function itemFaceDefs(it){
  if(it.family==='upright') return FD.upright;
  const g=(typeOf(it.profile||'profile:rect','profile')||{}).gen;
  return g==='slant'?FD.slant:g==='bevel'?FD.bevel:FD.rect;
}
const STD_SLANT={face:'polished',frontNosing:'rock',topNosing:'rock',back:'sawn',left:'rock',right:'rock',bottom:'sawn'};
const itemStdDefault=it=>it.family==='upright'?STD_UP:(itemFaceDefs(it)===FD.slant?STD_SLANT:STD_FLAT);
const finOf=id=>finishes().find(f=>f.id===id)||finishes()[0];
const lookOf=id=>finOf(id).look||'polished';
// the "Looks Like" of every shop finish (an id not in DEF_FIN), sent to CorelDRAW so it fills it as the finish it looks like (Bridge 3.4 looks, 3.12 looks)
const shopLooks=ids=>{const o={};ids.forEach(id=>{if(id&&!DEF_FIN.some(d=>d.id===id)&&finishes().some(f=>f.id===id)) o[id]=lookOf(id);});return o;};
const book=()=>DEF_BOOK;

/* ---------- the piece being built ---------- */
let P=null, ADMIN=false, TAB='build', VIEW='front', FACE='front', SEL=null, PART='main';
/* assemblies (round 14, owner, 2026-12-08: "being able to put a tablet or slant on top of a base"). The stone is ROOT, its first
   die; the pieces added to it are in ROOT.stack (sb-place.js; docsShapeBuilder_Bridge.md A1). P is the piece being worked on
   (ACTIVE: 'main' for the root, else the uid of an added piece), so every panel, view and editor works on that one piece as
   before. A stone with no stack is a single stone and behaves exactly as it always has. */
let ROOT=null, ACTIVE='main';
/* round 14 review: the highest uid number handed out on this page. It is kept outside the undo history, so an undo that
   brings back an older nextUid never lets a new piece take the uid of one already drawn (its shapes and face pages would
   be taken over by the new piece). Numbers skipped this way do no harm. */
let UIDMAX=0;
const SBP=window.SBPlace;
const stackOf=()=>(ROOT&&ROOT.stack)||[];
const pieceOf=uid=>uid==='main'?ROOT:((stackOf().find(s=>s.uid===uid)||{}).piece||null);
const slotOf=uid=>stackOf().find(s=>s.uid===uid)||null;
const roleOf=uid=>uid==='main'?'die':((slotOf(uid)||{}).role||'die');
/* owner, 2026-12-10: the pieces that count as BASES for the granite pictures: a Base, a Sub-base and a columbarium's base part
   (Rock Pitch on them is the long base strip, Horizontal.fil / Vertical.fil); every other piece (tablet, slant, flat marker,
   cap, columbarium walls and doors, bench parts ...) is a top piece, whose Rock Pitch is the granite's rock face photo.
   A model's part by its own role (the columbarium's cap is priced as a base but is a cap); else the piece's role in the
   assembly (base, subbase), else the piece's item type (a Base on its own). */
function isBasePart(e,pt,role){
  if(pt&&pt.tid!=null&&pt.role!=null) return /^(base|sub-?base)$/i.test(String(pt.role));
  if(role==='base'||role==='subbase') return true;
  const it=e&&itemOf(e.itemType); return !!it&&it.family!=='assembly'&&(it.id==='base'||SB_ROLE[it.id]==='base');
}
/* the same for a part of the piece being worked on (pre '') or of another piece of the stone (pre its uid); pt: the part or its id */
function baseOf(e,pt,pre){
  try{
    const uid=pre||ACTIVE, a=LAST&&LAST.all&&LAST.all.find(x=>x.uid===uid);
    if(typeof pt==='string'){const ps=(a&&a.parts)||(LAST&&LAST.parts)||[];pt=ps.find(q=>q.id===pt)||null;}
    return isBasePart(e,pt,a?a.role:roleOf(uid));
  }catch(err){return false;}
}
const allPieces=()=>ROOT?[{uid:'main',role:'die',piece:ROOT}].concat(stackOf().map(s=>({uid:s.uid,role:s.role||'die',piece:s.piece}))):[];
const isStack=()=>stackOf().length>0;
/* the place of a piece on what it sits on (made when missing, so the Assembly panel can fill it in) */
function placeOf(uid){
  const none=()=>({on:null,x:null,setback:null});
  if(uid==='main'){if(!ROOT)return none();if(!ROOT.place)ROOT.place=none();return ROOT.place;}
  const s=slotOf(uid); if(!s) return none(); if(!s.place) s.place=none(); return s.place;
}
/* work out something for another piece: P points at it for the time being (single-threaded: nothing runs in between) */
function withPiece(p,fn){const keep=P;P=p||P;try{return fn();}finally{P=keep;}}
/* the names on the piece bar: each piece's item type (Tablet, Slant, Base, Tablet 2), Sub-base for a sub-base (owner, 2026-12-08) */
function pieceName(uid){
  /* named after the piece's item type (owner, 2026-12-08): Tablet, Slant, Base; a sub-base says Sub-base; numbered when two match */
  const n={}; let out='Die';
  allPieces().forEach(x=>{const it=itemOf(x.piece&&x.piece.itemType);const w=x.role==='subbase'?'Sub-base':((it&&it.name)||({die:'Die',base:'Base'})[x.role]||'Die');n[w]=(n[w]||0)+1;if(x.uid===uid)out=w+(n[w]>1?' '+n[w]:'');});
  return out;
}
/* work on another piece of the assembly: every panel and view now shows that piece */
function setActive(uid){
  if(ED.open||ED.inplace) return;
  const p=pieceOf(uid); if(!p) return;
  if(uid===ACTIVE&&P===p) return;
  ACTIVE=uid; P=p; SEL=null; PSEL=null; PART='main'; POPX=null; refresh(true);
}
/* a new piece in the place of the one being worked on (Item Type changed): the root keeps the assembly's stack */
function replaceActive(np){
  if(ACTIVE==='main'||!slotOf(ACTIVE)){
    if(ROOT) ['stack','place','nextUid'].forEach(k=>{if(ROOT[k]!==undefined)np[k]=ROOT[k];});
    ROOT=np; P=np; ACTIVE='main';
  } else {slotOf(ACTIVE).piece=np; P=np;}
}
/* add a piece (owner, 2026-12-08): role die, base or subbase, of the given item type; it takes the root's granite and units */
function addPieceOf(v){
  if(ED.open||ED.inplace||!ROOT) return;
  const [role,item]=String(v).split(':'); if(!role||!item) return;
  const np=withPiece(ROOT,()=>newPiece(item)); delete np.stack; delete np.place; delete np.nextUid;
  const uid=SBP.addPiece(ROOT,role,np,UIDMAX); UIDMAX=Math.max(UIDMAX,+ROOT.nextUid||0);
  ACTIVE=uid; P=np; SEL=null; PSEL=null; PART='main'; T3.zoom=1; T3.refit=true; refresh(true);
}
async function removePieceAsk(uid){
  if(uid==='main'||ED.open||ED.inplace) return;
  const nm=pieceName(uid);
  if(!(await askYes(`Remove ${nm} from this stone? Its sizes, finishes and faces go with it.`,'Remove'))) return;
  SBP.removePiece(ROOT,uid);
  if(!pieceOf(ACTIVE)){ACTIVE='main';P=ROOT;}
  SEL=null; PSEL=null; refresh(true);
}
const MAXDIM=120;
const newWing=()=>({width:8,height:16,rise:0,top:'top:flat',recess:1});
const newWings=()=>({on:false,sides:'both',match:true,faces:'front',L:newWing(),R:newWing()});
/* owner, 2026-12-10: the Model Builder (modelEditor): the model being made (draft), shown on the stone as type '__model' */
const MED={open:false,draft:null,typeId:null,srcId:null,keep:null,back:null,msg:''};
const ED={inplace:false,open:false,kind:'top',slot:null,typeId:null,stdId:null,srcId:null,back:null,nodes:[],sym:false,sel:-1,name:'',sizing:null,group:'',crown:false,prof:'front',other:null,def:null,preview:null,snap:0.0625};
/* Phase 1 (owner, 2026-12-12: "not enough dimensions... type exact sizes"): the editor's dimension frame. A shape's nodes
   are in a 0..1 box; edFrame says how wide and tall that box is in inches, so a point can be shown and typed in real sizes.
   An edge or extra has a real size in the type (def.w across, def.h down); a ruled size (the Bevel Front's nosing) is
   resolved against the preview piece. Every other kind is relative to the piece it goes on, so the box is the editor's
   preview size (ED.preview, not saved) and the inches shown are "at that preview size". The stored data never changes:
   nodes stay 0..1, def stays as it is. */
const ED_PREVIEW={edge:{w:3,h:3},extra:{w:12,h:12},corner:{w:4,h:4},top:{w:36,h:8},outline:{w:24,h:24},side:{w:8,h:24},profile:{w:14,h:8}};
const edPrevDef=kind=>Object.assign({},ED_PREVIEW[kind]||{w:24,h:12});
function edFrame(kind,def,prev){
  prev=prev||edPrevDef(kind);
  const abs=(kind==='edge'||kind==='extra')&&def&&(+def.w>0||sizeRule(def.w));
  if(abs){
    const pv={dims:{length:prev.w,width:prev.w,height:prev.h}};
    const w=sizeRule(def.w)?sizeOf(def.w,pv):(+def.w||1), hh=sizeRule(def.h)?sizeOf(def.h,pv):(+def.h||+def.w||1);
    return {w:w||1,h:hh||1,abs:true,xl:kind==='edge'?'Across the face':'Across',yl:kind==='edge'?'Down the side':'Down',xRule:sizeRule(def.w),yRule:sizeRule(def.h)};
  }
  const L={top:['Across','Rise'],side:['Out','Up'],outline:['Across','Up'],profile:['Front to back','Up'],corner:['Width','Depth']}[kind]||['Across','Up'];
  return {w:+prev.w||1,h:+prev.h||1,abs:false,xl:L[0],yl:L[1],xRule:false,yRule:false};
}
/* owner, 2026-12-10 ("wouldn't it need a front and side profile?"): a top that slopes to the front and back (a crown top)
   has two drawn lines, the front profile and the side profile. The editor draws one at a time with the same tools:
   ED.nodes is the one being drawn (ED.prof: 'front' or 'side'), ED.other the one put aside. ED.crown is the switch
   "Slopes to the front and back"; switched off, the side profile is kept aside but not used or saved.
   edLoadTop(t): the editor's state from a top type. edSetCrown(on), edSetProfile('front'|'side'): the two controls.
   edFront(), edSide(): the two lines as they are now (the side is null when the switch is off). */
/* owner, 2026-12-10: a side profile that is not drawn yet starts as a triangle as high as the front line (both lines count
   as drawn, so a triangle to the top guide over a lower front line would be cut off level, not come to a point) */
const SIDE_DEFAULT=front=>{const my=front&&front.length>1?Math.max(0,...sampleNodes(front,p=>p).map(p=>p.y)):0;return [N(0,0),N(0.5,my>0.001?+my.toFixed(4):1),N(1,0)];};
const edCrownOn=()=>ED.kind==='top'&&!!ED.crown;
const edFront=()=>ED.prof==='side'?ED.other:ED.nodes;
const edSide=()=>edCrownOn()?(ED.prof==='side'?ED.nodes:(ED.other||SIDE_DEFAULT(ED.nodes))):null;
function edLoadTop(t){ED.prof='front';ED.crown=ED.kind==='top'&&!!(t&&t.crown);ED.other=ED.crown?clone(t.side&&t.side.length>1?t.side:SIDE_DEFAULT(ED.nodes)):null;}
function edSetProfile(which){
  which=which==='side'&&edCrownOn()?'side':'front'; if(which===ED.prof) return;
  const o=ED.nodes; ED.nodes=ED.other&&ED.other.length>1?ED.other:SIDE_DEFAULT(which==='side'?o:null); ED.other=o; ED.prof=which; ED.sel=-1; ED.sym=isSym(ED.nodes,'top');
}
function edSetCrown(on){
  if(ED.kind!=='top') return;
  if(!on&&ED.prof==='side') edSetProfile('front');
  ED.crown=!!on; if(ED.crown&&!(ED.other&&ED.other.length>1)) ED.other=SIDE_DEFAULT(ED.nodes);
}
/* owner, 2026-12-12 ("make the tops easy to edit to create an apex, ridge, mountain"): the top's slope to the front and
   back as one-click styles, so nobody hand-draws the side profile. Flat is no crown; Peak comes to a sharp ridge, Round is
   a curved crown, Slant falls from a high back to a low front (a book) — each set over whatever front outline is drawn.
   Apex vs Ridge vs Mountain is then just the FRONT outline (triangle / trapezoid / jagged); the slope is the SAME Peak. */
const SLOPE_PRESETS={
  peak:front=>SIDE_DEFAULT(front),
  round:front=>{const s=SIDE_DEFAULT(front);s[1]=N(0.5,s[1].y,[-0.3,0],[0.3,0],1);return s;},
  slant:()=>[N(0,0.4),N(0.7,1),N(1,0.95)]
};
function edSlopeStyle(){
  if(ED.kind!=='top'||!edCrownOn()) return 'flat';
  const s=edSide(); if(!s||s.length<2) return 'flat';
  const ai=s.reduce((m,p,i)=>p.y>s[m].y?i:m,0), apex=s[ai];
  if(Math.abs(s[0].y-s[s.length-1].y)>0.08||Math.abs((apex?apex.x:0.5)-0.5)>0.12) return 'slant';
  return apex&&apex.smooth?'round':'peak';
}
function edSetSlope(style){
  if(ED.kind!=='top') return;
  if(style==='flat'){ edSetCrown(false); return; }
  edSetCrown(true);
  const S=(SLOPE_PRESETS[style]||SLOPE_PRESETS.peak)(edFront());
  if(ED.prof==='side'){ ED.nodes=clone(S); ED.sym=isSym(ED.nodes,'top'); } else ED.other=clone(S);
  ED.sel=-1;
}
/* what a type saved from the editor carries of the two profiles, and (edge/extra) the box size typed in the editor */
function edTopFields(){
  if(ED.kind==='top') return {nodes:clone(edFront()),crown:edCrownOn(),side:edCrownOn()?clone(edSide()):null};
  const o={nodes:clone(ED.nodes)};
  if((ED.kind==='edge'||ED.kind==='extra')&&ED.def&&typeof ED.def==='object') o.def=clone(ED.def);
  return o;
}
const newCorner=()=>({type:'corner:sharp',w:2,d:2,r:1,finish:finOpts('')[0]});
function newPiece(itemId){
  const it=itemOf(itemId);
  const p={name:'',itemType:it.id,granite:P?P.granite:GRANITE_DEFAULT,unit:P?P.unit:'in',dims:{length:it.dims[0],width:it.dims[1],height:it.dims[2]},
    outlineMode:'built',outline:'outline:heart',top:it.id==='tablet'?'top:serp':'top:flat',rise:4,flip:false,sym:true,
    leftType:'side:straight',leftAmt:1,rightType:'side:straight',rightAmt:1,
    corners:{tl:newCorner(),tr:newCorner(),bl:newCorner(),br:newCorner()},
    profile:it.profile||'profile:rect',prof:{topNosing:2,frontNosing:3,drop:2},
    faces:{},partGranite:{},extras:[],edges:{},pt:null,wings:newWings(),margin:{on:false,width:2,finish:'polished'},additions:[],stretch:{rise:'fixed',corners:'fixed',sides:'fixed'},unitPrice:null,
    /* owner, 2026-12-10: a new piece has only its primary face checked for its own page (faceOffBy) */
    engraveDef:2};
  Object.assign(p,clone(it.preset||{}));
  /* owner, 2026-12-10: an item type built from a model (the Columbarium) starts with that model at its own settings */
  if(it.model) p.model={type:it.model,params:{}};
  return p;
}
/* ---------- which faces are checked for their own page (owner, 2026-12-10) ----------
   "we only want to check one box by default for the faces and that is the primary face (the front of tablets and slants and
   the tops of bevels and flush markers, etc...) the rest can be unchecked and the user can check them if needed".
   A piece made since then says engraveDef 2: only its primary face is checked until the user checks more (engraveOn, by face
   key) or unchecks the primary one (engraveOff). A piece saved before has no engraveDef and keeps its saved choices: every
   face checked but those in engraveOff. All three are pure (sb-selftest.js). */
/* the face id of an item type's primary face: the slant face of a slant, the top of the other lie-flat pieces (bevel, flush,
   base, ledger ...), the front of an upright one (tablet, cross, bench legs ...) and of an assembly */
function primaryFaceId(it,profile){
  if(!it||it.family!=='profile') return 'front';
  return (profile||it.profile)==='profile:slant'?'face':'top';
}
/* that face's key among a piece's faces ('main.front'); when the piece has no such face, its front, top or slant face */
function primaryFaceKey(it,profile,facets){
  const keys=(facets||[]).map(f=>f&&f.key);
  for(const id of [primaryFaceId(it,profile),'front','top','face']) if(keys.includes('main.'+id)) return 'main.'+id;
  return null;
}
/* review 2026-12-10: every primary face of a piece. One for a stone ('main.front'); an assembly of parts (a columbarium:
   base, walls, shelf, doors, cap; no 'main' part) has its doors' fronts, where the lettering goes, else its first front */
/* owner, 2026-12-10 (bench units): a model names its own (want: ['seat.top'], ['back.front'], ['door.front'] for every door) */
function primaryFaceKeys(it,profile,facets,want){
  const one=primaryFaceKey(it,profile,facets); if(one) return [one];
  if(!it||it.family!=='assembly') return [];
  if(Array.isArray(want)&&want.length){
    const mine=(facets||[]).filter(f=>f&&f.key&&(want.includes(f.key)||(!!f.tid&&want.includes(f.tid+f.key.slice(f.key.indexOf('.')))))).map(f=>f.key);
    if(mine.length) return mine;
  }
  const keys=(facets||[]).map(f=>f&&f.key).filter(Boolean), doors=keys.filter(k=>/^door\d*\.front$/.test(k));
  if(doors.length) return doors;
  const front=keys.find(k=>/\.front$/.test(k));
  return front?[front]:[];
}
/* whether a face is unchecked: e the piece (engraveDef, engraveOff, engraveOn), prim its primary face's key (or keys) */
function faceOffBy(e,key,prim){
  const off=(e&&e.engraveOff)||{}, on=(e&&e.engraveOn)||{};
  if(off[key]) return true;
  if(!e||e.engraveDef!==2) return false;
  return !((Array.isArray(prim)?prim.includes(key):key===prim)||on[key]);
}
/* a face checked or unchecked on its piece: only what differs from the default is kept */
function setFaceOff(pc,k,off,primary){
  const drop=(name)=>{if(pc[name]){delete pc[name][k];if(!Object.keys(pc[name]).length)delete pc[name];}};
  const keep=(name)=>{pc[name]=pc[name]||{};pc[name][k]=true;};
  if(pc.engraveDef===2){
    if(off){drop('engraveOn');if(primary)keep('engraveOff');else drop('engraveOff');}
    else{drop('engraveOff');if(primary)drop('engraveOn');else keep('engraveOn');}
  }else if(off) keep('engraveOff'); else drop('engraveOff');
}
const getPath=(o,path)=>path.split('.').reduce((a,k)=>a&&a[k],o);
function setPath(o,path,v){const ks=path.split('.');const last=ks.pop();ks.reduce((a,k)=>a[k],o)[last]=v;}
function eff(p){
  const mine=!p||p===P; if(!p) p=P;
  const e=clone(p);
  if(e.sym){
    e.rightType=e.leftType;e.rightAmt=e.leftAmt;e.corners.tr=clone(e.corners.tl);e.corners.br=clone(e.corners.bl);
    Object.keys(e.faces).forEach(k=>{if(k.endsWith('.left')) e.faces[k.slice(0,-4)+'right']=clone(e.faces[k]);if(k.endsWith('.wingL')) e.faces[k.slice(0,-5)+'wingR']=clone(e.faces[k]);});
  }
  if(!e.partGranite) e.partGranite={};
  if(!e.extras) e.extras=[];
  if(!e.wings||!e.wings.L) e.wings=newWings();
  if(!e.edges) e.edges={};
  if(e.sym){
    Object.keys(e.edges).forEach(k=>{if(k.startsWith('main.')&&k.slice(5).split('~').includes('right'))delete e.edges[k];});
    Object.keys(e.edges).forEach(k=>{if(!k.startsWith('main.'))return;const fs=k.slice(5).split('~');if(fs.includes('left')){const r=fs.map(f=>f==='left'?'right':f);e.edges['main.'+edgeId(r[0],r[1])]=clone(e.edges[k]);}});
  }
  /* the point editor's shape being edited shows on the piece being worked on only (never on another piece of an assembly) */
  if(mine&&(ED.open||ED.inplace)&&ED.slot&&(!ROOT||P===pieceOf(ACTIVE)||!allPieces().some(x=>x.piece===P))){
    setPath(e,ED.slot,'__edit');
    if(ED.inplace&&ED.slot==='top') e.flip=false;
    if(e.sym&&ED.slot==='leftType') e.rightType='__edit';
    if(e.sym&&ED.slot==='corners.tl.type') e.corners.tr.type='__edit';
    if(e.sym&&ED.slot==='corners.bl.type') e.corners.br.type='__edit';
    if(ED.slot==='outline') e.outlineMode='special';
  }
  /* owner, 2026-12-10: a top drawn from the Library (Draw New, Edit, Copy and edit: no slot) shows on the stone in the
     view while it is drawn, so a ridge or apex top's two profiles can be seen as they are made. The piece is not changed */
  else if(mine&&ED.open&&!ED.slot&&ED.kind==='top'&&itemOf(e.itemType).family==='upright'&&e.outlineMode!=='special'&&(!ROOT||P===pieceOf(ACTIVE)||!allPieces().some(x=>x.piece===P))){
    e.top='__edit'; e.flip=false; if(!(e.rise>0)) e.rise=4;
  }
  ['length','width','height'].forEach(k=>{e.dims[k]=Math.min(MAXDIM,Math.max(1,+e.dims[k]||1))});
  return e;
}
const cs=c=>{const t=typeOf(c.type,'corner');return t&&t.sizing==='radius'?[c.r,c.r]:[c.w,c.d];};

/* ---------- geometry in 2D ---------- */
function segX(a,b,c,d){
  const r=sub(b,a), q=sub(d,c), den=r.x*q.y-r.y*q.x; if(Math.abs(den)<1e-12) return null;
  const qp=sub(c,a), t=(qp.x*q.y-qp.y*q.x)/den, u=(qp.x*r.y-qp.y*r.x)/den;
  return {t,u,p:add(a,mul(r,t))};
}
const inSeg=v=>v>=-1e-7&&v<=1+1e-7;
/* end a path on a line: cut it where it crosses, or run its last segment on until it meets */
function joinTo(path,target){
  for(let i=0;i<path.length-1;i++){
    let best=null;
    for(let j=0;j<target.length-1;j++){const x=segX(path[i],path[i+1],target[j],target[j+1]);if(x&&inSeg(x.t)&&inSeg(x.u)&&(i>0||x.t>1e-6)&&(!best||x.t<best.t))best={j,u:x.u,p:x.p,t:x.t};}
    if(best) return {path:path.slice(0,i+1).concat([best.p]),j:best.j,p:best.p};
  }
  const n=path.length, o=path[n-1], far=add(o,mul(norm(sub(o,path[n-2])),1e4)); let best=null;
  for(let j=0;j<target.length-1;j++){const x=segX(o,far,target[j],target[j+1]);if(x&&x.t>1e-9&&inSeg(x.u)&&(!best||x.t<best.t))best={j,p:x.p,t:x.t};}
  return best?{path:path.concat([best.p]),j:best.j,p:best.p}:null;
}
/* a true round: a circle of the given radius that touches both lines, wherever they curve */
function fillet(inc,out,r){
  for(let k=0;k<7;k++,r*=0.8){
    const oi=offset(inc,r), oo=offset(out,r); let best=null;
    for(let i=oi.length-2;i>=0;i--) for(let j=0;j<oo.length-1;j++){
      const x=segX(oi[i],oi[i+1],oo[j],oo[j+1]);
      if(x&&inSeg(x.t)&&inSeg(x.u)){const sc=(oi.length-2-i)+j;if(!best||sc<best.sc)best={i,j,t:x.t,u:x.u,c:x.p,sc};}
    }
    if(!best) continue;
    const A=lerp(inc[best.i],inc[best.i+1],best.t), B=lerp(out[best.j],out[best.j+1],best.u), C=best.c, rr=(dist(A,C)+dist(B,C))/2;
    const a0=Math.atan2(A.y-C.y,A.x-C.x); let a1=Math.atan2(B.y-C.y,B.x-C.x); while(a1<a0)a1+=2*Math.PI;
    if(a1-a0>Math.PI*1.1) continue;
    const mid=[A]; const n=Math.max(8,Math.ceil((a1-a0)*rr/0.6)); for(let q=1;q<n;q++){const a=a0+(a1-a0)*q/n;mid.push(V(C.x+rr*Math.cos(a),C.y+rr*Math.sin(a)));} mid.push(B);
    return {inc:inc.slice(0,best.i+1).concat([A]),out:[B].concat(out.slice(best.j+1)),mid};
  }
  return null;
}
function atDist(pts,Pt,r){
  for(let k=0;k<pts.length-1;k++){
    if(dist(pts[k],Pt)<=r&&dist(pts[k+1],Pt)>=r){let lo=0,hi=1;for(let q=0;q<24;q++){const m=(lo+hi)/2;if(dist(lerp(pts[k],pts[k+1],m),Pt)<r)lo=m;else hi=m;}return {k,p:lerp(pts[k],pts[k+1],(lo+hi)/2)};}
  }
  return null;
}
function cove(inc,out,Pt,r){
  for(let k=0;k<7;k++,r*=0.8){
    const ri=inc.slice().reverse(), a=atDist(ri,Pt,r), b=atDist(out,Pt,r); if(!a||!b) continue;
    const a0=Math.atan2(a.p.y-Pt.y,a.p.x-Pt.x); let d=Math.atan2(b.p.y-Pt.y,b.p.x-Pt.x)-a0;
    while(d>Math.PI)d-=2*Math.PI; while(d<-Math.PI)d+=2*Math.PI;
    const mid=[a.p], n=Math.max(8,Math.ceil(Math.abs(d)*r/0.6)); for(let q=1;q<n;q++){const an=a0+d*q/n;mid.push(V(Pt.x+r*Math.cos(an),Pt.y+r*Math.sin(an)));} mid.push(b.p);
    return {inc:inc.slice(0,inc.length-1-a.k).concat([a.p]),out:[b.p].concat(out.slice(b.k+1)),mid};
  }
  return null;
}
/* which: tr, tl, bl or br. Every corner ends exactly on the top and the side, even where they curve. */
function corner(inc,out,type,w,d,which){
  const none={inc,out,mid:null};
  if(!type||!type.nodes) return none;
  const Pt=inc[inc.length-1], Lin=plen(inc), Lout=plen(out);
  if(Lin<0.2||Lout<0.2||!(w>0)||!(d>0)) return none;
  const pb=cutEnd(inc,Math.min(0.05,Lin/2)), pa=cutStart(out,Math.min(0.05,Lout/2));
  const u1=norm(sub(Pt,pb[pb.length-1])), u2=norm(sub(pa[0],Pt));
  if(u1.x*u2.y-u1.y*u2.x<=0.02) return none;
  if(type.geo==='fillet') return fillet(inc,out,w)||none;
  if(type.geo==='cove') return cove(inc,out,Pt,w)||none;
  const widthFirst=which==='tl'||which==='br', bottom=which==='bl'||which==='br';
  const sideAway=widthFirst?u2:mul(u1,-1), wAway=widthFirst?mul(u1,-1):u2;
  let U,W2;
  if(bottom){U=wAway;W2=V(-U.y,U.x);if(W2.x*sideAway.x+W2.y*sideAway.y<0)W2=mul(W2,-1);}
  else{W2=sideAway;U=V(-W2.y,W2.x);if(U.x*wAway.x+U.y*wAway.y<0)U=mul(U,-1);}
  const ww=Math.min(w,(widthFirst?Lin:Lout)*0.9), dd=Math.min(d,(widthFirst?Lout:Lin)*0.9);
  /* owner, 2026-12-10: a corner whose line comes in level with the top (OG) never met a top that rises from the corner
     (Serpentine, Oval, Gable): run on, it met the top again at the far corner and took the whole top with it on the right,
     and was left out on the left. A corner that does not meet the top and the side near itself is drawn again between the
     point its width along the top and the point its depth down the side, so it ends on both, the same left and right. */
  /* (near itself: no further from the corner than one and a half times its own diagonal, and within three quarters of
     its size of the point its width along the top, or its depth down the side. Four times its size from the corner
     reached the far corner for a large one, an 8" OG on a 36" Serpentine, and the wrong meeting point was taken again) */
  const onInc=q=>{const c=cutEnd(inc,q);return c[c.length-1];}, onOut=q=>cutStart(out,q)[0];
  const nInc=widthFirst?onInc(ww):onInc(dd), nOut=widthFirst?onOut(dd):onOut(ww);
  const near=1.5*Math.hypot(ww,dd)+0.5, far=(p,nom)=>dist(p,Pt)>near||dist(p,nom)>0.75*Math.max(ww,dd)+0.5;
  const fit=fn=>{
    const path=sampleNodes(type.nodes,fn); if(widthFirst) path.reverse();
    const je=joinTo(path,out); if(!je||far(je.p,nOut)) return null;
    const js=joinTo(je.path.slice().reverse(),inc); if(!js||far(js.p,nInc)) return null;
    return {inc:inc.slice(0,js.j+1).concat([js.p]),out:[je.p].concat(out.slice(je.j+1)),mid:js.path.reverse()};
  };
  const aW=sub(widthFirst?nInc:nOut,Pt), aD=sub(widthFirst?nOut:nInc,Pt);
  return fit(p=>add(Pt,add(mul(U,ww*p.x),mul(W2,dd*p.y))))||fit(p=>add(Pt,add(mul(aW,p.x),mul(aD,p.y))))||none;
}
function closeOutline(pieces){
  const poly=[];
  pieces.forEach(pc=>pc.p.forEach(q=>{const l=poly[poly.length-1];if(!l||dist(l,q)>1e-6)poly.push(q)}));
  if(poly.length>2&&dist(poly[0],poly[poly.length-1])<1e-6) poly.pop();
  return {pieces,poly};
}
function sideAtY(pl,y){
  for(let i=0;i<pl.length-1;i++){const a=pl[i],b=pl[i+1];if(a.y!==b.y&&(a.y-y)*(b.y-y)<=0)return {i,p:lerp(a,b,(y-a.y)/(b.y-a.y))};}
  return null;
}
const joinPts=(...pls)=>{const o=[];pls.forEach(pl=>pl&&pl.forEach(q=>{const l=o[o.length-1];if(!l||dist(l,q)>1e-6)o.push(q);}));if(o.length>2&&dist(o[0],o[o.length-1])<1e-6)o.pop();return o;};
function wingCfg(e){
  const w=e.wings; if(!w||!w.on||!w.L) return null;
  const sides=w.sides||'both', R=(sides==='both'&&w.match===false&&w.R)?w.R:w.L;
  return {L:sides!=='right'?w.L:null,R:sides!=='left'?R:null,faces:w.faces||'front'};
}
function builtOutline(e,L,H){
  const wc=wingCfg(e), wwL=wc&&wc.L?Math.max(1,Math.min(wc.L.width,L*0.4)):0, wwR=wc&&wc.R?Math.max(1,Math.min(wc.R.width,L*0.4)):0;
  let x0=wwL, x1=L-wwR;
  const tT=typeOf(e.top,'top'); let tn=tT.nodes;
  if(e.flip&&!isSym(tn,'top')) tn=mirrorPath(tn,'top');
  const maxY=Math.max(0.0001,...sampleNodes(tn,p=>p).map(p=>p.y));
  const flat=maxY<0.001; const R=flat?0:Math.max(0,Math.min(e.rise,H-1)); const base=H-R*(flat?0:maxY);
  const hL=base+tn[0].y*R, hR=base+tn[tn.length-1].y*R;
  const lT=typeOf(e.leftType,'side'), rT=typeOf(e.rightType,'side');
  /* owner, 2026-12-08: the typed Length is the widest point of the stone. A side that leans or bows outward used to be
     added on past the Length (28" long with convex sides of 4 drew 36" wide); now the bottom joints are pulled in so the
     outermost point of each side lands on the typed size. Inward and straight sides reach 0 and change nothing. */
  /* review, owner 2026-12-08: the reach is how far a side goes OUT (a typed negative amount turns an inward side outward,
     so the sign is kept). When two big amounts would cross in the middle, the amounts are scaled down with their reach,
     so the outermost point still lands on 0 and the Length (before, only the joints moved: a taper-out of 20 on a 28"
     stone stuck out 6.5" past each end). */
  const reach=(t,a)=>Math.max(0,...sampleNodes(t.nodes,p=>p).map(p=>p.x*(a||0)));
  let eL=reach(lT,e.leftAmt), eR=reach(rT,e.rightAmt), aL=e.leftAmt||0, aR=e.rightAmt||0;
  const room=L-wwL-wwR-1; if(eL+eR>room&&eL+eR>0){const kk=Math.max(0,room)/(eL+eR); if(eL>0)aL*=kk; if(eR>0)aR*=kk; eL*=kk; eR*=kk;}
  x0=wwL+eL; x1=L-wwR-eR;
  let right=sampleNodes(rT.nodes,p=>V(x1+p.x*aR,p.y*hR));
  const leftUp=sampleNodes(lT.nodes,p=>V(x0-p.x*aL,p.y*hL));
  const TL=leftUp[leftUp.length-1], TR=right[right.length-1];
  let top=sampleNodes(tn,p=>V(TL.x+p.x*(TR.x-TL.x),base+p.y*R)).reverse(); top[0]=TR; top[top.length-1]=TL;
  let left=leftUp.slice().reverse(), bottom=[V(wwL?0:x0,0),V(wwR?L:x1,0)];
  const C=e.corners, PAIR={tr:['right','top'],tl:['top','left'],bl:['left','bottom'],br:['bottom','right']};
  const k=(inc,out,c,which)=>{
    const t=typeOf(c.type,'corner'); if(t&&t.nodes){const [w,d]=cs(c);return corner(inc,out,t,w,d,which);}
    const ta=PAIR[which][0], tb=PAIR[which][1], ed=edgeGet(e,{id:'main',kind:'upright'},ta,tb), Lin=plen(inc), Lout=plen(out);
    if(!ed||Lin<0.2||Lout<0.2) return {inc,out,mid:null};
    const Cn=inc[inc.length-1], ni=cutEnd(inc,Math.min(ed.on[ta],Lin*0.45)), no=cutStart(out,Math.min(ed.on[tb],Lout*0.45)), A=ni[ni.length-1], B=no[0], uA=sub(A,Cn), uB=sub(B,Cn), primA=ed.p1===ta;
    const mid=sampleNodes(ed.t.nodes,p=>primA?add(Cn,add(mul(uA,p.x),mul(uB,p.y))):add(Cn,add(mul(uB,p.x),mul(uA,p.y))));
    if(!primA) mid.reverse(); mid[0]=A; mid[mid.length-1]=B;
    return {inc:ni,out:no,mid,ek:'e_'+ed.id};
  };
  const mid=p=>p[Math.floor(p.length/2)];
  const ctr=k(right,top,C.tr,'tr'); right=ctr.inc; top=ctr.out;
  const ctl=k(top,left,C.tl,'tl'); top=ctl.inc; left=ctl.out;
  const lim=Math.min(right[right.length-1].y,left[0].y)-0.25;
  const wing=(cfg,pl)=>{
    if(!cfg) return null;
    const wn=typeOf(cfg.top,'top').nodes, wr=cfg.rise||0, ho=Math.max(1,Math.min(cfg.height,lim)), hi=Math.max(1,Math.min(ho+wn[wn.length-1].y*wr,lim)), j=sideAtY(pl,hi);
    return j?{wn,wr,ho,hi,j,rd:Math.max(0,Math.min(cfg.recess||0,e.dims.width/2-0.25))}:null;
  };
  const wR=wing(wc&&wc.R,right), wL=wing(wc&&wc.L,left);
  let outR=null,outL=null,wtR=null,wtL=null,rightMain=right,leftMain=left,cbr,cbl;
  if(wR){const J=wR.j.p;rightMain=[J].concat(right.slice(wR.j.i+1));outR=[V(L,0),V(L,wR.ho)];
    wtR=sampleNodes(wR.wn,p=>V(L+p.x*(J.x-L),Math.min(wR.ho+p.y*wR.wr,wR.hi+Math.abs(wR.wr))));wtR[0]=V(L,wR.ho);wtR[wtR.length-1]=J;
    cbr=k(bottom,outR,C.br,'br');bottom=cbr.inc;outR=cbr.out;}
  else{cbr=k(bottom,right,C.br,'br');bottom=cbr.inc;rightMain=cbr.out;}
  if(wL){const J=wL.j.p;leftMain=left.slice(0,wL.j.i+1).concat([J]);outL=[V(0,wL.ho),V(0,0)];
    wtL=sampleNodes(wL.wn,p=>V(p.x*J.x,Math.min(wL.ho+p.y*wL.wr,wL.hi+Math.abs(wL.wr)))).reverse();wtL[0]=J;wtL[wtL.length-1]=V(0,wL.ho);
    cbl=k(outL,bottom,C.bl,'bl');outL=cbl.inc;bottom=cbl.out;}
  else{cbl=k(leftMain,bottom,C.bl,'bl');leftMain=cbl.inc;bottom=cbl.out;}
  const bs=bottom[0], be=bottom[bottom.length-1], pL=wL?V(wL.j.p.x,0):bs, pR=wR?V(wR.j.p.x,0):be;
  const bL=wL?[bs,pL]:null, bR=wR?[pR,be]:null, bM=[pL,pR];
  const pieces=[bL&&{tag:'bottom',p:bL,wing:'L'},{tag:'bottom',p:bM},bR&&{tag:'bottom',p:bR,wing:'R'},cbr.mid&&{tag:cbr.ek||'c_br',p:cbr.mid,wing:wR?'R':null,edge:!!cbr.ek},
    wR&&{tag:'right',p:outR,wing:'R'},wR&&{tag:'top',p:wtR,wing:'R'},{tag:'right',p:rightMain},ctr.mid&&{tag:ctr.ek||'c_tr',p:ctr.mid,edge:!!ctr.ek},{tag:'top',p:top},ctl.mid&&{tag:ctl.ek||'c_tl',p:ctl.mid,edge:!!ctl.ek},{tag:'left',p:leftMain},
    wL&&{tag:'top',p:wtL,wing:'L'},wL&&{tag:'left',p:outL,wing:'L'},cbl.mid&&{tag:cbl.ek||'c_bl',p:cbl.mid,wing:wL?'L':null,edge:!!cbl.ek}].filter(Boolean);
  const wings=(wL||wR)?{faces:wc.faces,rd:{L:wL?wL.rd:0,R:wR?wR.rd:0},
    polys:[wR&&{key:'wingR',side:'R',poly:joinPts(bR,cbr.mid,outR,wtR),w:wwR,h:wR.hi,rd:wR.rd},wL&&{key:'wingL',side:'L',poly:joinPts(wtL,outL,cbl.mid,bL),w:wwL,h:wL.hi,rd:wL.rd}].filter(Boolean),
    main:joinPts(bM,wR?null:cbr.mid,rightMain,ctr.mid,top,ctl.mid,leftMain,wL?null:cbl.mid),
    steps:[wR&&{side:'right',w:'R',p:[pR,wR.j.p]},wL&&{side:'left',w:'L',p:[wL.j.p,pL]}].filter(Boolean)}:null;
  const hot={br:cbr.mid?mid(cbr.mid):be,tr:ctr.mid?mid(ctr.mid):TR,tl:ctl.mid?mid(ctl.mid):TL,bl:cbl.mid?mid(cbl.mid):bs};
  return Object.assign(closeOutline(pieces),{shoulder:base,hot,wings,frame:{TL,TR,base0:base,Rm:flat?(e.rise>0?e.rise:4):R,hL,hR,maxY:flat?0:maxY,x0,x1,wwL,wwR,reachL:eL,reachR:eR}});
}
/* ---------- edges: anywhere two faces meet, on every item type ----------
   A piece is an outline pushed through a depth. Its faces are the two flat ends (caps) and the faces round the outline (ring).
   An edge is a pair of faces that touch: a cap with a ring face, or two ring faces next to each other.            */
const SIDE_NM={top:'Top',left:'Left End',right:'Right End',front:'Front',back:'Back',bottom:'Bottom'};
const FACE_ORDER=['front','back','face','top','topNosing','frontNosing','bottom','left','right'];
const fRank=f=>{const i=FACE_ORDER.indexOf(f);return i<0?99:i;};
const edgeId=(a,b)=>fRank(a)<=fRank(b)?a+'~'+b:b+'~'+a;
const PRIM={upright:['front','back','top','left','right','bottom'],profile:['top','face','bottom','topNosing','frontNosing','front','back','left','right']};
const pRank=(pt,f)=>{const i=PRIM[pt.kind].indexOf(f);return i<0?99:i;};
const partCaps=pt=>pt.kind==='upright'?['front','back']:['left','right'];
const partRing=pt=>pt.kind==='upright'?pt.front.pieces:(pt.prof0||pt.prof).pieces;
function partEdges(pt){
  const out=[], seen={}, ring=partRing(pt), tags=[];
  ring.forEach(pc=>{if(!pc.tag.startsWith('c_')&&!pc.tag.startsWith('e_')&&!pc.tag.startsWith('a_')&&!tags.includes(pc.tag))tags.push(pc.tag);});
  const put=(a2,b2,kind)=>{const id=edgeId(a2,b2);if(seen[id])return;seen[id]=1;out.push({a:a2,b:b2,id,kind,key:pt.id+'.e_'+id});};
  partCaps(pt).forEach(c=>tags.forEach(t=>put(c,t,'cap')));
  /* faces round the outline that sit next to each other: on an upright piece these are the top or bottom against each end */
  if(pt.kind!=='upright'||pt.front.frame){const seq=ring.filter(pc=>!pc.tag.startsWith('c_')&&!pc.tag.startsWith('e_')&&!pc.tag.startsWith('a_'));seq.forEach((pc,i)=>{const nx=seq[(i+1)%seq.length];if(pc.tag!==nx.tag)put(pc.tag,nx.tag,'ring');});}
  const rk=x=>{const r1=pRank(pt,x.a),r2=pRank(pt,x.b);return Math.min(r1,r2)*100+Math.max(r1,r2);};
  return out.sort((x,y)=>rk(x)-rk(y));
}
const faceLabel=(pt,f)=>{const d=(pt.fdefs||[]).find(x=>x.id===f);return d?d.label:(SIDE_NM[f]||f);};
const edgeTitle=(pt,id)=>id.split('~').map(f=>faceLabel(pt,f)).join(' / ');
/* the edge set between two faces, with how far it reaches onto each of them */
function edgeGet(e,pt,a,b){
  if(!a||!b||a===b) return null;
  /* a border's band (Shell Rock) takes the place of an edge set on the same edges of the face */
  if(e.border&&(bandOn(e,pt,a,b)||bandOn(e,pt,b,a))) return null;
  const id=edgeId(a,b), ed=(e.edges||{})[pt.id+'.'+id]; if(!ed||!ed.type) return null;
  const t=typeOf(ed.type,'edge'); if(!t||t.id!==ed.type||!t.nodes) return null;
  const d=t.def&&t.def.w?t.def:{w:1,h:1}, m=String(ed.size||'').split('x').map(parseFloat); let w,hh;
  if(m.length>1&&m[0]>0&&m[1]>0){w=m[0];hh=m[1];}
  else if(edgeRule(t)){
    /* a ruled size follows the piece; the size typed is the other one (the Bevel Front: how far it is set in) */
    const rw=sizeRule(d.w), fix=rw?d.h:d.w, got=m[0]>0?m[0]:(+fix||1), run=sizeOf(rw?d.w:d.h,pt,ed.minus);
    w=rw?run:got; hh=rw?got:run;
  }
  else{const big=Math.max(d.w,d.h||d.w), sc=(m[0]>0?m[0]:big)/big;w=d.w*sc;hh=(d.h||d.w)*sc;}
  const p1=pRank(pt,a)<=pRank(pt,b)?a:b, p2=p1===a?b:a, on={}, fin=ed.finish||'polished'; on[p1]=w; on[p2]=hh;
  const o={t,mem:memberOf(t.group),size:ed.size||'',fin,look:lookOf(fin),id,key:pt.id+'.e_'+id,on,p1,p2,taper:!!t.taper,fade:ed.fade||'auto',minus:edgeRule(t)?(ed.minus!=null?+ed.minus:+edgeRule(t).minus||0):null};
  /* owner, 2026-12-10: an edge may run part of its side (run), and a profile of more than one segment may have a finish
     per segment (segs). Neither is set on an edge that does not use it, so such an edge is exactly as before */
  const run=edgeRunOf(ed,pt,a,b,t); if(run&&run.miss) return null; if(run) o.run=run;
  const sg=edgeSegsOf(ed,t,fin); if(sg){o.segs=sg.fins;o.segLooks=sg.fins.map(lookOf);o.spans=sg.spans;}
  return o;
}
/* owner, 2026-12-10: an edge that runs part of its side: {from, to, out} in inches along the edge (from the left end as you
   look at that face, or from the bottom on an end), out the run-out at each end where it stops (0: it ends square). Only on
   the edges round the front and the back of an upright piece with no wings (on any other edge it runs whole), never with a
   diminishing chamfer (it has its own run-out) nor along a Ridge or Apex top. None when it is set to the whole edge. */
const SIDE_RUN=0.02;
/* (integrate, 2026-12-10) whether an edge between faces a and b of the piece can run part of its side: the one rule for
   edgeRunOf and for the edge's controls, which offer From and To only where the run is taken (a Ridge or Apex top's
   front and back edges offered them and the run was dropped with no word) */
function partRunOn(pt,a,b){
  if(!pt||pt.kind!=='upright'||(pt.front&&pt.front.wings)) return false;
  const caps=['front','back'], side=caps.includes(a)?b:caps.includes(b)?a:null; if(!side||caps.includes(side)) return false;
  return !(pt.front&&pt.front.crown&&side==='top');
}
function edgeRunOf(ed,pt,a,b,t){
  const r=ed&&ed.run; if(!r||typeof r!=='object'||(t&&t.taper)||!partRunOn(pt,a,b)) return null;
  const caps=['front','back'], side=caps.includes(a)?b:a;
  let from=Math.max(0,+r.from||0), to=+r.to; const out=Math.max(0,+r.out||0);
  if(!isFinite(to)||!(to>from+0.05)) return null;
  /* owner, 2026-12-10 (third review): the run is held to the side it is on, measured as runWidths measures it (from the
     left of the whole outline, the back from the right, an end from the bottom). A run that misses the side (40" to 50"
     on a 36" top, or above where a Serpentine's end stops) is no edge at all (miss): it was quoted and sent to DeepCarve
     but built nowhere, and one starting at the far end left the stone open. One that starts before the side does (within
     a shaped corner) or stops past it goes on round the corner, as from 0 or to the end does (lo, hi false: no square end
     there), and its ends are where the side and its corners end, so the quote has the length that is built */
  const pcs=pt.front&&pt.front.pieces;
  if(Array.isArray(pcs)&&pcs.length){
    let x0=1e9,x1=-1e9,y0=1e9,y1=-1e9,a0=1e9,a1=-1e9,b0=1e9,b1=-1e9; const n=pcs.length, own=pcs.map(pc=>pc.tag===side), J=pc=>pc.tag.startsWith('c_')||pc.tag.startsWith('e_');
    pcs.forEach((pc,i)=>pc.p.forEach(p=>{x0=Math.min(x0,p.x);x1=Math.max(x1,p.x);y0=Math.min(y0,p.y);y1=Math.max(y1,p.y);if(own[i]){a0=Math.min(a0,p.x);a1=Math.max(a1,p.x);b0=Math.min(b0,p.y);b1=Math.max(b1,p.y);}}));
    if(own.some(Boolean)){
      const ax=(b1-b0)>=(a1-a0)?'y':'x', back=ax==='x'&&(a==='back'||b==='back'), sv=p=>ax==='y'?p.y-y0:back?x1-p.x:p.x-x0;
      let sLo=1e9,sHi=-1e9,eLo=1e9,eHi=-1e9;
      pcs.forEach((pc,i)=>{const end=own[i]||(J(pc)&&(own[(i+1)%n]||own[(i-1+n)%n]));if(!end)return;pc.p.forEach(p=>{const v=sv(p);eLo=Math.min(eLo,v);eHi=Math.max(eHi,v);if(own[i]){sLo=Math.min(sLo,v);sHi=Math.max(sHi,v);}});});
      if(from>=sHi-0.05||to<=sLo+0.05) return {miss:true};
      const lo=from>sLo+0.05, hi=to<sHi-0.05; if(!lo) from=Math.max(0,eLo); if(!hi) to=eHi;
      return {from,to,out,lo,hi};
    }
  }
  return {from,to,out};
}
/* owner, 2026-12-10: the finish of each segment of an edge's profile (a segment runs from one node of the section to the
   next): ed.segs {n: finish}, n from 1. fins: each segment's finish (the edge's own where none is set); spans: where each
   segment is in the section's points (sampleNodes), [first, last]. Null when the profile has one segment or every segment
   has the edge's finish. */
function edgeSegsOf(ed,t,fin){
  const ns=t&&t.nodes?t.nodes.length-1:0, sg=ed&&ed.segs; if(ns<2||!sg||typeof sg!=='object') return null;
  const fins=[]; for(let i=1;i<=ns;i++) fins.push(sg[i]&&finishes().some(f=>f.id===sg[i])?sg[i]:fin);
  if(fins.every(f=>f===fin)) return null;
  const spans=[]; let at=0;
  for(let i=0;i<ns;i++){const A=t.nodes[i],B=t.nodes[i+1], k=(!A.ho&&!B.hi)?1:20;spans.push([at,at+k]);at+=k;}
  return {fins,spans};
}
/* the length of each segment of an edge's section, in inches (w across the face, d down the side) */
function segLens(ed){
  const t=ed.t, w=ed.on[ed.p1], d=ed.on[ed.p2], pts=sampleNodes(t.nodes,p=>V(p.x*w,p.y*d));
  return (ed.spans||[]).map(([a,b])=>{let s=0;for(let i=a;i<b;i++)s+=dist(pts[i],pts[i+1]);return s;});
}
/* what CorelDRAW is told of a part run and the segments' finishes (the finish grid and Request Quote's asks); {} for an
   edge that uses neither, so its data is as before. share: the part of the edge's length that is that segment */
function edgeMore(ed){
  /* owner, 2026-12-10 (third review): a run that goes on to the corner at both ends is the whole edge, and is asked for as one */
  const o={}; if(ed.run&&!(ed.run.lo===false&&ed.run.hi===false)) o.run={from:ed.run.from,to:ed.run.to,out:ed.run.out};
  if(ed.segs){const ls=segLens(ed), tot=ls.reduce((s,v)=>s+v,0)||1;o.segments=ed.segs.map((f,i)=>({n:i+1,key:ed.key+'#'+(i+1),finish:f,finishName:finOf(f).name,share:+(ls[i]/tot).toFixed(4)}));}
  return o;
}
/* a surface key of a segment ('main.e_front~top#2'): the edge's key and the segment (from 1), else null */
const segKey=key=>{const m=/^(.*\.e_[^#]+)#(\d+)$/.exec(String(key||''));return m?{key:m[1],n:+m[2]}:null;};
const segFinish=(e,pid,id,n)=>{const ed=(e.edges||{})[pid+'.'+id];return ed&&ed.segs&&ed.segs[n]?ed.segs[n]:(ed&&ed.finish||'polished');};
const CORNER_EDGE={tl:'top~left',tr:'top~right',bl:'bottom~left',br:'bottom~right'};
const cornerOfEdge=id=>Object.keys(CORNER_EDGE).find(c=>CORNER_EDGE[c]===id)||null;
/* the edge between a cap and a piece of the outline. A corner carries the edge of the top, or of its side, so edges join. */
function capEdge(e,pt,cap,tag){
  /* a border's band first: on a side it runs along, and round a corner only when it runs along both sides of that corner */
  const bd=e.border?bandEdge(e,pt,cap,tag):null; if(bd) return bd;
  const g=(c,f)=>edgeGet(e,pt,c,f);
  if(tag.startsWith('e_')){const fs=tag.slice(2).split('#')[0].split('~');return g(cap,fs[0])||g(cap,fs[1]);}
  if(tag==='c_tl'||tag==='c_tr') return g(cap,'top')||g(cap,tag==='c_tl'?'left':'right');
  if(tag==='c_bl') return g(cap,'left')||g(cap,'bottom');
  if(tag==='c_br') return g(cap,'right')||g(cap,'bottom');
  return g(cap,tag);
}
/* A border's band on the front or the back of an upright piece (owner, 2026-12-10, Shell Rock: "where the rock pitch comes
   onto the face of the granite by x amount, it would be an interior contour of the shape that would be rock pitch").
   It is carried as an edge between that face and each side it runs along (the top, or the top and both sides; never the
   bottom): as wide on the face as the band, with no depth down the side, so the outline stays as it is. Everything that
   follows a face's edges then follows the band: the face is the panel inside the interior contour (3D, the faces laid
   flat for engraving, the drawing), mitred at the corners like any edge. Its surface has its own key, '<part>.b_front' or
   '<part>.b_back', and the band's finish. An edge set on the same edges is left out while the band is on (edgeGet).
   Not made on a stone with wings: the wings' faces are set back and are not built with a band.
   A corner piece (round, check, OG) carries the band only when the band runs along both sides of that corner. Along the
   top only, the band is the top's: it ends where its interior contour meets the stone's outline (bandEnds), so it is as
   wide as typed all the way along. (It used to be carried round the corners and run out to nothing there, which pinched
   it at shaped corners and on curved sides.) */
const BAND_SECT=[N(1,0),N(0,1)];
const bandSides=tag=>tag==='c_tl'?['top','left']:tag==='c_tr'?['top','right']:tag==='c_bl'?['left','bottom']:tag==='c_br'?['right','bottom']:tag.startsWith('e_')?tag.slice(2).split('#')[0].split('~'):[tag];
/* owner, 2026-12-10: a border's margin (Scalloped: "a row of scallops with a bevelled margin") goes the same way: an edge
   between the face and each side the repeat is cut along, in the margin's own edge profile, w on the face and d down the
   cut line, under the same key ('<part>.b_front', '.b_back') and in the margin's finish. Unlike the band it has depth, so
   it is built, laid flat and sent to the exact solid as an edge of that profile (its key and finish its own). Under a
   Ridge or Apex top the repeat is not cut along the top, so neither is the margin. */
function bandOn(e,pt,cap,tag){
  if(!pt||!tag||pt.kind!=='upright'||(cap!=='front'&&cap!=='back')||(pt.front&&pt.front.wings)) return null;
  const B=borderOf(e), S=B&&(B.band||B.margin); if(!S||!S.faces.includes(cap)||!bandSides(tag).every(f=>B.where.includes(f))) return null;
  if(!B.band&&pt.front&&pt.front.crown&&bandSides(tag).includes('top')) return null;
  return B;
}
function bandEdge(e,pt,cap,tag){
  const B=bandOn(e,pt,cap,tag); if(!B) return null;
  const side=bandSides(tag)[0], on={};
  if(!B.band){const M=B.margin; on[cap]=M.w; on[side]=M.d;
    return {t:M.t,margin:true,mem:null,size:'',fin:M.fin,look:lookOf(M.fin),id:edgeId(cap,side),key:pt.id+'.b_'+cap,
      name:B.t.name+' Border Margin',on,p1:cap,p2:side,taper:false,fade:'auto',minus:null};}
  on[cap]=B.band.w; on[side]=0;
  /* sink: how far the band lies below the polish (owner, 2026-12-10). The edge itself has no depth (on[side] 0), so the
     outline and every edge rule stay as they are; the 3D view, the faces laid flat and the exact solid lower the band */
  return {t:{id:B.t.id,name:B.t.name,group:B.t.group||'',nodes:BAND_SECT},band:true,sink:B.band.depth||0,mem:null,size:'',fin:B.band.fin,look:lookOf(B.band.fin),id:edgeId(cap,side),key:pt.id+'.b_'+cap,
    name:B.t.name+' Border',on,p1:cap,p2:side,taper:false,fade:'auto',minus:null};
}
/* cut the edges that run the length of a profile piece into its end profile, in the edge's real cross-section */
function cutProfile(pr,pt,e){
  const src=pr.pieces, n=src.length, pcs=src.map(p=>({tag:p.tag,p:p.p.slice()}));
  const cuts=src.map((pc,i)=>{
    const nx=src[(i+1)%n]; if(pc.tag===nx.tag) return null;
    const ed=edgeGet(e,pt,pc.tag,nx.tag); if(!ed) return null;
    return {ed,da:ed.on[pc.tag],db:ed.on[nx.tag],C:pc.p[pc.p.length-1]};
  });
  if(!cuts.some(Boolean)) return pr;
  src.forEach((pc,i)=>{const c=cuts[i], cp=cuts[(i-1+n)%n], len=plen(pc.p), a=c?c.da:0, b=cp?cp.db:0, room=len*(c&&cp?0.9:0.97);
    if(a+b>room){const k=room/(a+b);if(c)c.da=a*k;if(cp)cp.db=b*k;}});
  pcs.forEach((pc,i)=>{const c=cuts[i], cp=cuts[(i-1+n)%n];if(c)pc.p=cutEnd(pc.p,c.da);if(cp)pc.p=cutStart(pc.p,cp.db);});
  const out=[];
  pcs.forEach((pc,i)=>{
    out.push(pc); const c=cuts[i]; if(!c) return;
    const nx=pcs[(i+1)%n], A=pc.p[pc.p.length-1], B=nx.p[0], uA=sub(A,c.C), uB=sub(B,c.C), primA=c.ed.p1===pc.tag;
    const mid=sampleNodes(c.ed.t.nodes,p=>primA?add(c.C,add(mul(uA,p.x),mul(uB,p.y))):add(c.C,add(mul(uB,p.x),mul(uA,p.y))));
    if(!primA) mid.reverse(); mid[0]=A; mid[mid.length-1]=B;
    /* owner, 2026-12-10: a profile with a finish per segment is one piece per segment, a segment in another finish tagged
       'e_<id>#n' (its surface key), so the length of the piece, its faces laid flat and its exact solid have it as its own face */
    if(c.ed.segs){const S=mid.length;c.ed.spans.forEach((sp,k)=>{const a=primA?sp[0]:S-1-sp[1], b=primA?sp[1]:S-1-sp[0];out.push({tag:'e_'+c.ed.id+(c.ed.segs[k]===c.ed.fin?'':'#'+(k+1)),p:mid.slice(a,b+1),edge:true});});
      if(!primA){const n0=out.length-c.ed.spans.length;out.splice(n0,c.ed.spans.length,...out.slice(n0).reverse());}}
    else out.push({tag:'e_'+c.ed.id,p:mid,edge:true});
  });
  return Object.assign(closeOutline(out),{faces:pr.faces,frontTop:pr.frontTop,frontFace:pr.frontFace});
}
/* a diminishing edge is full size at one end and runs out to nothing at the other.
   P are the points of the side it sits on. The standard is: out at the bottom of an upright edge, out at the middle of a level one. */
function fadeFn(ed,P,flipX){
  let x0=1e9,x1=-1e9,y0=1e9,y1=-1e9; P.forEach(p=>{x0=Math.min(x0,p.x);x1=Math.max(x1,p.x);y0=Math.min(y0,p.y);y1=Math.max(y1,p.y);});
  const ax=(y1-y0)>=(x1-x0)?'y':'x', lo=ax==='y'?y0:x0, hi=ax==='y'?y1:x1, mode=ed.fade&&ed.fade!=='auto'?ed.fade:(ax==='y'?'lo':'mid');
  return p=>{let f=hi-lo>1e-9?Math.max(0,Math.min(1,(p[ax]-lo)/(hi-lo))):1;if(flipX&&ax==='x')f=1-f;return mode==='lo'?f:mode==='hi'?1-f:Math.abs(2*f-1);};
}
/* the edge on each piece of an outline, with how much of its size it has at every point (m) when it diminishes */
function ringWidths(pieces,getEd,flipX){
  const rows=pieces.map(pc=>({p:pc.p,tag:pc.tag||'',ed:getEd(pc)})), fns={};
  rows.forEach(r=>{
    if(!r.ed||!r.ed.taper||fns[r.ed.id]) return;
    const own=rows.filter(q=>q.ed&&q.ed.id===r.ed.id&&r.ed.id.split('~').includes(q.tag));
    fns[r.ed.id]=fadeFn(r.ed,[].concat(...(own.length?own:[r]).map(q=>q.p)),flipX);
  });
  rows.forEach(r=>{r.join=r.tag.startsWith('c_')||r.tag.startsWith('e_');r.m=r.ed&&r.ed.taper&&!r.join?r.p.map(fns[r.ed.id]):null;});
  if(rows.some(r=>r.ed&&r.ed.run&&!r.join)) runWidths(rows);
  return rows;
}
/* owner, 2026-12-10: an edge that runs part of its side (edgeRunOf). Along it the edge is at its full size between from and
   to, and nothing outside them; where it stops it ends square (in SIDE_RUN, two hundredths of an inch) or runs out over the
   length typed, inside the run. At an end of the stone (from 0, or to the far end) it goes on to the corner as a whole edge
   does. Measured from the left of the outline as you look at the face the edge is on (the back from the right of the
   front's), or from the bottom on an end. Points are put in each piece where the edge starts, stops and is at full size,
   so the 3D view, the faces laid flat and the drawing all have its ends at the same places. Sets r.p (a copy) and r.m. */
function runWidths(rows){
  let x0=1e9,x1=-1e9,y0=1e9,y1=-1e9; rows.forEach(r=>r.p.forEach(p=>{x0=Math.min(x0,p.x);x1=Math.max(x1,p.x);y0=Math.min(y0,p.y);y1=Math.max(y1,p.y);}));
  rows.forEach(r=>{
    if(!(r.ed&&r.ed.run)||r.join||r.p.length<2) return;
    let a0=1e9,a1=-1e9,b0=1e9,b1=-1e9; rows.filter(q=>!q.join&&q.ed&&q.ed.key===r.ed.key).forEach(q=>q.p.forEach(p=>{a0=Math.min(a0,p.x);a1=Math.max(a1,p.x);b0=Math.min(b0,p.y);b1=Math.max(b1,p.y);}));
    const ax=(b1-b0)>=(a1-a0)?'y':'x', back=ax==='x'&&r.ed.id.split('~').includes('back'), span=ax==='y'?y1-y0:x1-x0;
    const s=p=>ax==='y'?p.y-y0:back?x1-p.x:p.x-x0, R=r.ed.run, a=Math.min(R.from,span), b=Math.min(R.to,span), lo=R.lo!=null?R.lo&&a>1e-6:a>1e-6, hi=R.hi!=null?R.hi&&b<span-1e-6:b<span-1e-6;
    const o=Math.min(Math.max(R.out,SIDE_RUN),(b-a)/(lo&&hi?2:1));
    const m=v=>(lo&&v<a)||(hi&&v>b)?0:Math.max(0,Math.min(1,lo?(v-a)/o:1,hi?(b-v)/o:1));
    const cuts=[].concat(lo?[a,a+o]:[],hi?[b-o,b]:[]), out=[r.p[0]];
    for(let i=0;i<r.p.length-1;i++){
      const P=r.p[i],Q=r.p[i+1], sp=s(P), sq=s(Q), ts=[];
      cuts.forEach(c=>{if(Math.abs(sq-sp)<1e-12) return; const t=(c-sp)/(sq-sp);if(t>1e-9&&t<1-1e-9&&dist(P,lerp(P,Q,t))>1e-6&&dist(Q,lerp(P,Q,t))>1e-6)ts.push(t);});
      ts.sort((u,v)=>u-v).forEach((t,k)=>{if(!k||t-ts[k-1]>1e-9)out.push(lerp(P,Q,t));});
      out.push(Q);
    }
    r.p=out; r.m=out.map(p=>m(s(p)));
  });
}
/* the stretches of a piece where an edge that runs part of its side is (r.m above 0 at one end of a run at least):
   [[first point, last point], ...]. The whole piece for any other edge. */
const runSpans=r=>{
  const n=r.p.length; if(!(r.ed&&r.ed.run&&r.m)) return [[0,n-1]];
  const out=[]; for(let i=0;i<n-1;i++){if(!(r.m[i]>1e-9||r.m[i+1]>1e-9)) continue; const l=out[out.length-1]; if(l&&l[1]===i) l[1]=i+1; else out.push([i,i+1]);}
  return out;
};
/* which way an edge runs, for naming its ends: v up and down, h left to right, d front to back */
function edgeAxis(pt,x){
  if(x.kind==='ring') return null;
  const tg=partCaps(pt).includes(x.a)?x.b:x.a;
  if(pt.kind==='upright') return (tg==='left'||tg==='right')?'v':'h';
  return (tg==='top'||tg==='bottom'||tg==='topNosing')?'d':'v';
}
/* inset a closed outline by a width per piece, mitring where pieces meet. Sets pc.inner, point for point with pc.p. */
function insetRing(pcs){
  /* every segment carries the width at its start (wa) and at its end (wb), so an edge can run out along its length */
  /* a corner piece (a round, a check, or the cut of an edge that runs the other way) carries no edge of its own: it takes the
     width of the side before it and turns it into the width of the side after it, leg by leg, so edges join round the corner */
  const n0=pcs.length;
  pcs.forEach((pc,k)=>{
    pc.ws=null; pc.mix=null; pc.none=null; if(!pc.join||n0<2||pc.p.length<2) return;
    const pv=pcs[(k-1+n0)%n0], nx=pcs[(k+1)%n0]; if(pv.p.length<2||nx.p.length<2) return;
    /* a border's band does not run on round a corner that carries nothing (the band ends there: bandEnds) */
    const lend=q=>!(q.join||(q.ed&&q.ed.band&&!pc.ed));
    const wA=lend(pv)?(pv.w||0)*(pv.m?pv.m[pv.p.length-1]:1):0, wB=lend(nx)?(nx.w||0)*(nx.m?nx.m[0]:1):0;
    const dA=norm(sub(pv.p[pv.p.length-1],pv.p[pv.p.length-2])), dB=norm(sub(nx.p[1],nx.p[0]));
    pc.ws=[]; pc.mix=[];
    /* owner, 2026-12-10: the two sides are square to each other on a level top, and a leg in line with one of them then
       has all of that side's width. Where they are not (the top of a Serpentine, Oval or Gable comes into the corner at
       a slant) a leg in line with the side still kept part of the top's edge, so a Round-Over on the top only ended
       against the plain side 0.16" wide with a step, and the stone was open there (3 to 21 edges). The share is now
       stretched so a leg in line with a side is all that side's (t0, t1: the share of such a leg; no change when square) */
    const c2=Math.pow(dA.x*dB.x+dA.y*dB.y,2), t0=c2/(1+c2), t1=1/(1+c2), fix=t=>t1-t0>0.2?Math.max(0,Math.min(1,(t-t0)/(t1-t0))):t;
    for(let i=0;i<pc.p.length-1;i++){const sg=norm(sub(pc.p[i+1],pc.p[i])), ta=Math.pow(sg.x*dA.x+sg.y*dA.y,2), tb=Math.pow(sg.x*dB.x+sg.y*dB.y,2), t=fix((ta+tb)>1e-9?tb/(ta+tb):0.5);pc.ws.push(wA+(wB-wA)*t);pc.mix.push(t);}
    /* owner, 2026-12-10: where the side next to the corner has no edge, the leg of the corner that runs into it has none
       either. A round corner's last leg is a few degrees off the side, which left it a hundredth of the edge's width, and
       the plain side a strip half that wide all along it (a Bevel on both side arrises of a stone with round corners: a
       face 0.005" wide along the whole top, and the export ran to its time limit and refused the stone) */
    /* owner, 2026-12-10: nor has a leg that would be too narrow to build: under 0.03", or under a sixth of a narrower
       edge (a Margin is 1/16" on the face). On a 6" round corner a Margin's first leg came out 0.0007" wide and a 1/2"
       Round-Over's 0.006", its section points closer together than the export can tell apart, and the stone was open
       there (6 and 38 edges, on a flat, a Ridge and an Apex top). none: the legs left with no edge, which then have no
       depth either (capRing in sb-3d.js; the depth used to go on round a leg that had no width) */
    const least=w=>Math.max(0.02*w,Math.min(0.03,w/6)); pc.none=pc.ws.map(()=>false);
    if(wA<1e-9&&wB>0) for(let i=0;i<pc.ws.length&&pc.ws[i]<least(wB);i++){pc.ws[i]=0;pc.none[i]=true;}
    if(wB<1e-9&&wA>0) for(let i=pc.ws.length-1;i>=0&&pc.ws[i]<least(wA);i--){pc.ws[i]=0;pc.none[i]=true;}
    /* owner, 2026-12-10: a leg with a hair of width next to a side that has its edge (the first leg of an OG corner runs
       nearly square off the side, in line with the plain top: 0.0002") has none: its two inner points then lie on its own
       line, as on a check corner. The edge's mitre with it lay 0.0002" off that line, the section there ran along the leg
       and the strip folded back over itself (a Margin down both side arrises, 2" OG corners, a Serpentine top: 2 edges
       with four triangles on them). Only where that first leg is longer than the edge is wide, so the mitre lies on it (a
       1" bevel past a short leg is closed up as before), and only where it is a true hair, under 1/50 of the edge's width;
       the legs after it then go too while they are too narrow to build. A first leg 0.003" wide (2" OG corners on a Gable
       or Oval top) is left as it was: taking it away folded the strip the same way. It keeps its depth (not one of none) */
    /* owner, 2026-12-10 (third review): and only where that leg runs nearly square off the side with the edge (the OG
       corner's runs at 80 degrees to it). On an Oval top with 2" check corners the top comes into the corner so steeply
       that the check's upright leg, in line with the plain side, had 0.015" of a 1" Round-Over; it was taken for a hair
       and the stone, closed before, was left open with Scalloped sides (19 to 34 edges). That leg runs at 63 degrees */
    const hair=0.02*Math.max(wA,wB), thin=least(Math.max(wA,wB)), L=pc.p.length-1, sq=(i,d)=>{const g=norm(sub(pc.p[i+1],pc.p[i]));return Math.abs(g.x*d.x+g.y*d.y)<0.35;};
    if(wA>0&&dist(pc.p[0],pc.p[1])>wA&&pc.ws[0]<hair&&sq(0,dA)) for(let i=0;i<pc.ws.length&&pc.ws[i]<thin;i++) pc.ws[i]=0;
    if(wB>0&&dist(pc.p[L-1],pc.p[L])>wB&&pc.ws[L-1]<hair&&sq(L-1,dB)) for(let i=pc.ws.length-1;i>=0&&pc.ws[i]<thin;i--) pc.ws[i]=0;
  });
  const segs=[]; pcs.forEach((pc,pi)=>{pc.inner=pc.p.slice();const w=pc.w||0;for(let i=0;i<pc.p.length-1;i++) if(dist(pc.p[i],pc.p[i+1])>1e-7) segs.push(pc.ws?{a:pc.p[i],b:pc.p[i+1],wa:pc.ws[i],wb:pc.ws[i],pi,i}:{a:pc.p[i],b:pc.p[i+1],wa:w*(pc.m?pc.m[i]:1),wb:w*(pc.m?pc.m[i+1]:1),pi,i});});
  const n=segs.length, nr=q=>{const u=norm(sub(q.b,q.a));return V(-u.y,u.x);};
  const junction=(p,q)=>{
    const wp=p.wb, wq=q.wa; if(wp<1e-9&&wq<1e-9) return q.a;
    const n1=nr(p),n2=nr(q),a1=add(p.a,mul(n1,wp)),d1=sub(p.b,p.a),a2=add(q.a,mul(n2,wq)),d2=sub(q.b,q.a),den=d1.x*d2.y-d1.y*d2.x,l=Math.hypot(d1.x,d1.y)*Math.hypot(d2.x,d2.y);
    /* two runs that are nearly in line: step from one width to the other. A true mitre here would shoot far off to the side. */
    /* owner, 2026-12-10: a corner's leg that runs straight on into a plain side (no edge, so no depth there) ends in a
       point on the outline. Half its width was kept at that point with no depth: a flat sliver the export could not close */
    if(Math.abs(den)<0.35*l&&(d1.x*d2.x+d1.y*d2.y)>0){
      if((wq<1e-9&&!pcs[q.pi].join&&pcs[p.pi].join)||(wp<1e-9&&!pcs[p.pi].join&&pcs[q.pi].join)) return q.a;
      return add(q.a,mul(norm(add(n1,n2)),(wp+wq)/2));
    }
    const t=((a2.x-a1.x)*d2.y-(a2.y-a1.y)*d2.x)/den, x=add(a1,mul(d1,t));
    /* an edge that ends against a plain side stays within that side */
    let lim=Math.max(wp,wq)*1.6+0.01; if(wq<1e-9)lim=Math.min(lim,Math.hypot(d2.x,d2.y)*0.9); if(wp<1e-9)lim=Math.min(lim,Math.hypot(d1.x,d1.y)*0.9);
    return dist(x,q.a)>lim?add(q.a,mul(norm(sub(x,q.a)),lim)):x;
  };
  segs.forEach((q,k)=>{
    const p=segs[(k-1+n)%n];
    if(dist(p.b,q.a)<1e-4){const j=junction(p,q);pcs[q.pi].inner[q.i]=j;pcs[p.pi].inner[p.i+1]=j;}
    else{pcs[q.pi].inner[q.i]=add(q.a,mul(nr(q),q.wa));pcs[p.pi].inner[p.i+1]=add(p.b,mul(nr(p),p.wb));}
  });
  /* a short run can be swallowed by the edges either side of it: its inset then runs backwards and would stick out of the stone.
     Such runs are closed up to the point where their neighbours' insets cross. */
  const gi=(q,e2)=>pcs[q.pi].inner[q.i+e2], si=(q,e2,v)=>{pcs[q.pi].inner[q.i+e2]=v;};
  const back=q=>{const a2=gi(q,0),b2=gi(q,1);return (b2.x-a2.x)*(q.b.x-q.a.x)+(b2.y-a2.y)*(q.b.y-q.a.y)<-1e-9;};
  const offL=q=>{const m=nr(q);return [add(q.a,mul(m,q.wa)),add(q.b,mul(m,q.wb))];};
  /* runs already closed up count as part of the next closing, so the crossing is always taken between two live neighbours */
  const dead=q=>(q.wa>1e-9||q.wb>1e-9)&&dist(gi(q,0),gi(q,1))<1e-9;
  /* owner, 2026-12-10: each pass closes a fold one run further back, and a scalloped line has many short runs: at the top
     corner of a stone scalloped along the top and both sides, a 1" bevel (the Scalloped border's margin, or a Bevel set on
     those edges) folded over 20 runs and 8 passes left it folded (the panel crossed itself, 3 to 38 open edges). 40 passes */
  for(let pass=0;pass<40&&n>3;pass++){
    let any=false;
    for(let k0=0;k0<n;k0++){
      if(!back(segs[k0])) continue;
      let k=k0, j=k0, guard=0;
      while(guard++<n-3&&(back(segs[(j+1)%n])||dead(segs[(j+1)%n]))) j++;
      while(guard++<n-3&&dead(segs[(k-1+n)%n])) k--;
      const P=segs[((k-1)%n+n)%n], Q=segs[(j+1)%n], lp=offL(P), lq=offL(Q), d1=sub(lp[1],lp[0]), d2=sub(lq[1],lq[0]), den=d1.x*d2.y-d1.y*d2.x;
      let X=lerp(gi(segs[(k%n+n)%n],0),gi(segs[j%n],1),0.5);
      if(Math.abs(den)>1e-9){const t=((lq[0].x-lp[0].x)*d2.y-(lq[0].y-lp[0].y)*d2.x)/den, c=add(lp[0],mul(d1,t)), far=Math.max(P.wb,Q.wa,0.1)*4+dist(segs[(k%n+n)%n].a,segs[j%n].b);if(dist(c,segs[k0].a)<far)X=c;}
      for(let m=k;m<=j;m++){const sg=segs[(m%n+n)%n];si(sg,0,X);si(sg,1,X);}
      if(dist(P.b,segs[(k%n+n)%n].a)<1e-4) si(P,1,X); if(dist(segs[j%n].b,Q.a)<1e-4) si(Q,0,X);
      any=true; k0=Math.max(k0,j);
    }
    if(!any) break;
  }
  /* owner, 2026-12-10 (third review): where the inner line crosses itself further round, the piece of it between the two
     crossing runs is closed up to the crossing point. A scalloped line's low points (cusps) mitre deep into the face; at the
     top corner of a stone scalloped all round, the top's last cusp and the side's first one reached past each other, the
     panel's outline crossed itself and the Scalloped border's margin left the stone open (14 to 106 edges) and laid flat
     the face bigger than the stone. The shorter way round between them is closed up, a few times over */
  const cut=(a,b,c,d)=>{const r=sub(b,a), s=sub(d,c), den=r.x*s.y-r.y*s.x; if(Math.abs(den)<1e-12) return null;
    const t=((c.x-a.x)*s.y-(c.y-a.y)*s.x)/den, u=((c.x-a.x)*r.y-(c.y-a.y)*r.x)/den; return t>1e-6&&t<1-1e-6&&u>1e-6&&u<1-1e-6?add(a,mul(r,t)):null;};
  for(let pass=0;pass<8&&n>3;pass++){
    let any=false;
    for(let i=0;i<n;i++){
      const A=gi(segs[i],0), B=gi(segs[i],1); if(dist(A,B)<1e-9) continue;
      for(let s=2;s<=Math.floor(n/2);s++){
        const q=segs[(i+s)%n], C=gi(q,0), D=gi(q,1); if(dist(C,D)<1e-9) continue;
        const X=cut(A,B,C,D); if(!X) continue;
        si(segs[i],1,X); for(let m=1;m<s;m++){const sg=segs[(i+m)%n];si(sg,0,X);si(sg,1,X);} si(q,0,X);
        any=true; break;
      }
    }
    if(!any) break;
  }
  /* owner, 2026-12-10: two points of the inner line closer together than 0.004" are made one. A fold closed up next to a
     run that was not leaves its point a hair from the next one, nearly in line with the point before (0.0015" apart and
     0.0004" off the line on Shell Rock all round a Serpentine or Oval top with OG corners): closer than the export can
     tell apart, so its sealing split the same few triangles round and round and left the stone open there (6 edges) */
  for(let k=0;k<n;k++){
    const q=segs[k], a=gi(q,0), b=gi(q,1), d=dist(a,b); if(!(d>0&&d<0.004)) continue;
    const nx=segs[(k+1)%n]; si(q,1,a); if(nx!==q&&dist(q.b,nx.a)<1e-4&&nx.pi!==q.pi) si(nx,0,a);
  }
  return pcs;
}
/* owner, 2026-12-10: where a border's band (Shell Rock) ends against a plain side. pcs: the outline's pieces after insetRing.
   A band along the top only ends at the two top corners, and the plain sides have no width to mitre with: the edge code
   kept such an end "within that side", which on a curved side (short segments) or at a check corner pinched the band to
   about an inch whatever width was typed. A band is not an edge that runs out; it is a strip of one width, so its end is
   worked out here instead:
   - its interior contour is carried straight on (or cut back) to where it meets the stone's outline (X). The outline
     between the corner and X is the band's too: those points get X as their inner point, and X is added to the piece it
     lies on, so the panel, the band, the side and the drawing all share it;
   - where the contour does not run into the outline nearby (a top that turns smoothly into the side), the band is cut
     square across at the corner.
   Sets on the band's piece: pre, post (the outline it also takes, before and after its own points); sw on a plain piece
   it takes part of, and tk (owner, 2026-12-10): for each of that piece's points whether the band has it (the stone is
   lowered there with the band, sb-3d.js). A piece that gets X is given its own copy of its points first. */
function bandEnds(pcs){
  const n=pcs.length, isB=r=>!!(r.ed&&r.ed.band&&r.w>0&&r.p.length>1), plain=r=>!r.ed, cr=(a,b)=>a.x*b.y-a.y*b.x, dot=(a,b)=>a.x*b.x+a.y*b.y;
  pcs.forEach(r=>{r.pre=null;r.post=null;r.sw=false;r.tk=null;});
  const tkSet=(z,m)=>{if(!z.tk)z.tk=z.p.map(()=>false);z.tk[m]=true;};
  if(n<2||!pcs.some(isB)) return pcs;
  const segD=(p,a,b)=>{const d=sub(b,a), l=dot(d,d), t=l?Math.max(0,Math.min(1,dot(sub(p,a),d)/l)):0;return dist(p,add(a,mul(d,t)));};
  /* where the line a-b (b not included unless open: then it runs on past b) first meets c-d: how far along a-b, or null */
  const meet=(a,b,c,d)=>{const r=sub(b,a), q=sub(d,c), den=cr(r,q); if(Math.abs(den)<1e-12) return null;
    const t=cr(sub(c,a),q)/den, f=cr(sub(c,a),r)/den; return f>=-1e-9&&f<=1+1e-9?{t,at:f<1e-7?c:f>1-1e-7?d:null}:null;};
  const endOf=(r,i,dir)=>{
    const L=r.p.length-1, e=dir>0?L:0, w=r.w, far=k=>dir>0?k:L-k;       /* far(k): the k-th point counted towards this end */
    /* the half of the piece nearest this end, walking out to the corner, without points that repeat */
    const m0=dir>0?Math.floor(L/2):Math.ceil(L/2), seq=[]; for(let k=m0;;k+=dir){if(!seq.length||dist(r.p[seq[seq.length-1]],r.p[k])>1e-7)seq.push(k);if(k===e)break;}
    if(seq.length<2||seq[seq.length-1]!==e) return;
    const P=seq.map(k=>r.p[k]), S=P.length-1, b=P[S];
    const nOf=t=>{const v=norm(sub(P[t+1],P[t])), u=dir>0?v:mul(v,-1);return V(-u.y,u.x);};       /* into the face, for the run P[t]..P[t+1] */
    const nrm=nOf(S-1), v=norm(sub(b,P[S-1])), Q=add(b,mul(nrm,w));
    /* the contour of this half, worked out for the band alone: each point of the outline moved in by the width, mitred;
       a point that comes closer to the band's own line than the width (a tight curve folds the contour over) is left out */
    const okPt=q=>{for(let k=0;k<L;k++) if(segD(q,r.p[k],r.p[k+1])<w-1e-6) return false; return true;};
    const C=[{q:m0===(dir>0?0:L)?add(lerp(P[0],P[1],0.5),mul(nOf(0),w)):r.inner[m0],t:0}];
    for(let t=1;t<S;t++){
      /* the true mitre: the width away from both runs (never further out than 1.6 times the width, as insetRing has it) */
      const n1=nOf(t-1), n2=nOf(t), k=1+dot(n1,n2), q=add(P[t],mul(add(n1,n2),w/Math.max(k,2/(1.6*1.6))));
      if(okPt(q)) C.push({q,t});
    }
    const qOk=okPt(Q); if(qOk) C.push({q:Q,t:S});
    /* the plain pieces that follow the corner, in the order they are met */
    const walk=[]; let ext=0, lead=true;
    for(let s=1;s<n;s++){const j=((i+dir*s)%n+n)%n, q=pcs[j]; if(!plain(q)) break; walk.push(j);
      if(!q.join) lead=false; else if(lead) q.p.forEach(z=>{ext=Math.max(ext,dot(sub(z,b),v));});}
    if(!walk.length) return;
    const hit=(a,c,open,lim)=>{let best=null;
      walk.forEach((j,s)=>{const q=pcs[j];for(let m=0;m<q.p.length-1;m++){const x=meet(a,c,q.p[m],q.p[m+1]);if(!x||x.t<1e-9||(!open&&x.t>1+1e-9)||(open&&x.t>lim))continue;
        if(!best||x.t<best.t-1e-9)best={t:x.t,j,m,s,at:x.at||add(a,mul(sub(c,a),x.t))};}});
      return best;};
    /* 1. the contour runs into the outline before it gets to the corner (a side that leans or curves in): it stops there */
    let best=null, cut=C.length-1;
    for(let k=0;k<C.length-1&&!best;k++){best=hit(C[k].q,C[k+1].q,false);if(best)cut=k;}
    /* 2. it gets to the corner and is carried straight on to the outline, when that is near (shaped corners count as near) */
    if(!best&&qOk){const reach=2*w+ext+1e-6, len=1; best=hit(Q,add(Q,mul(v,len)),true,reach);
      /* a line that lies along the contour (a check corner as tall as the band is wide): the first of its points */
      if(!best) walk.forEach((j,s)=>pcs[j].p.forEach((z,m)=>{const zq=sub(z,Q), tz=dot(zq,v);if(Math.abs(cr(zq,v))<1e-6&&tz>-1e-6&&tz<=reach&&(!best||tz<best.t))best={t:tz,j,m:Math.max(0,m-1),s,at:z};}));}
    const take=[]; let end;
    const own=q=>{if(!q.own2){q.p=q.p.slice();q.own2=true;}};
    if(best){
      const q=pcs[best.j]; let idx=q.p.findIndex(z=>dist(z,best.at)<1e-6);
      /* owner, 2026-12-10: a point of the piece a hair away (under 0.03", not its first or last) is moved there instead of
         another being put beside it. Put 0.016" from a point of an OG corner, the point left was 0.0007" off the line
         through its neighbours: closer than the export can tell from a line, and the stone was open there (Shell Rock along
         the top of an Oval or Serpentine top 48 x 10 x 30, 6 open edges) */
      if(idx<0) for(const k of [best.m,best.m+1]) if(k>0&&k<q.p.length-1&&dist(q.p[k],best.at)<0.03&&idx<0){own(q);q.p[k]=best.at;q.inner[k]=best.at;idx=k;}
      if(idx<0){own(q);idx=best.m+1;q.p.splice(idx,0,best.at);q.inner.splice(idx,0,best.at);if(q.tk)q.tk.splice(idx,0,false);if(q.ws)q.ws.splice(best.m,0,q.ws[best.m]);if(q.none)q.none.splice(best.m,0,q.none[best.m]);if(q.mix)q.mix.splice(best.m,0,q.mix[best.m]);}
      end=q.p[idx];
      for(let s=0;s<=best.s;s++){const z=pcs[walk[s]], last=s===best.s, N=z.p.length;
        for(let c=0;c<N;c++){const m=dir>0?c:N-1-c; if(last&&(dir>0?m>=idx:m<=idx)) break; z.inner[m]=end; z.sw=true; tkSet(z,m); take.push(z.p[m]);}}
      take.push(end);
    } else {
      /* 3. neither (a top that turns smoothly into the side, or a band wider than the notch beside it is deep): cut
         across at the corner, as far as the contour. Square across; or straight on along the piece that follows, when
         that goes into the face nearly square (the wall of a notch), so no sliver is left between the cut and that wall */
      const nb=pcs[walk[0]], N=nb.p.length, g0=nb.p[dir>0?0:N-1], g1=nb.p[dir>0?1:N-2], dn=norm(sub(g1,g0)), dc=dist(g0,g1)>1e-7&&dot(dn,nrm)>0.82?dn:nrm;
      let tc=3*w; end=null;
      for(let k=0;k<C.length-1;k++){const x=meet(b,add(b,dc),C[k].q,C[k+1].q);if(x&&x.t>1e-9&&x.t<tc-1e-9){tc=x.t;end=add(b,mul(dc,x.t));cut=k;}}
      if(!end){end=qOk?Q:C[C.length-1].q;cut=C.length-1;}
      /* points of the outline that lie on that cut are the band's too (a notch beside the band) */
      const len=dist(b,end), on=z=>{const zb=sub(z,b), tt=dot(zb,dc);return Math.abs(cr(zb,dc))<1e-6&&tt>-1e-9&&tt<len+1e-6;};
      let stop=0; for(let c=0;c<N;c++){const m=dir>0?c:N-1-c;if(!on(nb.p[m]))break;stop=c;}
      const X=nb.p[dir>0?stop:N-1-stop];
      for(let c=0;c<=stop;c++){const m=dir>0?c:N-1-c;nb.inner[m]=X;take.push(nb.p[m]);if(c<stop){nb.sw=true;tkSet(nb,m);}}
    }
    /* the piece's inner points, point for point with its own: the contour up to where it stops, the stop after that */
    const keep=C.slice(0,cut+1); let c=0;
    for(let t=1;t<=S;t++){
      while(c<keep.length-1&&keep[c+1].t<=t) c++;
      const at=keep[c].t===t?keep[c].q:(c<keep.length-1?keep[c+1].q:end), from=seq[t-1], to=seq[t];
      for(let k=from+dir;;k+=dir){r.inner[k]=at;if(k===to)break;}
    }
    r.inner[e]=end;
    if(dir>0) r.post=take; else r.pre=take.reverse();
  };
  const conn=(a,b)=>dist(a.p[a.p.length-1],b.p[0])<1e-4, ends=[];
  pcs.forEach((r,i)=>{
    if(!isB(r)) return; const nx=pcs[(i+1)%n], pv=pcs[(i-1+n)%n];
    if(plain(nx)&&nx.p.length>1&&conn(r,nx)) ends.push([r,i,1]);
    if(plain(pv)&&pv.p.length>1&&conn(pv,r)) ends.push([r,i,-1]);
  });
  /* the plain pieces a band ends against have no width: their inner points are their own points (insetRing, working the
     band's end out as an edge's, may have moved them), but for an end that meets a real edge further round */
  const near=new Set(); ends.forEach(([r,i,dir])=>{for(let s=1;s<n;s++){const j=((i+dir*s)%n+n)%n;if(!plain(pcs[j]))break;near.add(j);}});
  near.forEach(j=>{const q=pcs[j], N=q.p.length-1, free=o=>plain(o)||isB(o);
    q.inner=q.p.map((z,m)=>(m===0&&!free(pcs[(j-1+n)%n]))||(m===N&&!free(pcs[(j+1)%n]))?q.inner[m]:z);});
  ends.forEach(a=>endOf(a[0],a[1],a[2]));
  pcs.forEach(r=>{delete r.own2;});
  return pcs;
}
function tagRun(path,tagOf,pieces){
  let cur=null;
  for(let i=0;i<path.length-1;i++){
    const a=path[i],b=path[i+1]; if(dist(a,b)<1e-6) continue;
    const d=norm(sub(b,a)), tag=tagOf(V(d.y,-d.x),lerp(a,b,0.5));
    if(cur&&cur.tag===tag) cur.p.push(b); else {cur={tag,p:[a,b]};pieces.push(cur);}
  }
}
function specialOutline(e,L,H){
  const t=typeOf(e.outline,'outline');
  const pts=sampleNodes(t.nodes,p=>V(p.x*L,Math.max(0,p.y)*H));
  const start=V(pts[0].x,0), end=V(pts[pts.length-1].x,0); pts[0]=start; pts[pts.length-1]=end;
  const pieces=[{tag:'bottom',p:[start,end]}];
  tagRun(pts.slice().reverse(),(n,m)=>n.x>0.7?'right':n.x<-0.7?'left':n.y>=0?'top':(m.x<L/2?'left':'right'),pieces);
  return Object.assign(closeOutline(pieces),{shoulder:H});
}
/* a crown top (ridge, apex): how high it rises and its line seen from the front, s 0 at the shoulder to 1 at the ridge */
/* a border, along the top (and the sides) of an upright piece. Its type says what it does (sb-data.js), in two parts
   that do not depend on each other:
   rep   one repeat of a line run along the outline (Scalloped). The ends of each side stay where they are, so the corners
         and the faces keep their places; everything after (3D, the exact solid, the flat faces) follows the outline it gives.
   band  a strip on the face from the outline in to an interior contour (Shell Rock: rock pitch that comes onto the face).
         The outline is not changed by it. w: how far it comes onto the face (the piece's border.band, else the type's);
         faces: the front, or the front and the back (the piece's border.faces). See bandEdge.
         owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4" to 3/8"". depth: how far the
         band lies below the polished face (the piece's border.below, else the type's band.depth, else 0: level with the
         face). 0 to 1" (the shop's range is 1/4" to 3/8"), and never more than three tenths of the stone's thickness. */
function borderOf(e){
  const b=e.border; if(!b||!b.type) return null;
  const t=typeOf(b.type,'border'); if(!t||t.id!==b.type||t.kind!=='border'||!t.nodes) return null;
  const d=t.def||{}, num=(v,f)=>v!=null&&v!==''&&isFinite(+v)&&+v>=0?+v:f, tb=t.band&&+t.band.w>0?t.band:null;
  const rep=t.repeat!==false?{pitch:Math.max(0.5,num(b.pitch,+d.w||4)||4),depth:num(b.depth,+d.h||0.75),jitter:+t.jitter||0}:null;
  /* the band stays well inside the face: at most three tenths of the smaller of the Length and the Height */
  const room=Math.max(0.25,0.3*Math.min(+((e.dims||{}).length)||1e6,+((e.dims||{}).height)||1e6));
  const band=tb?{w:Math.max(0.25,Math.min(room,num(b.band,+tb.w)||+tb.w)),fin:tb.finish||'rock',faces:b.faces==='both'?['front','back']:['front'],
    depth:bandDepth(num(b.below,num(tb.depth,0)),e)}:null;
  /* owner, 2026-12-10: the margin (Scalloped) follows the cut line in by its width and down by its drop, in its own
     finish; at most the same three tenths in, and 0 typed is none. Only where the repeat cuts (a depth), and not with a band */
  const tm=!band&&rep&&rep.depth>0&&t.margin&&+t.margin.w>0&&+t.margin.d>0?t.margin:null, mt=tm?typeOf(tm.profile||'edge:bevel','edge'):null;
  const mw=tm?num(b.margin,+tm.w):0, md=tm?num(b.mdepth,+tm.d):0;
  /* owner, 2026-12-10 (third review): and at most half a scallop (half the pitch). A margin wider than that swallows the
     scallops it follows: at a 2" pitch a 1" margin went past the stone's top corners and the face laid flat came out 39" x
     26" on a 36" x 24" stone */
  const margin=tm&&mt&&mt.id===(tm.profile||'edge:bevel')&&mt.nodes&&mw>0&&md>0?{w:Math.max(0.125,Math.min(room,rep.pitch/2,mw)),d:Math.max(0.0625,md),t:mt,
    fin:b.mfinish||tm.finish||'polished',faces:b.faces==='both'?['front','back']:['front']}:null;
  if(!rep&&!band) return null;
  /* owner, 2026-12-14: every border picks its own edges (b.sides: any of top/bottom/left/right, the bottom included), "so
     it goes by edge" — a band (Shell Rock) and a repeat (Scalloped) alike. Older data that kept where (the top, or the
     top and both sides) is read that way when it has no sides. */
  const where=Array.isArray(b.sides)?b.sides.filter(s=>s==='top'||s==='bottom'||s==='left'||s==='right')
    :(b.where==='all'?['top','left','right']:['top']);
  return {t,rep,band,margin,where,fin:band?band.fin:(b.finish||'polished')};
}
/* owner, 2026-12-10: how far a band lies below the polish, held to 0 to 1" and to three tenths of the stone's thickness */
const BAND_DEPTH_MAX=1;
const bandDepth=(v,e)=>{const W=+((e&&e.dims)||{}).width||1e6;return Math.max(0,Math.min(BAND_DEPTH_MAX,0.3*W,isFinite(+v)?+v:0));};
/* the piece's border as it is kept (P.border): the type, where it goes, and the sizes typed ('' is the type's own) */
/* owner, 2026-12-10: a band (Shell Rock) starts along the top and both sides, where the rock pitch of the sides comes onto
   the face; a repeat (Scalloped) starts along the top. Changing between two borders of the same sort keeps where it goes. */
const borderBand=id=>{const t=id?typeOf(id,'border'):null;return !!(t&&t.id===id&&t.band&&+t.band.w>0);};
const newBorder=(type,was)=>{const bd=borderBand(type),o={type,where:was&&was.where&&borderBand(was.type)===bd?was.where:(bd?'all':'top'),pitch:'',depth:'',band:'',below:'',margin:'',mdepth:'',mfinish:'',faces:(was&&was.faces)||'front'};
  /* a band carries its own per-edge sides; kept when switching from one band to another, else the shoulder and both sides */
  if(bd)o.sides=was&&Array.isArray(was.sides)&&borderBand(was.type)?was.sides.slice():['top','left','right'];
  return o;};
/* owner, 2026-12-10: under a Ridge or Apex top (crown) a repeat is cut down the sides only. The top of the walls is the
   straight line the four slopes rise from; cut into it, the slopes had nothing to sit on (the stone was open all along
   the top, 260 edges). So "the top" cuts nothing there and "the top and both sides" cuts both sides, the same in the
   drawing, the 3D view, the faces laid flat and the quote (the run is the sides). A band (Shell Rock) is on the face and
   goes along the shoulder as before. */
function borderOutline(o,e,crown){
  const B=borderOf(e); if(!B) return o;
  /* the band: priced by the length it runs along, on each face that carries it. Not made on a stone with wings (bandOn) */
  const band=B.band&&!o.wings?B.band:null, cut=!!(B.rep&&B.rep.depth>0);
  /* every piece that carries it: the sides it goes along, and a shaped corner (round, check, OG) between two of them */
  const along=o.pieces.filter(pc=>pc.tag&&bandSides(pc.tag).every(f=>B.where.includes(f))&&pc.p.length>1).reduce((t,pc)=>t+plen(pc.p),0);
  if(!cut) return band?Object.assign({},o,{border:{t:B.t,run:along*band.faces.length,fin:B.fin,band}}):o;
  const R=B.rep;
  let ar=0; o.poly.forEach((p,i)=>{const q=o.poly[(i+1)%o.poly.length];ar+=p.x*q.y-q.x*p.y;});
  const sg=ar>=0?1:-1, M=sampleNodes(B.t.nodes,p=>V(Math.max(0,Math.min(1,p.x)),Math.max(0,Math.min(1,p.y))));
  const mAt=u=>{for(let i=1;i<M.length;i++){if(u<=M[i].x||i===M.length-1){const a=M[i-1],b=M[i],k=b.x-a.x>1e-9?Math.max(0,Math.min(1,(u-a.x)/(b.x-a.x))):0;return a.y+(b.y-a.y)*k;}}return 0;};
  let seed=20261210; const rnd=()=>{seed=(seed*16807)%2147483647;return seed/2147483647;};
  let run=0;
  const pieces=o.pieces.map(pc=>{
    if(!B.where.includes(pc.tag)||(crown&&pc.tag==='top')||pc.p.length<2) return pc;
    const Q=pc.p, cum=[0]; for(let i=1;i<Q.length;i++) cum.push(cum[i-1]+dist(Q[i-1],Q[i]));
    const len=cum[cum.length-1]; if(len<R.pitch*0.6) return pc;
    /* an even count on the top keeps a point in the middle, so a top that peaks there keeps its Height */
    const n=pc.tag==='top'&&!R.jitter?2*Math.max(1,Math.round(len/R.pitch/2)):Math.max(1,Math.round(len/R.pitch));
    /* owner, 2026-12-14: the scallops point outwards. The points sit on the outline — at the two corners and at every
       repeat boundary (bnd, 0..1 along the side) — and the round scoop is cut in between them, so each side begins and
       ends with a point on the outline. The line that follows it in (the margin) and the corner it shares with the next
       side both have room there, where the old inward-pointing scallops started each side mid-scoop and left none. Each
       scoop takes its own share of the depth (fac); the node profile (mAt) is 0 at the boundaries, deepest mid-scoop. */
    const bnd=[],fac=[]; for(let k=0;k<=n;k++) bnd.push(k/n+(k>0&&k<n&&R.jitter?(rnd()-0.5)*0.6*R.jitter/n:0));
    for(let k=0;k<n;k++) fac.push(1-(R.jitter?rnd()*0.55*R.jitter:0));
    const at=s=>{let i=1;while(i<Q.length-1&&cum[i]<s)i++;const a=Q[i-1],b=Q[i],sl=cum[i]-cum[i-1],k=sl>1e-9?(s-cum[i-1])/sl:0,tx=sl>1e-9?(b.x-a.x)/sl:1,ty=sl>1e-9?(b.y-a.y)/sl:0;return {p:lerp(a,b,k),n:V(-ty*sg,tx*sg)};};
    const out=[Q[0]], K=10;
    /* one scoop over [t0,t1]: u runs 0..1, the depth 0 at each end (a point on the outline) and deepest in the middle */
    const span=(t0,t1,f)=>{for(let j=1;j<=K;j++){const u=j/K, a=at((t0+(t1-t0)*u)*len), dep=R.depth*mAt(u)*f;out.push(add(a.p,mul(a.n,dep)));}};
    for(let k=0;k<n;k++) span(bnd[k],bnd[k+1],fac[k]);
    out[out.length-1]=Q[Q.length-1]; run+=len;
    return Object.assign({},pc,{p:out});
  });
  /* nothing cut (the top only, under a Ridge or Apex top; sides too short for one repeat): no border, and none on the quote */
  if(!run&&!band) return o;
  /* the margin (Scalloped) is priced by the run the repeat is cut along, on each face that carries it (none with wings: bandOn) */
  const margin=B.margin&&run&&!o.wings?Object.assign({},B.margin,{run:run*B.margin.faces.length}):null;
  return Object.assign({},o,closeOutline(pieces),{border:{t:B.t,run:band?along*band.faces.length:run,fin:B.fin,pitch:R.pitch,depth:R.depth,band,margin}});
}
function crownOf(e,H,W){
  if(e.outlineMode==='special') return null;
  const t=typeOf(e.top,'top'); if(!t||!t.crown||!t.nodes) return null;
  let tn=t.nodes; if(e.flip&&!isSym(tn,'top')) tn=mirrorPath(tn,'top');
  const S=sampleNodes(tn,p=>p), maxY=Math.max(...S.map(p=>p.y)), R0=Math.max(0,Math.min(+e.rise||0,H-1));
  if(maxY<0.001||R0<=0.001) return null;
  /* the side profile, the top seen from the end: x 0 at the front edge to 1 at the back edge, s 0 at the shoulder to 1 at
     full rise (owner, 2026-12-10). None (a crown made before it): the straight fall from the middle, SB.crownSide */
  const G=Array.isArray(t.side)&&t.side.length>1?sampleNodes(t.side,p=>p):[], gy=G.length?Math.max(...G.map(p=>p.y)):0;
  /* owner, 2026-12-10: both lines count as they are drawn, y 1 (the top guide) being the full Rise in both drawings, so
     the top is the lower of the two lines at every point. Each line used to be stretched to the full Rise on its own: a
     side profile drawn to half the top guide still gave a top of the full Rise, and a lower hump under a full-height
     front line could not be drawn. The top is as high as the lower of the two lines' high points (M): the part of a
     line above that is cut off level there, and the crown is R = Rise x M high, the way an ordinary top is Rise x its
     highest point. The standard tops reach the top guide in both drawings, so they do not change. */
  const M=gy>0.001?Math.min(maxY,gy):maxY, R=Math.min(R0*M,H-1); if(R<=0.001) return null;
  const cut=L=>{const o=[], n=L.length, c01=v=>Math.max(0,Math.min(1,v));
    L.forEach((p,i)=>{const y=Math.max(0,p.y), q=i?L[i-1]:null, qy=q?Math.max(0,q.y):0;
      if(q&&((qy<M-1e-9&&y>M+1e-9)||(qy>M+1e-9&&y<M-1e-9))) o.push({x:c01(q.x+(p.x-q.x)*(M-qy)/(y-qy)),s:1});
      if(y<=M+1e-9||i===0||i===n-1) o.push({x:c01(p.x),s:Math.min(y,M)/M});});
    return o;};
  /* owner, 2026-12-10: a point of the side profile within 0.02" of where the profile starts or ends (on the stone) is left
     out. One drawn 0.0024 of the thickness in from the edge, under a curved front line with a low Rise (0.5", 4" thick),
     made a first slope 0.01" wide and 0.004" high along the whole edge, thinner than the export can tell from a line, and
     the stone was open along it (32 edges) */
  const near=(p,q)=>W>0&&Math.hypot((p.x-q.x)*W,(p.s-q.s)*R)<0.02, tidy=L=>L.filter((p,i)=>i===0||i===L.length-1||(!near(p,L[0])&&!near(p,L[L.length-1])));
  return {R,M,sil:cut(S),side:gy>0.001?tidy(cut(G)):null};
}
function rectProf(W,H){return Object.assign(closeOutline([{tag:'bottom',p:[V(0,0),V(W,0)]},{tag:'back',p:[V(W,0),V(W,H)]},{tag:'top',p:[V(W,H),V(0,H)]},{tag:'front',p:[V(0,H),V(0,0)]}]),{faces:FD.rect});}
function profileOf(e,W,H){
  const t=typeOf(e.profile,'profile');
  /* a section kept as data (sb-data.js): rectangle, slant, bevel and any other with a sect */
  if(Array.isArray(t.sect)&&t.sect.length>2){
    const pv={W,H}; (t.params||[]).forEach(p=>{pv[p.id]=Math.max(0,Math.min(+((e.prof||{})[p.id])||0,(p.room==='W'?W:H)-1));});
    const val=c=>typeof c==='number'?c:Object.keys(c||{}).reduce((s,k)=>s+(+c[k]||0)*(+pv[k]||0),0);
    const Q=t.sect.map(r=>V(val(r[1]),val(r[2])));
    const pcs=t.sect.map((r,i)=>({tag:r[0],p:[Q[i],Q[(i+1)%Q.length]]})).filter(pc=>Math.hypot(pc.p[1].x-pc.p[0].x,pc.p[1].y-pc.p[0].y)>1e-9);
    const ex={faces:FD[t.faces]||FD.rect}, ft=(t.frontTop||[]).find(g=>pcs.some(pc=>pc.tag===g));
    if(ft) ex.frontTop=ft; if(t.frontFace) ex.frontFace=t.frontFace;
    return Object.assign(closeOutline(pcs),ex);
  }
  const pts=sampleNodes(t.nodes,p=>V(Math.min(1,Math.max(0,p.x))*W,Math.max(0,p.y)*H));
  pts[0]=V(0,0); pts[pts.length-1]=V(W,0);
  const pieces=[{tag:'bottom',p:[V(0,0),V(W,0)]}];
  tagRun(pts.slice().reverse(),n=>n.x>0.7?'back':n.x<-0.7?'front':n.y>=0?'top':(n.x>0?'back':'front'),pieces);
  return Object.assign(closeOutline(pieces),{faces:FD.rect});
}
/* a slant or bevel with a shaped top.
   Slant: the slant face keeps its angle and the top is cut down to the top profile, so the top nosing gets deeper where the top is lower.
   Bevel: the top keeps its slope and moves down with the profile, so the front edge follows the same curve as the back. */
function topLift(e,L,W,H){
  const gen=typeOf(e.profile,'profile').gen; if(gen!=='slant'&&gen!=='bevel') return null;
  let tn=typeOf(e.top,'top').nodes; if(e.flip&&!isSym(tn,'top')) tn=mirrorPath(tn,'top');
  const S=sampleNodes(tn,p=>p), maxY=Math.max(...S.map(p=>p.y)), minY=Math.min(...S.map(p=>p.y));
  if(maxY-minY<0.001) return null;
  const fn=Math.max(0,Math.min(e.prof.frontNosing,H-1)), tnW=Math.max(0,Math.min(e.prof.topNosing,W-1)), dr=Math.max(0,Math.min(e.prof.drop,H-1));
  const floor=gen==='slant'?fn+0.25:dr+0.5, room=gen==='slant'?H-fn-0.5:H-dr-0.5;
  const R=Math.min(Math.max(0,e.rise),room/Math.max(maxY-Math.min(0,minY),0.0001)), base=H-R*maxY;
  if(R<=0.001) return null;
  const top=S.map(p=>V(p.x*L,Math.max(floor,base+p.y*R))), zf=hh=>(H-fn)>1e-6?(hh-fn)/(H-fn)*(W-tnW):W-tnW;
  const section=gen==='slant'
    ?hh=>Object.assign(closeOutline([{tag:'bottom',p:[V(0,0),V(W,0)]},{tag:'back',p:[V(W,0),V(W,hh)]},{tag:'topNosing',p:[V(W,hh),V(zf(hh),hh)]},{tag:'face',p:[V(zf(hh),hh),V(0,fn)]},fn>0&&{tag:'frontNosing',p:[V(0,fn),V(0,0)]}].filter(Boolean)),{faces:FD.slant})
    :hh=>Object.assign(closeOutline([{tag:'bottom',p:[V(0,0),V(W,0)]},{tag:'back',p:[V(W,0),V(W,hh)]},{tag:'top',p:[V(W,hh),V(0,hh-dr)]},{tag:'front',p:[V(0,hh-dr),V(0,0)]}]),{faces:FD.bevel});
  const cut=hh=>cutProfile(section(hh),{id:'main',kind:'profile',dims:e.dims},e);
  /* the height of the top at any point along the length */
  const hAt=x=>{let i=1;while(i<top.length-1&&top[i].x<x)i++;const a=top[i-1],b=top[i],k=(b.x-a.x)?Math.max(0,Math.min(1,(x-a.x)/(b.x-a.x))):0;return a.y+(b.y-a.y)*k;};
  return {gen,top,fn,dr,base,hL:top[0].y,hR:top[top.length-1].y,section:cut,hAt,topTag:gen==='slant'?'topNosing':'top'};
}
function rectFront(L,H,pr){return closeOutline([{tag:'bottom',p:[V(0,0),V(L,0)]},{tag:'right',p:[V(L,0),V(L,H)]},{tag:(pr&&pr.frontTop)||'top',p:[V(L,H),V(0,H)]},{tag:'left',p:[V(0,H),V(0,0)]}]);}
function holeShape(v,cx,cy,w,hh){
  const o=[];
  if(v==='square') return [V(cx-w/2,cy-hh/2),V(cx+w/2,cy-hh/2),V(cx+w/2,cy+hh/2),V(cx-w/2,cy+hh/2)];
  if(v==='circle'){for(let i=0;i<28;i++){const a=i/28*Math.PI*2;o.push(V(cx+Math.cos(a)*w/2,cy+Math.sin(a)*hh/2))}return o;}
  if(v==='heart'){for(let i=0;i<40;i++){const t=i/40*Math.PI*2;const x=16*Math.pow(Math.sin(t),3),y=13*Math.cos(t)-5*Math.cos(2*t)-2*Math.cos(3*t)-Math.cos(4*t);o.push(V(cx+x/32*w,cy+(y+2.5)/29*hh))}return o;}
  const a=w*0.16, x0=cx-w/2,x1=cx+w/2,y0=cy-hh/2,y1=cy+hh/2, ay=cy+hh*0.18;
  return [V(cx-a,y0),V(cx+a,y0),V(cx+a,ay-a),V(x1,ay-a),V(x1,ay+a),V(cx+a,ay+a),V(cx+a,y1),V(cx-a,y1),V(cx-a,ay+a),V(x0,ay+a),V(x0,ay-a),V(cx-a,ay-a)];
}
function extraPoly(ex,t){
  const pts=sampleNodes(t.nodes,p=>V(ex.x-ex.w/2+p.x*ex.w,ex.y-ex.h/2+p.y*ex.h));
  if(pts.length>2&&dist(pts[0],pts[pts.length-1])<1e-6) pts.pop();
  return pts;
}
function extrasOf(e){
  return (e.extras||[]).map(ex=>{const t=typeOf(ex.type,'extra');return t&&t.nodes?{ex,t,poly:extraPoly(ex,t)}:null;}).filter(Boolean);
}
function holesOf(e,L,H){
  const old=e.additions.filter(a=>a.def==='cutout').map(a=>{const w=Math.min(16,a.w||8),hh=Math.min(18,a.h||10);return holeShape(a.variant||'cross',a.x==null?L/2:a.x,a.y==null?H*0.5:a.y,w,hh)});
  return old.concat(extrasOf(e).filter(x=>x.t.depth==='through').map(x=>x.poly));
}
/* keep an extra where its placement rule allows: anywhere, a set distance in from the edge, on an edge, or on a corner */
function placeExtra(ex,t,part){
  const d=part.dims, L=d.length, H=d.height, rule=t.place||'any', m=rule==='inset'?(t.inset||0):0;
  if(rule==='edge'){
    let best=null; part.front.pieces.forEach(pc=>{for(let i=0;i<pc.p.length-1;i++){const a=pc.p[i],b=pc.p[i+1],ab=sub(b,a),l2=ab.x*ab.x+ab.y*ab.y||1,tt=Math.max(0,Math.min(1,((ex.x-a.x)*ab.x+(ex.y-a.y)*ab.y)/l2)),q=add(a,mul(ab,tt)),dd=dist(q,V(ex.x,ex.y));if(!best||dd<best.d)best={d:dd,q};}});
    if(best){ex.x=best.q.x;ex.y=best.q.y;} return;
  }
  if(rule==='corner'){
    const hs=part.front.hot?Object.values(part.front.hot):[V(0,0),V(L,0),V(L,H),V(0,H)]; let best=hs[0];
    hs.forEach(q=>{if(dist(q,V(ex.x,ex.y))<dist(best,V(ex.x,ex.y)))best=q;}); ex.x=best.x; ex.y=best.y; return;
  }
  ex.x=Math.max(ex.w/2+m,Math.min(L-ex.w/2-m,ex.x)); ex.y=Math.max(ex.h/2+m,Math.min(H-ex.h/2-m,ex.y));
  /* stay inside the stone itself, not just its overall box */
  const poly=part.front.poly, inside=q=>{let c=false;for(let i=0,j=poly.length-1;i<poly.length;j=i++){const a=poly[i],b=poly[j];if((a.y>q.y)!==(b.y>q.y)&&q.x<(b.x-a.x)*(q.y-a.y)/(b.y-a.y)+a.x)c=!c;}return c;};
  if(extraPoly(ex,t).every(inside)) ex.ok=[ex.x,ex.y]; else if(ex.ok){ex.x=ex.ok[0];ex.y=ex.ok[1];}
}
function flutesOf(e,L,H){
  return []; /* flutes are drawn with every other addition now, on whichever face they are put */
  const out=[];
  e.additions.filter(a=>a.def==='flutes').forEach(a=>{
    const n=Math.max(1,Math.round(a.qty||1)), len=Math.min(H-1,a.len||12), w=parseFloat(a.variant||'0.75'), y0=Math.max(0.5,(H-len)/2-H*0.05);
    for(let i=0;i<n;i++) out.push({face:a.face||'main.front',x:L*(i+1)/(n+1),y0,y1:y0+len,w});
  });
  return out;
}
/* ---------- models (owner, 2026-12-10: the model builder, plan step 3) ----------
   A piece made from a model carries P.model = {type: the model's id, params: its settings}. The model's rules give its
   parts, sizes and places (sb-place.js modelLayout); each part is built as a real part of the piece: a box with the end
   profile its template names, or an upright part shaped by a top type (a cap with a serp top), with its own faces, finishes,
   edges, granite and price. The piece's size is the whole model's (tidyPiece). */
function modelOfPiece(e){
  if(!e||!e.model||!e.model.type) return null;
  /* owner, 2026-12-10 (review): only the model the piece names. A model that is not found (deleted, or from another PC) is
     not swapped for the first one in the library: the piece keeps its own settings and size until it is back */
  const t=typeOf(e.model.type,'model'); if(!t||t.kind!=='model'||t.id!==e.model.type) return null;
  return {t,lay:SBP.modelLayout(t,e.model.params||{})};
}
/* a part's sizes as its own item type reads them: an upright piece's thickness is its smaller way across */
const priceDimsOf=(pit,d)=>pit.family==='upright'?{length:Math.max(d.length,d.width),width:Math.min(d.length,d.width),height:d.height}:{length:d.length,width:d.width,height:d.height};
function modelCalc(pit,d){const q=priceDimsOf(pit,d), src=pit.priceFrom||pit.id;
  return pit.pattern==='sqft_lw'?{src,a:q.length,b:q.width,t:q.height}:{src,a:q.length,b:q.height,t:q.width};}
const MODEL_STD={top:'polished',front:'polished',back:'polished',left:'polished',right:'polished',bottom:'sawn'};
const sharpCorner=()=>({type:'corner:sharp',w:2,d:2,r:1,finish:'sawn'});
function modelParts(e,md){
  const it=itemOf(e.itemType), box=(id,name,d,pos,x)=>{const p0=rectProf(d.width,d.height);
    return Object.assign({id,name,kind:'profile',item:it,dims:d,pos,prof0:p0,prof:cutProfile(p0,{id,kind:'profile',dims:d},e),front:rectFront(d.length,d.height),fdefs:FD.rect,std:MODEL_STD,holes:[],flutes:[]},x||{});};
  /* a model that is not there (or has no parts at these settings): one plain box of the piece's size, so the piece still shows.
     owner, 2026-12-10 (review): it is only a stand-in (ghost): it is not priced, and Place in CorelDRAW, Request Quote and
     Export 3D are refused while it is all there is (modelRefusal) */
  if(!md||!md.lay.parts.length) return [box('main',it.name,{length:e.dims.length,width:e.dims.width,height:e.dims.height},[0,0,0],{ghost:true})];
  if(!e.edges) e.edges={};
  return md.lay.parts.map(p=>{
    const pit=itemOf(p.item), d=p.dims, std=Object.assign({},MODEL_STD,p.finish);
    /* an edge the model gives a part (the Bevelled cap) is the part's own until one is set on it by hand */
    Object.keys(p.edges||{}).forEach(k=>{const key=p.id+'.'+k;if(!e.edges[key])e.edges[key]=Object.assign({},p.edges[k]);});
    /* turned: priced as an upright piece with its length and width swapped (a side wall), so its faces are asked by the names
       they have on that piece (sbQuoteAsksOf). topId: the part's own top shape for the quote (a serp cap), flat for a box */
    const tT=p.shape&&p.shape.top?typeOf(p.shape.top,'top'):null;
    const x={tid:p.tid,role:p.role,std,calc:modelCalc(pit,d),priceItem:pit,priceDims:priceDimsOf(pit,d),model:md.t.name,
      turned:pit.family==='upright'&&d.width>d.length,topId:tT&&tT.kind==='top'&&tT.nodes&&!tT.crown?tT.id:'top:flat'};
    if(tT&&tT.kind==='top'&&tT.nodes&&!tT.crown){
      const sub=Object.assign({},e,{top:tT.id,rise:+p.shape.rise||0,flip:false,sym:true,leftType:'side:straight',rightType:'side:straight',leftAmt:0,rightAmt:0,
        corners:{tl:sharpCorner(),tr:sharpCorner(),bl:sharpCorner(),br:sharpCorner()},wings:null,outlineMode:'built'});
      return Object.assign({id:p.id,name:p.name,kind:'upright',item:it,dims:d,pos:p.pos,front:builtOutline(sub,d.length,d.height),prof:rectProf(d.width,d.height),fdefs:FD.upright,holes:[],flutes:[],extras:[]},x);
    }
    const pT=p.shape&&p.shape.profile?typeOf(p.shape.profile,'profile'):null;
    if(pT&&pT.kind==='profile'&&pT.id!=='profile:rect'){
      const p0=profileOf({profile:pT.id,prof:e.prof||{}},d.width,d.height);
      return Object.assign({id:p.id,name:p.name,kind:'profile',item:it,dims:d,pos:p.pos,prof0:p0,prof:cutProfile(p0,{id:p.id,kind:'profile',dims:d},e),front:rectFront(d.length,d.height,p0),fdefs:p0.faces||FD.rect,holes:[],flutes:[]},x);
    }
    return box(p.id,p.name,d,p.pos,x);
  });
}
function buildParts(e){
  const it=itemOf(e.itemType), d=e.dims, L=d.length, W=d.width, H=d.height;
  /* owner, 2026-12-10 (the model builder): a piece made from a model (the Columbarium) is its model's parts */
  const md=modelOfPiece(e);
  if(md||it.family==='assembly') return modelParts(e,md);
  if(it.family==='upright'){
    const cr=crownOf(e,H,W);
    const o=notchOutline(borderOutline(e.outlineMode==='special'?specialOutline(e,L,H):(cr?builtOutline(Object.assign({},e,{top:'top:flat'}),L,H-cr.R):builtOutline(e,L,H)),e,!!cr),e);
    /* the crown sits on the stone's own top (with wings: on the middle part, not on a wing's top). line: its line seen from
       the front; poly: the area under that line, down to the shoulder; whole: the stone's outline with the crown on it, as it
       is seen from the front (the 2D view's sizes and the CorelDRAW drawing; the front face itself still stops at the shoulder) */
    /* parts: a Notch cuts the top in two; each piece of the top carries its own length of the crown, cut upright at the
       notch (SB.crownCut), with its own line and area. One part when the top is whole. */
    if(cr){const tps=o.pieces.filter(p=>p.tag==='top'&&!p.wing&&p.p.length>1);
      if(tps.length){const xs=[].concat(...tps.map(tp=>tp.p.map(p=>p.x))), xa=Math.min(...xs), xb=Math.max(...xs), y0=tps[0].p[0].y;cr.xa=xa;cr.xb=xb;cr.y0=y0;o.crown=cr;
        const lineOf=c=>c.sil.map(q=>V(c.xa+(c.xb-c.xa)*q.x,y0+c.R*q.s)), polyOf=c=>joinPts([V(c.xa,y0)],c.line,[V(c.xb,y0)]);
        cr.line=lineOf(cr); cr.poly=polyOf(cr);
        cr.parts=tps.map(tp=>{const px=tp.p.map(p=>p.x), c=window.SB.crownCut(cr,Math.min(...px),Math.max(...px));c.line=lineOf(c);c.poly=polyOf(c);return c;});
        cr.whole=joinPts(...o.pieces.map(pc=>{const k=tps.indexOf(pc);if(k<0)return pc.p;const a=pc.p[0], b=pc.p[pc.p.length-1], ln=cr.parts[k].line;return [a].concat(a.x<=b.x?ln:ln.slice().reverse(),[b]);}));
        o.zlines=(o.zlines||[]).concat(cr.parts.map(c=>c.line));}}
    return [{id:'main',name:it.name,kind:'upright',item:it,dims:d,pos:[0,0,0],front:o,prof:rectProf(W,H),fdefs:o.wings?FD.upright.concat(FD.wings.filter(f=>o.wings.polys.some(w=>w.key===f.id))):FD.upright,std:Object.assign({wingL:'polished',wingR:'polished'},it.std||STD_UP),holes:holesOf(e,L,H),flutes:flutesOf(e,L,H),extras:extrasOf(e)}];
  }
  const pr0=profileOf(e,W,H), lift=topLift(e,L,W,H), pr=lift?pr0:cutProfile(pr0,{id:'main',kind:'profile',dims:e.dims},e);
  const front=lift?closeOutline([{tag:'bottom',p:[V(0,0),V(L,0)]},{tag:'right',p:[V(L,0),V(L,lift.hR)]},{tag:lift.topTag,p:lift.top.slice().reverse()},{tag:'left',p:[V(0,lift.hL),V(0,0)]}]):rectFront(L,H,pr);
  if(pr.faces===FD.slant){const fn=Math.max(0,Math.min(e.prof.frontNosing,H-1)), tn=Math.max(0,Math.min(e.prof.topNosing,W-1)), kf=(H-fn)/Math.max(0.001,Math.hypot(W-tn,H-fn));
    front.epairs={bottom:fn>0?['frontNosing','bottom',1]:['face','bottom',kf],topNosing:['face','topNosing',kf],face:['face','back',kf]};
    if(fn>0){front.zones=[{key:'frontNosing',poly:[V(0,0),V(L,0),V(L,fn),V(0,fn)]}];front.zlines=[[V(0,fn),V(L,fn)]];front.zedges=[{line:[V(0,fn),V(L,fn)],up:'face',dn:'frontNosing',k:kf}];}}
  /* a bevel seen from the front: the upright front face below, the sloping top above it */
  if(pr0.faces===FD.bevel){const dr=Math.max(0,Math.min(e.prof.drop,H-1)), edge=lift?lift.top.map(p=>V(p.x,p.y-dr)):[V(0,H-dr),V(L,H-dr)];
    const kt=dr/Math.max(0.001,Math.hypot(W,dr));
    front.epairs={bottom:dr>0?['front','bottom',1]:['top','bottom',kt],top:['top','back',kt]};
    if(dr>0){front.zones=[{key:'front',poly:[V(0,0),V(L,0)].concat(edge.slice().reverse())}];front.zlines=[edge];front.zedges=[{line:edge,up:'top',dn:'front',k:kt}];}}
  return [{id:'main',name:it.name,kind:'profile',item:it,dims:d,pos:[0,0,0],prof:pr,prof0:pr0,front,lift,fdefs:pr0.faces,std:it.std||STD_FLAT,holes:[],flutes:[]}];
}
const hasTag=(part,tag)=>(part.kind==='upright'?(['front','back'].includes(tag)||(!!part.front.wings&&part.front.wings.polys.some(w=>w.key===tag))||part.front.pieces.some(p=>p.tag===tag)):(['left','right'].includes(tag)||part.prof.pieces.some(p=>p.tag===tag)));
function ensureFaces(parts){
  parts.forEach(pt=>pt.fdefs.forEach(f=>{const k=pt.id+'.'+f.id;if(!P.faces[k]) P.faces[k]={finish:(pt.std&&pt.std[f.id])||'polished',billing:'granite'};}));
}
const gOf=(e,pid)=>(e.partGranite&&e.partGranite[pid])||e.granite;
/* a slope of a ridge or apex top ('main.t_front', 'main.t_back', 'main.t_left', 'main.t_right': its own face page and its own
   mesh, SB.crownFaces in sb-flatten.js) has the Top's finish: topKeyOf gives the Top's key for it, any other key as it is */
const crownName=fid=>{const f=window.SB.CROWN_FACES.find(x=>x[0]===fid);return f?f[1]:null;};
const topKeyOf=key=>{const s=String(key||''), i=s.lastIndexOf('.');return i>0&&crownName(s.slice(i+1))?s.slice(0,i)+'.top':key;};
const faceState=(e,key)=>e.faces[key]||e.faces[topKeyOf(key)]||{finish:'polished',billing:'granite'};
const bandFinish=e=>{const B=borderOf(e);return B&&B.band?B.band.fin:B&&B.margin?B.margin.fin:'rock';};
function lookForKey(e,key){
  const [pid,fid]=key.split('.');
  if(fid&&fid.startsWith('a_')) return lookOf(addFinish((e.additions||[]).find(x=>x.uid===fid.slice(2))));
  if(fid&&fid.startsWith('c_')){const c=e.corners[fid.slice(2)];return lookOf(c?c.finish:'sawn');}
  /* a segment of an edge's profile ('e_front~top#2', owner 2026-12-10): its own finish, else the edge's */
  if(fid&&fid.startsWith('e_')){const [id,n]=fid.slice(2).split('#');if(n)return lookOf(segFinish(e,pid,id,+n));const ed=(e.edges||{})[pid+'.'+id];return lookOf(ed&&ed.finish||'polished');}
  /* a border's band (Shell Rock) on the front or the back: the band's own finish */
  if(fid&&fid.startsWith('b_')) return lookOf(bandFinish(e));
  return lookOf(faceState(e,key).finish);
}
function keyLabel(parts,key){
  const [pid,fid]=key.split('.'); const pt=parts.find(p=>p.id===pid); if(!pt) return key;
  const pre=parts.length>1?pt.name+', ':'';
  if(fid.startsWith('a_')){const a=(P.additions||[]).find(x=>x.uid===fid.slice(2)), d=a&&addDef(a);return pre+(d?d.name:'Addition');}
  if(fid.startsWith('c_')) return pre+({tl:'Top / Left End',tr:'Top / Right End',bl:'Bottom / Left End',br:'Bottom / Right End'})[fid.slice(2)]+' Edge';
  if(fid.startsWith('e_')){const [id,n]=fid.slice(2).split('#');return pre+edgeTitle(pt,id)+' Edge'+(n?', Segment '+n:'');}
  if(fid.startsWith('b_')){const B=borderOf(P);return pre+(B?B.t.name+' ':'')+'Border'+(B&&!B.band&&B.margin?' Margin':'')+(fid==='b_back'?', Back':'');}
  if(crownName(fid)) return pre+crownName(fid);
  const f=pt.fdefs.find(x=>x.id===fid); return pre+(f?f.label:fid);
}

/* ---------- sizes and pricing ---------- */
function frac(v){
  const neg=v<0;v=Math.abs(v);let w=Math.floor(v+1e-9);let n=Math.round((v-w)*16);let d=16;
  if(n===16){w++;n=0}
  while(n&&n%2===0){n/=2;d/=2}
  return (neg?'-':'')+(n?(w?w+' ':'')+n+'/'+d:w);
}
const fmtIn=v=>frac(v)+'"';
const ftIn=v=>{const f=Math.floor((v+1e-9)/12);return f+'-'+frac(v-f*12);};
const fmtD=v=>P&&P.unit==='ft'?ftIn(v):fmtIn(v);
/* a size box always shows inches as a plain number: Settings "Inches" / "Ft - Inch" (and Shown In) changes the size
   words and the drawing's measurements only. Typing takes granite sizes (owner Q12, 2026-12-07; DCLength.parseGranite in
   ui\common\length.js): inches (36, 36.5, 36 1/2) or feet and inches, feet first (3' 6", 1' - 6", 1-8, 2-6, 3-4). A size
   that cannot be read (1-13, a negative size, letters) is refused: the box goes back to the size it had and the page says why */
const dimStr=v=>String(+(+v).toFixed(4));
function parseDim(s){const v=DCLength.parseGranite(s);return v==null?NaN:v;}
/* a box that cannot be read yet is not marked red while it may still be the start of a size: a lone ".", feet with
   their mark or dash ("3'", "3-", "3' -"), or a fraction being typed ("36 1", "36 1/") */
function dimBad(inp){const t=inp.value.trim();return t!==''&&!/^\.$|^\d+\s*('\s*-?\s*)?-?\s*$|\s\d+\/?$|^\d+\/$/.test(t)&&!isFinite(parseDim(t));}
const r2=v=>Math.floor(v/2+0.5)*2, half=v=>Math.round(v*2)/2;
/* dragging an overall size moves it in 2" steps; the sizes of single features and points are free */
const snap2=v=>Math.min(MAXDIM,Math.max(2,r2(v)));
/* typed sizes and DeepCarve's Price Matrix sizes are kept as given (to the nearest 1/4") */
const snapQ=v=>Math.min(MAXDIM,Math.max(1,Math.round(v*4)/4));
const money=v=>'$'+v.toLocaleString('en-US',{minimumFractionDigits:2,maximumFractionDigits:2});
function nearestBr(v){let best=BR[0];for(const b of BR){const db=Math.abs(b-v),dc=Math.abs(best-v);if(db<dc||(db===dc&&b>best))best=b}return best}
let PRICE_UID='main';
/* the price lines of every piece of an assembly as one list (each line named by its piece), with the stone's total and state
   worked out as priceAll does for one piece. A single stone: its own lines, as before. */
function sumQ(all){
  if(!all||all.length<2) return all&&all[0]?all[0].q:{lines:[],total:0,state:'ask'};
  const lines=[]; all.forEach(a=>(a.q.lines||[]).forEach(l=>lines.push(Object.assign({},l,{label:pieceName(a.uid)+': '+l.label,piece:a.uid}))));
  const gran=lines.filter(l=>l.kind==='granite');
  const state=gran.length&&gran.every(l=>l.state==='site')?'site':((gran.find(l=>l.state!=='site')||lines.find(l=>l.state!=='site')||{state:'ask'}).state);
  const quoted=state==='site'&&SBX.siteTotal?SBX.siteTotal():null;
  const total=quoted!=null?quoted:lines.reduce((s,l)=>s+(l.state==='site'?(l.amount||0):0),0);
  return {lines,total,state:state==='quote'?'ask':state};
}
function priceAll(e,parts){
  const bk=book(), lines=[], many=parts.length>1;
  /* every price comes from DeepCarve's answer to Request Quote (SBX.rateFor, 2026-12-07 round 6): each line has a state
     (ask, wait, site, quote, onquote, add, with, signin, order, locked, off) and, priced, DeepCarve's own amount. No local rate is
     ever shown. A finishing line on the quote shows DeepCarve's price (once per DeepCarve line: the others it joins say Priced
     together); one DeepCarve has no group, finish or side for says Add in DeepCarve with the reason in its tip. */
  if(SBX.priceStart) SBX.priceStart();
  /* an added piece of an assembly (PRICE_UID) is on the quote under its own ids ('p2', 'p2.front'): DeepCarve's answer is read
     under those; the line itself keeps the piece's own keys, as the panels use them */
  const ren=PRICE_UID==='main'?(x=>x):(x=>Object.assign({},x,{part:x.part!=null?SBP.partId(PRICE_UID,x.part):x.part,key:x.key?SBP.key(PRICE_UID,x.key):x.key,ask:x.ask?SBP.key(PRICE_UID,x.ask):x.ask,face:x.face?SBP.key(PRICE_UID,x.face):x.face},x.stdKeys?{stdKeys:x.stdKeys.map(k=>SBP.key(PRICE_UID,k))}:{}));
  const push=(kind,label,detail,rate,qty,extra)=>{const x=Object.assign({unit:'each',part:null,key:null,face:null,finish:null,group:null,size:null,addition:null,shape:null,src:null},extra||{}), o=SBX.rateFor(kind,label,ren(x),qty,e)||{state:'ask'};detail=SBX.detail(detail,x.unit,qty,o);
    const site=o.state==='site'&&o.amount!=null&&isFinite(o.amount);
    lines.push(Object.assign({kind,label,detail,rate:null,qty,amount:site?Number(o.amount):null,state:site?'site':(o.state==='site'?'quote':o.state||'ask'),note:o.note||''},x));};
  const main=parts[0], it=main.item;
  parts.forEach(pt=>{
    if(pt.ghost) return;   // owner, 2026-12-10: the stand-in for a model that builds nothing is not priced
    const d=pt.dims; let src,a,b,key,pattern,thick;
    if(pt.calc){src=pt.calc.src;a=pt.calc.a;b=pt.calc.b;thick=pt.calc.t;key=nearestBr(thick);pattern='sqft';}
    else{
      src=it.priceFrom||it.id; pattern=it.pattern;
      if(pattern==='sqft_lh'){a=d.length;b=d.height;} else if(pattern==='sqft_lw'){a=d.length;b=d.width;} else if(pattern==='linear'){a=d.length;}
      if(it.axis==='size') key=`${+d.width}x${+d.height}`; else if(it.axis==='piece') key='piece'; else if(it.axis==='manual') key=null; else {thick=d[it.axis];key=nearestBr(thick);}
    }
    let unit=key==null?null:(bk.stone[src]||{})[key];
    if(thick!=null&&Math.abs(key-thick)>1) unit=null;
    
    const nm=(many?pt.name+': ':'')+'Granite'+(many?' ('+GRANITE[gOf(e,pt.id)]+')':'');
    if(pattern==='per_piece') push('granite',nm,'Per piece',unit,1,{part:pt.id,src,size:key==null?null:String(key)});
    else if(pattern==='linear') push('granite',nm,`${ftIn(r2(a))} long at ${unit==null?'no rate':money(unit)+' per linear foot'}${key?', size '+key:''}`,unit,r2(a)/12,{unit:'linft',part:pt.id,src,size:key==null?null:String(key)});
    else push('granite',nm,`${ftIn(r2(a))} × ${ftIn(r2(b))} at ${unit==null?'no rate for '+(thick!=null?fmtIn(thick)+' thick':'this size'):money(unit)+' per square foot'}`,unit,r2(a)*r2(b)/144,{unit:'sqft',part:pt.id,src,size:key==null?null:String(key)});
    /* faces billed as finishing */
    pt.fdefs.forEach(f=>{
      const k=pt.id+'.'+f.id, st=e.faces[k]; if(!st||st.billing!=='finishing'||!hasTag(pt,f.id)) return;
      /* Starburst is a look here: Request Quote looks for it on the face pages and adds DeepCarve's Starburst service, one flat
         price per piece that has it (owner answers 3 and 6). A shop finish that Looks Like Starburst is filled with Starburst in
         CorelDRAW and found the same way, so it is the service too. */
      if(lookOf(st.finish)==='starburst') return;
      const fin=st.finish, special=!pt.calc&&((bk.faceRates||{})[it.id]||{})[f.id]; let rate,qty,detail;
      if(f.m==='each'){rate=special?special[fin]:undefined;qty=1;detail='Each';}
      else if(f.m==='linft'){
        const len=Math.max(24,r2(d[f.a])), br=nearestBr(typeof f.x==='number'?f.x:d[f.x]);
        let grp=null,useGrp=false;
        if(pt.kind==='upright'&&e.outlineMode==='special'&&f.id!=='bottom'){useGrp=true;grp=typeOf(e.outline,'outline').group;}
        else if(pt.kind==='upright'&&f.top){useGrp=true;grp=typeOf(e.top,'top').group;}
        if(special) rate=special[fin]; else if(useGrp) rate=grp?(bk.tops[grp]?((bk.tops[grp]||{})[fin]||{})[br]:memberRate(bk,grp,'_',fin)):undefined; else rate=((bk.finishLin||{})[fin]||{})[br];
        qty=len/12; detail=`${ftIn(len)} at ${rate==null?'no rate':money(rate)+' per linear foot'}`;
      } else {
        const wgs=f.wing&&pt.front&&pt.front.wings&&pt.front.wings.polys.find(w=>w.key===f.id), A=wgs?Math.max(3,wgs.w*wgs.h/144):Math.max(3,r2(d[f.a])*r2(d[f.b])/144); rate=special?special[fin]:(bk.finishSq||{})[fin]; qty=A;
        detail=`${(+A.toFixed(2))} sq ft at ${rate==null?'no rate':money(rate)+' per square foot'}`;
      }
      push('finishing',`${many?pt.name+', ':''}${f.label}, ${finOf(fin).name}`,detail,rate,qty,{key:k,unit:f.m==='each'?'each':f.m==='linft'?'linft':'sqft',finish:fin,part:pt.id});
    });
    /* review, owner 2026-12-08: the faces NOT billed as extra are on the quote too since this round (sbQuoteAsksOf), so each
       piece shows one line with DeepCarve's price for them (the sum of their own DeepCarve lines; SBX.rateFor stdKeys). The
       add-on never puts one on the same DeepCarve line as a billed face, so the billed lines above show only their own price. */
    const stdKeys=pt.fdefs.filter(f=>{const st=faceState(e,pt.id+'.'+f.id);return hasTag(pt,f.id)&&st.finish&&st.billing!=='finishing'&&lookOf(st.finish)!=='starburst';}).map(f=>pt.id+'.'+f.id);
    /* owner, 2026-12-08: standard faces are not sent, so no Standard face finishes line */
    if(false&&stdKeys.length) push('finishing',`${many?pt.name+', ':''}Standard face finishes`,`${stdKeys.length} ${stdKeys.length===1?'face':'faces'} not billed as extra, sent at their finish`,null,1,{stdKeys,part:pt.id});
  });
  if(main.kind==='upright'){
    const d=main.dims;
    const shapeT=e.outlineMode==='special'?typeOf(e.outline,'outline'):typeOf(e.top,'top');
    if(shapeT.add) push('finishing',`${shapeT.name} Pattern`,'Added to the granite price',shapeT.add,1,{shape:shapeT.id,part:'main'});
    const memLine=(label,t,lenIn)=>{const mem=memberOf(t.group), rate=memberRate(bk,t.group,'_','_');
      if(mem&&mem.pricing==='linft'){const len=Math.max(mem.min||0,r2(lenIn));push('finishing',label,`${ftIn(len)} at ${rate==null?'no rate':money(rate)+' per linear foot'}`,rate,len/12,{unit:'linft',group:t.group||null,shape:t.id,part:'main'});}
      else push('finishing',label,mem?mem.name:'Each',rate,1,{group:t.group||null,shape:t.id,part:'main'});};
    if(!shapeT.builtIn&&!shapeT.group) push('finishing',`${shapeT.name||'Custom shape'}`,'Custom shape with no finishing type',null,1,{shape:shapeT.id,part:'main'});
    else if(!shapeT.builtIn&&shapeT.group&&!bk.tops[shapeT.group]) memLine(shapeT.name,shapeT,d.length);
    if(e.outlineMode!=='special'){
      [['leftType','Left Side'],['rightType','Right Side']].forEach(([k,n])=>{const t=typeOf(e[k],'side');if(!t.builtIn){if(t.group)memLine(`${n}: ${t.name}`,t,d.height);else push('finishing',`${n}: ${t.name}`,'Custom side with no finishing type',null,1,{shape:t.id,part:'main'});}});
      [['tl','Top Left'],['tr','Top Right'],['bl','Bottom Left'],['br','Bottom Right']].forEach(([k,n])=>{
        const c=e.corners[k], t=typeOf(c.type,'corner'); if(!t.nodes||!main.front.pieces.some(p=>p.tag==='c_'+k)) return;
        const mem=memberOf(t.group), key=t.sizing==='radius'?String(c.r):(c.w===c.d&&mem&&(mem.sizes||[]).includes(String(c.w))?String(c.w):`${c.w}x${c.d}`);
        let rate=t.group?memberRate(bk,t.group,key,c.finish):undefined; const base=(bk.corners||{})[t.group];
        if(rate==null&&base) rate=base[c.finish];
        const each=base?c.finish==='sawn':(mem&&mem.pricing!=='linft'), sz=t.sizing==='radius'?fmtIn(c.r):`${fmtIn(c.w)} × ${fmtIn(c.d)}`;
        if(each) push('finishing',`${n} ${t.name} ${sz}, ${finOf(c.finish).name}`,'Each',rate,1,{key:'main.c_'+k,finish:c.finish,group:t.group||null,size:key,shape:t.id,part:'main'});
        else{const len=Math.max(24,r2(d.width));push('finishing',`${n} ${t.name} ${sz}, ${finOf(c.finish).name}`,`${ftIn(len)} at ${rate==null?'no rate':money(rate)+' per linear foot'}`,rate,len/12,{key:'main.c_'+k,unit:'linft',finish:c.finish,group:t.group||null,size:key,shape:t.id,part:'main'});}
      });
    }
  }
  if(main.kind==='upright'&&main.front.wings){const rate=memberRate({members:bk.additions},'wings','_','_');const ws=main.front.wings.polys, both=main.front.wings.faces==='both';push('finishing','Recessed Wings',`${ws.length} ${ws.length===1?'wing':'wings'}, recessed on the ${both?'front and back':main.front.wings.faces}`,rate,ws.length*(both?2:1),{addition:'wings',part:'main'});}
  (main.extras||[]).forEach(x=>{
    const mem=memberOf(x.t.group), rate=x.t.group?memberRate(bk,x.t.group,`${x.ex.w}x${x.ex.h}`,'_'):undefined, nm=`${x.t.name} ${fmtIn(x.ex.w)} × ${fmtIn(x.ex.h)}`;
    if(mem&&mem.pricing==='linft'){const len=Math.max(mem.min||0,Math.max(x.ex.w,x.ex.h));push('finishing',nm,`${ftIn(len)} at ${rate==null?'no rate':money(rate)+' per linear foot'}`,rate,len/12,{unit:'linft',group:x.t.group||null,size:`${x.ex.w}x${x.ex.h}`,shape:x.t.id,part:'main'});}
    else if(mem&&mem.pricing==='sqft'){const A=Math.max(mem.min||0,x.ex.w*x.ex.h/144);push('finishing',nm,`${+A.toFixed(2)} sq ft at ${rate==null?'no rate':money(rate)+' per square foot'}`,rate,A,{unit:'sqft',group:x.t.group||null,size:`${x.ex.w}x${x.ex.h}`,shape:x.t.id,part:'main'});}
    else push('finishing',nm,({through:'Cut through',recess:'Recessed',surface:'Surface only'})[x.t.depth]||'Each',rate,1,{group:x.t.group||null,size:`${x.ex.w}x${x.ex.h}`,shape:x.t.id,part:'main'});
  });
  if(main.kind==='profile'&&main.lift){
    const sT=typeOf(e.top,'top'), fin=faceState(e,'main.'+main.lift.topTag).finish, len=Math.max(24,r2(main.dims.length));
    if(sT.add) push('finishing',`${sT.name} Pattern`,'Added to the granite price',sT.add,1,{shape:sT.id,part:'main'});
    if(!sT.builtIn&&!sT.group) push('finishing',sT.name||'Custom top','Custom top with no finishing type',null,1,{shape:sT.id,part:'main'});
    else if(sT.group&&sT.group!=='standard'){const rate=bk.tops[sT.group]?((bk.tops[sT.group]||{})[fin]||{})[6]:memberRate(bk,sT.group,'_',fin);
      if(rate==null||rate>0) push('finishing',`${sT.name}, ${finOf(fin).name}`,`${ftIn(len)} at ${rate==null?'no rate':money(rate)+' per linear foot'}`,rate,len/12,{key:'main.'+main.lift.topTag,unit:'linft',finish:fin,group:sT.group,shape:sT.id,part:'main'});}
  }
  if(main.kind==='profile'&&parts.length===1){const pT=typeOf(e.profile,'profile');if(!pT.gen&&!pT.group) push('finishing',pT.name||'Custom end profile','Custom end profile with no price group',null,1,{shape:pT.id,part:'main'});}
  parts.forEach(pt=>partEdges(pt).forEach(x=>{
    const ed=edgeGet(e,pt,x.a,x.b); if(!ed) return; const d=pt.dims, caps=partCaps(pt); let run;
    if(x.kind==='ring'&&pt.kind==='upright'&&!pt.front.pieces.some(pc=>pc.tag==='e_'+x.id)) return;
    if(x.kind==='ring') run=pt.kind==='upright'?d.width:d.length;
    else{const tg=caps.includes(x.a)?x.b:x.a;
      if(pt.kind==='upright') run=(tg==='top'||tg==='bottom')?d.length:d.height;
      else run=(tg==='top'||tg==='bottom')?d.width:(tg==='front'||tg==='back')?d.height:partRing(pt).filter(pc=>pc.tag===tg).reduce((t2,pc)=>t2+plen(pc.p),0);}
    /* owner, 2026-12-10: an edge that runs part of its side is billed for the part it runs (its own minimum still holds) */
    let part='';
    if(ed.run){const a=Math.min(ed.run.from,run), b=Math.min(ed.run.to,run);run=Math.max(0,b-a);part=`, ${fmtIn(a)} to ${fmtIn(b)}`;}
    const rate=ed.t.group?memberRate(bk,ed.t.group,ed.size,ed.fin):undefined, len=Math.max((ed.mem&&ed.mem.min)||24,r2(run));
    const name=`${many?pt.name+', ':''}${edgeTitle(pt,ed.id)} Edge: ${ed.t.name}${ed.size?' '+String(ed.size).split('x').map(z=>z+'"').join(' × '):''}${part}`;
    /* owner, 2026-12-10: a profile with a finish per segment. Each segment in another finish is its own line under its own
       key ('<edge key>#n'), the edge's group in that finish; the length is shared between the lines by how long each
       segment is round the profile, so together they are the edge's length once */
    let share=1;
    if(ed.segs){const ls=segLens(ed), tot=ls.reduce((s,v)=>s+v,0)||1;
      share=ed.segs.reduce((s,f,i)=>s+(f===ed.fin?ls[i]:0),0)/tot;
      ed.segs.forEach((f,i)=>{if(f===ed.fin) return; const q=len*ls[i]/tot, sr=ed.t.group?memberRate(bk,ed.t.group,ed.size,f):undefined;
        push('finishing',`${name}, Segment ${i+1}, ${finOf(f).name}`,`${ftIn(r2(q))} (segment ${i+1} of the profile) at ${sr==null?'no rate':money(sr)+' per linear foot'}`,sr,q/12,{key:ed.key+'#'+(i+1),unit:'linft',finish:f,group:ed.t.group||null,size:ed.size?String(ed.size):null,shape:ed.t.id,part:pt.id});});}
    if(share>1e-9) push('finishing',`${name}, ${finOf(ed.fin).name}`,`${ftIn(r2(len*share))}${share<1?' (the segments in '+finOf(ed.fin).name+')':''} at ${rate==null?'no rate':money(rate)+' per linear foot'}`,rate,len*share/12,{key:ed.key,unit:'linft',finish:ed.fin,group:ed.t.group||null,size:ed.size?String(ed.size):null,shape:ed.t.id,part:pt.id});
  }));
  parts.forEach(pt=>{const bd=pt.kind==='upright'&&pt.front&&pt.front.border;if(!bd)return;
    const mem=memberOf(bd.t.group), rate=bd.t.group?memberRate(bk,bd.t.group,'',bd.fin):undefined, len=Math.max((mem&&mem.min)||24,r2(bd.run));
    /* a band (Shell Rock) says how far it comes onto the face; its length is the run on every face that carries it.
       owner, 2026-12-10: and how far below the polish it lies (the rate is per linear foot as before) */
    push('finishing',`${many?pt.name+', ':''}Border: ${bd.t.name}${bd.band?', '+fmtIn(bd.band.w)+(bd.band.depth>0?', '+fmtIn(bd.band.depth)+' below the polish':''):''}`,`${ftIn(len)}${bd.band&&bd.band.faces.length>1?' (front and back)':''} at ${rate==null?'no rate':money(rate)+' per linear foot'}`,rate,len/12,{key:pt.id+'.border',unit:'linft',finish:bd.fin,group:bd.t.group||null,size:bd.band?String(bd.band.w):null,shape:bd.t.id,part:pt.id});
    /* owner, 2026-12-10: the margin (Scalloped) is its own line, per linear foot of the run the repeat is cut along (on each
       face that carries it), under the border's group in the margin's finish. A shop may give it its own rate as the size
       'margin' of that group; else the group's rate in that finish */
    const M=bd.margin; if(!M) return;
    const mr=bd.t.group?memberRate(bk,bd.t.group,'margin',M.fin):undefined, ml=Math.max((mem&&mem.min)||24,r2(M.run));
    push('finishing',`${many?pt.name+', ':''}Border Margin: ${bd.t.name}, ${M.t.name} ${fmtIn(M.w)} × ${fmtIn(M.d)}, ${finOf(M.fin).name}`,`${ftIn(ml)}${M.faces.length>1?' (front and back)':''} at ${mr==null?'no rate':money(mr)+' per linear foot'}`,mr,ml/12,{key:pt.id+'.b_'+M.faces[0],unit:'linft',finish:M.fin,group:bd.t.group||null,size:'margin',shape:M.t.id,part:pt.id});});
  e.additions.forEach(a=>{
    const def=adds().find(x=>x.id===a.def); if(!def) return;
    const rates=(bk.additions||{})[def.id]||{}, v=def.variants?(a.variant||def.variants[0]):'_', fk=def.byFinish?(a.finish||'steeled'):'_';
    const rate=(rates[v]||{})[fk], n=Math.max(1,a.qty||1);
    const nm=def.name+(def.variants?` (${v}${def.id==='flutes'?'"':''})`:'')+(def.byFinish?', '+finOf(fk).name:'');
    if(def.pricing==='each'){const dr=def.draw==='hole'&&def.depthRate>0?def.depthRate:0, dp=dr?holeDepth(a,def):0;
      if(dr&&rate!=null) push('finishing',nm,`${n} × (${money(rate)} + ${frac(dp)}" deep at ${money(dr)} per inch)`,rate+dr*dp,n,{addition:def.id,finish:def.byFinish?fk:null,size:v==='_'?null:String(v),part:'main',face:a.face||null,ask:'main.a_'+a.uid});
      else push('finishing',nm,`${n} × ${rate==null?'no rate':money(rate)}`,rate,n,{addition:def.id,finish:def.byFinish?fk:null,size:v==='_'?null:String(v),part:'main',face:a.face||null,ask:'main.a_'+a.uid});}
    else if(def.pricing==='linft'){const len=Math.max(def.min||0,a.len==null?(def.draw==='area'?addW(a,def):main.dims.length):a.len);push('finishing',nm,`${n} × ${ftIn(len)} at ${rate==null?'no rate':money(rate)+' per linear foot'}`,rate,n*len/12,{addition:def.id,finish:def.byFinish?fk:null,size:v==='_'?null:String(v),part:'main',face:a.face||null,ask:'main.a_'+a.uid,unit:'linft'});}
    else{const A=Math.max(def.min||0,a.area==null?(def.draw==='area'?addArea(a,def)/144:main.dims.length*main.dims.height/144):a.area);push('finishing',nm,`${+A.toFixed(2)} sq ft at ${rate==null?'no rate':money(rate)+' per square foot'}`,rate,n*A,{addition:def.id,finish:def.byFinish?fk:null,size:v==='_'?null:String(v),part:'main',face:a.face||null,ask:'main.a_'+a.uid,unit:'sqft'});}
  });
  /* the total's state: DeepCarve's price once every granite line has one (it adds the finishing DeepCarve priced), else the
     first state that needs the user (the same for every line, see sb-corel.js lineState). A granite line quoted without a
     price of its own says On the quote, and so does the total (never Request Quote again after a quote was made). Priced, the
     total is the quote's own total from DeepCarve (SBX.siteTotal), so rows kept from the site (services, adjustments, finishing
     added in DeepCarve), which have no line here, are in it and the docker matches the quote (batch q2 fix). */
  const gran=lines.filter(l=>l.kind==='granite');
  const state=gran.length&&gran.every(l=>l.state==='site')?'site':((gran.find(l=>l.state!=='site')||lines.find(l=>l.state!=='site')||{state:'ask'}).state);
  const quoted=state==='site'&&SBX.siteTotal?SBX.siteTotal():null;
  const total=quoted!=null?quoted:lines.reduce((s,l)=>s+(l.state==='site'?(l.amount||0):0),0);
  return {lines,total,state:state==='quote'?'ask':state};
}

/* the values the moved parts (sb-3d.js, sb-admin.js, sb-import.js, sb-pen.js) change or must read as they are now */
const LIVE={
  get VIEW(){return VIEW;}, set VIEW(v){VIEW=v;},
  get SEL(){return SEL;}, set SEL(v){SEL=v;},
  get P(){return P;}, set P(v){P=v;},
  get LAST(){return LAST;}, set LAST(v){LAST=v;},
  get ADMSEC(){return ADMSEC;}, set ADMSEC(v){ADMSEC=v;},
  get jobCount(){return jobCount;}, set jobCount(v){jobCount=v;},
  get ADMIN(){return ADMIN;}, set ADMIN(v){ADMIN=v;},
  get PAGE(){return PAGE;}, set PAGE(v){PAGE=v;}
};
/* ---------- 3D view and rock pitch: in shapebuilder/sb-3d.js (SB.make3D), moved there unchanged on 2026-12-07 ---------- */
const {T3,tex,libGray,libFin,libSweep,libFace,setMat,capRing,ringCurve,init3D,render3D,rebuild3D,orientPiece,arrow3D}=window.SB.make3D({
  $,h,V,mul,lerp,dist,norm,plen,normals,rng,sampleNodes,graniteId,tileIn,tileOf,finishes,lookOf,ED,joinPts,capEdge,ringWidths,insetRing,bandEnds,gOf,
  lookForKey,select,refresh,sbFinishOfKey,LIVE,baseOf,moveHooks:{can:mvCan,free:()=>MOVE==='free',start:mvStart,drag:mvDrag,drop:mvDrop,cancel:mvCancel},
  stretchHooks:{start:stStart,drag:stDrag,drop:stDrop,cancel:stCancel}});
/* ---------- Move3D (owner, 2026-12-14; docs\Move3D-Plan.md): right-drag a piece in the 3D view (sb-3d.js init3D) ----------
   MOVE: 'set' (the piece slides on what it sits on, or on the ground, in 2 in steps, snapping centred and flush) or 'free'
   (anywhere, off what it sits on too; Shift: up and down). Set mode each time the builder opens (not saved). The piece moves
   with everything that sits on it; its groups are moved as the mouse goes (no rebuild), and at the drop its place is written
   to the stone (place.x / setback / z, or place.free: sb-place.js), it becomes the piece being worked on, and the whole drag
   is ONE undo step. Escape, or a drop where it did not move, changes nothing. */
let MOVE='set', MV=null;
const mvUid=id=>id==='active'?ACTIVE:id;
function mvCan(id){
  if(ED.open||ED.inplace||MED.open) return false;
  if(!isStack()) return 'Add a base or another piece to move pieces.';
  return !!pieceOf(mvUid(id))&&!!(LAST&&LAST.place&&LAST.place[mvUid(id)]);
}
function mvStart(id){
  const uid=mvUid(id), at=LAST&&LAST.place&&LAST.place[uid]; if(!at) return null;
  /* anything typed just before is its own undo step, so the move's step holds the move only */
  clearTimeout(HIST.timer); snap();
  MV={uid,place:LAST.place,set:SBP.carried(ROOT,uid),from:{x:at.x,y:at.y,z:at.z},res:null};
  /* the face designs on the view (sb-corel.js art3D) are hidden while it moves; they are put on again after the drop */
  MV.hid=T3.scene.children.filter(o=>o!==T3.group&&o.isGroup&&o.visible); MV.hid.forEach(o=>{o.visible=false;});
  return MV.from;
}
function mvSign(v){return (v>0?'+':v<0?'−':'')+fmtD(Math.abs(v));}
function mvLabel(r){
  if(MOVE==='free') return `Left-right ${mvSign(r.x)} · up ${fmtD(r.y)} · front-back ${mvSign(r.z)}`;
  const p=r.place||{}, w=(r.snaps||[]).slice();
  if(!w.length) w.push('Left-right '+mvSign(p.x||0)+(p.setback!=null?' · setback '+fmtD(p.setback):'')+(p.z!=null?' · front-back '+mvSign(p.z):''));
  return w.join(' · ');
}
function mvDrag(want,shift){
  if(!MV) return null;
  const po=LAST.popt||{}, r=SBP.dragTo(ROOT,MV.uid,want,{mode:MOVE,place:MV.place,shift:MOVE==='free'&&!!shift,proud:po.proud,boxes:po.boxes,name:po.name,last:MV.good}); MV.res=r;
  if(!r.blocked) MV.good=r;
  const d=[r.x-MV.from.x,r.y-MV.from.y,r.z-MV.from.z];
  T3.group.children.forEach(g=>{
    const id=g.userData&&g.userData.piece; if(!id) return;
    const u=mvUid(id), a=(LAST.all||[]).find(x=>x.uid===u); if(!a) return;
    const o=a.off||[0,0,0], k=MV.set.indexOf(u)>=0?1:0; g.position.set(o[0]+d[0]*k,o[1]+d[1]*k,o[2]+d[2]*k);
  });
  return {x:r.x,y:r.y,z:r.z,label:mvLabel(r)};
}
function mvDrop(){
  const m=MV; MV=null; if(!m) return;
  m.hid.forEach(o=>{o.visible=true;});
  const r=m.res;
  if(!r||Math.hypot(r.x-m.from.x,r.y-m.from.y,r.z-m.from.z)<1e-6){refresh();return;}
  SBP.moveTo(ROOT,m.uid,r,m.place);
  if(m.uid!==ACTIVE&&pieceOf(m.uid)){ACTIVE=m.uid;P=pieceOf(m.uid);SEL=null;PSEL=null;PART='main';POPX=null;}
  clearTimeout(HIST.timer); snap(); refresh(true);
}
function mvCancel(){const m=MV;MV=null;if(m)m.hid.forEach(o=>{o.visible=true;});refresh();}
/* the mode button on the 3D view bar: an icon with a tooltip (owner: no names need to show) */
const MV_ICON={set:'<svg viewBox="0 0 20 20" width="18" height="18" aria-hidden="true"><path d="M2 17h16M2 13h16M5 10v8M10 10v8M15 10v8" fill="none" stroke="currentColor" stroke-width="1.2" opacity=".6"/><rect x="6" y="4" width="8" height="7" rx="1" fill="currentColor"/></svg>',
  free:'<svg viewBox="0 0 20 20" width="18" height="18" aria-hidden="true"><path d="M10 1v18M1 10h18M10 1l-3 3M10 1l3 3M10 19l-3-3M10 19l3-3M1 10l3-3M1 10l3 3M19 10l-3-3M19 10l-3 3" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>'};
const MV_TIP={set:'Set mode: right-drag slides a piece on what it sits on, in 2 in steps, snapping centred, flush back and flush to the ends. Pieces joint together and never overlap. Click for Free mode.',
  free:'Free mode: right-drag puts a piece anywhere, off what it sits on too. Hold Shift to move it up or down. Click for Set mode.'};
function mvModeShow(){
  {const w=$('#stretchWrap');if(w)w.classList.toggle('gone',VIEW!=='3d'||!T3.ok);}
  const b=$('#move3dMode'); if(!b) return;
  b.classList.toggle('gone',VIEW!=='3d'||!T3.ok);
  if(b.dataset.mode!==MOVE){b.dataset.mode=MOVE;b.innerHTML=MV_ICON[MOVE];}
  b.title=MV_TIP[MOVE]; b.setAttribute('aria-label',MV_TIP[MOVE]); b.setAttribute('aria-pressed',MOVE==='free'?'true':'false');
}
{const b=$('#move3dMode');if(b)b.addEventListener('click',()=>{MOVE=MOVE==='set'?'free':'set';mvModeShow();});}
/* ---------- Move3D step 3 (owner, 2026-12-14; docs\Move3D-Plan.md section 4): stretch a face with its arrow ----------
   A click on a face with a size (the main part's ends, front, back or top: SBPlace.faceAxis) shows an arrow on it (sb-3d.js
   arrow3D); dragging the arrow moves the face out or in, in 2 in steps. The two check boxes (Settings > Shape Builder, also
   on the 3D view bar: Auto scale, Center) choose how (SBPlace.stretchPlan): both, the piece grows both ways and the pieces
   round it follow; Auto scale only, the opposite face stays and the pieces round it follow; Center only, it grows both ways
   and nothing else changes; neither, the opposite face stays and nothing else changes. In Set mode a growth stops when it
   touches another piece. Each step is worked out again from the stone as it was at the press (no creeping), the sizes go
   through setDim (the piece's own stretch rules), and the whole drag is ONE undo step at the drop; Escape puts it back. */
let STR=null;
const ST_WORD={length:'Length',width:'Width',height:'Height'};
function stAxis(key){
  if(!key||ED.open||ED.inplace||MED.open||String(key).indexOf('|')>0||!P||modelOfPiece(P)) return null;
  return SBP.faceAxis(String(key));
}
function stPrefs(){
  const a=$('#stretchAuto'), c=$('#stretchCenter');
  return {auto:a&&typeof a.checked==='boolean'?a.checked:true,center:c&&typeof c.checked==='boolean'?c.checked:false};
}
/* the arrow on the selected face of the piece being worked on (none on the 2D views, for a face with no size, or a model) */
function stArrow(){if(!T3.ok||!arrow3D)return;const fa=VIEW==='3d'&&SEL?stAxis(SEL):null;arrow3D(fa?SEL:null,fa?fa.dir:null);}
function stStart(key,prefs){
  const fa=stAxis(key); if(!fa||!LAST||!LAST.place||!ROOT) return false;
  /* anything typed just before is its own undo step, so the stretch's step holds the stretch only */
  clearTimeout(HIST.timer); snap();
  STR={uid:ACTIVE,fa,dd:0,r0:JSON.stringify(ROOT),place:LAST.place,popt:LAST.popt||{},prefs:prefs||stPrefs(),size:+P.dims[fa.axis],plan:null,label:''};
  return true;
}
function stBack(s){ROOT=JSON.parse(s.r0);const p=pieceOf(s.uid);if(p)P=p;}
function stDrag(d){
  const s=STR; if(!s||!isFinite(d)) return null;
  /* the size snaps to 2 in (owner answer 5): with Center a side face goes out on both sides, so 1 in of drag is 2 in of size */
  const st=s.prefs.center&&s.fa.axis!=='height'?1:2, dd=Math.round(d/st)*st; if(dd===s.dd&&s.label) return s.label;
  s.dd=dd; stBack(s);
  const po=s.popt, plan=SBP.stretchPlan(ROOT,s.uid,s.fa.axis,s.fa.side,dd,s.prefs,{place:s.place,proud:po.proud,boxes:po.boxes,name:po.name,mode:MOVE});
  plan.changes.forEach(c=>{
    const pc=pieceOf(c.uid); if(!pc) return;
    if(c.dims) withPiece(pc,()=>Object.keys(c.dims).forEach(k=>setDim(k,c.dims[k])));
    if(c.place){const pl=placeOf(c.uid);Object.keys(pl).forEach(k=>{delete pl[k];});Object.assign(pl,c.place);}
  });
  s.plan=plan;
  const nv=+P.dims[s.fa.axis], ch=nv-s.size;
  s.label=`${ST_WORD[s.fa.axis]} ${fmtD(nv)} (${ch<0?'−':'+'}${fmtD(Math.abs(ch))})`+(plan.snaps.length?' · '+plan.snaps.join(' · '):'');
  refresh();
  return s.label;
}
function stDrop(){
  const s=STR; STR=null; if(!s) return;
  if(!s.plan||!s.plan.changes.length){stBack(s);refresh(true);return;}
  clearTimeout(HIST.timer); snap(); refresh(true);
}
function stCancel(){const s=STR;STR=null;if(s)stBack(s);refresh(true);}

/* ---------- 2D views ---------- */
const P2=p=>`${p.x.toFixed(3)},${(-p.y).toFixed(3)}`;
const pathD=(pts,close)=>'M'+pts.map(P2).join('L')+(close?'Z':'');
const LOOK2D={polished:['#5d8fb0',1.8,''],steeled:['#a7adb2',2.6,'5 3'],sawn:['#7d8287',2.6,''],rock:['#6e6a64',1,''],starburst:['#9c9688',2.2,'2 2']};
const BAND2D={polished:['#111c26',0.36],steeled:['#e2e4e6',0.5],sawn:['#d3d6d8',0.62],rock:['#b9b5ad',0.5],starburst:['#e6e2d8',0.5]};
/* a face is drawn in its own finish: polished is the plain stone, steeled and sawn are lighter (steeled a little brighter than
   sawn, owner 2026-12-10), rock pitch is rough, starburst a warm light tint (in CorelDRAW it is its own library picture, Starburst.fil) */
function lookOverlay(d,look,id){
  if(look==='starburst') return `<path d="${d}" fill-rule="evenodd" fill="#e6e2d8" fill-opacity=".5" pointer-events="none"/>`;
  if(look==='rock') return `<path d="${d}" fill-rule="evenodd" fill="#cfcbc3" filter="url(#rk${id})" pointer-events="none"/>`;
  if(look==='steeled') return `<path d="${d}" fill-rule="evenodd" fill="#d9dcde" fill-opacity=".5" pointer-events="none"/>`;   /* owner, 2026-12-11: not white */
  if(look==='sawn') return `<path d="${d}" fill-rule="evenodd" fill="#c9cdd0" fill-opacity=".5" pointer-events="none"/>`;
  return `<path d="${d}" fill-rule="evenodd" fill="url(#sh${id})" pointer-events="none"/>`;
}
/* a top piece's rock face photo over a face's box in its own proportion, centred (owner, 2026-12-10; CorelDRAW: FillsFinish.Covered) */
function coverDef(L){
  const asp=L.pic.tileIn>0&&L.pic.tileH>0?L.pic.tileH/L.pic.tileIn:1, w=Math.max(L.W,L.H/asp), h=w*asp, href=String(L.pic.url).replace(/&/g,'&amp;').replace(/"/g,'&quot;');
  return `<pattern id="${L.id}" patternUnits="userSpaceOnUse" x="${(L.cx-w/2).toFixed(3)}" y="${(-L.cy-h/2).toFixed(3)}" width="${w.toFixed(3)}" height="${h.toFixed(3)}"><image href="${href}" width="${w.toFixed(3)}" height="${h.toFixed(3)}" preserveAspectRatio="none"/></pattern>`;
}
function draw2D(svg,e,shapes,o){
  const rand=rng(42), id=o.id, used={}; let body='', minX=1e9,maxX=-1e9,minY=0,maxY=-1e9;
  /* DeepCarve for CorelDRAW: a surface is filled with the granite library picture CorelDRAW fills it with (see libFin above),
     sized and picked as there: tiles of the granite's inches laid out from the middle of the surface's box, or one picture over
     the box (Rock Pitch on a base Horizontal when wider than tall, else Vertical; on a top piece the rock face photo over the
     box in its own proportion, owner 2026-12-10). No picture there: the finish's plain shop gray. Not known yet, or outside
     CorelDRAW: the builder's own pattern and finish look. fin0: the finish to use instead of the key's. base: the surface is on
     a base piece (baseOf). */
  const libDefs={}; let libN=0;
  const fillOf=(g,key,look,pts,fin0,base)=>{
    const fin=SBX.libInfo?(fin0||libFin(e,key,look)):null;
    if(fin&&SBX.libInfo(graniteId(g),fin)){
      let x0=1e9,x1=-1e9,y0=1e9,y1=-1e9; pts.forEach(q=>{x0=Math.min(x0,q.x);x1=Math.max(x1,q.x);y0=Math.min(y0,q.y);y1=Math.max(y1,q.y);});
      const pic=SBX.libFill(graniteId(g),fin,x1-x0,y1-y0,!!base);
      if(pic&&pic.gray) return {fill:libGray(pic.k),lib:true};
      if(pic){
        const cx=(x0+x1)/2, cy=(y0+y1)/2, W=x1-x0, H=y1-y0, k=pic.url+(pic.cover?'|cover|'+[cx,cy,W,H].map(v=>v.toFixed(3)).join(','):pic.stretch?'|fit':'|tile|'+cx.toFixed(3)+','+cy.toFixed(3));
        if(!libDefs[k])libDefs[k]={id:'lp'+id+'_'+(++libN),pic,cx,cy,W,H};
        return {fill:'url(#'+libDefs[k].id+')',lib:true};
      }
    }
    used[g]=1; return {fill:'url(#gr'+id+g+')',lib:false};
  };
  const escA=v=>String(v).replace(/&/g,'&amp;').replace(/"/g,'&quot;').replace(/</g,'&lt;').replace(/>/g,'&gt;');
  /* the other pieces of an assembly (sh.piece, round 14): each drawn plain in its granite and finish where it sits; a click
     on one works on that piece. The sizes and handles stay the piece being worked on's; the view takes in every piece. */
  let oX0=1e9,oX1=-1e9,oY0=1e9,oY1=-1e9;
  shapes.forEach(sh=>{
    const mv=p=>V(p.x+sh.ox,p.y+sh.oy), poly=sh.poly.map(mv);
    if(sh.piece){
      poly.forEach(p=>{oX0=Math.min(oX0,p.x);oX1=Math.max(oX1,p.x);oY0=Math.min(oY0,p.y);oY1=Math.max(oY1,p.y);});
      /* its ridge or apex top stands over its front face (w.out): drawn with it */
      const tops=(sh.wings||[]).filter(w=>w.out).map(w=>w.poly.map(mv)); tops.forEach(pl=>pl.forEach(p=>{oX0=Math.min(oX0,p.x);oX1=Math.max(oX1,p.x);oY0=Math.min(oY0,p.y);oY1=Math.max(oY1,p.y);}));
      const E=sh.e||e, holes=(sh.holes||[]).map(hh=>pathD(hh.map(mv),true)).join(''), faceD=pathD(poly,true)+holes+tops.map(pl=>pathD(pl,true)).join(''), lk=lookForKey(E,sh.faceKey);
      const ff=fillOf(sh.g,sh.faceKey,lk,poly,sh.fin||(SBX.libInfo?libFin(E,sh.faceKey,lk):null),sh.base);
      /* owner, 2026-12-08: its margins and chamfers too, as the artboard draws them (SbDraw.DrawBands) */
      let ob='';
      (sh.bands||[]).forEach(b=>{const pts=b.p.map(mv), inner=b.inner.map(mv), bd=pathD(pts.concat(inner.slice().reverse()),true);
        if(b.w>=0.2){const bf=fillOf(sh.g,b.key,b.look,pts.concat(inner),SBX.libInfo?(b.fin||null):null,sh.base);ob+=`<path d="${bd}" fill="${bf.fill}"/>`+(bf.lib?'':b.look==='polished'?`<path d="${bd}" fill="#0c151d" fill-opacity=".12"/>`:lookOverlay(bd,b.look,id));}
        ob+=`<path d="${pathD(inner)}" fill="none" stroke="${b.look==='polished'?'#0f1820':'#eef2f4'}" stroke-opacity=".9" stroke-width="1" vector-effect="non-scaling-stroke"/>`;});
      body+=`<g data-piece="${escA(sh.piece)}" style="cursor:pointer"><title>${escA(sh.pname||'Piece')}: click to work on it</title><path d="${faceD}" fill-rule="evenodd" fill="${ff.fill}"/>${ff.lib?'':lookOverlay(faceD,lk,id)}${ob}<path d="${faceD}" fill="none" stroke="#4c5257" stroke-width="1.3" vector-effect="non-scaling-stroke" stroke-linejoin="round"/></g>`;
      return;
    }
    /* a ridge or apex top stands over the front face (w.out): the sizes take it in, so the Height reads the full Height */
    poly.concat(...(sh.ghost||[]).map(g=>g.map(mv)),...(sh.wings||[]).filter(w=>w.out).map(w=>w.poly.map(mv))).forEach(p=>{minX=Math.min(minX,p.x);maxX=Math.max(maxX,p.x);minY=Math.min(minY,p.y);maxY=Math.max(maxY,p.y);});
    let pitch='',edges='';
    (sh.ghost||[]).forEach(g=>{pitch+=`<path d="${pathD(g.map(mv),true)}" fill="none" stroke="#8c979f" stroke-width="1.2" stroke-dasharray="6 4" vector-effect="non-scaling-stroke"/>`;});
    sh.pieces.forEach(pc=>{
      const pts=pc.p.map(mv), look=lookForKey(e,pc.key), st=LOOK2D[look]||LOOK2D.polished, on=pc.key===SEL;
      if(look==='rock'){
        const rs=resample(pts,0.35), n=normals(rs);
        const outer=rs.map((q,i)=>add(q,mul(n[i],-((i===0||i===rs.length-1)?0.04:0.12+rand()*0.32))));
        pitch+=`<path d="${pathD(rs.concat(outer.reverse()),true)}" fill="#b9b5ad" stroke="#b9b5ad" stroke-width="1" vector-effect="non-scaling-stroke" stroke-linejoin="round"/>`;
      }
      edges+=`<path d="${pathD(pts)}" fill="none" stroke="${on?'#0b85ec':st[0]}" stroke-width="${on?4:st[1]}" ${st[2]&&!on?`stroke-dasharray="${st[2]}"`:''} vector-effect="non-scaling-stroke" stroke-linejoin="round" stroke-linecap="round"/>`;
      edges+=`<path d="${pathD(pts)}" fill="none" stroke="transparent" stroke-width="16" vector-effect="non-scaling-stroke" data-key="${pc.key}" style="cursor:pointer"/>`;
    });
    const holes=(sh.holes||[]).map(hh=>pathD(hh.map(mv),true)).join(''), faceD=pathD(poly,true)+holes, fon=sh.faceKey===SEL;
    const fl=(sh.flutes||[]).map(f=>`<rect x="${f.x-f.w/2+sh.ox}" y="${-(f.y1+sh.oy)}" width="${f.w}" height="${f.y1-f.y0}" rx="${f.w/2}" fill="#1e2226" fill-opacity=".5"/>`).join('');
    const hr=Math.max(0.35,o.hotR||0.5);
    const hots=(sh.hot||[]).map(x=>{const q=mv(x.p);return `<circle cx="${q.x}" cy="${-q.y}" r="${hr}" class="hot${x.key===SEL?' on':''}" stroke-width="1.5" vector-effect="non-scaling-stroke" data-key="${x.key}"/>`}).join('');
    let wingsS='', exS='', bandS='', bandHit=''; used[sh.g]=1;
    /* the front view as CorelDRAW draws it: the part in its one finish, with its edge bands (margins, chamfers) and the wings and
       zones of another finish drawn over it in their own (owner, 2026-12-08: SbDraw.DrawBands; before, the bands were hidden
       here so the builder matched an artboard that had none) */
    const ff=fillOf(sh.g,sh.faceKey,lookForKey(e,sh.faceKey),poly,sh.fin,sh.base), one=!!sh.corel&&ff.lib;
    (sh.wings||[]).forEach(w=>{const d=pathD(w.poly.map(mv),true), on=w.key===SEL, own=w.own&&(!one||sbFinishOfKey(e,w.key)!==sh.fin);
      const wf=own?fillOf(sh.g,w.key,lookForKey(e,w.key),w.poly.map(mv),undefined,sh.base):null;
      /* an area outside the front face (the ridge or apex top seen from the front) has no stone drawn under it yet */
      if(w.out) wingsS+=`<path d="${d}" fill="${fillOf(sh.g,sh.faceKey,lookForKey(e,sh.faceKey),w.poly.map(mv),sh.fin,sh.base).fill}" pointer-events="none"/>`;
      wingsS+=(own?(wf.lib?`<path d="${d}" fill="${wf.fill}" pointer-events="none"/>`:lookOverlay(d,lookForKey(e,w.key),id)):'')+`<path d="${d}" fill="${on?'#0b85ec':'#000'}" fill-opacity="${on?0.3:(w.shade?0.12:0)}" data-key="${w.key}" style="cursor:pointer"/>`;});
    (sh.steps||[]).forEach(st=>{wingsS+=`<path d="${pathD(st.p.map(mv))}" fill="none" stroke="#32383d" stroke-width="1.5" vector-effect="non-scaling-stroke" pointer-events="none"/>`;});
    (sh.bands||[]).forEach(b=>{
      const pts=b.p.map(mv), inner=b.inner.map(mv), bd=pathD(pts.concat(inner.slice().reverse()),true), on=b.key===SEL;
      if(b.w>=0.2){const bf=fillOf(sh.g,b.key,b.look,pts.concat(inner),sh.corel&&SBX.libInfo?(b.fin||null):null,sh.base);bandS+=`<path d="${bd}" fill="${bf.fill}" pointer-events="none"/>`+(bf.lib?'':b.look==='polished'?`<path d="${bd}" fill="#0c151d" fill-opacity=".12" pointer-events="none"/>`:lookOverlay(bd,b.look,id));}
      if(on) bandS+=`<path d="${bd}" fill="#0b85ec" fill-opacity=".45" pointer-events="none"/>`;
      /* owner, 2026-12-10: a band below the polish has a step down along its line: drawn as a dark line under the light one */
      if(b.below>0&&!on) bandS+=`<path d="${pathD(inner)}" fill="none" stroke="#0f1820" stroke-opacity=".75" stroke-width="2.6" vector-effect="non-scaling-stroke" pointer-events="none"/>`;
      bandS+=`<path d="${pathD(inner)}" fill="none" stroke="${on?'#0b85ec':(b.look==='polished'?'#0f1820':'#eef2f4')}" stroke-opacity=".9" stroke-width="${on?2.5:1}" vector-effect="non-scaling-stroke" pointer-events="none"/>`;
      bandHit+=`<path d="${bd}" fill="transparent" stroke="transparent" stroke-width="${b.w<0.5?12:1}" vector-effect="non-scaling-stroke" data-key="${b.key}" style="cursor:pointer"><title>${b.name}${b.below>0?', '+fmtIn(b.below)+' below the polish':''}</title></path>`;
    });
    (sh.extras||[]).forEach(x=>{const d=pathD(x.poly.map(mv),true), dp=x.t.depth;
      exS+=`<path d="${d}" fill="${dp==='recess'?'#14171a':'transparent'}" fill-opacity="${dp==='recess'?0.3:1}" stroke="${dp==='through'?'none':'#32383d'}" stroke-width="1.5" ${dp==='surface'?'stroke-dasharray="4 3"':''} vector-effect="non-scaling-stroke" data-ex="${x.ex.uid}" style="cursor:move"><title>${x.t.name}</title></path>`;});
    body+=`${pitch}<path d="${faceD}" fill-rule="evenodd" fill="${ff.fill}" data-key="${sh.faceKey}" style="cursor:pointer"/>${ff.lib?'':lookOverlay(faceD,lookForKey(e,sh.faceKey),id)}`+
      (fon?`<path d="${faceD}" fill-rule="evenodd" fill="#0b85ec" fill-opacity=".28" pointer-events="none"/>`:'')+
      (holes?`<path d="${holes}" fill="none" stroke="#7d8287" stroke-width="1.5" vector-effect="non-scaling-stroke"/>`:'')+`${wingsS}${bandS}${fl}${exS}${edges}${bandHit}${hots}`;
  });
  const uX0=Math.min(minX,oX0), uX1=Math.max(maxX,oX1), uY0=Math.min(minY,oY0), uY1=Math.max(maxY,oY1);
  const span=Math.max(uX1-uX0,uY1-uY0,6), fs=span*0.04, gap=span*0.07, side=gap+fs*5.8, tick=fs*0.35;
  const vb=(HOLD&&HOLD.svg===svg)?[HOLD.vb[0]-(P.dims[HOLD.dim]-HOLD.v0)/2,HOLD.vb[1],HOLD.vb[2],HOLD.vb[3]]:[uX0-side,-(uY1+gap*1.2),(uX1-uX0)+side*2,(uY1-uY0)+gap*3.4];
  const dl=(a,b)=>`<path d="${pathD([a,b])}" class="dimline" stroke-width="1" vector-effect="non-scaling-stroke"/>`;
  let dims='';
  const yb=uY0-gap, dk=o.dimKeys||{}, da=k=>dk[k]?` dimedit" data-dim="${dk[k]}`:'';
  dims+=dl(V(minX,yb),V(maxX,yb))+dl(V(minX,yb-tick),V(minX,yb+tick))+dl(V(maxX,yb-tick),V(maxX,yb+tick));
  dims+=`<text class="dimtext${da('bottom')}" x="${(minX+maxX)/2}" y="${-yb+fs*1.25}" font-size="${fs}" text-anchor="middle">${fmtD(maxX-minX)}</text>`;
  const xr=uX1+gap;
  dims+=dl(V(xr,minY),V(xr,maxY))+dl(V(xr-tick,minY),V(xr+tick,minY))+dl(V(xr-tick,maxY),V(xr+tick,maxY));
  dims+=`<text class="dimtext${da('right')}" x="${xr+fs*0.5}" y="${-(minY+maxY)/2+fs*0.35}" font-size="${fs}">${fmtD(maxY-minY)}</text>`;
  (o.extra||[]).forEach(x=>{
    const xl=uX0-gap;
    dims+=dl(V(xl,x.y0),V(xl,x.y1))+dl(V(xl-tick,x.y0),V(xl+tick,x.y0))+dl(V(xl-tick,x.y1),V(xl+tick,x.y1));
    dims+=`<text class="dimtext${da('left')}" x="${xl-fs*0.5}" y="${-(x.y0+x.y1)/2+fs*0.35}" font-size="${fs}" text-anchor="end">${fmtD(x.y1-x.y0)}</text>`+(x.label?`<text class="dimtext" x="${xl-fs*0.5}" y="${-(x.y0+x.y1)/2+fs*1.4}" font-size="${fs*0.7}" text-anchor="end">${x.label}</text>`:"");
  });
  if(o.caption) dims+=`<text class="dimtext" x="${uX0-side+fs*0.6}" y="${-(uY1+gap*1.2)+fs*1.4}" font-size="${fs*0.8}">${o.caption}</text>`;
  let over=''; const hs=Math.max(0.25,o.hotR||span*0.014), ox=o.ox||0, X=p=>(p.x+ox).toFixed(3), Y=p=>(-p.y).toFixed(3);
  (o.handles||[]).forEach(hd=>{over+=`<rect x="${hd.p.x+ox-hs*0.8}" y="${-hd.p.y-hs*0.8}" width="${hs*1.6}" height="${hs*1.6}" rx="${hs*0.3}" class="ph" stroke-width="1.5" vector-effect="non-scaling-stroke" style="cursor:${hd.cur}" data-hd="${hd.hd}" data-xs="${hd.xs==null?'':hd.xs}" data-my="${hd.maxY==null?'':hd.maxY}"><title>${hd.title}</title></rect>`;});
  (o.points||[]).forEach(g=>{
    let hl='',nd='';
    g.items.forEach((it,i)=>{
      ['hi','ho'].forEach(k=>{if(!it[k])return;hl+=`<line x1="${X(it.p)}" y1="${Y(it.p)}" x2="${X(it[k])}" y2="${Y(it[k])}" class="ed-hline"/><circle cx="${X(it[k])}" cy="${Y(it[k])}" r="${hs*0.45}" class="ed-handle"/><circle cx="${X(it[k])}" cy="${Y(it[k])}" r="${hs*1.3}" class="ed-hit" data-ph="${g.slot}|${i}|${k}"/>`;});
      const cls='ed-node'+(it.sel?' sel':'')+(it.ghost?' ghost':'');
      nd+=it.curve?`<circle cx="${X(it.p)}" cy="${Y(it.p)}" r="${hs*0.75}" class="${cls}"/>`:`<rect x="${it.p.x+ox-hs*0.7}" y="${-it.p.y-hs*0.7}" width="${hs*1.4}" height="${hs*1.4}" class="${cls}"/>`;
      nd+=`<circle cx="${X(it.p)}" cy="${Y(it.p)}" r="${hs*1.5}" class="ed-hit" data-pn="${g.slot}|${i}"/>`;
    });
    over+=hl+nd;
  });
  svg.setAttribute('viewBox',vb.map(v=>v.toFixed(3)).join(' '));
  svg.innerHTML=`<defs>${Object.keys(used).map(g=>`<pattern id="gr${id}${g}" patternUnits="userSpaceOnUse" width="${tileIn(g)}" height="${tileIn(g)}"><image href="${tileOf(g)}" width="${tileIn(g)}" height="${tileIn(g)}" preserveAspectRatio="none"/></pattern>`).join('')}${Object.values(libDefs).map(L=>L.pic.cover?coverDef(L):L.pic.stretch?`<pattern id="${L.id}" patternUnits="objectBoundingBox" patternContentUnits="objectBoundingBox" width="1" height="1"><image href="${escA(L.pic.url)}" x="0" y="0" width="1" height="1" preserveAspectRatio="none"/></pattern>`:`<pattern id="${L.id}" patternUnits="userSpaceOnUse" x="${(L.cx-L.pic.tileIn/2).toFixed(3)}" y="${(-L.cy-L.pic.tileH/2).toFixed(3)}" width="${L.pic.tileIn}" height="${L.pic.tileH}"><image href="${escA(L.pic.url)}" width="${L.pic.tileIn}" height="${L.pic.tileH}" preserveAspectRatio="none"/></pattern>`).join('')}
    <filter id="rk${id}" x="0" y="0" width="1" height="1" color-interpolation-filters="sRGB"><feTurbulence type="fractalNoise" baseFrequency="${(0.9*Math.min(1,30/span)+0.25).toFixed(3)}" numOctaves="3" seed="7" result="n"/><feDiffuseLighting in="n" lighting-color="#ffffff" surfaceScale="1.8" diffuseConstant="1"><feDistantLight azimuth="225" elevation="58"/></feDiffuseLighting><feComponentTransfer><feFuncR type="linear" slope="0.42" intercept="0.50"/><feFuncG type="linear" slope="0.42" intercept="0.49"/><feFuncB type="linear" slope="0.42" intercept="0.46"/></feComponentTransfer><feComposite in2="SourceGraphic" operator="in"/></filter>
    <linearGradient id="sh${id}" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#fff" stop-opacity=".10"/><stop offset=".45" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity=".10"/></linearGradient></defs>${body}${dims}${over}`;
}
/* the finish CorelDRAW fills a part's front view with: SbDraw.FinishWord takes the part's front face, else face (slant), else top,
   from the faces sbExport sends. A bevel's front view is filled with its front face's finish, not the top's. */
function sbDrawnFinish(e,pt){
  for(const id of ['front','face','top']) if(pt.fdefs.some(f=>f.id===id)&&hasTag(pt,id)){const f=faceState(e,pt.id+'.'+id).finish;if(f&&String(f).trim())return f;}
  return null;
}
/* where an edge shows in a given view: as a band on the face you are looking at */
function viewFace(pt,face){
  if(pt.kind==='upright') return face;
  if(face==='front') return pt.prof.frontFace||'front';
  if(face==='top') return pt.fdefs.some(f=>f.id==='top')?'top':'topNosing';
  return face;
}
function bandsFor(e,pt,face,pieces){
  const F=viewFace(pt,face), cap=partCaps(pt).includes(F), ep=face==='front'&&pt.kind==='profile'?pt.front.epairs:null;
  /* looking at the front of a slant or bevel, the outline lines are not all edges of one face: ep says which two faces meet on each */
  const pair=pc=>(ep&&ep[pc.tag])||[F,pc.tag,1];
  const pcs=ringWidths(pieces,pc=>{const pr=pair(pc);return cap?capEdge(e,pt,F,pc.tag||''):((pc.tag||'').startsWith('e_')?null:edgeGet(e,pt,pr[0],pr[1]));},face==='back'||face==='left')
    .map(r=>{const pr=pair(r), w=r.ed?(r.ed.on[cap?F:pr[0]]||0)*(cap?1:pr[2]):0;return Object.assign(r,{w:r.ed?Math.max(w,0.085):0,rw:w});});
  const out=[];
  /* a band (Shell Rock) is drawn with the outline it takes at its ends (bandEnds), as the 3D view and the face pages have it */
  /* an edge that runs part of its side is drawn only where it runs (owner, 2026-12-10; runSpans) */
  if(pcs.some(x=>x.w>0)){bandEnds(insetRing(pcs));pcs.filter(x=>x.w>0).forEach(x=>{const nm=x.ed.band||x.ed.margin?x.ed.name:edgeTitle(pt,x.ed.id)+' edge';
    if(x.ed.run&&x.m){runSpans(x).forEach(([i0,i1])=>out.push({p:x.p.slice(i0,i1+1),inner:x.inner.slice(i0,i1+1),w:x.rw,look:x.ed.look,fin:x.ed.fin,key:x.ed.key,name:nm}));return;}
    out.push(Object.assign({p:x.pre||x.post?joinPts(x.pre||[],x.p,x.post||[]):x.p,inner:x.inner,w:x.rw,look:x.ed.look,fin:x.ed.fin,key:x.ed.key,name:nm},x.ed.sink>0?{below:x.ed.sink}:{}));});}
  /* the line across the front where the sloping face meets the upright one carries an edge too */
  if(face==='front'&&pt.kind==='profile') (pt.front.zedges||[]).forEach(z=>{
    const ed=edgeGet(e,pt,z.up,z.dn); if(!ed) return;
    const up=Math.max(0.085,(ed.on[z.up]||0)*z.k), dn=Math.max(0.085,ed.on[z.dn]||0), nm=edgeTitle(pt,ed.id)+' edge';
    out.push({p:z.line,inner:z.line.map(q=>V(q.x,q.y+up)),w:up,look:ed.look,fin:ed.fin,key:ed.key,name:nm},{p:z.line,inner:z.line.map(q=>V(q.x,q.y-dn)),w:dn,look:ed.look,fin:ed.fin,key:ed.key,name:nm});
  });
  return out;
}
function flipShape(sh,ax){
  const m=p=>V(ax-p.x,p.y), rp=a=>a.map(m).reverse(), f=a=>(a||[]).map(x=>Object.assign({},x,{p:rp(x.p)}));
  return Object.assign(sh,{poly:rp(sh.poly),pieces:f(sh.pieces).reverse(),holes:(sh.holes||[]).map(rp),wings:(sh.wings||[]).map(w=>Object.assign({},w,{poly:rp(w.poly)})),steps:f(sh.steps),bands:[],ghost:(sh.ghost||[]).map(rp),
    flutes:(sh.flutes||[]).map(x=>Object.assign({},x,{x:ax-x.x})),extras:[],hot:[]});
}
const FACE_NAME={front:'Front',back:'Back',right:'Right end, front on the left',left:'Left end, front on the right',top:'Top, front at the bottom',bottom:'Bottom, front at the bottom'};
/* the other pieces of an assembly in a view: mk(e, parts) makes a view's shapes for one piece; each other piece is made with
   its parts moved to where it sits from the piece being worked on (sb-place.js), and marked to be drawn plain (draw2D) */
function otherShapes(mk){
  const all=LAST&&LAST.all; if(!all||all.length<2) return [];
  const me=all.find(a=>a.uid===ACTIVE)||all[0], out=[];
  all.forEach(a=>{
    if(a===me) return;
    const d=[0,1,2].map(k=>(a.off[k]||0)-(me.off[k]||0)), ps=a.parts.map(pt=>Object.assign({},pt,{pos:[pt.pos[0]+d[0],pt.pos[1]+d[1],pt.pos[2]+d[2]]}));
    try{withPiece(pieceOf(a.uid),()=>mk(a.e,ps)).forEach(sh=>{sh.piece=a.uid;sh.e=a.e;sh.base=isBasePart(a.e,ps.find(q=>String(sh.faceKey||'').startsWith(q.id+'.'))||null,a.role);sh.pname=pieceName(a.uid);sh.hot=[];sh.bands=sh.corel?(sh.bands||[]):[];out.push(sh);});}
    catch(err){console.error('shape builder: a piece of the assembly could not be drawn',err);}
  });
  return out;
}
const byDz=shapes=>shapes.sort((a,b)=>a.dz-b.dz);
function drawFront(e,parts,target){
  const plain=!!target, one=parts.length===1, m=parts[0], back=!plain&&FACE==='back', edit=!plain&&canEdit('front');
  const mk=(e,parts)=>parts.map(pt=>{
    const wg=pt.front.wings, shade=wg&&(back?wg.faces!=='front':wg.faces!=='back'), tagged=pt.front.pieces.map(pc=>({key:pt.id+'.'+pc.tag,tag:pc.tag,p:pc.p,wing:pc.wing}));
    const sh={poly:pt.front.poly,ox:pt.pos[0]-pt.dims.length/2,oy:pt.pos[1],g:gOf(e,pt.id),base:baseOf(e,pt,''),pieces:tagged,
      faceKey:pt.id+'.'+(back?'back':(pt.kind==='upright'?'front':(pt.prof.frontFace||'front'))),holes:pt.holes,
      flutes:(pt.flutes||[]).filter(f=>f.face===pt.id+(back?'.back':'.front')),extras:back?[]:(pt.extras||[]),
      wings:(wg?wg.polys.map(w=>({key:pt.id+'.'+(back?'back':w.key),poly:w.poly,own:!back&&wg.faces!=='back',shade})):[]).concat(back?[]:(pt.front.zones||[]).map(z=>({key:pt.id+'.'+z.key,poly:z.poly,own:true,shade:false})))
        .concat(pt.front.crown?pt.front.crown.parts.map(c=>({key:pt.id+'.top',poly:c.poly,own:true,shade:false,out:true})):[]),
      steps:(wg&&shade?wg.steps:[]).concat(back?(pt.front.crown?pt.front.crown.parts.map(c=>({p:c.line})):[]):(pt.front.zlines||[]).map(p=>({p}))),
      hot:(one&&pt.front.hot&&!ED.open&&!POINTS&&edit)?Object.keys(pt.front.hot).map(k=>({key:pt.id+'.c_'+k,p:pt.front.hot[k]})):[]};
    if(back){flipShape(sh,pt.dims.length);sh.ox=-pt.pos[0]-pt.dims.length/2;}
    sh.bands=bandsFor(e,pt,back?'back':'front',sh.pieces);
    /* CorelDRAW draws the front of each part filled with one finish (SbDraw.FinishWord); the back is not drawn there */
    if(!back){sh.corel=true;sh.fin=sbDrawnFinish(e,pt);}
    sh.dz=back?-pt.pos[2]:pt.pos[2];
    return sh;
  });
  const shapes=byDz(mk(e,parts).concat(plain?[]:otherShapes(mk)));
  const sh=one&&m.kind==='upright'&&m.front.shoulder<m.dims.height-0.01, extra=sh?[{y0:0,y1:m.front.shoulder,label:'End height'}]:[];/* owner, 2026-12-08: the left dimension is the end (shoulder) height, not a second height */
  draw2D(target||$('#drawing'),e,shapes,{id:plain?'u':'f',extra:plain?[]:extra,caption:plain?'':FACE_NAME[back?'back':'front'],hotR:Math.max(m.dims.length,m.dims.height)*0.014,ox:-m.dims.length/2,
    handles:plain?[]:paramHandles('front'),points:plain?[]:ptOverlay('front'),dimKeys:one&&!ED.open&&edit?{bottom:'length',right:'height',left:e.outlineMode!=='special'?'shoulder':null}:null});
}
/* owner, 2026-12-10: a stone with a ridge or apex top seen from the end: upright to the shoulder, then the top's side
   profile from the front edge (x 0) over the top to the back edge. It was drawn as a full rectangle to the Height */
function crownEnd(pt){
  const cr=pt&&pt.kind==='upright'&&pt.front?pt.front.crown:null; if(!cr||!(cr.R>0)) return null;
  try{
    const W=pt.dims.width, g=window.SB.crownSide(cr,W/2,-W/2).pts.map(q=>V(W/2-q.z,cr.y0+cr.R*q.t));
    return closeOutline([{tag:'bottom',p:[V(0,0),V(W,0)]},{tag:'back',p:[V(W,0),V(W,cr.y0)]},{tag:'top',p:g.slice().reverse()},{tag:'front',p:[V(0,cr.y0),V(0,0)]}]);
  }catch(err){return null;}
}
function drawEnd(e,parts){
  const one=parts.length===1, m=parts[0], left=FACE==='left', edit=canEdit('end');
  const mk=(e,parts)=>parts.map(pt=>{
    const sec=pt.lift?pt.lift.section(left?pt.lift.hL:pt.lift.hR):(crownEnd(pt)||pt.prof), tagged=sec.pieces.map(pc=>({key:pt.id+'.'+pc.tag,tag:pc.tag,p:pc.p}));
    const sh={poly:sec.poly,ox:-pt.pos[2]-pt.dims.width/2,oy:pt.pos[1],g:gOf(e,pt.id),base:baseOf(e,pt,''),pieces:tagged,faceKey:pt.id+'.'+(left?'left':'right'),ghost:pt.lift?[pt.prof.poly]:[]};
    if(left){flipShape(sh,pt.dims.width);sh.ox=pt.pos[2]-pt.dims.width/2;}
    sh.bands=bandsFor(e,pt,left?'left':'right',sh.pieces);
    sh.dz=left?-pt.pos[0]:pt.pos[0];
    return sh;
  });
  const shapes=byDz(mk(e,parts).concat(otherShapes(mk)));
  draw2D($('#endview'),e,shapes,{id:'e',caption:FACE_NAME[left?'left':'right'],hotR:Math.max(m.dims.width,m.dims.height)*0.02,ox:-m.dims.width/2,
    handles:paramHandles('end'),points:ptOverlay('end'),dimKeys:one&&!ED.open&&edit?{bottom:'width',right:'height'}:null});
}
function drawPlan(e,parts){
  const bot=FACE==='bottom';
  const mk=(e,parts)=>parts.map(pt=>{
    const L=pt.dims.length, W=pt.dims.width, pcs=[{tag:'front',p:[V(0,0),V(L,0)]},{tag:'right',p:[V(L,0),V(L,W)]},{tag:'back',p:[V(L,W),V(0,W)]},{tag:'left',p:[V(0,W),V(0,0)]}].map(pc=>Object.assign(pc,{key:pt.id+'.'+pc.tag}));
    const fk=bot?'bottom':(pt.fdefs.some(f=>f.id==='top')?'top':(pt.fdefs.some(f=>f.id==='face')?'face':'top'));
    return {poly:pcs.map(pc=>pc.p[0]),ox:pt.pos[0]-L/2,oy:-pt.pos[2]-W/2,g:gOf(e,pt.id),base:baseOf(e,pt,''),pieces:pcs,faceKey:pt.id+'.'+fk,bands:bandsFor(e,pt,bot?'bottom':'top',pcs),dz:bot?-pt.pos[1]:pt.pos[1]};
  });
  const shapes=byDz(mk(e,parts).concat(otherShapes(mk)));
  draw2D($('#drawing'),e,shapes,{id:'f',caption:FACE_NAME[FACE],hotR:1});
}

/* ---------- 2D editing: drag handles, points on the piece, typed dimensions ---------- */
let POINTS=false, PSEL=null, pdrag=null, skipClick=false;
/* while something is being dragged the view holds still, so the stone grows under the pointer instead of the picture rescaling */
let HOLD=null;
const SLOT_KIND={top:'top',leftType:'side',rightType:'side',outline:'outline',profile:'profile'};
const clamp=(v,a,b)=>Math.min(b,Math.max(a,v)), r100=v=>Math.round(v*100)/100;
function slotNodes(slot){
  const t=typeOf(P[slot],SLOT_KIND[slot]);
  if(slot==='top') return (P.flip&&!isSym(t.nodes,'top'))?mirrorPath(t.nodes,'top'):t.nodes;
  if(slot==='profile'&&!t.nodes){const m=LAST.parts[0], pl=m.prof.poly, W=m.dims.width, H=m.dims.height;return [pl[0]].concat(pl.slice(1).reverse()).map(p=>N(p.x/W,p.y/H));}
  return t.nodes;
}
function worldFrame(slot){
  const e=LAST.e, m=LAST.parts[0], d=m.dims, f=m.front.frame;
  if(slot==='top'){const dx=(f.TR.x-f.TL.x)||1;return {toW:p=>V(f.TL.x+p.x*dx,f.base0+p.y*f.Rm),toL:w=>V((w.x-f.TL.x)/dx,(w.y-f.base0)/f.Rm)};}
  if(slot==='leftType'){const a=Math.abs(e.leftAmt)||1;return {toW:p=>V(f.x0-p.x*a,p.y*f.hL),toL:w=>V((f.x0-w.x)/a,w.y/f.hL)};}
  if(slot==='rightType'){const a=Math.abs(e.rightAmt)||1;return {toW:p=>V(f.x1+p.x*a,p.y*f.hR),toL:w=>V((w.x-f.x1)/a,w.y/f.hR)};}
  if(slot==='outline') return {toW:p=>V(p.x*d.length,p.y*d.height),toL:w=>V(w.x/d.length,w.y/d.height)};
  return {toW:p=>V(p.x*d.width,p.y*d.height),toL:w=>V(w.x/d.width,w.y/d.height)};
}
const canEdit=view=>view==='front'?(VIEW==='front'&&FACE==='front'):(VIEW==='end'&&FACE==='right');
function pointSlots(view){
  if(!POINTS||ED.open||!LAST||LAST.parts.length!==1||!canEdit(view)) return [];
  const m=LAST.parts[0];
  if(view==='front'&&m.kind==='upright') return P.outlineMode==='special'?['outline']:(P.sym?['top','leftType']:['top','leftType','rightType']);
  if(view==='end'&&m.kind==='profile'&&!m.item.fixedProfile) return ['profile'];
  return [];
}
function ptOverlay(view){
  return pointSlots(view).map(slot=>{
    const live=ED.inplace&&ED.slot===slot, F=live?ED.F:worldFrame(slot), nodes=live?ED.nodes:slotNodes(slot), kind=SLOT_KIND[slot];
    const sym=live?ED.sym:(canSym(kind)&&isSym(nodes,kind)&&(slot!=='top'||P.sym));
    const g=sym?nodes.filter(n=>isLeftHalf(n,kind)).length+(nodes.some(n=>isCenter(n,kind))?1:0):Infinity;
    return {slot,items:nodes.map((n,i)=>({p:F.toW(n),hi:n.hi&&F.toW(V(n.x+n.hi[0],n.y+n.hi[1])),ho:n.ho&&F.toW(V(n.x+n.ho[0],n.y+n.ho[1])),curve:!!(n.hi||n.ho),ghost:i>=g,sel:!!PSEL&&PSEL.slot===slot&&PSEL.i===(i>=g?nodes.length-1-i:i)}))};
  });
}
function paramHandles(view){
  if(POINTS||ED.open||!LAST||LAST.parts.length!==1||!canEdit(view)||(P&&P.model)) return [];
  const e=LAST.e, m=LAST.parts[0], d=m.dims, L=d.length, W=d.width, H=d.height, out=[];
  const mid=pl=>{const c=cutEnd(pl,plen(pl)/2);return c[c.length-1];};
  if(view==='front'){
    if(m.kind==='upright'&&e.outlineMode!=='special'){
      const f=m.front.frame, tp=m.front.pieces.filter(p=>p.tag==='top').flatMap(p=>p.p);
      if(f.maxY>0&&tp.length){const top=Math.max(...tp.map(q=>q.y)), at=tp.filter(q=>q.y>top-1e-6);out.push({hd:'rise',p:at[Math.floor(at.length/2)],cur:'ns-resize',maxY:f.maxY,title:'Drag to change the rise'});}
      else out.push({hd:'height',p:V(L/2,H),cur:'ns-resize',title:'Drag to change the height'});
      const side=(tk,ak,sign,hh)=>{
        const t=typeOf(e[tk],'side'); if(t.noAmount) return false;
        /* owner, 2026-12-08: an outward side keeps its widest point on the Length, so its handle sits on the bottom joint and
           dragging it in or out sets how far the joint is pulled in (the amount) */
        const rx=Math.max(0,...sampleNodes(t.nodes,p=>p).map(p=>p.x));
        if(rx>1e-6){const jx=sign<0?f.x0:f.x1;out.push({hd:sign<0?'leftOut':'rightOut',p:V(jx,0),cur:'ew-resize',xs:rx,title:'Drag to change the taper or bow'});return true;}
        const S=sampleNodes(t.nodes,p=>p); let bi=0; S.forEach((q,i)=>{if(Math.abs(q.x)>Math.abs(S[bi].x)+1e-9)bi=i;});
        const q=bi===S.length-1?lerp(S[0],S[S.length-1],0.72):S[bi]; if(Math.abs(q.x)<1e-6) return false;
        out.push({hd:ak,p:V((sign<0?f.x0:f.x1)+sign*q.x*e[ak],q.y*hh),cur:'ew-resize',xs:q.x,title:'Drag to change the taper or bow'}); return true;
      };
      side('leftType','leftAmt',-1,f.hL);
      const rp=m.front.pieces.find(p=>p.tag==='right');
      if(!e.sym&&side('rightType','rightAmt',1,f.hR)){if(rp){const c=cutEnd(rp.p,plen(rp.p)*0.8);out.push({hd:'length',p:c[c.length-1],cur:'ew-resize',title:'Drag to change the length'});}}
      else if(rp) out.push({hd:'length',p:mid(rp.p),cur:'ew-resize',title:'Drag to change the length'});
    } else out.push({hd:'length',p:V(L,H/2),cur:'ew-resize',title:'Drag to change the length'},{hd:'height',p:V(L/2,H),cur:'ns-resize',title:'Drag to change the height'});
  } else {
    out.push({hd:'width',p:V(W,H/2),cur:'ew-resize',title:m.kind==='upright'?'Drag to change the thickness':'Drag to change the width'});
    const t=m.kind==='profile'?typeOf(e.profile,'profile'):{gen:'rect'};
    if(t.gen==='slant'){
      const tn=clamp(e.prof.topNosing,0,W-1), fn=clamp(e.prof.frontNosing,0,H-1);
      out.push({hd:'height',p:V(W,H),cur:'ns-resize',title:'Drag to change the height'},{hd:'topNosing',p:V(W-tn,H),cur:'ew-resize',title:'Drag to change the top nosing'},{hd:'frontNosing',p:V(0,fn),cur:'ns-resize',title:'Drag to change the front nosing'});
    } else if(t.gen==='bevel'){
      out.push({hd:'height',p:V(W,H),cur:'ns-resize',title:'Drag to change the back height'},{hd:'drop',p:V(0,H-clamp(e.prof.drop,0,H-1)),cur:'ns-resize',title:'Drag to change the drop'});
    } else out.push({hd:'height',p:V(W/2,H),cur:'ns-resize',title:'Drag to change the height'});
  }
  return out;
}
function applyHandle(d,w){
  const i=d.init;
  if(d.hd==='length'){const v=snap2(w.x);if(v!==P.dims.length)setDim('length',v);}
  else if(d.hd==='height'){const v=snap2(w.y);if(v!==P.dims.height)setDim('height',v);}
  else if(d.hd==='width') P.dims.width=snap2(w.x);
  else if(d.hd==='rise'){const my=d.maxY||1, nh=snap2(i.dims.height+(w.y-d.start.y)), nr=r100(i.rise+(nh-i.dims.height)/my);if(nr>=0){P.rise=nr;P.dims.height=nh;}}
  else if(d.hd==='leftAmt') P.leftAmt=Math.max(0,r100(-(w.x-d.x0)/d.xs));
  else if(d.hd==='rightAmt') P.rightAmt=Math.max(0,r100((w.x-d.x1)/d.xs));
  /* owner, 2026-12-08: outward sides, dragged at the bottom joint (the widest point stays on the Length) */
  /* review, owner 2026-12-08: a joint is never dragged past the middle (each side may pull in at most half the room) */
  else if(d.hd==='leftOut') P.leftAmt=clamp(r100((w.x-(d.wwL||0))/d.xs),0,Math.max(0,(P.dims.length-(d.wwL||0)-(d.wwR||0)-1)/2/d.xs));
  else if(d.hd==='rightOut') P.rightAmt=clamp(r100((P.dims.length-(d.wwR||0)-w.x)/d.xs),0,Math.max(0,(P.dims.length-(d.wwL||0)-(d.wwR||0)-1)/2/d.xs));
  else if(d.hd==='topNosing') P.prof.topNosing=clamp(r100(P.dims.width-w.x),0,P.dims.width-1);
  else if(d.hd==='frontNosing') P.prof.frontNosing=clamp(r100(w.y),0,P.dims.height-1);
  else if(d.hd==='drop') P.prof.drop=clamp(r100(P.dims.height-w.y),0,P.dims.height-1);
}
function ptLoad(slot){
  const kind=SLOT_KIND[slot], nodes=clone(slotNodes(slot)), f=LAST.parts[0].front.frame;
  ED.kind=kind;ED.slot=slot;ED.nodes=nodes;ED.sizing=null;ED.group='';ED.name='';ED.sel=-1;
  /* a top that slopes to the front and back keeps doing so, with its side profile, while its front line is edited */
  edLoadTop(slot==='top'?typeOf(P.top,'top'):null);
  ED.sym=canSym(kind)&&isSym(nodes,kind)&&(slot!=='top'||P.sym);
  ED.F=worldFrame(slot);
  if(slot==='top'){ED.base0=f.base0;ED.Rm=f.Rm;P.rise=f.Rm;}
  /* (the side profile and the front line's high point as they were, for ptLive) */
  ED.side0=edCrownOn()&&ED.other?clone(ED.other):null; ED.my0=Math.max(0,...sampleNodes(nodes,p=>p).map(p=>p.y));
  if(slot==='leftType'&&!(Math.abs(P.leftAmt)>0)) P.leftAmt=1;
  if(slot==='rightType'&&!(Math.abs(P.rightAmt)>0)) P.rightAmt=1;
  ED.inplace=true;
}
function ptLive(){
  if(ED.slot!=='top') return;
  const my=Math.max(0,...sampleNodes(ED.nodes,p=>p).map(p=>p.y));
  if(my<=0.001){P.dims.height=snap2(ED.base0);P.rise=ED.Rm;return;}
  /* owner, 2026-12-10: a top that slopes to the front and back (Ridge, Apex) is as high as the lower of its two lines,
     and only the front line is seen here. So the side profile, which is not seen, is made taller or lower with the
     front line's high point and keeps its shape (top: how high the top then is). The stone used to be made taller as
     for an ordinary top while the roof stayed as it was: dragging the peak up 2" moved the shoulder up 2" instead. */
  let top=my;
  if(ED.side0&&ED.my0>0.001){const k=my/ED.my0, hk=q=>q?[q[0],q[1]*k]:null;
    ED.other=ED.side0.map(n=>Object.assign({},n,{y:n.y*k,hi:hk(n.hi),ho:hk(n.ho)}));
    const g=Math.max(0,...sampleNodes(ED.other,p=>p).map(p=>p.y)); if(g>0.001) top=Math.min(my,g);}
  let hs=snap2(ED.base0+ED.Rm*top); if(hs<ED.base0+0.25) hs=Math.min(MAXDIM,Math.ceil((ED.base0+0.25)/2)*2);
  P.dims.height=hs; P.rise=(hs-ED.base0)/top;
}
function ptCommit(){
  const slot=ED.slot, id='job:pt'+Date.now().toString(36)+(++jobCount);
  jobTypes[id]=Object.assign({id,kind:ED.kind,name:'Custom '+KIND_ONE[ED.kind],sizing:null,group:'',add:0},edTopFields());
  if(slot==='top') P.flip=false;
  ED.inplace=false;ED.slot=null;setSlot(slot,id);
}
function ptCancel(){ED.inplace=false;ED.slot=null;}
function ptOp(fn){
  if(!PSEL||ED.open) return;
  ptLoad(PSEL.slot);ED.sel=PSEL.i;fn();ptLive();
  if(fn===deleteCore) PSEL=null;
  ptCommit();refresh(true);
}
function slotForKey(key,view){
  const pid=key.split('.')[0], fid=key.split('.')[1], sl=pointSlots(view); if(pid!=='main'||!sl.length) return null;
  if(view==='end') return fid==='bottom'?null:'profile';
  if(sl[0]==='outline') return ['top','left','right'].includes(fid)?'outline':null;
  return fid==='top'?'top':fid==='left'?'leftType':fid==='right'?(P.sym?'leftType':'rightType'):null;
}
function svgWorld(svg,ev,ox,inv){const p=svg.createSVGPoint();p.x=ev.clientX;p.y=ev.clientY;const r=p.matrixTransform(inv||svg.getScreenCTM().inverse());return V(r.x-ox,-r.y);}
function openDimEdit(dim,ev){
  const m=LAST.parts[0], cur=dim==='shoulder'?m.front.shoulder:P.dims[dim], st=$('#stage'), b=st.getBoundingClientRect();
  document.querySelectorAll('.dimfloat').forEach(x=>x.remove());
  const inp=h('input',{type:'text',class:'dim dimfloat',value:dimStr(r100(cur)),'aria-label':'New '+dim});
  inp.style.left=Math.max(4,Math.min(b.width-104,ev.clientX-b.left-48))+'px'; inp.style.top=(ev.clientY-b.top-18)+'px';
  let done=false;
  const commit=ok=>{
    if(done) return; done=true; const v=parseDim(inp.value); inp.remove();
    if(ok&&!isFinite(v)&&window.SBHost) SBHost.note(DCLength.GRANITE_MESSAGE,'error');
    if(!ok||!isFinite(v)||v<=0) return;
    if(dim==='shoulder'){const f=m.front.frame, H=P.dims.height;if(m.front.crown){if(v<H)P.rise=r100((H-v)/(m.front.crown.M||1));}else if(f.maxY>0&&v<H)P.rise=r100((H-v)/f.maxY);}
    else if(dim==='width') P.dims.width=snapQ(v); else setDim(dim,v);
    refresh(true);
  };
  inp.addEventListener('keydown',e2=>{if(e2.key==='Enter')commit(true);if(e2.key==='Escape')commit(false);});
  inp.addEventListener('blur',()=>commit(true));
  st.append(inp); inp.focus(); inp.select();
}
function bind2D(svg,view){
  const oxOf=()=>{const m=LAST.parts[0];return view==='front'?-m.dims.length/2:-m.dims.width/2;};
  svg.addEventListener('pointerdown',ev=>{
    if(ED.open||!LAST) return;
    const t=ev.target.closest('[data-pn],[data-ph],[data-hd],[data-ex]'); if(!t) return;
    ev.preventDefault(); svg.setPointerCapture(ev.pointerId); const ox=oxOf(), hk=view==='end'?'width':'length', vb0=(svg.getAttribute('viewBox')||'').split(' ').map(Number);
    HOLD=vb0.length===4&&vb0.every(isFinite)?{svg,vb:vb0,dim:hk,v0:P.dims[hk],inv:svg.getScreenCTM().inverse()}:null;
    if(t.dataset.ex){const ex=(P.extras||[]).find(x=>x.uid===t.dataset.ex);if(ex)pdrag={type:'ex',view,ox,ex,start:svgWorld(svg,ev,ox),init:{x:ex.x,y:ex.y},moved:false};return;}
    const fr0=(LAST.parts[0].front&&LAST.parts[0].front.frame)||{};
    if(t.dataset.hd){pdrag={wwL:fr0.wwL||0,wwR:fr0.wwR||0,x0:fr0.x0||0,x1:fr0.x1==null?P.dims.length:fr0.x1,type:'hd',view,ox,hd:t.dataset.hd,xs:parseFloat(t.dataset.xs)||1,maxY:parseFloat(t.dataset.my)||1,start:svgWorld(svg,ev,ox),init:clone({dims:P.dims,rise:P.rise})};return;}
    const sp=(t.dataset.pn||t.dataset.ph).split('|');
    ptLoad(sp[0]); pdrag={type:t.dataset.pn?'n':'h',view,ox,slot:sp[0],i:+sp[1],h:sp[2],moved:false};
    PSEL={slot:sp[0],i:partnerOf(+sp[1])}; refresh();
  });
  svg.addEventListener('pointermove',ev=>{
    if(!pdrag||pdrag.view!==view) return;
    const w=svgWorld(svg,ev,pdrag.ox,HOLD&&HOLD.inv);
    if(pdrag.type==='ex'){const x=pdrag.ex,t=typeOf(x.type,'extra');x.x=r100(pdrag.init.x+w.x-pdrag.start.x);x.y=r100(pdrag.init.y+w.y-pdrag.start.y);if(t)placeExtra(x,t,LAST.parts[0]);pdrag.moved=true;refresh();return;}
    if(pdrag.type==='hd'){applyHandle(pdrag,w);pdrag.moved=true;refresh();return;}
    dragCore({type:pdrag.type,i:pdrag.i,h:pdrag.h},ED.F.toL(w)); ptLive(); pdrag.moved=true; refresh();
  });
  const up=()=>{
    if(!pdrag){HOLD=null;return;}
    if(pdrag.view!==view) return;
    const d=pdrag; pdrag=null; HOLD=null; skipClick=true; setTimeout(()=>{skipClick=false;},60);
    if(d.type==='n'||d.type==='h'){if(d.moved) ptCommit(); else ptCancel();}
    if(d.type==='ex'&&!d.moved){openWin('finish','extras');}
    refresh(true);
  };
  svg.addEventListener('pointerup',up); svg.addEventListener('pointercancel',up);
  svg.addEventListener('click',ev=>{
    if(skipClick||ED.open||!LAST) return;
    const dm=ev.target.closest('[data-dim]'); if(dm){openDimEdit(dm.dataset.dim,ev);return;}
    const pc=ev.target.closest('[data-piece]'); if(pc){setActive(pc.dataset.piece);return;}
    const t=ev.target.closest('[data-key]'), slot=t&&POINTS&&canEdit(view)?slotForKey(t.dataset.key,view):null;
    if(slot){
      const w=svgWorld(svg,ev,oxOf()), m=LAST.parts[0];
      if(slot==='leftType'&&t.dataset.key.endsWith('.right')) w.x=m.dims.length-w.x;
      ptLoad(slot); const F={toS:p=>ED.F.toW(p),toL:q=>ED.F.toL(q)};
      if(insertCore(w,F,Math.max(m.dims.length,m.dims.height)*0.04)){PSEL={slot,i:ED.sel};ptLive();ptCommit();} else ptCancel();
      refresh(true); return;
    }
    select(t?t.dataset.key:null);
  });
}
bind2D($('#drawing'),'front'); bind2D($('#endview'),'end');
$('#ptSw').addEventListener('change',ev=>{
  if(ev.target.checked){
    P.pt={top:P.top,flip:P.flip,rise:P.rise,height:P.dims.height,leftType:P.leftType,leftAmt:P.leftAmt,rightType:P.rightType,rightAmt:P.rightAmt,outline:P.outline,profile:P.profile};
    if(VIEW==='3d'){VIEW='front';FACE='front';} else if(FACE!=='front'&&FACE!=='right'){VIEW='front';FACE='front';}
  } else if(P.pt){
    /* turning it off puts every reshaped edge back to the standard shape it started from */
    const b=P.pt, moved=k=>String(P[k]||'').startsWith('job:pt');
    if(moved('top')){P.top=b.top;P.flip=b.flip;P.rise=b.rise;P.dims.height=b.height;}
    if(moved('leftType')){P.leftType=b.leftType;P.leftAmt=b.leftAmt;}
    if(moved('rightType')){P.rightType=b.rightType;P.rightAmt=b.rightAmt;}
    if(moved('outline')) P.outline=b.outline;
    if(moved('profile')) P.profile=b.profile;
    P.pt=null;
  }
  PSEL=null;SEL=null;refresh(true);
});
$('#ptCurve').addEventListener('click',()=>ptOp(smoothCore)); $('#ptDel').addEventListener('click',()=>ptOp(deleteCore));

/* ---------- selection popover ---------- */
let QUIET=false, POPX=null;
function select(key){
  /* a surface of another piece of an assembly (3D key '<uid>|<key>'): that piece becomes the one being worked on */
  /* round 14 review: setActive says no while the point editor is open (or the piece is gone); the click is then dropped,
     so the same face of the piece being worked on is not selected instead */
  if(key&&String(key).indexOf('|')>0){const i=key.indexOf('|'),uid=key.slice(0,i);setActive(uid);if(ACTIVE!==uid)return;key=key.slice(i+1);}
  /* a slope of a ridge or apex top is the Top: one finish for the whole top */
  if(key) key=topKeyOf(key);
  if((key||null)!==SEL) POPX=null;
  QUIET=false; SEL=key||null; if(SEL) PART=SEL.split('.')[0];
  if(T3.ok){T3.meshes.forEach(setMat);render3D();}
  refresh(true);
}
function finishOptions(){return finishes().map(f=>[f.id,f.name]);}
function setFace(key,patch){
  const st=P.faces[key]||(P.faces[key]={finish:'polished',billing:'granite'}), pid=key.split('.')[0], fid=key.split('.')[1];
  Object.assign(st,patch);
  if(key==='main.top') delete P.topAuto;
  if(patch.finish){const pt=LAST.parts.find(p=>p.id===pid), std=pt&&pt.std&&pt.std[fid];st.billing=patch.finish===std?'granite':'finishing';}
  if(P.sym&&fid==='left') P.faces[pid+'.right']=clone(st);
  if(P.sym&&fid==='wingL') P.faces[pid+'.wingR']=clone(st);
}
function renderPop(){
  const pop=$('#pop');
  if(!SEL||ED.open||!LAST||QUIET){pop.innerHTML='';pop.classList.add('gone');return;}
  const act=document.activeElement; if(act&&pop.contains(act)&&act.tagName==='INPUT'&&!pop.classList.contains('gone')&&pop.dataset.key===SEL) return;
  pop.innerHTML=''; pop.dataset.key=SEL;
  const e=LAST.e, parts=LAST.parts, pid=SEL.split('.')[0], fid=SEL.split('.')[1], pt=parts.find(p=>p.id===pid); pop.classList.remove('gone');
  const built=pt&&pt.kind==='upright'&&P.outlineMode!=='special', special=pt&&pt.kind==='upright'&&P.outlineMode==='special';
  ap(pop,h('button',{class:'link x',type:'button','aria-label':'Close',onclick:()=>select(null)},icon('x','sm')),h('strong',{text:keyLabel(parts,SEL)}));
  if(fid.startsWith('a_')){additionPop(pop,fid.slice(2));return;}
  if(fid.startsWith('b_')){ap(pop,borderRows());return;}
  if(fid.startsWith('e_')){
    ap(pop,edgeRows(symKey(pid+'.'+fid.slice(2).split('#')[0]),'Edge'),h('div',{class:'sub',text:'An edge is its own surface, with its own finish. It is billed as finishing. Choose None to take it off.'}));
    return;
  }
  if(fid.startsWith('c_')){
    const ck=fid.slice(2), src=(P.sym&&ck==='tr')?'tl':(P.sym&&ck==='br')?'bl':ck;
    ap(pop,cornerRows(src,'Corner'),h('div',{class:'sub',text:(P.sym?'Symmetric is on, so the matching corner follows. ':'')+'Corners are billed as finishing.'}));
    return;
  }
  const real=(P.sym&&fid==='right'&&pid==='main')?pid+'.left':(P.sym&&fid==='wingR')?pid+'.wingL':SEL, st=faceState(e,real), std=(pt&&pt.std)||{};
  /* 1. finish: one tap, with the standard marked */
  ap(pop,h('h3',{class:'first',text:'Finish'}),
    h('div',{class:'ticks'},finList([st.finish,std[fid]]).map(fin=>tick(fin.name,st.finish===fin.id,()=>{if(st.finish===fin.id)return;setFace(real,{finish:fin.id});refresh(true);},{std:std[fid]===fin.id,title:std[fid]===fin.id?'Standard finish for this face':''}))),
    lookOf(st.finish)==='starburst'
      ? h('div',{class:'pbill',title:'Request Quote adds DeepCarve\'s Starburst service once to each piece that has Starburst on its face pages: one flat price per piece, from DeepCarve.'},h('span',{text:'Starburst service, added at Request Quote'}))
      : h('div',{class:'pbill'},h('span',{text:st.billing==='finishing'?'Billed as extra finishing':st.finish===(std[fid]||'polished')?'Standard finish: Request Quote sends it, DeepCarve prices it':'Included in the granite here: Request Quote still sends this finish, DeepCarve prices it'}),lineSum([SEL,real]),
      h('button',{class:'link',type:'button',onclick:()=>{setFace(real,{billing:st.billing==='finishing'?'granite':'finishing'});refresh(true);}},st.billing==='finishing'?'Include it':'Bill it')));
  {const g=engraveForKey(e,parts,real);if(g)ap(pop,h('div',{class:'pbill',style:'margin-top:4px'},h('span',{text:g.ok?(g.why||'Can be engraved'):g.why})));}
  /* 2. shape of this side, where it has one */
  if(built&&fid==='top'){
    const tT=typeOf(P.top,'top'), flat=!sampleNodes(tT.nodes,p=>p).some(p=>Math.abs(p.y)>1e-6);
    ap(pop,h('h3',{text:'Shape'}),row('Profile',typeSel('top',()=>P.top,pickTop,'Top profile'),editBtn('top','top')),flat?null:row('Rise',numI(()=>P.rise,v=>P.rise=v,{label:'Top rise'})));
  }
  if(built&&(fid==='left'||fid==='right')){
    const lk=(P.sym||fid==='left')?'leftType':'rightType', ak=lk==='leftType'?'leftAmt':'rightAmt', t=typeOf(P[lk],'side');
    ap(pop,h('h3',{text:'Shape'}),row('Side',typeSel('side',()=>P[lk],v=>P[lk]=v,'Side type'),editBtn('side',lk)),t.noAmount?null:row('Amount',numI(()=>P[ak],v=>P[ak]=v,{label:'Side amount'})));
  }
  if(pt&&pt.kind==='profile'&&parts.length===1&&((fid==='topNosing'&&typeOf(P.profile,'profile').gen==='slant')||(fid==='top'&&typeOf(P.profile,'profile').gen==='bevel'))){
    const tT=typeOf(P.top,'top'), flat=!sampleNodes(tT.nodes,p=>p).some(p=>Math.abs(p.y)>1e-6);
    ap(pop,h('h3',{text:'Shape'}),row('Profile',typeSel('top',()=>P.top,v=>{P.top=v;if(!(P.rise>0))P.rise=3;},'Top profile'),editBtn('top','top')),flat?null:row('Rise',numI(()=>P.rise,v=>P.rise=v,{label:'Top rise'})));
  }
  if(special&&fid!=='front'&&fid!=='back'&&fid!=='bottom') ap(pop,h('h3',{text:'Shape'}),row('Outline',typeSel('outline',()=>P.outline,v=>P.outline=v,'Special shape'),editBtn('outline','outline')));
  /* 3. edges: one line each, opened one at a time */
  const touching=pt?partEdges(pt).filter(x=>x.a===fid||x.b===fid):[];
  if(touching.length){
    const nSet=touching.filter(x=>edgeGet(e,pt,x.a,x.b)).length;
    ap(pop,h('h3',{title:'Where this face meets the ones next to it',text:'Edges'+(nSet?` (${nSet} set)`:'')}));
    touching.forEach(x=>{
      const other=faceLabel(pt,x.a===fid?x.b:x.a), ed=edgeGet(e,pt,x.a,x.b), open=POPX===x.id;
      const sum=ed?ed.t.name+(ed.size?' '+String(ed.size).split('x').map(z=>z+'"').join(' × '):'')+', '+finOf(ed.fin).name:'None';
      ap(pop,h('button',{type:'button',class:'erow'+(open?' open':''),'aria-expanded':open?'true':'false','aria-label':`${other} edge: ${sum}`,onclick:()=>{POPX=open?null:x.id;renderPop();}},
        h('span',{class:'en',text:other}),h('span',{class:'es'+(ed?' set':''),text:sum}),h('span',{class:'ec','aria-hidden':'true'},icon(open?'down':'right','sm'))),
        open?h('div',{class:'ebox'},edgeRows(symKey(pt.id+'.'+x.id),'Edge')):null);
    });
  }
}

/* ---------- refresh ---------- */
let LAST=null, pending=false, wantPanel=false;
function refresh(panel){
  if(panel) wantPanel=true;
  if(pending) return; pending=true;
  requestAnimationFrame(()=>{pending=false;const p=wantPanel;wantPanel=false;doRefresh(p);});
}
/* tidy the piece P before it is built (sizes to 1/4", granite ids, wings, edges under their part's key, faces, extras) */
function tidyPiece(){
  ['length','width','height'].forEach(k=>{if(isFinite(P.dims[k]))P.dims[k]=snapQ(P.dims[k]);});
  /* owner, 2026-12-10: a model's settings are kept held to their limits, and its size is the whole model's (not typed) */
  {const md=modelOfPiece(P);if(md){P.model.params=Object.assign({},md.lay.params);if(md.lay.parts.length)P.dims={length:md.lay.size.length,width:md.lay.size.width,height:md.lay.size.height};}}
  P.granite=graniteId(P.granite); if(P.partGranite) Object.keys(P.partGranite).forEach(k=>{P.partGranite[k]=graniteId(P.partGranite[k]);});
  if(!P.wings||!P.wings.L) P.wings=newWings();
  if(!P.edges) P.edges={};
  Object.keys(P.edges).forEach(k=>{if(k.includes('.'))return;const up=itemOf(P.itemType).family==='upright', bk2=k.endsWith('_b'), sd=bk2?k.slice(0,-2):k, v=P.edges[k];delete P.edges[k];
    if(v&&v.type)P.edges['main.'+edgeId(up?(bk2?'back':'front'):(bk2?'bottom':'top'),sd)]=v;});
  Object.keys(CORNER_EDGE).forEach(c=>{const t=typeOf(P.corners[c].type,'corner');if(t&&t.nodes)delete P.edges['main.'+CORNER_EDGE[c]];});
  const p0=buildParts(eff()); ensureFaces(p0);
  if(P.extras&&P.extras.length&&p0[0].kind==='upright') P.extras.forEach(x=>{const t=typeOf(x.type,'extra');if(t)placeExtra(x,t,p0[0]);});
}
/* one piece built and priced: { e, parts, q } (its price lines read DeepCarve's answer under its own ids, contract A2) */
function buildPiece(uid){
  tidyPiece();
  const e=eff(), parts=buildParts(e); let q;
  PRICE_UID=uid||'main'; try{q=priceAll(e,parts);}finally{PRICE_UID='main';}
  return {e,parts,q};
}
/* Move3D step 2 (owner, 2026-12-14): what sb-place.js needs of each built piece (ents: uid, e, parts).
   proud: inches each face of the piece's main part stands out: SBPlace.ROCK_HIGH where its finish looks like rock pitch
   (the top counts its crown's slopes: they carry the top's finish). boxes: the union of its parts round its place (x, z the
   centre, y the bottom), outlines, crowns and wings included. name: the piece bar's names, for 'Touching Base'. */
function rockSides(a){
  const o={}, pt=a&&a.parts&&a.parts[0]; if(!pt) return o;
  ['top','bottom','left','right','front','back'].forEach(f=>{let rock=false;try{rock=lookForKey(a.e,pt.id+'.'+f)==='rock';}catch(err){rock=false;}o[f]=rock?SBP.ROCK_HIGH:0;});
  return o;
}
function partsBox(parts){
  let b=null;
  (parts||[]).forEach(pt=>{
    const d=pt.dims||{}, p=pt.pos||[0,0,0], L=+d.length||0, W=+d.width||0, H=+d.height||0, fr=pt.kind==='upright'&&pt.front;
    const pts=fr?[].concat(...(fr.pieces||[]).map(pc=>pc.p||[]),(fr.crown&&fr.crown.whole)||[]):[];
    let x0=0,x1=L,y0=0,y1=H; if(pts.length){x0=Math.min(...pts.map(q=>q.x));x1=Math.max(...pts.map(q=>q.x));y0=Math.min(...pts.map(q=>q.y));y1=Math.max(...pts.map(q=>q.y));}
    const c={x0:x0-L/2+p[0],x1:x1-L/2+p[0],y0:y0+p[1],y1:y1+p[1],z0:-W/2+p[2],z1:W/2+p[2]};
    if(!b) b=c; else{b.x0=Math.min(b.x0,c.x0);b.x1=Math.max(b.x1,c.x1);b.y0=Math.min(b.y0,c.y0);b.y1=Math.max(b.y1,c.y1);b.z0=Math.min(b.z0,c.z0);b.z1=Math.max(b.z1,c.z1);}
  });
  return b;
}
function placeOpt(ents){
  const pr={}, bx={}; (ents||[]).forEach(a=>{pr[a.uid]=rockSides(a);bx[a.uid]=partsBox(a.parts);});
  return {proud:u=>pr[u]||null,boxes:u=>bx[u]||null,name:u=>{try{return pieceName(u);}catch(err){return u;}}};
}
function doRefresh(panel){
  /* P is always one of the stone's pieces; a piece put in P some other way is a new stone (its own root) */
  if(!ROOT||!allPieces().some(x=>x.piece===P)){ROOT=P;ACTIVE='main';T3.refit=true;}
  else if(pieceOf(ACTIVE)!==P) ACTIVE=(allPieces().find(x=>x.piece===P)||{uid:'main'}).uid;
  if(ROOT.stack&&!ROOT.stack.length){delete ROOT.stack;delete ROOT.place;delete ROOT.nextUid;}
  POINTS=!!P.pt;
  const {e,parts,q}=buildPiece(ACTIVE);
  LAST={e,parts,q}; LAST.marks=marksOf(e,parts);
  /* every piece of the stone, where it sits (sb-place.js): LAST.all, root first then the stack in its order. A single stone
     is one entry at the origin. LAST.qAll: the price lines of every piece. */
  const ents=allPieces().map(x=>{
    if(x.uid===ACTIVE) return {uid:x.uid,role:x.role,e,parts,q};
    try{return Object.assign({uid:x.uid,role:x.role},withPiece(x.piece,()=>buildPiece(x.uid)));}
    catch(err){console.error('shape builder: a piece of the assembly could not be built',err);return null;}
  }).filter(Boolean);
  /* Move3D step 2: rock pitch faces (a piece rests on the rock's highest point, the spot joint fills the gap) and each piece's
     box (no overlaps in Set mode) go to sb-place.js */
  const popt=placeOpt(ents), place=isStack()?SBP.placeAll(ROOT,popt):{main:{x:0,y:0,z:0}};
  LAST.place=place; LAST.popt=popt;
  LAST.all=ents.map(a=>{const o=place[a.uid]||{x:0,y:0,z:0};a.off=[o.x,o.y,o.z];if(o.joints)a.joints=o.joints;return a;});
  LAST.qAll=sumQ(LAST.all);
  if(!parts.some(p=>p.id===PART)) PART=parts[0].id;
  if(SEL&&!parts.some(p=>SEL.startsWith(p.id+'.'))) SEL=null;
  $('#view3d').classList.toggle('gone',VIEW!=='3d'); $('#drawing').classList.toggle('gone',VIEW!=='front'); $('#endview').classList.toggle('gone',VIEW!=='end');
  document.querySelectorAll('#viewSeg button').forEach(b=>b.classList.toggle('on',b.dataset.view===(VIEW==='3d'?'3d':'2d')));
  $('#faceSel').value=FACE; $('#faceWrap').classList.toggle('gone',VIEW==='3d'); $('#hint3d').classList.toggle('gone',VIEW!=='3d'||!T3.ok);
  /* owner, 2026-12-08: Export 3D on the 3D view; the note of designs left off shows only there */
  {const x=$('#exp3d');if(x)x.classList.toggle('gone',VIEW!=='3d'||!T3.ok);if(SBX.artNote)SBX.artNote();}
  mvModeShow();
  /* branch opencascade: Save STEP when the exact solids can be made; the exact 3D note only on the 3D view */
  {const x=$('#expStep'),O=window.OccClient;if(x)x.classList.toggle('gone',VIEW!=='3d'||!T3.ok||!O||!O.enabled()||!(T3.occItems&&T3.occItems.length));
   {const w=$('#stepOnlyWrap');if(w&&x)w.classList.toggle('gone',x.classList.contains('gone'));}
   const n=$('#occNote');if(n)n.classList.toggle('gone',VIEW!=='3d'||!(T3.occNotes&&T3.occNotes.length));}
  {const vh=$('#viewHint'), tip=VIEW==='3d'?(T3.ok?HINT3D:'The 3D view is not available right now. Click 2D to see the drawing.'):!(FACE==='front'||FACE==='right')?'Click a face or an edge to set its finish. Reshape on the Front or Right End.':POINTS?'Drag a point to reshape. Click an edge to add one. Turning this off puts the standard shape back.':'Click an edge, a corner or a size to edit it. Drag the blue squares to reshape.';
   vh.title=tip; vh.textContent=tip;}
  if(PSEL&&!pointSlots(VIEW==='end'?'end':'front').includes(PSEL.slot)) PSEL=null;
  $('#ptSw').checked=POINTS; $('#ptWrap').classList.toggle('gone',ED.open);
  const pn=PSEL&&POINTS?slotNodes(PSEL.slot)[PSEL.i]:null, plast=PSEL&&POINTS?slotNodes(PSEL.slot).length-1:0;
  $('#ptCurve').classList.toggle('gone',!POINTS||ED.open); $('#ptDel').classList.toggle('gone',!POINTS||ED.open);
  $('#ptCurve').disabled=!pn; $('#ptCurve').textContent=pn&&(pn.hi||pn.ho)?'Make Corner':'Make Curve'; $('#ptDel').disabled=!pn||PSEL.i<=0||PSEL.i>=plast;
  if(VIEW==='3d'){/* owner, 2026-12-09: each piece named (Tablet, Base): Export 3D names its mesh so */let nm=null;try{nm=pieceName(ACTIVE);}catch(err){nm=null;}rebuild3D(LAST.all.length>1?LAST.all.map(a=>({e:a.e,parts:a.parts,off:a.off,joints:a.joints||null,pre:a.uid===ACTIVE?'':a.uid,name:(()=>{try{return pieceName(a.uid);}catch(err){return null;}})()})):e,parts,nm);marks3D();libSweep();/* owner, 2026-12-08: the face pages' designs on this 3D view (sb-corel.js) */if(window.SBX&&SBX.art3D)SBX.art3D();} else if(VIEW==='front'){if(FACE==='top'||FACE==='bottom')drawPlan(e,parts);else drawFront(e,parts);} else drawEnd(e,parts);
  stArrow();   /* Move3D step 3: the stretch arrow on the selected face (3D view only) */
  const it=itemOf(e.itemType);
  /* the total beside the navy button (click it for every line, renderPrice) */
  const sm=$('#summary');sm.innerHTML='';{const qa=LAST.qAll||q, w=SBX.priceWord(qa.state,qa.total), many=LAST.all.length>1;
    ap(sm,h('b',{class:w.cls,title:w.tip,text:w.text}),h('span',{text:`${many&&pieceName(ACTIVE)!==it.name?pieceName(ACTIVE)+': ':''}${it.name} ${fmtD(e.dims.length)} × ${fmtD(e.dims.width)} × ${fmtD(e.dims.height)}${many?' · '+LAST.all.length+' pieces':''} · price from DeepCarve`}));}
  marks2D();
  renderTabs();
  renderTab(!panel);
  renderPop();
  renderFacePick();
  if(!$('#pricePop').hidden) renderPrice();
  if(SBX.paintDock) SBX.paintDock();
  clearTimeout(HIST.timer); HIST.timer=setTimeout(snap,350);
  SBX.afterRefresh(); /* the add-on: "Changed" when the stone being edited no longer matches the drawing (sb-corel.js) */
}
document.querySelectorAll('#viewSeg button').forEach(b=>b.addEventListener('click',()=>{/* with no WebGL the 3D view shows its note instead of the model */VIEW=b.dataset.view==='3d'?'3d':((FACE==='right'||FACE==='left')?'end':'front');PSEL=null;refresh();}));
/* owner, 2026-12-10: Shift+click picks another place than the order's 3D folder ("Save somewhere else") */
{const x=$('#exp3d');if(x)x.addEventListener('click',ev=>{if(SBX.export3D)SBX.export3D({elsewhere:!!(ev&&ev.shiftKey)});});}
{const x=$('#expStep');if(x)x.addEventListener('click',ev=>{if(SBX.exportStep)SBX.exportStep({elsewhere:!!(ev&&ev.shiftKey)});});}
$('#faceSel').addEventListener('change',ev=>{FACE=ev.target.value;VIEW=(FACE==='right'||FACE==='left')?'end':'front';PSEL=null;refresh();});
$('#adminSw').addEventListener('change',ev=>{ADMIN=ev.target.checked;if(!ADMIN&&PAGE==='admin')PAGE='builder';refresh(true);});

const HIST={stack:[],idx:-1,timer:null};
/* Move3D: the words under and over the 3D view (shapebuilder.html has the same in #hint3d and the view's label) */
const HINT3D='Click a face to set its finish; drag its arrow to stretch it. Drag to turn, wheel-drag to pan, right-drag to move a piece, scroll to zoom.';
function histButtons(){$('#undoBtn').disabled=HIST.idx<=0;$('#redoBtn').disabled=HIST.idx>=HIST.stack.length-1;}
/* each step: {r: the stone as JSON, a: the piece being worked on}. Round 14 review: only a change to the stone makes a step;
   clicking another piece's chip only notes that piece on the step it is on, so undo goes back to it without an empty step */
function snap(){
  /* Move3D: no step from a pause in the middle of a move; the drop makes the one step (mvDrop) */
  if(ED.open||ED.inplace||MED.open||T3.drag) return;
  const r=JSON.stringify(ROOT||P), cur=HIST.stack[HIST.idx];
  if(cur&&cur.r===r){cur.a=ACTIVE;histButtons();return;}
  HIST.stack=HIST.stack.slice(0,HIST.idx+1); HIST.stack.push({r,a:ACTIVE}); if(HIST.stack.length>100) HIST.stack.shift();
  HIST.idx=HIST.stack.length-1; histButtons();
}
function stepHist(d){
  if(ED.open||MED.open) return; clearTimeout(HIST.timer); snap();
  const i=HIST.idx+d; if(i<0||i>=HIST.stack.length) return;
  HIST.idx=i; {const st=HIST.stack[i];ROOT=JSON.parse(st.r);ACTIVE=st.a||'main';if(!pieceOf(ACTIVE))ACTIVE='main';P=pieceOf(ACTIVE);} SEL=null; PSEL=null; histButtons(); refresh(true);
}
$('#undoBtn').addEventListener('click',()=>stepHist(-1)); $('#redoBtn').addEventListener('click',()=>stepHist(1));
document.addEventListener('keydown',ev=>{
  if(!(ev.ctrlKey||ev.metaKey)||ev.key.toLowerCase()!=='z') return;
  const tg=document.activeElement.tagName; if(tg==='INPUT'||tg==='TEXTAREA'||tg==='SELECT') return;
  ev.preventDefault(); stepHist(ev.shiftKey?1:-1);
});

/* ---------- panel helpers ---------- */
function row(label,...ctl){return h('div',{class:'row'},h('span',{class:'lab',text:label}),h('div',{class:'ctl'},ctl));}
function numI(get,set,o){o=o||{};return h('input',Object.assign({type:'number',step:o.step||0.25,min:o.min==null?0:o.min},o.max!=null?{max:o.max}:{},{value:get(),'aria-label':o.label,placeholder:o.ph,oninput:ev=>{const v=parseFloat(ev.target.value);set(isFinite(v)?v:(o.nullable?null:0));refresh();},onchange:()=>refresh(true)}));}
function dimI(get,set,label){return h('input',{type:'text',class:'dim',title:'Inches (36, 36 1/2) or feet and inches (3-6, 3\' 6")',value:dimStr(get()),'aria-label':label,
  onfocus:ev=>{ev.target._start=get();},   // the size before typing, put back if the typed text is refused
  oninput:ev=>{const v=parseDim(ev.target.value);ev.target.classList.toggle('bad',dimBad(ev.target));if(isFinite(v)&&v>0){set(v);refresh();}},
  onchange:ev=>{const t=ev.target;t.classList.remove('bad');
    if(!isFinite(parseDim(t.value))){if(isFinite(t._start)&&t._start>0)set(t._start);t.value=dimStr(get());if(window.SBHost)SBHost.note(DCLength.GRANITE_MESSAGE,'error');}
    t._start=get();refresh(true);},
  onkeydown:ev=>{if(ev.key!=='ArrowUp'&&ev.key!=='ArrowDown')return;ev.preventDefault();set(get()+(ev.key==='ArrowUp'?2:-2));ev.target.value=dimStr(get());refresh();}});}
function selI(opts,get,set,o){o=o||{};return h('select',{value:get(),'aria-label':o.label,disabled:o.disabled,onchange:ev=>{set(ev.target.value);refresh(true);}},opts.map(x=>h('option',{value:x[0]},x[1])));}
function typeSel(kind,get,set,label,where){
  const cur=get(), types=allTypes(kind).filter(t=>t.id===cur||(fits(t,where)&&forItem(t,P.itemType))), groups=[['Standard',types.filter(t=>t.builtIn)],['Library',types.filter(t=>t.id.startsWith('c:'))],['This Piece',types.filter(t=>t.id.startsWith('job:'))]];
  return h('select',{value:cur,'aria-label':label,onchange:ev=>{set(ev.target.value);refresh(true);}},groups.filter(g=>g[1].length).map(g=>h('optgroup',{label:g[0]},g[1].map(t=>h('option',{value:t.id},t.name)))));
}
function chkI(label,get,set){return h('label',{class:'check'},h('input',{type:'checkbox',checked:get(),onchange:ev=>{set(ev.target.checked);refresh(true);}}),label);}
// Admin only (owner answer 11: for everyone else the shape Save and edit controls are hidden; round 6 review)
const editBtn=(kind,slot)=>ADMIN?h('button',{class:'link',type:'button',disabled:ED.open,onclick:()=>openEditor({kind,slot,typeId:getPath(P,slot)})},'Edit points'):null;
function setDim(k,v){
  v=snapQ(v); const old=P.dims[k]; P.dims[k]=v; const r=v/old; if(!isFinite(r)||r<=0) return;
  if(k==='length'){if(P.stretch.rise==='scale')P.rise*=r;if(P.stretch.corners==='scale')Object.values(P.corners).forEach(c=>{c.w*=r;c.d*=r;c.r*=r;});}
  if(k==='height'&&P.stretch.sides==='scale'){P.leftAmt*=r;P.rightAmt*=r;}
}
/* In steps 1 and 4 a section folds shut under its own heading, which carries a one-line summary of what is inside.
   Step 3 shows one area at a time, chosen from its tabs. Admin shows one area at a time, chosen from a short menu. */
const FOLD={};
const FOLD_CLOSED=['Wings','When the Piece Stretches'];
const FOLD_NEVER=['Item and Size','Faces for Engraving','Each Face'];
function foldSummary(title){
  const e=LAST.e, pt=LAST.parts.find(p=>p.id===PART)||LAST.parts[0], n=(k,one,many)=>k?`${k} ${k===1?one:many}`:'None';
  try{
    if(title==='Shape') return P.outlineMode==='special'?(typeOf(P.outline,'outline')||{}).name||'Special shape':[typeOf(P.top,'top').name,typeOf(P.leftType,'side').name+' sides',(t=>t&&t.nodes?t.name+' corners':'Sharp corners')(typeOf(P.corners.tl.type,'corner'))].join(' · ');
    if(title==='Wings') return LAST.parts[0].front&&LAST.parts[0].front.wings?'On':'Off';
    if(title==='End Profile') return (typeOf(P.profile,'profile')||{}).name+(LAST.parts[0].lift?' · '+typeOf(P.top,'top').name:'');
    if(title==='Granite by Part') return n(Object.keys(P.partGranite||{}).length,'part changed','parts changed');
    if(title==='Face Finishes'){const c={};pt.fdefs.filter(f=>hasTag(pt,f.id)).forEach(f=>{const k=finOf(faceState(e,pt.id+'.'+f.id).finish).name;c[k]=(c[k]||0)+1;});return Object.keys(c).map(k=>c[k]+' '+k.toLowerCase()).join(' · ');}
    if(title==='Edge Finishes') return n(partEdges(pt).filter(x=>edgeGet(e,pt,x.a,x.b)).length,'edge set','edges set');
    if(title==='Corners') return n(['tl','tr','bl','br'].filter(k=>(typeOf(e.corners[k].type,'corner')||{}).nodes).length,'corner shaped','corners shaped');
    if(title==='Extras From the Library') return n((P.extras||[]).length,'extra','extras');
    if(title==='Additions') return n(P.additions.length,'addition','additions');
    if(title==='Model Settings'){const md=modelOfPiece(P);return md?md.t.name+' · '+modelSummary(md.lay):'';}
  }catch(err){}
  return '';
}
function tidyPanel(box,tabId){
  const secs=[...box.children].filter(s=>s.tagName==='SECTION');
  secs.forEach(s=>{
    const h2=s.querySelector(':scope > h2'); if(!h2) return; const title=h2.textContent; if(FOLD_NEVER.includes(title)) return;
    const key=tabId+':'+title, sum=foldSummary(title), holds=['Additions','Extras From the Library'].includes(title)&&sum&&sum!=='None', open=key in FOLD?(FOLD[key]||holds):(!FOLD_CLOSED.includes(title)||holds), det=h('details',{class:'fold'}), body=h('div',{class:'fb'});
    if(open) det.open=true; h2.remove(); while(s.firstChild) body.append(s.firstChild);
    det.append(h('summary',null,h('span',{class:'ft',text:title}),sum?h('span',{class:'fs',text:sum}):null),body); s.append(det); s.classList.add('folded');
    det.addEventListener('toggle',()=>{FOLD[key]=det.open;});
  });
}

/* ---------- Step 1: Shape and size (mockup B). The granite moved to step 2; Save This Piece and Saved Pieces are gone. ---------- */
/* a small drawn tile for every shape of a kind, instead of a drop-down (tops, sides, special shapes, end profiles) */
function tileSVG(t){
  const W=58,H=36;
  try{
    if(t.kind==='top'&&t.nodes){
      const pts=sampleNodes(t.nodes,p=>p), y1=Math.max(1e-6,...pts.map(p=>p.y));
      return `<svg viewBox="0 0 ${W} ${H}" aria-hidden="true"><path d="M4 33L${pts.map(p=>(4+p.x*50).toFixed(1)+' '+(17-(p.y/y1)*13).toFixed(1)).join('L')}L54 33Z"/></svg>`;
    }
    if(t.kind==='side'&&t.nodes){
      const pts=sampleNodes(t.nodes,p=>p), m=Math.max(1,...pts.map(p=>Math.abs(p.x)));
      const L=pts.map(p=>(19-p.x/m*7).toFixed(1)+' '+(33-p.y*29).toFixed(1)), R=pts.slice().reverse().map(p=>(39+p.x/m*7).toFixed(1)+' '+(33-p.y*29).toFixed(1));
      return `<svg viewBox="0 0 ${W} ${H}" aria-hidden="true"><path d="M${L.concat(R).join('L')}Z"/></svg>`;
    }
    return thumb(t,W,H);
  }catch(err){return `<svg viewBox="0 0 ${W} ${H}" aria-hidden="true"><rect x="8" y="6" width="42" height="26"/></svg>`;}
}
function typeTiles(kind,get,set,label,where){
  const cur=get(), types=allTypes(kind).filter(t=>t.id===cur||(fits(t,where)&&forItem(t,P.itemType)));
  return h('div',{class:'tiles',role:'radiogroup','aria-label':label},types.map(t=>{
    const on=t.id===cur, b=h('button',{type:'button',class:'tile'+(on?' on':''),role:'radio','aria-checked':on?'true':'false',title:t.name,onclick:()=>{if(on)return;set(t.id);refresh(true);}});
    b.innerHTML=tileSVG(t);
    ap(b,h('span',{class:'tn',text:t.name.replace(/ Top$/,'')}),t.id.startsWith('c:')?h('span',{class:'tl',text:'Library'}):t.id.startsWith('job:')?h('span',{class:'tl',text:'This piece'}):null);
    return b;}));
}
/* a label line with an "Edit points" link at its right */
const tileHead=(text,kind,slot)=>h('div',{class:'tilehead'},h('span',{class:'lab',text}),editBtn(kind,slot));
function stepShape(box){
  const it=itemOf(P.itemType);
  const s1=h('section',null,h('h2',{text:'Item and Size'}),
    h('div',{class:'two'},
      h('label',{class:'fld'},h('span',{class:'lab',text:'Item Type'}),selI(offered('item',items(),[P.itemType]).filter(i=>!(isStack()||ACTIVE!=='main')||i.family!=='assembly'||i.id===P.itemType).map(i=>[i.id,i.name]),()=>P.itemType,v=>{replaceActive(newPiece(v));SEL=null;PART='main';T3.zoom=1;T3.refit=true;},{label:'Item type'}),h('span',{class:'sub',text:'Choosing a new type starts this piece fresh.'})),
      h('label',{class:'fld'},h('span',{class:'lab',text:'Stone Name'}),h('input',{type:'text',value:P.name,placeholder:it.name,'aria-label':'Stone name',oninput:ev=>{P.name=ev.target.value;},onchange:()=>refresh(true)}),h('span',{class:'sub',text:'The name it gets in CorelDRAW.'}))),
    h('div',{class:'row sizes'},h('span',{class:'lab',text:'Size'}),h('div',{class:'dims3'},
      /* owner, 2026-12-10: a model's size comes from its settings (Model Settings, below): shown, not typed */
      [['length',0],['width',1],['height',2]].map(([k,i])=>h('label',null,h('span',{text:it.labels[i]}),P.model?h('input',{type:'text',class:'dim',readonly:true,value:fmtD(P.dims[k]),'aria-label':it.labels[i],title:'Set by the model settings below'}):dimI(()=>P.dims[k],v=>setDim(k,v),it.labels[i]))),
      h('label',null,h('span',{text:'Shown In'}),selI([['in','Inches'],['ft','Ft - Inch']],()=>P.unit,v=>P.unit=v,{label:'Sizes shown in'})))),
    h('div',{class:'sub',title:'Typed sizes are kept to the nearest 1/4", up to 120". Dragging a size on the drawing and the arrow keys move it in 2" steps.',text:'Type 30 or 2-6. Sizes snap to 1/4" and stop at 120". Arrow keys move 2".'}),
    SBX.sizesRow(it));
  ap(box,s1);
  if(isStack()) ap(box,assemblySection());
  if(it.family==='upright'){
    const s=h('section',null,h('h2',{text:'Shape'}),
      h('div',{class:'shaperow'},
        h('div',{class:'fld'},h('span',{class:'lab',text:'Outline'}),h('div',{class:'seg sm',role:'group','aria-label':'Outline'},[['built','Top, sides and corners'],['special','Special shape']].map(([v,n])=>h('button',{type:'button',class:P.outlineMode===v?'on':'','aria-pressed':P.outlineMode===v?'true':'false',onclick:()=>{if(P.outlineMode===v)return;P.outlineMode=v;refresh(true);}},n)))),
        P.outlineMode==='special'?null:h('label',{class:'swl',title:'The right side and right corners follow the left.'},h('input',{type:'checkbox',class:'switch',role:'switch',checked:P.sym,onchange:ev=>{P.sym=ev.target.checked;refresh(true);}}),'Symmetric')));
    if(P.outlineMode==='special'){
      ap(s,tileHead('Shape','outline','outline'),typeTiles('outline',()=>P.outline,v=>P.outline=v,'Special shape'),
        h('div',{class:'sub',text:'The whole outline stretches with length and height. The bottom is always flat at the joint.'}));
    } else {
      const tT=typeOf(P.top,'top'), flat=!sampleNodes(tT.nodes,p=>p).some(p=>Math.abs(p.y)>1e-6);
      ap(s,tileHead('Top','top','top'),typeTiles('top',()=>P.top,pickTop,'Top profile'),
        flat?h('div',{class:'sub',text:'Flat tops have no rise.'}):row('Rise',numI(()=>P.rise,v=>P.rise=v,{label:'Top rise'})),
        (isSym(tT.nodes,'top')||tT.flip===false)?null:chkI('Flip the top left to right',()=>P.flip,v=>P.flip=v),
        tileHead(P.sym?'Sides':'Left Side','side','leftType'),typeTiles('side',()=>P.leftType,v=>{P.leftType=v;const d=typeOf(v,'side').def;if(d&&d.amt)P.leftAmt=d.amt;},P.sym?'Sides':'Left side','left'),
        typeOf(P.leftType,'side').noAmount?null:row('Amount',numI(()=>P.leftAmt,v=>P.leftAmt=v,{label:(P.sym?'Side':'Left side')+' amount'})),
        P.sym?null:[tileHead('Right Side','side','rightType'),typeTiles('side',()=>P.rightType,v=>{P.rightType=v;const d=typeOf(v,'side').def;if(d&&d.amt)P.rightAmt=d.amt;},'Right side','right'),
          typeOf(P.rightType,'side').noAmount?null:row('Amount',numI(()=>P.rightAmt,v=>P.rightAmt=v,{label:'Right side amount'}))],
        borderRows(),
        h('h3',{text:'Corners'}));
      (P.sym?[['tl','Top'],['bl','Bottom']]:[['tl','Top Left'],['tr','Top Right'],['bl','Bottom Left'],['br','Bottom Right']]).forEach(([k,n])=>ap(s,cornerRows(k,n)));
      ap(s,h('div',{class:'sub',text:'Width runs along the top or bottom, depth runs along the side. Corners are billed as finishing; they also show in step 3, Finishing.'}));
    }
    ap(box,s);
    if(P.outlineMode!=='special'){
      if(!P.wings||!P.wings.L) P.wings=newWings();
      const w=P.wings, both=(w.sides||'both')==='both', split=both&&w.match===false;
      const wf=(g,lab)=>[lab?h('h3',{text:lab}):null,row('Wing Width',numI(()=>g.width,v=>g.width=v,{min:1})),row('Outer Height',numI(()=>g.height,v=>g.height=v,{min:1})),
        row('Wing Top',typeSel('top',()=>g.top,v=>{g.top=v;if(!(g.rise>0)&&v!=='top:flat')g.rise=3;},'Wing top shape')),row('Rise to Tablet',numI(()=>g.rise,v=>g.rise=v)),row('Recess',numI(()=>g.recess,v=>g.recess=v))];
      ap(box,h('section',null,h('h2',{text:'Wings'}),
        h('label',{class:'sym'},h('span',null,h('strong',{text:'Recessed Wings'}),h('small',{text:'A lower shape on a side, merged into the tablet and set back from its face.'})),h('input',{type:'checkbox',class:'switch',role:'switch',checked:w.on,onchange:ev=>{w.on=ev.target.checked;refresh(true);}})),
        w.on?[row('Wings On',selI([['both','Both sides'],['left','Left side only'],['right','Right side only']],()=>w.sides||'both',v=>w.sides=v)),
          row('Recessed On',selI([['front','The front'],['back','The back'],['both','Front and back']],()=>w.faces||'front',v=>w.faces=v)),
          both?chkI('Both wings match',()=>w.match!==false,v=>{w.match=v;if(!v)w.R=clone(w.L);}):null,
          split?[wf(w.L,'Left Wing'),wf(w.R,'Right Wing')]:wf(w.L),
          h('div',{class:'sub',text:'The length above is the overall length, wings included. Click a wing on the drawing to set its finish.'})]:null));
    }
    if(P.outlineMode!=='special') ap(box,h('section',null,h('h2',{text:'When the Piece Stretches'}),
      row('Top Rise',selI([['fixed','Stays the same'],['scale','Scales with length']],()=>P.stretch.rise,v=>P.stretch.rise=v)),
      row('Corners',selI([['fixed','Stay the same'],['scale','Scale with length']],()=>P.stretch.corners,v=>P.stretch.corners=v)),
      row('Side Taper',selI([['fixed','Stays the same'],['scale','Scales with height']],()=>P.stretch.sides,v=>P.stretch.sides=v)),
      h('div',{class:'sub',text:'These rules are saved with the piece, so it keeps behaving this way on the canvas.'})));
  } else if(it.family==='profile'){
    const t=typeOf(P.profile,'profile');
    const s=h('section',null,h('h2',{text:'End Profile'}),
      it.fixedProfile?h('div',{class:'sub',text:'This item type is always rectangular.'}):[tileHead('Profile','profile','profile'),typeTiles('profile',()=>P.profile,v=>P.profile=v,'End profile')],
      (t.gen==='slant'||t.gen==='bevel')?slantTopRows(t.gen):null,
      (t.params||[]).length?[t.paramsTitle?h('h3',{text:t.paramsTitle}):null,t.params.map(p=>row(p.name,numI(()=>+P.prof[p.id]||0,v=>P.prof[p.id]=v))),t.paramsNote?h('div',{class:'sub',text:t.paramsNote}):null]:null,
      (!t.gen)?h('div',{class:'sub',text:'A drawn profile stretches with width and height.'}):null);
    ap(box,s);
  } else ap(box,modelSection());
}
/* owner, 2026-12-10 (the model builder): the settings of a piece made from a model, in place of the old Columbarium Parts.
   One row per setting: a number held to its smallest and largest, or a list for a choice. Each change rebuilds the model
   at once and is one undo step like any other change. Settings that do not matter as the others are set are not shown
   (the Cap Rise of a flat cap). */
/* owner, 2026-12-10 (review): the shapes a model's parts name (a top, an end profile, an edge) that are not on this PC (deleted,
   or saved on another PC): the part is built without it (a flat top), so the form and the Model Settings say so */
function modelShapeProblems(m){
  const out=[], seen=new Set(), words=v=>{if(typeof v==='string')return [v];if(v&&typeof v==='object'&&!Array.isArray(v)&&Object.prototype.hasOwnProperty.call(v,'pick')){const of=v.of&&typeof v.of==='object'?v.of:{};return [].concat(...Object.keys(of).map(k=>words(of[k])),words(v.else));}return [];};
  const known=(id,kind)=>{const t=typeOf(id,kind);return !!t&&t.id===id&&t.kind===kind;};
  ((m&&Array.isArray(m.parts))?m.parts:[]).forEach((t,i)=>{
    if(!t||typeof t!=='object') return;
    const where=`Part "${t.name||t.id||i+1}"`, sh=t.shape&&typeof t.shape==='object'?t.shape:{}, say=(id,what,then)=>{const k=where+id;if(seen.has(k))return;seen.add(k);out.push({where,text:`Its ${what} "${id}" is not in the library on this PC, so it is built ${then}.`});};
    words(sh.top).filter(Boolean).forEach(id=>{if(!known(id,'top'))say(id,'top shape','with a flat top');});
    words(sh.profile).filter(Boolean).forEach(id=>{if(!known(id,'profile'))say(id,'end profile','square');});
    Object.keys(t.edges&&typeof t.edges==='object'?t.edges:{}).forEach(k=>{const x=t.edges[k];words(x&&x.type).filter(Boolean).forEach(id=>{if(!known(id,'edge'))say(id,'edge','without it');});});
  });
  return out;
}
/* every mistake of a model: its rules (sb-place.js modelCheck) and the shapes it names */
const modelProblems=m=>SBP.modelCheck(m).concat(modelShapeProblems(m));
/* owner, 2026-12-10 (review): why the stone cannot go to CorelDRAW, a quote or a 3D file now ('' when it can): an editor is
   open (the stone on screen is its draft), or a piece made from a model has no model on this PC or builds no parts */
function modelRefusal(){
  if(ED.open) return 'Finish the point editor first: Save or Cancel.';
  if(MED.open) return 'Finish the Model Builder first: Use on This Piece, Save as New Type or Cancel.';
  let why='';
  (ROOT?allPieces():[]).forEach(x=>{const e=x.piece;if(why||!e||!e.model||!e.model.type)return;const md=modelOfPiece(e);
    if(!md) why='The model this piece was made from is not in the library on this PC.';
    else if(!md.lay.parts.length) why=`${md.t.name} builds no parts at these settings. Change its Model Settings in step 1.`;});
  return why;
}
const modelSummary=lay=>lay.counts.map(c=>c.n+' '+(c.n===1?c.one:c.name)).concat([lay.parts.length+(lay.parts.length===1?' part':' parts')]).join(', ');
function modelSection(){
  const md=modelOfPiece(P);
  if(!md) return h('section',null,h('h2',{text:'Model Settings'}),h('div',{class:'sub warn',role:'status',text:'The model this piece was made from is not in the library on this PC. The piece keeps its settings; it cannot be placed in CorelDRAW or quoted until the model is back.'}));
  const t=md.t, lay=md.lay; if(!P.model.params) P.model.params={};
  const pr=P.model.params, models=allTypes('model').filter(x=>x.id===t.id||forItem(x,P.itemType));
  const numBox=p=>h('input',{type:'number',min:p.min,max:p.max,step:p.step||0.25,value:lay.params[p.id],'aria-label':p.name,
    oninput:ev=>{const v=parseFloat(ev.target.value);if(isFinite(v)){pr[p.id]=SBP.paramValue(p,v);refresh();}},
    onchange:ev=>{const v=parseFloat(ev.target.value);pr[p.id]=SBP.paramValue(p,isFinite(v)?v:p.def);ev.target.value=pr[p.id];refresh(true);}});
  const rows=(t.params||[]).filter(p=>p&&lay.params[p.id]!=null&&lay.shown[p.id]!==false).map(p=>{
    const ch=SBP.choicesOf(p), lim=ch.length?'':(p.min!=null&&p.max!=null?`${p.min} to ${p.max}${p.unit==='in'?'"':''}`:'');
    return [row(p.name,ch.length?selI(ch.map(c=>[c.id,c.name]),()=>lay.params[p.id],v=>{pr[p.id]=v;},{label:p.name}):numBox(p),lim?h('span',{class:'sub',text:lim}):null),
      p.note?h('div',{class:'sub',text:p.note}):null];
  });
  return h('section',null,h('h2',{text:'Model Settings'}),
    models.length>1&&!MED.open?row('Model',selI(models.map(x=>[x.id,x.name]),()=>t.id,v=>{P.model={type:v,params:{}};},{label:'Model'})):null,
    h('div',{class:'sub',style:'margin:0 0 6px',text:`${t.name}: ${modelSummary(lay)}.`}),
    rows,
    lay.full?h('div',{class:'sub',text:`Only the first ${SBP.MAX_PARTS} parts are built. Use fewer niches.`}):null,
    /* owner, 2026-12-10: a model of the shop's with a mistake in it says what (sb-place.js modelCheck) */
    (probs=>!MED.open&&probs.length?h('div',{class:'sub warn',role:'status',text:'This model has a mistake: '+probs[0].where+': '+probs[0].text}):null)((lay.problems||[]).concat(modelShapeProblems(t))),
    /* owner, 2026-12-10 (review): what is wrong at these settings only (a part left out, no parts at all) */
    (lay.notes||[]).length?h('div',{class:'sub warn',role:'status',text:lay.notes.map(x=>x.where+': '+x.text).join(' ')}):null,
    /* owner, 2026-12-10 (review): the model of this piece opens in the Model Builder again (a model made for this stone only
       too): a standard model as a copy, the shop's for Update */
    !MED.open?h('div',{class:'macts',style:'margin:6px 0'},h('button',{type:'button',disabled:ED.open,title:t.builtIn?'Opens a copy of this standard model in the Model Builder.':'Opens this model in the Model Builder.',onclick:()=>openModelEditor({typeId:t.id,asCopy:!!t.builtIn,back:PAGE})},t.builtIn?'Copy and Edit Model':'Edit Model')):null,
    h('div',{class:'sub',text:'Each part is a real stone part: priced like the piece it is, with its own faces and finishes, and its own granite in step 2.'+(t.primary&&t.primary.length?' The faces to engrave are checked in step 4.':'')}));
}

/* ---------- Model Builder (owner, 2026-12-10: "Any designer (not only Admin) may build new shapes and models, same as the other
   shape edit functions") ----------
   Opened from the Library's Models tab (New model, Copy and edit, Edit). It is a form, not code: the settings (name, default,
   smallest, largest or a list of choices), worked-out values and parts (item, top shape, sizes and offsets as numbers or
   sums of setting names, the part it is set against with face and alignment, repeats across and up with gaps, built when).
   While it is open the stone being built steps aside and a piece made from the model being drawn (type '__model', MED.draft)
   shows in its place in 2D and 3D, rebuilt as each box is typed in; the Model Settings above the form try other values.
   sb-place.js modelCheck says in plain words what is wrong (a sum it cannot read, a name that is nothing, an anchor loop).
   Its buttons are the point editor's: Use on This Piece (a model of this stone only, saved with it), Save as New Type (the
   shop library, every PC), Update (a new version of a shop model opened with Edit), Cancel. */
const MODEL_FACES=[['top','Top'],['bottom','Bottom'],['front','Front'],['back','Back'],['left','Left end'],['right','Right end'],['inside','Inside, on its floor']];
const asmItems=()=>items().filter(i=>i.family==='assembly');
const partItems=()=>items().filter(i=>i.family!=='assembly');
/* the item type a model goes with: its own (Applicable To), else the piece's when that is a model piece, else Bench */
function modelItem(t){
  const asm=asmItems(), ok=id=>asm.some(i=>i.id===id);
  return ((t&&t.items)||[]).find(ok)||(P&&ok(P.itemType)?P.itemType:(ok('bench')?'bench':(asm[0]||{id:'columbarium'}).id));
}
/* a rule as typed: blank, a number, or a sum ("seatL-2*inset") */
const toRule=s=>{const t=String(s==null?'':s).trim();return t===''?'':(/^-?(\d+\.?\d*|\.\d+)$/.test(t)?+t:t);};
const ruleText=v=>v==null?'':typeof v==='number'?String(v):typeof v==='string'?v:null;
/* one rule box. A rule a built-in model writes as data (a pick by a choice) is shown as such, with a way to type a sum in
   its place (now: its value at the settings tried on the stone) */
function ruleI(get,set,label,o){
  o=o||{}; const txt=ruleText(get());
  if(txt===null) return h('span',{class:'mrule fixed'},h('span',{class:'sub',text:'Set by a rule of the model it came from'}),' ',
    h('button',{type:'button',class:'link',onclick:()=>{set(o.now!=null&&isFinite(o.now)?+(+o.now).toFixed(4):0);refresh(true);}},'Type a sum instead'));
  return h('input',{type:'text',class:'mrule',value:txt,placeholder:o.ph||'','aria-label':label,spellcheck:'false',
    oninput:ev=>{set(toRule(ev.target.value));refresh();},onchange:()=>refresh(true)});
}
const mfld=(label,ctl,wide)=>h('label',{class:'fld'+(wide?' wide':'')},h('span',{class:'lab',text:label}),ctl);
/* "single = Single door = 1, double = Double doors = 2" <-> [['single','Single door',1], ...] */
const choiceText=p=>SBP.choicesOf(p).map((c,i)=>{const raw=p.choices[i], hasV=Array.isArray(raw)?raw[2]!=null:!!raw&&raw.value!=null;return c.id+' = '+c.name+(hasV?' = '+c.value:'');}).join(', ');
const parseChoices=s=>String(s).split(',').map(x=>x.split('=').map(y=>y.trim())).filter(a=>a[0]).slice(0,40)
  .map(a=>a.length>2&&a[2]!==''&&isFinite(+a[2])?[a[0],a[1]||a[0],+a[2]]:[a[0],a[1]||a[0]]);
/* a small front view of a model at its default settings, for its Library card */
function modelThumb(t,w,hh){
  let lay=null; try{lay=SBP.modelLayout(t,{});}catch(err){lay=null;}
  if(!lay||!lay.parts.length) return `<svg viewBox="0 0 ${w} ${hh}" width="${w}" height="${hh}" aria-hidden="true"><rect x="${w/2-20}" y="${hh/2-12}" width="40" height="24" fill="var(--mb-100)" stroke="var(--pen)" stroke-width="2"/></svg>`;
  const s=lay.size, pad=8, sc=Math.min((w-2*pad)/Math.max(1,s.length),(hh-2*pad)/Math.max(1,s.height)), ox=w/2, oy=hh/2+s.height*sc/2;
  const rs=lay.parts.slice().sort((a,b)=>(a.pos[2]+a.dims.width/2)-(b.pos[2]+b.dims.width/2)).map(p=>`<rect x="${(ox+(p.pos[0]-p.dims.length/2)*sc).toFixed(1)}" y="${(oy-(p.pos[1]+p.dims.height)*sc).toFixed(1)}" width="${Math.max(0.5,p.dims.length*sc).toFixed(1)}" height="${Math.max(0.5,p.dims.height*sc).toFixed(1)}"/>`);
  return `<svg viewBox="0 0 ${w} ${hh}" width="${w}" height="${hh}" aria-hidden="true"><g fill="var(--mb-100)" stroke="var(--pen)" stroke-width="1.2" stroke-linejoin="round">${rs.join('')}</g></svg>`;
}
/* the Library's Models tab: the built-in models and the shop's, each a card with Use, Copy and edit and (a shop model) Edit */
function modelLibrary(box,manage){
  const u=usedIds(), all=stdTypes().filter(t=>t.kind==='model'&&(manage||visible('shape',t,u))).concat(latestCustom().filter(t=>t.kind==='model'));
  const q=LIB.q.trim().toLowerCase(), list=all.filter(t=>!q||(t.name+' '+(t.tags||[]).join(' ')).toLowerCase().includes(q));
  const s=h('section',null,
    h('div',{class:'tools'},
      h('input',{type:'text',class:'search',value:LIB.q,placeholder:'Search by name or tag','aria-label':'Search models',oninput:ev=>{LIB.q=ev.target.value;},onchange:()=>refresh(true)}),
      h('span',{class:'grow'}),
      h('button',{type:'button',class:'primary',disabled:MED.open||ED.open,onclick:()=>openModelEditor({back:PAGE})},'New model')),
    h('div',{class:'sub',style:'margin:0 0 10px',text:'A model is a stone made of several parts (a columbarium, a bench) from a few settings. Each part is priced like the piece it is. Copy and edit makes your own from any model.'}),
    LIB.msg?h('div',{class:'sub',style:'margin:0 0 10px;color:var(--heading)',text:LIB.msg}):null);
  const grid=h('div',{class:'lgrid'});
  list.forEach(t=>{
    const th=h('div',{class:'lthumb'}); th.innerHTML=modelThumb(t,150,84);
    let lay=null; try{lay=SBP.modelLayout(t,{});}catch(err){lay=null;}
    const older=t.builtIn?0:customTypes().filter(x=>x.lineage===t.lineage&&x.id!==t.id).length, hid=t.builtIn&&hiddenOf('shape',t);
    const forTxt=(t.items&&t.items.length?items().filter(i=>t.items.includes(i.id)).map(i=>i.name).join(', '):'')||'Any model piece';
    ap(grid,h('div',{class:'lcard'},th,
      h('strong',{text:t.name}),
      h('small',{text:'Model · '+setOf(t)+' · for: '+forTxt}),
      h('small',{text:lay?modelSummary(lay)+' as it starts':'Cannot be built'}),
      h('div',{class:'ltags'},t.builtIn?h('span',{class:'pill inc',text:'Standard'}):h('span',{class:'pill inc',text:'v'+t.ver+(older?` · ${older} older`:'')}),hid?stat('Hidden','','Not offered in the Library or the builder'):null,(t.tags||[]).map(g=>h('span',{class:'pill inc',text:g}))),
      h('div',{class:'lacts'},
        h('button',{class:'link',type:'button',onclick:()=>applyShape(t)},'Use'),
        h('button',{class:'link',type:'button',disabled:MED.open||ED.open,onclick:()=>openModelEditor({typeId:t.id,asCopy:true,back:PAGE})},'Copy and edit'),
        t.builtIn?null:h('button',{class:'link',type:'button',disabled:MED.open||ED.open,onclick:()=>openModelEditor({typeId:t.id,back:PAGE})},'Edit'),
        manage&&t.builtIn?h('button',{class:'link',type:'button',onclick:()=>setHidden('shape',t.id,!hid,t.hidden)},hid?'Show':'Hide'):null,
        manage&&!t.builtIn?h('button',{class:'link',type:'button',onclick:async()=>{if(!await askYes(older?`Delete version ${t.ver} of “${t.name}”? The version before it is offered again in its place. Pieces already saved with it keep their model.`:`Delete “${t.name}”? It is removed for every PC. Pieces already saved with it keep their model.`))return;try{await storeDel('types',t.id.slice(2));}catch(err){sayErr(err,'This model could not be deleted.');}refresh(true);}},'Delete'):null)));
  });
  ap(s,list.length?grid:h('div',{class:'sub',text:'No models match.'}));
  ap(box,s);
}
/* Use on a model (Library): the piece being built becomes a piece made from that model, at its standard settings. A model
   is a stone of its own: on a stone of several pieces it takes the whole stone (Undo brings it back). */
function useModel(t){
  if(MED.open||ED.open){LIB.msg='Finish the editor that is open first (Use on This Piece, Save or Cancel).';refresh(true);return;}
  const np=newPiece(modelItem(t)); np.granite=P.granite; np.unit=P.unit; np.model={type:t.id,params:{}};
  if(isStack()){ROOT=np;P=np;ACTIVE='main';} else replaceActive(np);
  PART='main'; SEL=null; PAGE='builder'; openWin('shape');
  LIB.msg=`${t.name} is now the piece.`; SBHost.note(`${t.name} is now the piece. Its settings are under Model Settings in step 1.`);
  refresh(true);
}
/* a new model starts as one slab with a length setting */
const BLANK_MODEL=()=>({params:[{id:'L',name:'Length',def:48,min:12,max:120,step:0.25,unit:'in'}],vars:[],
  parts:[{id:'slab',name:'Slab',item:'base',role:'slab',dims:{length:'L',width:16,height:4},anchor:{to:'ground'}}],counts:[],primary:['slab.top']});
function openModelEditor(o){
  o=o||{}; if(MED.open||ED.open) return;
  const t=o.typeId?typeOf(o.typeId,'model'):null; if(o.typeId&&(!t||t.kind!=='model'||t.id!==o.typeId)) return;
  /* owner, 2026-12-10 (review): a model made for this stone only (Use on This Piece, a job type) opens again under its own name */
  const mine=!o.asCopy&&t&&String(t.id).startsWith('c:')?t:null, item=modelItem(t), own=!o.asCopy&&t&&String(t.id).startsWith('job:');
  MED.draft=Object.assign({id:'__model',kind:'model',custom:true,name:mine||own?t.name:(t?t.name+' Copy':''),set:t&&!t.builtIn?t.set||'':'',tags:t&&t.tags?t.tags.slice():[],items:[item]},clone((t&&modelData(t))||BLANK_MODEL()));
  if(!MED.draft.parts.length) Object.assign(MED.draft,BLANK_MODEL());
  MED.typeId=mine?mine.id:null; MED.srcId=t?t.id:null; MED.back=o.back||PAGE; MED.msg=''; MED.openPart={};
  MED.keep={root:ROOT,P,ACTIVE,PART};
  const np=newPiece(item); np.granite=P.granite; np.unit=P.unit; np.model={type:'__model',params:P&&P.model&&P.model.type===o.typeId?clone(P.model.params||{}):{}};
  ROOT=np; P=np; ACTIVE='main'; PART='main'; SEL=null; PSEL=null;
  MED.open=true; PAGE='builder'; refresh(true); settleStage();
}
/* close the Model Builder: the stone that stepped aside comes back (stone: false), or the model piece stays (true) */
function closeModelEditor(stay){
  const k=MED.keep;
  if(!stay&&k){ROOT=k.root;P=k.P;ACTIVE=k.ACTIVE;PART=k.PART;}
  MED.open=false; MED.draft=null; MED.keep=null; MED.msg=''; SEL=null; PSEL=null;
  PAGE=MED.back==='library'||MED.back==='admin'?MED.back:'builder';
  if(PAGE==='library') LIBTAB='model';
  refresh(true); settleStage();
}
/* the model as it is saved: its name and the settings, values, parts, counts and faces checked to engrave */
function draftModel(name){
  const d=MED.draft; return Object.assign({kind:'model',name,set:d.set||'',tags:d.tags||[],items:d.items||[]},modelData(d));
}
/* blocked while the form says something is wrong (the message is at the top of the form) */
function draftOk(){
  const d=MED.draft, name=String(d.name||'').trim();
  if(!name){MED.msg='Give the model a name first.';refresh(true);return null;}
  if(modelProblems(d).length){MED.msg='Put right what is listed above first.';refresh(true);return null;}
  /* owner, 2026-12-10 (review): a model that builds nothing as it starts is not used or saved */
  if(!SBP.modelLayout(d,{}).parts.length){MED.msg='At its default settings the model builds no parts. Give each part a size above 0 at the defaults.';refresh(true);return null;}
  return name;
}
function useModelHere(){
  const name=draftOk(); if(!name) return;
  const id='job:model'+Date.now().toString(36)+(++jobCount), params=clone((P.model&&P.model.params)||{}), item=P.itemType, granite=P.granite;
  jobTypes[id]=Object.assign(decodeModel(Object.assign({id:'x'},draftModel(name))),{id});
  const k=MED.keep; MED.back='builder'; closeModelEditor(false);
  if(k&&k.P&&k.P.model&&!isStack()){P.model={type:id,params};P.itemType=item;}
  else{const np=newPiece(item);np.granite=granite;np.unit=P.unit;np.model={type:id,params};if(isStack()){ROOT=np;P=np;ACTIVE='main';}else replaceActive(np);}
  SBHost.note(`“${name}” is on this piece. It is saved with the stone; Save as New Type puts it in the library for every PC.`);
  openWin('shape'); refresh(true);
}
async function saveModel(asNew){
  if(SBHost.inHost&&!SBHost.admin){MED.msg='Saving to the shop library needs a DeepCarve admin. Use on This Piece keeps the model with this stone.';refresh(true);return;}
  const name=draftOk(); if(!name) return;
  const base=!asNew&&MED.typeId?customTypes().find(x=>x.id===MED.typeId):null;
  const t=Object.assign(draftModel(name),{status:'approved',ver:base?(base.ver||1)+1:1,lineage:base?(base.lineage||''):''});
  try{await storeSet('types',null,encodeType(t));}catch(err){sayErr(err,'The model could not be saved.');return;}
  LIB.msg=`“${name}” was saved${base?' as version '+t.ver:''} in the library for every PC. Choose Use to build a stone from it.`;
  if(MED.back==='builder') MED.back='library';
  closeModelEditor(false);
}
/* a part copied once across and once up is not a repeat (its id stays without a number) */
function tidyRep(t){const r=t.repeat;if(r&&[r.nx,r.ny].every(v=>v==null||v===1||v==='1')&&!(+r.gapX)&&!(+r.gapY))delete t.repeat;}
/* a new id for a part or a setting: the id with _2, _3 ... */
function freeId(base,taken){let id=String(base||'part').replace(/[^A-Za-z0-9_]/g,'')||'part';if(!/^[A-Za-z]/.test(id))id='p'+id;if(!taken.includes(id))return id;let n=2;while(taken.includes(id+'_'+n))n++;return id+'_'+n;}
function modelEditor(box){
  const d=MED.draft; if(!d){ap(box,h('div',{class:'sub',text:'No model is open.'}));return;}
  const md=modelOfPiece(P), lay=md?md.lay:SBP.modelLayout(d,{}), probs=modelProblems(d).concat(lay.notes||[]), now=lay.vars||{};
  /* owner, 2026-12-10 (review): the shop library is saved by a DeepCarve admin only (SbStore.RequireAdmin, the add-on's rule);
     anyone else builds a model and uses it on the stone */
  const shopOk=!SBHost.inHost||!!SBHost.admin, noShop='Saving to the shop library needs a DeepCarve admin. Use on This Piece keeps the model with this stone.';
  const pids=()=>(d.params||[]).map(p=>p.id), tids=()=>(d.parts||[]).map(p=>p.id);
  /* a new default is tried on the stone at once */
  const tryIt=(id,v)=>{if(P.model&&P.model.params&&id)P.model.params[id]=v;};
  /* the head: name, item type, what it builds, what is wrong, and the buttons */
  ap(box,h('section',null,h('h2',{text:'Model'}),
    h('div',{class:'two'},
      mfld('Name',h('input',{type:'text',value:d.name||'',placeholder:'Name the model','aria-label':'Model name',oninput:ev=>{d.name=ev.target.value;if(MED.msg&&d.name.trim())MED.msg='';},onchange:()=>refresh(true)})),
      mfld('Item Type',selI(asmItems().map(i=>[i.id,i.name]),()=>(d.items&&d.items[0])||P.itemType,v=>{d.items=[v];P.itemType=v;},{label:'Item type'}))),
    h('div',{class:'sub',text:`Builds ${modelSummary(lay)}, ${fmtD(lay.size.length)} × ${fmtD(lay.size.width)} × ${fmtD(lay.size.height)} at the settings tried below.`}),
    probs.length?h('div',{class:'mprobs',role:'status'},h('b',{text:probs.length===1?'One thing to put right:':probs.length+' things to put right:'}),h('ul',null,probs.map(x=>h('li',{text:x.where+': '+x.text})))):h('div',{class:'sub',text:'No problems found.'}),
    MED.msg?h('div',{class:'sub warn',role:'status',text:MED.msg}):null,
    h('div',{class:'macts'},
      h('button',{type:'button',class:'primary',onclick:useModelHere},'Use on This Piece'),
      h('button',{type:'button',disabled:!shopOk,title:shopOk?'Saves the model in the shop library for every PC.':noShop,onclick:()=>saveModel(true)},'Save as New Type'),
      MED.typeId?h('button',{type:'button',disabled:!shopOk,title:shopOk?'Saves the change as a new version of this model. Stones already built keep the version they have.':noShop,onclick:()=>saveModel(false)},'Update'):null,
      h('button',{type:'button',class:'link',onclick:()=>closeModelEditor(false)},'Cancel')),
    shopOk?null:h('div',{class:'sub',text:noShop})));
  /* the settings tried on the stone: the same Model Settings a designer sees in step 1 */
  ap(box,modelSection());
  /* the settings: each one a name to use in sums, a label, and a default with its smallest and largest, or a list of choices */
  const ps=h('section',null,h('h2',{text:'Settings'}),h('div',{class:'sub',text:'The values a designer sets. Use a setting’s name in the sums of the parts (seatL, nx*nw). A list setting counts as its choice’s number in a sum (after a second =), else as 0, 1, 2 ... in its order.'}));
  (d.params||[]).forEach((p,i)=>{
    const list=Array.isArray(p.choices);
    ap(ps,h('div',{class:'mcard'},
      h('div',{class:'two'},
        mfld('Name in Sums',h('input',{type:'text',value:p.id||'','aria-label':'Setting name in sums',spellcheck:'false',oninput:ev=>{p.id=ev.target.value.trim();refresh();},onchange:()=>refresh(true)})),
        mfld('Label',h('input',{type:'text',value:p.name||'','aria-label':'Setting label',oninput:ev=>{p.name=ev.target.value;},onchange:()=>refresh(true)}))),
      h('div',{class:'two'},
        mfld('Kind',selI([['num','A number'],['list','A list of choices']],()=>list?'list':'num',v=>{if(v==='list'&&!list){p.choices=[['a','A'],['b','B']];p.def='a';delete p.min;delete p.max;delete p.step;delete p.unit;}else if(v==='num'&&list){delete p.choices;p.def=1;p.min=0;p.max=120;p.step=0.25;}},{label:'Setting kind'})),
        list?mfld('Default',selI(SBP.choicesOf(p).map(c=>[c.id,c.name]),()=>SBP.paramValue(p,p.def),v=>{p.def=v;tryIt(p.id,v);},{label:'Default choice'}))
          :mfld('Default',h('input',{type:'number',step:'any',value:p.def,'aria-label':'Default',oninput:ev=>{p.def=parseFloat(ev.target.value);if(isFinite(p.def))tryIt(p.id,p.def);refresh();},onchange:()=>refresh(true)}))),
      list?mfld('Choices (name = label, ...)',h('input',{type:'text',value:choiceText(p),'aria-label':'Choices',spellcheck:'false',onchange:ev=>{p.choices=parseChoices(ev.target.value);refresh(true);}}),true)
        :h('div',{class:'two'},
          mfld('Smallest',h('input',{type:'number',step:'any',value:p.min==null?'':p.min,'aria-label':'Smallest',onchange:ev=>{const v=parseFloat(ev.target.value);if(isFinite(v))p.min=v;else delete p.min;refresh(true);}})),
          mfld('Largest',h('input',{type:'number',step:'any',value:p.max==null?'':p.max,'aria-label':'Largest',onchange:ev=>{const v=parseFloat(ev.target.value);if(isFinite(v))p.max=v;else delete p.max;refresh(true);}}))),
      h('div',{class:'lacts'},h('button',{type:'button',class:'link',onclick:()=>{d.params.splice(i,1);refresh(true);}},'Remove'))));
  });
  ap(ps,h('button',{type:'button',onclick:()=>{if(d.params.length>=60)return;d.params.push({id:freeId('size',pids()),name:'New Setting',def:12,min:1,max:120,step:0.25,unit:'in'});refresh(true);}},'Add a setting'));
  ap(box,ps);
  /* worked-out values: a name and a sum over the settings (and the values above it), used in the parts' sums */
  const vs=h('section',null,h('h2',{text:'Worked-out Values'}),h('div',{class:'sub',text:'A name for a sum used more than once (IW = nx*nw+(nx-1)*wall). Each may use the settings and the values above it.'}));
  (d.vars||[]).forEach((v,i)=>ap(vs,h('div',{class:'mcard row3'},
    mfld('Name',h('input',{type:'text',value:v.id||'','aria-label':'Value name',spellcheck:'false',oninput:ev=>{v.id=ev.target.value.trim();refresh();},onchange:()=>refresh(true)})),
    mfld('Sum',ruleI(()=>v.rule,x=>{v.rule=x;},'Value sum',{now:now[v.id]}),true),
    h('span',{class:'sub',text:'= '+(+(+now[v.id]||0).toFixed(4))}),
    h('button',{type:'button',class:'link',onclick:()=>{d.vars.splice(i,1);refresh(true);}},'Remove'))));
  ap(vs,h('button',{type:'button',onclick:()=>{if(d.vars.length>=60)return;d.vars.push({id:freeId('v',pids().concat((d.vars||[]).map(x=>x.id))),rule:0});refresh(true);}},'Add a value'));
  ap(box,vs);
  /* the parts */
  const pt=h('section',null,h('h2',{text:'Parts'}),h('div',{class:'sub',text:'Each part is a real stone part, priced like its item type. Sizes and offsets are numbers or sums of setting names; another part’s size is its id and .length, .width or .height (seat.height). Width is front to back.'}));
  const built=id=>lay.parts.filter(x=>x.tid===id);
  (d.parts||[]).forEach((t,i)=>{
    const a=t.anchor&&typeof t.anchor==='object'?t.anchor:(t.anchor={to:'ground'}), off=a.offset&&typeof a.offset==='object'?a.offset:(a.offset={});
    const rp=t.repeat&&typeof t.repeat==='object'?t.repeat:null, b=built(t.id), first=b[0];
    const words=typeof a.align==='string'||a.align==null?String(a.align||'').toLowerCase().split(/[\s,-]+/):null;
    const pickW=(opts)=>words?(opts.find(w=>words.includes(w))||''):'';
    const setAlign=(opts,v)=>{const w=(words||[]).filter(x=>x&&!opts.includes(x));if(v)w.push(v);a.align=w.join(' ');};
    const alignSel=(label,opts)=>words?selI([['','Centred']].concat(opts.map(w=>[w,w[0].toUpperCase()+w.slice(1)])),()=>pickW(opts),v=>setAlign(opts,v),{label}):h('span',{class:'sub',text:'Set by a rule of the model it came from'});
    const others=tids().filter(x=>x!==t.id), toNow=typeof a.to==='string'||a.to==null?(a.to||'ground'):null;
    const prim=(d.primary||[]).find(k=>k.startsWith(t.id+'.')), primFace=prim?prim.slice(t.id.length+1):'';
    const tops=[['','None (a box)']].concat(allTypes('top').filter(x=>x.nodes&&!x.crown).map(x=>[x.id,x.name]));
    const mine=probs.filter(x=>x.where===`Part "${t.name||t.id||i+1}"`);
    const det=h('details',{class:'mcard mpart'}); if(MED.openPart[i]||mine.length||(d.parts.length===1)) det.open=true;
    det.addEventListener('toggle',()=>{MED.openPart[i]=det.open;});
    ap(det,h('summary',null,h('b',{text:t.name||t.id||'Part'}),h('span',{class:'sub',text:b.length?` · ${b.length>1?b.length+' copies · ':''}${fmtD(first.dims.length)} × ${fmtD(first.dims.width)} × ${fmtD(first.dims.height)}`:' · not built at these settings'})),
      mine.length?h('div',{class:'mprobs',role:'status'},h('ul',null,mine.map(x=>h('li',{text:x.text})))):null,
      h('div',{class:'two'},
        mfld('Id (used in sums)',h('input',{type:'text',value:t.id||'','aria-label':'Part id',spellcheck:'false',oninput:ev=>{t.id=ev.target.value.trim();refresh();},onchange:()=>refresh(true)})),
        mfld('Name',h('input',{type:'text',value:t.name||'','aria-label':'Part name',oninput:ev=>{t.name=ev.target.value;},onchange:()=>refresh(true)}))),
      h('div',{class:'two'},
        mfld('Item (priced as)',selI(partItems().map(x=>[x.id,x.name]),()=>t.item||'tablet',v=>{t.item=v;},{label:'Item type of the part'})),
        mfld('Top Shape',(()=>{const sh=t.shape&&typeof t.shape==='object'?t.shape:{};return typeof sh.top==='object'&&sh.top?h('span',{class:'sub',text:'Set by a rule of the model it came from'})
          :selI(tops,()=>sh.top||'',v=>{if(!t.shape||typeof t.shape!=='object')t.shape={};if(v){t.shape.top=v;if(t.shape.rise==null)t.shape.rise=3;}else{delete t.shape.top;delete t.shape.rise;}},{label:'Top shape'});})())),
      t.shape&&t.shape.top?mfld('Rise of the Top',ruleI(()=>t.shape.rise,x=>{t.shape.rise=x;},'Rise of the top')):null,
      h('div',{class:'three'},['length','width','height'].map((k,j)=>mfld(['Length','Width','Height'][j],ruleI(()=>(t.dims||{})[k],x=>{if(!t.dims)t.dims={};t.dims[k]=x;},['Length','Width','Height'][j],{now:first?first.dims[k]:0})))),
      h('h3',{text:'Where It Goes'}),
      h('div',{class:'two'},
        mfld('Set Against',toNow===null?h('span',{class:'sub',text:'Set by a rule of the model it came from'})
          :selI([['ground','The ground']].concat(others.map(x=>[x,((d.parts.find(q=>q.id===x)||{}).name||x)+' ('+x+')'])).concat(toNow!=='ground'&&!others.includes(toNow)?[[toNow,toNow+' (not a part)']]:[]),()=>toNow,v=>{a.to=v;if(v!=='ground'&&!a.face)a.face='top';},{label:'Set against'})),
        toNow==='ground'?null:mfld('On Its Face',typeof a.face==='string'||a.face==null?selI(MODEL_FACES,()=>a.face||'top',v=>{a.face=v;},{label:'Face'}):h('span',{class:'sub',text:'Set by a rule of the model it came from'}))),
      h('div',{class:'three'},mfld('Across',alignSel('Align across',['left','right'])),mfld('Front to Back',alignSel('Align front to back',['back','front'])),mfld('Up',alignSel('Align up',['bottom','middle','top']))),
      h('div',{class:'three'},[['x','Move Right'],['y','Move Up'],['z','Move Forward']].map(([k,lab])=>mfld(lab,ruleI(()=>off[k],x=>{if(x==='')delete off[k];else off[k]=x;},lab,{ph:'0'})))),
      h('h3',{text:'Repeat and When'}),
      h('div',{class:'two'},
        mfld('Copies Across',ruleI(()=>rp?rp.nx:'',x=>{if(!t.repeat)t.repeat={};t.repeat.nx=x===''?1:x;tidyRep(t);},'Copies across',{ph:'1'})),
        mfld('Copies High',ruleI(()=>rp?rp.ny:'',x=>{if(!t.repeat)t.repeat={};t.repeat.ny=x===''?1:x;tidyRep(t);},'Copies high',{ph:'1'}))),
      rp?h('div',{class:'two'},
        mfld('Gap Across',ruleI(()=>rp.gapX,x=>{rp.gapX=x===''?0:x;},'Gap across',{ph:'0'})),
        mfld('Gap Up',ruleI(()=>rp.gapY,x=>{rp.gapY=x===''?0:x;},'Gap up',{ph:'0'}))):null,
      h('div',{class:'two'},
        mfld('Built When',ruleI(()=>t.when,x=>{if(x==='')delete t.when;else t.when=x;},'Built when',{ph:'Always'})),
        mfld('Engrave by Default',selI([['','No face']].concat(MODEL_FACES.filter(f=>f[0]!=='inside')),()=>primFace,v=>{d.primary=(d.primary||[]).filter(k=>!k.startsWith(t.id+'.'));if(v)d.primary.push(t.id+'.'+v);},{label:'Face checked to engrave on a new stone'}))),
      h('div',{class:'sub',text:'Copies are numbered from the top left (door1, door2 ...); another part can be set against one copy by that id. Built When: a sum; the part is left out when it is 0 or less.'}),
      h('div',{class:'lacts'},
        h('button',{type:'button',class:'link',onclick:()=>{if(d.parts.length>=80)return;const c=clone(t);c.id=freeId(t.id,tids());c.name=(t.name||t.id)+' Copy';d.parts.splice(i+1,0,c);MED.openPart={};MED.openPart[i+1]=true;refresh(true);}},'Duplicate'),
        d.parts.length>1?h('button',{type:'button',class:'link',onclick:()=>{d.parts.splice(i,1);d.primary=(d.primary||[]).filter(k=>!k.startsWith(t.id+'.'));MED.openPart={};refresh(true);}},'Remove'):null));
    ap(pt,det);
  });
  ap(pt,h('button',{type:'button',onclick:()=>{if(d.parts.length>=80)return;const id=freeId('part',tids());d.parts.push({id,name:'New Part',item:'tablet',role:id,dims:{length:12,width:4,height:12},anchor:{to:d.parts.length?d.parts[0].id:'ground',face:'top'}});MED.openPart={};MED.openPart[d.parts.length-1]=true;refresh(true);}},'Add a part'));
  ap(box,pt);
}

/* ---------- Step 2: Granite. A grid of tiles with search, color family and Domestic / Imported, and a detail card.
   A columbarium's parts are tabs above it (Whole stone, then each part): what "Granite by Part" was. ---------- */
const GPK={q:'',fam:'',dom:true,imp:true,part:''};
function stepGranite(box){
  const parts=LAST.parts, multi=parts.length>1;
  if(!multi||(GPK.part&&!parts.some(p=>p.id===GPK.part))) GPK.part='';
  const pt=GPK.part?parts.find(p=>p.id===GPK.part):null;
  const get=()=>pt?((P.partGranite&&P.partGranite[pt.id])||''):P.granite;
  const set=v=>{if(pt){if(!P.partGranite)P.partGranite={};if(v)P.partGranite[pt.id]=v;else delete P.partGranite[pt.id];}else P.granite=v;};
  const cur=get(), sp=cur?GR[graniteId(cur)]:null, all=Object.values(GR).filter(g=>visible('granite',g,sp?[sp.id]:[])), fams=[...new Set(all.map(g=>g.family))].sort();
  const words=g=>(g.name+' '+g.code+' '+g.family+' '+famLabel(g.family)+' '+g.origin).toLowerCase();
  const list=all.filter(g=>(!GPK.fam||g.family===GPK.fam)&&(g.group==='Domestic granite'?GPK.dom:g.group==='Imported granite'?GPK.imp:true));
  const grid=h('div',{class:'gtiles',role:'listbox','aria-label':(pt?pt.name+' ':'')+'granite'});
  const none=h('div',{class:'sub gone',text:'No color matches.'});
  const filter=()=>{const t=GPK.q.trim().toLowerCase();let n=0;grid.querySelectorAll('.gtile').forEach(b=>{const hit=!t||b.dataset.w.includes(t);b.classList.toggle('gone',!hit);if(hit)n++;});none.classList.toggle('gone',n>0);};
  const choose=id=>{set(id);refresh(true);};
  if(pt) ap(grid,h('button',{type:'button',class:'gtile'+(!cur?' on':''),role:'option','aria-selected':!cur?'true':'false','data-w':'same as the piece',onclick:()=>choose('')},h('div',{class:'gs none'}),h('b',{text:'Same as the piece'}),h('span',{text:GRANITE[P.granite]||''})));
  list.forEach(g=>{const on=!!sp&&g.id===sp.id;
    ap(grid,h('button',{type:'button',class:'gtile'+(on?' on':''),role:'option','aria-selected':on?'true':'false',title:g.note,'data-w':words(g),onclick:()=>choose(g.id)},
      h('div',{class:'gs',style:`background-image:url(${tileOf(g.id)});background-size:${thumbSize(g.id)}`}),h('b',{text:g.name}),
      h('span',{text:[g.code,famLabel(g.family),g.origin].filter(Boolean).join(' · ')+(hasPhoto(g.id)?'':' · drawn swatch')})));});
  /* arrow keys move between the tiles; Enter picks */
  grid.addEventListener('keydown',ev=>{
    const tiles=[...grid.querySelectorAll('.gtile:not(.gone)')], i=tiles.indexOf(document.activeElement); if(i<0) return;
    const cols=Math.max(1,Math.round(grid.clientWidth/(tiles[0].offsetWidth+10))), d={ArrowRight:1,ArrowLeft:-1,ArrowDown:cols,ArrowUp:-cols}[ev.key];
    if(d){ev.preventDefault();const t=tiles[Math.max(0,Math.min(tiles.length-1,i+d))];if(t)t.focus();}
  });
  const chip=(label,on,fn)=>h('button',{type:'button',class:'chk'+(on?' on':''),'aria-pressed':on?'true':'false',onclick:fn},label);
  const gp=sp||GR[graniteId(P.granite)];
  ap(box,h('section',{class:'gsec'},
    h('input',{type:'search',class:'search',value:GPK.q,placeholder:`Search ${all.length} colors: name, code or origin`,'aria-label':'Search granite colors',oninput:ev=>{GPK.q=ev.target.value;filter();}}),
    h('div',{class:'filters'},chip('All',!GPK.fam,()=>{GPK.fam='';refresh(true);}),fams.map(f=>chip(famLabel(f),GPK.fam===f,()=>{GPK.fam=GPK.fam===f?'':f;refresh(true);})),h('span',{class:'fgap'}),
      chip('Domestic',GPK.dom,()=>{GPK.dom=!GPK.dom;if(!GPK.dom&&!GPK.imp)GPK.imp=true;refresh(true);}),chip('Imported',GPK.imp,()=>{GPK.imp=!GPK.imp;if(!GPK.dom&&!GPK.imp)GPK.dom=true;refresh(true);})),
    grid,none,
    h('div',{class:'card gdetail'},h('div',{class:'gd'},h('div',{class:'gs',style:`background-image:url(${tileOf(gp.id)});background-size:${thumbSize(gp.id)}`}),
      h('div',null,h('b',{text:sp?sp.name:'Same as the piece: '+gp.name}),' ',h('span',{class:'tag',text:gp.group==='Domestic granite'?'Domestic':gp.group==='Imported granite'?'Imported':'Shop granite'}),
        h('div',{class:'sub',text:[gp.code,famLabel(gp.family),gp.origin].filter(Boolean).join(' · ')+(hasPhoto(gp.id)?'':' · drawn swatch, no photo yet')}),
        h('div',{class:'sub',text:pt?'On '+pt.name+' only.':multi?'On the whole stone, except parts given their own granite.':'On the whole stone.'})))),
    h('div',{class:'sub',text:'The default granite comes from Settings > Shape Builder. Arrow keys move between the tiles; Enter picks.'+(multi?' Prices still come from the one price book for now.':'')})));
  filter();
}
function slantTopRows(gen){
  const tT=typeOf(P.top,'top'), flat=!sampleNodes(tT.nodes,p=>p).some(p=>Math.abs(p.y)>1e-6);
  return [h('h3',{text:'Top'}),row('Profile',typeSel('top',()=>P.top,v=>{P.top=v;if(!(P.rise>0))P.rise=3;},'Top profile'),editBtn('top','top')),
    flat?null:row('Rise',numI(()=>P.rise,v=>P.rise=v,{label:'Top rise'})),
    (isSym(tT.nodes,'top')||tT.flip===false)?null:chkI('Flip the top left to right',()=>P.flip,v=>P.flip=v),
    flat?null:h('div',{class:'sub',text:gen==='bevel'?'The height above is the highest point of the back. The top keeps its slope, so the front edge follows the same curve.':'The height above is the highest point. The slant face keeps its angle, so the top nosing gets deeper where the top is lower.'})];
}
const sizeLabel=k=>String(k).split('x').map(x=>x+'"').join(' × ');
function setSize(c,k){const m=String(k).split('x').map(parseFloat);c.w=m[0];c.d=m.length>1?m[1]:m[0];c.r=m[0];}
function sizeKey(c,t,mem){const ks=(mem&&mem.sizes)||[], a=t.sizing==='radius'?String(c.r):`${c.w}x${c.d}`;return ks.includes(a)?a:(t.sizing!=='radius'&&c.w===c.d&&ks.includes(String(c.w))?String(c.w):'');}
function pickCorner(c,id){
  c.type=id; const t=typeOf(id,'corner'), mem=memberOf(t.group);
  if(mem&&mem.sizing==='sizes'&&(mem.sizes||[]).length){if(!sizeKey(c,t,mem))setSize(c,mem.sizes[0]);}
  else if(t.def&&t.def.w){c.w=t.def.w;c.d=t.def.d||t.def.h||t.def.w;c.r=t.def.w;}
  const r=(book().corners||{})[t.group]||{};
  if(t.nodes&&memberRate(book(),t.group,sizeKey(c,t,mem),c.finish)==null&&r[c.finish]==null){const f=['sawn','steeled','polished'].find(x=>r[x]!=null||memberRate(book(),t.group,sizeKey(c,t,mem),x)!=null);if(f)c.finish=f;}
}
function cornerRows(k,name){
  const c=P.corners[k], t=typeOf(c.type,'corner'), mem=memberOf(t.group), out=[row(name,typeSel('corner',()=>c.type,v=>pickCorner(c,v),name+' corner',k),editBtn('corner','corners.'+k+'.type'))];
  if(t.nodes){
    if(mem&&mem.sizing==='sizes'&&(mem.sizes||[]).length){
      const cur=sizeKey(c,t,mem), opts=mem.sizes.map(x=>[x,sizeLabel(x)]); if(!cur) opts.unshift(['',t.sizing==='radius'?fmtIn(c.r)+' (not a listed size)':`${fmtIn(c.w)} × ${fmtIn(c.d)} (not a listed size)`]);
      out.push(row('Size',selI(opts,()=>cur,v=>{if(v)setSize(c,v);},{label:name+' size'})));
    } else if(mem&&mem.sizing==='fixed') out.push(row('Size',h('span',{class:'lab',text:`${fmtIn(c.w)} × ${fmtIn(c.d)}, one size`})));
    else out.push(t.sizing==='radius'?row('Radius',numI(()=>c.r,v=>c.r=v,{min:0.25,label:'Radius'})):row('Width, Depth',numI(()=>c.w,v=>c.w=v,{min:0.25,label:'Width'}),numI(()=>c.d,v=>c.d=v,{min:0.25,label:'Depth'})));
    out.push(row('Finish',selI(finOpts(c.finish).map(f=>[f,finOf(f).name]),()=>c.finish,v=>c.finish=v)));
  }
  return out;
}

/* ---------- Faces ---------- */
/* with Symmetric on, a right-hand edge is edited through its left-hand twin */
function symKey(k){
  if(!P.sym||!k.startsWith('main.')) return k;
  const fs=k.slice(5).split('~').map(f=>f==='right'?'left':f); return 'main.'+edgeId(fs[0],fs[1]);
}
/* the border of an upright piece: which one and where it goes, then the rows its type calls for. A band (Shell Rock): how
   far it comes onto the face and which faces carry it. A repeat (Scalloped): the size of each and how deep it is. A type
   may have both. Edit points is only for a repeat: a band has no line to draw. A margin (Scalloped, owner 2026-12-10):
   its width on the face, its drop, its finish and which faces carry it. */
function borderRows(){
  const list=typesFor('border'); if(!list.length&&!(P.border&&P.border.type)) return null;
  const b=P.border&&P.border.type?P.border:null, t=b?typeOf(b.type,'border'):null, d=(t&&t.def)||{};
  const rep=!!t&&t.repeat!==false, band=t&&t.band&&+t.band.w>0?t.band:null, mg=rep&&!band&&t.margin&&+t.margin.w>0?t.margin:null, m=LAST&&LAST.parts&&LAST.parts.find(p=>p.id==='main'), wings=!!((band||mg)&&m&&m.front&&m.front.wings);
  /* a repeat under a Ridge or Apex top is cut down the sides only (borderOutline) */
  const crown=!!(rep&&!band&&m&&m.front&&m.front.crown);
  /* owner, 2026-12-14: every border picks its own edges with these boxes, "so they go by edge" — a band (Shell Rock) and a
     repeat (Scalloped) alike. b.sides is any of the four; an older border kept where (the top, or the top and both sides),
     so read that the first time. A Shell Rock band never takes to the bottom (the stone sits there), so its Bottom box does
     nothing; a Scalloped cut can follow any of the four, the bottom included, and stays watertight either way. */
  const bandSidesOf=()=>Array.isArray(b.sides)?b.sides:(b.where==='all'?['top','left','right']:['top']);
  const sideChk=(key,lab)=>chkI(lab,()=>bandSidesOf().includes(key),v=>{if(!Array.isArray(b.sides))b.sides=bandSidesOf().slice();const s=b.sides,i=s.indexOf(key);if(v){if(i<0)s.push(key);}else if(i>=0)s.splice(i,1);});
  return [h('h3',{text:'Border'}),
    row('Border',selI([['','None']].concat(list.map(x=>[x.id,x.name])),()=>b?b.type:'',v=>{P.border=v?newBorder(v,b):null;},{label:'Border'}),b&&t&&rep?editBtn('border','border.type'):null),
    b&&t?[row('Goes Along',sideChk('top','Top'),sideChk('bottom','Bottom'),sideChk('left','Left'),sideChk('right','Right')),
      band?[row('Comes onto the Face by',numI(()=>+b.band>0?+b.band:+band.w,v=>{b.band=v;},{min:0.25,label:'Border comes onto the face by'})),
        /* owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4" to 3/8"" */
        row('Below the Polish',numI(()=>b.below!==''&&b.below!=null?+b.below:+(band.depth||0),v=>{b.below=v;},{min:0,max:BAND_DEPTH_MAX,step:0.125,label:'Border below the polish'})),
        row('On',selI([['front','The front'],['both','The front and the back']],()=>b.faces==='both'?'both':'front',v=>{b.faces=v;},{label:'Border is on'})),
        h('div',{class:'sub',text:'The outline stays as it is. The band is '+finOf(band.finish||'rock').name+' from the outline in to a line on the face, and lies Below the Polish by the depth typed (1/4" to 3/8" is usual; 0 to 1" can be typed, 0 is level with the face), with a step down along that line. The stone is that much thinner under the band. The panel inside that line keeps the face\u2019s finish and is the part that is engraved. The band takes the place of an edge set on the same edges of the face (Finishing, Edges).'+(wings?' It is not made on a stone with wings.':'')})]:null,
      rep?[row('Size of Each',numI(()=>+b.pitch||+d.w||4,v=>{b.pitch=v;},{min:0.5,label:'Border size of each'})),
        row('Depth',numI(()=>b.depth!==''&&b.depth!=null?+b.depth:(+d.h||0.75),v=>{b.depth=v;},{min:0,label:'Border depth'})),
        h('div',{class:'sub',text:'The border is cut into the outline, so the Length and Height stay the largest sizes.'+(crown?' This top slopes up from a straight line, so the border is not cut along the top (the Top box does nothing here). Tick Left and Right to cut it down the sides.':'')})]:null,
      /* owner, 2026-12-10: the margin a scalloped border has inside its line ("a row of scallops with a bevelled margin") */
      mg?[row('Margin',numI(()=>b.margin!==''&&b.margin!=null?+b.margin:+mg.w,v=>{b.margin=v;},{min:0,label:'Border margin'})),
        row('Margin Drop',numI(()=>b.mdepth!==''&&b.mdepth!=null?+b.mdepth:+mg.d,v=>{b.mdepth=v;},{min:0.0625,label:'Border margin drop'})),
        row('Margin Finish',selI(finOpts(b.mfinish||mg.finish||'polished').map(f=>[f,finOf(f).name]),()=>b.mfinish||mg.finish||'polished',v=>{b.mfinish=v;},{label:'Border margin finish'})),
        row('Margin On',selI([['front','The front'],['both','The front and the back']],()=>b.faces==='both'?'both':'front',v=>{b.faces=v;},{label:'Border margin is on'})),
        h('div',{class:'sub',text:'The margin is a '+((typeOf(mg.profile||'edge:bevel','edge')||{}).name||'bevel').toLowerCase()+' that follows the scalloped line in by the Margin and down by the Drop. The panel inside it is flat and is the part that is engraved. Set the Margin to 0 for none.'+(wings?' It is not made on a stone with wings.':'')})]:null]:null];
}
/* owner, 2026-12-10: an edge's part run and its segments' finishes, as kept on the stone (P.edges[k].run, .segs) */
const edgeMoreOf=x=>{const o={};if(x&&x.run&&typeof x.run==='object')o.run=Object.assign({},x.run);if(x&&x.segs&&typeof x.segs==='object'&&Object.keys(x.segs).length)o.segs=Object.assign({},x.segs);return o;};
const edgeMoreSig=x=>{const m=edgeMoreOf(x);return (m.run?'|r'+[+m.run.from||0,+m.run.to||0,+m.run.out||0].join(','):'')+(m.segs?'|s'+Object.keys(m.segs).sort().map(k=>k+'='+m.segs[k]).join(','):'');};
/* a segment set to the edge's own finish (or past the profile's last segment) is no choice: it is dropped. A diminishing
   chamfer has its own run-out, so no part run */
function tidyMore(c){
  const t=c&&c.type?typeOf(c.type,'edge'):null, ns=t&&t.nodes?t.nodes.length-1:0;
  if(c.segs){Object.keys(c.segs).forEach(k=>{if(!(+k>=1&&+k<=ns)||c.segs[k]===(c.finish||'polished'))delete c.segs[k];});if(!Object.keys(c.segs).length)delete c.segs;}
  if(c.run&&(!t||t.taper)) delete c.run;
}
/* whether an Edge Finishes card's edges take a part run (partRunOn): noRun true when none of them does (or, with none ticked,
   none on this piece could), 'some' when some do not (along a Ridge or Apex top), false when all do */
function cardNoRun(pt,edges,ids){
  if(!ids.length) return !partRunOn(pt,'front','left');
  const no=ids.filter(id=>{const x=edges.find(z=>z.id===id);return !x||!partRunOn(pt,x.a,x.b);}).length;
  return no===ids.length?true:no?'some':false;
}
/* the controls for both (the Edge Finishes cards and the edge's own box): [label, control], or [null, a note] */
function moreControls(t,cur,set,sfx,noRun){
  const out=[]; if(!t) return out;
  if(!t.taper){
    const run=cur.run&&typeof cur.run==='object'?cur.run:null;
    out.push(['Runs',h('select',{value:run?'part':'whole','aria-label':'Edge runs'+sfx,onchange:ev=>set(c=>{if(ev.target.value==='part')c.run={from:0,to:12,out:0};else delete c.run;})},
      h('option',{value:'whole'},'Whole edge'),h('option',{value:'part'},'Part of the edge'))]);
    if(run){
      const num=(v,lab,fn)=>h('input',{type:'number',step:0.25,min:0,value:v,'aria-label':lab+sfx,onchange:ev=>{const x=parseFloat(ev.target.value);set(c=>{c.run=Object.assign({},c.run);fn(c.run,isFinite(x)?Math.max(0,x):0);});}});
      out.push(['From',num(+run.from||0,'Edge runs from',(r,x)=>{r.from=x;})],['To',num(+run.to||0,'Edge runs to',(r,x)=>{r.to=x;})],
        ['Ends',h('select',{value:+run.out>0?'out':'square','aria-label':'Edge ends'+sfx,onchange:ev=>set(c=>{c.run=Object.assign({},c.run,{out:ev.target.value==='out'?(+c.run.out>0?+c.run.out:2):0});})},
          h('option',{value:'square'},'Square'),h('option',{value:'out'},'Run out'))]);
      if(+run.out>0) out.push(['Run-Out',num(+run.out,'Edge run-out',(r,x)=>{r.out=x;})]);
      out.push([null,h('div',{class:'sub',text:noRun?'An edge runs part of its side only round the front and the back of an upright piece with no wings, and not along a Ridge or Apex top. Here it runs the whole edge.'
        :'From and To are inches from the left end as you look at the face (from the bottom on an end). Square stops it straight across; Run out brings it up to nothing over the length typed. A run that starts at or before the start of the side, or stops at or past its end, goes on to the corner; a run that is not on the side at all makes no edge.'+(noRun==='some'?' Along a Ridge or Apex top it runs the whole edge.':'')})]);
    }
  }
  const ns=t.nodes?t.nodes.length-1:0, fin=cur.finish||'polished';
  if(ns>1) for(let i=1;i<=ns;i++){const v=cur.segs&&cur.segs[i]||'';
    out.push(['Segment '+i,h('select',{value:v,'aria-label':'Edge segment '+i+' finish'+sfx,onchange:ev=>set(c=>{c.segs=Object.assign({},c.segs);if(ev.target.value)c.segs[i]=ev.target.value;else delete c.segs[i];})},
      h('option',{value:''},'As the edge ('+finOf(fin).name+')'),finOpts(v).filter(f=>f!==fin).map(f=>h('option',{value:f},finOf(f).name)))]);}
  return out;
}
function edgeRows(k,label){
  if(!P.edges) P.edges={};
  const ed=P.edges[k]||{type:'',size:'',finish:'polished'}, t=ed.type?typeOf(ed.type,'edge'):null, mem=t?memberOf(t.group):null;
  const save=fn=>{const cur=P.edges[k]||(P.edges[k]={type:'',size:'',finish:'polished'});fn(cur);tidyMore(cur);if(!cur.type)delete P.edges[k];
    else if(k.startsWith('main.')){const c=cornerOfEdge(k.slice(5));if(c)P.corners[c].type='corner:sharp';}};
  const out=[row(label||'Edge',h('select',{value:ed.type,'aria-label':k+' edge',onchange:ev=>{
    const v=ev.target.value, t2=v?typeOf(v,'edge'):null, m2=t2?memberOf(t2.group):null;
    save(c=>{c.type=v;c.size=(m2&&m2.sizing==='sizes'&&(m2.sizes||[]).length)?(m2.sizes.includes(c.size)?c.size:m2.sizes[0]):'';});
    refresh(true);}},h('option',{value:''},'None'),typesFor('edge').map(x=>h('option',{value:x.id},x.name))))];
  if(t&&t.id===ed.type){
    if(mem&&mem.sizing==='sizes'&&(mem.sizes||[]).length) out.push(row('Size',selI(mem.sizes.map(z=>[z,sizeLabel(z)]),()=>mem.sizes.includes(ed.size)?ed.size:mem.sizes[0],v=>save(c=>{c.size=v;}),{label:k+' edge size'})));
    else if(!mem||mem.sizing!=='fixed') out.push(row(edgeRule(t)?'Set In':'Size',numI(()=>parseFloat(ed.size)||edgeDefSize(t),v=>save(c=>{c.size=String(v);}),{min:0.25,label:k+' edge size'})));
    if(edgeRule(t)) out.push(row(edgeRule(t).label||'Left Over',numI(()=>ed.minus!=null?+ed.minus:+edgeRule(t).minus||0,v=>save(c=>{c.minus=Math.max(0,+v||0);}),{min:0,label:k+' edge '+(edgeRule(t).label||'left over')})));
    out.push(row('Finish',selI(finOpts(ed.finish).map(f=>[f,finOf(f).name]),()=>ed.finish,v=>save(c=>{c.finish=v;}),{label:k+' edge finish'})));
    if(t.taper){
      const pid=k.split('.')[0], pt=LAST.parts.find(p=>p.id===pid), x=pt&&partEdges(pt).find(z=>pid+'.'+z.id===k), ax=x?edgeAxis(pt,x):null;
      const nm={v:['At the bottom','At the top'],h:['At the left','At the right'],d:['At the front','At the back']}[ax];
      if(nm) out.push(row('Runs Out',selI([['auto','Standard ('+(ax==='v'?'at the bottom':'in the middle')+')'],['lo',nm[0]],['hi',nm[1]],['mid','In the middle']],()=>ed.fade||'auto',v=>save(c=>{c.fade=v;}),{label:k+' edge runs out'})));
      else out.push(h('div',{class:'sub',text:'On this edge the chamfer runs at full size from end to end.'}));
    }
    /* owner, 2026-12-10: a part run and the segments' finishes */
    const pid=k.split('.')[0], pt=LAST&&LAST.parts.find(p=>p.id===pid), x=pt&&partEdges(pt).find(z=>pid+'.'+z.id===k);
    const noRun=!x||!partRunOn(pt,x.a,x.b);
    moreControls(t,ed,fn=>{save(fn);refresh(true);},' '+k,noRun).forEach(([lab,ctl])=>out.push(lab?row(lab,ctl):ctl));
  }
  return out;
}
async function saveStd(){
  const it=itemOf(P.itemType), pt=LAST.parts[0], std={}, note=$('#stdNote');
  /* the standard finishes of the item type's own faces. A wing face this piece happens to have is kept only when it is not
     the polished it gets anyway (buildParts), so a Tablet set as it was shipped matches the shipped one */
  pt.fdefs.forEach(f=>{const fin=faceState(LAST.e,'main.'+f.id).finish;if(!f.wing||fin!=='polished')std[f.id]=fin;});
  try{
    /* an upright has no end profile: none is sent for one (a Tablet saved with 'profile:rect' always showed Changed) */
    await saveListRec('item',it.id,{cat:'item',rid:it.id,name:it.name,family:it.family,profile:it.family==='profile'?(it.profile||'profile:rect'):undefined,pattern:it.pattern,axis:it.axis,dims:it.dims,labels:it.labels,std,noEngrave:noEngraveOf(it)});
    pt.fdefs.forEach(f=>{const k='main.'+f.id;if(P.faces[k])P.faces[k].billing='granite';});
    refresh(true);
  }catch(err){if(note)note.textContent=errText(err,'The standard could not be saved.');}
}
/* ---------- Additions ---------- */
let addPick='flutes';
function tabAdds(box){
  const e=LAST.e, main=LAST.parts[0], defs=adds().filter(d=>visible('add',d));
  const exT=typesFor('extra'), sx=h('section',null,h('h2',{text:'Extras From the Library'}));
  if(main.kind!=='upright') ap(sx,h('div',{class:'sub',text:'Library extras go on upright pieces for now.'}));
  else{
    ap(sx,row('Add',h('select',{id:'exPick','aria-label':'Extra to add'},exT.map(t=>h('option',{value:t.id},t.name))),h('button',{type:'button',onclick:()=>{const t=typeOf($('#exPick').value,'extra');if(t&&t.nodes){addExtra(t);refresh(true);}}},'Add')),
      h('div',{class:'sub',text:'Drag an extra on the Front view to place it. Each one keeps to its own rule.'}));
    (P.extras||[]).forEach((x,i)=>{
      const t=typeOf(x.type,'extra'); if(!t) return; const mem=memberOf(t.group), fixed=mem&&mem.sizing==='fixed';
      const rule=({any:'Anywhere on the face',inset:`At least ${fmtIn(t.inset||0)} in from the edge`,edge:'On an edge only',corner:'On a corner only'})[t.place||'any'], dep=({through:'cut all the way through',recess:`recessed ${fmtIn(t.recess||0)}`,surface:'surface only'})[t.depth||'through'];
      ap(sx,h('div',{class:'card'},h('div',{class:'hd'},h('strong',{text:t.name}),h('button',{class:'link',type:'button',onclick:()=>{P.extras.splice(i,1);refresh(true);}},'Remove')),
        fixed?row('Size',h('span',{class:'lab',text:`${fmtIn(x.w)} × ${fmtIn(x.h)}, one size`})):(mem&&mem.sizing==='sizes'&&(mem.sizes||[]).length?row('Size',selI(mem.sizes.map(k=>[k,sizeLabel(k)]),()=>mem.sizes.includes(`${x.w}x${x.h}`)?`${x.w}x${x.h}`:(x.w===x.h&&mem.sizes.includes(String(x.w))?String(x.w):mem.sizes[0]),v=>{const m=v.split('x').map(parseFloat);x.w=m[0];x.h=m.length>1?m[1]:m[0];})):
          row('Width, Height',numI(()=>x.w,v=>x.w=Math.max(0.5,v),{min:0.5,label:'Extra width'}),numI(()=>x.h,v=>x.h=Math.max(0.5,v),{min:0.5,label:'Extra height'}))),
        (t.place==='edge'||t.place==='corner')?null:row('Center X, Y',numI(()=>x.x,v=>x.x=v,{label:'Extra X'}),numI(()=>x.y,v=>x.y=v,{label:'Extra Y'})),
        h('div',{class:'sub',text:`${rule}, ${dep}.`})));
    });
  }
  ap(box,sx);
  additionsSection(box,defs);
}
/* the Quote panel is taken out of the CorelDRAW add-on (the owner's request, 2026-12-05): prices show beside the navy button
   (click the total for every line) and on each face and line. Save This Piece and Saved Pieces are gone (2026-12-06): a stone
   put in CorelDRAW is opened again with Edit selected (sb-corel.js open, which uses loadAsset). */
/* the shapes a stone uses, kept with it in CorelDRAW. Standard shapes with points go too (std:true), so a stone opened again
   with Edit selected keeps the shape it was built with after an admin changes that standard shape in the library. */
function usedTypes(){
  const ids=(ROOT&&isStack()?[].concat(...allPieces().map(x=>withPiece(x.piece,usedIds))):usedIds()).filter(Boolean), std=stdTypes();
  return [...new Set(ids)].map(id=>{if(id==='__model'&&MED.open&&MED.draft)return Object.assign(encodeType(MED.draft),{id});const s=std.find(t=>t.id===id);if(s)return s.nodes||s.kind==='model'?Object.assign(encodeType(s),{id:s.id,std:true,geo:s.geo||''}):null;
    return (customTypes().find(t=>t.id===id)||jobTypes[id]||null);}).filter(Boolean).map(t=>t.std?t:Object.assign(encodeType(t),{id:t.id},t.geo?{geo:t.geo}:{},t.taper?{taper:true}:{}));
}
const nodeSig=nodes=>JSON.stringify((nodes||[]).map(n=>[+(+n.x).toFixed(5),+(+n.y).toFixed(5),n.hi?[+(+n.hi.dx||0).toFixed(5),+(+n.hi.dy||0).toFixed(5)]:0,n.ho?[+(+n.ho.dx||0).toFixed(5),+(+n.ho.dy||0).toFixed(5)]:0]));
function loadAsset(a){
  let piece=a.piece||{};
  (a.types||[]).forEach(t=>{
    const s=t.std?stdTypes().find(b=>b.id===t.id):null;
    if(s){
      /* a standard shape changed in the library since this stone was built: the stone keeps its own, as a shape of this piece */
      /* (a stone put in CorelDRAW before tops had a side profile carries none: it is not a change) */
      const sameSide=!('side' in t)||(!!t.crown===!!s.crown&&nodeSig(encodeType(s).side)===nodeSig(t.side));
      /* owner, 2026-12-10: a standard model is kept as the stone has it when the shop's copy changed since */
      if(s.kind==='model'){if(JSON.stringify(modelData(encodeType(s)))===JSON.stringify(modelData(t)))return;}
      else if(!s.nodes||(nodeSig(encodeType(s).nodes)===nodeSig(t.nodes)&&(s.geo||'')===(t.geo||'')&&sameSide)) return;
      const d=decodeType(Object.assign({},t,{id:'x'})); if(!d) return;
      const id='job:std-'+safeId(t.id)+'-'+Date.now().toString(36)+(++jobCount);
      d.id=id; if(s.taper) d.taper=true; if(t.geo) d.geo=t.geo; jobTypes[id]=d;
      piece=JSON.parse(JSON.stringify(piece).split(JSON.stringify(t.id)).join(JSON.stringify(id)));
      return;
    }
    const known=BUILTIN.some(b=>b.id===t.id)||customTypes().some(c=>c.id===t.id);if(!known){const d=decodeType(Object.assign({},t,{id:'x'}));if(d){d.id=t.id;if(t.geo)d.geo=t.geo;if(t.taper)d.taper=true;jobTypes[t.id]=d;}}});
  const base=newPiece(a.itemType||'tablet'); P=Object.assign(base,clone(piece));
  /* owner, 2026-12-10: a piece saved before the primary-face default keeps its saved choices (every face checked but those
     it switched off); an empty one is a new piece */
  const oldChecks=(o)=>!!o&&typeof o==='object'&&Object.keys(o).length>0&&o.engraveDef!==2;
  if(oldChecks(piece)) delete P.engraveDef;
  P.corners=Object.assign({tl:newCorner(),tr:newCorner(),bl:newCorner(),br:newCorner()},P.corners||{});
  /* an assembly (round 14): every added piece is filled out the same way; the root is the piece shown first */
  ROOT=P; ACTIVE='main'; UIDMAX=Math.max(UIDMAX,+ROOT.nextUid||0);
  if(Array.isArray(ROOT.stack)){
    ROOT.stack=ROOT.stack.filter(s=>s&&s.uid&&s.piece&&typeof s.piece==='object');
    ROOT.stack.forEach(s=>{const b=newPiece(s.piece.itemType||'tablet'), p2=Object.assign(b,clone(s.piece));
      if(oldChecks(s.piece)) delete p2.engraveDef;
      p2.corners=Object.assign({tl:newCorner(),tr:newCorner(),bl:newCorner(),br:newCorner()},p2.corners||{});
      delete p2.stack; delete p2.place; delete p2.nextUid; s.piece=p2; if(!s.role) s.role='die'; if(!s.place) s.place={on:null,x:null,setback:null};});
    if(!ROOT.stack.length){delete ROOT.stack;delete ROOT.place;delete ROOT.nextUid;}
  }
  SEL=null;PART='main';PAGE='builder';openWin('shape');refresh(true);
}

/* ---------- Admin: list items and their forms: in shapebuilder/sb-admin.js (SB.makeAdmin), moved there unchanged on 2026-12-07 ---------- */
const {libRow,defList,multiPick,openForm,saveListRec}=window.SB.makeAdmin({
  $,h,ap,clone,DEF_MEMBERS,DEF_ITEMS,DEF_FIN,DEF_ADDS,defsRec,diffFromShipped,newRid,errText,sayErr,askYes,storeSet,storeDelRecs,hiddenOf,canHide,
  setHidden,backToStd,stat,MEMBER_FOR,items,refresh,row,noEngraveOf,LIVE});


/* ---------- Finishing entry: pick a finish once, then tick where it goes ----------
   Same idea as DeepCarve's finishing entry: a finishing line is a finish plus the sides it applies to. */
const FUI={edges:[],corners:[],eord:{},cord:[]};
/* keep finishing rows where they are while they are being ticked or changed */
function keepOrder(order,rows,sig){
  const have=rows.map(sig); for(let i=order.length-1;i>=0;i--) if(!have.includes(order[i])) order.splice(i,1);
  have.forEach(s2=>{if(!order.includes(s2))order.push(s2);});
  return rows.slice().sort((a,b)=>order.indexOf(sig(a))-order.indexOf(sig(b)));
}
const tick=(label,on,fn,o)=>h('button',{type:'button',class:'tick'+(on?' on':'')+(o&&o.std?' std':''),disabled:o&&o.disabled,title:o&&o.title,'aria-pressed':on?'true':'false',onclick:fn},label);
const lineSum=keys=>{let t=0,st=null,n=0;LAST.q.lines.forEach(l=>{if(keys.includes(l.key)){n++;if(l.state!=='site'){if(!st)st=l.state;}else t+=l.amount||0;}});if(!n)return null;if(!st)return h('span',{class:'amt',text:money(t)});const w=SBX.priceWord(st);return h('span',{class:'pill '+(w.cls||'inc'),title:w.tip,text:w.text});};
function tabFinish(box){
  const e=LAST.e, parts=LAST.parts, pt=parts.find(p=>p.id===PART)||parts[0], main=pt.id==='main', it=itemOf(P.itemType);
  /* mockup B: one sub-tab at a time (Faces, Edges, Corners, Extras, Additions). Every section is still built the same way,
     then only the one for the chosen sub-tab is kept. */
  const out=box; box=h('div');
  if(parts.length>1) ap(out,h('div',{class:'partseg'},h('span',{class:'lab',text:'Part'}),h('div',{class:'seg',role:'group','aria-label':'Part'},
    parts.map(p=>h('button',{type:'button',class:p.id===pt.id?'on':'','aria-pressed':p.id===pt.id?'true':'false',onclick:()=>{PART=p.id;SEL=null;refresh(true);}},p.name)))));

  /* 1. faces: one row per face with a swatch, the name and its price, and one square button per finish */
  const faces=pt.fdefs.filter(f=>hasTag(pt,f.id)), std=pt.std||{};
  const fins=finList(Object.values(std)), MAIN4=['polished','steeled','sawn','rock'], quick=fins.filter(f=>MAIN4.includes(f.id)), more=fins.filter(f=>!MAIN4.includes(f.id));
  const sF=h('section',null,h('h2',{text:'Face Finishes'}),h('div',{class:'sub',style:'margin:0 0 8px',text:'Pick a finish for each face. A dot marks the standard finish; any other choice is an extra finishing charge.'+(P.sym&&main?' The right end follows the left.':'')}));
  const list=h('div',{class:'frows',role:'list'});
  faces.forEach(f=>{
    const key=pt.id+'.'+f.id, locked=P.sym&&main&&(f.id==='right'||f.id==='wingR'), st=faceState(e,key), cur=finOf(st.finish), isStdNow=std[f.id]===st.finish;
    const pick=fid=>{if(locked||fid===st.finish)return;setFace(key,{finish:fid});SEL=key;QUIET=true;refresh(true);};
    const r=h('div',{class:'frow2'+(SEL===key?' on':'')+(locked?' off':''),role:'listitem',onclick:ev=>{if(ev.target.closest('button,select'))return;SEL=key;QUIET=true;refresh(true);}},
      h('i',{class:'fdot f-'+lookOf(st.finish),'aria-hidden':'true'}),
      h('div',{class:'fn'},h('b',{text:f.label}),h('small',null,h('span',{text:locked?'Follows the left end':(isStdNow?'In granite price':'Extra')+' · '+cur.name}),lineSum([key])||'')),
      h('div',{class:'fseg',role:'group','aria-label':'Finish of '+f.label},
        quick.map(fin=>{const on=st.finish===fin.id, isStd=std[f.id]===fin.id;
          return h('button',{type:'button',class:'fsb f-'+(fin.look||fin.id)+(on?' on':'')+(isStd?' std':''),disabled:locked,'aria-pressed':on?'true':'false',
            'aria-label':`${f.label}: ${fin.name}${isStd?', the standard':''}`,title:fin.name+(isStd?' (standard)':''),onclick:()=>pick(fin.id)},fin.changed?fin.name:fin.name.split(' ')[0]);}),
        more.length?h('select',{class:'fmore','aria-label':'More finishes for '+f.label,disabled:locked,value:more.some(m=>m.id===st.finish)?st.finish:'',onchange:ev=>{if(ev.target.value)pick(ev.target.value);}},
          h('option',{value:''},'More'),more.map(m=>h('option',{value:m.id},m.name+(std[f.id]===m.id?' (standard)':'')))):null));
    ap(list,r);
  });
  ap(sF,list);
  if(parts.length===1) ap(sF,h('div',{style:'display:flex;gap:8px;flex-wrap:wrap;margin-top:10px'},
    h('button',{type:'button',onclick:()=>{pt.fdefs.forEach(f=>{P.faces['main.'+f.id]={finish:std[f.id]||'polished',billing:'granite'};});delete P.topAuto;refresh(true);}},'Reset to Standard'),
    ADMIN?h('button',{type:'button',onclick:saveStd},'Set as Standard'):null),h('div',{class:'sub',id:'stdNote',text:ADMIN?'Set as Standard saves these as the standard for every new '+it.name.toLowerCase()+'.':''}));
  ap(box,sF);

  /* 2. edges */
  const edges=partEdges(pt), groups={}, sigE=x=>x.type+'|'+(x.size||'')+'|'+(x.finish||'polished')+'|'+(x.fade||'auto')+(x.minus!=null?'|'+x.minus:'')+edgeMoreSig(x);
  edges.forEach(x=>{const ed=(e.edges||{})[pt.id+'.'+x.id];if(ed&&ed.type){const s=sigE(ed);(groups[s]=groups[s]||Object.assign({type:ed.type,size:ed.size||'',finish:ed.finish||'polished',fade:ed.fade||'auto',ids:[]},ed.minus!=null?{minus:ed.minus}:{},edgeMoreOf(ed))).ids.push(x.id);}});
  FUI.edges=FUI.edges.filter(d=>!(d.part===pt.id&&groups[sigE(d)]));
  const eOrd=FUI.eord[pt.id]||(FUI.eord[pt.id]=[]);
  const eRows=keepOrder(eOrd,Object.values(groups).concat(FUI.edges.filter(d=>d.part===pt.id).map(d=>Object.assign(d,{ids:[],draft:true}))),sigE);
  const sE=h('section',null,h('h2',{text:'Edge Finishes'}),h('div',{class:'sub',style:'margin:0 0 8px',text:'An edge is anywhere two faces meet. Choose the edge once, then tick every place it goes.'}));
  const edgeSizes=tid=>{const t=typeOf(tid,'edge'), m=t?memberOf(t.group):null;return m&&m.sizing==='sizes'&&(m.sizes||[]).length?m.sizes:null;};
  eRows.forEach((r,ri)=>{
    const setAll=fn=>{const was=sigE(r), nv=Object.assign({type:r.type,size:r.size,finish:r.finish,fade:r.fade||'auto'},r.minus!=null?{minus:r.minus}:{},edgeMoreOf(r));fn(nv);if(!edgeRule(typeOf(nv.type,'edge')))delete nv.minus;tidyMore(nv);
      if(r.draft){Object.assign(r,nv);['run','segs'].forEach(k=>{if(!(k in nv))delete r[k];});}else r.ids.forEach(id=>{const k=symKey(pt.id+'.'+id);P.edges[k]=Object.assign({},nv);});
      const at=eOrd.indexOf(was);if(at>=0&&!eOrd.includes(sigE(nv)))eOrd[at]=sigE(nv);refresh(true);};
    const sizes=edgeSizes(r.type), keys=r.ids.map(id=>pt.id+'.e_'+id);
    ap(sE,h('div',{class:'frow'},h('div',{class:'fsel'},
        h('select',{value:r.type,'aria-label':'Edge shape '+(ri+1),onchange:ev=>setAll(o=>{o.type=ev.target.value;const z=edgeSizes(o.type);o.size=z?(z.includes(o.size)?o.size:z[0]):'';})},typesFor('edge').map(t=>h('option',{value:t.id},t.name))),
        sizes?h('select',{value:sizes.includes(r.size)?r.size:sizes[0],'aria-label':'Edge size '+(ri+1),onchange:ev=>setAll(o=>{o.size=ev.target.value;})},sizes.map(z=>h('option',{value:z},sizeLabel(z)))):h('input',{type:'number',step:0.25,min:0.25,value:parseFloat(r.size)||edgeDefSize(typeOf(r.type,'edge')),title:edgeRule(typeOf(r.type,'edge'))?'How far it is set in':'Size','aria-label':'Edge size '+(ri+1),onchange:ev=>setAll(o=>{o.size=String(parseFloat(ev.target.value)||1);})}),
        h('select',{value:r.finish,'aria-label':'Edge finish '+(ri+1),onchange:ev=>setAll(o=>{o.finish=ev.target.value;})},finOpts(r.finish).map(f=>h('option',{value:f},finOf(f).name))),
        ),
      edgeRule(typeOf(r.type,'edge'))?h('label',{class:'frun'},h('span',{text:edgeRule(typeOf(r.type,'edge')).label||'Left over'}),h('input',{type:'number',step:0.25,min:0,value:r.minus!=null?+r.minus:+edgeRule(typeOf(r.type,'edge')).minus||0,'aria-label':'Edge '+(edgeRule(typeOf(r.type,'edge')).label||'left over')+' '+(ri+1),onchange:ev=>setAll(o=>{o.minus=Math.max(0,parseFloat(ev.target.value)||0);})})):null,
      (typeOf(r.type,'edge')||{}).taper?h('label',{class:'frun'},h('span',{text:'Runs out'}),h('select',{value:r.fade||'auto','aria-label':'Edge runs out '+(ri+1),onchange:ev=>setAll(o=>{o.fade=ev.target.value;})},
        [['auto','Standard: bottom of an end, middle of a top'],['lo','Bottom, left or front'],['hi','Top, right or back'],['mid','Middle']].map(([v,n2])=>h('option',{value:v},n2)))):null,
      moreControls(typeOf(r.type,'edge'),r,setAll,' '+(ri+1),cardNoRun(pt,edges,r.ids)).map(([lab,ctl])=>lab?h('label',{class:'frun'},h('span',{text:lab}),ctl):ctl),
      h('div',{class:'fhead'},h('span',{class:'fnote',text:r.ids.length?`On ${r.ids.length} ${r.ids.length===1?'edge':'edges'}`:'Tick where it goes'}),lineSum(keys),
        h('button',{class:'link',type:'button','aria-label':'Remove this edge finish',onclick:()=>{if(r.draft)FUI.edges=FUI.edges.filter(d=>d!==r);else r.ids.forEach(id=>{delete P.edges[symKey(pt.id+'.'+id)];});refresh(true);}},'Remove')),
      h('div',{class:'ticks'},edges.map(x=>{
        const locked=P.sym&&main&&x.id.split('~').includes('right'), on=r.ids.includes(x.id), k=pt.id+'.'+x.id;
        return tick(edgeTitle(pt,x.id),on,()=>{
          if(on){delete P.edges[k];if(r.ids.filter(id=>!(P.sym&&main&&id.split('~').includes('right'))).length<=1&&!r.draft)FUI.edges.push(Object.assign({part:pt.id,type:r.type,size:r.size,finish:r.finish,fade:r.fade||'auto'},r.minus!=null?{minus:r.minus}:{},edgeMoreOf(r)));}
          else{P.edges[k]=Object.assign({type:r.type,size:r.size,finish:r.finish,fade:r.fade||'auto'},r.minus!=null?{minus:r.minus}:{},edgeMoreOf(r));const c=main?cornerOfEdge(x.id):null;if(c)P.corners[c].type='corner:sharp';}
          SEL=on?null:pt.id+'.e_'+x.id; QUIET=true; refresh(true);},{disabled:locked});
      }))));
  });
  ap(sE,h('button',{type:'button',onclick:()=>{
    /* start the new card on a choice that is not already a card, so pressing Add always adds one */
    const taken=new Set(eRows.map(sigE)), cands=[], allFin=finishes(), fins=['polished','steeled','sawn'].filter(x=>visible('finish',finItem(x,allFin)));
    typesFor('edge').forEach(t=>{const z=edgeSizes(t.id);(z||['']).forEach(sz=>fins.forEach(fin=>cands.push({part:pt.id,type:t.id,size:sz,finish:fin,fade:'auto'})));});
    const z0=edgeSizes('edge:margin'), first={part:pt.id,type:'edge:margin',size:z0?z0[Math.min(2,z0.length-1)]:'',finish:'polished',fade:'auto'};
    const pick=[first].concat(cands).find(c=>!taken.has(sigE(c)));
    if(pick){FUI.edges.push(pick);refresh(true);}
  }},'Add Edge Finish'));
  ap(box,sE);

  /* 3. corners of an upright piece */
  if(pt.kind==='upright'&&main&&P.outlineMode!=='special'){
    const CN=[['tl','Top Left'],['tr','Top Right'],['bl','Bottom Left'],['br','Bottom Right']], cg={}, sigC=c=>[c.type,c.w,c.d,c.r,c.finish].join('|');
    CN.forEach(([k])=>{const c=e.corners[k], t=typeOf(c.type,'corner');if(t&&t.nodes){const s=sigC(c);(cg[s]=cg[s]||Object.assign({},c,{ids:[]})).ids.push(k);}});
    FUI.corners=FUI.corners.filter(d=>!cg[sigC(d)]);
    const cRows=keepOrder(FUI.cord,Object.values(cg).concat(FUI.corners.map(d=>Object.assign(d,{ids:[],draft:true}))),sigC);
    const sC=h('section',null,h('h2',{text:'Corners'}),h('div',{class:'sub',style:'margin:0 0 8px',text:'Checks, rounds and scotias where the top or bottom meets an end. A plain bevel or pencil round there is an edge finish, under Top / Left End and the like.'}));
    cRows.forEach((r,ri)=>{
      const t=typeOf(r.type,'corner'), mem=memberOf(t.group), sizes=mem&&mem.sizing==='sizes'&&(mem.sizes||[]).length?mem.sizes:null, cur=sizes?sizeKey(r,t,mem):'';
      const vals=o=>({type:o.type,w:o.w,d:o.d,r:o.r,finish:o.finish});
      const setAll=fn=>{const was=sigC(r), nv=vals(r);fn(nv);if(r.draft)Object.assign(r,nv);else r.ids.forEach(k=>{if(!(P.sym&&(k==='tr'||k==='br')))P.corners[k]=Object.assign({},nv);});
        const at=FUI.cord.indexOf(was);if(at>=0&&!FUI.cord.includes(sigC(nv)))FUI.cord[at]=sigC(nv);refresh(true);};
      ap(sC,h('div',{class:'frow'},h('div',{class:'fsel'},
          h('select',{value:r.type,'aria-label':'Corner shape '+(ri+1),onchange:ev=>setAll(o=>{pickCorner(o,ev.target.value);})},typesFor('corner').filter(x=>x.nodes).map(x=>h('option',{value:x.id},x.name))),
          sizes?h('select',{value:cur||sizes[0],'aria-label':'Corner size '+(ri+1),onchange:ev=>setAll(o=>{setSize(o,ev.target.value);})},sizes.map(z=>h('option',{value:z},sizeLabel(z)))):
            h('input',{type:'number',step:0.25,min:0.25,value:t.sizing==='radius'?r.r:r.w,'aria-label':'Corner size '+(ri+1),onchange:ev=>setAll(o=>{const v=parseFloat(ev.target.value)||1;o.w=v;o.d=v;o.r=v;})}),
          h('select',{value:r.finish,'aria-label':'Corner finish '+(ri+1),onchange:ev=>setAll(o=>{o.finish=ev.target.value;})},finOpts(r.finish).map(f=>h('option',{value:f},finOf(f).name))),
          ),
        h('div',{class:'fhead'},h('span',{class:'fnote',text:r.ids.length?`On ${r.ids.length} ${r.ids.length===1?'corner':'corners'}`:'Tick where it goes'}),lineSum(r.ids.map(k=>'main.c_'+k)),
          h('button',{class:'link',type:'button','aria-label':'Remove this corner',onclick:()=>{if(r.draft)FUI.corners=FUI.corners.filter(d=>d!==r);else r.ids.forEach(k=>{P.corners[k].type='corner:sharp';});refresh(true);}},'Remove')),
        h('div',{class:'ticks'},CN.map(([k,n])=>{
          const locked=P.sym&&(k==='tr'||k==='br'), on=r.ids.includes(k);
          return tick(n,on,()=>{
            if(on){P.corners[k].type='corner:sharp';if(r.ids.filter(z=>!(P.sym&&(z==='tr'||z==='br'))).length<=1&&!r.draft)FUI.corners.push(vals(r));}
            else{P.corners[k]=vals(r);delete P.edges['main.'+CORNER_EDGE[k]];}
            SEL=on?null:'main.c_'+k; QUIET=true; refresh(true);},{disabled:locked});
        }))));
    });
    ap(sC,h('button',{type:'button',onclick:()=>{const c={type:'corner:sharp',w:2,d:2,r:1,finish:'steeled'};pickCorner(c,'corner:round');FUI.corners.push(c);refresh(true);}},'Add Corner'));
    ap(box,sC);
  }
  /* 4. extras and other additions */
  tabAdds(box);
  /* keep only the section of the chosen sub-tab */
  const SUBH={faces:"Face Finishes",edges:"Edge Finishes",corners:"Corners",extras:"Extras From the Library",additions:"Additions"};
  const secs=[...box.children], want=SUBH[FSUB]||SUBH.faces;
  let keep=secs.filter(x=>{const t=x.querySelector&&x.querySelector(":scope>h2");return t&&t.textContent===want;});
  if(!keep.length){FSUB="faces";keep=secs.filter(x=>{const t=x.querySelector&&x.querySelector(":scope>h2");return t&&t.textContent===SUBH.faces;});}
  keep.forEach(x=>{const t=x.querySelector(":scope>h2");if(t)t.remove();ap(out,x);});
}
/* the finishing sub-tabs and how many choices each one has (shown as a count on the tab) */
function finishSubs(){
  const e=LAST.e, pt=LAST.parts.find(p=>p.id===PART)||LAST.parts[0], main=pt.id==="main";
  const nE=Object.keys(e.edges||{}).filter(k=>k.startsWith(pt.id+".")&&(e.edges[k]||{}).type).length;
  const nC=main&&pt.kind==="upright"&&P.outlineMode!=="special"?["tl","tr","bl","br"].filter(k=>{const t=typeOf((e.corners[k]||{}).type,"corner");return t&&t.nodes;}).length:-1;
  const nX=(P.extras||[]).length, nA=(LAST.q.lines||[]).filter(l=>l.addition).length;
  return [["faces","Faces",pt.fdefs.filter(f=>hasTag(pt,f.id)).length],["edges","Edges",nE],nC<0?null:["corners","Corners",nC],["extras","Extras",nX],["additions","Additions",nA]].filter(Boolean);
}

/* ---------- shape library: browse, filter, upload, version ---------- */
const LIB={cat:'all',set:'',tag:'',q:'',msg:''};
function thumbPts(t){
  let pts;
  if(t.nodes){
    const f=t.kind==='corner'?(p=>V(-p.x,p.y)):t.kind==='edge'?(p=>V(-p.x,p.y)):t.kind==='border'?(p=>V(p.x,p.y)):(p=>V(p.x,-p.y));
    pts=sampleNodes(t.nodes,f);
  } else {
    const pr=profileOf({profile:t.id,prof:{topNosing:2,frontNosing:3,drop:2}},10,t.gen==='rect'?8:14); pts=pr.poly.map(p=>V(p.x,-p.y)); pts.push(pts[0]);
  }
  return pts;
}
/* a border that is a band on the face (Shell Rock): a corner of the stone, the interior contour and the band between them */
function bandThumb(t,w,hh){
  const x0=w*0.16, y0=hh*0.2, x1=w*0.84, y1=hh*0.92, k=Math.min(w,hh)*0.2, rp=t.repeat!==false;
  const chips=[]; for(let i=0;i<9;i++){const x=x0+k*0.25+(x1-x0-k*0.5)*(i/8), y=y0+k*(0.3+0.4*((i*7)%5)/4);chips.push(`M${(x-3).toFixed(1)},${(y+2).toFixed(1)}l3,-4l3,4`);}
  return `<svg viewBox="0 0 ${w} ${hh}" width="${w}" height="${hh}" aria-hidden="true"><path d="M${x0},${y1}V${y0}H${x1}V${y1}H${x1-k}V${y0+k}H${x0+k}V${y1}Z" fill="var(--mb-100)" stroke="none"/><path d="${chips.join('')}" fill="none" stroke="var(--grid)" stroke-width="1.5" stroke-linejoin="round"/><path d="M${x0},${y1}V${y0}H${x1}V${y1}" fill="none" stroke="var(--pen)" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"${rp?' stroke-dasharray="7 3"':''}/><path d="M${x0+k},${y1}V${y0+k}H${x1-k}V${y1}" fill="none" stroke="var(--pen)" stroke-width="1.5" stroke-linejoin="round" stroke-linecap="round"/></svg>`;
}
function thumb(t,w,hh){
  if(t.kind==='border'&&t.band&&t.repeat===false) return bandThumb(t,w,hh);
  const pts=thumbPts(t), xs=pts.map(p=>p.x), ys=pts.map(p=>p.y);
  let x0=Math.min(...xs),x1=Math.max(...xs),y0=Math.min(...ys),y1=Math.max(...ys);
  if(t.kind==='top'){y1=Math.max(y1,0);} if(t.kind==='side'){x0=Math.min(x0,-0.6);x1=Math.max(x1,0.6);}
  const bw=Math.max(x1-x0,0.05), bh=Math.max(y1-y0,0.05), pad=8, sc=Math.min((w-pad*2)/bw,(hh-pad*2)/bh);
  const ox=(w-bw*sc)/2-x0*sc, oy=(hh-bh*sc)/2-y0*sc, P3=p=>`${(p.x*sc+ox).toFixed(1)},${(p.y*sc+oy).toFixed(1)}`;
  const closed=t.kind==='extra'||t.kind==='outline'||!t.nodes;
  let guide='';
  if(t.kind==='corner') guide=`<path d="M${P3(V(-1.25,0))}L${P3(V(0,0))}L${P3(V(0,1.25))}" fill="none" stroke="var(--grid)" stroke-width="2"/>`;
  if(t.kind==='edge') guide=`<path d="M${P3(V(-1.3,0))}L${P3(V(0,0))}L${P3(V(0,1.3))}" fill="none" stroke="var(--grid)" stroke-width="2"/>`;
  return `<svg viewBox="0 0 ${w} ${hh}" width="${w}" height="${hh}" aria-hidden="true">${guide}<path d="M${pts.map(P3).join('L')}${closed?'Z':''}" fill="${closed?'var(--mb-100)':'none'}" stroke="var(--pen)" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/></svg>`;
}
/* Phase 2 (owner, 2026-12-12: "hard to start from scratch"): the ready shapes the editor's "Start from" gallery offers for a
   kind — the built-ins and the shop's own shapes of that kind that can seed a new drawing (end profiles include the shaped-end
   gens). Each is loaded into the editor as a starting point, then dimensioned. */
function edTemplates(kind){
  const ok=t=>t&&t.kind===kind&&t.nodes&&t.nodes.length>1, seen=new Set(), out=[];
  stdTypes().filter(ok).concat(latestCustom().filter(ok)).forEach(t=>{if(!seen.has(t.id)){seen.add(t.id);out.push(t);}});
  return out;
}
/* owner decision, 2026-12-10 ("not then allowing engraving"): a new tablet's Top is Rock Pitch, and rock is never engraved,
   so every slope of a ridge or apex top picked on it was locked. When the user PICKS a top that slopes to the front and
   back (the tiles, the drop-down, Use in the Library, Use on This Piece in the editor) and the Top still has the item
   type's standard finish and that is rock, the Top is set to Polished, and a note says so. A finish the user chose is
   never changed, and nothing is changed for any other top.
   owner, 2026-12-10: and when the user then goes back to a top that does not slope that way, the Top gets back the
   finish it had, with a note. The Polished Top, billed as finishing, used to stay on the quote for a top the user never
   chose to polish. P.topAuto: this rule set the Top's finish (was: what it had been). It is dropped as soon as the user
   picks a finish for the Top (setFace, Reset to Standard), so a finish the user chose is still never changed. */
function topPicked(id){
  const t=typeOf(id,'top'), it=itemOf(P.itemType); if(!t||t.id!==id) return false;
  const std=(it.std||STD_UP).top, st=P.faces['main.top'];
  if(!t.crown||it.family!=='upright'){
    if(P.topAuto){
      const was=P.topAuto.was; delete P.topAuto;
      if(st&&st.finish==='polished'&&st.billing==='finishing'){
        P.faces['main.top']=was?clone(was):{finish:std,billing:'granite'};
        SBHost.note('The Top has the finish it had before again. It was made Polished only for the top that slopes to the front and back.');
      }
    }
    return false;
  }
  if(lookOf(std)!=='rock'||(st&&(st.finish!==std||st.billing==='finishing'))) return false;
  P.topAuto={was:st?clone(st):null};
  P.faces['main.top']={finish:'polished',billing:'finishing'};
  SBHost.note('The Top is now Polished, so the slopes of this top can be engraved (Rock Pitch is never engraved). Change it under Finishing.');
  return true;
}
function pickTop(id){P.top=id;topPicked(id);}
function applyShape(t){
  if(t&&t.kind==='model') return useModel(t);   // owner, 2026-12-10: a model is a stone of its own
  const it=itemOf(P.itemType), up=it.family==='upright'; let ok=true;
  if(!forItem(t,P.itemType)){LIB.msg=`${t.name} is not set up for a ${it.name.toLowerCase()}. An admin can change that under Details, in Applicable To.`;refresh(true);return;}
  if(t.kind==='top'&&up){P.outlineMode='built';pickTop(t.id);if(t.def&&t.def.rise)P.rise=t.def.rise;else if(!(P.rise>0))P.rise=4;}
  else if(t.kind==='top'&&it.family==='profile'&&['slant','bevel'].includes(typeOf(P.profile,'profile').gen)){P.top=t.id;P.rise=t.def&&t.def.rise?Math.min(t.def.rise,P.dims.height/2):(P.rise>0?P.rise:3);}
  else if(t.kind==='side'&&up){const tk=fits(t,'left')?'leftType':'rightType';P.outlineMode='built';if(tk==='rightType')P.sym=false;P[tk]=t.id;if(t.def&&t.def.amt)P[tk==='leftType'?'leftAmt':'rightAmt']=t.def.amt;}
  else if(t.kind==='corner'&&up){const ck=['tl','tr','bl','br'].find(c=>fits(t,c))||'tl';P.outlineMode='built';if(ck==='tr'||ck==='br')P.sym=false;pickCorner(P.corners[ck],t.id);}
  else if(t.kind==='outline'&&up){P.outlineMode='special';P.outline=t.id;}
  else if(t.kind==='border'&&up){P.border=newBorder(t.id,P.border);}
  else if(t.kind==='profile'&&it.family==='profile'&&!it.fixedProfile){P.profile=t.id;}
  else if(t.kind==='extra'&&up){addExtra(t);}
  else if(t.kind==='edge'){
    /* an edge is put on the piece in Edge Finishes: start a card for it there, then the user ticks where it goes */
    const m=memberOf(t.group), z=m&&m.sizing==='sizes'&&(m.sizes||[]).length?m.sizes:null;
    if(!FUI.edges.some(d=>d.part==='main'&&d.type===t.id)) FUI.edges.push({part:'main',type:t.id,size:z?z[0]:'',finish:'polished',fade:'auto'});
  }
  else ok=false;
  if(ok){PAGE='builder';if(t.kind==='extra')openWin('finish','extras');else if(t.kind==='edge')openWin('finish','edges');else openWin('shape');}
  LIB.msg=ok?(t.kind==='edge'?`${t.name} is ready under Edge Finishes. Tick every edge it goes on.`:`${t.name} is now on the piece.`):`${t.name} does not fit a ${it.name.toLowerCase()}.`;
  refresh(true);
}
function addExtra(t){
  const m=LAST.parts[0], d=(t.def&&t.def.w)?t.def:{w:8,h:8}, ex={uid:Date.now().toString(36)+Math.random().toString(36).slice(2,5),type:t.id,x:m.dims.length/2,y:m.dims.height/2,w:d.w,h:d.h||d.w};
  if(!P.extras) P.extras=[]; P.extras.push(ex); if(m.kind==='upright') placeExtra(ex,t,m);
}
function shapeLibrary(box,manage){
  if(LIB.cat==='model') return modelLibrary(box,manage);   // owner, 2026-12-10: the Models tab
  const all=stdTypes().filter(t=>(t.nodes||t.gen)&&(manage||visible('shape',t))).concat(latestCustom().filter(t=>t.kind!=='model'));
  const inCat=all.filter(t=>LIB.cat==='all'||catOf(t)===LIB.cat);
  const sets=[...new Set(inCat.map(setOf))].sort(), tags=[...new Set(inCat.flatMap(t=>t.tags||[]))].sort(), q=LIB.q.trim().toLowerCase();
  if(LIB.set&&!sets.includes(LIB.set)) LIB.set=''; if(LIB.tag&&!tags.includes(LIB.tag)) LIB.tag='';
  const list=inCat.filter(t=>(!LIB.set||setOf(t)===LIB.set)&&(!LIB.tag||(t.tags||[]).includes(LIB.tag))&&(!q||(t.name+' '+(t.tags||[]).join(' ')).toLowerCase().includes(q)));
  const kinds=LIB.cat==='edge'?['edge','profile']:[LIB.cat];
  const s=h('section',null,
    h('div',{class:'tools'},
      h('input',{type:'text',class:'search',value:LIB.q,placeholder:'Search by name or tag','aria-label':'Search shapes',oninput:ev=>{LIB.q=ev.target.value;},onchange:()=>refresh(true)}),
      sets.length>1?selI([['','All groups']].concat(sets.map(x=>[x,x])),()=>LIB.set,v=>LIB.set=v,{label:'Group'}):null,
      tags.length?selI([['','All tags']].concat(tags.map(x=>[x,x])),()=>LIB.tag,v=>LIB.tag=v,{label:'Tag'}):null,
      h('span',{class:'grow'}),
      manage?[h('button',{type:'button',class:'primary',onclick:()=>openUpload(kinds[0])},'Upload DXF or SVG'),
        kinds.length>1?h('select',{id:'newKind','aria-label':'New shape category'},kinds.map(k=>h('option',{value:k},KIND_ONE[k]))):null,
        h('button',{type:'button',onclick:()=>{const k=kinds.length>1?$('#newKind').value:kinds[0],back=PAGE;PAGE='builder';refresh(true);setTimeout(()=>openEditor({kind:k,back}),60);}},'Draw New')]:null),
    LIB.msg?h('div',{class:'sub',style:'margin:0 0 10px;color:var(--heading)',text:LIB.msg}):null);
  const grid=h('div',{class:'lgrid'});
  list.forEach(t=>{
    const mem=memberOf(t.group), th=h('div',{class:'lthumb'}); th.innerHTML=thumb(t,150,84);
    const older=t.builtIn?0:customTypes().filter(x=>x.lineage===t.lineage&&x.id!==t.id).length, hid=t.builtIn&&hiddenOf('shape',t);
    /* Edit: the points editor; a true-arc corner (round, scotia) and an end profile are made from rules, not points, so Edit opens Details */
    /* a border that is only a band (Shell Rock) has no line to draw either */
    const bandOnly=t.kind==='border'&&t.repeat===false, pts=!!(t.nodes&&!t.geo&&!t.gen)&&!bandOnly, edit=asCopy=>{const back=PAGE;PAGE='builder';refresh(true);setTimeout(()=>openEditor({kind:t.kind,typeId:t.id,asCopy,back}),60);};
    ap(grid,h('div',{class:'lcard'},th,
      h('strong',{text:t.name}),
      h('small',{text:`${t.kind==='profile'?'End profile':KIND_ONE[t.kind]} · ${setOf(t)}`}),
      h('small',{text:mem?mem.name:(t.kind==='side'||t.gen?'Included':'Priced in DeepCarve')}),
      t.builtIn?null:h('small',{text:'For: '+applText(t)}),
      h('div',{class:'ltags'},t.kind==='top'&&t.crown?h('span',{class:'pill inc',title:'This top also slopes to the front and back. It has a front profile and a side profile.',text:'Four slopes'}):null,t.builtIn?(t.changed&&manage?stat('Changed','amber','The shop changed this standard shape'):h('span',{class:'pill inc',text:'Standard'})):h('span',{class:'pill inc',text:'v'+t.ver+(older?` · ${older} older`:'')}),hid?stat('Hidden','','Not offered in the Library or the builder'):null,(t.tags||[]).map(g=>h('span',{class:'pill inc',text:g}))),
      h('div',{class:'lacts'},
        h('button',{class:'link',type:'button',onclick:()=>applyShape(t)},'Use'),
        manage?h('button',{class:'link',type:'button',onclick:()=>pts?edit(false):openDetails(t)},'Edit'):null,
        manage&&pts?h('button',{class:'link',type:'button',onclick:()=>openDetails(t)},'Details'):null,
        manage&&t.nodes&&!bandOnly?h('button',{class:'link',type:'button',onclick:()=>edit(true)},'Copy and edit'):null,
        manage&&t.builtIn&&t.changed?h('button',{class:'link',type:'button',onclick:()=>backToStd('shape',t.id,t.name)},'Back to standard'):null,
        manage&&t.builtIn&&canHide('shape',t.id)?h('button',{class:'link',type:'button',onclick:()=>setHidden('shape',t.id,!hid,t.hidden)},hid?'Show':'Hide'):null,
        manage&&!t.builtIn?h('button',{class:'link',type:'button',onclick:async()=>{if(!await askYes(older?`Delete version ${t.ver} of “${t.name}”? The version before it is offered again in its place. Pieces already saved with it keep their shape.`:`Delete “${t.name}”? It is removed for every PC. Pieces already saved with it keep their shape.`))return;try{await storeDel('types',t.id.slice(2));}catch(err){sayErr(err,'This shape could not be deleted.');}refresh(true);}},'Delete'):null)));
  });
  ap(s,list.length?grid:h('div',{class:'sub',text:'No shapes match these filters.'}));
  ap(box,s);
}
const DRAWN={side:[['right','Right side'],['left','Left side']],corner:[['tr','Top right'],['tl','Top left'],['br','Bottom right'],['bl','Bottom left']],top:[['','Either way'],['left','High side on the left'],['right','High side on the right']]};
const APPL={side:[['left','Left side'],['right','Right side']],corner:[['tl','Top left'],['tr','Top right'],['bl','Bottom left'],['br','Bottom right']]};
function openDetails(t){
  /* no finishing type starts as none (not the first one listed), shown the way the Library card shows it */
  const gopts=groupsFor(t.kind,t.group).map(o=>o[0]===''&&(t.kind==='side'||t.gen)?['','Included']:o);
  const f=[{k:'name',label:'Name'},{k:'set',label:'Group'},{k:'tagText',label:'Tags (commas)'},{k:'group',label:'Finishing Type',opts:gopts}];
  if(DRAWN[t.kind]) f.push({k:'drawnFor',label:'Drawn For',opts:DRAWN[t.kind]});
  f.push({k:'items',label:'Applicable To',pick:itemsFor(t.kind),all:'All item types'});
  if(APPL[t.kind]) f.push({k:'appl',label:'Fits On',multi:APPL[t.kind]});
  if(t.kind!=='extra'&&t.kind!=='edge'&&t.kind!=='profile') f.push({k:'flipText',label:'Can Be Flipped',opts:[['yes','Yes'],['no','No']]});
  if(t.kind==='top') f.push({k:'d_rise',label:'Drawn Rise',num:true});
  /* a top that slopes to the front and back says so (its two profiles are drawn under Edit) */
  if(t.kind==='top'&&t.crown) f.push({k:'crownNote',label:'Slopes',note:'Four slopes: this top also slopes to the front and back. Its front profile and its side profile are drawn under Edit.'});
  if(t.kind==='side') f.push({k:'d_amt',label:'Drawn Amount',num:true});
  if(['corner','extra','edge'].includes(t.kind)) f.push({k:'d_w',label:'Drawn Width',num:true},{k:'d_h',label:t.kind==='corner'?'Drawn Depth':'Drawn Height',num:true});
  if(t.kind==='extra') f.push({k:'place',label:'Placement',opts:[['any','Anywhere on the face'],['inset','A set distance in from the edge'],['edge','On an edge only'],['corner','On a corner only']]},{k:'inset',label:'Distance From Edge',num:true},
    {k:'depth',label:'Depth',opts:[['through','Cut all the way through'],['recess','Recessed'],['surface','Surface only']]},{k:'recess',label:'Recess Depth',num:true});
  const d=t.def||{}, init=Object.assign({},t,{group:t.group||'',items:t.items||[],set:setOf(t),tagText:(t.tags||[]).join(', '),flipText:t.flip===false?'no':'yes',appl:t.appl||(APPL[t.kind]||[]).map(o=>o[0]),d_rise:d.rise||'',d_amt:d.amt||'',d_w:d.w||'',d_h:d.h||d.d||''});
  openForm('Shape Details',f,init,async v=>{
    /* the drawn height goes in the key the shape already has (a corner reads d, then h; the others h). Adding the other key
       would make a standard shape's def differ from the shipped one when nothing was changed. */
    const def=Object.assign({},t.def), od=t.def||{}; if(v.d_rise)def.rise=+v.d_rise; if(v.d_amt)def.amt=+v.d_amt; if(v.d_w)def.w=+v.d_w;
    if(v.d_h){const hk=['h','d'].filter(k=>k in od);(hk.length?hk:[t.kind==='corner'?'d':'h']).forEach(k=>{def[k]=+v.d_h;});}
    const nt=Object.assign({},t,{name:String(v.name).trim(),set:String(v.set||'').trim(),tags:String(v.tagText||'').split(',').map(x=>x.trim()).filter(Boolean),group:v.group||'',
      drawnFor:v.drawnFor||'',appl:Array.isArray(v.appl)?v.appl:[],items:Array.isArray(v.items)?v.items:[],flip:v.flipText!=='no',def,place:v.place||t.place,inset:+v.inset||0,depth:v.depth||t.depth,recess:+v.recess||0});
    /* a standard shape is changed in place for the whole shop (a shape record in defs); a shop shape's own file is updated */
    if(t.builtIn) await saveStdShape(t.id,nt,false); else await storeSet('types',t.id.slice(2),encodeType(nt));
    LIB.msg=`“${nt.name}” was updated for every PC.`;
  },'Update');
}
/* a standard shape changed in place: defs record shape_<id>. Its points are kept only once they were edited (points). */
/* The shared folder is read again first, so points another PC edited are not lost to a stale copy here. Only the fields
   that differ from the shipped shape are kept (stdMerge keeps the shipped value of a field the record does not have). */
/* two node lists hold the same points (to the editor's 4 decimals) */
function sameNodes(a,b){
  const e=x=>encodeType({nodes:x||[]}).nodes, A=e(a), B=e(b), q=v=>v==null?null:Math.round(v*1e4), hd=x=>x?[q(x.dx),q(x.dy)]:null;
  return A.length>=2&&A.length===B.length&&A.every((n,i)=>{const m=B[i];return q(n.x)===q(m.x)&&q(n.y)===q(m.y)&&n.s===m.s&&JSON.stringify(hd(n.hi))===JSON.stringify(hd(m.hi))&&JSON.stringify(hd(n.ho))===JSON.stringify(hd(m.ho));});
}
async function saveStdShape(id,t,points){
  if(SBHost.inHost) await storeLoad('defs');
  const old=defsRec('shape',id), rec=stdShapeRec(id,t,points,old);
  if(!rec){if(old)await storeDelRecs('shape',id);return;}
  await storeSet('defs','shape_'+id,rec);
}
/* the defs record of standard shape id changed to t (old: the record the folder has now), or null when nothing differs
   from the shipped shape and there is nothing to keep */
function stdShapeRec(id,t,points,old){
  const b=BUILTIN.find(x=>x.id===id);
  /* points saved from the editor that are still the shipped ones are not kept (an older points record goes too), so a
     later DeepCarve fix to them still comes through */
  const shipped=!!points&&!!b&&sameNodes(t.nodes,b.nodes);
  const keep=!shipped&&(!!points||!!(old&&old.points));
  const rec=Object.assign(encodeType(Object.assign({},t,{nodes:keep&&t.nodes?t.nodes:[]})),{cat:'shape',rid:id,points:keep});
  delete rec.lineage; delete rec.ver; delete rec.status; delete rec.kind;
  /* a Details update keeps the points as the folder has them now (another PC may have edited them since this one read them) */
  if(!points&&keep&&Array.isArray(old.nodes)&&old.nodes.length>=2) rec.nodes=clone(old.nodes);
  if(!keep) delete rec.nodes;
  /* the group shown for a shape with none (setOf) counts as the shipped one */
  if(b){const be=Object.assign(encodeType(b),{set:b.set||setOf(b)});
    /* the Details form shows every slot for no Fits On list, and its first Drawn For for none: those count as the shipped value */
    const all=(APPL[b.kind]||[]).map(o=>o[0]), first=DRAWN[b.kind]?DRAWN[b.kind][0][0]:'';
    const nm={set:x=>x||be.set,appl:a=>Array.isArray(a)&&all.length&&a.length===all.length&&all.every(x=>a.includes(x))?[]:(a||[]),drawnFor:x=>x||first};
    /* nothing differs from the shipped shape: there is nothing to keep */
    if(!diffFromShipped(rec,k=>be[k],{keys:STD_KEYS,norm:nm})&&!keep) return null;}
  return rec;
}

/* ---------- reading DXF and SVG: in shapebuilder/sb-import.js (SB.makeImport), moved there unchanged on 2026-12-07 ---------- */
const {openUpload}=window.SB.makeImport({
  $,h,ap,V,add,sub,mul,lerp,dist,norm,clone,catOf,SET_DEFAULT,reversePath,sampleNodes,errText,storeSet,encodeType,jobTypes,itemsFor,memberOf,
  groupsFor,MAXDIM,newPiece,eff,buildParts,ensureFaces,fmtIn,drawFront,refresh,row,sizeLabel,multiPick,LIB,DRAWN,APPL,LIVE});

/* =====================================================================================================
   ENGRAVING: which faces may be engraved, and the SVG of every face laid flat for the design tool
   ===================================================================================================== */

/* ---------- rules ----------
   Order, most important first:
   1. Rock Pitch is never engravable.          2. An exemption for the face's finish turns engraving on.
   3. A no-engraving rule for the finish.       4. A no-engraving rule for the item type and face.
   5. Otherwise the face is engravable.                                                                 */
const ENG_FACES=[['front','Front'],['back','Back'],['top','Top'],['left','Left End'],['right','Right End'],['bottom','Bottom'],['face','Slant Face'],['topNosing','Top Nosing'],['frontNosing','Front Nosing']];
/* the faces of an item type that are not to be engraved. Until an item type is saved with its own choices, the bottom is off. */
function noEngraveOf(it){
  if(Array.isArray(it.noEngrave)) return it.noEngrave;
  return ['bottom'].concat(engraveRules().off.filter(o=>o.item==='*'||o.item===it.id).flatMap(o=>o.faces));
}
/* { off, offFinish, exempt }: one file per rule since 2026-12-07 (sb-rules.js); each rule carries rec, its file name */
function engraveRules(){return RULES.current();}
/* one rule added, changed or removed (only that rule's file is written), then the old single file is written again */
async function engraveRuleDo(fn,fail){try{await fn();}catch(err){sayErr(err,fail);}refresh(true);}
const engShapes=()=>[['*','Any surface'],['face','A face']].concat(allTypes('edge').map(t=>[t.id,t.name+' (edge)']),[['corner','A corner (check, round, scotia)']]);
const engShapeName=id=>{const f=engShapes().find(x=>x[0]===id);return f?f[1]:'A surface no longer in the library';};
const engFinishName=id=>id==='*'?'any finish':finOf(id).name;
const engSelText=s=>{const fin=s.finish==='*'?'':finOf(s.finish).name+' ', t=s.shape==='*'?'surfaces':s.shape==='face'?'faces':s.shape==='corner'?'corners':engShapeName(s.shape).replace(' (edge)','')+' edges';return s.shape==='*'&&s.finish==='*'?'every surface':fin+t;};
/* f: {item, faces:[face ids it touches], shape:'face'|edge type id|'corner', finish, look} */
function engravable(f){
  /* owner, 2026-12-10: a slope of a ridge or apex top has the Top's finish, and a new tablet's Top is Rock Pitch: say so,
     and what to do about it, so "Locked" on every slope is not a riddle */
  if(f.look==='rock') return {ok:false,why:f.key&&crownName(String(f.key).split('.').pop())?'Rock Pitch is never engraved, and the Top is Rock Pitch. Give the Top another finish (Finishing) to engrave this slope':'Rock Pitch is never engraved'};
  const R=engraveRules(), hit=s=>(s.shape==='*'||s.shape===f.shape)&&(s.finish==='*'||s.finish===f.finish);
  const ex=R.exempt.find(hit); if(ex) return {ok:true,why:'Allowed by the exemption for '+engSelText(ex)};
  const of=R.offFinish.find(hit); if(of) return {ok:false,why:'Engraving is off for '+engSelText(of)};
  /* the item type says which of its own faces can be engraved */
  /* owner, 2026-12-10: a model's part also answers to its template's id ('door.front' is every door's front) */
  const it=itemOf(f.item), off=noEngraveOf(it), hitFace=f.faces.find(x=>off.includes(x)||off.includes((f.partId||'main')+'.'+x)||(!!f.tid&&off.includes(f.tid+'.'+x)));
  if(hitFace){const fd=itemFaceDefs(it).find(d=>d.id===hitFace);return {ok:false,why:`Engraving is off for the ${(fd?fd.label:hitFace).toLowerCase()} of a ${it.name.toLowerCase()}`};}
  return {ok:true,why:''};
}
/* what the rules need to know about any surface, from its key */
function surfaceInfo(e,pt,tag){
  const key=pt.id+'.'+tag;
  if(tag.startsWith('e_')){const sn=tag.split('#')[1], ids=tag.slice(2).split('#')[0].split('~'), ed=edgeGet(e,pt,ids[0],ids[1]);
    /* a segment of the profile (owner, 2026-12-10): the edge's shape in the segment's own finish */
    if(ed&&sn){const f=segFinish(e,pt.id,ed.id,+sn);return {key,name:edgeTitle(pt,ed.id)+' Edge, Segment '+sn,shape:ed.t.id,shapeName:ed.t.name,finish:f,look:lookOf(f),faces:ids};}
    if(ed) return {key,name:edgeTitle(pt,ed.id)+' Edge',shape:ed.t.id,shapeName:ed.t.name,finish:ed.fin,look:ed.look,faces:ids};
    const st=faceState(e,pt.id+'.'+ids[0]);return {key,name:edgeTitle(pt,tag.slice(2))+' Edge',shape:'face',shapeName:'Face',finish:st.finish,look:lookOf(st.finish),faces:ids};}
  /* a border's band (Shell Rock): its own surface in the band's finish. Rock Pitch is never engraved */
  if(tag.startsWith('b_')){const B=borderOf(e), fin=bandFinish(e);
    /* a border's margin (Scalloped): an edge of its own profile, so the engraving rules of that edge and its finish apply */
    if(B&&!B.band&&B.margin) return {key,name:B.t.name+' Border Margin',shape:B.margin.t.id,shapeName:B.margin.t.name,finish:fin,look:lookOf(fin),faces:[tag.slice(2)]};
    return {key,name:(B?B.t.name+' ':'')+'Border',shape:B?B.t.id:'border',shapeName:B?B.t.name:'Border',finish:fin,look:lookOf(fin),faces:[tag.slice(2)]};}
  if(tag.startsWith('a_')){const a=(e.additions||[]).find(x=>x.uid===tag.slice(2)), d=a&&addDef(a), fin=addFinish(a);
    return {key,name:d?d.name:'Addition',shape:d?d.id:'addition',shapeName:d?d.name:'Addition',finish:fin,look:lookOf(fin),faces:[]};}
  if(tag.startsWith('c_')){const k=tag.slice(2), c=e.corners[k]||{}, t=typeOf(c.type,'corner');
    return {key,name:({tl:'Top / Left End',tr:'Top / Right End',bl:'Bottom / Left End',br:'Bottom / Right End'})[k]+' Corner',shape:'corner',shapeName:(t&&t.name)||'Corner',finish:c.finish||'sawn',look:lookOf(c.finish||'sawn'),faces:(CORNER_EDGE[k]||'top~left').split('~')};}
  /* a slope of a ridge or apex top: the Top's finish, and the Top's engraving rules */
  if(crownName(tag)){const ts=faceState(e,key);return {key,name:crownName(tag),shape:'face',shapeName:'Face',finish:ts.finish,look:lookOf(ts.finish),faces:['top']};}
  const st=faceState(e,key), wing=tag==='wingL'||tag==='wingR';
  return {key,name:faceLabel(pt,tag),shape:'face',shapeName:'Face',finish:st.finish,look:lookOf(st.finish),faces:[wing?'front':tag]};
}
function engraveForKey(e,parts,key){
  const [pid,tag]=key.split('.'), pt=parts.find(p=>p.id===pid); if(!pt||!tag) return null;
  return engravable(Object.assign({item:e.itemType,partId:pt.id,tid:pt.tid||null},surfaceInfo(e,pt,tag)));
}

/* ---------- laying a surface flat: in shapebuilder/sb-flatten.js (SB.makeFlatten), moved there unchanged on 2026-12-07 ---------- */
const {flatStrip,facetsOf}=window.SB.makeFlatten({
  V,add,sub,mul,dist,norm,itemOf,joinPts,edgeTitle,capRing,ringCurve,engravable,surfaceInfo,layoutFacet});

/* ---------- the SVG ---------- */
const polyArea=p=>{let a=0;for(let i=0;i<p.length;i++){const q=p[(i+1)%p.length];a+=p[i].x*q.y-q.x*p[i].y;}return a/2;};
/* the outline moved in from its edge by dist (holes are moved out by the same amount). Empty when the face is too small. */
function insetShape(shape,dd){
  const ccw=p=>polyArea(p)>=0?p:p.slice().reverse(), ring=(p,w)=>{const r=[{p:p.concat([p[0]]),w,tag:''}];insetRing(r);return r[0].inner.slice(0,-1);};
  const outer=ccw(shape.poly), a0=Math.abs(polyArea(outer)), inn=ring(outer,dd), a1=polyArea(inn);
  let xs=outer.map(p=>p.x), ys=outer.map(p=>p.y); if(Math.max(...xs)-Math.min(...xs)<=2*dd+1e-6||Math.max(...ys)-Math.min(...ys)<=2*dd+1e-6) return null;
  if(!(a1>0)||a1>=a0) return null;
  return {poly:inn,holes:(shape.holes||[]).map(hh=>ring(ccw(hh).slice().reverse(),dd))};
}
const svgEsc=s=>String(s).replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;');
const idSlug=s=>slug(String(s))||'face';
const inch=v=>{const r=Math.round(v*100)/100;return String(r);};
function facesSVG(e,parts,o){
  const facets=facetsAll(e,parts), GAP=3, LABEL=2.2, MAXW=Math.max(60,...facets.map(f=>0)), used={}, rows=[];
  /* owner, 2026-12-08: the Engravable switch of each face (piece JSON engraveOff, by the piece's own face key). Off: the face is
     not brought into the artboard as its own page or linked face (engraveOff true), though it still shows on the assembled
     stone and in 3D. engrave: the face can be engraved by the rules (ok) and is switched on. */
  /* owner, 2026-12-10: a new piece has only its primary face checked (primaryFaceKey, faceOffBy); primary marks that face */
  const prim=primaryFaceKeys(itemOf(e&&e.itemType),e&&e.profile,facets,(md=>md?md.t.primary:null)(modelOfPiece(e)));
  facets.forEach(f=>{f.primary=prim.includes(f.key);f.engraveOff=faceOffBy(e,f.key,prim);f.engrave=!!f.ok&&!f.engraveOff;});
  /* place each face's shapes side by side, then the faces in rows. o.part: the name of the piece of an assembly these faces
     are on ("Die", "Base"; facesSVGAll), so every face's name, id and file say which piece it is on */
  facets.forEach(f=>{
    if(o&&o.part) f.part=o.part+(f.part?', '+f.part:'');
    let id=idSlug(f.itemName+(f.part?'-'+f.part:'')+'-'+f.name.replace(/ Edge$| Corner$/,m=>m.toLowerCase())); if(used[id]){used[id]++;id+='-'+used[id];}else used[id]=1; f.id=id;
  });
  const wide=Math.max(120,...facets.map(f=>f.w*2.4)); let cx=GAP, cy=GAP, rh=0, W=0;
  /* a narrow face still gets room for its label */
  const labelOf=f=>`${f.itemName}${f.part?', '+f.part:''}, ${f.name}, ${finOf(f.finish).name} · ${inch(f.w)}" × ${inch(f.h)}"`+(f.ok?'':' · no engraving');
  facets.forEach(f=>{f.label=labelOf(f);const cell=Math.max(f.w,f.label.length*0.56);if(cx>GAP&&cx+cell>wide+GAP){cx=GAP;cy+=rh+LABEL+GAP;rh=0;}f.x=cx;f.y=cy+LABEL;cx+=cell+GAP;rh=Math.max(rh,f.h);W=Math.max(W,f.x+cell+GAP);});
  const Ht=cy+LABEL+rh+GAP;
  const pathOf=(sh,ox,hh)=>{const ring=p=>'M'+p.map(q=>inch(ox+q.x)+' '+inch(hh-q.y)).join('L')+'Z';return ring(sh.poly)+(sh.holes||[]).map(ring).join('');};
  let body='', labels='';
  /* every face an addition touches loses that part of its engravable area */
  const cuts={}; marksOf(e,parts,facets).forEach(m=>{if(m.d.cut===false)return;(cuts[m.f.key]=cuts[m.f.key]||[]).push({d:m.d,cut:m.polys});(m.near||[]).forEach(x=>{(cuts[x.f.key]=cuts[x.f.key]||[]).push({d:m.d,cut:[x.poly]});});});
  const NS='xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape"';
  const stem=idSlug(itemOf(e.itemType).name)+'-'+[e.dims.length,e.dims.width,e.dims.height].map(inch).join('x'), pre=idSlug(itemOf(e.itemType).name)+'-';
  /* one face: its group, holding the engravable layer, the non-engravable layer (only when the face has a non-engravable area) and the two unseen margin layers */
  const group=(f,gx,gy)=>{
    const fin=finOf(f.finish), title=`${f.itemName}${f.part?', '+f.part:''}, ${f.name}, ${fin.name}`;
    const mk=cuts[f.key]||[], cutD=mk.map(m=>m.cut.map(pl=>pathOf({poly:pl},0,f.h)).join('')).join('');
    const main=`<path id="${f.id}-face" data-kind="face" d="${f.items.map(o=>pathOf(o.sh,o.x,f.h)).join('')}${f.ok?cutD:''}" fill-rule="evenodd"/>`;
    const holes=f.items.map(o=>(o.sh.holes||[]).map(hh=>`<path data-kind="cut-out" d="${pathOf({poly:hh},o.x,f.h)}"/>`).join('')).join('')
      +mk.map(m=>`<path data-kind="addition" data-addition="${svgEsc(m.d.name)}" d="${m.cut.map(pl=>pathOf({poly:pl},0,f.h)).join('')}"/>`).join('');
    const margin=mg=>{const dd=f.items.map(o=>{const sh2=insetShape(o.sh,mg);return sh2?pathOf(sh2,o.x,f.h):'';}).join('');
      return `<g id="${f.id}-margin-${String(mg).replace('.','-')}in" class="margin" data-layer="margin" data-name="${svgEsc(mg+'" Margin')}" data-margin-in="${mg}" inkscape:label="${svgEsc(mg+'" Margin')}" inkscape:groupmode="layer" fill="none" stroke="none"><title>${svgEsc(mg+'" Margin')}</title>${dd?`<path d="${dd}" fill-rule="evenodd"/>`:''}</g>`;};
    return `<g id="${f.id}" data-item="${svgEsc(f.itemName)}"${f.part?` data-part="${svgEsc(f.part)}"`:''} data-face="${svgEsc(f.name)}" data-surface="${svgEsc(f.shape==='face'?'face':f.shape==='corner'?'corner':'edge')}" data-shape="${svgEsc(f.shapeName)}" data-finish="${svgEsc(f.finish)}" data-finish-name="${svgEsc(fin.name)}" data-engravable="${f.ok}"${f.why?` data-reason="${svgEsc(f.why)}"`:''} data-width-in="${inch(f.w)}" data-height-in="${inch(f.h)}"${f.meta&&f.meta.flat-f.meta.straight>0.005?` data-straight-length-in="${inch(f.meta.straight)}" data-flat-length-in="${inch(f.meta.flat)}"`:''}${gx||gy?` transform="translate(${inch(gx)} ${inch(gy)})"`:''}><title>${svgEsc(title)}</title>`
      +`<g id="${f.id}-engravable" class="engravable" data-layer="engravable" inkscape:label="engravable" fill="#f6f2ea" stroke="#1f2a33" stroke-width="0.04">${f.ok?main:''}</g>`
      +(f.ok&&!holes?'':`<g id="${f.id}-non-engravable" class="non-engravable" data-layer="non-engravable" data-locked="true" inkscape:label="non-engravable" fill="#c9cdd1" stroke="#6b747c" stroke-width="0.04">${f.ok?'':main}${holes}</g>`)
      +margin(0.5)+margin(1)+`</g>`;
  };
  facets.forEach(f=>{
    body+=group(f,f.x,f.y);
    labels+=`<text x="${inch(f.x)}" y="${inch(f.y-0.7)}">${svgEsc(f.label)}</text>`;
    /* its own file: the page is exactly the size of the face, with the face at the top left */
    f.fileName=stem+'-'+(f.id.startsWith(pre)?f.id.slice(pre.length):f.id)+'.svg';
    f.file=`<?xml version="1.0" encoding="UTF-8"?>\n<svg ${NS} width="${inch(f.w)}in" height="${inch(f.h)}in" viewBox="0 0 ${inch(f.w)} ${inch(f.h)}" data-units="in"><title>${svgEsc(f.label)}</title><desc>One unit is one inch. This face is laid flat at true size, as seen from outside the stone. It holds an engravable layer, a non-engravable layer when the face has a non-engravable area, and two unseen margin layers, 0.5 and 1 inch in from the edge.${f.meta&&f.meta.flat-f.meta.straight>0.005?` It is curved on the stone: ${inch(f.meta.straight)} inches straight across and ${inch(f.meta.flat)} inches along the surface, and it is drawn at the longer size.`:''}</desc>${group(f,0,0)}</svg>`;
  });
  const name=`${itemOf(e.itemType).name} ${e.dims.length} x ${e.dims.width} x ${e.dims.height}`;
  const svg=`<?xml version="1.0" encoding="UTF-8"?>\n<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="${inch(W)}in" height="${inch(Ht)}in" viewBox="0 0 ${inch(W)} ${inch(Ht)}" data-units="in">`
    +`<title>${svgEsc(name)}: faces for engraving</title><desc>One unit is one inch. Every face is laid flat at true size, as seen from outside the stone. Each face is a group holding an engravable layer, a non-engravable layer when the face has a non-engravable area, and two unseen margin layers, 0.5 and 1 inch in from the edge. Curved and sloping surfaces are unrolled, so they are as long as the stone is along the curve.</desc>`
    +`<g id="labels" data-layer="labels" inkscape:label="labels" font-family="Arial, Helvetica, sans-serif" font-size="1.1" fill="#3c4650">${labels}</g>${body}</svg>`;
  return {svg,facets,name,stem,W,H:Ht};
}

/* Save All as ZIP and the per-face Save and Copy are gone (the owner's request, 2026-12-06): faces go to CorelDRAW pages
   with Place in CorelDRAW (since 2026-12-09 the one button that draws the stone too; named so since 2026-12-10), and are linked with the stone. facesSVG above still builds every face for those pages. */

/* ---------- the Engraving step ---------- */
function tabEngrave(box){
  /* owner, 2026-12-08 ("we should be able to just open the project instead of individual pieces; we also should import all
     of the faces for the project"): an assembly shows, counts and imports every piece's faces in one go (facesSVGAll) */
  const ex=sbMany()?facesSVGAll():facesSVG(LAST.e,LAST.parts), onN=ex.facets.filter(f=>!f.engraveOff).length;
  const pv=h('div',{class:'epv'}); pv.innerHTML=ex.svg.replace(/^<\?xml[^>]*>\s*/,'').replace(/width="[^"]*in" height="[^"]*in"/,'width="100%"');
  ap(box,h('section',null,h('h2',{text:sbMany()?'Faces for Engraving: '+ex.name:'Faces for Engraving'}),
    pv,
    h('div',{class:'ecount'},h('b',{text:`${ex.facets.length} faces, ${onN} checked`}),h('span',{text:'Each face is laid flat at its true size, one inch to one unit.'})),
    /* owner, 2026-12-10: the Import Engravable Faces button and its arrow menu are gone; the one button at the top of the
       docker (Place in CorelDRAW, then Update) draws the stone and a page for every checked face */
    h('div',{class:'eacts'},SBX.linkFacesButton?SBX.linkFacesButton():null),
    h('div',{class:'sub',text:'Each checked face gets its own CorelDRAW page at true size, linked with the stone, when you click '+(SBX.corelLabel?SBX.corelLabel(null):'Place in CorelDRAW')+' or '+(SBX.corelLabel?SBX.corelLabel('x'):'Update')+' at the top. What you draw on a face page shows on the stone, and the other way round.'})));
  const ENG_TIP='Checked: this face gets its own page, linked with the stone. Unchecked: no page for it; it still shows on the assembled stone.';
  const tb=h('table',{class:'tbl'},h('thead',null,h('tr',null,h('th',{text:'Engravable',title:ENG_TIP}),h('th',{'aria-label':'Finish'}),h('th',{text:'Face'}),h('th',{text:'Finish · size'}),h('th',{text:'Status'}))));
  const body=h('tbody');
  /* owner, 2026-12-08: the Engravable switch, kept on the face's own piece by its own key (undoable, saved with the piece) */
  const setOne=(f,off)=>{
    const pc=(f.piece!=null?pieceOf(f.piece):P)||P, k=f.localKey||f.key;
    setFaceOff(pc,k,off,!!f.primary);
  };
  const setOff=(f,off)=>{setOne(f,off);refresh(true);};
  /* owner, 2026-12-09: Select all / Deselect all for one granite piece: every face of it switched, then ONE rebuild (one
     undo step here) */
  const setOffMany=(list,off)=>{(list||[]).forEach(f=>setOne(f,off));refresh(true);};
  /* owner, 2026-12-09 ("a select/deselect all button per granite piece"): every piece, a single stone too, has a row naming
     it with its own toggle */
  const groups=engraveGroups(ex.facets,(P&&P.name||'').trim()||itemOf(LAST.e.itemType).name);
  const groupOf=new Map();groups.forEach(g=>g.faces.forEach(f=>groupOf.set(f,g)));
  let lastGroup=null;
  ex.facets.forEach(f=>{
    const curved=f.meta&&f.meta.flat-f.meta.straight>0.005;
    const g=groupOf.get(f);
    if(g&&g!==lastGroup){
      lastGroup=g;
      /* review 2026-12-09: both buttons always shown (a partly checked piece offers both); one that would change nothing is
         greyed */
      const btns=groupButtons(g.faces).map(t=>h('button',{type:'button',class:'epiecetoggle','aria-label':t.label+': every face of '+g.name,title:t.label+': every face of '+g.name,
          disabled:t.disabled||null,onclick:()=>setOffMany(g.faces,t.off)},t.label));
      ap(body,h('tr',{class:'epiece'},h('td',{colspan:'5'},h('div',{class:'epiecehead'},
        h('b',{text:g.name}),
        h('span',{class:'epiececount',text:g.faces.filter(x=>!x.engraveOff).length+' of '+g.faces.length+' checked'}),
        h('span',{class:'epiecebtns'},...btns)))));
    }
    /* owner, 2026-12-10: a checked face of any kind gets its page (a rule-locked one too, like Rock Pitch: its status stays
       Locked while checked); an unchecked one gets none */
    const st=f.engraveOff?'No page':!f.ok?'Locked':'Engravable';
    ap(body,h('tr',{class:f.engrave?'':'off'},
      /* owner, 2026-12-09: a bigger checkbox, the whole first cell clicks it */
      h('td',{class:'echk'},h('label',{class:'echkbox',title:f.ok?ENG_TIP:((f.why||'This face cannot be engraved')+'. Checked, it still gets its own page.')},
        h('input',{type:'checkbox',checked:!f.engraveOff,'aria-label':'Engravable: '+(f.pieceName?f.pieceName+', ':'')+f.name,
          onchange:ev=>setOff(f,!ev.target.checked)}))),
      h('td',null,h('i',{class:'fdot f-'+(f.look||'polished'),'aria-hidden':'true'})),
      h('td',null,h('b',{text:(f.part?f.part+', ':'')+f.name})),
      h('td',null,`${finOf(f.finish).name}${f.shape==='face'?'':', '+f.shapeName} · ${inch(f.w)}" × ${inch(f.h)}"`,
        curved?h('small',{text:`Curved: ${inch(f.meta.straight)}" straight, ${inch(f.meta.flat)}" laid flat`}):null),
      h('td',null,h('span',{class:'sbstatus '+(f.engrave?'ok':'off'),text:st}),f.ok||!f.why?null:h('small',{text:f.why}))));
  });
  ap(tb,body);
  /* owner, 2026-12-10: "How a Curved Face Is Laid Flat" and "Which Faces Can Be Engraved" are no longer shown here (the help
     page, ui\help\shape-builder.md, still says both) */
  ap(box,h('section',null,h('h2',{text:'Each Face'}),tb));
}

/* ---------- Admin: engraving rules and item types: in shapebuilder/sb-admin.js (SB.makeAdminTypes), moved there unchanged on 2026-12-07 ---------- */
const {engraveAdmin,itemTypeList}=window.SB.makeAdminTypes({
  $,h,ap,FD,DEF_ITEMS,PATTERNS,newRid,errText,askYes,RULES,allTypes,items,finishes,itemFaceDefs,itemStdDefault,lookOf,newPiece,eff,buildParts,snapQ,
  refresh,row,libRow,saveListRec,noEngraveOf,engraveRules,engraveRuleDo,engShapes,LIVE});

/* ================= additions: drawn on the piece, cut out of the engraving export, and definable by an admin ================= */
/* An addition is put on one face and placed in that face's laid-flat picture: its centre is kept as a distance from the middle
   of the face, so a centred hole stays centred when the piece is resized or an edge is added. */
const ADD_DRAW=[['','Not drawn, priced only'],['hole','Round hole, drilled to a depth'],['area','Recessed area, drawn with a shape or the pen'],['spot','Flat ground area, as a spot joint'],['chamfer','Bevel along part of an edge'],['notch','Notch in the middle of an edge']];
const addDef=a=>adds().find(x=>x.id===a.def);
const drawn=d=>!!(d&&d.draw&&d.draw!=='cutout');
function layoutFacet(f){
  let x=0, hmax=0; f.items=f.shapes.map(s=>{
    const xs=s.poly.map(p=>p.x), ys=s.poly.map(p=>p.y), x0=Math.min(...xs), y0=Math.min(...ys), w=Math.max(...xs)-x0, hh=Math.max(...ys)-y0;
    const mv=p=>V(p.x-x0,p.y-y0), o={sh:{poly:s.poly.map(mv),holes:(s.holes||[]).map(q=>q.map(mv))},x,w,h:hh,x0,y0,src:s}; x+=w+1; hmax=Math.max(hmax,hh); return o;});
  f.w=Math.max(0.01,x-1); f.h=hmax;
}
/* where a point of the laid-flat face is on the stone, and which way the stone faces there */
function faceToWorld(f,u,v){
  if(!f.items||!f.items.length) return null;
  const o=f.items.find(i=>u>=i.x-1e-6&&u<=i.x+i.w+1e-6)||f.items.reduce((b,i)=>Math.abs(u-(i.x+i.w/2))<Math.abs(u-(b.x+b.w/2))?i:b);
  const p=V(u-o.x+o.x0,v+o.y0), s=o.src, P0=f.pos||[0,0,0]; let w=null, n=null;
  if(s.cap){w=s.cap(p);n=s.n;}
  else if(s.quads&&s.quads.length){
    let best=null;
    s.quads.forEach(q=>[[0,1,2],[0,2,3]].forEach(t=>{
      const a=q.p2[t[0]], b=q.p2[t[1]], c=q.p2[t[2]], den=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y); if(Math.abs(den)<1e-12) return;
      const l1=((b.y-c.y)*(p.x-c.x)+(c.x-b.x)*(p.y-c.y))/den, l2=((c.y-a.y)*(p.x-c.x)+(a.x-c.x)*(p.y-c.y))/den, l3=1-l1-l2, off=Math.max(0,-l1,-l2,-l3);
      if(!best||off<best.off) best={off,l:[l1,l2,l3],A:q.p3[t[0]],B:q.p3[t[1]],C:q.p3[t[2]]};
    }));
    if(best){
      const {l,A,B,C}=best; w=[0,1,2].map(k=>l[0]*A[k]+l[1]*B[k]+l[2]*C[k]);
      const e1=[B[0]-A[0],B[1]-A[1],B[2]-A[2]], e2=[C[0]-A[0],C[1]-A[1],C[2]-A[2]]; n=[e1[1]*e2[2]-e1[2]*e2[1],e1[2]*e2[0]-e1[0]*e2[2],e1[0]*e2[1]-e1[1]*e2[0]];
      const ln=Math.hypot(n[0],n[1],n[2])||1; n=n.map(k=>k/ln); const cc=s.C||[0,0,0];
      if(n[0]*(w[0]-cc[0])+n[1]*(w[1]-cc[1])+n[2]*(w[2]-cc[2])<0) n=n.map(k=>-k);
    }
  }
  return w?{p:[w[0]+P0[0],w[1]+P0[1],w[2]+P0[2]],n:n||[0,0,1]}:null;
}
/* the outline an addition makes, in the laid-flat face */
const ringPts=(c,rx,ry,n)=>Array.from({length:n},(_,i)=>V(c.x+rx*Math.cos(i/n*2*Math.PI),c.y+ry*Math.sin(i/n*2*Math.PI)));
const rectPts=(c,w,hh)=>[V(c.x-w/2,c.y-hh/2),V(c.x+w/2,c.y-hh/2),V(c.x+w/2,c.y+hh/2),V(c.x-w/2,c.y+hh/2)];
function capsule(c,w,len){const r=w/2, n=8, out=[], yb=c.y-len/2+r, yt=c.y+len/2-r;
  for(let i=0;i<=n;i++){const t=Math.PI+i/n*Math.PI;out.push(V(c.x+r*Math.cos(t),yb+r*Math.sin(t)));}
  for(let i=0;i<=n;i++){const t=i/n*Math.PI;out.push(V(c.x+r*Math.cos(t),yt+r*Math.sin(t)));}
  return out;}
const addW=(a,d)=>a.w>0?a.w:(d.size>0?d.size:(d.draw==='hole'?1:d.draw==='area'?12:d.draw==='notch'?6:4));
const holeDepth=(a,d)=>a.depth>0?a.depth:(d.depth>0?d.depth:2);
const isEdgeCut=d=>d.draw==='chamfer'||d.draw==='notch';
/* every addition has a finish of its own; the price follows it only where the book prices by finish */
const addFinish=a=>{if(!a)return 'sawn';if(a.finish)return a.finish;const d=addDef(a)||{};return d.draw==='hole'||d.draw==='spot'?'sawn':'steeled';};
const addKey=m=>m.f.partId+'.a_'+m.a.uid;
const addH=(a,d)=>a.h>0?a.h:(d.size2>0?d.size2:addW(a,d));
function addArea(a,d){const w=addW(a,d), hh=addH(a,d);
  if(a.shape==='pen'&&a.pts&&a.pts.length>2) return Math.abs(polyArea(a.pts.map(p=>V(p[0],p[1]))));
  return a.shape==='oval'?Math.PI*w*hh/4:w*hh;}
function addPerim(a,d){const w=addW(a,d), hh=addH(a,d);
  if(a.shape==='pen'&&a.pts&&a.pts.length>2){let s=0;a.pts.forEach((p,i)=>{const q=a.pts[(i+1)%a.pts.length];s+=Math.hypot(q[0]-p[0],q[1]-p[1]);});return s;}
  if(a.shape==='oval'){const A=w/2,Bq=hh/2;return Math.PI*(3*(A+Bq)-Math.sqrt((3*A+Bq)*(A+3*Bq)));}
  return 2*(w+hh);}
function markPolys(a,d,f){
  const M=0.25, fitW=x=>Math.max(0.25,Math.min(x,f.w-2*M)), fitH=x=>Math.max(0.25,Math.min(x,f.h-2*M)), keep=(q,w,hh)=>V(Math.max(M+w/2,Math.min(f.w-M-w/2,q.x)),Math.max(M+hh/2,Math.min(f.h-M-hh/2,q.y)));
  const c=V(f.w/2+(a.dx||0),f.h/2+(a.dy||0)), n=Math.max(1,Math.round(a.qty||1));
  if(d.draw==='hole'){const r=Math.min(addW(a,d),f.w-2*M,f.h-2*M)/2, gap=a.gap>0?a.gap:Math.max(4*r,6);return Array.from({length:n},(_,i)=>ringPts(keep(V(c.x+(i-(n-1)/2)*gap,c.y),2*r,2*r),r,r,28));}
  if(d.draw==='flutes'){const w=d.variants?parseFloat(a.variant||d.variants[0])||0.75:addW(a,d), len=Math.max(w+0.1,Math.min(f.h-0.5,a.len||12));
    return Array.from({length:n},(_,i)=>capsule(V(a.gap>0?c.x+(i-(n-1)/2)*a.gap:f.w*(i+1)/(n+1)+(a.dx||0),c.y),w,len));}
  if(d.draw==='area'){const w=fitW(addW(a,d)), hh=fitH(addH(a,d)), cc=keep(c,w,hh);
    if(a.shape==='pen'&&a.pts&&a.pts.length>2) return [a.pts.map(p=>V(Math.max(M,Math.min(f.w-M,c.x+p[0])),Math.max(M,Math.min(f.h-M,c.y+p[1]))))];
    return [a.shape==='oval'?ringPts(cc,w/2,hh/2,40):rectPts(cc,w,hh)];}
  if(d.draw==='spot'){const w=fitW(addW(a,d)), hh=fitH(addH(a,d));return [rectPts(keep(c,w,hh),w,hh)];}
  if(isEdgeCut(d)) return [edgeFoot(a,d,f).poly];
  return [];
}
/* the highest point of the face straight above a place along its width */
function faceTopAt(f,x){
  let best=null;
  f.items.forEach(o=>{const pl=o.sh.poly;pl.forEach((p,i)=>{const q=pl[(i+1)%pl.length], ax=p.x+o.x, bx=q.x+o.x;if((ax-x)*(bx-x)>0||Math.abs(bx-ax)<1e-9)return;const y=p.y+(q.y-p.y)*(x-ax)/(bx-ax);if(best==null||y>best)best=y;});});
  return best;
}
/* extra points along long sides, so an outline follows a curved face */
function loopDensify(pl,step){const out=[];pl.forEach((p,i)=>{const q=pl[(i+1)%pl.length], k=Math.max(1,Math.ceil(dist(p,q)/step));for(let j=0;j<k;j++)out.push(lerp(p,q,j/k));});return out;}
/* ---- a cut on an edge: a bevel along part of it (a name chamfer) or a notch. It takes a strip from the face it is put on and
   another from the face round the corner. s runs along the edge from its middle, t runs into the face from the edge. ---- */
function edgeMap(f,side){
  if(side==='bottom') return {len:f.w,at:(s,t)=>V(f.w/2+s,t)};
  if(side==='left') return {len:f.h,at:(s,t)=>V(t,f.h/2+s)};
  if(side==='right') return {len:f.h,at:(s,t)=>V(f.w-t,f.h/2+s)};
  return {len:f.w,at:(s,t)=>{const x=Math.min(f.w-1e-4,Math.max(1e-4,f.w/2+s)), y=faceTopAt(f,x);return V(f.w/2+s,(y==null?f.h:y)-t);}};
}
function edgeFoot(a,d,f){
  const em=edgeMap(f,a.side||'top'), len=Math.max(1,Math.min(em.len,a.len>0?a.len:(d.draw==='notch'?addW(a,d):Math.min(24,em.len*0.6)))), tF=d.draw==='notch'?addH(a,d):addW(a,d);
  const s0=Math.max(-em.len/2,Math.min(em.len/2-len,(a.dx||0)-len/2)), n=d.draw==='chamfer'&&a.variant==='CH-1'?24:2, r=Math.min(tF,len/2), S=[], K=[];
  for(let i=0;i<=n;i++){const u=len*i/n, e=Math.min(u,len-u);S.push(s0+u);K.push(d.draw==='chamfer'&&a.variant==='CH-1'&&e<r?Math.sqrt(Math.max(0,1-Math.pow((r-e)/r,2))):1);}
  const arris=S.map(x=>em.at(x,0)), inner=S.map((x,i)=>em.at(x,tF*K[i]));
  return {poly:arris.concat(inner.slice().reverse()),arris,inner,K,tF,len};
}
/* the place on a face nearest to a point on the stone */
function faceNearest(g,target,guess){
  const dd=(u,v)=>{const w=faceToWorld(g,u,v);return w?Math.hypot(w.p[0]-target[0],w.p[1]-target[1],w.p[2]-target[2]):1e9;};
  let u,v,best;
  if(guess){u=guess.u;v=guess.v;best=dd(u,v);}
  else{best=1e9;for(let i=0;i<=12;i++)for(let j=0;j<=8;j++){const uu=g.w*i/12,vv=g.h*j/8,q=dd(uu,vv);if(q<best){best=q;u=uu;v=vv;}}}
  for(let st=Math.max(g.w,g.h)/(guess?40:12);st>0.004;st/=2){let moved=true,it=0;while(moved&&it++<40){moved=false;
    [[st,0],[-st,0],[0,st],[0,-st]].forEach(o=>{const uu=Math.min(g.w,Math.max(0,u+o[0])),vv=Math.min(g.h,Math.max(0,v+o[1])),q=dd(uu,vv);if(q<best-1e-9){best=q;u=uu;v=vv;moved=true;}});}}
  return {u,v,d:best};
}
const faceFacets=(e,parts,facets)=>(facets||facetsOf(e,parts)).filter(f=>f.shape==='face');
function defaultFace(fs,d){const pick=ids=>{for(const id of ids){const f=fs.find(x=>x.key.endsWith('.'+id));if(f)return f;}return fs[0];};
  return d.draw==='hole'?pick(['top','face','front']):d.draw==='spot'?(fs.find(x=>x.look==='rock'&&/\.(left|right)$/.test(x.key))||fs.find(x=>x.look==='rock')||pick(['left','front'])):d.draw==='notch'?pick(['top','face','front']):pick(['front','face','top']);}
function marksOf(e,parts,facets){
  const up=parts[0]&&parts[0].kind==='upright';
  const list=(e.additions||[]).filter(a=>{const d=addDef(a);return drawn(d)&&!(d.draw==='notch'&&up);}); if(!list.length) return [];
  let fs; try{fs=faceFacets(e,parts,facets);}catch(err){return [];}
  const out=[], W=(f,p)=>faceToWorld(f,p.x,p.y);
  list.forEach(a=>{
    const d=addDef(a), f=fs.find(x=>x.key===a.face)||defaultFace(fs,d); if(!f) return;
    const polys=markPolys(a,d,f).filter(pl=>pl.length>2); if(!polys.length) return;
    const dense=polys.map(pl=>isEdgeCut(d)?pl:loopDensify(pl,1.5)), m={a,d,f,polys,dense,world:dense.map(pl=>pl.map(p=>W(f,p))),near:[],look:lookForKey(e,f.key)};
    if(isEdgeCut(d)){
      /* the face round the corner: follow the stone from the edge, away from this face */
      const ft=edgeFoot(a,d,f), A=ft.arris.map(p=>W(f,p)), Fi=ft.inner.map(p=>W(f,p)); if(A.some(x=>!x)||Fi.some(x=>!x)) return;
      const tG=d.draw==='notch'?addW2(a,d):ft.tF, mid=Math.floor(A.length/2), aim=i=>[0,1,2].map(k=>A[i].p[k]-A[i].n[k]*tG*ft.K[i]);
      let G=null,gb=null; fs.forEach(g=>{if(g===f||g.partId!==f.partId)return;const r=faceNearest(g,[0,1,2].map(k=>A[mid].p[k]-A[mid].n[k]*tG*0.5));if(!gb||r.d<gb.d){gb=r;G=g;}});
      if(G&&gb.d<0.6){
        let gu=null; const Ga=A.map(x=>{gu=faceNearest(G,x.p,gu);return gu;}); gu=null; const Gi=A.map((x,i)=>{gu=faceNearest(G,aim(i),gu||Ga[i]);return gu;});
        m.near.push({f:G,poly:Ga.map(q=>V(q.u,q.v)).concat(Gi.map(q=>V(q.u,q.v)).reverse()),look:lookForKey(e,G.key)});
        m.edge={A,Fi,Ga:Ga.map(q=>faceToWorld(G,q.u,q.v)),Gi:Gi.map(q=>faceToWorld(G,q.u,q.v)),sq:!(d.draw==='chamfer'&&a.variant==='CH-1')};
      }
    }
    out.push(m);
  });
  return out;
}
const addW2=(a,d)=>a.h2>0?a.h2:(d.size2>0?d.size2:3);
/* a notch in an upright piece: the outline itself steps in, so the cut is real in every view, in 3D and in the export */
function notchOutline(o,e){
  const list=(e.additions||[]).filter(a=>{const d=addDef(a);return d&&d.draw==='notch';}); if(!list.length||o.wings) return o;
  const pcs=o.pieces.map(pc=>Object.assign({},pc,{p:pc.p.slice()})), ccw=polyArea(o.poly)>0; let did=false;
  list.forEach(a=>{
    /* the longest run of that edge, so a second notch on the same edge still finds room */
    const d=addDef(a), tag={top:'top',bottom:'bottom',left:'left',right:'right'}[a.side||'top'], runLen=x=>{let t=0;for(let i=1;i<x.p.length;i++)t+=dist(x.p[i],x.p[i-1]);return t;};
    const pc=pcs.filter(x=>x.tag===tag&&!x.wing&&x.p.length>1).sort((x,y)=>runLen(y)-runLen(x))[0]; if(!pc) return;
    const cum=[0]; for(let i=1;i<pc.p.length;i++) cum.push(cum[i-1]+dist(pc.p[i],pc.p[i-1])); const tot=cum[cum.length-1]; if(tot<2) return;
    const len=Math.max(0.5,Math.min(tot-1,addW(a,d))), dep=Math.max(0.25,addW2(a,d)), fwd=tag==='top'||tag==='bottom'?Math.sign(pc.p[pc.p.length-1].x-pc.p[0].x)||1:Math.sign(pc.p[pc.p.length-1].y-pc.p[0].y)||1;
    const sm=Math.max(len/2+0.25,Math.min(tot-len/2-0.25,tot/2+fwd*(a.dx||0))), at=q=>{let i=1;while(i<cum.length-1&&cum[i]<q)i++;return lerp(pc.p[i-1],pc.p[i],(q-cum[i-1])/Math.max(1e-9,cum[i]-cum[i-1]));};
    const A=at(sm-len/2), Bq=at(sm+len/2), t=norm(sub(Bq,A)), nn=ccw?V(-t.y,t.x):V(t.y,-t.x);
    const before=pc.p.filter((q,i)=>cum[i]<sm-len/2-1e-6).concat([A]), after=[Bq].concat(pc.p.filter((q,i)=>cum[i]>sm+len/2+1e-6)), k=pcs.indexOf(pc);
    pcs.splice(k,1,Object.assign({},pc,{p:before}),Object.assign({},pc,{tag:'a_'+a.uid,p:[A,add(A,mul(nn,dep)),add(Bq,mul(nn,dep)),Bq]}),Object.assign({},pc,{p:after})); did=true;
  });
  return did?Object.assign(o,closeOutline(pcs)):o;
}
const MARK_LOOK={chamfer:{fill:'#fff',op:.38,c3:0xffffff,o3:.3},notch:{fill:'#15181b',op:.5,c3:0x15181b,o3:.5},hole:{fill:'#15181b',op:.88,c3:0x15181b,o3:.92},area:{fill:'#000',op:.2,c3:0x000000,o3:.3},flutes:{fill:'#15181b',op:.7,c3:0x15181b,o3:.75},band:{fill:'#fff',op:.3,c3:0xffffff,o3:.28},spot:{fill:'#15181b',op:.45,c3:0x15181b,o3:.5}};
/* on the 2D views: every addition whose face is turned toward the viewer */
function marks2D(){
  if(VIEW==='3d'||!LAST||!LAST.marks||!LAST.marks.length||(typeof ED!=='undefined'&&ED.open)) return;
  const svg=VIEW==='end'?$('#endview'):$('#drawing'); if(!svg) return;
  const pr=VIEW==='end'?(FACE==='left'?{f:p=>[p[2],-p[1]],n:[-1,0,0]}:{f:p=>[-p[2],-p[1]],n:[1,0,0]})
    :(FACE==='top'||FACE==='bottom')?{f:p=>[p[0],p[2]],n:[0,FACE==='top'?1:-1,0]}
    :FACE==='back'?{f:p=>[-p[0],-p[1]],n:[0,0,-1]}:{f:p=>[p[0],-p[1]],n:[0,0,1]};
  let out='';
  const all=[]; LAST.marks.forEach(m=>{m.world.forEach(pl=>all.push({m,pl}));(m.near||[]).forEach(x=>all.push({m,pl:x.poly.map(q=>faceToWorld(x.f,q.x,q.y))}));});
  all.forEach(({m,pl})=>{
    if(pl.some(w=>!w)) return; const nn=pl[Math.floor(pl.length/3)].n; if(nn[0]*pr.n[0]+nn[1]*pr.n[1]+nn[2]*pr.n[2]<0.25) return;
    const lk=MARK_LOOK[m.d.draw]||MARK_LOOK.area;
    out+=`<path d="M${pl.map(w=>pr.f(w.p).map(v=>v.toFixed(3)).join(' ')).join('L')}Z" fill="${lk.fill}" fill-opacity="${lk.op}" stroke="#2a2f34" stroke-width="1" vector-effect="non-scaling-stroke" pointer-events="none"><title>${svgEsc(m.d.name)}</title></path>`;
  });
  if(out) svg.insertAdjacentHTML('beforeend',`<g class="amarks">${out}</g>`);
}
/* ---------- real cuts in 3D: in shapebuilder/sb-3d.js (SB.make3DCuts), moved there unchanged on 2026-12-07 ---------- */
const {v3,marks3D}=window.SB.make3DCuts({
  lookOf,gOf,T3,tex,libFace,setMat,render3D,polyArea,holeDepth,isEdgeCut,addFinish,addKey,LIVE,orientPiece,baseOf});
/* ---- every face for the export: the stone's own, then the surfaces the additions make ---- */
let marksErrSaid=false;   // the note below is shown once until the additions can be worked out again
function facetsAll(e,parts){
  const base=facetsOf(e,parts), it=itemOf(e.itemType), many=parts.length>1; let marks=[];
  try{marks=marksOf(e,parts,base);marksErrSaid=false;}
  catch(err){console.error('shape builder: additions not worked out for the faces',err);if(!marksErrSaid){marksErrSaid=true;SBHost.note('The additions on this piece could not be worked out, so the faces are shown and exported without them.','error');}}
  marks.forEach(m=>{
    const shapes=[], C=[0,(parts.find(p=>p.id===m.f.partId)||parts[0]).dims.height/2,0], loc=w=>[w.p[0]-m.f.pos[0],w.p[1]-m.f.pos[1],w.p[2]-m.f.pos[2]];
    if(isEdgeCut(m.d)&&m.edge&&![m.edge.A,m.edge.Fi,m.edge.Gi].some(l=>l.some(x=>!x))){
      const a=m.edge.A.map(loc), f=m.edge.Fi.map(loc), g=m.edge.Gi.map(loc), st=(X,Y)=>{const s=flatStrip(X,Y,C);if(s)shapes.push({poly:s.poly,holes:[],quads:s.quads,C:s.C});};
      if(m.d.draw==='notch'){const c=a.map((p,i)=>v3.sub(v3.add(f[i],g[i]),p));st(f,c);st(g,c);} else st(f,g);
    } else if(m.d.draw==='area') m.polys.forEach(pl=>shapes.push({poly:pl,holes:[]}));
    if(!shapes.length) return;
    const fin=addFinish(m.a), f={item:it.id,itemName:it.name,partId:m.f.partId,part:many?m.f.part:'',pos:m.f.pos,key:addKey(m),name:m.d.name,shape:m.d.id,shapeName:m.d.name,finish:fin,look:lookOf(fin),faces:[],shapes,meta:null,addition:true};
    const gr=engravable(f); f.ok=gr.ok; f.why=gr.why; layoutFacet(f); base.push(f);
  });
  return base;
}
/* the pop-up for an addition picked on the piece */
function additionPop(pop,uid){
  const a=P.additions.find(x=>x.uid===uid), d=a&&addDef(a); if(!d){ap(pop,h('div',{class:'sub',text:'This addition is no longer on the piece.'}));return;}
  const fin=addFinish(a);
  if(d.draw==='hole') ap(pop,h('h3',{class:'first',text:'Size'}),row('Diameter',d.sizes&&d.sizes.length?selI(d.sizes.map(x=>[String(x),x+'"']),()=>String(d.sizes.includes(addW(a,d))?addW(a,d):d.sizes[0]),v=>a.w=parseFloat(v),{label:'Diameter'}):numI(()=>addW(a,d),v=>a.w=Math.max(0.125,v),{min:0.125,step:0.25,label:'Diameter'})),
    row('Depth',numI(()=>holeDepth(a,d),v=>a.depth=Math.max(0.25,v),{min:0.25,step:0.25,label:'Depth'}),h('span',{class:'sub',style:'margin:0',text:d.depthRate>0?`inches · ${money(d.depthRate)} per inch`:'inches'})));
  ap(pop,h('h3',{class:d.draw==='hole'?'':'first',text:'Finish'}),
    h('div',{class:'ticks'},finOpts(fin).map(x=>tick(finOf(x).name,fin===x,()=>{if(fin===x)return;a.finish=x;refresh(true);}))),
    h('div',{class:'sub',text:d.byFinish?'The price of this addition follows its finish.':'This addition has its own finish. Its price does not change with it.'}),
    h('div',{style:'display:flex;gap:12px;flex-wrap:wrap;margin-top:6px'},
      h('button',{class:'link',type:'button',onclick:()=>{openWin('finish','additions');refresh(true);}},'Size and Position'),
      h('button',{class:'link',type:'button',onclick:()=>{P.additions.splice(P.additions.indexOf(a),1);SEL=null;refresh(true);}},'Remove')));
}

/* ---------- the Additions list in the Finishing window ---------- */
let addPick2='';
function newAddition(d){
  const a={uid:Date.now().toString(36)+Math.random().toString(36).slice(2,5),def:d.id,variant:d.variants?d.variants[d.id==='flutes'?1:0]:null,finish:d.byFinish?'steeled':null,qty:1,len:null,area:null,face:null,dx:0,dy:0};
  if(drawn(d)){const fs=faceFacets(LAST.e,LAST.parts), f=defaultFace(fs,d); if(f) a.face=f.key;}
  /* a hole keeps the size and depth it was added with, so a later Admin change to the standard ones does not change this piece */
  if(d.draw==='hole'){if(d.size>0)a.w=d.size;if(d.depth>0)a.depth=d.depth;}
  return a;
}
function additionsSection(box,defs){
  const e=LAST.e, main=LAST.parts[0];
  if(!defs.some(d=>d.id===addPick2)) addPick2=defs[0]?defs[0].id:'';
  const sec=h('section',null,h('h2',{text:'Additions'}),
    h('div',{class:'sub',style:'margin:0 0 8px',text:'Holes, flutes, recessed areas and the like. Each goes on a face, shows on the piece, and comes out of the engravable area in the export.'}),
    row('Add',h('select',{value:addPick2,'aria-label':'Addition to add',onchange:ev=>{addPick2=ev.target.value;}},defs.map(d=>h('option',{value:d.id},d.name+(drawn(d)?'':' (priced only)')))),
      h('button',{type:'button',onclick:()=>{const d=defs.find(x=>x.id===addPick2)||defs[0];if(!d)return;P.additions.push(newAddition(d));refresh(true);}},'Add')));
  ap(box,sec);
  if(!P.additions.length) return;
  let fs=null; const faces=()=>fs||(fs=faceFacets(e,LAST.parts));
  P.additions.forEach((a,i)=>{
    const d=addDef(a); if(!d) return;
    const fields=[], num=(label,get,set,o)=>row(label,numI(get,set,Object.assign({label},o||{})));
    if(d.variants) fields.push(row(d.vlabel||'Option',selI(d.variants.map(v=>[v,d.id==='flutes'?v+'"':v.charAt(0).toUpperCase()+v.slice(1)]),()=>a.variant,v=>a.variant=v)));
    if(d.byFinish||drawn(d)) fields.push(row('Finish',selI(finOpts(addFinish(a)).map(f=>[f,finOf(f).name]),()=>addFinish(a),v=>a.finish=v)));
    if(d.id==='cutout'){
      fields.push(row('Quantity',numI(()=>a.qty,v=>a.qty=v,{step:1,min:1})),row('Width, Height',numI(()=>a.w||8,v=>a.w=v,{min:1,label:'Width'}),numI(()=>a.h||10,v=>a.h=v,{min:1,label:'Height'})),
        row('Center X, Y',numI(()=>a.x==null?main.dims.length/2:a.x,v=>a.x=v,{label:'Center X'}),numI(()=>a.y==null?main.dims.height/2:a.y,v=>a.y=v,{label:'Center Y'})));
    } else if(drawn(d)){
      const all=faces(), f=all.find(x=>x.key===a.face)||defaultFace(all,d); if(f&&a.face!==f.key) a.face=f.key;
      if(!(d.draw==='notch'&&main.kind==='upright')) fields.push(row('Face',selI(all.map(x=>[x.key,(x.part?x.part+', ':'')+x.name]),()=>a.face,v=>{a.face=v;a.dx=0;a.dy=0;})));
      const sizeSel=(label)=>d.sizes&&d.sizes.length?selI(d.sizes.map(x=>[String(x),x+'"']),()=>String(d.sizes.includes(addW(a,d))?addW(a,d):d.sizes[0]),v=>a.w=parseFloat(v),{label}):numI(()=>addW(a,d),v=>a.w=Math.max(0.125,v),{min:0.125,step:0.25,label});
      if(d.draw==='hole') fields.push(row('Diameter',sizeSel('Diameter')),
        row('Depth',numI(()=>holeDepth(a,d),v=>a.depth=Math.max(0.25,v),{min:0.25,step:0.25,label:'Depth'}),h('span',{class:'sub',style:'margin:0',text:d.depthRate>0?`inches · ${money(d.depthRate)} per inch`:'inches'})),
        row('Count',numI(()=>a.qty,v=>a.qty=Math.max(1,Math.round(v)),{step:1,min:1,label:'Count'}),(a.qty||1)>1?numI(()=>a.gap>0?a.gap:Math.max(2*addW(a,d),6),v=>a.gap=Math.max(0.5,v),{min:0.5,label:'Spacing'}):null));
      if(d.draw==='area') fields.push(row('Shape',selI([['rect','Rectangle'],['oval','Oval'],['pen','Drawn with the pen']],()=>a.shape||'rect',v=>{if(v==='pen'&&!(a.pts&&a.pts.length>2)){openFacePlace(a.uid,'pen');return;}a.shape=v;})),
        a.shape==='pen'?row('Size',h('span',{class:'lab',style:'white-space:nowrap',text:`${fmtIn(addBox(a).w)} × ${fmtIn(addBox(a).h)}, as drawn`})):row('Length, Height',numI(()=>addW(a,d),v=>a.w=Math.max(0.5,v),{min:0.5,label:'Length'}),numI(()=>addH(a,d),v=>a.h=Math.max(0.5,v),{min:0.5,label:'Height'})),
        d.id==='stipple'?null:row('Depth',numI(()=>a.depth>0?a.depth:0.5,v=>a.depth=Math.max(0.125,v),{min:0.125,step:0.125,label:'Depth'})),
        num('Quantity',()=>a.qty,v=>a.qty=Math.max(1,Math.round(v)),{step:1,min:1}));
      if(d.draw==='spot') fields.push(row('Width, Height',numI(()=>addW(a,d),v=>a.w=Math.max(0.5,v),{min:0.5,step:0.5,label:'Width'}),numI(()=>addH(a,d),v=>a.h=Math.max(0.5,v),{min:0.5,step:0.5,label:'Height'})),
        num('Quantity',()=>a.qty,v=>a.qty=Math.max(1,Math.round(v)),{step:1,min:1}),
        f&&lookForKey(e,f.key)!=='rock'?h('div',{class:'sub',text:'This face is not Rock Pitch, so there is nothing to grind flat here.'}):null);
      if(isEdgeCut(d)){
        const upN=d.draw==='notch'&&main.kind==='upright';
        fields.push(row('Edge',selI(upN?[['top','Top'],['left','Left side'],['right','Right side'],['bottom','Bottom']]:[['top','Top of this face'],['bottom','Bottom of this face'],['left','Left of this face'],['right','Right of this face']],()=>a.side||'top',v=>{a.side=v;a.dx=0;})));
        if(d.draw==='chamfer') fields.push(row('Size, Length',sizeSel('Size'),numI(()=>a.len>0?a.len:(f?edgeFoot(a,d,f).len:24),v=>a.len=Math.max(1,v),{min:1,step:1,label:'Length'})));
        else fields.push(row('Width, Depth',numI(()=>addW(a,d),v=>a.w=Math.max(0.5,v),{min:0.5,step:0.5,label:'Width'}),numI(()=>addW2(a,d),v=>a.h2=Math.max(0.25,v),{min:0.25,step:0.25,label:'Depth'})),
          upN?null:num('Down the Face',()=>addH(a,d),v=>a.h=Math.max(0.25,v),{min:0.25,step:0.25}));
        fields.push(num('From the Middle',()=>r100(a.dx||0),v=>a.dx=v,{min:-120,label:'Distance along the edge from its middle'}));
        if(upN) fields.push(h('div',{class:'sub',text:'Cut through the piece, into its outline.'}));
      }
      if(f&&!isEdgeCut(d)) fields.push(row('From Left, Bottom',
        numI(()=>r100(f.w/2+(a.dx||0)),v=>a.dx=v-f.w/2,{label:'From left'}),
        numI(()=>r100(f.h/2+(a.dy||0)),v=>a.dy=v-f.h/2,{label:'From bottom'})));
      if(!(d.draw==='notch'&&main.kind==='upright')) fields.push(h('div',{style:'display:flex;gap:10px;align-items:center;flex-wrap:wrap;margin-top:4px'},
        h('button',{type:'button',onclick:()=>openFacePlace(a.uid,d.draw==='area'?'':'move')},d.draw==='area'?'Draw or Place on the Face':'Move on the Face'),
        h('span',{class:'sub',style:'margin:0',text:d.pricing==='linft'&&d.draw==='area'?`Priced on its length, ${fmtIn(addW(a,d))}`+(addH(a,d)>12?'. Over 12" high: check the rate':''):d.pricing==='sqft'&&d.draw==='area'?`${(addArea(a,d)/144).toFixed(2)} sq ft`:(d.cut===false?'Not cut out of the engraving':'')})));
    } else {
      fields.push(row('Quantity',numI(()=>a.qty,v=>a.qty=v,{step:1,min:1})));
      if(d.pricing==='linft') fields.push(row('Length',numI(()=>a.len==null?'':a.len,v=>a.len=v,{nullable:true,ph:'Piece length'})));
      if(d.pricing==='sqft') fields.push(row('Area (sq ft)',numI(()=>a.area==null?'':a.area,v=>a.area=v,{nullable:true,ph:'Front face'})));
      fields.push(h('div',{class:'sub',text:'Priced and saved with the piece. Not drawn on the model.'}));
    }
    ap(sec,h('div',{class:'card'},h('div',{class:'hd'},h('strong',{text:d.name}),h('button',{class:'link',type:'button',onclick:()=>{P.additions.splice(i,1);refresh(true);}},'Remove')),fields));
  });
}
const addBox=a=>{const xs=(a.pts||[]).map(p=>p[0]), ys=(a.pts||[]).map(p=>p[1]);return xs.length?{w:Math.max(...xs)-Math.min(...xs),h:Math.max(...ys)-Math.min(...ys)}:{w:0,h:0};};

/* ---------- placing and drawing on a face: the face laid flat, at its true proportions ---------- */
function openFacePlace(uid,startTool){
  const dlg=$('#dlg'), a=P.additions.find(x=>x.uid===uid); if(!a) return; const d=addDef(a); if(!d) return;
  const st={tool:startTool||'move',pen:[],box:null,drag:null};
  if(!st.tool) st.tool=a.shape==='pen'||a.w>0?'move':'rect';
  const face=()=>{const fs=faceFacets(LAST.e,LAST.parts);return fs.find(x=>x.key===a.face)||defaultFace(fs,d);};
  const close=()=>{dlg.classList.remove('itemdlg');dlg.close();refresh(true);};
  dlg.addEventListener('close',()=>dlg.classList.remove('itemdlg'),{once:true});
  function draw(){
    const f=face(); if(!f){close();return;}
    dlg.innerHTML=''; dlg.classList.add('itemdlg');
    const pad=Math.max(1,Math.max(f.w,f.h)*0.04), Y=v=>f.h-v, pth=pl=>'M'+pl.map(p=>p.x.toFixed(3)+' '+Y(p.y).toFixed(3)).join('L')+'Z';
    const svg=document.createElementNS('http://www.w3.org/2000/svg','svg'); svg.setAttribute('viewBox',`${-pad} ${-pad} ${f.w+2*pad} ${f.h+2*pad}`); svg.setAttribute('class','fplace'); svg.setAttribute('role','application'); svg.setAttribute('aria-label','The face laid flat');
    const others=marksOf(LAST.e,LAST.parts).filter(m=>m.f.key===f.key&&m.a.uid!==a.uid), mine=markPolys(a,d,f), sw=Math.max(f.w,f.h)*0.004;
    svg.innerHTML=f.items.map(o=>`<path d="${pth(o.sh.poly.map(p=>V(p.x+o.x,p.y)))}" fill="#f6f2ea" stroke="#1f2a33" stroke-width="${sw}"/>`).join('')
      +others.map(m=>m.polys.map(pl=>`<path d="${pth(pl)}" fill="#6b747c" fill-opacity=".35" stroke="#6b747c" stroke-width="${sw}"/>`).join('')).join('')
      +mine.map(pl=>`<path d="${pth(pl)}" class="mine" fill="#0154a7" fill-opacity=".28" stroke="#0154a7" stroke-width="${sw*1.5}"/>`).join('')
      +(st.box?`<path d="${pth(st.tool==='oval'?ringPts(V((st.box.x0+st.box.x1)/2,(st.box.y0+st.box.y1)/2),Math.abs(st.box.x1-st.box.x0)/2,Math.abs(st.box.y1-st.box.y0)/2,40):rectPts(V((st.box.x0+st.box.x1)/2,(st.box.y0+st.box.y1)/2),Math.abs(st.box.x1-st.box.x0),Math.abs(st.box.y1-st.box.y0)))}" fill="#06c0fe" fill-opacity=".25" stroke="#06c0fe" stroke-width="${sw*1.5}"/>`:'')
      +(st.pen.length?`<path d="M${st.pen.map(p=>p.x.toFixed(3)+' '+Y(p.y).toFixed(3)).join('L')}" fill="none" stroke="#06c0fe" stroke-width="${sw*1.5}"/>`+st.pen.map((p,i)=>`<circle cx="${p.x}" cy="${Y(p.y)}" r="${sw*(i?3:4.5)}" fill="${i?'#fff':'#06c0fe'}" stroke="#0154a7" stroke-width="${sw}"/>`).join(''):'');
    const pt=ev=>{const m=svg.getScreenCTM().inverse(), q=new DOMPoint(ev.clientX,ev.clientY).matrixTransform(m);return V(q.x,f.h-q.y);};
    svg.addEventListener('pointerdown',ev=>{
      const p=pt(ev); ev.preventDefault();
      if(st.tool==='pen'){
        if(st.pen.length>2&&dist(p,st.pen[0])<Math.max(f.w,f.h)*0.03){finishPen(f);return;}
        st.pen.push(p); draw(); return;
      }
      svg.setPointerCapture(ev.pointerId);
      if(st.tool==='rect'||st.tool==='oval'){
        st.box={x0:p.x,y0:p.y,x1:p.x,y1:p.y};
        const mv=m=>{const q=pt(m);st.box.x1=q.x;st.box.y1=q.y;const el=svg.querySelector('path:last-of-type');draw2();};
        const draw2=()=>{/* redraw only the picture, keeping this pointer */const b=st.box, tmp=svg.querySelector('.tmp')||svg.appendChild(document.createElementNS('http://www.w3.org/2000/svg','path'));tmp.setAttribute('class','tmp');tmp.setAttribute('fill','#06c0fe');tmp.setAttribute('fill-opacity','.25');tmp.setAttribute('stroke','#06c0fe');tmp.setAttribute('stroke-width',sw*1.5);
          const c=V((b.x0+b.x1)/2,(b.y0+b.y1)/2);tmp.setAttribute('d',pth(st.tool==='oval'?ringPts(c,Math.abs(b.x1-b.x0)/2,Math.abs(b.y1-b.y0)/2,40):rectPts(c,Math.abs(b.x1-b.x0),Math.abs(b.y1-b.y0))));};
        const up=()=>{svg.removeEventListener('pointermove',mv);svg.removeEventListener('pointerup',up);const b=st.box;st.box=null;
          if(Math.abs(b.x1-b.x0)>0.4&&Math.abs(b.y1-b.y0)>0.4){a.shape=st.tool==='oval'?'oval':'rect';a.pts=null;a.w=r100(Math.abs(b.x1-b.x0));a.h=r100(Math.abs(b.y1-b.y0));a.dx=(b.x0+b.x1)/2-f.w/2;a.dy=(b.y0+b.y1)/2-f.h/2;st.tool='move';refresh();}
          draw();};
        svg.addEventListener('pointermove',mv);svg.addEventListener('pointerup',up); return;
      }
      /* move: the addition follows the pointer */
      const dx0=a.dx||0, dy0=a.dy||0;
      const along=isEdgeCut(d)&&(a.side==='left'||a.side==='right');
      const mv=m=>{const q=pt(m);if(along)a.dx=dx0+q.y-p.y;else{a.dx=dx0+q.x-p.x;a.dy=dy0+q.y-p.y;}const now=markPolys(a,d,f);svg.querySelectorAll('.mine').forEach((el,i)=>{if(now[i])el.setAttribute('d',pth(now[i]));});refresh();};
      const up=()=>{svg.removeEventListener('pointermove',mv);svg.removeEventListener('pointerup',up);a.dx=r100(a.dx||0);a.dy=r100(a.dy||0);draw();};
      svg.addEventListener('pointermove',mv);svg.addEventListener('pointerup',up);
    });
    const tool=(id,label)=>h('button',{type:'button',class:'chip'+(st.tool===id?' on':''),'aria-pressed':st.tool===id?'true':'false',onclick:()=>{st.tool=id;st.pen=[];draw();}},label);
    ap(dlg,h('h2',{text:`${d.name} on ${f.name}`}),
      h('div',{class:'chips',style:'margin:0 0 8px'},tool('move','Move'),d.draw==='area'?[tool('rect','Rectangle'),tool('oval','Oval'),tool('pen','Pen')]:null),
      h('div',{class:'sub',style:'margin:0 0 8px',text:st.tool==='pen'?'Click to set each point. Click the first point again, or choose Close Shape, to finish.':st.tool==='move'?'Drag to move it. This is the face laid flat, '+fmtIn(f.w)+' wide by '+fmtIn(f.h)+' high.':'Drag out the '+(st.tool==='oval'?'oval':'rectangle')+' where you want the area.'}),
      svg,
      h('div',{class:'acts'},
        st.tool==='pen'?[h('button',{type:'button',disabled:!st.pen.length,onclick:()=>{st.pen.pop();draw();}},'Undo Point'),h('button',{type:'button',disabled:st.pen.length<3,onclick:()=>finishPen(f)},'Close Shape')]:null,
        h('button',{type:'button',onclick:()=>{a.dx=0;a.dy=0;refresh();draw();}},'Center It'),
        h('button',{type:'button',class:'primary',onclick:close},'Done')));
  }
  function finishPen(f){
    const xs=st.pen.map(p=>p.x), ys=st.pen.map(p=>p.y), cx=(Math.min(...xs)+Math.max(...xs))/2, cy=(Math.min(...ys)+Math.max(...ys))/2;
    a.shape='pen'; a.pts=st.pen.map(p=>[r100(p.x-cx),r100(p.y-cy)]); a.w=r100(Math.max(...xs)-Math.min(...xs)); a.h=r100(Math.max(...ys)-Math.min(...ys)); a.dx=cx-f.w/2; a.dy=cy-f.h/2;
    st.pen=[]; st.tool='move'; refresh(); draw();
  }
  draw(); if(!dlg.open) dlg.showModal();
}

/* STL and STEP export: not part of the CorelDRAW add-on. */
/* ================= the shell: top menu, the step bar and its panel, Library and Admin pages ================= */
let PAGE='builder', LIBTAB='top', ADMSEC='lib:top';
const ICONS={
  x:'<path d="M18 6 6 18"/><path d="m6 6 12 12"/>',
  down:'<path d="m6 9 6 6 6-6"/>', right:'<path d="m9 18 6-6-6-6"/>', left:'<path d="m15 18-6-6 6-6"/>',
  gem:'<path d="M6 3h12l4 6-10 13L2 9Z"/><path d="M11 3 8 9l4 13 4-13-3-6"/><path d="M2 9h20"/>',
  layers:'<path d="m12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83Z"/><path d="m22 17.65-9.17 4.16a2 2 0 0 1-1.66 0L2 17.65"/><path d="m22 12.65-9.17 4.16a2 2 0 0 1-1.66 0L2 12.65"/>',
  pen:'<path d="M12 20h9"/><path d="M16.376 3.622a1 1 0 0 1 3.002 3.002L7.368 18.635a2 2 0 0 1-.855.506l-2.872.838a.5.5 0 0 1-.62-.62l.838-2.872a2 2 0 0 1 .506-.854z"/>',
  receipt:'<path d="M4 2v20l2-1 2 1 2-1 2 1 2-1 2 1 2-1 2 1V2l-2 1-2-1-2 1-2-1-2 1-2-1-2 1Z"/><path d="M14 8H8"/><path d="M16 12H8"/><path d="M13 16H8"/>',
  grip:'<circle cx="9" cy="6" r="1"/><circle cx="15" cy="6" r="1"/><circle cx="9" cy="12" r="1"/><circle cx="15" cy="12" r="1"/><circle cx="9" cy="18" r="1"/><circle cx="15" cy="18" r="1"/>',
  minus:'<path d="M5 12h14"/>', plus:'<path d="M5 12h14"/><path d="M12 5v14"/>'
};
function icon(name,size){const s=document.createElementNS('http://www.w3.org/2000/svg','svg');s.setAttribute('viewBox','0 0 24 24');s.setAttribute('class','ico'+(size?' '+size:''));s.setAttribute('aria-hidden','true');s.innerHTML=ICONS[name]||'';return s;}
/* mockup B: four steps across the top (1 Shape, 2 Granite, 3 Finishing, 4 Engraving). The chosen step's choices fill the
   panel beside the viewer, with Back and Next at the bottom. Only the box around #view3d changed; the 3D functions did not. */
let STEP='shape', FSUB='faces';
const STEPS=[
  ['shape','Shape','Shape and size','The item, its size and the outline of the stone.',stepShape],
  ['granite','Granite','Granite','The granite color of the piece, or of each part.',stepGranite],
  ['finish','Finishing','Finishing','The finish of each face, edges, corners, extras and additions.',tabFinish],
  ['engrave','Engraving','Engraving','The faces that can be engraved, laid flat at true size.',tabEngrave]];
const stepOf=id=>STEPS.find(s=>s[0]===id)||STEPS[0];
/* older names still used by callers: build = shape, finish, engrave; a sub-tab can be given for Finishing */
function openWin(id,sub){const m={build:'shape',shape:'shape',granite:'granite',finish:'finish',engrave:'engrave'}[id];if(!m)return;STEP=m;if(sub)FSUB=sub;}
function goStep(id,sub){openWin(id,sub);PAGE='builder';refresh(true);settleStage();const b=$('#tab');if(b)b.scrollTop=0;}
/* the viewer changes size when the panel changes; redraw it once things have settled */
function settleStage(){[40,340].forEach(t=>setTimeout(()=>{window.dispatchEvent(new Event('resize'));refresh();},t));}
/* the short line under each step name */
let engSum={sig:'',text:''}, engTimer=null;
function stepSum(id){
  const e=LAST.e, it=itemOf(e.itemType);
  try{
    if(id==='shape') return `${it.name} ${fmtD(e.dims.length)} × ${fmtD(e.dims.width)} × ${fmtD(e.dims.height)}`;
    if(id==='granite'){const g=GR[graniteId(P.granite)];const n=Object.keys(P.partGranite||{}).length;return (g?g.name:'Choose a color')+(n?` · ${n} part${n===1?'':'s'} changed`:'');}
    if(id==='finish'){const n=LAST.q.lines.filter(l=>l.kind==='finishing').length;return n?`${n} extra${n===1?'':'s'}`:'Standard finishes';}
    if(id==='engrave'){
      /* working the faces out takes a moment, so it is done a little after the last change */
      const sig=JSON.stringify([ROOT||P,ACTIVE,engraveRules()]);
      /* owner, 2026-12-08: an assembly counts every piece's faces; a face switched off under Engravable is not counted as engravable */
      if(sig!==engSum.sig){clearTimeout(engTimer);engTimer=setTimeout(()=>{try{const fs=(sbMany()?facesSVGAll():facesSVG(LAST.e,LAST.parts)).facets;engSum={sig,text:`${fs.filter(f=>f.engrave).length} of ${fs.length} faces engravable`};}catch(err){engSum={sig,text:''};}renderTabs();},400);}
      return engSum.text||'Faces for engraving';
    }
  }catch(err){}
  return '';
}
/* "+ Add piece" choices (owner, 2026-12-08: "It should give the option of what granite piece is wanted either a tablet, base,
   etc."): every item type the shop offers, except an assembly of its own (Columbarium). A base type goes under the stone (or,
   as a sub-base, under the base); every other type sits on top (or on the ground beside it when there is no base yet). */
const isBaseItem=i=>!!i&&(i.id==='base'||SB_ROLE[i.id]==='base'||/base/i.test(i.name||''));
function addPieceGroups(){
  const list=offered('item',items(),[]).filter(i=>i.family!=='assembly');
  const top=list.filter(i=>!isBaseItem(i)), under=list.filter(isBaseItem);
  const g=[];
  if(top.length) g.push(h('optgroup',{label:'On top'},top.map(i=>h('option',{value:'die:'+i.id},i.name))));
  if(under.length) g.push(h('optgroup',{label:'Underneath'},under.map(i=>h('option',{value:'base:'+i.id},i.name)).concat(under.map(i=>h('option',{value:'subbase:'+i.id},'Sub-base ('+i.name+')')))));
  return g;
}
/* the piece bar (round 14, owner, 2026-12-08): one chip per piece of an assembly, named by item type (Tablet, Tablet 2, Base, Sub-base); a click works on
   that piece, the x removes an added piece (after asking). "+ Add piece" puts a die (tablet), a slant, a base or a sub-base
   with the stone. Not offered for an item type that is an assembly of its own (Columbarium). */
function renderPieces(){
  const bar=$('#pieces'); if(!bar||!ROOT) return; bar.innerHTML='';
  const show=PAGE==='builder'&&itemOf(ROOT.itemType).family!=='assembly';
  bar.hidden=!show; document.body.classList.toggle('sb-pieces',show); if(!show) return;
  const busy=!!(ED.open||ED.inplace);
  if(isStack()) allPieces().forEach(x=>{
    const on=x.uid===ACTIVE, nm=pieceName(x.uid), it=itemOf(x.piece.itemType), d=x.piece.dims||{};
    ap(bar,h('span',{class:'pchip'+(on?' on':'')},
      h('button',{type:'button',class:'pcb','aria-pressed':on?'true':'false',disabled:busy,title:`${nm}: ${it.name} ${fmtD(+d.length||0)} × ${fmtD(+d.width||0)} × ${fmtD(+d.height||0)}${on?'':' (click to work on it)'}`,onclick:()=>setActive(x.uid)},nm),
      x.uid==='main'?null:h('button',{type:'button',class:'pcx','aria-label':'Remove '+nm,title:'Remove '+nm,disabled:busy,onclick:()=>removePieceAsk(x.uid)},icon('x','sm'))));
  });
  ap(bar,h('select',{class:'padd','aria-label':'Add a piece',title:'Put another granite piece with this stone: a tablet, slant or other piece on top, or a base (or sub-base) underneath',disabled:busy,
    onchange:ev=>{const v=ev.target.value;ev.target.value='';if(v)addPieceOf(v);}},
    h('option',{value:''},'+ Add piece'),...addPieceGroups()));
}
/* step 1's Assembly section, shown while the stone has more than one piece: where the piece being worked on sits */
function spotLines(uid){
  const at=LAST&&LAST.place&&LAST.place[uid];
  return ((at&&at.joints)||[]).filter(j=>j.pads&&j.pads.length).map(j=>{const q=j.pads[0], n=j.pads.length, sz=j.side==='top'?fmtD(q.w)+' × '+fmtD(q.d)+' × '+fmtD(q.t):fmtD(q.t)+' × '+fmtD(q.t)+' × '+fmtD(j.h);
    const where=j.side==='top'?'under this piece (rock pitch top of the '+(j.on?pieceName(j.on):'support')+')':'at its '+j.side+' (a rock pitch face beside it)';
    return h('div',{class:'sub',role:'note',text:`Spot joint: ${n} setting ${n===1?'pad':'pads'} ${sz} in ${where}. The piece sits on the highest point of the rock; the pads fill the gap.`});});
}
function assemblySection(){
  const uid=ACTIVE, role=roleOf(uid), pl=placeOf(uid), list=allPieces();
  const sup=list.filter(x=>x.uid!==uid&&SBP.canSit(role,x.role));
  const opts=[['','The ground']].concat(sup.map(x=>{const a=pieceName(x.uid),b=itemOf(x.piece.itemType).name;return [x.uid,a.indexOf(b)===0?a:a+' ('+b+')'];}));
  const on=SBP.supports(SBP.pieces(ROOT)).on;
  /* "Space dies evenly" clears the typed left-right place of every die on the same support (the base this die is on, or
     this base itself) */
  const S=role==='die'?on[uid]:uid, row2=S==null?[]:list.filter(x=>x.role==='die'&&on[x.uid]===S);
  const wideOf=r=>Object.keys(LAST.place||{}).some(k=>LAST.place[k].wide&&roleOf(k)===r), wide=wideOf('die'), wideB=wideOf('base');
  const nParts=(LAST.all||[]).reduce((s,a)=>s+a.parts.length,0), free=!!SBP.freeOf(pl);
  return h('section',null,h('h2',{text:'Assembly'}),
    h('label',{class:'fld'},h('span',{class:'lab',text:'Sits on'}),selI(opts,()=>on[uid]||'',v=>{pl.on=v||null;},{label:'Sits on'})),
    h('div',{class:'two'},
      h('label',{class:'fld'},h('span',{class:'lab',text:'Left-right offset (blank = automatic)'}),numI(()=>pl.x,v=>{pl.x=v;},{nullable:true,min:-240,step:0.25,label:'Left-right offset (blank = automatic)',ph:'Automatic'})),
      on[uid]!=null?h('label',{class:'fld'},h('span',{class:'lab',text:'Setback from front edge (blank = centred)'}),numI(()=>pl.setback,v=>{pl.setback=v;},{nullable:true,min:-120,step:0.25,label:'Setback from front edge (blank = centred)',ph:'Centred'}))
      /* Move3D: a piece on the ground can be set forward or back too (+ is to the front) */
      :h('label',{class:'fld'},h('span',{class:'lab',text:'Front-back offset (blank = in line)'}),numI(()=>pl.z,v=>{pl.z=v;},{nullable:true,min:-240,step:0.25,label:'Front-back offset (blank = in line)',ph:'In line'}))),
    /* Move3D: a piece put down in Free mode stays where it was put until it is put back */
    free?h('div',{class:'sub warn',role:'status'},h('span',{text:'Placed freely (Free mode in the 3D view): it stays where it was put, and the offsets above wait until it is put back. '}),
      h('button',{class:'link',type:'button',onclick:()=>{delete pl.free;refresh(true);}},'Put back on its support')):null,
    /* round 14 review: a piece on the ground can be moved left or right too (pieces on the ground stand side by side) */
    h('div',{class:'sub',text:(on[uid]!=null?"Left-right offset: this piece's centre from the centre of what it sits on, in inches (+ is to the right). Setback: from the front edge of what it sits on to this piece's front. Blank: dies are spaced evenly and centred front to back.":"This piece stands on the ground. Pieces placed on it sit on its top. Pieces on the ground stand side by side; Left-right offset puts this piece's centre that far from the middle, in inches (+ is to the right); Front-back offset sets it forward (+) or back.")+" In the 3D view, right-drag a piece to move it."}),
    row2.length>1?h('button',{class:'link',type:'button',onclick:()=>{row2.forEach(x=>{placeOf(x.uid).x=null;});refresh(true);}},'Space dies evenly'):null,
    /* Move3D step 2 (owner, 2026-12-14): on a rock pitch face the piece rests on the rock's highest point and a spot joint
       (setting pads) fills the gap; shown grey in the 3D view, sent with the piece (spotJoints), not priced */
    ...spotLines(uid),
    wide?h('div',{class:'sub warn',role:'status',text:'The dies are wider than the base: they are set side by side, touching, centred on it.'}):null,
    wideB?h('div',{class:'sub warn',role:'status',text:'The base is wider than the sub-base it sits on.'}):null,
    nParts>60?h('div',{class:'sub warn',role:'status',text:`This stone has ${nParts} parts. CorelDRAW draws at most 60: take a piece or some wings off.`}):null);
}
function renderTabs(){
  renderPieces();
  const top=$('#topnav'); top.innerHTML='';
  [['builder','Builder'],['library','Library']].concat(ADMIN?[['admin','Admin']]:[]).forEach(([id,label])=>ap(top,h('button',{type:'button',class:PAGE===id?'on':'','aria-current':PAGE===id?'page':null,onclick:()=>{PAGE=id;LIB.msg='';refresh(true);window.scrollTo(0,0);settleStage();}},label)));
  const nav=$('#stepnav'); nav.innerHTML='';
  $('#steps').classList.toggle('paged',PAGE!=='builder');
  STEPS.forEach(([id,label],i)=>ap(nav,h('button',{type:'button',class:'step'+(PAGE==='builder'&&STEP===id?' on':''),'aria-current':PAGE==='builder'&&STEP===id?'step':null,onclick:()=>goStep(id)},
    h('span',{class:'n',text:String(i+1)}),h('span',{class:'t'},h('b',{text:label}),h('span',{class:'ss',text:stepSum(id)})))));
  /* a narrow docker shows only a step or two: slide the chosen step into sight (only the step bar scrolls, never the page) */
  const on=nav.querySelector('.step.on');
  if(on&&nav.scrollWidth>nav.clientWidth){const nb=nav.getBoundingClientRect(), ob=on.getBoundingClientRect();
    if(ob.left<nb.left) nav.scrollLeft-=nb.left-ob.left; else if(ob.right>nb.right) nav.scrollLeft+=ob.right-nb.right;}
}
function renderTab(viewOnly){
  const app=$('#app'), page=$('#page'), host=$('#wins');
  app.classList.toggle('paged',PAGE!=='builder'); page.classList.toggle('gone',PAGE==='builder');
  const ins=$('#sbInsert'); if(ins) ins.classList.toggle('dim',!!(typeof ED!=='undefined'&&ED.open)||MED.open);
  if(PAGE!=='builder'){ if(!viewOnly){const act=document.activeElement;if(act&&page.contains(act)&&act.tagName==='INPUT'&&act.type==='range')return;page.innerHTML='';if(PAGE==='admin'&&ADMIN)adminPage(page);else{PAGE='library';libraryPage(page);}} return; }
  if(page.firstChild) page.innerHTML='';
  /* the point editor needs the whole viewer, so the panel steps aside while it is open */
  host.classList.toggle('gone',!!(typeof ED!=='undefined'&&ED.open));
  /* owner, 2026-12-10: while the Model Builder is open it takes the panel (modelEditor) */
  const [id,,title,desc,fn]=MED.open?['model','','Model Builder','The settings and parts of the model. The stone shows it as you type.',modelEditor]:stepOf(STEP), n=STEPS.findIndex(s=>s[0]===id);
  let el=host.querySelector('section.pstep'), fresh=false;
  if(!el||el.dataset.step!==id){
    host.innerHTML='';
    el=h('section',{class:'pstep','data-step':id,'aria-label':title},
      h('header',{class:'phead'},h('h3',{text:n<0?title:`${n+1} · ${title}`}),h('p',{text:desc}),h('div',{class:'subtabs',role:'tablist','aria-label':title})),
      h('div',{class:'pbody winbody panel',id:'tab'}),
      h('footer',{class:'pfoot'}));
    host.append(el); fresh=true;
  }
  /* a view-only refresh (no panel change) leaves the panel as it is */
  if(viewOnly&&!fresh) return;
  /* sub-tabs: the parts on the Granite step, the five kinds on the Finishing step */
  const st=el.querySelector('.subtabs'); st.innerHTML='';
  const subBtn=(on,label,count,click)=>h('button',{type:'button',role:'tab',class:on?'on':'','aria-selected':on?'true':'false',onclick:click},label,count==null?null:h('span',{class:'cnt',text:String(count)}));
  /* owner, 2026-12-10: a model with many parts (a columbarium's doors) picks its part from a list, not a row of tabs */
  if(id==='granite'&&LAST.parts.length>8){
    ap(st,h('label',{class:'fld'},h('span',{class:'lab',text:'Granite of'}),h('select',{value:GPK.part,'aria-label':'Granite of which part',onchange:ev=>{GPK.part=ev.target.value;refresh(true);}},
      h('option',{value:''},'Whole piece'),LAST.parts.map(p=>h('option',{value:p.id},p.name+(P.partGranite&&P.partGranite[p.id]?' (own granite)':''))))));
  } else if(id==='granite'&&LAST.parts.length>1){
    ap(st,subBtn(!GPK.part,'Whole piece',null,()=>{GPK.part='';refresh(true);}),LAST.parts.map(p=>subBtn(GPK.part===p.id,p.name,null,()=>{GPK.part=p.id;refresh(true);})));
  } else if(id==='finish'){
    const subs=finishSubs(); if(!subs.some(s=>s[0]===FSUB)) FSUB='faces';
    ap(st,subs.map(([sid,label,cnt])=>subBtn(FSUB===sid,label,cnt,()=>{FSUB=sid;refresh(true);const b=$('#tab');if(b)b.scrollTop=0;})));
  }
  st.classList.toggle('gone',!st.firstChild);
  const body=el.querySelector('.pbody'), keep=fresh?0:body.scrollTop;
  body.innerHTML=''; fn(body); if(id==='shape'||id==='engrave') tidyPanel(body,id);
  body.scrollTop=keep;
  const ft=el.querySelector('.pfoot'); ft.innerHTML='';
  const prev=n<0?null:STEPS[n-1], next=n<0?null:STEPS[n+1];
  /* the end of the steps: the navy Request Quote button (sb-corel.js SBX.quoteButton; it is navy only when it can make the quote) */
  document.body.classList.remove('sb-quote-ready');
  ap(ft,prev?h('button',{type:'button',class:'link',onclick:()=>goStep(prev[0])},'Back'):h('span'),
    next?h('button',{type:'button',class:'nextbtn',onclick:()=>goStep(next[0])},'Next: '+next[1]):(n<0?h('span'):SBX.quoteButton?SBX.quoteButton():h('span')));
}
/* 3D only: a row of the faces of the part, to pick one without clicking the model */
function renderFacePick(){
  const fp=$('#facepick'); if(!fp) return; fp.innerHTML='';
  const show=PAGE==='builder'&&VIEW==='3d'&&!(typeof ED!=='undefined'&&ED.open);
  fp.classList.toggle('gone',!show); if(!show) return;
  const pt=LAST.parts.find(p=>p.id===PART)||LAST.parts[0];
  ap(fp,h('span',{class:'lab',text:'Pick a face:'}),pt.fdefs.filter(f=>hasTag(pt,f.id)).map(f=>{
    const key=pt.id+'.'+f.id, st=faceState(LAST.e,key), on=SEL===key;
    return h('button',{type:'button',class:on?'on':'','aria-pressed':on?'true':'false',title:f.label+', '+finOf(st.finish).name,onclick:()=>select(key)},h('i',{class:'fdot f-'+lookOf(st.finish),'aria-hidden':'true'}),f.label);
  }));
}
/* the price lines, from the total beside the navy button */
function renderPrice(){
  const pp=$('#pricePop'); if(!pp||pp.hidden) return; pp.innerHTML='';
  /* an assembly: every piece's lines (each named by its piece) and the stone's total; the heading is the stone's (its root) */
  const many=!!(LAST.all&&LAST.all.length>1), q=LAST.qAll||LAST.q, e=many?LAST.all[0].e:LAST.e, it=itemOf(e.itemType);
  ap(pp,h('div',{class:'pph'},h('b',{text:(many?ROOT.name:P.name)||it.name}),h('button',{type:'button',class:'icon-btn','aria-label':'Close the price lines',onclick:()=>togglePrice(false)},icon('x','sm'))),
    /* owner, 2026-12-10: a model's lines under its name, with its niches and doors */
    (md=>md?h('div',{class:'sub',style:'margin:0 0 6px'},h('b',{text:md.t.name+': '}),modelSummary(md.lay)):null)(!many&&e.model?modelOfPiece(e):null),
    h('div',{class:'sub',style:'margin:0 0 8px',text:`${it.name} ${fmtD(e.dims.length)} × ${fmtD(e.dims.width)} × ${fmtD(e.dims.height)}${many?' and '+(LAST.all.length-1)+' more '+(LAST.all.length===2?'piece':'pieces'):''} · prices from DeepCarve`}),
    q.lines.map(l=>{const w=SBX.priceWord(l.state,l.amount,l.note);return h('div',{class:'pl'},h('span',null,l.label,l.addition?h('span',{class:'tag',text:'Addition'}):l.kind==='finishing'?h('span',{class:'tag',text:'Finishing'}):null),
      h('b',{class:w.cls,title:w.tip,text:w.text}));}),
    (w=>h('div',{class:'pl tot'},h('span',{text:'Total'}),h('b',{class:w.cls,title:w.tip,text:w.text})))(SBX.priceWord(q.state,q.total)),
    /* Request Quote: the quote's status and an outline button (sb-corel.js, SBX.quoteBlock); the navy one ends the steps */
    window.SBX&&SBX.quoteBlock?SBX.quoteBlock():null);
  const s=$('#steps').getBoundingClientRect(); pp.style.top=Math.round(s.bottom+6)+'px';
}
function togglePrice(on){
  const pp=$('#pricePop'), sm=$('#summary'); if(!pp) return;
  pp.hidden=on==null?!pp.hidden:!on; sm.setAttribute('aria-expanded',pp.hidden?'false':'true'); renderPrice();
}
$('#summary').addEventListener('click',ev=>{ev.stopPropagation();togglePrice();});
document.addEventListener('click',ev=>{const pp=$('#pricePop');if(pp&&!pp.hidden&&!pp.contains(ev.target))togglePrice(false);});
document.addEventListener('keydown',ev=>{const pp=$('#pricePop');if(ev.key==='Escape'&&pp&&!pp.hidden){togglePrice(false);$('#summary').focus();}});

/* ---------- Library: everyone can browse and use; editing is in Admin ---------- */
const LIBTABS=CATS.concat([['colors','Colors']]);
function libraryPage(page){
  ap(page,h('div',{class:'pagehead'},h('h1',{text:'Library'}),h('p',{text:'Shapes and granite colors that can go on a piece. Choose Use to put one on the piece you are building.'+(ADMIN?' To add or change them, go to Admin.':'')})),
    h('nav',{class:'ptabs','aria-label':'Library sections'},LIBTABS.map(([id,label])=>h('button',{type:'button',class:LIBTAB===id?'on':'','aria-current':LIBTAB===id?'true':null,onclick:()=>{LIBTAB=id;LIB.msg='';LIB.q='';refresh(true);}},label))));
  const body=h('div',{class:'pagebody'}); ap(page,body);
  if(LIBTAB==='colors') colorLibrary(body,false); else {LIB.cat=LIBTAB;shapeLibrary(body,false);}
}

/* ---------- Colors: every granite, with how tight its pattern is drawn ---------- */
const CLIB={q:'',fam:''};
let tileErrSaid=false;   // a failing shared folder says so once per run of failures, not on every drag
/* each color waits for its own pause (TILE_WAIT), so moving a second color soon after the first does not drop the first;
   the size saved is the one kept in TILE_PEND, not the record on the page (which a re-read of the lists may have replaced) */
function setTile(id,v){
  const n=Math.max(2,Math.min(48,Math.round(v))); let r=grRec(id);
  /* the placeholder has the name the shared folder will give the record, so the save replaces it */
  if(!r){r={id:safeId('granite_'+id),cat:'granite',rid:id};S.defs.push(r);} r.scale=n; TILE_PEND[id]=n;
  /* only the pattern size is in this record; the color's words are in their own (color_<id>) */
  clearTimeout(TILE_WAIT[id]); TILE_WAIT[id]=setTimeout(()=>{delete TILE_WAIT[id];const size=TILE_PEND[id];
    storeSet('defs','granite_'+id,{cat:'granite',rid:id,scale:size}).then(()=>{tileErrSaid=false;}).catch(err=>{if(tileErrSaid)return;tileErrSaid=true;sayErr(err,'The pattern size could not be saved in the shared folder.');})
      .then(()=>{if(TILE_PEND[id]===size)delete TILE_PEND[id];});},600);
}
/* Reset takes off the pattern size only; a changed name or note stays (Back to standard takes off the words only).
   The size is taken off the page only once the shared folder has let it go. */
async function resetTile(id){
  clearTimeout(TILE_WAIT[id]); delete TILE_WAIT[id]; delete TILE_PEND[id];
  try{await (SAVING['defs/'+safeId('granite_'+id)]||Promise.resolve()).catch(()=>{});await storeDelRecs('granite',id);}
  catch(err){sayErr(err,'The pattern size could not be reset in the shared folder.');}refresh(true);}
/* Edit of a color (Admin): its words, saved in place for every PC in color_<id>. Only the words that differ from the
   shipped ones are kept, so a later release's correction of the others still comes through. */
function openColorEdit(g){
  const fams=[...new Set(Object.values(GR_STD).map(x=>x.family))].sort();
  openForm('Edit '+g.name,[{k:'name',label:'Name'},{k:'code',label:'Code'},{k:'family',label:'Color Family',opts:fams.map(x=>[x,famLabel(x)])},{k:'origin',label:'Origin'},{k:'note',label:'Note'}],
    {name:g.name,code:g.code,family:g.family,origin:g.origin,note:g.note},async v=>{
      const std=GR_STD[g.id], data={cat:'color',rid:g.id};
      GR_TEXT.forEach(k=>{data[k]=String(v[k]==null?'':v[k]).trim().slice(0,k==='note'?400:60);});
      if(diffFromShipped(data,k=>std[k],{keys:GR_TEXT})) await storeSet('defs','color_'+g.id,data); else if(colorRec(g.id)) await storeDelRecs('color',g.id);
    },'Update');
}
function colorLibrary(box,manage){
  const fams=[...new Set(Object.values(GR).map(g=>g.family))].sort(), q=CLIB.q.trim().toLowerCase();
  const list=Object.values(GR).filter(g=>(manage||visible('granite',g))&&(!CLIB.fam||g.family===CLIB.fam)&&(!q||(g.name+' '+g.code+' '+g.family+' '+famLabel(g.family)+' '+g.origin).toLowerCase().includes(q)));
  ap(box,h('div',{class:'tools'},
    h('input',{type:'text',class:'search',value:CLIB.q,placeholder:'Search by name or code','aria-label':'Search colors',oninput:ev=>{CLIB.q=ev.target.value;},onchange:()=>refresh(true)}),
    selI([['','All color families']].concat(fams.map(x=>[x,famLabel(x)])),()=>CLIB.fam,v=>CLIB.fam=v,{label:'Color family'}),
    h('span',{class:'sub',style:'margin:0',text:`${list.length} of ${Object.keys(GR).length} colors. Each preview shows 24" of stone.`})));
  if(manage) ap(box,h('div',{class:'sub',style:'margin:-6px 0 12px',text:'Pattern size is how many inches of stone one repeat of the photo covers. Smaller makes the grain tighter. It is saved for everyone.'}));
  if(manage&&SBHost.inHost) ap(box,h('div',{class:'sub',style:'margin:-6px 0 12px',text:'In CorelDRAW, a granite that is in the granite library is drawn in the views and the 3D model with the library picture at the library\u2019s own tile size, the same as on the drawing. That tile size is changed with the Granite tools. The pattern size here only changes the builder\u2019s own swatches.'}));
  const grid=h('div',{class:'cgrid'});
  list.forEach(g=>{
    const prev=h('div',{class:'cprev',role:'img','aria-label':g.name+' at its pattern size'}), out=h('output',{text:tileIn(g.id)+'"'});
    let rs=null;
    const paint=()=>{if(typeof rng!=='undefined'&&rng)rng.style.setProperty('--p',((tileIn(g.id)-2)/46*100)+'%');prev.style.backgroundImage=`url(${tileOf(g.id)})`;prev.style.backgroundSize=(120*tileIn(g.id)/24)+'px';out.textContent=tileIn(g.id)+'"';if(rs)rs.classList.toggle('gone',!tileSet(g.id));};
    const rng=h('input',{type:'range',min:2,max:48,step:1,value:tileIn(g.id),'aria-label':'Pattern size of '+g.name+', in inches',oninput:ev=>{setTile(g.id,+ev.target.value);paint();refresh();}});
    paint();
    const step=d=>{setTile(g.id,tileIn(g.id)+d);rng.value=tileIn(g.id);paint();refresh();};
    ap(grid,h('div',{class:'ccard'},prev,h('div',{class:'cinfo'},
      h('strong',{text:g.name}),
      h('small',{text:(g.code?g.code+' · ':'')+famLabel(g.family)+' · '+(g.group==='Domestic granite'?'Domestic':'Imported')}),
      h('small',{title:g.note,text:g.origin+(hasPhoto(g.id)?'':' · drawn swatch')}),
      manage&&(grChanged(colorRec(g.id))||hiddenOf('granite',g))?h('div',{class:'ltags'},grChanged(colorRec(g.id))?stat('Changed','amber','The shop changed this color'):null,hiddenOf('granite',g)?stat('Hidden','','Not offered in the Library or the builder'):null):null,
      manage?h('div',{class:'czoom'},h('button',{type:'button','aria-label':'Tighter pattern for '+g.name,title:'Tighter',onclick:()=>step(-1)},icon('minus','sm')),rng,h('button',{type:'button','aria-label':'Looser pattern for '+g.name,title:'Looser',onclick:()=>step(1)},icon('plus','sm')),out):null,
      h('div',{class:'cacts'},
        h('button',{class:'link',type:'button','aria-label':'Use '+g.name,onclick:()=>{P.granite=g.id;PAGE='builder';openWin('granite');refresh(true);}},'Use'),
        manage?null:h('small',{text:'Pattern '+tileIn(g.id)+'"'}),
        manage?(rs=h('button',{class:'link',type:'button',onclick:()=>resetTile(g.id)},'Reset to '+tileStd(g.id)+'"')):null,
        manage&&GR_STD[g.id]?h('button',{class:'link',type:'button','aria-label':'Edit '+g.name,onclick:()=>openColorEdit(g)},'Edit'):null,
        manage&&grChanged(colorRec(g.id))?h('button',{class:'link',type:'button',onclick:()=>backToStd('color',g.id,g.name)},'Back to standard'):null,
        manage&&!GR_STD[g.id]?h('small',{text:'Shop granite: change it with the Granite tools.'}):null,
        manage&&GR_STD[g.id]&&canHide('granite',g.id)?h('button',{class:'link',type:'button',onclick:()=>setHidden('granite',g.id,!hiddenOf('granite',g),g.hidden)},hiddenOf('granite',g)?'Show':'Hide'):null))));
    if(rs) rs.classList.toggle('gone',!tileSet(g.id));
  });
  ap(box,list.length?grid:h('div',{class:'sub',text:'No colors match.'}));
}

/* ---------- Admin: one menu for every setting: in shapebuilder/sb-admin.js (SB.makeAdminMenu), moved there unchanged on 2026-12-07 ---------- */
const {adminPage}=window.SB.makeAdminMenu({
  h,ap,CATS,finishes,adds,members,refresh,defList,LIB,shapeLibrary,engraveAdmin,itemTypeList,ADD_DRAW,colorLibrary,LIVE});
/* every dialog has a close X at its top right, as the design system's Dialog does */
new MutationObserver(()=>{const d=$('#dlg');if(!d||!d.firstChild||d.querySelector(':scope > .dlgx'))return;d.append(h('button',{class:'dlgx',type:'button','aria-label':'Close',onclick:()=>d.close()},icon('x','sm')));}).observe(document.getElementById('dlg'),{childList:true});

/* ---------- pen tool editor: in shapebuilder/sb-pen.js (SB.makePen), moved there unchanged on 2026-12-07 ---------- */
const {canSym,isLeftHalf,isCenter,partnerOf,openEditor,setSlot,insertCore,dragCore,smoothCore,deleteCore}=window.SB.makePen({
  $,h,V,lerp,dist,norm,clone,N,DEFAULTS,KIND_ONE,mirrorVec,mirrorNode,isSym,sampleNodes,sayErr,storeSet,encodeType,jobTypes,customTypes,stdTypes,
  typeOf,groupsFor,ED,setPath,refresh,LIB,saveStdShape,LIVE,edLoadTop,edSetCrown,edSetProfile,edCrownOn,edSetSlope,edSlopeStyle,edTopFields,topPicked,
  edFrame,edPrevDef,parseDim,fmtIn,frac,snapQ,edTemplates,thumb});

/* ================= DeepCarve for CorelDRAW: what the add-on side (shapebuilder/sb-corel.js) may use =================
   New code, written for the port. It only reads the builder's results; it does not change how a piece is built. */
/* the finish id of any surface key (lookForKey gives its look, this gives the finish itself) */
function sbFinishOfKey(e,key){
  const [pid,fid]=key.split('.');
  if(fid&&fid.startsWith('a_')) return addFinish((e.additions||[]).find(x=>x.uid===fid.slice(2)));
  if(fid&&fid.startsWith('c_')){const c=e.corners[fid.slice(2)];return c?c.finish:'sawn';}
  if(fid&&fid.startsWith('e_')){const [id,n]=fid.slice(2).split('#');if(n)return segFinish(e,pid,id,+n);const ed=(e.edges||{})[pid+'.'+id];return ed&&ed.finish||'polished';}
  if(fid&&fid.startsWith('b_')) return bandFinish(e);
  return faceState(e,key).finish;
}
const sbXY=p=>[+p.x.toFixed(4),+p.y.toFixed(4)];
const sbRing=r=>'M'+r.map(p=>(+p.x.toFixed(4))+' '+(+p.y.toFixed(4))).join('L')+'Z';
/* one view of a part, in inches, y up: the model's own points, outline and through cut-outs */
/* one view of a part, in inches, y up: the model's own points, outline and through cut-outs. kf: the key a surface has for the
   add-on (an added piece of an assembly is sent under its own ids, contract A2; the root's keys are as they always were) */
function sbView(e,pt,shape,holes,areas,kf){
  kf=kf||(k=>k);
  const poly=shape.poly||[], xs=poly.map(p=>p.x), ys=poly.map(p=>p.y), hs=(holes||[]).filter(r=>r&&r.length>2);
  return {path:[poly].concat(hs).filter(r=>r.length>1).map(sbRing).join(' '),outline:poly.map(sbXY),holes:hs.map(r=>r.map(sbXY)),
    runs:(shape.pieces||[]).map(pc=>({tag:pc.tag,key:kf(pt.id+'.'+pc.tag),finish:sbFinishOfKey(e,pt.id+'.'+pc.tag),points:pc.p.map(sbXY)})),
    areas:areas||[],width:poly.length?+(Math.max(...xs)-Math.min(...xs)).toFixed(4):0,height:poly.length?+(Math.max(...ys)-Math.min(...ys)).toFixed(4):0};
}
const SB_ROLE={tablet:'die',base:'base',flush:'flush',bevel:'bevel',slant:'slant',benchTop:'bench-top',benchLegs:'bench-leg',benchPed:'bench-pedestal',ledger:'ledger',vase:'vase',cross:'cross',coping:'coping',footstone:'footstone',pedestal:'pedestal',custom:'custom',
  lwall:'wall',rwall:'wall',back:'back',shelf:'shelf',door1:'door',door2:'door',cap:'cap'};
/* owner, 2026-12-10 (review): a model part's role as the add-on knows it (where the stone stands in the 3D Proof, the piece
   type of its tag): the part's own role when the add-on knows that word (wall, door, cap, pedestal ...), else the role of the
   item type it is priced as (the seat a bench top, a leg a bench leg, an urn floor a base), so a bench stands beside the
   monument as it did before models, not on its base row */
const ADDON_ROLES=new Set(Object.values(SB_ROLE));
const modelRole=pt=>{const r=String(pt.role||SB_ROLE[pt.id]||pt.id);return ADDON_ROLES.has(r)?r:((pt.priceItem&&SB_ROLE[pt.priceItem.id])||r);};
/* ---- the stone's pieces at the edge to the add-on (round 14, owner, 2026-12-08; docs\ShapeBuilder_Bridge.md A1-A5) ----
   Every export below is made per piece (the ...Of functions, each given one entry of LAST.all) and renamed only here: the root's
   ids and keys stay as they always were ('main', 'main.front'); an added piece's 'main' becomes its uid ('p2', 'p2.front'). A
   single stone gives exactly what it gave before. */
const sbAll=()=>(LAST&&LAST.all&&LAST.all.length)?LAST.all:[{uid:'main',role:'die',e:LAST.e,parts:LAST.parts,q:LAST.q,off:[0,0,0]}];
const sbMany=()=>sbAll().length>1;
/* some of the builder's helpers read P: P is the piece being exported while its export is made */
const asPiece=(a,fn)=>withPiece(pieceOf(a.uid)||P,fn);
/* the money DeepCarve gave this piece alone (when every line of it is priced), and how many of its lines still ask */
function pieceQuote(a){const L=(a.q&&a.q.lines)||[], open=L.filter(l=>l.state!=='site').length;return {total:open||!L.length?null:+L.reduce((s,l)=>s+(l.amount||0),0).toFixed(2),requestForQuote:open};}
/* the parts of one piece as the add-on draws them (Bridge 3.4). ref: the root's place and its first part's position; every
   position is measured from there, so a base under the die has a negative y (SbDraw reads relative positions). many: an
   assembly, whose parts also carry their own item type, piece, piece role, finish grid and quote (contract A4) */
function sbExportOf(a,ref,many){
  const e=a.e, parts=a.parts, it=itemOf(e.itemType), asm=it.family==='assembly', off=a.off||[0,0,0], K=k=>SBP.key(a.uid,k), R=id=>SBP.partId(a.uid,id);
  const area=(kind,key,name,poly)=>({kind,key:key?K(key):key,name,finish:key?sbFinishOfKey(e,key):null,points:poly.map(sbXY)});
  const grid=many?sbFinishGridOf(a):null, pq=many?pieceQuote(a):null;
  return parts.map(pt=>{
    const fr=pt.front, areas=[];
    if(fr.wings) fr.wings.polys.forEach(w=>areas.push(area('wing',pt.id+'.'+w.key,w.key==='wingL'?'Left Wing Face':'Right Wing Face',w.poly)));
    (fr.zones||[]).forEach(z=>areas.push(area('zone',pt.id+'.'+z.key,keyLabel(parts,pt.id+'.'+z.key),z.poly)));
    (pt.extras||[]).filter(x=>x.t.depth!=='through').forEach(x=>areas.push(area(x.t.depth==='recess'?'recess':'surface',null,x.t.name,x.poly)));
    const faces={}; pt.fdefs.filter(f=>hasTag(pt,f.id)).forEach(f=>{faces[f.id]=faceState(e,pt.id+'.'+f.id).finish;});
    const bands=sbBandsOf(e,pt,K);
    const gid=gOf(e,pt.id), rel=k=>+((off[k]+pt.pos[k])-(ref.off[k]+ref.pos[k])).toFixed(4);
    const o={id:R(pt.id),role:many&&a.role==='subbase'?'sub-base':(asm?modelRole(pt):(SB_ROLE[it.id]||'custom')),name:pt.name,
      granite:{id:gid,name:GRANITE[gid]||gid,key:SBX.libraryKey(gid)},
      size:{length:pt.dims.length,width:pt.dims.width,height:pt.dims.height},
      position:{x:rel(0),y:rel(1),z:rel(2)},
      /* owner, 2026-12-10: a ridge or apex top is drawn on the stone (its outline as seen from the front, to the full Height) */
      front:Object.assign(sbView(e,pt,fr.crown?Object.assign({},fr,{poly:fr.crown.whole}):fr,pt.holes||[],areas,K),{bands}),faces,looks:shopLooks(Object.values(faces).concat(bands.map(b=>b.finish).filter(Boolean)))};
    if(many){
      o.itemType=SBX.itemInfo?SBX.itemInfo(it):{id:it.id,name:it.name,family:it.family,axis:it.axis,deepcarve:null};
      o.piece=a.uid; o.pieceRole=a.role==='subbase'?'subbase':(a.role==='base'?'base':'die');
      if(a.uid==='main'&&pt===parts[0]) o.primary=true;
      o.finishGrid=grid; o.quote=pq;
      /* Move3D step 2 (Bridge A3): the spot joint under (or beside) the piece, on its first part: setting pads that fill the gap
         left by a rock pitch face. Each pad {x, y, z, w, d, t} in inches from this part's position (x, z the centre, y the bottom);
         not granite, not priced (an older add-on ignores it) */
      if(pt===parts[0]&&a.joints&&a.joints.length) o.spotJoints=a.joints.map(j=>({side:j.side,gap:j.h,on:j.on?SBP.partId(j.on,'main'):null,
        pads:j.pads.map(q=>({x:+(q.x-pt.pos[0]).toFixed(4),y:+(q.y-pt.pos[1]).toFixed(4),z:+(q.z-pt.pos[2]).toFixed(4),w:q.w,d:q.d,t:q.t}))}));
    }
    return o;
  });
}
/* owner, 2026-12-08: "the margin is not showing on the artboard from the front view and I would like the chamfers to be jointed
   on the drawing. We should basically show the drawing on the artboard the same way we do in the 2D shape builder." The edge
   bands (a base's polished margin, chamfers and bevels, mitred where they meet: bandsFor, as drawFront paints them) and the
   wings and zones whose finish is not the part's (sbDrawnFinish) as their exact polygons, part-local inches, y up, so SbDraw
   draws each over the part in its own finish (front.bands; an older add-on ignores them). Pure but for the builder's helpers. */
function sbBandsOf(e,pt,K){
  K=K||(k=>k);
  const fr=pt.front, out=[], drawn=sbDrawnFinish(e,pt), XY=a=>a.map(sbXY);
  try{
    const tagged=(fr.pieces||[]).map(pc=>({key:pt.id+'.'+pc.tag,tag:pc.tag,p:pc.p}));
    bandsFor(e,pt,'front',tagged).forEach(b=>{if(!b.p||b.p.length<2||!b.inner||b.inner.length<2) return;
      /* below (owner, 2026-12-10): how far a border's band lies below the polish, in inches; only on such a band */
      out.push(Object.assign({kind:'band',key:K(b.key),name:b.name,finish:b.fin||sbFinishOfKey(e,b.key),look:b.look||null,w:+(+b.w||0).toFixed(4),
        points:XY(b.p.concat(b.inner.slice().reverse())),inner:XY(b.inner)},b.below>0?{below:+(+b.below).toFixed(4)}:{}));});
  }catch(err){console.error('shape builder: the edge bands of '+pt.name+' were not sent',err);}
  const area=(kind,k,name,poly)=>{const f=sbFinishOfKey(e,k); if(!f||f===drawn||!poly||poly.length<3) return;
    out.push({kind,key:K(k),name,finish:f,look:lookOf(f)||null,w:0,points:XY(poly),inner:[]});};
  if(fr.wings&&fr.wings.faces!=='back') fr.wings.polys.forEach(w=>area('wing',pt.id+'.'+w.key,w.key==='wingL'?'Left Wing Face':'Right Wing Face',w.poly));
  (fr.zones||[]).forEach(z=>area('zone',pt.id+'.'+z.key,z.key,z.poly));
  /* a ridge or apex top seen from the front: its area in the Top's finish (when that is not the part's), and the line where
     it meets the front face (a band with no width is drawn as its inner line, SbDraw.DrawBands) */
  if(fr.crown) (fr.crown.parts||[]).forEach(c=>{
    if(!c.poly||c.poly.length<3) return; const k=pt.id+'.top'; area('zone',k,'top',c.poly);
    out.push({kind:'band',key:K(k),name:'top line',finish:sbFinishOfKey(e,k),look:lookForKey(e,k)||null,w:0,points:XY(c.poly),inner:XY([V(c.xa,c.y0),V(c.xb,c.y0)])});
  });
  return out;
}
/* the end view of one piece's parts: x is the part's z from the root's (the setback shows), y its height from the root's.
   many (an assembly): x is minus the z (round 14 review): the end view's outline has the front at its left (x = 0, as the
   builder's own end view draws it), so a piece further to the front is further LEFT; with +z the setback came out mirrored.
   A single stone sends exactly what it always did. */
function sbEndOf(a,ref,many){
  const e=a.e, off=a.off||[0,0,0], K=k=>SBP.key(a.uid,k), R=id=>SBP.partId(a.uid,id);
  return a.parts.map(pt=>{const sec=pt.lift?pt.lift.section(pt.lift.hR):pt.prof;
    const dz=(off[2]+pt.pos[2])-(ref.off[2]+ref.pos[2]);
    return Object.assign({id:R(pt.id),name:pt.name,position:{x:+(many?(dz?-dz:0):dz).toFixed(4),y:+((off[1]+pt.pos[1])-(ref.off[1]+ref.pos[1])).toFixed(4)}},sbView(e,pt,sec,[],[],K));});
}
/* the stone as the add-on draws it (docs\ShapeBuilder_Bridge.md 3.4): every piece's parts, root first then the stack in order */
function sbExport(){
  const all=sbAll(), many=all.length>1, r=all[0], ref={off:r.off||[0,0,0],pos:r.parts[0].pos}, out=[], end=[];
  all.forEach(a=>asPiece(a,()=>{out.push(...sbExportOf(a,ref,many));sbEndOf(a,ref,many).forEach(v=>end.push({v,a}));}));
  let ends=end;
  if(many){
    /* dies in a row on one support, alike in place front to back, thickness and height, show one end: only the rightmost
       die's end is drawn; the others are marked noEnd, so the add-on gives their faces views of their own (contract A4) */
    const sup=SBP.supports(SBP.pieces(ROOT)).on, near=(x,y)=>Math.abs(x-y)<1e-3, dies=all.filter(a=>a.role==='die'), gone=new Set();
    dies.forEach(a=>{if(dies.some(b=>b!==a&&sup[b.uid]===sup[a.uid]&&near(b.off[2],a.off[2])&&near(b.e.dims.width,a.e.dims.width)&&near(b.e.dims.height,a.e.dims.height)&&b.off[0]>a.off[0]+1e-6))gone.add(a.uid);});
    ends=end.filter(x=>!gone.has(x.a.uid)); out.forEach(p=>{if(gone.has(p.piece))p.noEnd=true;});
  }
  return {item:itemOf(r.e.itemType),parts:out,endView:{parts:ends.map(x=>x.v)}};
}
/* the two-way link of a laid-flat face with the stone on the drawing (docs\ShapeBuilder_Bridge.md 3.9a): which view of the
   stone the face is (its part's front view, or the end view, which shows the right end as seen from outside), the part, and
   where the face's bottom left corner sits in that view's box, in inches (null: not known, the add-on centers the face).
   A face of an assembly (f.piece, facesSVGAll) is looked up in its own piece, under its own keys; its part is sent renamed. */
function sbFaceLink(f){
  let parts=LAST.parts, pid=f.partId, fkey=f.key;
  if(f.piece!=null){const a=sbAll().find(x=>x.uid===f.piece);if(a){parts=a.parts;pid=f.localPart;fkey=f.localKey;}}
  const pt=(parts||[]).find(p=>p.id===pid), tag=String(fkey||'').split('.')[1]||'';
  if(!pt||f.addition) return {view:null,part:f.partId||'',at:null};
  const view=tag==='front'||tag==='wingL'||tag==='wingR'?'front':tag==='right'?'end':null;
  let at=null;
  try{
    const it=f.items&&f.items.length===1?f.items[0]:null;
    const poly=view==='front'?pt.front.poly:view==='end'?(pt.lift?pt.lift.section(pt.lift.hR):pt.prof).poly:null;
    if(it&&poly&&poly.length&&(view==='front'||(it.src&&it.src.cap))){
      const mx=Math.min(...poly.map(p=>p.x)), my=Math.min(...poly.map(p=>p.y));
      at=[+(it.x0-mx).toFixed(4),+(it.y0-my).toFixed(4)];
    }
  }catch(err){at=null;}
  return {view,part:f.piece!=null?SBP.partId(f.piece,pt.id):pt.id,at};
}
/* the finish grid of one piece: every face, edge, corner and addition with its finish (docs\ShapeBuilder_Bridge.md 4.4),
   under the keys the add-on knows the piece by */
function sbFinishGridOf(a){
  const e=a.e, parts=a.parts, it=itemOf(e.itemType), many=parts.length>1, faces=[], edges=[], corners=[], additions=[], K=k=>SBP.key(a.uid,k);
  parts.forEach(pt=>{
    pt.fdefs.filter(f=>hasTag(pt,f.id)).forEach(f=>{const k=pt.id+'.'+f.id, st=faceState(e,k);faces.push({key:K(k),part:pt.name,face:f.label,finish:st.finish,finishName:finOf(st.finish).name,standard:(pt.std&&pt.std[f.id])||'polished',billing:st.billing});});
    partEdges(pt).forEach(x=>{const ed=edgeGet(e,pt,x.a,x.b);if(!ed)return;edges.push(Object.assign({key:K(ed.key),part:pt.name,name:edgeTitle(pt,ed.id)+' Edge',shape:ed.t.name,size:ed.size?String(ed.size):'',finish:ed.fin,finishName:finOf(ed.fin).name},edgeMore(ed)));});
  });
  const m=parts[0];
  if(m.kind==='upright'&&e.outlineMode!=='special') ['tl','tr','bl','br'].forEach(k=>{const c=e.corners[k], t=typeOf(c.type,'corner');if(!t||!t.nodes||!m.front.pieces.some(p=>p.tag==='c_'+k))return;
    corners.push({key:K('main.c_'+k),name:({tl:'Top / Left End',tr:'Top / Right End',bl:'Bottom / Left End',br:'Bottom / Right End'})[k],shape:t.name,size:t.sizing==='radius'?fmtIn(c.r):fmtIn(c.w)+' × '+fmtIn(c.d),finish:c.finish,finishName:finOf(c.finish).name});});
  (e.additions||[]).forEach(ad=>{const d=addDef(ad);if(!d)return;const fin=addFinish(ad);additions.push({key:K('main.a_'+ad.uid),name:d.name+(ad.variant?' ('+ad.variant+')':''),qty:Math.max(1,ad.qty||1),finish:fin,finishName:finOf(fin).name,face:ad.face?keyLabel(parts,ad.face):''});});
  const pre=x=>many&&x.part?x.part+', ':'';
  const text=[`${it.name} ${fmtD(e.dims.length)} × ${fmtD(e.dims.width)} × ${fmtD(e.dims.height)}, ${GRANITE[e.granite]||e.granite}`,
    faces.map(f=>pre(f)+f.face+': '+f.finishName+(f.billing==='finishing'?' (billed)':'')).join('; '),
    edges.length?'Edges: '+edges.map(x=>pre(x)+x.name+' '+x.shape+(x.size?' '+x.size+'"':'')+(x.run?', '+fmtIn(x.run.from)+' to '+fmtIn(x.run.to):'')+', '+x.finishName+(x.segments?' ('+x.segments.filter(g=>g.finish!==x.finish).map(g=>'segment '+g.n+' '+g.finishName).join(', ')+')':'')).join('; '):'',
    corners.length?'Corners: '+corners.map(x=>x.name+' '+x.shape+' '+x.size+', '+x.finishName).join('; '):'',
    additions.length?'Additions: '+additions.map(x=>(x.qty>1?x.qty+' × ':'')+x.name+(x.face?' on '+x.face:'')).join('; '):''].filter(Boolean).join('\n');
  return {item:it.name,size:{length:e.dims.length,width:e.dims.width,height:e.dims.height},granite:GRANITE[e.granite]||e.granite,faces,edges,corners,additions,text};
}
/* the stone's own finish grid: the root's (each piece of an assembly also sends its own on its parts, sbExportOf) */
function sbFinishGrid(){const a=sbAll()[0];return asPiece(a,()=>sbFinishGridOf(a));}
/* the finishing Request Quote puts on the quote (round 6, batch q2; docs\FinishingMatch-2026-12-07.md): for each piece, only
   what is billed (a face changed from the shop's standard or set to Bill it), every edge and addition, each with the key of
   its price line, plus the piece's top and end shapes. The add-on says which DeepCarve group, side and finish each is
   (SbFinishing.cs). Owner, 2026-12-08 (quote Q-2189-26-0002 went with "0 finishing": a tablet and base at the shop's standard
   finishes sent no face): every face of every piece is sent, a face at its standard finish marked standard:true (the add-on
   leaves one DeepCarve has nothing for off quietly, never as Add in DeepCarve). Review, 2026-12-08: a face kept in the granite with
   Include it at a finish that is NOT its standard is still sent (DeepCarve makes it), but not marked standard, so one DeepCarve
   has nothing for is an Add in DeepCarve row, never left off quietly. Same keys as priceAll's lines (ask, else key),
   under the ids the add-on knows the piece by (an added piece's additions are '<uid>.a_<id>', contract A5). */
/* owner, 2026-12-10 (review): a model's part priced with its length and width swapped (a side wall or a divider, as a tablet)
   is turned a quarter round, so its big faces are the tablet's front and back and its narrow edges the tablet's ends */
const TURN_FACE={left:'front',right:'back',front:'right',back:'left'};
const askFace=(pt,id)=>pt&&pt.turned&&TURN_FACE[id]?TURN_FACE[id]:id;
function sbQuoteAsksOf(a){
  const e=a.e, parts=a.parts, out={}, K=k=>SBP.key(a.uid,k);
  const tp=e.outlineMode==='special'?null:typeOf(e.top,'top'), lt=typeOf(e.leftType,'side'), rt=typeOf(e.rightType,'side');
  parts.forEach(pt=>{
    const list=[], fa=id=>askFace(pt,id);
    /* the services this piece's faces show (a face in Starburst, or a shop finish that Looks Like it): the add-on says so when
       none is found on the face pages, never leaves it off quietly (round 8: presence only, one Starburst per piece) */
    const services=pt.fdefs.some(f=>hasTag(pt,f.id)&&lookOf(faceState(e,pt.id+'.'+f.id).finish)==='starburst')?['Starburst']:[];
    pt.fdefs.forEach(f=>{const k=pt.id+'.'+f.id, st=faceState(e,k); if(!hasTag(pt,f.id)||!st.finish||lookOf(st.finish)==='starburst') return;
      const standard=st.billing!=='finishing'&&st.finish===((pt.std&&pt.std[f.id])||'polished');
      /* owner, 2026-12-08: 'It should send everything that is not standard': a face at its standard finish stays off the quote */
      if(standard) return;
      list.push({key:K(k),kind:'face',face:fa(f.id),finish:st.finish,finishName:finOf(st.finish).name,label:f.label,standard:false});});
    partEdges(pt).forEach(x=>{const ed=edgeGet(e,pt,x.a,x.b); if(!ed) return;
      if(x.kind==='ring'&&pt.kind==='upright'&&!pt.front.pieces.some(pc=>pc.tag==='e_'+x.id)) return;
      const ask={key:K(ed.key),kind:'edge',faces:[fa(x.a),fa(x.b)],type:ed.t.id,group:ed.t.group||null,size:ed.size?String(ed.size):'',finish:ed.fin,finishName:finOf(ed.fin).name,label:edgeTitle(pt,ed.id)+' Edge'}, more=edgeMore(ed);
      /* owner, 2026-12-10: a part run says where it runs; each segment in another finish is an ask of its own under its
         line's key, the edge's faces, type and group (so DeepCarve's group is found as for the edge) in that finish */
      if(more.run) ask.run=more.run;
      if(more.segments){const own=more.segments.filter(g=>g.finish===ed.fin).reduce((t,g)=>t+g.share,0);if(own>1e-9){ask.share=+own.toFixed(4);list.push(ask);}
        more.segments.filter(g=>g.finish!==ed.fin).forEach(g=>list.push(Object.assign({},ask,{key:K(ed.key+'#'+g.n),finish:g.finish,finishName:g.finishName,label:ask.label+', Segment '+g.n,segment:g.n,share:g.share})));}
      else list.push(ask);});
    /* owner, 2026-12-10: a border, and its margin, under the keys of their price lines (the add-on matches the border's
       group to DeepCarve's Scalloped Border or Shell Rock Border: PricingMapDefaults.MapBorder) */
    const bd=pt.kind==='upright'&&pt.front&&pt.front.border;
    if(bd){list.push({key:K(pt.id+'.border'),kind:'border',type:bd.t.id,group:bd.t.group||null,part:'border',faces:bd.band?bd.band.faces:['front'],finish:bd.fin,finishName:finOf(bd.fin).name,label:bd.t.name+' Border'});
      if(bd.margin) list.push({key:K(pt.id+'.b_'+bd.margin.faces[0]),kind:'border',type:bd.t.id,group:bd.t.group||null,part:'margin',faces:bd.margin.faces,finish:bd.margin.fin,finishName:finOf(bd.margin.fin).name,label:bd.t.name+' Border Margin'});}
    if(pt===parts[0]) (e.additions||[]).forEach(ad=>{const d=addDef(ad); if(!d) return; const fin=addFinish(ad);
      list.push({key:K('main.a_'+ad.uid),kind:'addition',addition:d.id,variant:ad.variant||(d.variants?d.variants[0]:null),qty:Math.max(1,ad.qty||1),finish:fin,finishName:finOf(fin).name,label:d.name});});
    /* owner, 2026-12-10 (review): a model's part has its own top (a serp cap; a box is flat) and straight ends */
    const mt=pt.tid?typeOf(pt.topId||'top:flat','top'):null;
    out[SBP.partId(a.uid,pt.id)]={finishing:list,services,shape:pt.tid?{top:mt.id,topName:mt.name,outline:null,left:'side:straight',right:'side:straight',kind:pt.kind}
      :{top:tp?tp.id:null,topName:tp?tp.name:null,outline:e.outlineMode==='special'?'special':null,left:lt?lt.id:null,right:rt?rt.id:null,kind:pt.kind}};
  });
  return out;
}
/* every piece's asks, keyed by the part ids the add-on sees (a single stone: as before) */
function sbQuoteAsks(){const out={};sbAll().forEach(a=>Object.assign(out,asPiece(a,()=>sbQuoteAsksOf(a))));return out;}
/* what Request Quote and Request Change send for the parts (sb-corel.js): every part of every piece, root first then the stack
   in order (the line ids are copied by their order, so pieces are never reordered), with its own item type and piece */
function sbExportAll(){
  const all=sbAll(), many=all.length>1, parts=[], asks=sbQuoteAsks();
  /* owner, 2026-12-10: a model's part is priced like the piece it is (a wall as a tablet, the cap as a base), at its sizes as
     that item type reads them (own: the add-on is sent the part's own item type even when the stone is one piece) */
  all.forEach(a=>{const it=itemOf(a.e.itemType);a.parts.forEach(pt=>parts.push(Object.assign({id:SBP.partId(a.uid,pt.id),name:pt.name,granite:gOf(a.e,pt.id),dims:pt.priceDims||pt.dims,item:pt.priceItem||it,piece:a.uid,pieceRole:a.role},pt.priceItem?{own:true}:{})));});
  return {many,parts,asks,e:all[0].e,q:(LAST&&(LAST.qAll||LAST.q))||null};
}
/* the faces of every piece of an assembly for the face pages and the 3D Proof: each piece's faces made as for a single stone
   (named by the piece: "Die", "Base"), then given the ids the add-on knows (key 'p2.front', partId 'p2'), the piece's
   granite and its place (pos: where the face is on the whole stone, as the 3D view and the 3D Proof's copy of it hold it).
   The piece's own key and part stay in localKey and localPart (sbFaceLink). Root first, so the first die's front leads. */
function facesSVGAll(){
  const all=sbAll(); if(all.length<2) return facesSVG(LAST.e,LAST.parts);
  let first=null; const facets=[], blocks=[];
  all.forEach(a=>{
    const nm=pieceName(a.uid), ex=asPiece(a,()=>facesSVG(a.e,a.parts,{part:nm}));
    if(!first) first=ex;
    blocks.push({nm,ex});
    ex.facets.forEach(f=>{f.piece=a.uid;f.pieceName=nm;f.localKey=f.key;f.localPart=f.partId;f.key=SBP.key(a.uid,f.key);f.partId=SBP.partId(a.uid,f.partId);
      f.graniteId=gOf(a.e,f.localPart);f.pos=[0,1,2].map(k=>(+((f.pos||[])[k])||0)+(+a.off[k]||0));facets.push(f);});
  });
  /* owner, 2026-12-08 ("we should be able to just open the project instead of individual pieces"): the preview is one sheet
     for the whole project, one labelled block per piece, stacked top to bottom */
  const HEAD=3; let y=0, W=0, inner='';
  blocks.forEach(b=>{
    const body=b.ex.svg.replace(/^[\s\S]*?<svg[^>]*>/,'').replace(/<\/svg>\s*$/,'');
    inner+=`<text x="1" y="${inch(y+HEAD-0.8)}" font-family="Arial, Helvetica, sans-serif" font-size="1.8" font-weight="bold" fill="#0f1820">${svgEsc(b.nm)}</text>`
      +`<g transform="translate(0 ${inch(y+HEAD)})">${body}</g>`;
    y+=HEAD+b.ex.H; W=Math.max(W,b.ex.W);
  });
  const name=projectName();
  const svg=`<?xml version="1.0" encoding="UTF-8"?>\n<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="${inch(W)}in" height="${inch(y)}in" viewBox="0 0 ${inch(W)} ${inch(y)}" data-units="in"><title>${svgEsc(name)}: faces for engraving</title>${inner}</svg>`;
  return {svg,facets,name,stem:first.stem,W,H:y};
}
/* owner, 2026-12-08: the name of the whole project (every piece of an assembly): a saved projectName, else the stone's own
   name, else the pieces' names joined ("Tablet + Base + Sub-base"). A single stone keeps the name it always had. */
/* owner, 2026-12-08: the faces that get a page: all, every face not switched off under Engravable (since 2026-12-10 the only
   kind: a checked face of any kind gets its page); else only those that can be engraved too (the add-on gets each face's flags,
   faceSyncFlags) */
const importable=(facets,all)=>(facets||[]).filter(f=>all?!f.engraveOff:!!f.engrave);
/* owner, 2026-12-09: the Engraving tab's faces by granite piece, in their order (pure; sb-selftest.js): [{ piece, name, faces }].
   A single stone's faces (no piece) are one group named one (the stone's name). */
function engraveGroups(facets,one){
  const out=[], by=new Map();
  (facets||[]).forEach(f=>{
    const k=f.piece!=null?String(f.piece):'';
    let g=by.get(k);
    if(!g){g={piece:f.piece!=null?f.piece:null,name:(f.piece!=null?(f.pieceName||pieceName(f.piece)):'')||one||'This stone',faces:[]};by.set(k,g);out.push(g);}
    g.faces.push(f);
  });
  return out;
}
/* the toggle of one piece (pure): Select all while any face of it is unchecked, else Deselect all; off: what it sets */
function groupToggle(faces){
  const anyOff=(faces||[]).some(f=>f.engraveOff);
  return anyOff?{label:'Select all',off:false}:{label:'Deselect all',off:true};
}
/* both buttons of one piece (pure; review 2026-12-09): Select all (disabled when every face is checked) and Deselect all
   (disabled when none is) */
function groupButtons(faces){
  const fs=faces||[], anyOff=fs.some(f=>f.engraveOff), anyOn=fs.some(f=>!f.engraveOff);
  return [{label:'Select all',off:false,disabled:!anyOff},{label:'Deselect all',off:true,disabled:!anyOn}];
}
function projectName(){
  const r=ROOT||P, own=String((r&&r.projectName)||'').trim()||String((r&&r.name)||'').trim();
  if(own) return own;
  const ps=allPieces();
  if(ps.length<2){const e=(LAST&&LAST.all&&LAST.all[0]&&LAST.all[0].e)||(r&&eff(r))||{dims:{}};return `${itemOf(e.itemType).name} ${e.dims.length} x ${e.dims.width} x ${e.dims.height}`;}
  return ps.map(x=>pieceName(x.uid)).join(' + ');
}
/* owner, 2026-12-08 (Export 3D): the 3D view as it would be exported: the face picked and the face under the mouse lose their
   blue for the time being (their materials are set again), and a group holds the stone and the designs (art: the designs'
   group, sb-corel.js). restore() puts the blue back. The meshes are not copied: the writers only read them. */
function exportScene3D(art){
  const keepSel=SEL, keepHover=T3.hover, root=new THREE.Group(), moved=[];
  SEL=null; T3.hover=null; (T3.meshes||[]).forEach(m=>{try{setMat(m);}catch(err){}});
  const take=g=>{if(!g)return;moved.push({g,parent:g.parent});root.add(g);};
  take(T3.group); take(art);
  let back=false;
  return {root,restore(){
    if(back) return; back=true;   // review, owner 2026-12-08: put back once (right after reading, and again safely in finally)
    moved.forEach(x=>{if(x.parent)x.parent.add(x.g);else root.remove(x.g);});
    SEL=keepSel; T3.hover=keepHover; (T3.meshes||[]).forEach(m=>{try{setMat(m);}catch(err){}});
    try{render3D();}catch(err){}
  }};
}
/* SBCore.facesSVG: asked for the stone in front (LAST.e, LAST.parts) of an assembly, every piece's faces; else as before */
const facesSVGStone=(e,parts,o)=>(LAST&&e===LAST.e&&parts===LAST.parts&&!o&&sbMany())?facesSVGAll():facesSVG(e,parts,o);
window.SBCore={
  get P(){return P;}, set P(v){P=v;}, get LAST(){return LAST;}, get ADMIN(){return ADMIN;}, set ADMIN(v){ADMIN=!!v;},
  get ROOT(){return ROOT||P;}, get ACTIVE(){return ACTIVE;}, get VIEW(){return VIEW;}, get T3(){return T3;}, render3D:()=>render3D(), setActive, pieceName, eachPiece:fn=>allPieces().forEach(x=>fn(x.piece,x.uid)),
  get PAGE(){return PAGE;}, set PAGE(v){PAGE=v;}, get S(){return S;}, get ED(){return ED;}, edLoadTop, edSetCrown, edSetProfile, edSetSlope, edSlopeStyle, edFront, edSide, edTopFields, edFrame, edPrevDef, edTemplates, thumb, pickTop, topPicked, setFace, ptLoad, ptLive, applyShape, crownEnd, stdShapeRec, stdMerge, typeOf,
  refresh, quietRefresh, newPiece, clone, h, ap, $, icon, row, selI, money, fmtD, fmtIn, ftIn, frac, parseDim, snap2, itemOf, items, finOf,
  finishIds:()=>finishes().map(f=>f.id), shopLooks, baseOf, isBasePart,
  GR, GR_STD, GRANITE, PHOTO, graniteId, hasPhoto, tileOf, facesSVG:facesSVGStone, facesSVGAll, projectName, importable, engraveGroups, groupToggle, groupButtons, primaryFaceId, primaryFaceKey, primaryFaceKeys, faceOffBy, setFaceOff, topKeyOf, sbMany:()=>!!LAST&&sbMany(), exportScene3D, askYes, usedTypes, encodeType, decodeType, engraveForKey, newBorder, loadAsset, modelOfPiece, modelSummary, modelSection, modelProblems, modelRefusal, modelLibrary, modelEditor, openModelEditor, closeModelEditor, useModelHere, saveModel, useModel, get MED(){return MED;}, jobTypes, openWin, goStep, settleStage, renderPrice, togglePrice,
  get STEP(){return STEP;}, set STEP(v){openWin(v);},
  storeLoadAll, storeReload, storeNote:()=>storeNote, partRunOn, cardNoRun, exportDesign:sbExport, exportAll:sbExportAll, faceLink:sbFaceLink, finishGrid:sbFinishGrid, quoteAsks:sbQuoteAsks, dirty:()=>HIST.idx>0,
  /* Move3D: the move hooks the 3D view calls, and undo / redo (sb-selftest.js) */
  moveHooks:{can:mvCan,start:mvStart,drag:mvDrag,drop:mvDrop,cancel:mvCancel}, stepHist, select,
  /* Move3D step 3: the stretch hooks (start(key, prefs) takes the check boxes' values in a test) */
  stretchHooks:{start:stStart,drag:stDrag,drop:stDrop,cancel:stCancel}, get SEL(){return SEL;}
};
/* ---------- start ---------- */
P=newPiece('tablet'); ROOT=P; ACTIVE='main';
init3D();
SBX.start(window.SBCore);
refresh(true);
})();
