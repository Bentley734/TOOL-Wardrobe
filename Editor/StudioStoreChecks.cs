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
    // --check --stores exercises the wardrobe against the local story inventory.
    private void CheckStores(){
        static void Check(bool ok,string message){
            if(!ok)throw new InvalidOperationException("Stores · "+message);
        }
        static void Wait(Func<bool> ready,string stage){
            if(ready())return;
            var frame=new DispatcherFrame();
            var timeout=DateTime.UtcNow.AddMinutes(4);
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
            timer.Tick+=(_,_)=>{if(ready()||DateTime.UtcNow>=timeout)frame.Continue=false;};
            timer.Start();
            try{Dispatcher.PushFrame(frame);}finally{timer.Stop();}
            Check(ready(),stage);
        }
        static void Render(FrameworkElement panel,string name,int width,int height){
            panel.Measure(new Size(width,height));
            panel.Arrange(new Rect(0,0,width,height));
            panel.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            image.Render(panel);
            Pixels.Save(image,Path.Combine(Scratch,name+".png"));
        }

        var load=Stores.EnsureAsync(CancellationToken.None);
        Wait(()=>load.IsCompleted,"Inventory timed out");
        load.GetAwaiter().GetResult();
        Check(Stores.Ready&&Models.IsEnabled,Stores.Error??"Requires shop inventories and a completed 3D catalog");
        var tee=Stores.Find("0a6cb888");
        Check(tee is {Item:"0a6cb888",Price:36}&&tee.Locations.Length==12&&
            tee.Locations.Any(b=>b.Name=="Lost Mines Souvenirs")&&
            tee.Locations.All(b=>b.Coordinates.Length>0),"Vice City tee branches");
        var cap=Stores.Find("1e8b042d");
        Check(cap is {Item:"1e8b042d",Price:7}&&cap.Locations.Length==1&&
            cap.Locations[0].Name=="Bargain World","College cap branch deduplication");
        Check(Stores.Find("6e1c4d17") is {Item:"cb509ee6",Price:39},"Matching retail cap");

        Models.IsChecked=true;
        GarmentType.SelectedItem="Caps";
        Search.Text="Bargain World";
        var college=Library.Items.Cast<Print>().FirstOrDefault(p=>p.Key=="0-290");
        Check(college!=null,"Search by store");
        Library.SelectedItem=college;
        Check(fit?.item=="1e8b042d"&&Buy.Available,"Selected college cap");
        Search.Text="3-854";
        Check(fit?.item=="6e1c4d17"&&Buy.Available,"Selected matching cap");
        // Outfit IDs can also occur in the retail table.
        Buy.Set("6e1c4d17",false);
        Check(!Buy.Available,"Retail result leaked onto an outfit");
        GarmentType.SelectedIndex=0;
        Search.Text="3-1080";
        Check(fit?.item=="0a6cb888"&&Buy.Available,"Selected shop tee");
        Wait(()=>detailReady&&shown!=null&&displayed==revision,"3D tee preview");
        Render((FrameworkElement)Content,"Stores",1330,825);
        var popup=Buy.DetailsPanel;
        popup.Measure(new Size(540,640));
        Check(popup.DesiredSize.Width>0&&popup.DesiredSize.Height>0,"Empty store details");
        Render(popup,"StoreLocations",(int)Math.Ceiling(popup.DesiredSize.Width),(int)Math.Ceiling(popup.DesiredSize.Height));
        var before=(Buy.Caption,Buy.Detail);
        Fits.SelectedItem=Fits.Items.Cast<Look>().Single(g=>g.item=="8a3cfd91"&&g.source=="shop");
        Check(fit?.item=="8a3cfd91"&&Buy.Available&&before!=(Buy.Caption,Buy.Detail)&&
            Stores.Find("8a3cfd91")?.Locations.Single().Name=="Coastal Souvenirs","Stale locations after switching fits");
        Search.Text="3-1080 Lost Mines";
        Check(fit?.source=="shop"&&Stores.Find(fit.item)?.Locations.Any(b=>b.Name=="Lost Mines Souvenirs")==true,
            "Store search did not select a matching garment on the same print");
        Search.Text="absent-store-00000000";
        Check(item==null&&!Buy.Available&&rows.All(p=>p.Pending==null),"Stale selection or leaked edits");
        Archives.FindGarment("6e1c4d17",true);
        ArchiveTab.IsChecked=true;
        Wait(()=>!Archives.Working,"Retail garment inspection");
        Check(Archives.Buy.Available&&Archives.Buy.Detail.Contains("Matching"),"Shop cap missing from color inspector");
        Render((FrameworkElement)Content,"StoreGarment",1330,825);
        Archives.FindGarment("6e1c4d17",false,"packs.rpf@4b07010");
        Wait(()=>!Archives.Working,"Character garment inspection");
        Check(Archives.ActiveRecord is {Shop:false}&&!Archives.Buy.Available,"Outfit and retail cap mixed up");
        var shop=rows.SelectMany(r=>r.Looks).Where(g=>g.source=="shop").Select(g=>g.item).Distinct().ToArray();
        var mapped=shop.Where(id=>Stores.Find(id)!=null).ToArray();
        var matching=mapped.Count(id=>Stores.Find(id)!.Item!=id);
        File.WriteAllText(Path.Combine(Scratch,"stores-ok.txt"),
            $"{mapped.Length} of {shop.Length} unique wardrobe shop items matched ({mapped.Length-matching} direct, {matching} matching retail variants). Store search, fit changes, archives and outfit isolation passed.");
    }
}
