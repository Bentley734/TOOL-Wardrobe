using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

public partial class Studio {
    // --check --links uses local originals. Never apply or restore a pack here.
    internal void CheckLinks(){
        var folder=Path.Combine(Packs.Editor,"Preview");
        void Wait(Func<bool> ready){
            if(ready())return;
            var frame=new DispatcherFrame();
            var limit=DateTime.UtcNow.AddMinutes(3);
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(30)};
            timer.Tick+=(_,_)=>{if(ready()||DateTime.UtcNow>=limit)frame.Continue=false;};
            timer.Start();
            try{Dispatcher.PushFrame(frame);}finally{timer.Stop();}
            if(!ready())throw new IOException("Linked texture lookup timed out.");
        }
        void Render(FrameworkElement panel,string name,int w,int h){
            panel.Measure(new Size(w,h));panel.Arrange(new Rect(0,0,w,h));panel.UpdateLayout();
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(panel);Pixels.Save(bmp,Path.Combine(folder,name+".png"));
        }
        WorldTab.IsChecked=true;
        World.TestRelated(this,Wait,Render);
        WardrobeTab.IsChecked=true;
    }
}

public partial class WorldBrowser {
    internal void TestRelated(Studio owner,Action<Func<bool>> wait,Action<FrameworkElement,string,int,int> renderShot){
        void Check(bool ok,string text){
            if(!ok)throw new IOException("Linked textures · "+text);
        }
        wait(()=>PackReady&&current!=null&&!searching);
        Check(Drafts==0,"Expected an empty queue.");
        var page=lib.Textures.Single(t=>t.Key=="ttdb_maps_3_7.ttpf#14077");
        var far=lib.Textures.Single(t=>t.Key=="ttdb_maps_3_7.ttpf#11282");
        OpenFabric(page);
        wait(()=>!searching&&selected==page&&current!=null&&preview!=null&&Tiles.Items.Cast<Card>().All(c=>c.Thumb!=null));
        Check(BrowseLinks.IsEnabled,"Linked textures unavailable");
        drafts.Add(page.Key,new WorldDraft{Source=original,Mode=3,Scale=77,X=-28,Y=17,File="Test overlay"});
        BindDraft(true);
        renderShot((FrameworkElement)owner.Content,"LinksBrowser",1290,800);
        var links=RelatedDialog(owner);
        var load=links.DiscoverForTest();
        wait(()=>load.IsCompleted);
        load.GetAwaiter().GetResult();
        links.PickForTest(far,false);
        wait(()=>links.After.Source!=null);
        renderShot((FrameworkElement)links.Content,"LinkedTextures",960,620);
        var changes=links.Copies();
        Check(changes.Count==1&&changes.ContainsKey(far.Key),"Unexpected targets");
        links.Close();
        QueueLinked(changes);
        wait(()=>!searching&&selected==page&&current!=null&&preview!=null);
        Check(Drafts==2&&CanApplyAll&&!ReferenceEquals(Draft,drafts[far.Key])&&drafts[far.Key] is {Mode:3,Scale:77,X:-28,Y:17},
            "Linked placement settings missing");
        drafts[far.Key].Scale=44;
        Check(Draft!.Scale==77,"Dependent draft objects");
        var locked=RelatedDialog(owner);
        var read=locked.DiscoverForTest();
        wait(()=>read.IsCompleted);
        read.GetAwaiter().GetResult();
        locked.PickForTest(far,true);locked.Close();
        bool rejected=false;
        try{QueueLinked(changes);}catch(InvalidOperationException){rejected=true;}
        Check(rejected&&drafts[far.Key].Scale==44,"Existing draft was overwritten.");
        var exact=lib.Textures.FirstOrDefault(t=>t.Key=="ttdb_interiors_0_3.ttpf#705");
        if(exact!=null&&lib.Textures.Any(t=>t.Key=="ttdb_maps_4_7.ttpf#2272"))
            Check(TextureRelations.Find(lib,exact,CancellationToken.None)
                .Any(m=>m.Target.Key=="ttdb_maps_4_7.ttpf#2272"&&m.Link==TextureRelations.Kind.Resource),"Shared cross-pack key");
        Check(!TextureRelations.Compatible(page,far with{W=512})&&!TextureRelations.Compatible(page,far with{Dx=83}),"Incompatible layouts");
        drafts.Remove(far.Key);drafts.Remove(page.Key);
        BindDraft(true);
        Check(Drafts==0,"Drafts left after checks");
    }
}

public partial class WorldLinks {
    internal System.Threading.Tasks.Task DiscoverForTest()=>Discover();
    internal void PickForTest(WorldTexture target,bool locked){
        var pick=choices.Single(c=>c.Texture==target);
        if(pick.Link.Link!=TextureRelations.Kind.Distance||pick.CanCopy==locked||!pick.Similar)
            throw new IOException("Distant copy could not be confirmed. "+pick.Status+" "+Summary.Text);
        if(choices.Any(c=>c.Chosen))throw new IOException("An unrequested copy was selected.");
        Results.SelectedItem=pick;
        pick.Chosen=true;
        if(Queue.IsEnabled==locked||pick.Chosen==locked)throw new IOException("Invalid linked draft selection.");
    }
}
