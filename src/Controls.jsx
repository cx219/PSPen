// Embedded by build.ps1. Runs in the same IIFE as the drawing bridge.
var verb=argv[0], c=charIDToTypeID;
function ensure(test,why){ if(!test) throw Error(why) }
function count(min,max){
    ensure(argv.length>=min && argv.length<=(max||min),'Invalid argument count: '+verb);
}
function number(i,min,max,integer){
    var v=Number(argv[i]);
    ensure(/^-?(\d+\.?\d*|\.\d+)$/.test(argv[i]) && isFinite(v) && v>=min && v<=max &&
      (!integer || Math.floor(v)==v),'Bad argument '+i+' (expected '+min+'..'+max+')');
    return v;
}
function id(i){ return number(i,1,2147483647,true) }
function label(i){
    var t=argv[i];
    ensure(t && /\S/.test(t) && t.length<=200 && !/[\x00-\x1f]/.test(t),'Invalid name');
    return t;
}
function rgb(value){
    ensure(/^#?[0-9a-f]{6}$/i.test(value),'Expected RRGGBB');
    var color=new SolidColor();color.rgb.hexValue=value.replace('#','');return color;
}
function quote(str){
    return '"'+String(str).replace(/["\\\x00-\x1f\u2028\u2029]/g,function(b){
        return '\\u'+('0000'+b.charCodeAt(0).toString(16)).slice(-4);
    })+'"';
}
function encode(o){
    if(o===null||o===undefined)return 'null';
    if(typeof o=='string')return quote(o);
    if(typeof o=='boolean')return o?'true':'false';
    if(typeof o=='number')return isFinite(o)?String(o):'null';
    var a=[],i;
    if(o instanceof Array){for(i=0;i<o.length;i++)a.push(encode(o[i]));return '['+a.join(',')+']'}
    for(i in o)if(o.hasOwnProperty(i))a.push(quote(i)+':'+encode(o[i]));
    return '{'+a.join(',')+'}';
}
function dims(doc){return [Math.round(doc.width.as('px')),Math.round(doc.height.as('px'))]}
function summary(doc){
    var shape=dims(doc),path=null;
    try{path=doc.fullName.fsName}catch(e){}
    return {document:doc.id,name:doc.name,path:path,width:shape[0],height:shape[1],dpi:doc.resolution,
      saved:doc.saved,mode:String(doc.mode),depth:String(doc.bitsPerChannel),active:doc.id==app.activeDocument.id};
}
function box(l){
    var b=l.bounds;
    return [b[0].as('px'),b[1].as('px'),b[2].as('px'),b[3].as('px')];
}
function details(l){
    var group=l.typename=='LayerSet',b=null;
    try{b=box(l)}catch(e){}
    return {layer:l.id,name:l.name,parent:l.parent.typename=='Document'?null:l.parent.id,
       kind:group?'group':String(l.kind),visible:l.visible,opacity:l.opacity,blend:String(l.blendMode),
       locked:l.allLocked,background:!group&&l.isBackgroundLayer,bounds:b};
}
function find(parent,n,all){
    for(var i=0;i<parent.layers.length;i++){
        var l=parent.layers[i];
        if(all)all.push(details(l));
        if(l.id==n)return l;
        if(l.typename=='LayerSet'){var match=find(l,n,all);if(match)return match}
    }
    return null;
}
function layer(i){var l=find(d,id(i));ensure(l,'Layer ID not in this document');return l}
function pin(){
    ensure(d && d.id==id(1),'Wrong active document. Run list and explicitly activate the intended ID.');
}
function brushData(){
    var r={tool:app.currentTool,color:app.foregroundColor.rgb.hexValue};
    if(r.tool!='paintbrushTool')return r;
    var o=prop('tool','application').getObjectValue(s('currentToolOptions')),b=o.getObjectValue(s('brush'));
    function unit(key){try{return b.getUnitDoubleValue(s(key))}catch(e){return null}}
    r.diameter=unit('diameter');r.hardness=unit('hardness');r.spacing=unit('spacing');
    r.flow=o.getInteger(s('flow'));r.opacity=o.getInteger(s('opacity'));r.smoothing=o.getInteger(s('smooth'));
    return r;
}
function info(){
    ensure(d,'No document');
    var out=summary(d);out.layer=d.activeLayer.id;out.activeLayer=details(d.activeLayer);
    out.tool=app.currentTool;out.color=app.foregroundColor.rgb.hexValue;
    out.hasSelection=false;try{var sel=d.selection.bounds;out.hasSelection=!!sel}catch(e){}
    out.paths=d.pathItems.length;out.layerCount=d.layers.length;
    try{out.brush=brushData();out.diameter=out.brush.diameter}catch(e){}
    try{out.transform=view().slice(4).join(',')}catch(e){}
    return out;
}
function setBrush(){
    count(1,4);
    if(argv.length>1){
        ensure(app.currentTool=='paintbrushTool','Select tool brush first');
        var a=new ActionDescriptor(),r=new ActionReference(),b=prop('tool','application').getObjectValue(s('currentToolOptions')).getObjectValue(s('brush'));
        r.putEnumerated(s('brush'),s('ordinal'),s('targetEnum'));a.putReference(s('null'),r);
        b.putUnitDouble(s('diameter'),s('pixelsUnit'),number(1,1,5000));
        if(argv.length>2){ensure(b.hasKey(s('hardness')),'Current brush has no hardness');b.putUnitDouble(s('hardness'),s('percentUnit'),number(2,0,100))}
        if(argv.length>3)b.putUnitDouble(s('spacing'),s('percentUnit'),number(3,1,1000));
        a.putObject(s('to'),s('brush'),b);executeAction(s('set'),a,DialogModes.NO);
    }
    return brushData();
}
function fileAt(path){
    var f=new File(path);
    ensure(f.fsName.toLowerCase()==path.toLowerCase(),'Ambiguous path. Avoid URI escapes and aliases.');
    return f;
}
function render(){
    var sample=verb=='sample',preview=verb=='preview',save=verb=='save';
    if(sample)count(5);else if(save)count(3);else count(3,4);
    var f=fileAt(argv[sample?4:2]),shape=dims(d),opts,out={document:d.id,width:shape[0],height:shape[1]};
    ensure(!f.exists,'Output already exists');
    if(save){
        opts=new PhotoshopSaveOptions();opts.layers=true;opts.embedColorProfile=true;opts.maximizeCompatibility=true;
        d.saveAs(f,opts,false,Extension.LOWERCASE);
        return summary(d);
    }
    var jpg=/\.jpe?g$/i.test(f.name),limit=preview?(argv.length==4?number(3,16,8192,true):1024):0;
    ensure(preview||jpg||sample||argv.length==3,'Quality only applies to JPEG');
    if(jpg){
        opts=new JPEGSaveOptions();opts.quality=argv.length==4?number(3,0,12,true):10;opts.embedColorProfile=true;
    }else{opts=new PNGSaveOptions();opts.compression=6}
    if(sample){out.x=number(2,0,shape[0]-1,true);out.y=number(3,0,shape[1]-1,true)}
    var tmp;
    try{
        tmp=d.duplicate('PSPen preview '+(+new Date()),true);
        if(sample)tmp.crop([out.x,out.y,out.x+1,out.y+1]);
        if(tmp.mode!=DocumentMode.RGB)tmp.changeMode(ChangeMode.RGB);
        if(tmp.bitsPerChannel!=BitsPerChannelType.EIGHT)tmp.bitsPerChannel=BitsPerChannelType.EIGHT;
        if(limit && Math.max(shape[0],shape[1])>limit){
            var factor=limit/Math.max(shape[0],shape[1]);
            tmp.resizeImage(UnitValue(Math.max(1,Math.round(shape[0]*factor)),'px'),UnitValue(Math.max(1,Math.round(shape[1]*factor)),'px'),null,ResampleMethod.BICUBIC);
        }
        if(jpg)tmp.flatten();
        var sizeOut=dims(tmp);out.width=sizeOut[0];out.height=sizeOut[1];
        tmp.saveAs(f,opts,true,Extension.LOWERCASE);
    }finally{if(tmp)tmp.close(SaveOptions.DONOTSAVECHANGES);app.activeDocument=d}
    return out;
}
function timeline(){
    var r=new ActionReference();r.putEnumerated(s('historyState'),s('ordinal'),s('targetEnum'));
    var desc=executeActionGet(r),index=desc.getInteger(s('itemIndex'))-1;
    var h=d.historyStates,all=[];
    for(var i=0;i<h.length;i++)all.push(h[i].name);
    ensure(index>=0 && index<h.length && h[index].name==d.activeHistoryState.name,'Cannot locate history state');
    return {document:d.id,historyID:desc.getInteger(s('ID')),index:index,states:all};
}
function historyCommand(){
    count(2,verb=='history'?2:3);
    var old=timeline();
    if(verb=='history')return old;
    var delta=argv.length==3?number(2,1,10000,true):1;
    var next=old.index+(verb=='undo'?-delta:delta);
    ensure(next>=0 && next<old.states.length,'History limit');
    d.activeHistoryState=d.historyStates[next];
    var result=timeline();result.layer=d.activeLayer.id;return result;
}
function editLayer(){
    var l=layer(2),op=argv[3],other;
    if(op=='select'){count(4);d.activeLayer=l}
    else if(op=='rename'){count(5);l.name=label(4)}
    else if(op=='show'||op=='hide'){count(4);l.visible=op=='show'}
    else if(op=='opacity'){count(5);l.opacity=number(4,0,100)}
    else if(op=='blend'){
        count(5);var blends={normal:BlendMode.NORMAL,multiply:BlendMode.MULTIPLY,screen:BlendMode.SCREEN,overlay:BlendMode.OVERLAY,softlight:BlendMode.SOFTLIGHT,darken:BlendMode.DARKEN,lighten:BlendMode.LIGHTEN,difference:BlendMode.DIFFERENCE};
        ensure(blends.hasOwnProperty(argv[4]),'Unsupported blend');l.blendMode=blends[argv[4]];
    }
    else if(op=='translate'){count(6);l.translate(UnitValue(number(4,-300000,300000),'px'),UnitValue(number(5,-300000,300000),'px'))}
    else if(op=='duplicate'){count(5);var name=label(4);l=l.duplicate();l.name=name;d.activeLayer=l}
    else if(op=='delete'){
        count(5);ensure(argv[4]=='confirm' && !l.isBackgroundLayer,'Use delete confirm for a non-background layer');
        var removed=l.id;l.remove();return {document:d.id,removed:removed,layer:d.activeLayer.id};
    } else if(op=='move-before'||op=='move-after'||op=='into'){
        count(5);other=layer(4);ensure(l.id!=other.id && !l.isBackgroundLayer,'Invalid move');
        if(op=='into')ensure(other.typename=='LayerSet','Target must be a group');
        var place=op=='move-before'?ElementPlacement.PLACEBEFORE:ElementPlacement.PLACEAFTER;
        if(op=='into')place=ElementPlacement.INSIDE;
        l.move(other,place);
    } else if(op=='merge-down'){
        count(5);other=layer(4);
        var a=l.parent.layers,ok=false;
        for(var j=0;j<a.length-1;j++)if(a[j].id==l.id && a[j+1].id==other.id)ok=true;
        ensure(ok && l.typename=='ArtLayer' && other.typename=='ArtLayer' && l.visible && other.visible && !l.grouped && !other.grouped,'Expected two adjacent visible non-clipped pixel layers');
        ensure(l.kind==LayerKind.NORMAL && other.kind==LayerKind.NORMAL && !other.isBackgroundLayer,'Merge only normal non-background pixel layers');
        d.activeLayer=l;l=l.merge();
    }else throw Error('Unknown layer operation');
    var result=details(l);result.document=d.id;result.activeLayer=d.activeLayer.id;return result;
}
function pixels(){
    var original=layer(2),op=argv[3],f,x,y,z;
    ensure(original.typename=='ArtLayer' && original.kind==LayerKind.NORMAL,'Requires pixel layer');
    ensure(!d.quickMaskMode && d.mode==DocumentMode.RGB && d.activeChannels.length==3,'Use RGB composite');
    for(var j=0;j<d.activeChannels.length;j++)ensure(d.activeChannels[j].kind==ChannelType.COMPONENT,'No masks');
    var selection=false;try{var b=d.selection.bounds;selection=!!b}catch(e){}
    ensure(!selection,'Deselect first');
    if(verb=='fill'){
        count(4);var shade=rgb(argv[3]);
        ensure(!original.isBackgroundLayer && !original.allLocked && !original.pixelsLocked && !original.transparentPixelsLocked,'Choose unlocked pixel layer');
        d.activeLayer=original;
        d.suspendHistory('PSPen fill','try{d.selection.selectAll();d.selection.fill(shade,ColorBlendMode.NORMAL,100,false)}finally{d.selection.deselect()}');
        return info();
    }
    if(verb=='filter'){
        if(op=='blur'){count(5);x=number(4,0.1,250);f=function(l){l.applyGaussianBlur(x)}}
        else if(op=='median'){count(5);x=number(4,1,100,true);f=function(l){l.applyMedianNoise(x)}}
        else if(op=='sharpen'){count(4);f=function(l){l.applySharpen()}}
    }else{
        if(op=='brightness'){
            count(6);x=number(4,-100,100,true);y=number(5,-100,100,true);
            f=function(l){l.adjustBrightnessContrast(x,y)};
        }else if(op=='hsl'){
            count(7);x=number(4,-180,180,true);y=number(5,-100,100,true);z=number(6,-100,100,true);
            f=function(l){
                var a=new ActionDescriptor(),p=new ActionDescriptor(),list=new ActionList();
                p.putInteger(c('H   '),x);p.putInteger(c('Strt'),y);p.putInteger(c('Lght'),z);
                list.putObject(c('Hst2'),p);a.putList(c('Adjs'),list);executeAction(c('HStr'),a,DialogModes.NO);
            };
        }else if(op=='levels'){
            count(7);x=number(4,0,253,true);y=number(5,x+2,255,true);z=number(6,0.1,9.99);
            f=function(l){l.adjustLevels(x,y,z,0,255)};
        }else if(op=='invert'){count(4);f=function(l){l.invert()}}
        else if(op=='desaturate'){count(4);f=function(l){l.desaturate()}}
    }
    ensure(f,'Unknown filter/adjustment');
    var before=d.activeHistoryState,prior=d.activeLayer,failure='';
    function applyEffect(){
        try {
            var copy=original.duplicate();copy.name=original.name+' · '+op;copy.visible=true;
            d.activeLayer=copy;f(copy);
            // Photoshop may exclude visibility toggles from history. Hide a new
            // container, so undo restores the source without toggling its eye.
            if(!original.isBackgroundLayer){
                var group=original.parent.layerSets.add();
                group.name='PSPen original · '+original.name;
                group.move(original,ElementPlacement.PLACEBEFORE);
                original.move(group,ElementPlacement.INSIDE);
                group.visible=false;
                d.activeLayer=copy;
            }
        } catch(e) {failure=String(e.message||e)}
    }
    try{d.suspendHistory('PSPen '+op,'applyEffect()');if(failure)throw Error(failure)}
    catch(err){d.activeHistoryState=before;d.activeLayer=prior;throw err}
    var result=info();result.source=original.id;return result;
}
function runCommand(){
    var i,a=[],doc,l;
    if(verb=='launch'||verb=='list'){
        count(1);for(i=0;i<app.documents.length;i++)a.push(summary(app.documents[i]));
        return {version:app.version,active:d?d.id:null,documents:a};
    }
    if(verb=='info'){count(1);return info()}
    if(verb=='tool'){
        count(1,2);
        if(argv.length>1){
            var tool=argv[1]=='brush'?'paintbrushTool':argv[1];
            ensure(/^[a-zA-Z][a-zA-Z0-9]{1,63}$/.test(tool),'Invalid tool ID');
            app.currentTool=tool;
            ensure(app.currentTool==tool,'Tool unavailable');
        }
        return {tool:app.currentTool};
    }
    if(verb=='brush')return setBrush();
    if(verb=='color'){
        count(1,2);if(argv.length>1)app.foregroundColor=rgb(argv[1]);
        return {color:app.foregroundColor.rgb.hexValue};
    }
    if(verb=='new'){
        count(4,6);
        var bg=argv[4]||'white';
        ensure(bg=='white'||bg=='transparent','Use white or transparent');
        d=app.documents.add(UnitValue(number(1,8,32768,true),'px'),UnitValue(number(2,8,32768,true),'px'),
            argv.length==6?number(5,1,1200):72,label(3),NewDocumentMode.RGB,bg=='white'?DocumentFill.WHITE:DocumentFill.TRANSPARENT);
        return info();
    }
    if(verb=='open'){
        count(2);var input=fileAt(argv[1]);ensure(input.exists,'Input file missing');
        d=app.open(input);return info();
    }
    if(verb=='activate'){
        count(2);var key=id(1);
        for(i=0;i<app.documents.length;i++)if(app.documents[i].id==key){doc=app.documents[i];break}
        ensure(doc,'Document not found');app.activeDocument=doc;d=app.activeDocument;
        ensure(d.id==key,'Activation failed');return info();
    }
    pin();
    if(verb=='close'){
        count(2,3);ensure(argv.length==2||argv[2]=='discard','Unknown close option');
        ensure(d.saved||argv[2]=='discard','Unsaved document. Save first or explicitly discard.');
        var closed=d.id;d.close(SaveOptions.DONOTSAVECHANGES);
        return {closed:closed,active:app.documents.length?app.activeDocument.id:null};
    }
    if(verb=='duplicate'){count(3);d=d.duplicate(label(2),false);return info()}
    if(verb=='layers'){count(2);find(d,-1,a);return {document:d.id,active:d.activeLayer.id,layers:a}}
    if(verb=='layer-new'||verb=='group-new'){
        count(3);var title=label(2);
        function addLayer(){l=verb=='layer-new'?d.artLayers.add():d.layerSets.add();l.name=title;d.activeLayer=l}
        d.suspendHistory('PSPen '+verb,'addLayer()');return info();
    }
    if(verb=='layer')return editLayer();
    if(verb=='filter'||verb=='adjust'||verb=='fill')return pixels();
    if(verb=='history'||verb=='undo'||verb=='redo')return historyCommand();
    if(verb=='save'||verb=='preview'||verb=='sample'||verb=='export')return render();
    throw Error('Unknown command');
}
var savedUnits=app.preferences.rulerUnits,savedDialogs=app.displayDialogs;
try{
    app.displayDialogs=DialogModes.NO;app.preferences.rulerUnits=Units.PIXELS;
    var result=runCommand();result.ok=true;return encode(result);
}catch(problem){return encode({ok:false,error:String(problem.message||problem)+' (line '+problem.line+')'})}
finally{app.preferences.rulerUnits=savedUnits;app.displayDialogs=savedDialogs}
