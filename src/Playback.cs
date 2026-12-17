using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace PSPen {
    static class Playback {
        public static string Stats(List<Move> moves) {
            long n=0; double ms=0;
            foreach(var m in moves) { n+=m.Samples.Count; ms+=m.End+m.Rest; }
            ms-=moves[moves.Count-1].Rest;
            return String.Format("{0} 笔    {1:N0} 个采样点    约 {2:F1} 秒",moves.Count,n,ms/1000);
        }

        // Kept independent of Photoshop and the hardware so exceptions and cancellation
        // can be exercised offline. The deadline is relative to this stroke.
        internal static void One(Move move,INib nib,Action<Point> guard,Action<double> until) {
            try {
                for(int i=0;i<move.Samples.Count;i++) {
                    Sample p=move.Samples[i];
                    until(p.Ms);
                    guard(p.At);
                    if(i==0) nib.Begin(p); else nib.Drag(p);
                }
                until(move.End);
            } finally { nib.Lift(); }
        }
        static void Wait(Stopwatch sw,double deadline,Action check) {
            for(;;) {
                check();
                double left=deadline-sw.Elapsed.TotalMilliseconds;
                if(left<=0) return;
                if(left>=2) Thread.Sleep(Math.Min(5,(int)left-1));
                else Thread.SpinWait(80);
            }
        }
        internal static Move Finish(Move m,Rectangle area) {
            if(m.Samples.Count<2) return m;
            var result=new Move { Rest=m.Rest };
            result.Samples.AddRange(m.Samples);
            var p=m.Samples[m.Samples.Count-1];
            int dx=p.At.X<area.Right-1?1:-1;
            for(int i=1;i<=8;i++)
                result.Samples.Add(new Sample(p.At.X+(i%2)*dx,p.At.Y,p.Pressure,p.Ms+16*i));
            result.End=m.End+128;
            return result;
        }
        public static void Run(Target target,Rectangle area,List<Move> moves,bool pen,
                              Func<bool> cancelled,Action<int> progress,bool countdown=true) {
            Action check=delegate {
                if(cancelled()) throw new OperationCanceledException("已停止");
                target.CheckWindow();
            };
            Action<Point> guard=delegate(Point pt) {
                check();
                OS.Check(area.Contains(pt),"笔尖超出标定范围");
                target.At(pt);
            };
            Stopwatch sw=new Stopwatch();
            target.CheckDocument();
            sw.Start(); if(countdown) Wait(sw,2500,check);
            var period=OS.timeBeginPeriod(1)==0;
            try {
                using(INib nib=pen?(INib)new Ink():new MouseNib { Recheck=guard,Area=area }) {
                    for(int n=0;n<moves.Count;n++) {
                        check();
                        string previous=target.CheckDocument();
                        var move=pen?moves[n]:Finish(moves[n],area);
                        foreach(Sample s in move.Samples) guard(s.At);
                        OS.Check(!OS.Pressed(1),"请松开鼠标左键");
                        sw.Restart();
                        double settle=0;
                        bool first=true;
                        One(move,nib,guard,ms=>{
                            if(first) first=false;
                            else if(settle==0) settle=sw.Elapsed.TotalMilliseconds;
                            Wait(sw,ms+settle,check);
                        });
                        if(countdown) {
                            Thread.Sleep(70);
                            OS.Check(target.CheckDocument()!=previous,"PS 没有记录新笔画，已停止。请检查输入模式和当前笔刷。");
                        }
                        progress(n+1);
                        if(n+1<moves.Count) {
                            sw.Restart();
                            Wait(sw,move.Rest,check);
                        }
                    }
                }
            } finally { if(period) OS.timeEndPeriod(1); }
        }
    }
}
