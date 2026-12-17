using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PSPen {
    static class Controls {
        internal const string Usage=@"PSPen 2 | Windows Photoshop
launch | list | info | activate D | new W H NAME [white|transparent] [dpi]
open PATH | duplicate D NAME | close D [discard]
layers D | layer-new D NAME | group-new D NAME
layer D L select|show|hide|rename NAME|duplicate NAME|opacity PCT|blend MODE
layer D L move-before ID|move-after ID|into GROUP|translate DX DY|delete confirm|merge-down BELOW
brush [SIZE [HARDNESS [SPACING]]] | tool [brush|TOOL_ID] | color [RRGGBB] | sample D X Y
fill D L RRGGBB | filter D L blur RADIUS|sharpen|median RADIUS
adjust D L brightness BRIGHTNESS CONTRAST|hsl H S L|levels BLACK WHITE GAMMA|invert|desaturate
history D | undo D [N] | redo D [N]
preview D [FILE.png] [MAX_EDGE] | save D FILE.psd | export D FILE.png|FILE.jpg [QUALITY]
check PLAN | draw PLAN D L brush|taper|mouse|hybrid | run PLAN pen|mouse LEFT TOP W H [tempo]
D = document ID, L = layer ID. Use list / info first. New paths only.";
        static readonly string[] verbs = ("launch list info activate new open duplicate close layers layer-new group-new "+
            "layer brush tool color sample fill filter adjust history undo redo preview save export").Split(' ');
        internal static string Literal(string[] args) {
            // Escaped data literal only. No evaluated paths, layer names or script arguments.
            return Photoshop.Json(args).Replace("\u2028","\\u2028").Replace("\u2029","\\u2029");
        }
        internal static string Output(string path,string verb) {
            var full=Path.GetFullPath(path);
            var ext=Path.GetExtension(full).ToLowerInvariant();
            OS.Check(verb=="save"?ext==".psd":ext==".png" || (verb=="export" && (ext==".jpg"||ext==".jpeg")),"输出格式不匹配");
            OS.Check(!File.Exists(full) && !Directory.Exists(full),"输出已存在，请改用新文件名");
            OS.Check(Directory.Exists(Path.GetDirectoryName(full)),"输出目录不存在");
            return full;
        }
        internal static void Execute(string[] args) {
            string verb=args[0],path=null;
            OS.Check(Array.IndexOf(verbs,verb)>=0,"不支持的命令，请运行 help");
            bool sample=verb=="sample";
            if(verb=="preview" && args.Length==2)
                Array.Resize(ref args,3);
            if(sample || (verb=="preview" && args.Length==3 && args[2]==null)) {
                path=Path.Combine(Path.GetTempPath(),"PSPen-"+Guid.NewGuid().ToString("N")+".png");
                if(sample) {
                    OS.Check(args.Length==4,"sample D X Y");
                    Array.Resize(ref args,5);
                    args[4]=path;
                } else args[2]=path;
            }
            if(verb=="open") {
                OS.Check(args.Length==2 && File.Exists(args[1]),"open 需要已有文件");
                args[1]=Path.GetFullPath(args[1]);
            }
            if(verb=="save" || verb=="export" || verb=="preview"){
                OS.Check(args.Length>=3,"缺少输出路径");
                path=args[2]=Output(args[2],verb);
            }
            string script;
            using(var r=new StreamReader(typeof(Controls).Assembly.GetManifestResourceStream("Controls.jsx"),Encoding.UTF8))
                script=r.ReadToEnd();
            try {
                string raw;
                using(var ps=new Photoshop(verb=="launch")) raw=ps.Js("var argv="+Literal(args)+";\n"+script);
                var data=new JavaScriptSerializer{MaxJsonLength=16000000}.Deserialize<Dictionary<string,object>>(raw);
                OS.Check(data!=null && data.ContainsKey("ok"),"Photoshop 未返回有效结果");
                if(!(bool)data["ok"]) throw new InvalidOperationException(Convert.ToString(data["error"]));
                if(path!=null) {
                    var file=new FileInfo(path);
                    OS.Check(file.Exists && file.Length>0,"Photoshop 未写出文件");
                    if(sample) {
                        using(var bmp=new Bitmap(path)){
                            var rgb=bmp.GetPixel(0,0);
                            data["color"]=String.Format("{0:X2}{1:X2}{2:X2}",rgb.R,rgb.G,rgb.B);
                            data["alpha"]=rgb.A;
                        }
                    } else {data["path"]=path; data["bytes"]=file.Length;}
                }
                Console.WriteLine(Photoshop.Json(data));
            } finally {
                if(sample && path!=null && File.Exists(path))File.Delete(path);
            }
        }
    }
}
