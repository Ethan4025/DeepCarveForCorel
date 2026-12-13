/* DeepCarve Shape Builder: the pen tool editor (drawing a shape point by point).
 * Moved out of sb-app.js on 2026-12-07 with no change to the code (tech debt F20). Each SB.<name> below is called by sb-app.js
 * where the code used to be, with the names it uses from the builder; it gives back the names the rest of the builder uses.
 * Values of the builder that are changed after the start (the piece P, the page, the selection) are read and set through
 * LIVE, so they are always the current ones.
 * Loaded before sb-app.js (shapebuilder.html). */
(function(){
'use strict';
const SB=window.SB=window.SB||{};

SB.makePen=function({$,h,V,lerp,dist,norm,clone,N,DEFAULTS,KIND_ONE,mirrorVec,mirrorNode,isSym,sampleNodes,sayErr,storeSet,encodeType,jobTypes,
  customTypes,stdTypes,typeOf,groupsFor,ED,setPath,refresh,LIB,saveStdShape,LIVE,edLoadTop,edSetCrown,edSetProfile,edCrownOn,edSetSlope,edSlopeStyle,edTopFields,topPicked,
  edFrame,edPrevDef,parseDim,fmtIn,frac,snapQ,edTemplates,thumb}){
/* ---------- pen tool editor ---------- */
const edSvg=$('#edsvg');
const edDims=$('#eddims');
const edGallery=$('#edgallery');
const fr=(x0,x1,y0,y1,VH,flipX,yDown)=>({VH,
  toS:p=>V((flipX?(x1-p.x):(p.x-x0))/(x1-x0)*100,(yDown?(p.y-y0):(y1-p.y))/(y1-y0)*VH),
  toL:s=>V(flipX?x1-s.x/100*(x1-x0):x0+s.x/100*(x1-x0),yDown?y0+s.y/VH*(y1-y0):y1-s.y/VH*(y1-y0))});
const FR={border:fr(-0.1,1.1,-0.3,1.5,64),edge:fr(-0.2,1.2,-0.15,1.25,90,true,true),extra:fr(-0.1,1.1,-0.12,1.14,92),top:fr(-0.1,1.1,-0.3,1.5,64),side:fr(-1.8,1.8,-0.1,1.1,80),corner:fr(-0.2,1.2,-0.15,1.25,90,true,true),outline:fr(-0.1,1.1,-0.12,1.14,92),profile:fr(-0.15,1.15,-0.12,1.14,88)};
const canSym=k=>k==='top'||k==='corner'||k==='outline';
const isLeftHalf=(n,k)=>k==='corner'?n.x<n.y-1e-4:n.x<0.5-1e-4;
const isCenter=(n,k)=>k==='corner'?Math.abs(n.x-n.y)<1e-4:Math.abs(n.x-0.5)<1e-4;
const mirrorPt=(p,k)=>k==='corner'?V(p.y,p.x):V(1-p.x,p.y);
function symmetrize(nodes,k){
  const left=nodes.filter(n=>isLeftHalf(n,k)); let center=nodes.find(n=>isCenter(n,k));
  if(center){center=Object.assign({},center);if(center.hi)center.ho=mirrorVec(center.hi,k);else if(center.ho)center.hi=mirrorVec(center.ho,k);}
  return left.concat(center?[center]:[],left.slice().reverse().map(n=>mirrorNode(n,k)));
}
function ghostFrom(){if(!ED.sym)return Infinity;const k=ED.kind;return ED.nodes.filter(n=>isLeftHalf(n,k)).length+(ED.nodes.some(n=>isCenter(n,k))?1:0);}
const partnerOf=i=>i>=ghostFrom()?ED.nodes.length-1-i:i;
function constrain(i,p){
  const last=ED.nodes.length-1,k=ED.kind;
  if(k==='top'){if(i===0)p.x=0;if(i===last)p.x=1;}
  if(k==='side'){if(i===0){p.x=0;p.y=0;}if(i===last)p.y=1;}
  if(k==='corner'){if(i===0){p.x=0;p.y=1;}if(i===last){p.x=1;p.y=0;}}
  if(k==='outline'){if(i===0||i===last)p.y=0;p.y=Math.max(0,p.y);}
  if(k==='profile'){if(i===0){p.x=0;p.y=0;}if(i===last){p.x=1;p.y=0;}p.x=Math.min(1,Math.max(0,p.x));p.y=Math.max(0,p.y);}
  if(k==='extra'&&(i===0||i===last)){const o=ED.nodes[i===0?last:0];o.x=+p.x.toFixed(4);o.y=+p.y.toFixed(4);}
  if(ED.sym&&isCenter(ED.nodes[i],k)){if(k==='corner'){const m=(p.x+p.y)/2;p.x=m;p.y=m;}else p.x=0.5;}
  return p;
}
const SLOT_NAME={'border.type':'Border',top:'Top',leftType:'Left Side',rightType:'Right Side',outline:'Special Shape',profile:'End Profile','corners.tl.type':'Top Left Corner','corners.tr.type':'Top Right Corner','corners.bl.type':'Bottom Left Corner','corners.br.type':'Bottom Right Corner'};
function openEditor({kind,slot=null,typeId=null,asCopy=false,back=null}){
  const t=typeId?typeOf(typeId,kind):null;
  ED.open=true;ED.kind=kind;ED.slot=slot;ED.sel=-1;ED.back=back;dimsKey=null;
  ED.typeId=(!asCopy&&t&&t.id.startsWith('c:'))?t.id:null;
  /* a standard shape opened from Admin: Update changes it in place for the whole shop */
  ED.stdId=(!asCopy&&!slot&&LIVE.ADMIN&&t&&t.builtIn)?t.id:null;
  ED.srcId=t&&t.id!=='__edit'?t.id:null;
  ED.jobId=(t&&t.id.startsWith('job:'))?t.id:null;
  ED.nodes=clone(t&&t.nodes?t.nodes:DEFAULTS[kind]);
  /* Phase 1 (owner, 2026-12-12): the box size the point editor types against. An edge/extra keeps a real size in the type
     (def); every other kind is dimensioned against an editor-only preview size. */
  ED.def=(t&&t.def&&typeof t.def==='object')?clone(t.def):((kind==='edge'||kind==='extra')?{w:2,h:2}:null);
  ED.preview=edPrevDef(kind);
  if(!(ED.snap>=0)) ED.snap=0.0625;
  /* a top: whether it slopes to the front and back, and its side profile (owner, 2026-12-10). The front profile is drawn first */
  edLoadTop(t&&t.nodes?t:null);
  ED.name=(ED.typeId||ED.stdId)?t.name:(asCopy&&t?`${t.name} Copy`:(ED.jobId?t.name:''));
  ED.sizing=kind==='corner'?((t&&t.sizing)||'wd'):null;
  ED.group=(t&&t.nodes&&t.group)||'';
  ED.sym=canSym(kind)&&isSym(ED.nodes,kind);
  $('#edTitle').textContent=slot?`Editing: ${SLOT_NAME[slot]}`:((ED.typeId||ED.stdId)?`Editing: ${t.name}`:`New ${KIND_ONE[kind]}`);
  $('#edName').value=ED.name; $('#edSym').checked=ED.sym;
  crownUI();
  $('#edSymWrap').classList.toggle('gone',!canSym(kind)); $('#edSizingWrap').classList.toggle('gone',kind!=='corner'); $('#edSizing').value=ED.sizing||'wd';
  const gs=kind==='side'?null:groupsFor(kind,ED.group); $('#edGroupWrap').classList.toggle('gone',!gs);
  if(gs){const sel=$('#edGroup');sel.innerHTML='';gs.forEach(g=>sel.append(h('option',{value:g[0]},g[1])));sel.value=ED.group;}
  /* one navy button: Use on This Piece for a slot, Update for a library shape being changed, else Save as New Type */
  const upd=!!((ED.typeId||ED.stdId)&&LIVE.ADMIN);
  $('#edUse').classList.toggle('gone',!slot); $('#edUpdate').classList.toggle('gone',!upd); $('#edUpdate').classList.toggle('primary',upd&&!slot);
  $('#edUpdate').title=ED.stdId?'Saves the change to this standard shape for every PC. Stones already in CorelDRAW keep their shape.':'Saves the change as a new version of this shape. Stones already built keep the version they have.';
  $('#edSaveNew').classList.toggle('gone',!LIVE.ADMIN); $('#edSaveNew').classList.toggle('primary',!slot&&!upd);
  $('#edName').classList.toggle('gone',!LIVE.ADMIN);
  $('#editor').hidden=false; $('#stage').classList.add('editing');
  if(window.matchMedia('(max-width:900px)').matches) window.scrollTo({top:0,behavior:'smooth'});
  edRender(); refresh(true);
  applyLayout();
  /* a brand-new shape (no source type) opens the gallery to pick a starting shape; editing an existing one does not */
  if(t) closeGallery(); else openGallery();
}
/* the switch "Slopes to the front and back" (tops only) and, with it on, which of the two profiles is being drawn */
const SLOPE_BTNS=[['#edSlopeFlat','flat'],['#edSlopePeak','peak'],['#edSlopeRound','round'],['#edSlopeSlant','slant']];
function crownUI(){
  const isTop=ED.kind==='top', on=edCrownOn(), side=on&&ED.prof==='side';
  $('#edSlopeLab').classList.toggle('gone',!isTop); $('#edSlopeWrap').classList.toggle('gone',!isTop);
  if(isTop){const st=edSlopeStyle();SLOPE_BTNS.forEach(([id,k])=>{const b=$(id);b.classList.toggle('on',st===k);b.setAttribute('aria-pressed',st===k?'true':'false');});}
  $('#edProfWrap').classList.toggle('gone',!on);
  [['#edProfFront',!side],['#edProfSide',side]].forEach(([id,act])=>{$(id).classList.toggle('on',act);$(id).setAttribute('aria-pressed',act?'true':'false');});
  $('#edSym').checked=ED.sym;
}
function closeEditor(){ED.open=false;$('#editor').hidden=true;$('#stage').classList.remove('editing');if(edDims)edDims.innerHTML='';dimsKey=null;if(edGallery){edGallery.hidden=true;edGallery.innerHTML='';}{const st=$('#stage');if(st)st.classList.remove('ed-split');}if(ED.back){LIVE.PAGE=ED.back;ED.back=null;}refresh(true);}
function setSlot(slot,id){
  setPath(LIVE.P,slot,id);
  if(slot==='outline') LIVE.P.outlineMode='special';
  if(LIVE.P.sym&&slot==='leftType') LIVE.P.rightType=id;
  if(LIVE.P.sym&&slot==='corners.tl.type') LIVE.P.corners.tr.type=id;
  if(LIVE.P.sym&&slot==='corners.bl.type') LIVE.P.corners.br.type=id;
}
function guides(k,F){
  const Ln=(a,b,c)=>{const A=F.toS(a),B=F.toS(b);return `<line x1="${A.x}" y1="${A.y}" x2="${B.x}" y2="${B.y}" class="${c}"/>`};
  const T=(p,t,anchor,dy)=>{const S2=F.toS(p);return `<text x="${S2.x}" y="${S2.y+(dy||0)}" class="ed-label" text-anchor="${anchor||'start'}">${t}</text>`};
  let s='';
  if(k==='top'){
    for(let i=0;i<=10;i++)s+=Ln(V(i/10,-0.2),V(i/10,1.4),'ed-grid');
    for(let j=-2;j<=14;j++)s+=Ln(V(-0.05,j/10),V(1.05,j/10),'ed-grid');
    s+=Ln(V(0,0),V(1,0),'ed-guide')+Ln(V(0,1),V(1,1),'ed-guide')+Ln(V(0.5,-0.2),V(0.5,1.4),'ed-guide')+Ln(V(0,-0.25),V(0,0),'ed-edge')+Ln(V(1,-0.25),V(1,0),'ed-edge');
    /* the side profile of a top that slopes to the front and back: the top seen from the end of the stone */
    if(ED.prof==='side'&&edCrownOn()) s+=T(V(0.01,0),'Shoulder','start',-1)+T(V(0.01,1),'Full rise','start',-1)+T(V(0.51,1.38),'Middle of the thickness')+T(V(0,-0.12),'Front edge','middle')+T(V(1,-0.12),'Back edge','middle');
    else s+=T(V(0.01,0),'Shoulder','start',-1)+T(V(0.01,1),'Full rise','start',-1)+T(V(0.51,1.38),'Center');
  }else if(k==='side'){
    for(let i=-17;i<=17;i++)s+=Ln(V(i/10,-0.05),V(i/10,1.05),'ed-grid');
    for(let j=0;j<=10;j++)s+=Ln(V(-1.75,j/10),V(1.75,j/10),'ed-grid');
    s+=Ln(V(0,0),V(0,1),'ed-guide')+Ln(V(-1,0),V(-1,1),'ed-guide')+Ln(V(1,0),V(1,1),'ed-guide')+Ln(V(-1.8,0),V(0,0),'ed-edge');
    s+=T(V(-1.75,0),'Joint','start',-1)+T(V(-1,1.04),'In by amount','middle')+T(V(1,1.04),'Out by amount','middle')+T(V(1.75,0.02),'Shown as the right side','end',-1);
  }else if(k==='corner'||k==='edge'){
    for(let i=0;i<=12;i++){s+=Ln(V(i/10,-0.1),V(i/10,1.2),'ed-grid');s+=Ln(V(-0.1,i/10),V(1.2,i/10),'ed-grid');}
    s+=Ln(V(1.2,0),V(0,0),'ed-edge')+Ln(V(0,0),V(0,1.2),'ed-edge')+Ln(V(1,0),V(1,1.2),'ed-guide')+Ln(V(0,1),V(1.2,1),'ed-guide');
    s+=k==='edge'?T(V(1.15,0),'Face','start',-1.2)+T(V(0.03,1.15),'Side','end',-1)+T(V(1.18,-0.1),'Looking at the end of the stone'):T(V(1.15,0),'Top','start',-1.2)+T(V(0.03,1.15),'Side','end',-1)+T(V(1,1.18),'Width','middle')+T(V(1.18,1),'Depth','start',-1)+T(V(1.18,-0.1),'Shown as the top right corner');
  }else{
    for(let i=0;i<=10;i++){s+=Ln(V(i/10,-0.05),V(i/10,1.05),'ed-grid');s+=Ln(V(-0.05,i/10),V(1.05,i/10),'ed-grid');}
    s+=Ln(V(-0.1,0),V(1.1,0),'ed-edge')+Ln(V(0,0),V(0,1),'ed-guide')+Ln(V(1,0),V(1,1),'ed-guide')+Ln(V(0,1),V(1,1),'ed-guide');
    if(k==='outline') s+=Ln(V(0.5,0),V(0.5,1.05),'ed-guide')+T(V(0.01,0),'Joint','start',2.8)+T(V(0.01,1),'Full height','start',-1)+T(V(1,1.06),'Full length','end');
    else if(k==='profile') s+=T(V(0,-0.06),'Front','middle')+T(V(1,-0.06),'Back','middle')+T(V(0.5,-0.06),'Bottom, always flat','middle')+T(V(0.01,1),'Full height','start',-1);
    else s+=T(V(0.01,1),'Full height','start',-1)+T(V(1,1.06),'Full width','end');
  }
  return s;
}
function edRender(){
  const F=FR[ED.kind],k=ED.kind;
  edSvg.setAttribute('viewBox',`0 0 100 ${F.VH}`);
  let s=guides(k,F);
  const pts=sampleNodes(ED.nodes,p=>F.toS(p));
  s+=`<path d="M${pts.map(p=>p.x.toFixed(2)+','+p.y.toFixed(2)).join('L')}" class="ed-path"/>`;
  const g=ghostFrom(); let handles='',nodes='';
  ED.nodes.forEach((n,i)=>{
    const S2=F.toS(n);
    ['hi','ho'].forEach(hd=>{if(!n[hd])return;const H=F.toS(V(n.x+n[hd][0],n.y+n[hd][1]));
      handles+=`<line x1="${S2.x}" y1="${S2.y}" x2="${H.x}" y2="${H.y}" class="ed-hline"/><circle cx="${H.x}" cy="${H.y}" r="1" class="ed-handle"/><circle cx="${H.x}" cy="${H.y}" r="3" class="ed-hit" data-h="${i}:${hd}"/>`;});
    const cls='ed-node'+(partnerOf(i)===ED.sel?' sel':'')+(i>=g?' ghost':'');
    nodes+=(n.hi||n.ho)?`<circle cx="${S2.x}" cy="${S2.y}" r="1.5" class="${cls}"/>`:`<rect x="${S2.x-1.4}" y="${S2.y-1.4}" width="2.8" height="2.8" class="${cls}"/>`;
    nodes+=`<circle cx="${S2.x}" cy="${S2.y}" r="3.6" class="ed-hit" data-n="${i}"/>`;
  });
  edSvg.innerHTML=s+handles+nodes;
  const sel=ED.sel,last=ED.nodes.length-1,n=ED.nodes[sel],btn=$('#edSmooth');
  btn.disabled=sel<0; btn.textContent=n&&(n.hi||n.ho)?'Make Corner':'Make Curve';
  $('#edDelete').disabled=sel<=0||sel>=last;
  dimsTick();
}
/* ---------- Phase 1 (owner, 2026-12-12): the dimensions strip ----------
   Every point and, for an edge or extra, the box size can be typed in real inches. edFrame (sb-app.js) turns the 0..1 box
   into inches; a relative kind (top, side, outline, corner, end profile) is dimensioned against an editor-only preview size.
   The stored shape never changes: nodes stay 0..1 and def stays as it is; typing just sets them to the size asked for. */
const snapInc=()=>ED.snap>0?ED.snap:0;
const snapTo=v=>{const s=snapInc();return s>0?Math.round(v/s)*s:v;};
const inStr=v=>frac(+(+v).toFixed(4));
const dimKey=()=>ED.kind+'|'+ED.prof+'|'+ED.sel+'|'+ED.snap;
let dimsKey=null;
function dimsTick(){ if(!edDims) return; const k=dimKey(); if(k!==dimsKey){dimsKey=k;dimsBuild();} else dimsSyncVals(); }
function setDef(axis,v){ if(!ED.def)ED.def={w:2,h:2}; ED.def[axis==='x'?'w':'h']=Math.max(0.0625,snapTo(v)); }
function setPrev(axis,v){ ED.preview=Object.assign({},ED.preview); ED.preview[axis==='x'?'w':'h']=Math.max(0.25,v); }
function ruleToNum(axis){ const fr=edFrame(ED.kind,ED.def,ED.preview); if(!ED.def)ED.def={w:2,h:2}; ED.def[axis==='x'?'w':'h']=+(axis==='x'?fr.w:fr.h).toFixed(4); }
function setPointInch(axis,v){
  const i=ED.sel; if(i<0||i>=ED.nodes.length) return; const n=ED.nodes[i]; if(!n) return;
  const fr=edFrame(ED.kind,ED.def,ED.preview), denom=axis==='x'?fr.w:fr.h; if(!(denom>0)) return;
  const nv=snapTo(v)/denom; let p=V(axis==='x'?nv:n.x, axis==='y'?nv:n.y);
  p=constrain(i,p); n.x=+p.x.toFixed(4); n.y=+p.y.toFixed(4);
  if(ED.sym) ED.nodes=symmetrize(ED.nodes,ED.kind);
}
function dimField(lab,key,get,set,rebuild){
  const inp=h('input',{type:'text',inputmode:'decimal',spellcheck:'false','aria-label':lab,value:inStr(get()),
    oninput:ev=>{const t=ev.target.value.trim(),val=parseDim(t); if(t!==''&&isFinite(val)){ev.target.classList.remove('bad');set(val);edRender();refresh();} else ev.target.classList.toggle('bad',t!=='');},
    onchange:ev=>{const val=parseDim(ev.target.value); if(isFinite(val))set(val); if(rebuild)dimsBuild(); else dimsSyncVals(); refresh(true);}});
  inp.dataset.k=key;
  return h('label',{class:'edf'},h('span',{class:'lab',text:lab}),inp);
}
function ruleChip(fr,axis){
  const r=(ED.def||{})[axis==='x'?'w':'h'], resolved=axis==='x'?fr.w:fr.h, lab=axis==='x'?fr.xl:fr.yl;
  const from=(r&&r.from)||'size', minus=r&&isFinite(+r.minus)?+r.minus:0, nm=(r&&r.label)||lab;
  return h('div',{class:'edf'},h('span',{class:'lab',text:lab}),
    h('span',{class:'edrule'},h('span',{text:nm+': '+from+' − '+frac(minus)+'″ (≈ '+fmtIn(resolved)+')'}),
      h('button',{type:'button',class:'link',onclick:()=>{ruleToNum(axis);dimsBuild();refresh(true);}},'Type a size')));
}
function dimsBuild(){
  if(!edDims) return;
  const fr=edFrame(ED.kind,ED.def,ED.preview), abs=fr.abs, i=ED.sel, groups=[];
  if(abs){
    const sf=[fr.xRule?ruleChip(fr,'x'):dimField(fr.xl,'sz:x',()=>fr.w,v=>setDef('x',v),true),
              fr.yRule?ruleChip(fr,'y'):dimField(fr.yl,'sz:y',()=>fr.h,v=>setDef('y',v),true)];
    groups.push(h('div',{class:'edgrp'},h('span',{class:'ttl',text:'Size'}),...sf));
  }else{
    groups.push(h('div',{class:'edgrp'},h('span',{class:'ttl',title:'A size to show this shape at. It is only for the editor — the shape still stretches to fit each piece.',text:'Preview at'}),
      dimField('Width','pv:x',()=>ED.preview.w,v=>setPrev('x',v),true),dimField('Height','pv:y',()=>ED.preview.h,v=>setPrev('y',v),true)));
  }
  const snapSel=h('select',{'aria-label':'Snap sizes to',onchange:ev=>{ED.snap=+ev.target.value;dimsBuild();refresh();}},
    [['0','Free'],['0.25','1/4″'],['0.125','1/8″'],['0.0625','1/16″']].map(o=>h('option',{value:o[0]},o[1])));
  snapSel.value=String(ED.snap>0?ED.snap:0);
  groups.push(h('div',{class:'edgrp'},h('span',{class:'ttl',text:'Snap'}),snapSel));
  if(i>=0&&i<ED.nodes.length){
    groups.push(h('div',{class:'edgrp'},h('span',{class:'ttl',text:'Point'}),
      dimField(fr.xl,'pt:x',()=>ED.nodes[i].x*fr.w,v=>setPointInch('x',v),false),
      dimField(fr.yl,'pt:y',()=>ED.nodes[i].y*fr.h,v=>setPointInch('y',v),false),
      h('span',{class:'edread edrun'})));
  }else groups.push(h('div',{class:'edgrp'},h('span',{class:'edhint',text:'Click a point on the line to type its size.'})));
  groups.push(h('div',{class:'edgrp'},h('span',{class:'edread',id:'edReadAll'})));
  edDims.innerHTML=''; groups.forEach(g=>edDims.append(g));
  dimsSyncVals();
}
function dimsSyncVals(){
  if(!edDims) return; const fr=edFrame(ED.kind,ED.def,ED.preview), i=ED.sel, af=document.activeElement;
  edDims.querySelectorAll('input[data-k]').forEach(inp=>{
    if(inp===af) return; const kk=inp.dataset.k; let v=null;
    if(kk==='pt:x') v=(i>=0&&ED.nodes[i])?ED.nodes[i].x*fr.w:null;
    else if(kk==='pt:y') v=(i>=0&&ED.nodes[i])?ED.nodes[i].y*fr.h:null;
    else if(kk==='sz:x') v=fr.w; else if(kk==='sz:y') v=fr.h;
    else if(kk==='pv:x') v=ED.preview.w; else if(kk==='pv:y') v=ED.preview.h;
    if(v!=null){inp.value=inStr(v);inp.classList.remove('bad');}
  });
  const runEl=edDims.querySelector('.edrun');
  if(runEl){ if(i>0&&ED.nodes[i]&&ED.nodes[i-1]){const dx=Math.abs(ED.nodes[i].x-ED.nodes[i-1].x)*fr.w,dy=Math.abs(ED.nodes[i].y-ED.nodes[i-1].y)*fr.h;runEl.textContent='from last point: '+fmtIn(dx)+' across, '+fmtIn(dy)+(fr.abs?' deep':' up');} else runEl.textContent=''; }
  const all=edDims.querySelector('#edReadAll');
  if(all){const pts=sampleNodes(ED.nodes,p=>p);let x0=1e9,x1=-1e9,y0=1e9,y1=-1e9;pts.forEach(p=>{x0=Math.min(x0,p.x);x1=Math.max(x1,p.x);y0=Math.min(y0,p.y);y1=Math.max(y1,p.y);});
    all.textContent='Overall '+fmtIn((x1-x0)*fr.w)+' × '+fmtIn((y1-y0)*fr.h)+' · '+ED.nodes.length+' point'+(ED.nodes.length===1?'':'s');}
}
/* ---------- Phase 2 (owner, 2026-12-12): the "Start from" gallery ----------
   Pick a ready shape of this kind to begin, then change its sizes (Phase 1). A brand-new shape opens the gallery first; an
   existing shape being edited opens it only on Start from. loadTemplate seeds the editor exactly as opening that type would. */
function loadTemplate(t){
  const k=ED.kind;
  if(t&&t.nodes){
    ED.nodes=clone(t.nodes);
    ED.def=(t.def&&typeof t.def==='object')?clone(t.def):((k==='edge'||k==='extra')?{w:2,h:2}:null);
    edLoadTop(t.nodes?t:null);
    if(k==='corner'&&t.sizing) ED.sizing=t.sizing;
    if(t.group) ED.group=t.group;
  }else{
    ED.nodes=clone(DEFAULTS[k]);
    ED.def=(k==='edge'||k==='extra')?{w:2,h:2}:null;
    edLoadTop(null);
  }
  ED.sym=canSym(k)&&isSym(ED.nodes,k); ED.sel=-1; dimsKey=null;
  $('#edSym').checked=ED.sym; if(k==='corner')$('#edSizing').value=ED.sizing||'wd';
  crownUI();
  const gs=k==='side'?null:groupsFor(k,ED.group);
  if(gs){const sel=$('#edGroup');sel.innerHTML='';gs.forEach(g=>sel.append(h('option',{value:g[0]},g[1])));sel.value=ED.group;}
  edRender(); refresh(true);
}
function closeGallery(){ if(edGallery){edGallery.hidden=true;edGallery.innerHTML='';} const b=$('#edStart'); if(b)b.setAttribute('aria-expanded','false'); }
function openGallery(){
  if(!edGallery) return;
  const list=(edTemplates(ED.kind)||[]).filter(t=>t.id!==ED.srcId);
  const head=h('div',{class:'ghead'},h('span',{class:'gt',text:'Start this '+(KIND_ONE[ED.kind]||'shape').toLowerCase()+' from a ready shape, then change its sizes'}),
    h('button',{class:'link gx',type:'button',onclick:closeGallery},'Close'));
  const blank=h('button',{class:'gcard blank',type:'button',title:'Start from an empty shape',onclick:()=>{loadTemplate(null);closeGallery();}});
  blank.innerHTML='<svg viewBox="0 0 78 58" width="78" height="58" aria-hidden="true"></svg>';
  blank.appendChild(h('span',{class:'gn',text:'Blank'}));
  const cards=[blank];
  list.forEach(t=>{ const c=h('button',{class:'gcard',type:'button',title:t.name,onclick:()=>{loadTemplate(t);closeGallery();}});
    c.innerHTML=thumb(t,78,58); c.appendChild(h('span',{class:'gn',text:t.name})); cards.push(c); });
  edGallery.innerHTML=''; edGallery.append(head); cards.forEach(c=>edGallery.append(c)); edGallery.hidden=false;
  const b=$('#edStart'); if(b)b.setAttribute('aria-expanded','true');
}
const edStartBtn=$('#edStart');
if(edStartBtn) edStartBtn.addEventListener('click',()=>{ if(edGallery&&!edGallery.hidden) closeGallery(); else openGallery(); });
/* ---------- Phase 3 (owner, 2026-12-12): editor/preview layout ----------
   Stacked (editor above the preview) or side by side, remembered per browser. Side by side lets you watch the 3D result
   next to the editor instead of below the fold. Narrow screens stay stacked (the CSS only splits at >=900px). */
const LAYOUT_KEY='sb.edLayout';
function layoutGet(){ try{ return localStorage.getItem(LAYOUT_KEY)==='split'?'split':'stack'; }catch(e){ return 'stack'; } }
function layoutSet(v){ try{ localStorage.setItem(LAYOUT_KEY,v); }catch(e){} }
function applyLayout(){
  const split=layoutGet()==='split', st=$('#stage'), b=$('#edLayout');
  if(st) st.classList.toggle('ed-split',split&&ED.open);
  if(b){ b.textContent=split?'Stacked':'Side by side'; b.setAttribute('aria-pressed',split?'true':'false'); }
}
const edLayoutBtn=$('#edLayout');
if(edLayoutBtn) edLayoutBtn.addEventListener('click',()=>{ layoutSet(layoutGet()==='split'?'stack':'split'); applyLayout(); });
function svgPt(ev){const p=edSvg.createSVGPoint();p.x=ev.clientX;p.y=ev.clientY;const r=p.matrixTransform(edSvg.getScreenCTM().inverse());return V(r.x,r.y);}
function segCtrl(i){const a=ED.nodes[i],b=ED.nodes[i+1];return [V(a.x,a.y),a.ho?V(a.x+a.ho[0],a.y+a.ho[1]):V(a.x,a.y),b.hi?V(b.x+b.hi[0],b.y+b.hi[1]):V(b.x,b.y),V(b.x,b.y)];}
function bez(c,t){const u=1-t;return V(u*u*u*c[0].x+3*u*u*t*c[1].x+3*u*t*t*c[2].x+t*t*t*c[3].x,u*u*u*c[0].y+3*u*u*t*c[1].y+3*u*t*t*c[2].y+t*t*t*c[3].y);}
function insertCore(s,F,thr){
  const k=ED.kind;
  if(ED.sym){const l=F.toL(s);if(!isLeftHalf(l,k)&&!isCenter(l,k))s=F.toS(mirrorPt(l,k));}
  let best={d:1e9};
  for(let i=0;i<ED.nodes.length-1;i++){const c=segCtrl(i);for(let j=1;j<60;j++){const t=j/60,d=dist(F.toS(bez(c,t)),s);if(d<best.d)best={d,i,t};}}
  if(best.d>thr) return false;
  const {i,t}=best,a=ED.nodes[i],b=ED.nodes[i+1],c=segCtrl(i); let node;
  if(!a.ho&&!b.hi){const p=lerp(c[0],c[3],t);node=N(p.x,p.y);}
  else{
    const q0=lerp(c[0],c[1],t),q1=lerp(c[1],c[2],t),q2=lerp(c[2],c[3],t),r0=lerp(q0,q1,t),r1=lerp(q1,q2,t),p=lerp(r0,r1,t);
    if(a.ho)a.ho=[q0.x-a.x,q0.y-a.y]; if(b.hi)b.hi=[q2.x-b.x,q2.y-b.y];
    node=N(p.x,p.y,[r0.x-p.x,r0.y-p.y],[r1.x-p.x,r1.y-p.y],1);
  }
  ED.nodes.splice(i+1,0,node);
  if(ED.sym){ED.nodes=symmetrize(ED.nodes,k);ED.sel=ED.nodes.findIndex(x=>Math.abs(x.x-node.x)<1e-9&&Math.abs(x.y-node.y)<1e-9);}
  else ED.sel=i+1;
  return true;
}
function insertAt(s){if(insertCore(s,FR[ED.kind],5)){edRender();refresh();}else{ED.sel=-1;edRender();}}
function dragCore(dg,p){
  const k=ED.kind; let i=dg.i,hd=dg.h;
  if(ED.sym&&i>=ghostFrom()){i=ED.nodes.length-1-i;p=mirrorPt(p,k);if(hd)hd=hd==='hi'?'ho':'hi';}
  const n=ED.nodes[i]; if(!n) return;
  if(dg.type==='n'){p=constrain(i,p);n.x=+p.x.toFixed(4);n.y=+p.y.toFixed(4);}
  else{const v=[p.x-n.x,p.y-n.y];n[hd]=v;const o=hd==='hi'?'ho':'hi';if(n.smooth&&n[o]){const L=Math.hypot(n[o][0],n[o][1]),d=norm(V(-v[0],-v[1]));n[o]=[d.x*L,d.y*L];}}
  if(ED.sym)ED.nodes=symmetrize(ED.nodes,k);
}
function smoothCore(){
  const i=ED.sel;if(i<0)return;const n=ED.nodes[i];if(!n)return;
  if(n.hi||n.ho){n.hi=null;n.ho=null;n.smooth=false;}
  else{const prev=ED.nodes[Math.max(0,i-1)],next=ED.nodes[Math.min(ED.nodes.length-1,i+1)],d=norm(V(next.x-prev.x,next.y-prev.y)),L=dist(V(prev.x,prev.y),V(next.x,next.y))/6||0.1;
    if(i>0)n.hi=[-d.x*L,-d.y*L]; if(i<ED.nodes.length-1)n.ho=[d.x*L,d.y*L]; n.smooth=i>0&&i<ED.nodes.length-1;}
  if(ED.sym)ED.nodes=symmetrize(ED.nodes,ED.kind);
}
function deleteCore(){const i=ED.sel,last=ED.nodes.length-1;if(i<=0||i>=last)return;ED.nodes.splice(i,1);if(ED.sym)ED.nodes=symmetrize(ED.nodes,ED.kind);ED.sel=-1;}
let drag=null;
edSvg.addEventListener('pointerdown',ev=>{
  const s=svgPt(ev),t=ev.target.closest('[data-n],[data-h]');
  if(t){
    if(t.dataset.n!==undefined){const i=+t.dataset.n;drag={type:'n',i};ED.sel=partnerOf(i);}
    else{const sp=t.dataset.h.split(':');drag={type:'h',i:+sp[0],h:sp[1]};ED.sel=partnerOf(+sp[0]);}
    edSvg.setPointerCapture(ev.pointerId);ev.preventDefault();edRender();
  } else insertAt(s);
});
edSvg.addEventListener('pointermove',ev=>{
  if(!drag)return;
  dragCore(drag,FR[ED.kind].toL(svgPt(ev)));
  edRender(); refresh();
});
const endDrag=()=>{drag=null;};
edSvg.addEventListener('pointerup',endDrag); edSvg.addEventListener('pointercancel',endDrag);
$('#edSmooth').addEventListener('click',()=>{smoothCore();edRender();refresh();});
function deleteSel(){deleteCore();edRender();refresh();}
$('#edDelete').addEventListener('click',deleteSel);
document.addEventListener('keydown',ev=>{
  if(!ED.open)return;
  const tg=document.activeElement.tagName;
  if((ev.key==='Delete'||ev.key==='Backspace')&&tg!=='INPUT'&&tg!=='SELECT'&&tg!=='TEXTAREA'){ev.preventDefault();deleteSel();}
  if(ev.key==='Escape'&&!$('#dlg').open)closeEditor();
});
$('#edSym').addEventListener('change',ev=>{ED.sym=ev.target.checked;if(ED.sym)ED.nodes=symmetrize(ED.nodes,ED.kind);ED.sel=-1;edRender();refresh();});
SLOPE_BTNS.forEach(([id,k])=>$(id).addEventListener('click',()=>{edSetSlope(k);crownUI();edRender();refresh(true);}));
[['#edProfFront','front'],['#edProfSide','side']].forEach(([id,which])=>$(id).addEventListener('click',()=>{edSetProfile(which);crownUI();edRender();refresh();}));
$('#edSizing').addEventListener('change',ev=>{ED.sizing=ev.target.value;refresh(true);});
$('#edGroup').addEventListener('change',ev=>{ED.group=ev.target.value;refresh();});
$('#edName').addEventListener('input',ev=>{ED.name=ev.target.value;});
$('#edCancel').addEventListener('click',closeEditor);
$('#edUse').addEventListener('click',()=>{
  const id=ED.jobId||('job:'+(++LIVE.jobCount));
  jobTypes[id]=Object.assign({id,kind:ED.kind,name:(ED.name||'').trim()||`Custom ${KIND_ONE[ED.kind]}`,sizing:ED.sizing,group:ED.group,add:0},edTopFields());
  setSlot(ED.slot,id); if(ED.slot==='top') topPicked(id); closeEditor();
});
async function saveFromEditor(asNew){
  const f=$('#edName'),name=f.value.trim();
  if(!name){f.focus();f.placeholder='Give the shape a name first';return;}
  if(!asNew&&ED.stdId){
    /* a standard shape changed in place, for the whole shop */
    const cur=stdTypes().find(x=>x.id===ED.stdId); if(!cur) return;
    try{await saveStdShape(ED.stdId,Object.assign({},cur,{name,sizing:ED.kind==='corner'?(ED.sizing||cur.sizing):cur.sizing,group:ED.group},edTopFields()),true);}
    catch(err){sayErr(err,'The shape could not be updated.');return;}
    LIB.msg=`“${name}” was updated for every PC. Stones already in CorelDRAW keep their shape.`;
    closeEditor(); return;
  }
  /* a new type made from an existing one (Copy and edit, Save as New Type) keeps its other settings: price add, sizes, placement */
  const src=asNew&&ED.srcId?typeOf(ED.srcId,ED.kind):null, from=src&&src.kind===ED.kind&&src.id!=='__edit'?Object.assign({},src,{tags:(src.tags||[]).slice()}):{};
  const base=(!asNew&&ED.typeId&&customTypes().find(x=>x.id===ED.typeId))||(asNew?from:{});
  /* a changed shape is saved as a new version, so pieces built with the old one keep it */
  const t=Object.assign({},base,{kind:ED.kind,name,sizing:ED.sizing,group:ED.group,status:'approved',ver:asNew?1:(base.ver||1)+1,lineage:asNew?'':(base.lineage||'')},edTopFields()); let id;
  try{id=await storeSet('types',null,encodeType(t));}catch(err){sayErr(err,'The shape could not be saved.');return;}
  if(ED.slot){setSlot(ED.slot,'c:'+id);if(ED.slot==='top')topPicked('c:'+id);}
  LIB.msg=`“${name}” was saved${asNew?'':' as version '+t.ver}`;
  closeEditor();
}
$('#edSaveNew').addEventListener('click',()=>saveFromEditor(true));
$('#edUpdate').addEventListener('click',()=>saveFromEditor(false));
return {canSym,isLeftHalf,isCenter,partnerOf,openEditor,setSlot,insertCore,dragCore,smoothCore,deleteCore};
};
})();
