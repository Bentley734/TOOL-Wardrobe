using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

public partial class Studio {
    // --check --mods only creates disposable library entries. Exercise
    // validation and overlap rules without invoking a live installer.
    private void CheckMods(){
        static void Check(bool ok,string text){
            if(!ok)throw new IOException("Mod manager · "+text);
        }
        static void Render(FrameworkElement target,string path,int w,int h){
            target.Measure(new Size(w,h));target.Arrange(new Rect(0,0,w,h));target.UpdateLayout();
            var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            image.Render(target);Pixels.Save(image,Path.Combine(Scratch,path+".png"));
        }
        Render((FrameworkElement)Content,"Studio116",1340,850);
        Render((FrameworkElement)Content,"StudioNarrow116",1130,690);
        BusinessTab.IsChecked=true;
        var frame=new DispatcherFrame();
        var limit=DateTime.UtcNow.AddMinutes(2);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
        timer.Tick+=(_,_)=>{if(worldReady&&World.PackReady||DateTime.UtcNow>=limit)frame.Continue=false;};
        timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
        Check(worldReady&&World.PackReady,"Catalog timeout");
        var slots=PackCatalog("Taco Bomb").Values.Where(s=>s.World?.CounterScreen==true).Take(3).ToArray();
        Check(slots.Length>=2,"Expected menu boards");
        var images=slots.Select(s=>{
            var t=s.World!;
            var canvas=new RenderTargetBitmap(t.W,t.H,96,96,PixelFormats.Pbgra32);
            var v=new DrawingVisual();
            using(var g=v.RenderOpen())g.DrawRectangle(Brushes.Green,null,new Rect(0,0,t.W,t.H));
            canvas.Render(v);canvas.Freeze();
            return new PackImage(s,t.W,t.H,"IMAGE",false,PackImage.Encode(canvas));
        }).ToArray();
        var dir=Directory.CreateDirectory(Path.Combine(Scratch,"Library-"+Guid.NewGuid().ToString("N"))).FullName;
        var disk=new ModLibrary(Path.Combine(dir,"Mods"));
        var file=Path.Combine(dir,"Restaurant boards.zip");
        BusinessArchive.Write(file,"Taco Bomb",images);
        var (title,items,hash)=ReadMod(file).GetAwaiter().GetResult();
        var one=disk.Add(file,title,hash,items);
        var second=Path.Combine(dir,"Single menu board.zip");
        File.Copy(file,second);
        var two=disk.Add(second,title,hash,items.Take(1).ToArray());
        Check(!two.Conflicts(disk.Read()).Any(),"Disabled entry claimed ownership");
        foreach(var t in one.Targets)one.Active[t.Key]=new ModReceipt("STOCK","QA");
        disk.Save(one);
        Check(two.Conflicts(disk.Read()).Count()==1,"Collision missing");
        Check(ReadMod(disk.Zip(two.Id),two).GetAwaiter().GetResult().Images.Length==1,"Selected subset lost");
        var dialog=new ModWindow(this,disk);
        Render((FrameworkElement)dialog.Content,"Mods",938,638);
        dialog.Mods.SelectedItem=dialog.Mods.Items.Cast<ModEntry>().First(x=>x.Id==two.Id);
        Check(!dialog.Toggle.IsEnabled,"Conflicting enable available");
        Render((FrameworkElement)dialog.Content,"ModConflict",938,638);
        dialog.Close();
        bool rejected=false;
        try{disk.Uninstall(one);}catch(InvalidOperationException){rejected=true;}
        Check(rejected,"Active entry removed");
        one.Active.Clear();disk.Save(one);
        disk.Uninstall(one);disk.Uninstall(two);
        Check(disk.Read().Length==0&&File.Exists(file)&&File.Exists(second),"Source ZIP lost on uninstall");
        var extra=Environment.GetCommandLineArgs().SkipWhile(a=>a!="--sample").Skip(1).FirstOrDefault();
        if(extra!=null){
            var sample=ReadMod(extra).GetAwaiter().GetResult();
            Check(sample.Images.Length>0,"Empty sample");
            File.WriteAllText(Path.Combine(Scratch,"mod-sample.txt"),$"{sample.Images.Length} validated assets ({Breakdown(sample.Images)}).");
        }
        File.WriteAllText(Path.Combine(Scratch,"mods-ok.txt"),"ZIP validation, selected subsets, collision blocking and uninstall passed.");
    }
}
