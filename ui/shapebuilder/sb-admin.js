/* DeepCarve Shape Builder: the Admin pages: list items and their forms, engraving rules, item types and the Admin menu.
 * Moved out of sb-app.js on 2026-12-07 with no change to the code (tech debt F20). Each SB.<name> below is called by sb-app.js
 * where the code used to be, with the names it uses from the builder; it gives back the names the rest of the builder uses.
 * Values of the builder that are changed after the start (the piece P, the page, the selection) are read and set through
 * LIVE, so they are always the current ones.
 * Loaded before sb-app.js (shapebuilder.html). */
(function(){
'use strict';
const SB=window.SB=window.SB||{};

SB.makeAdmin=function({$,h,ap,clone,DEF_MEMBERS,DEF_ITEMS,DEF_FIN,DEF_ADDS,defsRec,diffFromShipped,newRid,errText,sayErr,askYes,storeSet,storeDelRecs,
  hiddenOf,canHide,setHidden,backToStd,stat,MEMBER_FOR,items,refresh,row,noEngraveOf,LIVE}){
/* ---------- Admin ---------- */
const dig=(o,...ks)=>ks.reduce((a,k)=>a==null?undefined:a[k],o);
function put(o,ks,v){let a=o;ks.slice(0,-1).forEach(k=>{if(a[k]==null||typeof a[k]!=='object')a[k]={};a=a[k];});if(v==null) delete a[ks[ks.length-1]]; else a[ks[ks.length-1]]=v;}
/* the status and buttons of one list item in Admin: Edit (its Update saves it in place for the whole shop), Back to standard
   for a changed standard item, Hide or Show for a standard one, Delete for one the shop added. area: the hide area, cat: the defs list */
/* the Delete question for an item the shop added: unlike Hide, a deleted one is gone from pieces that use it too */
function delAsk(cat,d){
  const here=!!LIVE.P&&JSON.stringify(LIVE.P).includes('"'+d.id+'"');
  const lose=cat==='item'?`Pieces built as it are built as a ${items().filter(i=>i.id!==d.id)[0].name} instead`:'Pieces that use it lose it';
  return `Delete “${d.name}”? It is removed for every PC. ${lose}${here?' (the piece being built uses it)':''}.`;
}
function libRow(area,cat,d,onEdit){
  const hid=hiddenOf(area,d);
  return [d.builtIn?(d.changed?stat('Changed','amber','The shop changed this standard item'):h('span',{class:'tag',text:'Standard'})):null,
    hid?stat('Hidden','',cat==='member'?'Not offered when choosing a shape\'s finishing type':'Not offered in the builder'):null,
    h('button',{class:'link',type:'button',onclick:onEdit},'Edit'),
    d.builtIn&&d.changed?h('button',{class:'link',type:'button',onclick:()=>backToStd(cat,d.id,d.name)},'Back to standard'):null,
    d.builtIn&&canHide(area,d.id)?h('button',{class:'link',type:'button',onclick:()=>setHidden(area,d.id,!hid,d.hidden)},hid?'Show':'Hide'):null,
    !d.builtIn?h('button',{class:'link',type:'button',onclick:async()=>{if(!await askYes(delAsk(cat,d)))return;try{await storeDelRecs(cat,d.id);}catch(err){sayErr(err,'This could not be deleted.');}refresh(true);}},'Delete'):null];
}
/* one Admin list (finishing types, finishes, additions): each item with its status and buttons, then a New button.
   fields: its form's fields, blank: a new one's starting values (the *_FIELDS and *_BLANK lists by ADSEC).
   The Price Book grids are gone: DeepCarve's Pricing module is the only price book. */
function defList(title,cat,list,fields,blank){
  const one=title==='Finishes'?'Finish':title.replace(/s$/,'');
  return h('section',null,h('h2',{text:title}),h('ul',{class:'lib'},list.map(d=>h('li',null,h('span',{text:d.name}),
      libRow(cat,cat,d,()=>openForm('Edit '+d.name,fields,d,v=>saveDef(cat,d.id,v),'Update'))))),
    h('button',{type:'button',style:'margin-top:8px',onclick:()=>openForm('New '+one,fields,blank,v=>saveDef(cat,null,v))},'New '+one));
}
/* a dropdown that takes several choices, the way Applicable To works in the DeepCarve price settings.
   An empty list means all of them, so anything added later is included too. */
function multiPick(opts,get,set,o){
  o=o||{}; const allLabel=o.all||'All', det=h('details',{class:'mpick'}), sum=h('summary',{'aria-label':o.label||''}), list=h('div',{class:'mlist'});
  const paint=()=>{
    const v=get()||[], all=!v.length, names=opts.filter(x=>v.includes(x[0])).map(x=>x[1]);
    sum.textContent=all?allLabel:(names.length?(names.length<=3?names.join(', '):`${names.length} of ${opts.length} selected`):'None of the current ones');
    list.innerHTML='';
    ap(list,h('label',{class:'check'},h('input',{type:'checkbox',checked:all,onchange:ev=>{set(ev.target.checked?[]:opts.map(x=>x[0]));paint();}}),h('b',{text:allLabel})),
      opts.map(x=>h('label',{class:'check'},h('input',{type:'checkbox',checked:all||v.includes(x[0]),onchange:ev=>{
        let cur=all?opts.map(z=>z[0]):v.slice();
        if(ev.target.checked){if(!cur.includes(x[0]))cur.push(x[0]);}else cur=cur.filter(z=>z!==x[0]);
        if(cur.length)set(cur); paint();}}),x[1])));
  };
  ap(det,sum,list); paint(); return det;
}
/* the values an openForm dialog starts with: a copy of init, with yes/no fields as 'yes' or 'no' and a size list as text */
function formValues(init){
  const v=clone(init||{}); if(typeof v.byFinish==='boolean') v.byFinish=v.byFinish?'yes':'no'; if(typeof v.cut==='boolean') v.cut=v.cut?'yes':'no'; if('pricing' in v&&v.draw==null) v.draw=''; if(Array.isArray(v.sizes)) v.sizeText=v.sizes.join(', ');
  return v;
}
/* one field of an openForm dialog, shown from v[f.k] and written back to it: note, words only; pick, a dropdown that takes several choices;
   multi, a row of check boxes; opts, a dropdown; else a number box (num) or a text box */
function formField(f,v){
  if(f.note) return h('span',{class:'sub',text:f.note});   // words only (owner, 2026-12-10: a top with four slopes says so)
  if(f.pick) return multiPick(f.pick,()=>v[f.k]||[],a=>{v[f.k]=a;},{all:f.all,label:f.label});
  if(f.multi) return h('div',{style:'display:flex;flex-wrap:wrap;gap:4px 12px'},f.multi.map(o=>h('label',{class:'check',style:'margin:0'},h('input',{type:'checkbox',checked:(v[f.k]||[]).includes(o[0]),onchange:ev=>{const a=new Set(v[f.k]||[]);if(ev.target.checked)a.add(o[0]);else a.delete(o[0]);v[f.k]=[...a];}}),o[1])));
  if(f.opts) return h('select',{value:v[f.k]==null?f.opts[0][0]:v[f.k],onchange:ev=>{v[f.k]=ev.target.value;}},f.opts.map(o=>h('option',{value:o[0]},o[1])));
  return h('input',{type:f.num?'number':'text',value:v[f.k]==null?'':v[f.k],oninput:ev=>{v[f.k]=f.num?(parseFloat(ev.target.value)||0):ev.target.value;}});
}
function openForm(title,fields,init,onSave,saveLabel){
  const dlg=$('#dlg'), v=formValues(init);
  dlg.innerHTML='';
  ap(dlg,h('h2',{text:title}),fields.map(f=>row(f.label,formField(f,v))),
    h('div',{class:'sub',id:'dlgNote'}),
    h('div',{class:'acts'},h('button',{type:'button',onclick:()=>dlg.close()},'Cancel'),h('button',{type:'button',class:'primary',onclick:async()=>{
      if(!String(v.name||'').trim()){$('#dlgNote').textContent='Give it a name first.';return;}
      fields.forEach(f=>{if(f.opts&&v[f.k]==null)v[f.k]=f.opts[0][0];});
      try{await onSave(v);dlg.close();refresh(true);}catch(err){$('#dlgNote').textContent=errText(err,'This could not be saved.');}
    }},saveLabel||'Save')));
  dlg.showModal();
}
async function saveDef(cat,id,v){
  const rid=id||newRid(v.name,cat);
  /* finishes, additions and finishing types (Admin lists); item types have their own form (itemTypeList) */
  const rec={cat,rid,name:String(v.name).trim().slice(0,60)};
  if(cat==='finish') rec.look=v.look;
  if(cat==='add'){rec.pricing=v.pricing;rec.byFinish=v.byFinish==='yes';rec.min=+v.min||0;rec.draw=v.draw||'';rec.size=+v.size||0;rec.size2=+v.size2||0;rec.depth=+v.depth||0;rec.depthRate=+v.depthRate||0;rec.cut=!(v.cut==='no'||v.cut===false);}
  /* cat stays 'member' (members() reads that); the shape category it is for goes in "for" */
  if(cat==='member'){rec.for=MEMBER_FOR.includes(v.cat)?v.cat:'top';rec.sizing=v.sizing;rec.sizes=String(v.sizeText||'').split(',').map(x=>x.trim().toLowerCase().replace(/\s*x\s*/,'x').replace(/["”]/g,'')).filter(x=>/^\d+(\.\d+)?(x\d+(\.\d+)?)?$/.test(x));rec.pricing=v.pricing;rec.byFinish=v.byFinish==='yes';rec.min=+v.min||0;}
  await saveListRec(cat,rid,rec);
}
/* a list record (item type, finish, addition, finishing type). For a standard item only what differs from the shipped one
   is kept (merged() lays the record over it), so a later release's corrections to the other fields still come through;
   nothing different means nothing to keep. */
const LIST_DFLT={add:{byFinish:false,min:0,draw:'',size:0,size2:0,depth:0,depthRate:0,cut:true},member:{byFinish:false,min:0,sizes:[]}};
async function saveListRec(cat,rid,rec){
  const sd=({item:DEF_ITEMS,finish:DEF_FIN,add:DEF_ADDS,member:DEF_MEMBERS}[cat]||[]).find(d=>d.id===rid);
  if(sd){
    /* an item type with no faces of its own that cannot be engraved follows the engraving rules (noEngraveOf) */
    /* a field the shipped item does not have counts as the value the builder reads for it (the form's own default) */
    const dflt=(LIST_DFLT[cat]||{}), was=k=>{if(cat==='item'&&k==='noEngrave'&&sd.noEngrave==null)return noEngraveOf(sd);const x=sd[cat==='member'&&k==='for'?'cat':k];return x===undefined&&k in dflt?dflt[k]:x;};
    if(!diffFromShipped(rec,was)){if(defsRec(cat,rid))await storeDelRecs(cat,rid);return;}
  }
  await storeSet('defs',cat+'_'+rid,rec);
}
return {libRow,defList,multiPick,openForm,saveListRec};
};

SB.makeAdminTypes=function({$,h,ap,FD,DEF_ITEMS,PATTERNS,newRid,errText,askYes,RULES,allTypes,items,finishes,itemFaceDefs,itemStdDefault,lookOf,
  newPiece,eff,buildParts,snapQ,refresh,row,libRow,saveListRec,noEngraveOf,engraveRules,engraveRuleDo,engShapes,LIVE}){
/* ---------- Admin: engraving rules ---------- */
/* a rule or exemption just added is a draft on this PC until both its surface and its finish are chosen; only then is it saved for every PC */
const ENGD={offFinish:[],exempt:[]};
function engraveAdmin(){
  const R=engraveRules(), fins=[['*','Any finish']].concat(finishes().filter(f=>f.look!=='rock').map(f=>[f.id,f.name])), its=[['*','All item types']].concat(items().map(i=>[i.id,i.name]));
  const sel=(opts,val,on,label)=>h('select',{value:val,'aria-label':label,onchange:ev=>on(ev.target.value)},opts.map(o=>h('option',{value:o[0]},o[1])));
  const finRows=(key,what)=>{const list=R[key], dr=ENGD[key];
    const fail='The engraving rule could not be saved.';
    return list.map((s,i)=>h('div',{class:'erule'},sel(engShapes(),s.shape,v=>engraveRuleDo(()=>RULES.change(key,s,{shape:v}),fail),what+' surface '+(i+1)),sel(fins,s.finish,v=>engraveRuleDo(()=>RULES.change(key,s,{finish:v}),fail),what+' finish '+(i+1)),
      h('button',{class:'link',type:'button','aria-label':'Remove this '+what.toLowerCase(),onclick:async()=>{if(!await askYes(`Remove this ${what.toLowerCase()}? Engraving changes for every PC.`,'Remove'))return;engraveRuleDo(()=>RULES.remove(key,s),'The engraving rule could not be removed.');}},'Remove')))
    .concat(dr.map((s,i)=>{const n=list.length+i+1, done=()=>{if(s.shape&&s.finish){dr.splice(dr.indexOf(s),1);engraveRuleDo(()=>RULES.add(key,{shape:s.shape,finish:s.finish}),fail);}else refresh(true);};
      return h('div',{class:'erule'},sel([['','Choose a surface']].concat(engShapes()),s.shape,v=>{s.shape=v;done();},what+' surface '+n),sel([['','Choose a finish']].concat(fins),s.finish,v=>{s.finish=v;done();},what+' finish '+n),
        h('button',{class:'link',type:'button','aria-label':'Remove this '+what.toLowerCase(),onclick:()=>{dr.splice(i,1);refresh(true);}},'Remove'),
        h('small',{class:'sub',style:'margin:0',text:'Not in use until both are chosen'}));}));};
  return h('section',null,h('h2',{text:'Engraving Rules'}),
    h('div',{class:'sub',style:'margin:0 0 8px',text:'Which faces of an item type can be engraved is set on the item type itself: Item Types, then Edit. The rules here are for finishes, wherever they are used. Rock Pitch is never engraved. After that an exemption wins, then a finish rule, then the item type.'}),
    h('h3',{text:'No Engraving by Finish'}),finRows('offFinish','Rule'),
    h('button',{type:'button',onclick:()=>{ENGD.offFinish.push({shape:'',finish:''});refresh(true);}},'Add Finish Rule'),
    h('h3',{text:'Exemptions'}),h('div',{class:'sub',style:'margin:0 0 6px',text:'A surface that matches an exemption can be engraved even when a rule above turns it off.'}),finRows('exempt','Exemption'),
    h('button',{type:'button',onclick:()=>{ENGD.exempt.push({shape:'',finish:''});refresh(true);}},'Add Exemption'));
}

/* ---------- item types: one editor for what an item is, how it is priced, and what each of its faces is ---------- */
/* the parts of an assembly item type, for listing their faces */
function assemblyParts(it){
  const keep=LIVE.P; let parts=[];
  /* owner, 2026-12-10: a model's repeated parts are listed once, by their template (Door, not Door 1 to Door 16) */
  try{LIVE.P=newPiece(it.id);const seen=new Set();parts=buildParts(eff()).map(p=>({id:p.tid||p.id,name:p.tid&&p.tid!==p.id?String(p.name).replace(/ \d+$/,''):p.name,faces:p.fdefs})).filter(p=>!seen.has(p.id)&&seen.add(p.id));}catch(err){parts=[];}
  LIVE.P=keep; return parts;
}
function itemTypeList(){
  return h('section',null,h('h2',{text:'Item Types'}),
    h('div',{class:'sub',style:'margin:0 0 6px',text:'An item type sets how a piece is built and priced, the standard finish of each face, and which faces can be engraved.'}),
    h('ul',{class:'lib'},items().map(d=>{
      const asm=d.family==='assembly', n=asm?null:itemFaceDefs(d), off=noEngraveOf(d), nOff=asm?off.length:n.filter(f=>off.includes(f.id)).length;
      return h('li',null,h('span',null,d.name,h('small',{class:'isub',text:(asm?'Assembly':d.family==='upright'?'Upright':itemFaceDefs(d)===FD.slant?'Slant profile':itemFaceDefs(d)===FD.bevel?'Bevel profile':'Profile')+(asm?'':` · ${n.length} faces`)+(nOff?` · ${nOff} not engraved`:'')})),
        libRow('item','item',d,()=>openItemEditor(d)));
    })),
    h('button',{type:'button',style:'margin-top:8px',onclick:()=>openItemEditor(null)},'New Item Type'));
}
function openItemEditor(it){
  const dlg=$('#dlg'), asm=!!it&&it.family==='assembly', parts=asm?assemblyParts(it):null;
  const v=it?{name:it.name,family:it.family,profile:it.profile||'profile:rect',pattern:it.pattern,axis:it.axis,dims:(it.dims||[24,8,24]).slice(),std:Object.assign({},it.std||{}),off:noEngraveOf(it).slice()}
    :{name:'',family:'upright',profile:'profile:rect',pattern:'sqft_lh',axis:'width',dims:[24,8,24],std:{},off:['bottom']};
  const sel=(opts,get,set,label)=>h('select',{value:get(),'aria-label':label,onchange:ev=>{set(ev.target.value);draw();}},opts.map(o=>h('option',{value:o[0]},o[1])));
  const sw=(on,set,label)=>h('label',{class:'check',style:'margin:0'},h('input',{type:'checkbox',class:'switch',role:'switch',checked:on,'aria-label':label,onchange:ev=>{set(ev.target.checked);draw();}}),on?'Yes':'No');
  /* a new item type starts with the pricing its kind usually has */
  const priceDefault=()=>{const g=v.family==='upright'?'up':itemFaceDefs(v)===FD.slant?'slant':'flat';v.pattern=g==='up'?'sqft_lh':g==='slant'?'linear':'sqft_lw';v.axis=g==='up'?'width':g==='slant'?'size':'height';};
  const isOff=(pid,fid)=>v.off.includes(fid)||v.off.includes(pid+'.'+fid);
  const setOff=(pid,fid,off)=>{const key=asm?pid+'.'+fid:fid;
    if(asm&&v.off.includes(fid)){/* an older choice that covered every part: spell it out part by part */v.off=v.off.filter(x=>x!==fid).concat(parts.filter(p=>p.faces.some(f=>f.id===fid)).map(p=>p.id+'.'+fid));}
    v.off=v.off.filter(x=>x!==key); if(off) v.off.push(key);};
  function draw(){
    dlg.innerHTML=''; dlg.classList.remove('wide');dlg.classList.add('itemdlg');
    const faces=asm?null:itemFaceDefs(v), stdDef=asm?{}:itemStdDefault(v), lab=itemLabels(it,v.family);
    const faceRow=(pid,f,withStd)=>{const fin=withStd?(v.std[f.id]||stdDef[f.id]||'sawn'):null, rock=withStd&&lookOf(fin)==='rock', off=isOff(pid,f.id);
      return h('div',{class:'ftr'},h('span',{class:'fn',text:f.label}),
        withStd?sel(finishes().map(x=>[x.id,x.name]),()=>fin,x=>{v.std[f.id]=x;},'Standard finish of the '+f.label):null,
        sw(!off,on=>setOff(pid,f.id,!on),'Engraving on the '+(pid&&asm?pid+' ':'')+f.label));};
    ap(dlg,h('h2',{text:it?'Edit '+it.name:'New Item Type'}),
      h('h3',{text:'1. What It Is'}),
      row('Name',h('input',{type:'text',id:'itName',value:v.name,'aria-label':'Item type name',oninput:ev=>{v.name=ev.target.value;}})),
      asm?h('div',{class:'sub',text:'An assembly of parts. Its parts and sizes are fixed; each part\'s faces are listed below.'}):[
        row('Built As',sel([['upright','Upright, shaped from the front (a tablet)'],['profile','Profile, shaped from the end (a base, bevel or slant)']],()=>v.family,x=>{v.family=x;if(!it)priceDefault();},'Built as')),
        v.family==='profile'?row('End Profile',sel(allTypes('profile').map(t=>[t.id,t.name]),()=>v.profile,x=>{v.profile=x;if(!it)priceDefault();},'End profile')):null,
        h('h3',{text:'2. Size and Price'}),
        row('Priced By',sel(PATTERNS,()=>v.pattern,x=>{v.pattern=x;},'Priced by')),
        row('Price Key',sel([['width','Thickness (width)'],['height','Height'],['size','Size (width × height)'],['piece','Per piece'],['manual','Entered by hand']],()=>v.axis,x=>{v.axis=x;},'Price key')),
        row('Starting Size',h('div',{class:'dims3'},lab.map((l,i)=>h('label',null,h('span',{text:l}),h('input',{type:'number',min:2,step:2,value:v.dims[i],'aria-label':'Starting '+l.toLowerCase(),onchange:ev=>{v.dims[i]=snapQ(parseFloat(ev.target.value)||v.dims[i]);ev.target.value=v.dims[i];}}))))),
        h('h3',{text:`3. Its ${faces.length} Faces`}),
        h('div',{class:'sub',style:'margin:0 0 6px',text:'These are the faces this item type has. Set the standard finish of each and whether it can be engraved.'}),
        h('div',{class:'ftr head'},h('span',{text:'Face'}),h('span',{text:'Standard Finish'}),h('span',{text:'Can Be Engraved'})),
        faces.map(f=>faceRow('main',f,true)),
        h('div',{class:'sub',style:'margin:8px 0 0',text:'A face that is Rock Pitch is never engraved, whatever is set here. The choice counts when that face is given another finish.'})],
      asm?[h('h3',{text:'Faces of Each Part'}),h('div',{class:'sub',style:'margin:0 0 6px',text:'Set which faces of each part can be engraved.'}),
        parts.map(p=>h('details',{class:'pfaces'},h('summary',{text:`${p.name} · ${p.faces.filter(f=>isOff(p.id,f.id)).length} of ${p.faces.length} not engraved`}),p.faces.map(f=>faceRow(p.id,f,false))))]:null,
      h('div',{class:'sub',id:'dlgNote'}),
      h('div',{class:'acts'},h('button',{type:'button',onclick:()=>{dlg.classList.remove('itemdlg');dlg.close();}},'Cancel'),h('button',{type:'button',class:'primary',onclick:async()=>{
        if(!String(v.name||'').trim()){$('#dlgNote').textContent='Give it a name first.';return;}
        try{await saveItemType(it?it.id:null,v,asm,parts);dlg.classList.remove('itemdlg');dlg.close();refresh(true);}catch(err){$('#dlgNote').textContent=errText(err,'This could not be saved.');}
      }},it?'Update':'Save')));
  }
  dlg.addEventListener('close',()=>dlg.classList.remove('itemdlg'),{once:true});
  draw(); if(!dlg.open) dlg.showModal();
}
/* the size labels of an item type: an existing one keeps its own (Thickness, Back Height ...) unless Built As changes */
function itemLabels(it,family){
  if(it&&it.family===family&&Array.isArray(it.labels)&&it.labels.length===3) return it.labels.slice();
  return family==='upright'?['Length','Thickness','Height']:['Length','Width','Height'];
}
async function saveItemType(id,v,asm,parts){
  const name=String(v.name).trim().slice(0,60), rid=id||newRid(name,'item');
  if(asm){
    const spell=off=>{const k=[];parts.forEach(p=>p.faces.forEach(f=>{if(off.includes(f.id)||off.includes(p.id+'.'+f.id))k.push(p.id+'.'+f.id);}));return k;};
    const keys=spell(v.off), sd=DEF_ITEMS.find(d=>d.id===rid), shipped=sd?noEngraveOf(sd):null, sk=shipped?spell(shipped):null;
    /* the same faces as shipped, spelled out part by part, count as the shipped list (so a later release's change still comes through) */
    await saveListRec('item',rid,{cat:'item',rid,name,noEngrave:sk&&sk.length===keys.length&&sk.every(x=>keys.includes(x))?shipped:keys}); return;
  }
  const family=v.family==='profile'?'profile':'upright', shape={family,profile:v.profile||'profile:rect'}, faces=itemFaceDefs(shape), stdDef=itemStdDefault(shape), std={}, cur=id?items().find(i=>i.id===id):null;
  faces.forEach(f=>{std[f.id]=v.std[f.id]||stdDef[f.id]||'sawn';});
  /* an upright has no end profile (none is kept for one) */
  await saveListRec('item',rid,{cat:'item',rid,name,family,profile:family==='profile'?shape.profile:undefined,pattern:v.pattern,axis:v.axis,dims:v.dims.map(x=>snapQ(+x||24)),
    labels:itemLabels(cur,family),std,noEngrave:faces.filter(f=>v.off.includes(f.id)).map(f=>f.id)});
}
return {engraveAdmin,itemTypeList};
};

SB.makeAdminMenu=function({h,ap,CATS,finishes,adds,members,refresh,defList,LIB,shapeLibrary,engraveAdmin,itemTypeList,ADD_DRAW,colorLibrary,LIVE}){
/* ---------- Admin: one menu for every setting ---------- */
const ADMENU=[['Asset Library',CATS.map(c=>['lib:'+c[0],c[1]]).concat([['lib:colors','Colors']])],
  ['Finishing',[['sec:Finishing Types','Finishing Types'],['sec:Finishes','Finishes'],['sec:Additions','Additions']]],
  ['Items and Rules',[['sec:Item Types','Item Types'],['sec:Engraving Rules','Engraving Rules']]]];
/* the fields of the Admin list forms (openForm), and a new one's starting values. Here, after ADD_DRAW. */
const MEMBER_FIELDS=[{k:'name',label:'Name'},{k:'cat',label:'Used For',opts:[['top','Top shapes and shapes'],['side','Side shapes'],['corner','Corners'],['edge','Edges'],['extra','Extras']]},{k:'sizing',label:'Sizing',opts:[['stretch','Stretches'],['fixed','One size, as drawn'],['sizes','A choice of sizes']]},{k:'sizeText',label:'Sizes (commas, like 2, 3 or 2x4)'},{k:'pricing',label:'Priced By',opts:[['linft','Linear foot'],['sqft','Square foot'],['each','Per piece'],['instance','Per instance']]},{k:'byFinish',label:'Price Varies by Finish',opts:[['no','No'],['yes','Yes']]},{k:'min',label:'Minimum (inches or sq ft)',num:true}],
  MEMBER_BLANK={name:'',cat:'corner',sizing:'sizes',sizes:[],pricing:'linft',byFinish:true,min:0};
const FINISH_FIELDS=[{k:'name',label:'Name'},{k:'look',label:'Looks Like',opts:[['polished','Polished'],['steeled','Steeled'],['sawn','Sawn'],['rock','Rock Pitch'],['starburst','Starburst']]}],
  FINISH_BLANK={name:'',look:'steeled'};
const ADD_FIELDS=[{k:'name',label:'Name'},{k:'pricing',label:'Priced By',opts:[['each','Each'],['linft','Linear foot'],['sqft','Square foot']]},{k:'byFinish',label:'Price Varies by Finish',opts:[['no','No'],['yes','Yes']]},{k:'min',label:'Minimum (inches or sq ft)',num:true},{k:'draw',label:'Drawn As',opts:ADD_DRAW},{k:'size',label:'Standard Width or Diameter',num:true},{k:'size2',label:'Standard Height',num:true},{k:'depth',label:'Standard Hole Depth',num:true},{k:'depthRate',label:'Extra per Inch of Depth ($)',num:true},{k:'cut',label:'Cut Out of Engraving',opts:[['yes','Yes'],['no','No']]}],
  ADD_BLANK={name:'',pricing:'each',byFinish:false,min:0,draw:'',size:0,size2:0,depth:0,cut:'yes'};
/* each sec: menu id with the builder of its one section: only the chosen one is built */
const ADSEC={'sec:Finishing Types':()=>defList('Finishing Types','member',members(),MEMBER_FIELDS,MEMBER_BLANK),
  'sec:Finishes':()=>defList('Finishes','finish',finishes(),FINISH_FIELDS,FINISH_BLANK),
  'sec:Additions':()=>defList('Additions','add',adds(),ADD_FIELDS,ADD_BLANK),
  'sec:Item Types':itemTypeList,'sec:Engraving Rules':engraveAdmin};
const ADNOTE={top:'The line across the top of an upright piece, or the top of a slant or bevel.',side:'The left and right sides of an upright piece.',corner:'Checks, rounds and other cuts where the top or bottom meets a side.',edge:'Edge shapes, and the end profiles of pieces shaped from the end.',extra:'Cut-outs and recessed shapes placed on a face.',outline:'Whole outlines such as a heart or a cross.',colors:'Every granite color, with how tight its pattern is drawn.'};
function adminPage(page){
  const all=ADMENU.flatMap(g=>g[1]); if(!all.some(x=>x[0]===LIVE.ADMSEC)) LIVE.ADMSEC=all[0][0];
  const cur=all.find(x=>x[0]===LIVE.ADMSEC), nav=h('nav',{class:'adnav','aria-label':'Admin areas'},ADMENU.map(([grp,items])=>[h('h3',{text:grp}),items.map(([id,label])=>h('button',{type:'button',class:id===LIVE.ADMSEC?'on':'','aria-current':id===LIVE.ADMSEC?'page':null,onclick:()=>{LIVE.ADMSEC=id;LIB.msg='';LIB.q='';refresh(true);window.scrollTo(0,0);}},label))]));
  const body=h('div',{class:'adbody'}), pb=h('div',{class:'pagebody'});
  ap(page,h('div',{class:'admin'},nav,body));
  if(LIVE.ADMSEC.startsWith('lib:')){
    const cat=LIVE.ADMSEC.slice(4);
    ap(body,h('div',{class:'pagehead'},h('h1',{text:cur[1]}),h('p',{text:ADNOTE[cat]+(cat==='colors'?'':' Upload a DXF or SVG here, or draw a new one. Saved shapes go straight into the shared Shape Builder folder.')})),pb);
    if(cat==='colors') colorLibrary(pb,true); else {LIB.cat=cat;shapeLibrary(pb,true);}
  } else {
    const title=LIVE.ADMSEC.slice(4), make=ADSEC[LIVE.ADMSEC];
    pb.classList.add('panelish'); if(make) pb.classList.add('narrow');
    ap(body,h('div',{class:'pagehead'},h('h1',{text:title})),pb); if(make) pb.append(make());
  }
}
return {adminPage};
};
})();
