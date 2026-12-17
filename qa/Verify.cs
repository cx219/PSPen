using System;
using System.Collections.Generic;
using System.Drawing;
namespace PSPen {
 static class Verify {
    static int Main(string[] args){
        int errors=0;
        foreach(string name in args)using(Bitmap b=new Bitmap(name+".png")){
            if(name=="pressure"){
              int[] widths=new int[3];int i=0;
              foreach(int x in new[]{120,400,680}){
                for(int y=250;y<=350;y++)if(b.GetPixel(x,y).R<150)widths[i]++;
                i++;
              }
              Console.WriteLine("pressure widths: "+string.Join(",",widths));
              if(widths[0]<1||widths[2]<1||widths[1]<2*Math.Max(widths[0],widths[2]))errors++;
              continue;
            }
            var paths=Plan.Read("stress.json").Prepare(new Rectangle(0,0,b.Width,b.Height),1);
            var allowed = new bool[b.Width,b.Height];var ink=new bool[b.Width,b.Height];
            int stray=0,missing=0,components=0,ends=0,n=0;
            foreach(Move path in paths) {
              foreach(var q in path.Samples) {
                var p=q.At; bool found=false;
                for(int dx=-13;dx<=13;dx++)for(int dy=-13;dy<=13;dy++){
                    int dd=dx*dx+dy*dy;
                    if(dd<=169)allowed[p.X+dx,p.Y+dy]=true;
                    if(!found && dd<=16 && b.GetPixel(p.X+dx,p.Y+dy).R<150)found=true;
                }
                if(!found)missing++;
                if((p==path.Samples[0].At||p==path.Samples[path.Samples.Count-1].At)&&!found)ends++;
                n++;
              }
            }
            for(int x=0;x<b.Width;x++)for(int y=0;y<b.Height;y++)if(b.GetPixel(x,y).R<150){
              ink[x,y]=true;if(!allowed[x,y])stray++;
            }
            var stack=new Stack<Point>();
            for(int x=0;x<b.Width;x++)for(int y=0;y<b.Height;y++){
                if(!ink[x,y])continue;
                components++;stack.Push(new Point(x,y));ink[x,y]=false;
                while(stack.Count>0){
                    Point p=stack.Pop();
                    for(int i=Math.Max(p.X-1,0);i<=Math.Min(p.X+1,b.Width-1);i++)
                    for(int j=Math.Max(p.Y-1,0);j<=Math.Min(p.Y+1,b.Height-1);j++)
                       if(ink[i,j]){stack.Push(new Point(i,j));ink[i,j]=false;}
                }
            }
            bool good=components==paths.Count && stray==0 && missing==0 && ends==0;
            Console.WriteLine("{0}: components={1}, stray={2}, missed={3}/{4}, missedEnds={5}, pass={6}",name,components,stray,missing,n,ends,good);
            if(good==(name=="before"))errors++;
        }
        return errors;
    }
 }
}
