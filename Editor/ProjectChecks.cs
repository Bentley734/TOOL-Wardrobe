using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

public partial class ArchiveBrowser {
    internal void SampleProjectEdit(){
        if(loaded?.Slot.Garment!=true)throw new InvalidOperationException("Archive test needs the shop cap.");
        var next=fabrics.Values.First(f=>f.Id!=Preset(loaded.Bytes()));
        Draft(BitConverter.GetBytes(Convert.ToUInt32(next.Id,16)),null);
    }
}
public partial class Studio {
    // --check --projects uses a private directory and never installs anything.
    private void CheckProjects(){
        static void Check(bool ok,string note){if(!ok)throw new InvalidOperationException("Projects · "+note);}
        static void Wait(Func<bool> done){
            if(done())return;
            var loop=new DispatcherFrame();
            var until=DateTime.UtcNow.AddMinutes(3);
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
            timer.Tick+=(_,_)=>{if(done()||DateTime.UtcNow>until)loop.Continue=false;};
            timer.Start();
            try{Dispatcher.PushFrame(loop);}finally{timer.Stop();}
            Check(done(),"Catalog timed out");
        }
        static void Finish(Task task){Wait(()=>task.IsCompleted);task.GetAwaiter().GetResult();}
        var folder=Path.Combine(Scratch,"projects-"+Guid.NewGuid().ToString("N"));
        projectDisk=new ProjectDisk(folder);
        var disk=projectDisk;
        var file=disk.NewPath();
        try{
            var p=rows.Single(p=>p.Key=="3-1080");
            var art=BitmapSource.Create(80,40,96,96,PixelFormats.Bgra32,null,
                Enumerable.Repeat(0xffbb7733u,80*40).ToArray(),80*4);
            art.Freeze();
            var draft=p.Pending=new Draft{Source=art,File="Test drawing.png",Size=68,X=-22,Y=40,Ink=1};
            draft.Preview=Pixels.Fit(p,draft);
            var page=new ProjectItem("World","ttdb_maps_7_7.ttpf#2152","IMAGE","Test drawing.png",
                48,12,-37,3,true){Source=art};
            var test=CaptureProject().Append(page).ToArray();
            Finish(SetProjectQueue(test));
            if(File.Exists(EmbeddedStore.FileIndex(true))){
                Archives.FindGarment("6e1c4d17",true);ArchiveTab.IsChecked=true;
                Wait(()=>!Archives.Working);Archives.SampleProjectEdit();
            }
            foreach(var model in ModelCatalog.All){
                if(Buildings.Inspect(model)!=ModelState.Installed)continue;
                ModelData data;
                try{data=Buildings.Export(model);}catch(IOException){continue;}catch(InvalidDataException){continue;}
                var slot=new PackSlot(model.Key,"3D",model.Title,new[]{model.Business},false,Model:model);
                buildingDrafts[model.Key]=PackImage.Building(slot,data,true);
                break;
            }
            var queue=CaptureProject();
            Check(queue.Length>=2&&queue.SequenceEqual(CaptureProject()),"Stable draft snapshots");
            Finish(StartAutosave(queue));
            Check(File.Exists(disk.Recovery)&&disk.Read(disk.Recovery).Recovery,"Recovery file");
            disk.Write(file,"North coast",false,queue);
            disk.Park();
            var saved=disk.Files().ToArray();
            Check(saved.Length==2&&!File.Exists(disk.Recovery),"Park previous session");
            var view=new ProjectWindow(this,saved,queue,"North coast");
            var screen=(FrameworkElement)view.Content;
            screen.Measure(new Size(780,575));screen.Arrange(new Rect(0,0,780,575));screen.UpdateLayout();
            var image=new RenderTargetBitmap(780,575,96,96,PixelFormats.Pbgra32);
            image.Render(screen);Pixels.Save(image,Path.Combine(Scratch,"Projects.png"));view.Close();
            Finish(SetProjectQueue(Array.Empty<ProjectItem>()));
            Check(CaptureProject().Length==0,"Clean session");
            var doc=disk.Read(file);
            Finish(SetProjectQueue(doc.Items));
            var restored=CaptureProject();
            Check(restored.Length==queue.Length&&p.Pending is {Size:68,X:-22,Y:40,Ink:1},"Wardrobe settings");
            Check(PackImage.Encode(p.Pending!.Preview).SequenceEqual(PackImage.Encode(draft.Preview)),"Wardrobe pixels");
            var world=restored.Single(i=>i.Kind=="World");
            Check(world is {Size:48,X:12,Y:-37,Option:3,Flag:true}&&
                PackImage.Encode(world.Source!).SequenceEqual(PackImage.Encode(art)),"World placement or source pixels");
            foreach(var part in queue.Where(i=>i.Data!=null))
                Check(restored.Single(i=>i.Key==part.Key).Data!.SequenceEqual(part.Data!),"Archive or building change");
            var invalid=doc.Items.Append(page with{Key="ttdb_missing.ttpf#1"}).ToArray();
            bool rejected=false;
            try{Finish(SetProjectQueue(invalid));}catch(IOException){rejected=true;}
            Check(rejected&&CaptureProject().SequenceEqual(restored),"Invalid project replaced current work");
            Finish(SetProjectQueue(Array.Empty<ProjectItem>()));
            Finish(StartAutosave(CaptureProject()));
            Check(!File.Exists(disk.Recovery)&&disk.Files().Count()==2,"Discard affected a saved project");
            File.WriteAllText(Path.Combine(Scratch,"projects-ok.txt"),
                ProjectDoc.Summary(queue)+" · save, recover, park, clean session, restore and invalid target checks passed.");
        }finally{
            if(Directory.Exists(folder)){
                foreach(var path in Directory.EnumerateFiles(folder,"*.vlproject"))File.Delete(path);
                Directory.Delete(folder,false);
            }
        }
    }
}

