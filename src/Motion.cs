using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace PSPen {
    struct Knot {
        public double X,Y,P;
        public Knot(double x,double y,double p) { X=x; Y=y; P=p; }
        public double Distance(Knot b) {
            double dx=X-b.X, dy=Y-b.Y;
            return Math.Sqrt(dx*dx+dy*dy);
        }
        public static Knot Mix(Knot a,Knot b,double t) {
            return new Knot(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,a.P+(b.P-a.P)*t);
        }
    }
    struct Sample {
        public Point At;
        public int Pressure;
        public double Ms;
        public Sample(int x,int y,int p,double ms) { At=new Point(x,y); Pressure=p; Ms=ms; }
    }
    sealed class Stroke {
        public string Mode;
        public Knot[] Nodes;
        public double Speed, Peak, Drift;
        public int Rest, Hold;
        public bool ExplicitPressure;
    }
    sealed class Move {
        public readonly List<Sample> Samples=new List<Sample>();
        public int Rest;
        public double End;
    }
    sealed class Plan {
        public int Width, Height, Seed;
        public readonly List<Stroke> Strokes=new List<Stroke>();
        static void Require(bool b,string reason) { if(!b) throw new InvalidDataException(reason); }
        static Map ObjectOf(object o,string fields) {
            Map d=o as Map;
            Require(d!=null,"需要 JSON 对象");
            foreach(string k in d.Keys)
                Require(Array.IndexOf(fields.Split(' '),k)>=0,"不支持字段 "+k);
            return d;
        }
        static object[] ArrayOf(Map d,string k) {
            object[] a=d.ContainsKey(k)? d[k] as object[] : null;
            Require(a!=null && a.Length>0,k+" 不能为空");
            return a;
        }
        static double Num(object n,double lo,double hi,string key) {
            Require(n is int || n is long || n is double || n is decimal, key+" 需要数字");
            double x=Convert.ToDouble(n);
            Require(x>=lo && x<=hi,key+" 超出范围 "+lo+" … "+hi);
            return x;
        }
        static double Opt(Map d,string k,double def,double lo,double hi) {
            return d.ContainsKey(k)? Num(d[k],lo,hi,k) : def;
        }
        static int Int(Map d,string k,int def,int lo,int hi) {
            double v=Opt(d,k,def,lo,hi);
            Require(v>=lo && v<=hi && v==Math.Floor(v),"缺少或无效的整数 "+k);
            return (int)v;
        }
        public static Plan Read(string file) {
            Require(new FileInfo(file).Length<=4000000,"文件超过 4 MB");
            return Parse(File.ReadAllText(file));
        }
        public static Plan Parse(string data) {
            var parser=new JavaScriptSerializer { MaxJsonLength=4000000, RecursionLimit=16 };
            Map d=ObjectOf(parser.DeserializeObject(data),"width height seed strokes");
            var plan=new Plan {Width=Int(d,"width",0,2,100000),Height=Int(d,"height",0,2,100000),
                               Seed=Int(d,"seed",42,0,2147483647)};
            var items=ArrayOf(d,"strokes");
            Require(items.Length<=5000,"一次最多 5000 笔");
            foreach(object item in items) {
                try {
                    var s=ObjectOf(item,"mode speed pressure drift pauseMs holdMs points");
                    var pts=ArrayOf(s,"points");
                    string mode=s.ContainsKey("mode")? s["mode"] as string : "smooth";
                    Require(mode=="smooth" || mode=="line" || mode=="cubic","mode 应为 smooth、line 或 cubic");
                    Require(mode!="cubic" || (pts.Length>=4 && pts.Length%3==1),"三次贝塞尔点数应为 1 + 3n");
                    var st=new Stroke {Mode=mode,Nodes=new Knot[pts.Length],Speed=Opt(s,"speed",320,10,2000),
                        Peak=Opt(s,"pressure",0.78,0.01,1),Rest=Int(s,"pauseMs",180,0,10000),
                        Hold=Int(s,"holdMs",pts.Length==1?65:15,0,2000),Drift=Opt(s,"drift",0.28,0,3)};
                    for(int i=0;i<pts.Length;i++) {
                        var xy=pts[i] as object[];
                        Require(xy!=null && (xy.Length==2 || xy.Length==3),"点应为 [x,y] 或 [x,y,压力]");
                        if(i==0) st.ExplicitPressure=xy.Length==3;
                        Require(st.ExplicitPressure==(xy.Length==3),"同一笔的点须统一维度");
                        st.Nodes[i]=new Knot(Num(xy[0],0,plan.Width-1,"x"),Num(xy[1],0,plan.Height-1,"y"),
                            st.ExplicitPressure?Num(xy[2],0,1,"压力"):1);
                    }
                    plan.Strokes.Add(st);
                } catch(Exception ex) { throw new InvalidDataException("第 "+(plan.Strokes.Count+1)+" 笔  "+ex.Message); }
            }
            return plan;
        }

        // Preserve aspect ratio, including the two inclusive far-edge pixel centres.
        public List<Move> Prepare(Rectangle rect,double tempo) {
            Require(rect.Width>=8 && rect.Height>=8 && rect.Width<=32768 && rect.Height<=32768,"选区尺寸无效");
            Require(tempo>=0.25 && tempo<=3,"速度倍率无效");
            double z=Math.Min((rect.Width-1.0)/(Width-1),(rect.Height-1.0)/(Height-1));
            double x0=rect.X+(rect.Width-1-(Width-1)*z)*0.5, y0=rect.Y+(rect.Height-1-(Height-1)*z)*0.5;
            var rng=new Random(Seed);
            var moves=new List<Move>();
            int budget=1500000;
            double total=0;
            foreach(Stroke s in Strokes) {
                var path=new List<Knot>();
                Knot[] q=Array.ConvertAll(s.Nodes,k=>new Knot(x0+k.X*z,y0+k.Y*z,k.P));
                path.Add(q[0]);
                int stride=s.Mode=="cubic"?3:1;
                for(int i=0;i+stride<q.Length;i+=stride) {
                    Knot a=q[i], b=q[i+stride], c=a, e=b;
                    if(stride==3) { c=q[i+1]; e=q[i+2]; }
                    else if(s.Mode=="smooth") {
                        Knot prev=q[Math.Max(0,i-1)], next=q[Math.Min(q.Length-1,i+2)];
                        c=Control(a,prev,b); e=Control(b,next,a);
                    }
                    int steps=Math.Max(1,(int)Math.Ceiling(a.Distance(c)+c.Distance(e)+e.Distance(b)));
                    budget-=steps;
                    Require(budget>=0,"轨迹过长，请分批载入");
                    for(int j=1;j<=steps;j++) {
                        double u=(double)j/steps;
                        var m=Knot.Mix(c,e,u);
                        var f=Knot.Mix(Knot.Mix(a,c,u),m,u);
                        var g=Knot.Mix(m,Knot.Mix(e,b,u),u);
                        path.Add(s.Mode=="line"?Knot.Mix(a,b,u):Knot.Mix(f,g,u));
                    }
                }
                var motion=Schedule(path,s,rng,tempo,rect);
                total+=motion.End+motion.Rest;
                Require(total<=3600000,"计划时间超过一小时，请拆分轨迹");
                moves.Add(motion);
            }
            return moves;
        }
        // Limit tangents at local extrema to keep the curve within its segment box.
        static Knot Control(Knot a,Knot prev,Knot next) {
            return new Knot(Bound(a.X+(next.X-prev.X)/6,a.X,next.X),
                            Bound(a.Y+(next.Y-prev.Y)/6,a.Y,next.Y),a.P);
        }
        static double Bound(double v,double a,double b) {
            return Math.Min(Math.Max(a,b),Math.Max(Math.Min(a,b),v));
        }
        static Move Schedule(List<Knot> p, Stroke s, Random rng,double tempo,Rectangle r) {
            int last=p.Count-1;
            var arc=new double[p.Count];
            for(int i=1;i<=last;i++) arc[i]=arc[i-1]+p[i].Distance(p[i-1]);
            var move=new Move { Rest=(int)Math.Round(s.Rest/tempo) };
            double phase=2*Math.PI*rng.NextDouble(), ms=0, emitted=-20;
            for(int i=0;i<=last;i++) {
                var k=p[i];
                double t=arc[last]<1e-6?0.5:arc[i]/arc[last];
                double envelope=Math.Sin(Math.PI*t);
                double weight=Math.Sqrt(Math.Max(0,envelope));
                var a=p[Math.Max(0,i-6)]; var b=p[Math.Min(last,i+6)];
                double len=a.Distance(b), denom=a.Distance(k)*k.Distance(b);
                double cosine=denom<1e-7?1:Bound(((k.X-a.X)*(b.X-k.X)+(k.Y-a.Y)*(b.Y-k.Y))/denom,-1,1);
                double rate=(0.32+0.68*weight)*(0.67+0.33*cosine)*(1+0.045*Math.Sin(phase+arc[i]/25));
                if(i>0) ms+=(arc[i]-arc[i-1])*1000/(s.Speed*tempo*rate);
                bool corner=i>0 && i<last && p[i-1].Distance(p[i+1])<0.965*(k.Distance(p[i-1])+k.Distance(p[i+1]));
                if(i!=last && !corner && ms-emitted<8) continue;
                double wobble=len<1e-7?0:s.Drift*envelope*(0.7*Math.Sin(phase+arc[i]/19)+0.3*Math.Sin(2*phase+arc[i]/6))/len;
                int x=(int)Math.Round(Bound(k.X-(b.Y-a.Y)*wobble,r.Left,r.Right-1));
                int y=(int)Math.Round(Bound(k.Y+(b.X-a.X)*wobble,r.Top,r.Bottom-1));
                double pressure=s.Peak*(s.ExplicitPressure?k.P:0.09+0.91*weight*(0.97+0.03*Math.Sin(phase+8*t)));
                move.Samples.Add(new Sample(x,y,Math.Max(1,(int)Math.Round(pressure*1024)),ms));
                emitted=ms;
            }
            move.End=ms+Math.Max(8,s.Hold/tempo);
            return move;
        }
    }
}
