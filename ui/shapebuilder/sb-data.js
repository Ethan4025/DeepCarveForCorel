/* DeepCarve Shape Builder: the data tables: shape types, item types, finishes, additions and the granite colors.
 * Moved out of sb-app.js on 2026-12-07 with no change to the code (tech debt F20). Each SB.<name> below is called by sb-app.js
 * where the code used to be, with the names it uses from the builder; it gives back the names the rest of the builder uses.
 * Loaded before sb-app.js (shapebuilder.html). */
(function(){
'use strict';
const SB=window.SB=window.SB||{};

SB.dataShapes=function(){
/* ---------- shape types: paths of points in a unit frame, so each one stretches ----------
   top:     x 0..1 shoulder to shoulder, y 0 at the shoulder, 1 at full rise (crown: it also slopes to the front and back;
            side: its second line, see Ridge Top below)
   side:    y 0 at the joint to 1 at the top of the side, x = outward in multiples of the amount
   corner:  from the side (0,1) to the top (1,0); x along the top (width), y down the side (depth)
   outline: a whole special shape, from the joint on the left to the joint on the right, in a 1 x 1 box
   profile: an end view, from the front bottom (0,0) over the top to the back bottom (1,0)          */
const N=(x,y,hi,ho,smooth)=>({x,y,hi:hi||null,ho:ho||null,smooth:!!smooth});
/* ---------- bench units (owner, 2026-12-10: the model builder, plan step 3). Models are data (sb-place.js modelLayout); these
   few lines only write the same settings and parts once for the four benches and once for each end of a bench. ---------- */
const BENCH_SEAT=[
  {id:'seatL',name:'Seat Length',def:48,min:24,max:96,step:0.25,unit:'in'},
  {id:'seatD',name:'Seat Depth',def:16,min:10,max:30,step:0.25,unit:'in',note:'Front to back.'},
  {id:'seatT',name:'Seat Thickness',def:4,min:2,max:8,step:0.25,unit:'in'},
  {id:'edge',name:'Seat Edge',def:'none',choices:[['none','No edge'],['bevel','Bevel 1"'],['round','Round-over 1"'],['pencil','Pencil round 1/2"'],['og','OG edge 2"']],note:'Along the front top edge of the seat.'}];
const BENCH_EDGE={'front~top':{type:{pick:'edge',of:{bevel:'edge:bevel',round:'edge:round',pencil:'edge:pencil',og:'edge:og'}},size:{pick:'edge',of:{bevel:'1',round:'1',pencil:'0.5',og:'2'}},finish:'polished'}};
/* SL: the seat is never shorter than its two legs side by side with 2" between them; li: the legs are set in from the ends
   by the setting, or less when they would meet */
const benchSeat=anchor=>({id:'seat',name:'Seat',item:'benchTop',role:'seat',dims:{length:'SL',width:'seatD',height:'seatT'},anchor,edges:BENCH_EDGE});
const benchFit=leg=>[{id:'SL',rule:{max:['seatL','2*'+leg+'+2']}},{id:'li',rule:{max:[0,{min:['inset','(SL-2*'+leg+'-2)/2']}]}}];
const BENCH_LEGS=[
  {id:'legH',name:'Leg Height',def:14,min:6,max:30,step:0.25,unit:'in',note:'The seat sits on the legs: its top is the leg height and the seat thickness off the ground.'},
  {id:'legW',name:'Leg Thickness',def:6,min:2,max:16,step:0.25,unit:'in',note:'Along the length of the bench.'},
  {id:'legD',name:'Leg Depth',def:14,min:4,max:30,step:0.25,unit:'in',note:'Front to back; never more than the seat depth.'},
  {id:'inset',name:'Legs Set In From the Ends',def:6,min:0,max:24,step:0.25,unit:'in'}];
const benchLeg=(id,name,side,to,extra)=>Object.assign({id,name,item:'benchLegs',role:'leg',dims:{length:'legW',width:'ld',height:'legH'},anchor:{to,face:'bottom',align:side,offset:{x:side==='left'?'li':'-li'}}},extra||{});
/* one end of the cremation bench: a hollow compartment for urns (a floor, a back wall, two end walls and a front wall, with
   a niche door in place of the front wall or of the outer end wall) or, when that end is not hollow, a solid pedestal leg
   of the same size. The door is set in the opening, as thick as the walls. s: 'l' or 'r'. */
function urnEnd(s){
  const L=s==='l', side=L?'left':'right', inner=L?'right':'left', nm=L?'Left':'Right', h='h'+s, on=v=>({mul:[h,v]});
  const floor=s+'floor', top=(align,x)=>Object.assign({to:floor,face:'top',align},x||{});
  return [
    {id:s+'leg',name:nm+' Pedestal Leg',item:'benchPed',role:'pedestal',when:{sub:[1,h]},dims:{length:'CL',width:'CD',height:'legH'},anchor:{to:'seat',face:'bottom',align:side,offset:{x:L?'li':'-li'}}},
    {id:floor,name:nm+' Compartment Floor',item:'base',role:'floor',when:h,dims:{length:'CL',width:'CD',height:'wall'},anchor:{to:'seat',face:'bottom',align:side,offset:{x:L?'li':'-li',y:'-urnH'}}},
    {id:s+'back',name:nm+' Compartment Back',item:'tablet',role:'wall',when:h,dims:{length:'CL',width:'wall',height:'urnH'},anchor:top('back')},
    {id:s+'front',name:nm+' Compartment Front',item:'tablet',role:'wall',when:on('de'),dims:{length:'CL',width:'wall',height:'urnH'},anchor:top('front')},
    {id:s+'door',name:nm+' Niche Door',item:'tablet',role:'door',when:on('df'),dims:{length:'CL',width:'wall',height:'urnH'},anchor:top('front')},
    {id:s+'inner',name:nm+' Compartment Inner End',item:'tablet',role:'wall',when:h,dims:{length:'wall',width:'urnD',height:'urnH'},anchor:top(inner)},
    {id:s+'outer',name:nm+' Compartment Outer End',item:'tablet',role:'wall',when:on('df'),dims:{length:'wall',width:'urnD',height:'urnH'},anchor:top(side)},
    {id:s+'edoor',name:nm+' End Niche Door',item:'tablet',role:'door',when:on('de'),dims:{length:'wall',width:'urnD',height:'urnH'},anchor:top(side)}];
}
const BENCHES=[
  /* a seat on two legs: the legs stand under the seat, set in from its ends */
  {id:'model:bench',kind:'model',name:'Bench, Seat on Two Legs',items:['bench'],primary:['seat.top'],
    params:BENCH_SEAT.concat(BENCH_LEGS),
    vars:[{id:'ld',rule:{min:['legD','seatD']}}].concat(benchFit('legW')),
    parts:[benchSeat({to:'ground',offset:{y:'legH'}}),benchLeg('legL','Left Leg','left','seat'),benchLeg('legR','Right Leg','right','seat')],
    counts:[]},
  /* a seat with a back: the back panel stands on the back of the seat, or behind the seat on its own two legs (then it runs
     from the bottom of the seat up, and its legs stand behind the seat's legs). The back's front is the face to engrave. */
  {id:'model:benchback',kind:'model',name:'Bench With a Back',items:['bench'],primary:['back.front'],
    params:BENCH_SEAT.concat(BENCH_LEGS,[
      {id:'backH',name:'Back Height',def:16,min:6,max:36,step:0.25,unit:'in',note:'Above the top of the seat.'},
      {id:'backT',name:'Back Thickness',def:4,min:2,max:8,step:0.25,unit:'in'},
      {id:'backOn',name:'Back Stands',def:'seat',choices:[['seat','On the back of the seat',0],['legs','Behind the seat, on its own legs',1]]}]),
    vars:[{id:'ld',rule:{min:['legD','seatD']}}].concat(benchFit('legW')),
    parts:[benchSeat({to:'ground',offset:{y:'legH'}}),benchLeg('legL','Left Leg','left','seat'),benchLeg('legR','Right Leg','right','seat'),
      {id:'back',name:'Back',item:'tablet',role:'back',dims:{length:'SL',width:'backT',height:'backH+backOn*seatT'},
        anchor:{to:'seat',face:{pick:'backOn',of:{seat:'top',legs:'back'}},align:{pick:'backOn',of:{seat:'back'},else:''}}},
      Object.assign(benchLeg('blegL','Left Back Leg','left','back',{when:{eq:['backOn','legs']}}),{dims:{length:'legW',width:'backT',height:'legH'}}),
      Object.assign(benchLeg('blegR','Right Back Leg','right','back',{when:{eq:['backOn','legs']}}),{dims:{length:'legW',width:'backT',height:'legH'}})],
    counts:[]},
  /* a cremation bench: the seat on two pedestal legs, one or both of them a hollow compartment for urns with a niche door on
     the front or on the end. The urn space is the room inside one compartment. */
  {id:'model:benchcrem',kind:'model',name:'Cremation Bench',items:['bench'],primary:['seat.top','ldoor.front','rdoor.front','ledoor.left','redoor.right'],
    params:BENCH_SEAT.map(p=>p.id==='seatD'?Object.assign({},p,{def:18}):p).concat([
      {id:'hollow',name:'Urn Compartments',def:'both',choices:[['both','Both legs'],['left','Left leg only'],['right','Right leg only']]},
      {id:'door',name:'Niche Door',def:'front',choices:[['front','On the front'],['end','On the end']]},
      {id:'urnW',name:'Urn Space Width',def:12,min:6,max:30,step:0.25,unit:'in',note:'Inside the compartment, along the bench.'},
      {id:'urnD',name:'Urn Space Depth',def:12,min:6,max:30,step:0.25,unit:'in',note:'Inside the compartment, front to back.'},
      {id:'urnH',name:'Urn Space Height',def:12,min:6,max:30,step:0.25,unit:'in'},
      {id:'wall',name:'Wall Thickness',def:2,min:1,max:4,step:0.25,unit:'in',note:'The floor, the walls and the niche doors.'},
      {id:'inset',name:'Legs Set In From the Ends',def:2,min:0,max:24,step:0.25,unit:'in'}]),
    vars:[{id:'CL',rule:'urnW+2*wall'},{id:'CD',rule:'urnD+2*wall'},{id:'legH',rule:'urnH+wall'},
      {id:'hl',rule:{sum:[{eq:['hollow','both']},{eq:['hollow','left']}]}},{id:'hr',rule:{sum:[{eq:['hollow','both']},{eq:['hollow','right']}]}},
      {id:'df',rule:{eq:['door','front']}},{id:'de',rule:{eq:['door','end']}}].concat(benchFit('CL')),
    parts:[benchSeat({to:'ground',offset:{y:'legH'}})].concat(urnEnd('l'),urnEnd('r')),
    counts:[{name:'urn compartments',one:'urn compartment',rule:'hl+hr'},{name:'niche doors',one:'niche door',role:'door'}]},
  /* a bench with end pedestals: the seat on top of two solid pedestals (flush with their outer ends), or set between them at
     its own height (then the bench is the seat and both pedestals long) */
  {id:'model:benchped',kind:'model',name:'Bench With End Pedestals',items:['bench'],primary:['seat.top'],
    params:BENCH_SEAT.concat([
      {id:'seatAt',name:'Seat',def:'top',choices:[['top','On top of the pedestals'],['between','Between the pedestals']]},
      {id:'pedW',name:'Pedestal Width',def:10,min:4,max:24,step:0.25,unit:'in',note:'Along the length of the bench.'},
      {id:'pedD',name:'Pedestal Depth',def:18,min:8,max:36,step:0.25,unit:'in',note:'Front to back.'},
      {id:'pedH',name:'Pedestal Height',def:14,min:4,max:48,step:0.25,unit:'in'},
      {id:'drop',name:'Seat Below the Pedestal Tops',def:0,min:0,max:36,step:0.25,unit:'in',show:{eq:['seatAt','between']},note:'0: the seat is flush with the tops of the pedestals. At most the pedestal height less the seat thickness: then the seat is on the ground.'}]),
    /* owner, 2026-12-10 (review): on top, the seat is never shorter than the two pedestals side by side with 2" between them
       (they are flush with its ends); between, sy is how far the seat's bottom is off the ground, never below it, so the
       pedestals always stand on the ground */
    vars:[{id:'SL',rule:{max:['seatL',{mul:[{eq:['seatAt','top']},'2*pedW+2']}]}},{id:'sy',rule:{max:[0,'pedH-drop-seatT']}}],
    parts:[
      {id:'pedL',name:'Left Pedestal',item:'benchPed',role:'pedestal',dims:{length:'pedW',width:'pedD',height:'pedH'},anchor:{to:'ground'}},
      benchSeat({to:'pedL',face:{pick:'seatAt',of:{top:'top',between:'right'}},align:{pick:'seatAt',of:{top:'left'},else:''},offset:{y:{pick:'seatAt',of:{between:'sy'},else:0}}}),
      {id:'pedR',name:'Right Pedestal',item:'benchPed',role:'pedestal',dims:{length:'pedW',width:'pedD',height:'pedH'},
        anchor:{to:'seat',face:{pick:'seatAt',of:{top:'bottom',between:'right'}},align:{pick:'seatAt',of:{top:'right'},else:''},offset:{y:{pick:'seatAt',of:{between:'-sy'},else:0}}}}],
    counts:[]}];
const BUILTIN=[
  {id:'top:flat',kind:'top',name:'Flat Top',group:'standard',nodes:[N(0,0),N(1,0)]},
  {id:'top:oval',kind:'top',name:'Oval Top',group:'standard',nodes:[N(0,0,null,[0.08,0.62]),N(0.5,1,[-0.3,0],[0.3,0],1),N(1,0,[-0.08,0.62],null)]},
  {id:'top:serp',kind:'top',name:'Serp Top',group:'standard',nodes:[N(0,0,null,[0.2,0]),N(0.5,1,[-0.22,0],[0.22,0],1),N(1,0,[-0.2,0],null)]},
  {id:'top:gable',kind:'top',name:'Rooftop (Gable)',group:'gable',nodes:[N(0,0),N(0.5,1),N(1,0)]},
  {id:'top:halfserp',kind:'top',name:'Half Serp',group:'gable',nodes:[N(0,0,null,[0.38,0]),N(1,1,[-0.38,0],null)]},
  {id:'top:french',kind:'top',name:'French Curve (3/4 Serp)',group:'A',nodes:[N(0,0,null,[0.3,0]),N(0.75,1,[-0.26,0],[0.12,0],1),N(1,0.45,[-0.1,0.3],null)]},
  {id:'top:gothic',kind:'top',name:'Gothic Top',group:'A',add:95,nodes:[N(0,0,null,[0.03,0.55]),N(0.5,1,[-0.2,-0.08],[0.2,-0.08]),N(1,0,[-0.03,0.55],null)]},
  /* crown: the points are the top seen from the front, and the top also falls away to the front and the back edge, so
     it is a roof with four slopes, not a shape pushed straight through (owner, 2026-12-10: ridge and apex tops).
     side: the second drawn line, the top seen from the end: x 0 at the front edge to 1 at the back edge, y 0 at the shoulder
     to 1 at full rise. The top is the lower of the two lines everywhere (owner, 2026-12-10: "wouldn't it need a front and
     side profile?"). A triangle front with a triangle side is an apex, a trapezoid front with a triangle side a ridge */
  {id:'top:ridge',kind:'top',name:'Ridge Top',group:'apex',crown:true,nodes:[N(0,0),N(0.2,1),N(0.8,1),N(1,0)],side:[N(0,0),N(0.5,1),N(1,0)]},
  {id:'top:apex',kind:'top',name:'Apex Top',group:'apex',crown:true,nodes:[N(0,0),N(0.5,1),N(1,0)],side:[N(0,0),N(0.5,1),N(1,0)]},
  /* owner, 2026-12-12 (Phase 4, the proof the editor can make a book top): an Open Book. The front line is two page tops
     with the spine gutter dipping between them (the top is the lower of the two lines, so the gutter runs front to back);
     the side line bevels from a high back down to a low front, so the open pages tilt toward the reader. */
  {id:'top:openbook',kind:'top',name:'Open Book',group:'apex',crown:true,nodes:[N(0,0.55),N(0.26,0.92,[-0.12,0],[0.12,0],1),N(0.5,0.42,[-0.14,0],[0.14,0],1),N(0.74,0.92,[-0.12,0],[0.12,0],1),N(1,0.55)],side:[N(0,0.4),N(0.7,1),N(1,0.95)]},
  /* owner, 2026-12-12 ("it's a top, it can go on bevels, tablets, bases... just more complex"): the Flat Book, the book
     sitting flat on a stone ledge (the black base photo). The front line is a flat margin, a steep page-block edge, the two
     page tops and the spine crease between them; the side line is a flat plateau (0 at the front and back edges), so the
     book is a level slab with a stone margin all the way round, not a top that slopes to the edges. The spine runs front to
     back. Its sibling Open Book above is the tented one (pages tilt toward the reader). */
  {id:'top:bookflat',kind:'top',name:'Flat Book',group:'apex',crown:true,nodes:[N(0,0),N(0.06,0),N(0.11,1),N(0.5,0.42,[-0.22,0],[0.22,0],1),N(0.89,1),N(0.94,0),N(1,0)],side:[N(0,0),N(0.06,1),N(0.94,1),N(1,0)]},
  /* owner, 2026-12-12 (the Kissner stone, and their note): a Mountain top is a crown, not a flat face — it points up the
     middle between the front and back (a ridge side profile), and the front line is a craggy range that rises and falls, so
     each peak is a 3D mountain whose front and back slopes carry the Rock Pitch finish and read as natural rock. Sharp
     corners (no smooth) keep it jagged. */
  {id:'top:mountain',kind:'top',name:'Mountain',group:'apex',crown:true,nodes:[N(0,0.3),N(0.12,0.8),N(0.23,0.52),N(0.37,1),N(0.52,0.62),N(0.66,0.9),N(0.8,0.5),N(0.9,0.74),N(1,0.34)],side:[N(0,0),N(0.5,1),N(1,0)]},
  {id:'side:straight',kind:'side',name:'Straight',nodes:[N(0,0),N(0,1)],noAmount:true},
  {id:'side:taperIn',kind:'side',name:'Tapered In',nodes:[N(0,0),N(-1,1)]},
  {id:'side:taperOut',kind:'side',name:'Tapered Out',nodes:[N(0,0),N(1,1)]},
  {id:'side:convex',kind:'side',name:'Convex',nodes:[N(0,0,null,[1.333,0.333]),N(0,1,[1.333,-0.333],null)]},
  {id:'side:concave',kind:'side',name:'Concave',nodes:[N(0,0,null,[-1.333,0.333]),N(0,1,[-1.333,-0.333],null)]},
  {id:'corner:sharp',kind:'corner',name:'Sharp',nodes:null},
  {id:'corner:check',kind:'corner',name:'Check',sizing:'wd',group:'check',nodes:[N(0,1),N(1,1),N(1,0)]},
  {id:'corner:round',kind:'corner',name:'Round',sizing:'radius',group:'round',geo:'fillet',nodes:[N(0,1,null,[0,-0.552]),N(1,0,[-0.552,0],null)]},
  {id:'corner:scotia',kind:'corner',name:'Scotia',sizing:'radius',group:'scotia',geo:'cove',nodes:[N(0,1,null,[0.552,0]),N(1,0,[0,0.552],null)]},
  {id:'corner:og',kind:'corner',name:'OG',sizing:'wd',group:'og',nodes:[N(0,1,null,[0.55,0]),N(1,0,[-0.55,0],null)]},
  {id:'corner:straight',kind:'corner',name:'Straight Cut',sizing:'wd',group:'straight',nodes:[N(0,1),N(1,0)]},
  {id:'outline:heart',kind:'outline',name:'Single Heart',group:'B',add:113,nodes:[N(0.3,0,null,[-0.12,0.18]),N(0,0.62,[0,-0.2],[0,0.25],1),N(0.26,1,[-0.16,0],[0.14,0],1),N(0.5,0.8,[-0.03,0.1],[0.03,0.1]),N(0.74,1,[-0.14,0],[0.16,0],1),N(1,0.62,[0,0.25],[0,-0.2],1),N(0.7,0,[0.12,0.18],null)]},
  {id:'outline:dheart',kind:'outline',name:'Double Heart',group:'B',add:190,nodes:[N(0.22,0,null,[-0.1,0.16]),N(0,0.6,[0,-0.2],[0,0.24],1),N(0.14,1,[-0.1,0],[0.08,0],1),N(0.27,0.84,[-0.02,0.08],[0.02,0.08]),N(0.4,1,[-0.08,0],[0.06,0],1),N(0.5,0.8,[-0.02,0.1],[0.02,0.1]),N(0.6,1,[-0.06,0],[0.08,0],1),N(0.73,0.84,[-0.02,0.08],[0.02,0.08]),N(0.86,1,[-0.08,0],[0.1,0],1),N(1,0.6,[0,0.24],[0,-0.2],1),N(0.78,0,[0.1,0.16],null)]},
  {id:'outline:circle',kind:'outline',name:'Circle or Oval',group:'A',add:95,nodes:[N(0.38,0,null,[-0.2,0]),N(0,0.5,[0,-0.2],[0,0.276],1),N(0.5,1,[-0.276,0],[0.276,0],1),N(1,0.5,[0,0.276],[0,-0.2],1),N(0.62,0,[0.2,0],null)]},
  {id:'outline:diamond',kind:'outline',name:'Diamond',group:'A',add:95,nodes:[N(0.44,0),N(0,0.5),N(0.5,1),N(1,0.5),N(0.56,0)]},
  {id:'outline:cross',kind:'outline',name:'Latin Cross',group:'B',add:216,nodes:[N(0.36,0),N(0.36,0.55),N(0,0.55),N(0,0.78),N(0.36,0.78),N(0.36,1),N(0.64,1),N(0.64,0.78),N(1,0.78),N(1,0.55),N(0.64,0.55),N(0.64,0)]},
  {id:'extra:cross',kind:'extra',name:'Cross Cut-Out',group:'x_cross',depth:'through',place:'inset',inset:2,def:{w:8,h:10},nodes:[N(0.34,0),N(0.66,0),N(0.66,0.52),N(1,0.52),N(1,0.84),N(0.66,0.84),N(0.66,1),N(0.34,1),N(0.34,0.84),N(0,0.84),N(0,0.52),N(0.34,0.52),N(0.34,0)]},
  {id:'extra:heart',kind:'extra',name:'Heart Cut-Out',group:'x_heart',depth:'through',place:'inset',inset:2,def:{w:9,h:9},nodes:[N(0.5,0,null,[-0.1,0.12]),N(0,0.66,[0,-0.2],[0,0.22],1),N(0.26,1,[-0.16,0],[0.14,0],1),N(0.5,0.8,[-0.03,0.1],[0.03,0.1]),N(0.74,1,[-0.14,0],[0.16,0],1),N(1,0.66,[0,0.22],[0,-0.2],1),N(0.5,0,[0.1,0.12],null)]},
  {id:'extra:square',kind:'extra',name:'Square Cut-Out',group:'x_square',depth:'through',place:'inset',inset:2,def:{w:8,h:8},nodes:[N(0,0),N(1,0),N(1,1),N(0,1),N(0,0)]},
  {id:'extra:circle',kind:'extra',name:'Circle Cut-Out',group:'x_circle',depth:'through',place:'inset',inset:2,def:{w:8,h:8},nodes:[N(0.5,0,null,[0.276,0]),N(1,0.5,[0,-0.276],[0,0.276],1),N(0.5,1,[0.276,0],[-0.276,0],1),N(0,0.5,[0,0.276],[0,-0.276],1),N(0.5,0,[-0.276,0],null)]},
  {id:'extra:panel',kind:'extra',name:'Recessed Panel',group:'x_recess',depth:'recess',recess:0.5,place:'inset',inset:1,def:{w:12,h:8},nodes:[N(0,0),N(1,0),N(1,1),N(0,1),N(0,0)]},
  {id:'edge:margin',kind:'edge',name:'Margin',group:'e_margin',def:{w:0.0625,h:2},nodes:[N(1,0),N(0.03,0),N(0,0.03),N(0,1)]},
  {id:'edge:bevel',kind:'edge',name:'Bevel or Chamfer',group:'e_bevel',def:{w:2,h:2},nodes:[N(1,0),N(0,1)]},
  /* a size that is a rule, not a number: {from: the piece's length | width | height, minus, label}. The Bevel Front (owner,
     2026-12-10) is set 2" in from the stock face on top and runs down the front to a 1.5" nosing at the bottom of the base. */
  {id:'edge:bevelfront',kind:'edge',name:'Bevel Front',group:'e_bevelfront',def:{w:2,h:{from:'height',minus:1.5,label:'Nosing'}},nodes:[N(1,0),N(0,1)]},
  {id:'edge:dimchamfer',kind:'edge',name:'Diminishing Chamfer',group:'e_dimchamfer',def:{w:2,h:2},nodes:[N(1,0),N(0,1)],taper:true},
  {id:'edge:wash',kind:'edge',name:'Drop Wash',group:'e_wash',def:{w:4,h:0.5},nodes:[N(1,0),N(0,1)]},
  {id:'edge:pencil',kind:'edge',name:'Pencil Round',group:'e_pencil',def:{w:0.5,h:0.5},nodes:[N(1,0,null,[-0.552,0]),N(0,1,[0,-0.552],null)]},
  {id:'edge:og',kind:'edge',name:'OG Edge',group:'e_og',def:{w:2,h:2},nodes:[N(1,0,null,[-0.5,0]),N(0,1,[0.5,0],null)]},
  /* An end section as data (owner, 2026-12-10: the profiles moved out of code). sect: one row per face, [face, x, y] is
     where that face starts; it runs to the next row's point and the last one closes on the first. x is in from the front,
     y is up. A coordinate is a number or a sum {W: the piece's width, H: its height, <a setting>: ...} with a factor each.
     params: the settings the user types (kept in the piece's prof), each held to its room (W or H) less 1". A face that
     comes out with no length is left out. faces: which face list (FD) the piece has. gen is only the name the shaped-top
     code knows a slant and a bevel by. */
  {id:'edge:cove',kind:'edge',name:'Cove',group:'e_cove',def:{w:1,h:1},nodes:[N(1,0,null,[0,0.552]),N(0,1,[0.552,0],null)]},
  {id:'edge:ogee',kind:'edge',name:'Ogee',group:'e_og',def:{w:2,h:2},nodes:[N(1,0,null,[-0.3,0]),N(0.5,0.5,[0.2,-0.22],[-0.2,0.22]),N(0,1,[0,-0.3],null)]},
  {id:'edge:round',kind:'edge',name:'Round-Over',group:'e_round',def:{w:1,h:1},nodes:[N(1,0,null,[-0.552,0]),N(0,1,[0,-0.552],null)]},
  /* A border (owner, 2026-12-10). A border type says what it does, in two parts that do not depend on each other:
     a repeat (left out with repeat:false): one repeat of a line that is run along the outline of the stone. x is along
       one repeat (0 to 1), y is how far in from the stone's line it is (0 on the line, 1 the full depth). def: w the size
       of each repeat, h the depth. jitter: 0 is even; more makes each repeat a different size and depth (always the same
       for the same stone).
     a band {w, finish}: a strip on the face, from the outline in to an interior contour w inches in (w is what the size
       the user types starts at), in its own finish. The panel inside it keeps the face's finish and is the part that is
       engraved. It goes on the front, or the front and the back; never along the bottom.
     Shell Rock (owner, 2026-12-10: "where the rock pitch comes onto the face of the granite by x amount, it would be an
     interior contour of the shape that would be rock pitch") is a band in rock pitch with no repeat: the outline stays as
     it is. Its points are not used.
     owner, 2026-12-10: "Shell rock also needs to be below the surface of the polish 1/4\" to 3/8\"". A band may say how far
       below the face it lies (depth, inches; none is level with the face): the band is cut down by that much, with a step
       down along the interior contour, and the panel stays at the face. Shell Rock: 3/8". The user types it as Below the
       Polish (the piece's border.below).
     a margin {w, d, profile, finish} (owner, 2026-12-10: a scalloped border is "a row of scallops with a bevelled margin"):
       an edge profile (an edge type, 'edge:bevel' a straight bevel) run along the line the repeat cuts, w inches in on
       the face and d down the cut line, in its own finish (polished unless the user picks another). The panel inside it is
       flat and is the part that is engraved. Only on a type with a repeat and no band; w and d are what the sizes the user
       types start at, and a margin typed as 0 is none. A designer's own scalloped type can carry another profile or size. */
  {id:'border:scallop',kind:'border',name:'Scalloped',group:'b_scallop',def:{w:4,h:0.75},margin:{w:1,d:0.5,profile:'edge:bevel',finish:'polished'},nodes:[N(0,1,null,[0.1,-0.75]),N(0.5,0,[-0.24,0],[0.24,0],1),N(1,1,[-0.1,-0.75],null)]},
  {id:'border:shell',kind:'border',name:'Shell Rock',group:'b_shell',repeat:false,band:{w:2,finish:'rock',depth:0.375},nodes:[N(0,1,null,[0.12,-0.6]),N(0.45,0,[-0.2,0.02],[0.2,0.02],1),N(1,1,[-0.14,-0.65],null)]},
  /* A model (owner, 2026-12-10: the model builder, plan step 3): settings the user types (params), values worked out from
     them (vars) and its parts, each a real stone part set against another (sb-place.js modelLayout has the rules).
     The Columbarium: single-sided, the niches open on the front only, one door set in front of each niche (two leaves for
     double doors). The walls, shelves and dividers leave each niche a real opening; the cap and the base are optional
     styles. Parts are priced like the pieces they are (item). */
  {id:'model:columbarium',kind:'model',name:'Columbarium',items:['columbarium'],primary:['door.front','doorR.front'],
    params:[
      {id:'nx',name:'Niches Across',def:4,min:1,max:12,step:1},
      {id:'ny',name:'Niches High',def:4,min:1,max:8,step:1},
      {id:'nw',name:'Niche Width',def:12,min:6,max:36,step:0.25,unit:'in'},
      {id:'nh',name:'Niche Height',def:12,min:6,max:36,step:0.25,unit:'in'},
      {id:'nd',name:'Niche Depth',def:15,min:6,max:36,step:0.25,unit:'in'},
      {id:'wall',name:'Wall Thickness',def:2,min:1,max:6,step:0.25,unit:'in'},
      {id:'doors',name:'Doors',def:'single',choices:[['single','Single door',1],['double','Double doors',2]]},
      {id:'reveal',name:'Door Reveal',def:1,min:0,max:4,step:0.125,unit:'in',note:'The wall face left showing between the doors. Never more than the wall thickness, so each door still covers its niche; double doors meet in the middle of their niche.'},
      {id:'dt',name:'Door Thickness',def:1.25,min:0.75,max:4,step:0.125,unit:'in'},
      {id:'cap',name:'Cap',def:'flat',choices:[['flat','Flat'],['bevel','Bevelled'],['serp','Serp top'],['gable','Rooftop (gable)']]},
      {id:'capH',name:'Cap Height',def:4,min:2,max:12,step:0.25,unit:'in',note:'At the ends, under any rise.'},
      {id:'capRise',name:'Cap Rise',def:3,min:0.5,max:12,step:0.25,unit:'in',show:{sum:[{eq:['cap','serp']},{eq:['cap','gable']}]}},
      {id:'over',name:'Cap Overhang',def:1,min:0,max:6,step:0.25,unit:'in'},
      {id:'base',name:'Base',def:'flat',choices:[['none','No base'],['flat','Flat base']]},
      {id:'baseH',name:'Base Height',def:6,min:2,max:16,step:0.25,unit:'in',show:{eq:['base','flat']}},
      {id:'proj',name:'Base Projection',def:2,min:0,max:8,step:0.25,unit:'in',show:{eq:['base','flat']},note:'How far the base comes out past the doors and the walls.'}],
    vars:[
      {id:'pj',rule:{mul:[{eq:['base','flat']},{p:'proj'}]}},
      {id:'bh',rule:{mul:[{eq:['base','flat']},{p:'baseH'}]}},
      {id:'IW',rule:'nx*nw+(nx-1)*wall'},
      {id:'IH',rule:'ny*nh+(ny+1)*wall'},
      {id:'L',rule:'IW+2*wall'},
      {id:'D',rule:'nd+wall'},
      /* owner, 2026-12-10 (review): the reveal is held to the wall thickness (rv), so a door always reaches past its niche's
         opening onto the walls and shelves round it. A niche's two leaves of double doors meet in its middle: the reveal is
         between niches only (a slot between the leaves would look into the niche). dw: one leaf's width */
      {id:'rv',rule:{min:['reveal','wall']}},
      {id:'dw',rule:'(nw+wall-rv)/doors'},
      {id:'dh',rule:'nh+wall-rv'},
      {id:'rise',rule:{pick:'cap',of:{serp:{p:'capRise'},gable:{p:'capRise'}},else:0}}],
    parts:[
      {id:'base',name:'Base',item:'base',role:'base',when:{eq:['base','flat']},dims:{length:'L+2*pj',width:'D+dt+2*pj',height:'bh'},anchor:{to:'ground'}},
      {id:'lwall',name:'Left Wall',item:'tablet',role:'wall',dims:{length:'wall',width:'D',height:'IH'},anchor:{to:'base',face:'top',align:'left back',offset:{x:'pj',z:'pj'}}},
      {id:'rwall',name:'Right Wall',item:'tablet',role:'wall',dims:{length:'wall',width:'D',height:'IH'},anchor:{to:'base',face:'top',align:'right back',offset:{x:'-pj',z:'pj'}}},
      {id:'back',name:'Back Wall',item:'tablet',role:'back',dims:{length:'IW',width:'wall',height:'IH'},anchor:{to:'lwall',face:'right',align:'back'}},
      {id:'shelf',name:'Shelf',item:'flush',role:'shelf',dims:{length:'IW',width:'nd',height:'wall'},repeat:{ny:'ny+1',gapY:'nh'},anchor:{to:'lwall',face:'right',align:'front'}},
      {id:'divider',name:'Divider',item:'tablet',role:'wall',dims:{length:'wall',width:'nd',height:'nh'},repeat:{nx:'nx-1',ny:'ny',gapX:'nw',gapY:'wall'},anchor:{to:'lwall',face:'right',align:'front',offset:{x:'nw',y:'wall'}}},
      {id:'door',name:'Door',item:'tablet',role:'door',dims:{length:'dw',width:'dt',height:'dh'},repeat:{nx:'nx',ny:'ny',gapX:'nw+wall-dw',gapY:'rv'},anchor:{to:'lwall',face:'front',align:'left bottom',offset:{x:'(wall+rv)/2',y:'(wall+rv)/2'}}},
      {id:'doorR',name:'Right Door Leaf',item:'tablet',role:'door',when:{eq:['doors','double']},dims:{length:'dw',width:'dt',height:'dh'},repeat:{nx:'nx',ny:'ny',gapX:'nw+wall-dw',gapY:'rv'},anchor:{to:'lwall',face:'front',align:'left bottom',offset:{x:'(wall+rv)/2+dw',y:'(wall+rv)/2'}}},
      {id:'cap',name:'Cap',item:'base',role:'cap',dims:{length:'L+2*over',width:'D+dt+2*over',height:'capH+rise'},anchor:{to:'lwall',face:'top',align:'left back',offset:{x:'-over',z:'-over'}},
        shape:{top:{pick:'cap',of:{serp:'top:serp',gable:'top:gable'}},rise:'rise'},
        edges:{'front~top':{type:'edge:bevel',size:'1',finish:'polished',when:{eq:['cap','bevel']}},'top~left':{type:'edge:bevel',size:'1',finish:'polished',when:{eq:['cap','bevel']}},'top~right':{type:'edge:bevel',size:'1',finish:'polished',when:{eq:['cap','bevel']}}}}],
    counts:[{name:'niches',one:'niche',rule:'nx*ny'},{name:'doors',one:'door',role:'door'}]},
  /* Bench units (owner, 2026-12-10: "seat on two legs, seat with a back, cremation bench (a niche/compartment for urns in
     the legs or seat), bench with end pedestals"). Each is a model like the Columbarium: every part a real stone part,
     priced like the piece it is (the seat as a bench top, legs as bench legs, pedestals as bench pedestals, a back and the
     walls of an urn compartment as tablets, its floor as a base). Sizes in inches; the defaults are a common cemetery
     bench: a 48" x 16" x 4" seat, its top 18" off the ground. A seat edge is put on the seat's front top edge. */
  ...BENCHES,
  {id:'profile:rect',kind:'profile',name:'Rectangle',gen:'rect',faces:'rect',sect:[['bottom',0,0],['back',{W:1},0],['top',{W:1},{H:1}],['front',0,{H:1}]]},
  {id:'profile:slant',kind:'profile',name:'Slant',gen:'slant',faces:'slant',frontFace:'face',frontTop:['topNosing','face'],
    params:[{id:'topNosing',name:'Top Nosing',room:'W'},{id:'frontNosing',name:'Front Nosing',room:'H'}],paramsTitle:'Nosings',
    paramsNote:'Set a nosing to 0 for a western or full-face slant. Nosings stay the same size when the slant stretches.',
    sect:[['bottom',0,0],['back',{W:1},0],['topNosing',{W:1},{H:1}],['face',{W:1,topNosing:-1},{H:1}],['frontNosing',0,{frontNosing:1}]]},
  {id:'profile:bevel',kind:'profile',name:'Bevel',gen:'bevel',faces:'bevel',frontFace:'top',
    params:[{id:'drop',name:'Drop',room:'H'}],paramsNote:'The drop from the back height to the front. It stays the same when the bevel stretches.',
    sect:[['bottom',0,0],['back',{W:1},0],['top',{W:1},{H:1}],['front',0,{H:1,drop:-1}]]}
];
BUILTIN.forEach(t=>t.builtIn=true);
const DEFAULTS={border:[N(0,1),N(0.5,0),N(1,1)],edge:[N(1,0),N(0,1)],extra:[N(0,0),N(1,0),N(1,1),N(0,1),N(0,0)],top:[N(0,0),N(0.5,0.6),N(1,0)],side:[N(0,0),N(0,1)],corner:[N(0,1),N(1,0)],outline:[N(0.2,0),N(0,0.6),N(0.5,1),N(1,0.6),N(0.8,0)],profile:[N(0,0),N(0,0.7),N(0.4,1),N(1,1),N(1,0)]};
const KIND_NAME={top:'Top Shapes',side:'Side Shapes',corner:'Corners',outline:'Shapes',profile:'End Profiles',edge:'Edges',extra:'Extras',border:'Borders',model:'Models'};
const KIND_ONE={top:'Top Shape',side:'Side Shape',corner:'Corner',outline:'Shape',profile:'End Profile',edge:'Edge',extra:'Extra',border:'Border',model:'Model'};
const CATS=[['top','Top Shapes'],['side','Side Shapes'],['corner','Corners'],['edge','Edges'],['extra','Extras'],['outline','Shapes'],['border','Borders'],['model','Models']];
const catOf=t=>t.kind==='profile'?'edge':t.kind;
const SET_DEFAULT={top:'Tops',side:'Ends',corner:'Corners',outline:'Shapes',profile:'Edges',edge:'Edges',extra:'Extras',border:'Borders',model:'Models'};
const setOf=t=>t.set||SET_DEFAULT[t.kind];
/* finishing types (members): how a shape is sized and priced */
const DEF_MEMBERS=[
  {id:'standard',name:'Standard Top (flat, serp, oval)',cat:'top',sizing:'stretch',pricing:'linft',byFinish:true},
  {id:'gable',name:'Gable, Roof, Half Serp',cat:'top',sizing:'stretch',pricing:'linft',byFinish:true},
  {id:'apex',name:'Apex and Ridge',cat:'top',sizing:'stretch',pricing:'linft',byFinish:true},
  {id:'A',name:'Formula A',cat:'top',sizing:'stretch',pricing:'linft',byFinish:true},
  {id:'B',name:'Formula B',cat:'top',sizing:'stretch',pricing:'linft',byFinish:true},
  {id:'C',name:'Formula C',cat:'top',sizing:'stretch',pricing:'linft',byFinish:true},
  {id:'check',name:'Check',cat:'corner',sizing:'sizes',sizes:['2x2','3x3','4x4','2x4','3x6'],pricing:'linft',byFinish:true},
  {id:'round',name:'Round',cat:'corner',sizing:'sizes',sizes:['1','2','3','4','6','8','10','12'],pricing:'linft',byFinish:true},
  {id:'scotia',name:'Scotia',cat:'corner',sizing:'sizes',sizes:['1','2','3','4'],pricing:'linft',byFinish:true},
  {id:'og',name:'OG',cat:'corner',sizing:'sizes',sizes:['2x2','3x3','4x4'],pricing:'linft',byFinish:true},
  {id:'straight',name:'Straight Cut',cat:'corner',sizing:'sizes',sizes:['2x2','3x3','4x4'],pricing:'linft',byFinish:true},
  {id:'std',name:'Priced as the Item Type',cat:'edge',sizing:'stretch',pricing:'each'},
  {id:'e_margin',name:'Margin',cat:'edge',sizing:'sizes',sizes:['1','1.5','2','2.5','3','4','5','6'],pricing:'linft',byFinish:true,min:24},
  {id:'e_bevel',name:'Bevel or Chamfer',cat:'edge',sizing:'sizes',sizes:['1','2','3'],pricing:'linft',byFinish:true,min:36},
  {id:'e_bevelfront',name:'Bevel Front',cat:'edge',sizing:'stretch',pricing:'linft',byFinish:true,min:36},
  {id:'e_dimchamfer',name:'Diminishing Chamfer',cat:'edge',sizing:'sizes',sizes:['1','2','3','4'],pricing:'linft',byFinish:true,min:36},
  {id:'e_wash',name:'Drop Wash',cat:'edge',sizing:'sizes',sizes:['4'],pricing:'linft',byFinish:true,min:24},
  {id:'e_pencil',name:'Pencil Round',cat:'edge',sizing:'sizes',sizes:['0.5'],pricing:'linft',byFinish:true,min:24},
  {id:'e_cove',name:'Cove',cat:'edge',sizing:'sizes',sizes:['0.5','1','1.5','2'],pricing:'linft',byFinish:true,min:24},
  {id:'e_round',name:'Round-Over',cat:'edge',sizing:'sizes',sizes:['1','1.5','2','3'],pricing:'linft',byFinish:true,min:24},
  {id:'e_og',name:'OG Edge',cat:'edge',sizing:'sizes',sizes:['2','3'],pricing:'linft',byFinish:true,min:24},
  {id:'b_scallop',name:'Scalloped Border',cat:'border',sizing:'stretch',pricing:'linft',byFinish:true,min:24},
  {id:'b_shell',name:'Shell Rock Border',cat:'border',sizing:'stretch',pricing:'linft',byFinish:true,min:24},
  {id:'x_cross',name:'Wire Saw Cross',cat:'extra',sizing:'stretch',pricing:'each'},
  {id:'x_heart',name:'Wire Saw Heart',cat:'extra',sizing:'stretch',pricing:'each'},
  {id:'x_square',name:'Wire Saw Square',cat:'extra',sizing:'stretch',pricing:'each'},
  {id:'x_circle',name:'Wire Saw Circle',cat:'extra',sizing:'stretch',pricing:'each'},
  {id:'x_recess',name:'Recessed Area',cat:'extra',sizing:'stretch',pricing:'linft',min:24}
];
const memberCat=k=>k==='outline'?'top':k==='profile'?'edge':k;
const GROUPS={top:[['standard','Standard (flat, serp, oval)'],['gable','Gable, roof, half serp'],['apex','Apex and ridge'],['A','Formula A'],['B','Formula B'],['C','Formula C'],['','Priced in DeepCarve']],
  outline:[['A','Formula A'],['B','Formula B'],['C','Formula C'],['','Priced in DeepCarve']],
  corner:[['check','Check'],['round','Round'],['scotia','Scotia'],['og','OG'],['straight','Straight'],['','Priced in DeepCarve']],
  profile:[['std','Priced as the item type'],['','Priced in DeepCarve']]};
return {N,BUILTIN,DEFAULTS,KIND_NAME,KIND_ONE,CATS,catOf,SET_DEFAULT,setOf,DEF_MEMBERS,memberCat};
};

SB.dataDefs=function(){
/* ---------- definitions: item types, finishes, additions, price book ---------- */
const BR=[4,6,8,10,12,14];
const FD={
  upright:[{id:'front',label:'Front',m:'sqft',a:'length',b:'height'},{id:'back',label:'Back',m:'sqft',a:'length',b:'height'},{id:'top',label:'Top',m:'linft',a:'length',x:'width',top:true},{id:'left',label:'Left End',m:'linft',a:'height',x:'width'},{id:'right',label:'Right End',m:'linft',a:'height',x:'width'},{id:'bottom',label:'Bottom',m:'linft',a:'length',x:'width'}],
  rect:[{id:'top',label:'Top',m:'sqft',a:'length',b:'width'},{id:'front',label:'Front',m:'linft',a:'length',x:'height'},{id:'back',label:'Back',m:'linft',a:'length',x:'height'},{id:'left',label:'Left End',m:'linft',a:'width',x:'height'},{id:'right',label:'Right End',m:'linft',a:'width',x:'height'},{id:'bottom',label:'Bottom',m:'sqft',a:'length',b:'width'}],
  slant:[{id:'face',label:'Slant Face',m:'sqft',a:'length',b:'height'},{id:'frontNosing',label:'Front Nosing',m:'linft',a:'length',x:6},{id:'topNosing',label:'Top Nosing',m:'linft',a:'length',x:6},{id:'back',label:'Back',m:'sqft',a:'length',b:'height'},{id:'left',label:'Left End',m:'each'},{id:'right',label:'Right End',m:'each'},{id:'bottom',label:'Bottom',m:'sqft',a:'length',b:'width'}],
  wings:[{id:'wingL',label:'Left Wing Face',m:'sqft',a:'length',b:'height',wing:true},{id:'wingR',label:'Right Wing Face',m:'sqft',a:'length',b:'height',wing:true}],
  bevel:[{id:'top',label:'Bevel Top',m:'sqft',a:'length',b:'width'},{id:'front',label:'Front',m:'linft',a:'length',x:'height'},{id:'back',label:'Back',m:'linft',a:'length',x:'height'},{id:'left',label:'Left End',m:'linft',a:'width',x:'height'},{id:'right',label:'Right End',m:'linft',a:'width',x:'height'},{id:'bottom',label:'Bottom',m:'sqft',a:'length',b:'width'}]
};
const STD_UP={front:'polished',back:'polished',top:'rock',left:'rock',right:'rock',bottom:'sawn'};
const STD_FLAT={top:'polished',front:'rock',back:'rock',left:'rock',right:'rock',bottom:'sawn'};
const DEF_ITEMS=[
  {id:'tablet',name:'Tablet',family:'upright',pattern:'sqft_lh',axis:'width',dims:[36,8,24],labels:['Length','Thickness','Height'],std:STD_UP},
  {id:'base',name:'Base',family:'profile',profile:'profile:rect',pattern:'sqft_lw',axis:'height',dims:[48,14,8],labels:['Length','Width','Height'],std:STD_FLAT},
  {id:'flush',name:'Flush',family:'profile',profile:'profile:rect',pattern:'sqft_lw',axis:'height',dims:[24,12,4],labels:['Length','Width','Thickness'],std:{top:'polished',front:'sawn',back:'sawn',left:'sawn',right:'sawn',bottom:'sawn'},fixedProfile:true},
  {id:'bevel',name:'Bevel',family:'profile',profile:'profile:bevel',pattern:'sqft_lw',axis:'height',dims:[24,12,8],labels:['Length','Width','Back Height'],std:STD_FLAT},
  {id:'slant',name:'Slant',family:'profile',profile:'profile:slant',pattern:'linear',axis:'size',dims:[30,10,16],labels:['Length','Width','Height'],std:{face:'polished',frontNosing:'rock',topNosing:'rock',back:'sawn',left:'rock',right:'rock',bottom:'sawn'}},
  {id:'benchTop',name:'Bench Top',family:'profile',profile:'profile:rect',pattern:'sqft_lw',axis:'height',dims:[48,14,4],labels:['Length','Width','Thickness'],std:STD_FLAT,priceFrom:'flush'},
  {id:'benchLegs',name:'Bench Legs',family:'upright',pattern:'sqft_lh',axis:'width',dims:[14,6,16],labels:['Length','Thickness','Height'],std:STD_UP,priceFrom:'tablet'},
  {id:'benchPed',name:'Bench Pedestal',family:'upright',pattern:'sqft_lh',axis:'width',dims:[24,8,16],labels:['Length','Thickness','Height'],std:STD_UP,priceFrom:'tablet'},
  {id:'ledger',name:'Ledger',family:'profile',profile:'profile:rect',pattern:'sqft_lw',axis:'height',dims:[72,36,4],labels:['Length','Width','Thickness'],std:STD_FLAT},
  {id:'vase',name:'Vase',family:'upright',pattern:'per_piece',axis:'piece',dims:[8,6,10],labels:['Length','Thickness','Height'],std:STD_UP,preset:{leftType:'side:taperOut',leftAmt:1,top:'top:flat'}},
  {id:'cross',name:'Cross',family:'upright',pattern:'sqft_lh',axis:'width',dims:[24,8,40],labels:['Length','Thickness','Height'],std:STD_UP,priceFrom:'tablet',preset:{outlineMode:'special',outline:'outline:cross'}},
  {id:'coping',name:'Coping',family:'profile',profile:'profile:rect',pattern:'linear',axis:'size',dims:[36,6,6],labels:['Length','Width','Height'],std:STD_FLAT},
  {id:'footstone',name:'Footstone',family:'profile',profile:'profile:rect',pattern:'per_piece',axis:'piece',dims:[8,4,6],labels:['Length','Width','Height'],std:STD_FLAT},
  {id:'pedestal',name:'Pedestal',family:'upright',pattern:'per_piece',axis:'piece',dims:[20,10,8],labels:['Length','Thickness','Height'],std:STD_UP},
  {id:'columbarium',name:'Columbarium',family:'assembly',model:'model:columbarium',pattern:'parts',dims:[58,20.25,72],labels:['Length','Depth','Height']},
  /* owner, 2026-12-10: a bench unit, built from one of the bench models (step 1, Model Settings, picks which) */
  {id:'bench',name:'Bench',family:'assembly',model:'model:bench',pattern:'parts',dims:[48,16,18],labels:['Length','Depth','Height']},
  {id:'custom',name:'Custom',family:'profile',profile:'profile:rect',pattern:'sqft_lh',axis:'manual',dims:[24,8,24],labels:['Length','Width','Height'],std:STD_FLAT}
];
const PATTERNS=[['sqft_lh','Square foot, length × height'],['sqft_lw','Square foot, length × width'],['linear','Linear foot'],['per_piece','Per piece']];
const DEF_FIN=[{id:'polished',name:'Polished',look:'polished'},{id:'steeled',name:'Steeled',look:'steeled'},{id:'sawn',name:'Sawn',look:'sawn'},{id:'rock',name:'Rock Pitch',look:'rock'},{id:'starburst',name:'Starburst',look:'starburst'}];
const DEF_ADDS=[
  {id:'flutes',name:'Flutes',pricing:'linft',variants:['0.5','0.75','1'],vlabel:'Width',min:24,hidden:true},
  {id:'cutout',name:'Wire Saw Cut-Out',pricing:'each',variants:['cross','heart','square','circle'],vlabel:'Shape',draw:'cutout',hidden:true},
  {id:'notch',name:'Notch',pricing:'each',variants:['center','end','deep'],vlabel:'Where',byFinish:true,draw:'notch',size:6,size2:3},
  {id:'nameChamfer',name:'Name Chamfer',pricing:'each',variants:['CH-1','CH-2'],vlabel:'Style',byFinish:true,draw:'chamfer',size:4,sizes:[4,5,6]},
  {id:'dropWash',name:'Drop Wash',pricing:'linft',byFinish:true,min:24,hidden:true},
  {id:'bevelFront',name:'Bevel Front or Chamfer',pricing:'linft',byFinish:true,min:36,hidden:true},
  {id:'facets',name:'Facets',pricing:'linft',byFinish:true,min:24},
  {id:'pencilRound',name:'Pencil Round',pricing:'linft',byFinish:true,min:24,hidden:true},
  {id:'recess',name:'Recessed Area on Face',pricing:'linft',min:24,draw:'area',size:12,size2:8},
  {id:'stipple',name:'Stipple or Thermal Finish',pricing:'sqft',min:3,draw:'area',size:12,size2:12},
  {id:'taperedEnds',name:'Tapered Ends',pricing:'each'},
  {id:'coreHole',name:'Core Hole',pricing:'each',draw:'hole',size:2,sizes:[1,2,3,4,5,6,7,8],depth:4,depthRate:12},
  {id:'dowel',name:'Dowel or Lug Hole',pricing:'each',draw:'hole',size:0.5,sizes:[0.5,1,1.5],depth:2},
  {id:'spotJoint',name:'Spot Joint',pricing:'each',variants:['corner','center'],vlabel:'Where',draw:'spot',size:6,size2:6},
  {id:'ceramic',name:'Ceramic Picture Recess',pricing:'each'},
  {id:'vaseCut',name:'Vase Cut',pricing:'each',hidden:true},
  {id:'wings',name:'Recessed Wings',pricing:'each',hidden:true}
];
const L3=(a,b,c)=>({6:a,8:a,10:b,12:b,14:c});
/* ---------- price book: DeepCarve is the only one. No rates are kept here; every rate comes from DeepCarve through the
   add-on (SBX.rateFor in sb-corel.js, docs\ShapeBuilder_Bridge.md 3.7). The empty tables keep the builder's quantity math unchanged. ---------- */
const DEF_BOOK={id:'deepcarve',name:'DeepCarve pricing',stone:{},finishLin:{},finishSq:{},tops:{},margins:{},corners:{},faceRates:{},additions:{},members:{}};

/* photographs of the stone, supplied by Gemstone Memorials (the website swatches); made to repeat without a seam */
/* photographs of the stone, supplied by Gemstone Memorials: shipped as files with the add-on (ui/shapebuilder/granites) */
const PHOTO={"african-red":"shapebuilder/granites/african-red.jpg","american-black":"shapebuilder/granites/american-black.jpg","aurora-red":"shapebuilder/granites/aurora-red.jpg","bahama-blue":"shapebuilder/granites/bahama-blue.jpg","barre-grey":"shapebuilder/granites/barre-grey.jpg","blue-pearl":"shapebuilder/granites/blue-pearl.jpg","canadian-mahogany":"shapebuilder/granites/canadian-mahogany.jpg","carnelian":"shapebuilder/granites/carnelian.jpg","cat-s-eye-brown":"shapebuilder/granites/cat-s-eye-brown.jpg","chapel-rose":"shapebuilder/granites/chapel-rose.jpg","coffee-brown":"shapebuilder/granites/coffee-brown.jpg","colonial-rose":"shapebuilder/granites/colonial-rose.jpg","coral-green":"shapebuilder/granites/coral-green.jpg","coral-pink":"shapebuilder/granites/coral-pink.jpg","dark-barre-grey":"shapebuilder/granites/dark-barre-grey.jpg","emerald-pearl":"shapebuilder/granites/emerald-pearl.jpg","flash-black":"shapebuilder/granites/flash-black.jpg","galaxy-black":"shapebuilder/granites/galaxy-black.jpg","georgia-grey":"shapebuilder/granites/georgia-grey.jpg","impala-black-south-african":"shapebuilder/granites/impala-black-south-african.jpg","import-grey-georgia":"shapebuilder/granites/import-grey-georgia.jpg","import-grey-vermont":"shapebuilder/granites/import-grey-vermont.jpg","india-red":"shapebuilder/granites/india-red.jpg","indian-mahogany":"shapebuilder/granites/indian-mahogany.jpg","jet-black":"shapebuilder/granites/jet-black.jpg","kershaw-pink":"shapebuilder/granites/kershaw-pink.jpg","mahogany":"shapebuilder/granites/mahogany.jpg","marina-blue":"shapebuilder/granites/marina-blue.jpg","missouri-red":"shapebuilder/granites/missouri-red.jpg","moonlight-grey":"shapebuilder/granites/moonlight-grey.jpg","north-american-pink":"shapebuilder/granites/north-american-pink.jpg","ocean-green":"shapebuilder/granites/ocean-green.jpg","paradiso":"shapebuilder/granites/paradiso.jpg","pink-pearl":"shapebuilder/granites/pink-pearl.jpg","red-multi-color":"shapebuilder/granites/red-multi-color.jpg","salisbury-pink":"shapebuilder/granites/salisbury-pink.jpg","silver-cloud-grey":"shapebuilder/granites/silver-cloud-grey.jpg","steel-gray":"shapebuilder/granites/steel-gray.jpg","sunset-red":"shapebuilder/granites/sunset-red.jpg","tan-brown":"shapebuilder/granites/tan-brown.jpg","tropical-green":"shapebuilder/granites/tropical-green.jpg","vega-blue":"shapebuilder/granites/vega-blue.jpg","woodland":"shapebuilder/granites/woodland.jpg","zimbabwe-black":"shapebuilder/granites/zimbabwe-black.jpg"};

/* ---------- granite colors: the 58 on gemstonememorials.com/granite ----------
   Name, group, family, origin and note are from that page. The swatch is drawn from the written note
   (base color, fleck colors, grain, pattern) and stands in until the sample photos are added.            */
const GR_LIST=[
/* domestic */
['African Red','D','Red','South African blocks, produced in the USA','Deep brick red with medium, even grain and scattered black flecks; very consistent lot to lot.',[122,38,34],[[25,20,20],[92,26,26],[160,70,60]],2],
['American Black','D','Black','USA','Dark charcoal black with fine, tight grain and faint lighter speckling; one of few domestic blacks.',[38,40,43],[[70,72,76],[20,20,22],[52,54,58]],1],
['Barre Grey','D','Grey','Vermont, USA','Light to medium gray with fine, even grain and uniform mica sparkle; frosted carvings read clearly.',[150,153,156],[[92,94,98],[202,204,206],[62,64,68]],1],
['Blue Pearl','D','Blue','Norwegian blocks, produced in the USA','Blue-gray with large iridescent feldspar crystals that flash blue in light; coarse grain, polished faces show best.',[58,70,92],[[120,150,200],[30,36,50],[160,185,225],[44,54,74]],3,'pearl'],
['Canadian Mahogany','D','Brown','Ontario, Canada','Rich brown with medium grain and black, gray and gold flecks; warmer and more even than Dakota Mahogany.',[98,60,48],[[30,24,22],[130,120,115],[160,120,70],[120,76,60]],2],
['Carnelian','D','Red','Milbank, South Dakota, USA','Brown and blue-gray base with medium grain and little variegation; the select, even grade of Dakota Mahogany.',[106,62,56],[[72,82,98],[35,28,28],[140,90,80]],2],
['Chapel Rose','D','Pink','Granite, Oklahoma, USA','Pink to soft red with large grain, dark splotches and abundant glittering quartz.',[178,110,104],[[60,45,45],[222,202,197],[150,80,75],[200,140,132]],3],
['Colonial Rose','D','Pink','USA','Rose and taupe with gray, black and white flecks and red garnet specks; medium grain, strongly variegated.',[168,128,124],[[120,110,108],[40,36,36],[235,228,224],[130,40,45,0.5]],2,'cloud'],
['Dark Barre Grey','D','Grey','Barre, Vermont, USA','Deep medium gray with fine, consistent grain; polishes to a mirror finish with strong contrast for lettering.',[108,112,117],[[62,65,70],[160,163,167],[42,44,48]],1],
['Flash Black','D','Black','Indian blocks, produced in the USA','Deep black with fine grain and tiny silver mica flecks that flash in sunlight.',[22,22,24],[[165,170,176,0.18],[40,40,44],[14,14,15]],1],
['Georgia Grey','D','Grey','Georgia, USA','Light gray, mostly white feldspar with even black speckling; fine grain, very consistent.',[190,191,190],[[62,62,64],[226,226,225],[122,122,124]],1],
['Impala Black (South African)','D','Black','South African blocks, produced in the USA','Dark charcoal black with medium, even grain and fine gray speckling; very uniform.',[48,50,54],[[96,99,105],[25,25,28],[66,68,73]],2],
['Kershaw Pink','D','Pink','Kershaw, South Carolina, USA','Light pink to salmon with medium grain and gray and black speckling; soft, even tone.',[208,160,150],[[122,116,116],[52,46,46],[236,206,199]],2],
['Mahogany','D','Brown','USA','Brown and blue-gray base with medium grain and occasional larger black or brown spots; moderate variegation.',[100,64,56],[[72,80,96],[30,24,24],[70,40,34],[128,84,72]],2,'cloud'],
['Missouri Red','D','Red','Missouri, USA','Red-brown to rust with medium-coarse grain and gray and black crystals; warm, even tone.',[142,62,46],[[110,105,105],[36,28,28],[176,90,66]],3],
['Moonlight Grey','D','Grey','Rockville, Minnesota, USA','Light gray with soft pink and beige tones and a large, bold grain; the classic Minnesota granite.',[184,176,172],[[206,180,170],[70,68,70],[226,221,213],[130,126,126]],3],
['North American Pink','D','Pink','USA','Pinkish rose with medium grain and gray and black flecks; polishes to a bright rose.',[196,132,130],[[116,108,110],[46,40,42],[226,180,176]],2],
['Pink Pearl','D','Pink','Danburg, Georgia, USA','Light pink with medium grain and gray, black and white flecks; even, soft tone.',[214,176,170],[[126,120,120],[52,46,46],[241,233,229]],2],
['Salisbury Pink','D','Pink','Salisbury, North Carolina, USA','Light rose pink with medium grain and gray and black speckling; very even.',[212,160,158],[[122,114,116],[56,50,50],[232,196,192]],2],
['Silver Cloud Grey','D','Grey','Lithonia, Georgia, USA','Light silver gray with fine grain and soft cloud-like mottling; even, understated tone.',[186,188,190],[[150,152,156],[216,217,219],[112,114,118]],1,'cloud'],
['Sunset Red','D','Red','Marble Falls, Texas, USA','Salmon to orange-red with coarse grain and gray, black and quartz crystals; warm, even tone.',[190,96,70],[[116,108,105],[40,32,30],[226,206,190],[210,124,92]],3],
['Zimbabwe Black','D','Black','Zimbabwe blocks, produced in the USA','Deep black with fine, even grain and a slight blue cast; very uniform, polishes to a mirror finish.',[18,20,26],[[32,36,46],[12,13,17]],1],
/* imported */
['Aurora Red','I','Red','India','Deep red swirled with black and gray in flowing, landscape-like bands; strongly variegated, no two alike.',[128,30,34],[[20,18,20],[120,115,118],[170,60,60]],2,'wave'],
['Bahama Blue','I','Multi','India','Deep blue-violet with swirling lighter and darker waves and burgundy garnet specks; medium grain.',[60,62,104],[[110,115,160],[30,30,60],[110,30,50]],2,'wave'],
["Cat's Eye Brown",'I','Brown','India','Dark brown base with large red-brown garnet grains and black spots; coarse, speckled texture.',[70,44,36],[[132,60,45],[20,16,16],[100,70,55]],3],
['Coffee Brown','I','Brown','India','Brown-black with fine grain and small reflective bronze flecks that give a soft shimmer; also sold as Coffee Pearl.',[44,34,30],[[160,116,72,0.22],[25,20,18],[70,52,44]],1],
['Coral Green','I','Green','India','Gray-green with fine to medium grain and darker green mottling; subdued, even tone.',[112,128,116],[[70,92,78],[150,160,150],[46,60,50]],2,'cloud'],
['Coral Pink','I','Pink','India','Soft coral pink with medium grain and gray and black speckling; light, warm tone.',[222,160,144],[[126,118,116],[56,48,46],[241,206,196]],2],
['Country Brown','I','Brown','India','Medium brown with fine, even grain and dark brown to black flecks; warm, uniform tone.',[120,86,64],[[60,40,30],[30,24,20],[150,115,90]],1],
['Emerald Pearl','I','Green','Larvik, Norway','Dark green-black with large feldspar crystals that flash green and silver; coarse grain, best polished.',[28,40,38],[[70,120,100],[150,170,165],[14,20,20],[40,62,56]],3,'pearl'],
['Forest Black','I','Black','India','Deep black with fine, even grain and faint gray flecking; a quieter alternative to Jet Black.',[22,23,24],[[62,64,66,0.35],[14,14,15]],1],
['Galaxy Black','I','Black','Chimakurthy, Andhra Pradesh, India','Jet black with fine grain and small gold and copper flecks scattered evenly.',[16,16,18],[[206,164,84,0.1],[184,112,62,0.08],[10,10,11]],1],
['Hassan Green','I','Green','Hassan, Karnataka, India','Dark green-black with fine grain and faint lighter green mottling; looks near black when polished.',[26,36,30],[[50,70,56],[16,22,18]],1,'cloud'],
['Himalayan Blue','I','Blue','Andhra Pradesh, India','Light blue-gray with flowing orange-rust streaks and swirls; medium grain, highly variegated.',[156,170,184],[[190,110,60],[110,125,145],[220,225,230]],2,'wave'],
['Imperial Pink','I','Pink','India','Salmon to rose pink with medium grain and gray and black speckling; even tone.',[214,140,130],[[122,112,112],[52,44,44],[234,178,168]],2],
['Imperial Vermont Gray','I','Grey','Imported','Light gray with fine, even grain and uniform black speckling; sold as a Barre Grey look-alike.',[172,174,176],[[62,64,68],[211,213,215],[110,112,116]],1],
['Import Grey (Georgia)','I','Grey','China / India','Light gray with fine, even grain and black speckling; a close match for Georgia Grey.',[186,187,186],[[66,66,68],[223,223,222],[124,124,126]],1],
['Import Grey (Vermont)','I','Grey','China / India','Light to medium gray with fine, even grain and mica sparkle; a close match for Barre Grey.',[154,157,160],[[94,96,100],[206,208,210],[64,66,70]],1],
['Indian Impala','I','Black','South India','Dark gray-black with medium grain and even gray speckling; slightly lighter than South African Impala.',[58,60,64],[[106,109,115],[30,30,33],[78,80,85]],2],
['Indian Mahogany','I','Brown','Karnataka, India','Brown with medium grain and black, gray and pink flecks; available in clear and variegated grades.',[104,62,52],[[30,24,24],[120,112,112],[170,120,115]],2],
['India Red','I','Red','India','Deep crimson red with medium grain and black and magenta speckling; very even color.',[150,24,36],[[24,16,18],[160,40,90],[110,18,26]],2],
['Jet Black','I','Black','India / China','Pure, deep black with very fine grain and almost no visible pattern; frosted work shows white against black.',[12,12,13],[[26,26,28,0.3],[8,8,9]],1],
['Kuppam Green','I','Green','Kuppam, Andhra Pradesh, India','Gray-green with medium grain and darker green mottling; cool, muted tone.',[104,122,116],[[62,84,76],[140,152,148],[40,54,50]],2,'cloud'],
['Lavender Pink','I','Pink','India','Pale pink with a lavender cast, medium grain and gray and black flecks; light, soft tone.',[214,186,198],[[130,124,132],[60,54,60],[237,223,231]],2],
['Marina Blue','I','Blue','India','Violet-tinged blue with undulating darker and lighter streaks and burgundy garnet specks; fine to medium grain.',[70,74,128],[[120,125,175],[36,36,72],[115,32,54]],1,'wave'],
['Ocean Green','I','Green','India','Medium green with fine to medium grain and darker green and black speckling; even tone.',[58,104,80],[[30,66,48],[18,24,20],[90,135,108]],2],
['Paradiso','I','Multi','Karnataka / Tamil Nadu, India','Gray-pink base with flowing purple, burgundy and black streaks; medium grain, highly variegated.',[150,128,136],[[96,60,110],[110,36,56],[30,26,30]],2,'wave'],
['Red Multi-Color','I','Multi','South India','Red with gray, black and white waves and streaks; medium grain, strongly variegated.',[150,44,40],[[125,120,120],[24,20,20],[230,225,222]],2,'wave'],
['Regal Britz','I','Multi','India','Dark charcoal to blue-black with medium grain and fine gray flecks; even tone.',[36,40,50],[[90,95,108],[20,22,28],[52,57,70]],2],
['Romantica','I','Multi','Karnataka, India','Red-pink with medium grain and black, gray and pink flecks; warm, even tone.',[190,96,100],[[36,30,32],[125,118,120],[226,160,160]],2],
['Shiva Gold','I','Gold','Tamil Nadu, India','Cream to gold with pink and gray veining and garnet specks; medium grain, variegated.',[224,196,140],[[210,160,150],[150,145,140],[120,36,44]],2,'wave'],
['Steel Gray','I','Grey','Karnataka, India','Medium steel gray with light and dark gray patches; fine to medium grain, even overall.',[106,110,116],[[150,154,160],[66,70,76],[124,128,134]],2,'cloud'],
['Tan Brown','I','Brown','Karimnagar, Telangana, India','Dark brown with black and bronze crystals and tan flecks; medium-coarse grain, consistent.',[72,46,36],[[18,16,16],[150,105,70],[186,150,115,0.4],[96,62,48]],3],
['Tropical Green','I','Green','India','Dark green with swirling lighter grain and gray flecks; medium grain, moderately variegated.',[36,70,54],[[80,125,100],[120,125,122],[18,36,28]],2,'wave'],
['Vega Blue','I','Blue','India','Blue-gray with darker blue mottling and scattered rust flecks; medium grain.',[110,128,150],[[66,84,112],[172,100,60,0.2],[150,165,182]],2,'cloud'],
['Viscount White','I','White','Andhra Pradesh, India','White to light gray with flowing gray and black veining; medium grain, strongly variegated.',[226,226,224],[[140,140,142],[40,40,44],[190,190,190]],2,'wave'],
['Woodland','I','Multi','India','Tan and brown in flowing, layered wood-grain bands; medium grain, highly variegated.',[176,140,100],[[110,76,50],[210,180,140],[80,56,40]],2,'wave'],
['Woodland Rainbow','I','Multi','India','Brown, gray and pink streaks in flowing bands; medium grain, highly variegated.',[150,116,100],[[120,118,120],[205,150,150],[90,62,48]],2,'wave']
];
const slug=s=>s.toLowerCase().replace(/[^a-z0-9]+/g,'-').replace(/^-|-$/g,'');
const GR={}; GR_LIST.forEach(r=>{const id=slug(r[0]);GR[id]={id,name:r[0],group:r[1]==='D'?'Domestic granite':'Imported granite',family:r[2],origin:r[3],note:r[4],base:r[5],flecks:r[6],grain:r[7],style:r[8]||'speck'};});
/* code, sample kit and whether the website has a sample photo, from the Granite Colors file */
const GR_META={"african-red":{"code":"AFR","kit":false,"sort":10,"photo":true},"american-black":{"code":"AB","kit":true,"sort":20,"photo":true},"aurora-red":{"code":"AUR","kit":true,"sort":30,"photo":true},"bahama-blue":{"code":"BB","kit":true,"sort":40,"photo":true},"barre-grey":{"code":"BG","kit":true,"sort":60,"photo":true},"blue-pearl":{"code":"BP","kit":true,"sort":70,"photo":true},"canadian-mahogany":{"code":"CM","kit":false,"sort":80,"photo":true},"carnelian":{"code":"CAR","kit":false,"sort":100,"photo":true},"cat-s-eye-brown":{"code":"CEB","kit":false,"sort":110,"photo":true},"chapel-rose":{"code":"CHR","kit":false,"sort":120,"photo":true},"coffee-brown":{"code":"CFB","kit":false,"sort":130,"photo":true},"colonial-rose":{"code":"COR","kit":true,"sort":150,"photo":true},"coral-green":{"code":"CRG","kit":false,"sort":160,"photo":true},"coral-pink":{"code":"CRP","kit":false,"sort":170,"photo":true},"country-brown":{"code":"CTB","kit":false,"sort":180,"photo":false},"dark-barre-grey":{"code":"DBG","kit":false,"sort":190,"photo":true},"emerald-pearl":{"code":"EP","kit":false,"sort":220,"photo":true},"flash-black":{"code":"FLB","kit":false,"sort":230,"photo":true},"forest-black":{"code":"FB","kit":false,"sort":240,"photo":false},"galaxy-black":{"code":"GB","kit":false,"sort":250,"photo":true},"georgia-grey":{"code":"GG","kit":true,"sort":260,"photo":true},"hassan-green":{"code":"HG","kit":false,"sort":270,"photo":false},"himalayan-blue":{"code":"HB","kit":false,"sort":280,"photo":false},"impala-black-south-african":{"code":"IBSA","kit":true,"sort":290,"photo":true},"imperial-pink":{"code":"IP","kit":false,"sort":300,"photo":false},"imperial-vermont-gray":{"code":"IVG","kit":false,"sort":310,"photo":false},"import-grey-georgia":{"code":"IGG","kit":false,"sort":320,"photo":true},"import-grey-vermont":{"code":"IGV","kit":false,"sort":330,"photo":true},"india-red":{"code":"IR","kit":true,"sort":340,"photo":true},"indian-impala":{"code":"II","kit":false,"sort":350,"photo":false},"indian-mahogany":{"code":"INMA","kit":false,"sort":360,"photo":true},"jet-black":{"code":"JB","kit":true,"sort":370,"photo":true},"kershaw-pink":{"code":"KP","kit":false,"sort":380,"photo":true},"kuppam-green":{"code":"KG","kit":false,"sort":390,"photo":false},"lavender-pink":{"code":"LP","kit":false,"sort":400,"photo":false},"mahogany":{"code":"MAH","kit":true,"sort":410,"photo":true},"marina-blue":{"code":"MB","kit":false,"sort":420,"photo":true},"missouri-red":{"code":"MR","kit":true,"sort":430,"photo":true},"moonlight-grey":{"code":"MG","kit":false,"sort":440,"photo":true},"north-american-pink":{"code":"NAP","kit":true,"sort":450,"photo":true},"ocean-green":{"code":"OG","kit":false,"sort":460,"photo":true},"paradiso":{"code":"PAR","kit":false,"sort":470,"photo":true},"pink-pearl":{"code":"PP","kit":false,"sort":480,"photo":true},"red-multi-color":{"code":"RMC","kit":false,"sort":490,"photo":true},"regal-britz":{"code":"RB","kit":false,"sort":500,"photo":false},"romantica":{"code":"ROM","kit":false,"sort":510,"photo":false},"salisbury-pink":{"code":"SP","kit":false,"sort":520,"photo":true},"shiva-gold":{"code":"SG","kit":false,"sort":530,"photo":false},"silver-cloud-grey":{"code":"SCG","kit":false,"sort":540,"photo":true},"steel-gray":{"code":"STG","kit":false,"sort":550,"photo":true},"sunset-red":{"code":"SR","kit":false,"sort":560,"photo":true},"tan-brown":{"code":"TB","kit":false,"sort":570,"photo":true},"tropical-green":{"code":"TG","kit":false,"sort":580,"photo":true},"vega-blue":{"code":"VB","kit":false,"sort":590,"photo":true},"viscount-white":{"code":"VW","kit":false,"sort":600,"photo":true},"woodland":{"code":"WL","kit":false,"sort":610,"photo":true},"woodland-rainbow":{"code":"WR","kit":false,"sort":620,"photo":false},"zimbabwe-black":{"code":"ZB","kit":false,"sort":630,"photo":true}};
Object.values(GR).forEach(g=>{const m=GR_META[g.id]||{};g.code=m.code||'';g.kit=!!m.kit;g.sitePhoto=!!m.photo;});
const GRANITE={}; Object.values(GR).forEach(g=>{GRANITE[g.id]=g.name;});
/* the shipped words of each color, kept so a shop change (Admin > Colors > Edit) can be put back, and so the granite
   library is matched by the shipped name (sb-corel.js loadGranites) */
const GR_TEXT=['name','code','family','origin','note'];
const GR_STD={}; Object.values(GR).forEach(g=>{GR_STD[g.id]={};GR_TEXT.forEach(k=>{GR_STD[g.id][k]=g[k];});});
return {BR,FD,STD_UP,STD_FLAT,DEF_ITEMS,PATTERNS,DEF_FIN,DEF_ADDS,DEF_BOOK,PHOTO,slug,GR,GRANITE,GR_TEXT,GR_STD};
};
})();
