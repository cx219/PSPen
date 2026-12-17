using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

namespace PSPen {
    // Commands only interpolate validated numbers, hex colors and serialized arrays.
    sealed class Photoshop : IDisposable {
        const string Bridge=@"var d=app.documents.length?app.activeDocument:null,s=stringIDToTypeID;
function prop(k,kind){var r=new ActionReference();r.putProperty(s('property'),s(k));r.putEnumerated(s(kind||'document'),s('ordinal'),s('targetEnum'));return executeActionGet(r)}
function diameter(px){var a=new ActionDescriptor(),r=new ActionReference(),b=prop('tool','application').getObjectValue(s('currentToolOptions')).getObjectValue(s('brush'));r.putEnumerated(s(""brush""),s(""ordinal""),s(""targetEnum""));a.putReference(s(""null""),r);b.putUnitDouble(s(""diameter""),s(""pixelsUnit""),px);a.putObject(s(""to""),s(""brush""),b);executeAction(s(""set""),a,DialogModes.NO)}
function stroke(points,taper) {
var old=app.preferences.rulerUnits, path;
try{
app.preferences.rulerUnits=Units.PIXELS;
var sub=new SubPathInfo(),nodes=[],scale=72/d.resolution;
for(var i=0;i<points.length;i++){
var a=new PathPointInfo(),p=[points[i][0]*scale,points[i][1]*scale];a.kind=PointKind.CORNERPOINT;a.anchor=p;a.leftDirection=p;a.rightDirection=p;nodes.push(a)}
sub.closed=false;sub.operation=ShapeOperation.SHAPEADD;sub.entireSubPath=nodes;
path=d.pathItems.add('PSPen-'+(+new Date()),[sub]);path.strokePath(ToolType.BRUSH,taper);
}finally{try{if(path)path.remove()}finally{app.preferences.rulerUnits=old}}
}
function size(){return prop('tool','application').getObjectValue(s('currentToolOptions')).getObjectValue(s('brush')).getUnitDoubleValue(s('diameter'))}
function view(){
 var b=prop('viewInfo').getObjectValue(s('viewInfo')).getObjectValue(s('activeView')).getObjectValue(s('globalBounds'));
 var t=prop('viewTransform').getList(s('viewTransform'));
 var r=[];for(var i=0;i<6;i++)r.push(t.getDouble(i));
 return [b.getInteger(s('left')),b.getInteger(s('top')),b.getInteger(s('right')),b.getInteger(s('bottom'))].concat(r);
}
function check(doc,layer){
 if(d.id!=doc || (layer && d.activeLayer.id!=layer))throw Error('PSPen target changed');
 if(app.currentTool!='paintbrushTool')throw Error('Select the Brush tool');
 if(d.mode!=DocumentMode.RGB||d.quickMaskMode||d.activeChannels.length!=3)throw Error('Use RGB composite, no mask');
 var selected=false;try{var z=d.selection.bounds;selected=true}catch(e){}
 if(selected)throw Error('Deselect the active selection first');
 if(d.pathItems.length)throw Error('Use a document with no existing paths');
 if(d.activeLayer.parent.typename!='Document')throw Error('Select a top level layer');
 for(var i=0;i<d.activeChannels.length;i++)if(d.activeChannels[i].kind!=ChannelType.COMPONENT)throw Error('Use RGB composite');
}
function status(){
 var a=[d.id,d.activeLayer.id,Math.round(d.width.as('px')),Math.round(d.height.as('px')),size(),app.foregroundColor.rgb.hexValue];
 return a.concat(view()).join('|')
}
function bounds(){
 var b=d.activeLayer.bounds,a=[];for(var j=0;j<4;j++)a.push(b[j].as('px'));return a.join('|')
}
function make(name){var l=d.artLayers.add();l.name=name;return l.id}
function paint(parts,original) {
 var current=original;
 try{
  for(var j=0;j<parts.length;j++){
   if(parts[j][0]!=current){current=parts[j][0];diameter(current)}
   stroke(parts[j][1],false);
  }
 }finally{if(current!=original)diameter(original)}
}
function nativePass(batch,title,original){
 var prev=null;
 for(var i=0;i<batch.length;i++){
   var top=make(title);
   paint(batch[i],original);
   var box=d.activeLayer.bounds;
   if(box[2].as('px')<=box[0].as('px') || box[3].as('px')<=box[1].as('px'))throw Error('Empty stroke '+(i+1));
   if(prev){
     var ok=false;
     for(var j=0;j+1<d.layers.length;j++)if(d.layers[j].id==top&&d.layers[j+1].id==prev){ok=true;break}
     if(!ok)throw Error('Unexpected layer order');
     d.activeLayer.merge();
   }
   prev=d.activeLayer.id;
 }
 d.activeLayer.name=title;
}
";
        object app;
        public Photoshop(bool launch=false) {
            var processes=Process.GetProcessesByName("Photoshop");
            try { OS.Check(processes.Length==1 || (launch && processes.Length==0),"需要一个 Photoshop 实例，未启动时可运行 launch"); }
            finally { foreach(var p in processes) p.Dispose(); }
            try { app=Marshal.GetActiveObject("Photoshop.Application"); }
            catch(COMException) { app=Activator.CreateInstance(Type.GetTypeFromProgID("Photoshop.Application",true)); }
        }
        public string Js(string code) {
            return Convert.ToString(((dynamic)app).DoJavaScript("(function(){"+Bridge+"\n"+code+"})()"));
        }
        public void Dispose() { if(app!=null && Marshal.IsComObject(app))Marshal.ReleaseComObject(app); }
        public static string Json(object o) { return new JavaScriptSerializer{MaxJsonLength=16000000}.Serialize(o); }
        static double Number(string n){return Double.Parse(n,CultureInfo.InvariantCulture);}
        static int Round(double d){return (int)Math.Floor(d+0.5);}
        internal static Rectangle Canvas(string[] meta) {
            OS.Check(Number(meta[10])==1 && Number(meta[13])==1 && Number(meta[11])==0 && Number(meta[12])==0,
                     "鼠标模式需要 100% 缩放且画布无旋转");
            Rectangle view=Rectangle.FromLTRB(int.Parse(meta[6]),int.Parse(meta[7]),int.Parse(meta[8]),int.Parse(meta[9]));
            Rectangle screen=new Rectangle(view.X-Round(Number(meta[14])),view.Y-Round(Number(meta[15])),int.Parse(meta[2]),int.Parse(meta[3]));
            OS.Check(view.Contains(screen),"画布未完整显示");
            return screen;
        }
        static string Guard(int doc,int layer){return "check("+doc+","+layer+");";}
        static List<Point> Clean(Move move) {
            var pts=new List<Point>();
            foreach(Sample pt in move.Samples){
                if(pts.Count>0 && pts[pts.Count-1]==pt.At) continue;
                if(pts.Count>=2){
                    Point a=pts[pts.Count-2],b=pts[pts.Count-1],e=pt.At;
                    if((b.X-a.X)*(e.Y-b.Y)==(b.Y-a.Y)*(e.X-b.X) && (b.X-a.X)*(e.X-b.X)+(b.Y-a.Y)*(e.Y-b.Y)>0)pts.RemoveAt(pts.Count-1);
                }
                pts.Add(pt.At);
            }
            return pts;
        }
        static void Part(List<object> parts,double px,List<Point> line) {
            var points=new List<double[]>();
            foreach(Point p in line) points.Add(new double[]{p.X,p.Y});
            if(points.Count==1) points.Add(new double[]{line[0].X+0.5,line[0].Y});
            OS.Check(points.Count<=900,"单段采样点超过 900，请拆笔或提高速度");
            parts.Add(new object[]{px,points});
        }
        internal static string Parts(Move move,double px,bool taper) {
            var parts=new List<object>();
            if(!taper) Part(parts,px,Clean(move));
            else {
                // Group adjacent samples into diameter bands, sharing the joint.
                var line=new List<Point>();
                int last=-1;
                foreach(var pt in move.Samples){
                    int width=Math.Max(1,Round(px*pt.Pressure/1024.0));
                    if(line.Count>0 && line[line.Count-1]==pt.At)continue;
                    if(last!=width && line.Count>=2) {
                        Part(parts,last,line);
                        line=new List<Point>{line[line.Count-1]};
                    }
                    line.Add(pt.At);last=width;
                }
                Part(parts,last,line);
            }
            OS.Check(parts.Count<=160,"单笔变径次数过多，请减小笔径或拆笔");
            return Json(parts);
        }
        internal static bool Fits(Move m,Rectangle r,double diameter,Rectangle page) {
            int l=int.MaxValue,t=l,b=int.MinValue,x=b;
            foreach(Sample s in m.Samples) {
                l=Math.Min(l,s.At.X);t=Math.Min(t,s.At.Y);
                x=Math.Max(x,s.At.X);b=Math.Max(b,s.At.Y);
            }
            int slack=(int)Math.Ceiling(diameter*0.75)+3;
            return r.Width>0 && r.Height>0 && page.Contains(r) &&
                r.Left>=l-slack && r.Right<=x+slack+1 && r.Top>=t-slack && r.Bottom<=b+slack+1 &&
                r.Left<=l+2 && r.Right>=x-1 && r.Top<=t+2 && r.Bottom>=b-1;
        }
        static Rectangle ParseBounds(string b) {
            string[] a=b.Split('|');
            return Rectangle.FromLTRB(Round(Number(a[0])),Round(Number(a[1])),Round(Number(a[2])),Round(Number(a[3])));
        }
        public void Draw(Plan plan,int doc,int initial,string mode,Func<bool> cancel) {
            bool live=mode=="hybrid" || mode=="mouse";
            OS.Check(mode=="brush" || mode=="taper" || live,"mode: brush, taper, mouse, hybrid");
            OS.Check(doc>0 && initial>0,"必须指定文档和参考层 ID");
            var state=Js(Guard(doc,initial)+"return status()").Split('|');
            var page=new Rectangle(0,0,int.Parse(state[2]),int.Parse(state[3]));
            OS.Check(plan.Width==page.Width && plan.Height==page.Height,"轨迹宽高必须和文档像素一致");
            double px=Number(state[4]);
            OS.Check(px>=1 && px<=500,"请使用 1 至 500 px 圆笔");
            var moves=plan.Prepare(page,1);
            var parts=new List<string>();
            foreach(var m in moves)parts.Add(Parts(m,px,mode=="taper"));
            Rectangle screen=live?Canvas(state):Rectangle.Empty;
            if(live) {
                using(var ps=Process.GetProcessesByName("Photoshop")[0]) {
                    OS.SetForegroundWindow(ps.MainWindowHandle);
                    Thread.Sleep(450);
                    OS.Check(OS.GetForegroundWindow()==ps.MainWindowHandle,"PS 未获得焦点");
                }
                Target t=new Target(screen.Location);
                t.Region(new Point(screen.Right-1,screen.Bottom-1));
            }
            int current=initial,completed=0,repairs=0;
            string stamp=String.Join("|",state,2,state.Length-2);
            string name="PSPen "+DateTime.Now.ToString("HHmmss")+" "+mode;
            // Keep normal-size native jobs atomic in Photoshop history.
            string batch="["+string.Join(",",parts)+"]";
            if(!live && parts.Count<=100 && batch.Length<=1000000) {
                if(cancel() || OS.Pressed(27)) throw new OperationCanceledException();
                string action=Guard(doc,initial)+"var batch="+batch+",title='"+name+"',original=size(),fault='',prior=d.activeHistoryState;"+
                    "if(status().split('|').slice(2).join('|')!='"+stamp+"')throw Error('View or brush changed');"+
                    "function commit(){try{nativePass(batch,title,original)}catch(e){fault=e.message}}"+
                    "d.suspendHistory(title,'commit()');if(fault){d.activeHistoryState=prior;throw Error(fault)}return d.activeLayer.id;";
                current=int.Parse(Js(action));
                Console.WriteLine(Json(new{ok=true,document=doc,layer=current,mode,completed=parts.Count,repairs=0,singleUndo=true}));
                return;
            }
            try {
                for(int i=0;i<moves.Count;i++){
                    if(cancel()||OS.Pressed(27))throw new OperationCanceledException("已取消");
                    string guard=Guard(doc,current)+"if(status().split('|').slice(2).join('|')!='"+stamp+"')throw Error('View or brush changed');";
                    int previous=current;
                    current=int.Parse(Js(guard+"return make('"+name+" "+(i+1)+"');"));
                    string pin=Guard(doc,current);
                    bool native=!live;
                    if(live){
                        var m=moves[i];
                        var shifted=new Move{End=m.End,Rest=m.Rest};
                        foreach(var q in m.Samples) shifted.Samples.Add(new Sample(q.At.X+screen.X,q.At.Y+screen.Y,q.Pressure,q.Ms));
                        var target=new Target(screen.Location);
                        OS.Check(Js(pin+"return status().split('|').slice(2).join('|')")==stamp,"PS 视图发生变化");
                        Playback.Run(target,screen,new List<Move>{shifted},false,cancel,n=>{},false);
                        Thread.Sleep(90);
                        Rectangle r=ParseBounds(Js(pin+"return bounds()"));
                        if(!Fits(m,r,px,page)) {
                            OS.Check(mode=="hybrid","笔迹范围异常，已停止，请检查最后一层");
                            // Replace only the failed scratch layer owned by this job.
                            current=int.Parse(Js(pin+"var bad=d.activeLayer;var id=make('"+name+" repair');bad.remove();return id;"));
                            pin=Guard(doc,current);native=true;repairs++;
                        }
                    }
                    if(native) {
                        string code=pin+"var parts="+parts[i]+",original=size();d.suspendHistory('PSPen stroke','paint(parts,original)');return bounds();";
                        Rectangle r=ParseBounds(Js(code));
                        OS.Check(r.Width>0 && r.Height>0,"PS 未留下笔迹");
                    }
                    if(i>0){
                        current=int.Parse(Js(pin+"var a=d.layers,found=false;for(var j=0;j<a.length-1;j++){if(a[j].id=="+current+" && a[j+1].id=="+previous+")found=true}if(!found)throw Error('Layer order changed');d.activeLayer.merge();return d.activeLayer.id;"));
                    }
                    completed++;
                    if(i+1<moves.Count && live) {
                        for(int j=0;j<moves[i].Rest;j+=10){ if(cancel()||OS.Pressed(27))throw new OperationCanceledException();Thread.Sleep(Math.Min(10,moves[i].Rest-j));}
                    }
                }
                Js(Guard(doc,current)+"d.activeLayer.name='"+name+"';return bounds()");
                Console.WriteLine(Json(new{ok=true,document=doc,layer=current,mode,completed,repairs,singleUndo=false}));
            } catch {
                Console.Error.WriteLine(Json(new{ok=false,document=doc,layer=current,mode,completed,repairs}));throw;
            }
        }
    }
}
