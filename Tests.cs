using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PSPen {
    static class Tests {
        static int checks;
        static void Assert(bool ok,string test) {
            if(!ok) throw new Exception(test);
            checks++;
        }
        static Plan Make(string body) {
            return Plan.Parse("{\"width\":101,\"height\":51,\"strokes\":["+body+"]}");
        }
        static void Invalid(string body) {
            bool rejected=false;
            try { Make(body); } catch(Exception) { rejected=true; }
            Assert(rejected,"input accepted: "+body);
        }
        sealed class Recorder : INib {
            public bool held;
            public int down,up,drag;
            public bool fail;
            public void Begin(Sample s){Assert(!held,"double-down");held=true;down++;}
            public void Drag(Sample s){Assert(held,"drag before down");drag++;if(fail)throw new Exception("simulated failure");}
            public void Lift(){if(held)up++;held=false;}
            public void Dispose(){Lift();}
        }
        static void Run() {
            Assert(IntPtr.Size==8,"64-bit");
            Assert(Marshal.SizeOf(typeof(MouseInput))==40 && Marshal.OffsetOf(typeof(MouseInput),"Flags").ToInt32()==20,"INPUT alignment");
            Assert(Marshal.SizeOf(typeof(Packet))==152 && Marshal.OffsetOf(typeof(Packet),"Pressure").ToInt32()==112,"POINTER_TYPE_INFO alignment");
            Rectangle virtualScreen=new Rectangle(-1920,-400,4480,1840);
            var sample=new Sample(-800,-300,762,11);
            Packet down=Ink.Encode(sample,virtualScreen,0x10000),up=Ink.Encode(sample,virtualScreen,0x40000);
            Assert(down.Flags==0x10006 && down.X==1120 && down.Y==100 && down.Pressure==762 && down.Mask==1,"pen down");
            Assert(up.Flags==0x40000 && up.Pressure==0,"pen up");
            var pos=MouseNib.Position(sample.At,virtualScreen);
            Assert(pos.X*virtualScreen.Width/65536==1120 && pos.Y*virtualScreen.Height/65536==100,"absolute mouse");
            Invalid(""); Invalid("{}"); Invalid("{\"points\":[]}");
            Invalid("{\"points\":[[-1,0]]}"); Invalid("{\"points\":[[101,0]]}");
            Invalid("{\"points\":[[10,20,1.2]]}"); Invalid("{\"points\":[[1,2],[20,30,1]]}");
            Invalid("{\"points\":[[1,2]],\"speed\":0}"); Invalid("{\"points\":[[1,2]],\"mode\":\"cubic\"}");
            Invalid("{\"points\":[[1,2]],\"typo\":1}");
            var plan=Make(@"{""points"":[[0,0],[30,40],[90,12],[100,50]]},
                {""mode"":""line"",""drift"":0,""points"":[[0,0],[0,50],[100,50]]},
                {""mode"":""cubic"",""pressure"":1,""points"":[[0,0,0.2],[10,50,1],[70,50,1],[100,0,0.9]]},
                {""points"":[[50,25]],""holdMs"":55,""pauseMs"":90}");
            var rect=new Rectangle(-200,-70,401,401);
            var moves=plan.Prepare(rect,1);
            var live=Playback.Finish(moves[0],rect);
            Assert(live.Samples.TrueForAll(s=>rect.Contains(s.At)) && live.End>moves[0].End,"settle bounds");
            Assert(live.Samples[live.Samples.Count-1].At==moves[0].Samples[moves[0].Samples.Count-1].At,"settle target");
            Assert(Playback.Finish(moves[3],rect)==moves[3],"no artificial drag for taps");
            Assert(Photoshop.Fits(moves[1],new Rectangle(-200,24,401,214),14,rect),"expected ink");
            Assert(!Photoshop.Fits(moves[1],rect,14,rect),"cross stroke pollution");
            Assert(!Photoshop.Fits(moves[1],Rectangle.Empty,14,rect),"missing stroke");
            Assert(!Photoshop.Fits(moves[1],new Rectangle(-180,24,381,214),14,rect),"undershoot");
            var state="785|7|800|800|14|16255A|42|94|2171|1438|1|0|0|1|-665|-272.5".Split('|');
            Assert(Photoshop.Canvas(state)==new Rectangle(707,366,800,800),"canvas coordinates");
            state[10]="0.5";
            bool failed=false;
            try { Photoshop.Canvas(state); }catch(InvalidOperationException){failed=true;}
            Assert(failed,"zoom guard");
            var again=plan.Prepare(rect,1);
            Assert(moves.Count==4,"stroke count");
            var track=moves[0].Samples; int last=track.Count-1;
            Assert(track[0].At==new Point(-200,30) && track[last].At==new Point(200,230),"aspect and endpoints");
            Assert(track[0].Pressure<track[last/2].Pressure && track[last].Pressure<track[last/2].Pressure,"pressure envelope");
            Assert(moves[1].Samples.Exists(s=>s.At==new Point(-200,230)),"corner preserved");
            var cubic=moves[2].Samples;
            Assert(cubic[0].Pressure==205 && cubic[cubic.Count-1].Pressure==922,"user pressure");
            Assert(moves[3].End==55 && moves[3].Rest==90 && moves[3].Samples.Count==1,"single point");
            Assert(plan.Prepare(rect,2)[0].End<moves[0].End,"tempo");
            var rec=new Recorder();
            for(int i=0;i<moves.Count;i++){
                double prev=-1;
                int j=0;
                foreach(var pt in moves[i].Samples) {
                    Assert(rect.Contains(pt.At) && pt.Pressure>=1 && pt.Pressure<=1024,"bounds");
                    Assert(pt.Equals(again[i].Samples[j++]),"deterministic");
                }
                Playback.One(moves[i],rec,p=>{},ms=>{Assert(ms>=prev,"timeline");prev=ms;});
            }
            Assert(!rec.held && rec.down==4 && rec.up==4 && rec.drag>0,"separated strokes");
            for(int i=0;i<4;i++){
                var fake=new Recorder {fail=i==1};
                int calls=0;
                bool caught=false;
                try {
                    Playback.One(moves[0],fake,p=>{
                        calls++;
                        if(i==0 || (i==2 && calls==3))throw new OperationCanceledException();
                    },ms=>{ if(i==3 && ms==moves[0].End)throw new OperationCanceledException();});
                } catch(Exception) {caught=true;}
                Assert(caught && !fake.held && fake.up==(i==0?0:1),"release on cancel/error "+i);
            }
            using(var panel=new Panel(null)) {
                Assert(!panel.Visible && panel.Controls.Count>=10,"offline window construction");
            }
        }
        [STAThread] static int Main() {
            try {
                Run(); Console.WriteLine("PASS: {0} offline assertions, zero hardware events",checks);return 0;
            } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        }
    }
}
