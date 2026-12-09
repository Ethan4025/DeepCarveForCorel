/* DeepCarve Shape Builder: the engraving rules, one file per rule (2026-12-07; docs\ShapeBuilder_Bridge.md 3.2).
 *
 * Each rule is its own record in the "rules" collection (<folder>\Rules\<id>.json):
 *   { kind: "offFinish" | "exempt", shape, finish, order }   a finish rule or an exemption (Admin > Engraving Rules)
 *   { kind: "off", item, faces, order }                      an old item type rule (no longer edited, still read)
 * so a change to one rule writes only that rule, and two PCs changing different rules never clash. A save of a rule
 * another PC changed first is refused as for every other record (store.set "since").
 *
 * Older DeepCarve. A PC that still runs an older DeepCarve reads and writes only the old single file
 * (<folder>\Lists\engrave-rules.json, defs record cat "engrave", rid "rules"). So that it keeps seeing every rule, that
 * file is still written after every change here, as a copy of all the rules, marked with ruleFiles (a short code of
 * the rules in it). An older DeepCarve that saves the file writes its own rules without that mark (or with a mark that
 * no longer matches them): the change it made is then taken into the rule files. Rules it added are added; rules it
 * removed are removed, but only rules that were in the copy it read (kept in the rules collection as the base record,
 * engrave-base), so a rule another PC added in the meantime, or one deleted here, is not brought back or lost.
 * The first time (no rule files yet) every rule in the old file is taken in. Rules taken in get a file name made from
 * the rule itself, so two PCs taking in the same rules at once write the same files. The old file is never deleted.
 *
 * window.SBRules: the plain helpers, and create(api) for the page (sb-app.js), with
 *   api.rules()  the rules collection as listed (S.rules)      api.oldRec()  the old single file's record, or null
 *   api.set(coll, id, data, force)  store.set (force: no since check)    api.del(coll, id)    api.load(coll)
 *   api.inHost()  inside CorelDRAW                             api.changedElsewhere(err)  a save refused by "since"
 */
(function(root){
'use strict';
const KINDS=['offFinish','exempt','off'];
const BASE='engrave-base';
const OLD_ID='engrave_rules';
const arr=v=>Array.isArray(v)?v:[];
/* a rule as the page uses it, from a record, an old file entry or an Admin row */
function norm(kind,o){
  o=o||{};
  return kind==='off'?{kind,item:String(o.item||'*'),faces:arr(o.faces).map(String)}:{kind,shape:String(o.shape||'*'),finish:String(o.finish||'*')};
}
const key=r=>JSON.stringify(r.kind==='off'?[r.kind,r.item,r.faces]:[r.kind,r.shape,r.finish]);
/* the rules in an old-style file ({ off, offFinish, exempt }), in order */
function fromOld(o){const out=[];KINDS.forEach(k=>arr(o&&o[k]).forEach(x=>out.push(norm(k,x))));return out;}
/* the rule records of the collection (not the base record), in the order they were made */
function records(list){
  return arr(list).filter(r=>r&&KINDS.includes(r.kind)&&r.id).slice()
    .sort((a,b)=>(+a.order||0)-(+b.order||0)||String(a.id).localeCompare(String(b.id)));
}
const ruleOf=r=>norm(r.kind,r);
function hash(s){let h=5381;for(let i=0;i<s.length;i++)h=(Math.imul(h,33)^s.charCodeAt(i))>>>0;return h.toString(36);}
/* the mark the old file carries when it was written here: a short code of the rules in it, in any order */
const mark=list=>'r'+hash(list.map(key).sort().join('|'))+'-'+list.length;
const marked=o=>!!o&&typeof o.ruleFiles==='string'&&o.ruleFiles===mark(fromOld(o));
/* the file name of a rule taken in from the old file: made from the rule, the same on every PC */
const importId=r=>'rule-'+r.kind.toLowerCase()+'-'+hash(key(r));
/* { off, offFinish, exempt } as the page reads them; rec: the rule's record id (none while read from the old file) */
function view(list){
  const R={off:[],offFinish:[],exempt:[]};
  list.forEach(r=>{const x=r.kind==='off'?{item:r.item,faces:r.faces.slice()}:{shape:r.shape,finish:r.finish};if(r.rec)x.rec=r.rec;R[r.kind].push(x);});
  return R;
}
/* the old single file's record, written as a copy of the rules for an older DeepCarve */
function oldData(list){
  const strip=r=>{const o=Object.assign({},r);delete o.kind;return o;};
  const by=k=>list.filter(r=>r.kind===k).map(strip);
  return {cat:'engrave',rid:'rules',off:by('off'),offFinish:by('offFinish'),exempt:by('exempt'),ruleFiles:mark(list)};
}
/* what an older DeepCarve changed in the old file (theirs), against the copy it read (base; null: not known, the
   first time), applied to the rule records (ours): rules to add, record ids to delete */
function plan(theirs,base,ours){
  const tk=new Set(theirs.map(key)), bk=base?new Set(base.map(key)):null, ok=new Set(ours.map(r=>key(ruleOf(r))));
  const add=[], seen=new Set();
  theirs.forEach(r=>{const k=key(r);if(seen.has(k))return;seen.add(k);
    if(bk&&bk.has(k)) return;      // it was in the copy already: deleted here since, it stays deleted
    if(!ok.has(k)) add.push(r);});
  const del=bk?records(ours).filter(r=>{const k=key(ruleOf(r));return bk.has(k)&&!tk.has(k);}).map(r=>r.id):[];
  return {add,del};
}
const sameRules=(a,b)=>a.length===b.length&&a.map(key).sort().join('|')===b.map(key).sort().join('|');

function create(api){
  const oldRec=()=>api.oldRec();
  const ruleRecs=()=>records(api.rules());
  const baseRec=()=>arr(api.rules()).find(r=>r&&r.id===BASE&&r.kind==='base')||null;
  /* the rules in use: the old file's while it holds rules not yet taken in, else the rule files */
  function current(){
    const o=oldRec();
    if(o&&!marked(o)) return view(fromOld(o));
    return view(ruleRecs().map(r=>Object.assign(ruleOf(r),{rec:r.id})));
  }
  /* an older DeepCarve's change to the old file is taken into the rule files */
  async function takeIn(o){
    const b=baseRec(), p=plan(fromOld(o),b?arr(b.rules).filter(x=>x&&KINDS.includes(x.kind)).map(ruleOf):null,ruleRecs());
    const t0=Date.now();
    for(let i=0;i<p.add.length;i++){const r=p.add[i], id=importId(r);
      /* that file name now holds another rule (the rule taken in was changed here since): a new file, so it is not written over */
      const used=ruleRecs().some(x=>x.id===id&&key(ruleOf(x))!==key(r));
      await api.set('rules',used?null:id,Object.assign({},r,{order:t0+i}),!used);}
    for(const id of p.del) await api.del('rules',id);
  }
  /* the old single file is written again from the rule files (after taking in an older DeepCarve's change), then the base */
  async function mirror(){
    for(let n=0;;n++){
      const o=oldRec();
      if(o&&!marked(o)) await takeIn(o);
      const list=ruleRecs().map(ruleOf);
      try{await api.set('defs',OLD_ID,oldData(list));}
      catch(err){
        if(n<3&&api.changedElsewhere(err)){await api.load('defs');await api.load('rules');continue;}
        throw err;
      }
      await api.set('rules',BASE,{kind:'base',rules:list},true);
      return;
    }
  }
  /* after the folder is listed. full: the whole folder was listed (opening, Rehook), so an old file that differs from the
     rule files (a copy that was not written) is written again; a single collection listed again (another PC's save)
     only takes in an older DeepCarve's change, so the PCs do not write the copy back and forth */
  let running=null, again=false;
  function sync(full){
    if(!api.inHost()) return Promise.resolve();
    if(running){again=true;return running;}
    running=(async()=>{try{do{again=false;await syncOnce(full);}while(again);}finally{running=null;}})();
    return running;
  }
  async function syncOnce(full){
    const o=oldRec(), list=ruleRecs().map(ruleOf);
    if(o&&!marked(o)) return mirror();
    if(!o&&list.length) return mirror();
    if(full&&o&&!sameRules(fromOld(o),list)) return mirror();
  }
  /* the record of an Admin row; a row read from the old file before it was taken in is found after taking it in */
  async function recFor(kind,s){
    if(s.rec) return s.rec;
    await sync(false);
    const k=key(norm(kind,s)), r=ruleRecs().find(x=>key(ruleOf(x))===k);
    return r?r.id:null;
  }
  /* after a rule change here: the rule itself is saved, so a copy that cannot be written is not shown as an error
     (it is written again with the next change or the next opening) */
  async function mirrorQuiet(){try{await mirror();}catch(err){}}
  return {
    current, sync,
    /* a new rule (both its surface and its finish chosen) */
    async add(kind,s){await sync(false);await api.set('rules',null,Object.assign(norm(kind,s),{order:Date.now()}));await mirrorQuiet();},
    /* a rule changed: s the Admin row, patch the new values. The row keeps the change at once, so a second quick change
       on the same row (before the first is saved) keeps the first */
    async change(kind,s,patch){
      const before=norm(kind,s); Object.assign(s,patch);
      const id=s.rec||await recFor(kind,before), rec=id&&arr(api.rules()).find(x=>x.id===id);
      await api.set('rules',id||null,Object.assign(norm(kind,s),{order:rec&&+rec.order||Date.now()}));
      await mirrorQuiet();
    },
    async remove(kind,s){const id=await recFor(kind,s);if(id)await api.del('rules',id);await mirrorQuiet();}
  };
}
root.SBRules={KINDS,BASE,OLD_ID,norm,key,fromOld,records,mark,marked,importId,view,oldData,plan,sameRules,create};
})(typeof window!=='undefined'?window:globalThis);
