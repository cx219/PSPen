using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PSPen {
    sealed class Panel : Form {
        readonly Color blue=Color.FromArgb(30,86,191), ink=Color.FromArgb(25,43,73),
                       secondary=Color.FromArgb(65,87,118);
        Button load,arm;
        Label filename,status,stats;
        ComboBox mode;
        NumericUpDown tempo;
        ProgressBar progress;
        Plan plan;
        List<Move> prepared;
        Target target;
        Rectangle rect;
        volatile bool cancel;
        bool armed,running;
        int registered;
        readonly System.Windows.Forms.Timer expiry=new System.Windows.Forms.Timer { Interval=120000 };
        Label Caption(string text,int x,int y,int w,int h,float size,Color color,bool bold=false) {
            var label=new Label { Text=text,Bounds=new Rectangle(x,y,w,h),Font=new Font("Microsoft YaHei UI",size,
                bold?FontStyle.Bold:FontStyle.Regular),ForeColor=color,AutoEllipsis=true,UseMnemonic=false,
                TextAlign=ContentAlignment.MiddleLeft };
            Controls.Add(label); return label;
        }
        Button ActionButton(string text,int x,int y,int width,bool solid) {
            var b=new Button {Text=text,Bounds=new Rectangle(x,y,width,42),FlatStyle=FlatStyle.Flat,
                BackColor=solid?blue:Color.White,ForeColor=solid?Color.White:blue,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderColor=blue;
            Controls.Add(b);return b;
        }
        public Panel(string file) {
            Text="PSPen   /   Photoshop 控笔";
            StartPosition=FormStartPosition.CenterScreen;
            BackColor=Color.FromArgb(246,248,252);
            Font=new Font("Microsoft YaHei UI",10);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(604,479);
            MaximizeBox=false; FormBorderStyle=FormBorderStyle.FixedSingle;
            Caption("PSPen",28,17,137,46,22,ink,true);
            Caption("Photoshop 逐笔控制",166,23,365,40,13,secondary);
            load=ActionButton("载入轨迹",32,87,116,false);
            filename=Caption("选择 JSON 文件或拖入窗口",166,78,407,31,11,ink,true);
            stats=Caption("载入仅做离线检查，不会落笔",166,108,407,24,9,secondary);
            Caption("输入方式",30,157,210,28,10,secondary);
            Caption("速度倍率",370,157,196,28,10,secondary);
            mode=new ComboBox { Bounds=new Rectangle(32,190,310,35),DropDownStyle=ComboBoxStyle.DropDownList };
            mode.Items.AddRange(new object[]{"Windows Ink  ·  实验性压感","鼠标  ·  逐笔输入"});mode.SelectedIndex=1;
            tempo=new NumericUpDown { Bounds=new Rectangle(372,190,199,35),Minimum=0.25m,Maximum=3,
                DecimalPlaces=2,Value=1,Increment=0.25m };
            Controls.AddRange(new Control[]{mode,tempo});
            Caption("启动标定后，切回 PS，选中普通画笔和可绘制的像素图层。",30,236,550,29,10,ink);
            Caption("在画布内悬停，按 F7 定左上角，F8 定右下角，F9 开始。",30,264,550,29,10,ink);
            Caption("Esc 停止并抬笔。标定后请勿平移、缩放或操作鼠标。",30,292,550,29,10,secondary);
            progress=new ProgressBar {Bounds=new Rectangle(32,339,539,6)};
            Controls.Add(progress);
            status=Caption("待机中",30,353,545,48,10,blue);
            arm=ActionButton("启动标定",32,410,539,true); arm.Enabled=false;
            load.Click+=delegate {
                using(var dlg=new OpenFileDialog{Filter="笔画轨迹 (*.json)|*.json",CheckFileExists=true})
                    if(dlg.ShowDialog()==DialogResult.OK) ReadFile(dlg.FileName);
            };
            tempo.ValueChanged+=delegate { if(plan!=null) Summary(); };
            arm.Click+=delegate { if(running) cancel=true; else if(armed) Reset("已取消标定"); else Arm(); };
            expiry.Tick+=delegate { Reset("标定超时，请重新启动标定"); };
            AllowDrop=true;
            DragEnter+=(s,e)=> { if(!armed && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect=DragDropEffects.Copy; };
            DragDrop+=(s,e)=> { if(!armed) ReadFile(((string[])e.Data.GetData(DataFormats.FileDrop))[0]); };
            FormClosing+=(s,e)=>{ if(running){cancel=true;e.Cancel=true;} else Unhook(); };
            if(file!=null) Shown+=delegate {ReadFile(file);};
        }
        void Summary() {
            try {
                stats.Text=Playback.Stats(plan.Prepare(new Rectangle(0,0,1000,1000),(double)tempo.Value))+"  ·  按千像素估算";
                arm.Enabled=true;
            } catch(Exception ex) { stats.Text=ex.Message; arm.Enabled=false; }
        }
        void ReadFile(string path) {
            progress.Value=0;
            try {
                plan=Plan.Read(path); Summary(); filename.Text=Path.GetFileName(path);
                status.Text=arm.Enabled?"轨迹已校验。按下 F9 之前不会发送笔画。":"请调整倍率或拆分文件。";
            } catch(Exception ex) {
                filename.Text="未载入"; stats.Text="请检查轨迹格式"; plan=null; arm.Enabled=false; status.Text=ex.Message;
            }
        }
        void Arm() {
            try {
                int[] keys={118,119,120,27};
                for(int i=0;i<keys.Length;i++) {
                    OS.Check(OS.RegisterHotKey(Handle,i+1,0x4000,(uint)keys[i]),"快捷键被占用，请释放 F7、F8、F9 和 Esc");
                    registered++;
                }
                armed=true; load.Enabled=tempo.Enabled=mode.Enabled=false;
                progress.Value=0; arm.Text="取消标定"; status.Text="切回 PS 并按 F7。两分钟内未启动将取消。";
                expiry.Start();
            } catch(Exception ex) { Reset(ex.Message); }
        }
        void Unhook() {
            while(registered>0) OS.UnregisterHotKey(Handle,registered--);
        }
        void Reset(string message) {
            expiry.Stop(); Unhook();
            armed=running=false; target=null; prepared=null;
            load.Enabled=tempo.Enabled=mode.Enabled=true;
            arm.Text="启动标定"; status.Text=message;
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg!=0x0312) { base.WndProc(ref m); return; }
            if(!armed) return;
            int key=m.WParam.ToInt32();
            if(key==4) { if(running) cancel=true; else Reset("已取消标定"); return; }
            if(running) return;
            try {
                if(key==1) {
                    target=new Target(Cursor.Position); prepared=null; status.Text="已记录左上角。请在右下角按 F8。";
                    System.Media.SystemSounds.Asterisk.Play();
                } else if(key==2 && target!=null) {
                    target.CheckDocument(); rect=target.Region(Cursor.Position);
                    prepared=plan.Prepare(rect,(double)tempo.Value);
                    status.Text=Playback.Stats(prepared)+"。按 F9 开始。";
                    System.Media.SystemSounds.Asterisk.Play();
                } else if(key==3 && prepared!=null) StartPlayback();
                else { status.Text="请依次按 F7、F8 和 F9。"; System.Media.SystemSounds.Beep.Play(); }
            } catch(Exception ex) { Reset(ex.Message); System.Media.SystemSounds.Hand.Play(); }
        }
        void StartPlayback() {
            expiry.Stop(); cancel=false; running=true; arm.Text="停止并抬笔";
            progress.Maximum=prepared.Count; status.Text="准备落笔，按 Esc 取消。";
            bool usePen=mode.SelectedIndex==0;
            Thread worker=new Thread(delegate() {
                string result;
                try {
                    Playback.Run(target,rect,prepared,usePen,()=>cancel,n=>BeginInvoke(new Action(delegate {
                        progress.Value=n; status.Text="已发送 "+n+" / "+prepared.Count+" 笔";
                    })));
                    result="已发送全部笔画，请在 Photoshop 检查笔迹。";
                } catch(Exception ex) { result="已停止。"+ex.Message; }
                BeginInvoke(new Action(delegate { Reset(result); System.Media.SystemSounds.Asterisk.Play(); }));
            });
            worker.SetApartmentState(ApartmentState.STA); worker.Start();
        }
    }
    static class Program {
        [STAThread] static void Main(string[] args) {
            try {
                OS.SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Panel(args.Length==1?args[0]:null));
            } catch(Exception ex) { MessageBox.Show(ex.Message,"PSPen"); }
        }
    }
}
