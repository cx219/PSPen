using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PSPen {
    interface INib : IDisposable {
        void Begin(Sample p);
        void Drag(Sample p);
        void Lift();
    }

    static class OS {
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd,uint what);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(Point pt,uint flags);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("winmm.dll")] internal static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] internal static extern uint timeEndPeriod(uint ms);
        public static bool Pressed(int key) { return GetAsyncKeyState(key)<0; }
        [StructLayout(LayoutKind.Sequential)]
        public struct Box { public int left,top,right,bottom; }
        public static void Check(bool ok, string message) { if(!ok) throw new InvalidOperationException(message); }
    }

    // x64 WinUser.h POINTER_TYPE_INFO. The anonymous union is sized by POINTER_TOUCH_INFO.
    [StructLayout(LayoutKind.Explicit,Size=152)]
    struct Packet {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public uint PointerType;
        [FieldOffset(12)] public uint Id;
        [FieldOffset(20)] public uint Flags;
        [FieldOffset(40)] public int X;
        [FieldOffset(44)] public int Y;
        [FieldOffset(108)] public uint Mask;
        [FieldOffset(112)] public uint Pressure;
    }
    sealed class Ink : INib {
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr CreateSyntheticPointerDevice(uint kind,uint count,uint feedback);
        [DllImport("user32.dll",SetLastError=true)] static extern bool InjectSyntheticPointerInput(IntPtr handle,ref Packet packet,uint count);
        [DllImport("user32.dll")] static extern void DestroySyntheticPointerDevice(IntPtr handle);
        const uint Down=0x10000, Update=0x20000, Up=0x40000, Range=2,Contact=4;
        IntPtr device;
        bool touching;
        Sample last;
        Rectangle desktop=SystemInformation.VirtualScreen;
        public Ink() {
            device=CreateSyntheticPointerDevice(3,1,3);
            if(device==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static Packet Encode(Sample p,Rectangle screen,uint state) {
            return new Packet {Type=3,PointerType=3,Id=1,Flags=state==Up?Up:state|Range|Contact,
                X=p.At.X-screen.X,Y=p.At.Y-screen.Y,Mask=1,Pressure=state==Up?0:(uint)p.Pressure};
        }
        void Send(Sample p,uint state) {
            Packet info=Encode(p,desktop,state);
            if(!InjectSyntheticPointerInput(device,ref info,1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            last=p;
        }
        public void Begin(Sample p) { Send(p,Down); touching=true; }
        public void Drag(Sample p) { Send(p,Update); }
        public void Lift() { if(touching) { Send(last,Up); touching=false; } }
        public void Dispose() { try { Lift(); } finally {
            if(device!=IntPtr.Zero) DestroySyntheticPointerDevice(device);
            device=IntPtr.Zero;
        } }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput {
        public uint Type, Padding;
        public int X,Y;
        public uint Data,Flags,Time;
        public IntPtr Extra;
    }
    sealed class MouseNib : INib {
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,ref MouseInput input,int size);
        readonly Rectangle desk=SystemInformation.VirtualScreen;
        bool touching;
        Point last;
        static void Send(MouseInput input) {
            if(SendInput(1,ref input,Marshal.SizeOf(typeof(MouseInput)))!=1)
                throw new Win32Exception(Marshal.GetLastWin32Error(),"鼠标输入被拒绝，请检查进程权限");
        }
        internal static MouseInput Position(Point p,Rectangle screen) {
            // Move to the centre of the specified pixel on the virtual desktop.
            return new MouseInput {X=(int)((p.X-screen.Left+0.5)*65536/screen.Width),
                Y=(int)((p.Y-screen.Top+0.5)*65536/screen.Height),Flags=0xC001};
        }
        public void Begin(Sample p) {
            // Populate the brush's recent motion queue locally before contact.
            int dx=p.At.X<Area.Left+Area.Width/2?1:-1;
            int dy=p.At.Y<Area.Top+Area.Height/2?1:-1;
            for(int i=10;i>=0;i--) {
                var approach=new Point(p.At.X+dx*Math.Min(i,Area.Width/2-1),p.At.Y+dy*Math.Min(i/3,Area.Height/2-1));
                if(Recheck!=null) Recheck(approach);
                OS.Check(!OS.Pressed(1),"请先松开鼠标左键");
                Send(Position(approach,desk));
                Thread.Sleep(i==10?55:12);
            }
            Thread.Sleep(25);
            OS.Check(Cursor.Position==p.At,"光标位置不匹配，已停止");
            Target.CheckKeys();
            OS.Check(!OS.Pressed(1),"请先松开鼠标左键");
            if(Recheck!=null) Recheck(p.At);
            Send(new MouseInput{Flags=2});
            touching=true; last=p.At;
            Thread.Sleep(30);
        }
        public Action<Point> Recheck;
        public Rectangle Area;
        public void Drag(Sample p) {
            OS.Check(Cursor.Position==last,"检测到鼠标移动，已停止");
            Send(Position(p.At,desk)); last=p.At;
        }
        public void Lift() {
            if(!touching) return;
            Send(new MouseInput{Flags=4});
            touching=false;
        }
        public void Dispose() { Lift(); }
    }

    sealed class Target {
        readonly IntPtr hwnd, child;
        readonly OS.Box box;
        readonly string signature;
        public readonly Point Start;
        // Read-only Photoshop query. No path creation, layer changes or brush actions.
        const string Query=@"(function(){
            if(!app.documents.length)return 'empty';
            var d=app.activeDocument,l=d.activeLayer;
            if(app.currentTool!='paintbrushTool')return 'tool';
            if(l.typename!='ArtLayer'||l.kind!=LayerKind.NORMAL||!l.visible||l.allLocked||l.pixelsLocked||l.isBackgroundLayer)return 'layer';
            var a=l.parent;
            while(a.typename=='LayerSet'){if(!a.visible||a.allLocked)return 'layer';a=a.parent}
            var r=new ActionReference();
            r.putProperty(stringIDToTypeID('property'),stringIDToTypeID('zoom'));
            r.putEnumerated(stringIDToTypeID('document'),stringIDToTypeID('ordinal'),stringIDToTypeID('targetEnum'));
            var v=executeActionGet(r), zid=stringIDToTypeID('zoom'),z; try{z=v.getUnitDoubleValue(zid)}catch(e){z=v.getDouble(zid)}
            var s=stringIDToTypeID,q=new ActionReference();
            q.putProperty(s('property'),s('viewTransform'));
            q.putEnumerated(s('document'),s('ordinal'),s('targetEnum'));
            var t=executeActionGet(q).getList(s('viewTransform'));
            var h=new ActionReference();h.putEnumerated(s('historyState'),s('ordinal'),s('targetEnum'));
            var id=executeActionGet(h).getInteger(s('ID'));
            return ['ok',d.id,l.id,d.width.as('px'),d.height.as('px'),z,t.getDouble(0),t.getDouble(1),t.getDouble(4),t.getDouble(5),id].join('|');
        })()";
        static string Signature() {
            object ps=null;
            try {
                try { ps=Marshal.GetActiveObject("Photoshop.Application"); }
                catch(COMException) {
                    var type=Type.GetTypeFromProgID("Photoshop.Application",true);
                    ps=Activator.CreateInstance(type);
                }
                string result=Convert.ToString(((dynamic)ps).DoJavaScript(Query));
                OS.Check(result!="empty","Photoshop 没有打开文档");
                OS.Check(result!="tool","请先在 PS 选择普通画笔工具");
                OS.Check(result!="layer","请先选择可见、解锁的普通像素图层，不能是背景层");
                OS.Check(result.StartsWith("ok|"),"无法读取 Photoshop 文档信息");
                return result;
            } finally { if(ps!=null && Marshal.IsComObject(ps)) Marshal.ReleaseComObject(ps); }
        }
        public Target(Point start) {
            Start=start;
            hwnd=OS.GetForegroundWindow();
            int pid; OS.GetWindowThreadProcessId(hwnd,out pid);
            using(var ps=Process.GetProcessById(pid))
                OS.Check(ps.ProcessName.Equals("Photoshop",StringComparison.OrdinalIgnoreCase) && ps.MainWindowHandle==hwnd,
                         "请将 Photoshop 主窗口置于前台并关闭对话框");
            OS.Check(OS.GetWindowRect(hwnd,out box),"无法读取窗口区域");
            child=OS.WindowFromPoint(start);
            At(start);
            string snapshot=Signature();
            signature=snapshot.Substring(0,snapshot.LastIndexOf('|'));
            At(start);
        }
        internal static void CheckKeys() {
            if(OS.Pressed(27)) throw new OperationCanceledException("Esc 已停止");
            OS.Check(!OS.Pressed(16) && !OS.Pressed(17) && !OS.Pressed(18) && !OS.Pressed(32)
                && !OS.Pressed(2) && !OS.Pressed(4) && !OS.Pressed(91) && !OS.Pressed(92),"检测到修饰键或其他鼠标按键");
        }
        public void CheckWindow() {
            CheckKeys();
            OS.Box now;
            OS.Check(OS.GetForegroundWindow()==hwnd && OS.GetWindowRect(hwnd,out now) && box.Equals(now),
                     "PS 已失焦或窗口位置发生变化");
        }
        public string CheckDocument() {
            CheckWindow();
            OS.Check(!OS.Pressed(1),"请先松开鼠标左键");
            string snapshot=Signature();
            int split=snapshot.LastIndexOf('|');
            OS.Check(snapshot.Substring(0,split)==signature,"PS 文档、图层、尺寸或视图已改变");
            CheckWindow();
            return snapshot.Substring(split+1);
        }
        public void At(Point p) {
            CheckWindow();
            OS.Check(OS.MonitorFromPoint(p,0)!=IntPtr.Zero && child!=IntPtr.Zero &&
                     OS.WindowFromPoint(p)==child && OS.GetAncestor(child,2)==hwnd,"目标区域跨窗口或被遮挡");
        }
        public Rectangle Region(Point end) {
            At(end);
            OS.Check(end.X>=Start.X+7 && end.Y>=Start.Y+7,"请先指定左上角，再指定右下角");
            var bounds=Rectangle.FromLTRB(Start.X,Start.Y,end.X+1,end.Y+1);
            for(int j=0;j<=4;j++) for(int i=0;i<=4;i++)
                At(new Point(Start.X+(bounds.Width-1)*i/4,Start.Y+(bounds.Height-1)*j/4));
            return bounds;
        }
    }
}
