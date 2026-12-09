var S=[
{key:"proofs.info-bar",section:"proofs",label:"Add info bar to proofs",help:"Adds the frame.",kind:"flag",unit:"on/off",default:1,value:true,perPc:true},
{key:"proofs.info-sizes",section:"proofs",label:"Info bar: sizes",help:"Sizes.",kind:"flag",unit:"on/off",default:1,value:false,perPc:false},
{key:"proofs.info-chars",section:"proofs",label:"Info bar: letter count",help:"Counts.",kind:"flag",unit:"on/off",default:0,value:false,perPc:false},
{key:"proofs.approval-lines",section:"proofs",label:"Lines to sign",help:"How many lines to sign on.",default:2,min:0,max:5,value:2,perPc:false},
{key:"lettering.font-mix",section:"tolerances",label:"Most font families on one stone",help:"Warn when more.",unit:"fonts",default:3,min:1,max:10,value:3,perPc:false},
{key:"lettering.advisor",section:"tolerances",label:"Cut-type advisor in the checks",help:"Says when.",kind:"flag",unit:"on/off",default:1,value:true,perPc:false},
{key:"lettering.lot-font",section:"lettering",label:"Lot number font",help:"The font name.",kind:"choice",options:["Times New Roman","Arial"],defaultText:"Times New Roman",value:"Times New Roman",perPc:false},
{key:"lettering.lot-corner",section:"lettering",label:"Lot number corner",help:"The corner.",kind:"choice",options:["Bottom right","Bottom left"],defaultText:"Bottom right",value:"Bottom left",perPc:false},
{key:"lettering.count-rule",section:"lettering",label:"Marks that count",help:"Letters and digits always count.",kind:"choice",options:["No spaces, commas or periods","Letters and digits only","Everything but spaces"],defaultText:"No spaces, commas or periods",value:"No spaces, commas or periods",perPc:false},
{key:"fills.relief-depth",section:"granite",label:"Bas-relief depth",help:"Depth.",default:0.5,min:0,max:2,unit:"in",value:0.5,perPc:false},
{key:"macros.date-new-pages",section:"advanced",label:"Name page 1 of a new drawing with today's date",help:"Names.",kind:"flag",unit:"on/off",default:1,value:true,perPc:true},
{key:"paths.exports",section:"files",label:"Exports folder",help:"Where.",kind:"folder",value:"X:\gone",folderState:"missing",perPc:true,isDefault:false}
];
window.chrome={webview:{_l:[],addEventListener:function(t,f){this._l.push(f);},postMessage:function(m){m=JSON.parse(m);var self=this;var p={};
if(m.action==="ready")p={};else if(m.action==="toolSettings.list")p={settings:S,shop:{folder:"",state:"local",text:"Only on this PC"},engraving:{types:[],paints:[],finishes:[]}};else if(m.action==="granite.libraries")p={count:0,folders:[],switches:[{key:"fills.ask-empty",on:true}]};
setTimeout(function(){self._l.forEach(function(f){f({data:{id:m.id,payload:p}});});},0);}}};
