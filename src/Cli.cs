using System;
using System.Drawing;
using System.Globalization;
using System.Threading;

namespace PSPen {
    static class Cli {
        [STAThread] static int Main(string[] args) {
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            try {
                if(args.Length==0 || args[0]=="help" || args[0]=="--help") {
                    Console.WriteLine(Controls.Usage); return 0;
                }
                if(args[0]=="check") return Perform(args);
                using(var mutex=new Mutex(false,"Local\\PSPen.Drawing")) {
                    try { if(!mutex.WaitOne(0)) throw new Exception("PSPen 正在操作 Photoshop"); }
                    catch(AbandonedMutexException) { }
                    try { return Perform(args); } finally {mutex.ReleaseMutex();}
                }
            } catch(Exception ex) {
                Console.Error.WriteLine(Photoshop.Json(new {ok=false,error=ex.Message})); return 1;
            }
        }
        static int Perform(string[] args) {
                if(args[0]!="draw" && args[0]!="run" && args[0]!="check") {
                    Controls.Execute(args); return 0;
                }
                if(args.Length==5 && args[0]=="draw") {
                    OS.SetProcessDpiAwarenessContext(new IntPtr(-4));
                    Plan task=Plan.Read(args[1]);
                    int stopped=0;
                    Console.CancelKeyPress+=(s,e)=>{e.Cancel=true;Interlocked.Exchange(ref stopped,1);};
                    using(var ps=new Photoshop()) ps.Draw(task,int.Parse(args[2]),int.Parse(args[3]),args[4],()=>Volatile.Read(ref stopped)!=0);
                    return 0;
                }
                if(args.Length==2 && args[0]=="check") {
                    Plan p=Plan.Read(args[1]);
                    Console.WriteLine(Playback.Stats(p.Prepare(new Rectangle(0,0,1000,1000),1)));
                    return 0;
                }
                if((args.Length!=7 && args.Length!=8) || args[0]!="run" || (args[2]!="pen" && args[2]!="mouse")) {
                    throw new ArgumentException(Controls.Usage);
                }
                OS.SetProcessDpiAwarenessContext(new IntPtr(-4));
                var plan=Plan.Read(args[1]);
                int x=int.Parse(args[3]), y=int.Parse(args[4]), w=int.Parse(args[5]), h=int.Parse(args[6]);
                double tempo=args.Length==8?double.Parse(args[7],CultureInfo.InvariantCulture):1;
                int cancelled=0;
                Console.CancelKeyPress+=(s,e)=>{e.Cancel=true; Interlocked.Exchange(ref cancelled,1);};
                var area=new Rectangle(x,y,w,h);
                var moves=plan.Prepare(area,tempo);
                Console.WriteLine(Playback.Stats(moves));
                Console.WriteLine("请在 5 秒内切到 Photoshop。按住 Esc 取消。");
                for(int i=0;i<500;i++) {
                    if(OS.Pressed(27)||Volatile.Read(ref cancelled)!=0) return 3;
                    Thread.Sleep(10);
                }
                var target=new Target(area.Location);
                target.Region(new Point(checked(x+w-1),checked(y+h-1)));
                Playback.Run(target,area,moves,args[2]=="pen",()=>Volatile.Read(ref cancelled)!=0,
                    n=>Console.WriteLine("{0}/{1}",n,moves.Count));
                return 0;
        }
    }
}
