using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Atelier;

public partial class Studio {
    private void CheckOriginal(){
        var print=item!;
        var current=(print.Pending,trial,fit,Before.IsChecked,past.Count,future.Count);
        var folder=Directory.CreateDirectory(Path.Combine(Scratch,"Source checks")).FullName;
        string editable=Path.Combine(folder,OriginalName(print));
        string raw=Path.Combine(folder,print.Key+"-raw.png");
        var selected=fit;
        System.Threading.Tasks.Task.Run(()=>{
            WriteOriginal(print,selected,raw,true);
            WriteOriginal(print,selected,editable,false);
        }).GetAwaiter().GetResult();
        byte[] ReadPage(string file){
            var page=Pixels.Load(file);
            if(page.PixelWidth!=print.W||page.PixelHeight!=print.H)throw new Exception("Cropped original");
            var bytes=new byte[4*print.W*print.H];
            new FormatConvertedBitmap(page,PixelFormats.Bgra32,null,0).CopyPixels(bytes,print.W*4,0);
            return bytes;
        }
        // Compare all four channels with the untrimmed original used by the model.
        Packs.Run("editor-canvas",folder,print.N.ToString(),print.K.ToString());
        var stock=ReadPage(Path.Combine(folder,print.Key+"-stock.png"));
        if(!ReadPage(raw).SequenceEqual(stock))throw new Exception("Source differs from stock");
        var result=ReadPage(editable);
        if(print.Dx!=98&&!result.SequenceEqual(stock))throw new Exception("Color print was tinted");
        if(print.Dx==98){
            if(result.SequenceEqual(stock))throw new Exception("Unresolved ink mask");
            if(selected==null){
                for(int i=0;i<result.Length;i+=4)
                    if(result[i+3]!=stock[i+3]||result[i+3]>0&&(result[i]!=255||result[i+1]!=255||result[i+2]!=255))
                        throw new Exception("White ink or alpha mismatch");
            }
        }
        if(!Pixels.Visible(LoadDraft(editable).Preview))throw new Exception("Reimport failed");
        if(current!=(print.Pending,trial,fit,Before.IsChecked,past.Count,future.Count))
            throw new Exception("Saving an original changed the editor");
    }

    private void Test(){
        void Require(bool ok,string reason){if(!ok)throw new Exception(reason);}
        void WaitFor(Func<bool> done,string why){
            if(done())return;
            var frame=new DispatcherFrame();
            var watcher=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
            var limit=DateTime.UtcNow.AddSeconds(18);
            watcher.Tick+=(_,_)=>{if(done()||DateTime.UtcNow>limit)frame.Continue=false;};
            watcher.Start();Dispatcher.PushFrame(frame);watcher.Stop();
            Require(done(),why+"  "+reason+" "+Status.Text);
        }
        void Finish(){
            WaitFor(()=>model!=null&&shown!=null&&displayed==revision&&view!="Print"&&detailReady,"Model "+item?.Key);
            Require(shown!.SurfacePixels>1200,"Empty silhouette");
            File.AppendAllText(Path.Combine(Scratch,"frames.txt"),$"{item!.Key}  {fit!.item}  {fit.Title}  {view}   {shown.InkPixels} / {shown.SurfacePixels}\n");
        }
        File.WriteAllText(Path.Combine(Scratch,"frames.txt"),"");
        var startup=VerifyLive();
        WaitFor(()=>startup.IsCompleted,"Read game files");
        Require(verified,"Startup and background preview");
        Finish();
        Require(rows.All(p=>!p.Label.StartsWith("Print ")),"A label is missing");
        var root=(FrameworkElement)Content;
        void Render(string name,int width,int height){
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            image.Render(root);Pixels.Save(image,Path.Combine(Scratch,name+".png"));
        }
        Require(rows.Count(p=>!p.RawPage)==2511&&rows.Count==6929&&rows.Select(p=>p.Key).Distinct().Count()==6929,"Incomplete record set");
        Require(rows.Count(p=>p.RawPage&&p.Dx==83)==784&&rows.Count(p=>p.RawPage&&p.W==4&&p.H==4)==11,"Missing normal or small textures");
        Require(rows.Where(p=>p.RawPage).All(p=>!p.CanExtend&&p.Area(false)==new Int32Rect(0,0,p.W,p.H)),"Unexpected raw page clipping");
        Require(rows.All(p=>(p.RawPage||File.Exists(Packs.Thumb(p.Key,false)))&&File.Exists(Packs.Thumb(p.Key,true))),"Missing preview");
        Require(rows.Count(r=>r.Looks.Length>0)>=1284,"Unexpected mapping count "+Library.Items.Count);
        Require(item!.Key=="3-1080"&&fit!.item=="0a6cb888"&&shown!.InkPixels>30,"Red shirt missing");
        if(Environment.GetCommandLineArgs().Contains("--business")){
            Search.Text="Taco Bomb employee hat";
            Require(Library.Items.Cast<Print>().First().Key=="0-1461","Employee cap search");
            Search.Text="Taco Bomb";
            Require(Library.Items.Cast<Print>().First().Key=="0-1461","Staff first in search");
            BusinessTab.IsChecked=true;
            WaitFor(()=>worldReady,"Business index");
            BrandQuery.Text="Taco Bell";StaffOnly.IsChecked=true;
            var shop=companies["Taco Bomb"];
            Require(BrandList.SelectedItem==shop&&shop.Maps.Count==39&&shop.Maps.Count(t=>t.CounterScreen)==6,"Directory alias and world links");
            SitesOnly.IsChecked=true;
            BrandQuery.Text="Burrito Binge";
            Require(BrandList.SelectedItem==shop,"Counter menu search");
            Render("CounterDirectory",1330,825);
            Require(shop.Fabrics.Count==3&&companies.Values.Sum(c=>c.Fabrics.Count)==288,"Employee fabrics");
            Require(companies.Values.SelectMany(c=>c.Garments).Where(x=>x.Employee).Select(u=>u.Print.Key).Distinct().Count()==374,"Staff print coverage");
            BrandQuery.Clear();AnyBrand.IsChecked=true;
            CheckBusinessNavigation();
            Require(companies.Values.SelectMany(c=>c.Garments).Where(u=>u.Employee).All(u=>u.Print.BW>0&&u.Print.BH>0),"All uniforms have edit bounds");
            var links=companies.Values.SelectMany(c=>c.Garments).Where(u=>u.Employee).ToList();
            var coverage=$"{rows.Count} prints, {rows.Count(p=>p.Looks.Length>0)} with models, {rows.Sum(p=>p.Looks.Length)} placements. {links.Count} staff links, {links.Count(u=>u.Model==null)} flat. {companies.Values.SelectMany(c=>c.Fabrics).Select(f=>f.Texture.Key).Distinct().Count()} fabrics.";
            File.WriteAllText(Path.Combine(Scratch,"coverage.txt"),coverage);
            Render("Businesses",1330,825);
            Render("BusinessesSmall",1010,630);
            var hat=shop.Garments.Single(u=>u.Print.Key=="0-1461");
            Require(hat.Print.Looks.Length>=2&&hat.Items.All(x=>hat.Print.Looks.Any(l=>l.item==x)),"Both employees");
            OpenUniform(hat);Finish();
            Require(item==hat.Print&&shown!.InkPixels>100&&Before.IsChecked==true&&fit?.source!="shop","Staff cap preview");
            Render("StaffHat",1330,825);
            if(ShopCapFile()!=null){
                ToolClick(this,new RoutedEventArgs());Finish();
                Require(item!.Pending!=null&&shown!.InkPixels>100&&After.IsChecked==true,"Copy cap artwork");
                Pixels.Save(item.Pending!.Preview,Path.Combine(Scratch,"staffcap-placement.png"));
                Render("StaffLogo",1330,825);
                Fits.SelectedIndex=1;Finish();Require(shown!.InkPixels>100,"Other staff cap");
                Render("StaffLogo2",1010,630);
                DiscardClick(this,new RoutedEventArgs());Finish();
            }
            foreach(var key in new[]{"2-1078","2-631","3-144","1-272"}){
                BusinessTab.IsChecked=true;
                OpenUniform(shop.Garments.Single(u=>u.Print.Key==key));
                Require(item?.Key==key,"Outfit deep link "+key);
                if(key=="2-1078")Require(fit!=null&&fit.layers.Any(l=>l.Estimated),"Polo chest placement");
                if(fit!=null){Finish();Require(shown!.InkPixels>0,"Outfit ink "+key);}
                else WaitFor(()=>view=="Print"&&detailReady,"Flat print "+key);
                Render("Staff"+key,1280,820);
            }
            BusinessTab.IsChecked=true;StaffOnly.IsChecked=true;BrandQuery.Text="Burger Shot";
            Render("Burgers",1250,780);
            File.WriteAllText(Path.Combine(Scratch,"directory-ok.txt"),$"{companies.Count} businesses and groups. {companies.Values.Count(c=>c.Staff>0||c.Fabrics.Count>0)} staff groups. {companies.Values.Sum(c=>c.Maps.Count)} world assets.");
            WardrobeTab.IsChecked=true;
            if(Environment.GetCommandLineArgs().Contains("--business-only"))return;
            past.Clear();future.Clear();block=true;Models.IsChecked=true;Search.Clear();After.IsChecked=true;block=false;Populate(rows.First());Finish();
        }
        var icon=new IconBitmapDecoder(new Uri(Path.Combine(Packs.Editor,"ViceLineStudio.ico")),BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        string sample=Path.Combine(Scratch,"ViceLineStudio.png");
        Pixels.Save(icon.Frames.OrderByDescending(b=>b.PixelWidth).First(),sample);
        CheckGarments(Finish,name=>Render(name,1330,825),sample);
        Render("Studio",1330,825);
        Before.IsChecked=true;Finish();Render("OriginalTee",1330,825);
        After.IsChecked=true;
        Search.Text="cap";Require(Library.Items.Count>=2,"Cap filter");Library.SelectedItem=rows.Single(r=>r.Key=="3-854");
        Finish();Require(fit!.item=="6e1c4d17"&&shown!.InkPixels>30,"Cap preview");
        Render("Cap",1100,705);
        camera=new Camera(-.53f,.28f,1.29f,.025f,0);DrawSurface();Finish();
        Require(shown!.InkPixels>0,"Rotated cap print");Render("CapAngle",1360,850);
        FindInk(this,new RoutedEventArgs());Finish();Require(camera.Scale==1,"Reset camera");
        string Fingerprint(){
            var bmp=shown!.Image;var data=new byte[bmp.PixelWidth*bmp.PixelHeight*4];
            bmp.CopyPixels(data,4*bmp.PixelWidth,0);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
        }
        Require(model!.Aligned>0,"Black cap seam did not align");
        camera=camera with {Scale=1.64f};DrawSurface();Finish();Render("Aligned",1330,825);
        Before.IsChecked=true;Finish();Render("AlignedOriginal",1330,825);
        After.IsChecked=true;
        Search.Text="0-290";Library.SelectedItem=rows.Single(r=>r.Key=="0-290");Finish();
        var letters=item;var crest=rows.Single(r=>r.Key=="3-1376");
        Require(fit!.Partner==crest.Key&&LayerList.Children.Count==2&&model!.Styled,"Missing detailed cap pair");
        camera=camera with {Scale=1.48f};DrawSurface();Finish();
        var heldCamera=camera;var heldModel=model;
        Render("Layers",1330,825);var both=Fingerprint();
        SetFolder(Path.Combine(Packs.Root,"Artwork"),false);
        Require(artwork.Length>0,"Missing local artwork");
        NextArt.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Finish();
        Require(artIndex==0&&trial!=null&&Fingerprint()!=both&&heldCamera==camera,"First folder image");
        CheckOriginal();
        PrevArt.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Finish();
        Require(artIndex==artwork.Length-1&&letters.Pending==null&&crest.Pending==null,"Folder wrap leaked into queue");
        artIndex=Array.FindIndex(artwork,p=>p.Contains("TLCT376"));
        CycleArtwork(0);Finish();Render("Artwork",1380,920);
        var trialFrame=Fingerprint();CancelTrial();Finish();Require(Fingerprint()==both,"Cancel folder image changed preview");
        OpenArt(this,new RoutedEventArgs());UseArt.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Finish();
        Require(letters.Pending!=null&&trial==null&&crest.Pending==null&&Fingerprint()==trialFrame,"Use image changed preview");
        var firstDraft=letters.Pending;
        CycleArtwork(1);CancelTrial();Finish();Require(ReferenceEquals(firstDraft,letters.Pending)&&trialFrame==Fingerprint(),"Trial replaced an existing draft");
        Travel(false);Finish();Require(letters.Pending==null&&Fingerprint()==both,"Undo artwork");
        if(state.Changes.Count>0){
            // User installations may intentionally contain blank prints.
            // Do not assume the factory collection for the older fixture checks.
            var count=artwork.Length;
            SetFolder(Path.Combine(Packs.Root,"TOOL-Logos","SVG"),false);
            Require(artwork.Length==9,"Missing vector samples");
            foreach(string file in artwork)Require(Pixels.Visible(LoadDraft(file).Preview),"SVG conversion "+Path.GetFileName(file));
            CycleArtwork(1);Finish();
            Require(trial!=null&&trial.File.EndsWith(".svg",StringComparison.OrdinalIgnoreCase),"Vector preview");
            UseArtClick(this,new RoutedEventArgs());Finish();
            Require(letters.Pending!=null&&crest.Pending==null,"SVG layer queue");
            Travel(false);Finish();Require(Fingerprint()==both,"SVG undo");
            SetFolder(Path.Combine(Packs.Root,"Artwork"),false);
            foreach(string file in artwork)Require(Pixels.Visible(LoadDraft(file).Preview),"Unreadable "+Path.GetFileName(file));
            Require(!rows.Any(r=>r.Pending!=null)&&trial==null,"Folder check left a draft");
            File.WriteAllText(Path.Combine(Scratch,"ok.txt"),$"Passed {DateTime.Now}. {count} folder images and 9 SVGs validated. Undo restored the installed print.");
            return;
        }
        Require(Keys(fit).All(id=>rows.Any(r=>r.Key==id&&r.Looks.Length==1)),"Unexpected shared cap ID");
        var layered=rows.SelectMany(p=>p.Looks).Where(g=>g.Partner!=null).GroupBy(g=>(g.item,g.drawable)).ToArray();
        Require(layered.All(group=>group.Count()==2&&group.All(g=>ReferenceEquals(g.All,group.First().All)&&group.Any(other=>other.Key==g.Partner))),"Layer is not editable on its own garment");
        File.WriteAllText(Path.Combine(Scratch,"pairs.txt"),$"{layered.Length} two-print garments, {layered.Count(g=>g.First().slot=="Hats")} hats.");

        ToggleVisibility(crest.Key);Finish();var right=Fingerprint();Render("Lettering",1330,825);
        Require(both!=right&&shown!.InkPixels>0&&rows.All(p=>p.Pending==null),"Crest eye affected lettering or queue");
        EditLayer(crest.Key);Finish();
        Require(item==crest&&fit!.item=="1e8b042d"&&model==heldModel&&heldCamera==camera&&shown!.InkPixels==0&&Fingerprint()==right,"Layer jump lost the cap, camera or eye state");
        HideLayers(this,new RoutedEventArgs());Finish();var bare=Fingerprint();
        Require(bare!=right&&shown!.InkPixels==0,"Hidden layers still visible");
        Render("Bare",1330,825);
        Before.IsChecked=true;Finish();Require(Fingerprint()==bare,"Stock artwork remained on bare preview");
        ToggleVisibility(crest.Key);Finish();var originalCrest=Fingerprint();
        Require(bare!=originalCrest&&shown!.InkPixels>0,"Original crest not visible");
        Render("Crest",1330,825);
        ShowLayers(this,new RoutedEventArgs());Finish();Render("LayersOriginal",1330,825);
        Require(Fingerprint()!=originalCrest&&hidden.Count==0,"Original lettering missing");
        After.IsChecked=true;Finish();Require(Fingerprint()==both,"Show all did not restore both prints");
        ToggleVisibility(letters.Key);Finish();var left=Fingerprint();
        Require(new[]{bare,right,left,both}.Distinct().Count()==4,"Missing visibility combination");
        Travel(false);Finish();Require(Fingerprint()==both,"Undo eye");
        Travel(true);Finish();Require(Fingerprint()==left,"Redo eye");
        ShowLayers(this,new RoutedEventArgs());Finish();
        past.Clear();future.Clear();HistoryButtons();
        ImportFile(Packs.Tool("Assets/Blue.png"));Finish();
        Require(crest.Pending?.Mode=="IMAGE"&&letters.Pending==null&&UndoEdit.IsEnabled,"Crest edit leaked");
        var crestEdit=Fingerprint();
        EditLayer(letters.Key);Finish();Require(crestEdit==Fingerprint()&&camera==heldCamera,"Selection changed print geometry");
        Blank.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Finish();
        Require(crest.Pending?.Mode=="IMAGE"&&letters.Pending?.Mode=="HIDE"&&shown!.InkPixels==0&&Fingerprint()!=crestEdit,"Blank affected other layer");
        Render("Blank",1330,825);
        EditLayer(crest.Key);BlankClick(this,new RoutedEventArgs());Finish();
        Require(Fingerprint()==bare&&crest.Pending?.Mode=="HIDE"&&letters.Pending?.Mode=="HIDE","Both blanks should leave clean fabric");
        UndoEdit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Finish();
        Require(crest.Pending?.Mode=="IMAGE"&&letters.Pending?.Mode=="HIDE","Undo blank on crest");
        Travel(false);Finish();Require(letters.Pending==null&&crest.Pending!=null&&Fingerprint()==crestEdit,"Undo affected other print");
        RedoEdit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Finish();Require(letters.Pending?.Mode=="HIDE"&&crest.Pending!=null,"Redo blank");
        Travel(false);Travel(false);Finish();Require(item==crest&&crest.Pending==null&&Fingerprint()==both,"Undo across layers");
        ImportFile(Packs.Tool("Assets/2006.webp"));Require(!RedoEdit.IsEnabled,"New edit kept stale redo");
        EditLayer(letters.Key);ImportFile(Packs.Tool("Assets/Blue.png"));
        Scale.Value=60;PanX.Value=-70;Flush();Finish();
        var custom=Fingerprint();
        Require(letters.Pending?.X==-70&&crest.Pending?.Mode=="IMAGE","Two independent replacements");
        Travel(false);Require(letters.Pending?.X==0&&letters.Pending.Size==60,"Placement undo lost scale");
        Travel(true);Finish();Require(Fingerprint()==custom,"Redo placement changed artwork");
        var layout=Pixels.FromCanvas(letters.Pending!.Preview);
        Require(Math.Abs(layout.Size-60)<2&&Math.Abs(layout.X+70)<2,"Custom canvas recovery");
        FitClick(this,new RoutedEventArgs());Require(letters.Pending.Size==100&&letters.Pending.X==0,"Center and fit");
        Travel(false);Finish();Require(Fingerprint()==custom,"Center and fit undo");
        Queue.IsChecked=true;Require(Library.Items.Count==2,"No paired prints in queue");
        DiscardClick(this,new RoutedEventArgs());Require(Library.Items.Count==1,"Discard one");
        Travel(false);Finish();Require(item==letters&&Library.Items.Count==2&&Fingerprint()==custom,"Undo discarded layer");
        DiscardClick(this,new RoutedEventArgs());DiscardClick(this,new RoutedEventArgs());
        Require(Library.Items.Count==0&&rows.All(p=>p.Pending==null),"Discard both");
        Travel(false);Finish();Require(item==crest&&Library.Items.Count==1,"Undo in empty queue");
        Travel(true);Require(item==null&&Library.Items.Count==0,"Redo discard in queue");
        past.Clear();future.Clear();HistoryButtons();
        Models.IsChecked=true;Search.Clear();Library.SelectedItem=rows.Single(r=>r.Key=="2-54");Finish();
        Require(fit!.Partner=="2-982","Missing linked layer");
        Render("Linked",1270,800);EditLayer(fit!.Partner!);Finish();
        Require(item!.Key=="2-982"&&fit!.item=="afb23555","Linked jump");
        Library.SelectedItem=rows.Single(r=>r.Key=="3-1080");Finish();
        ImportFile(Packs.Tool("Assets/Blue.png"));Require(item!.Pending?.Mode=="IMAGE","Custom image");
        Scale.Value=68;PanX.Value=55;PanY.Value=-50;Flush();
        Require(item.Pending!.Preview.PixelWidth==item.BW&&item.Pending.Preview.PixelHeight==item.BH,"Texture dimensions");
        Pixels.Save(item.Pending.Preview,Path.Combine(Scratch,"test.png"));
        var d=Pixels.Trim(item.Pending.Preview);
        Require(d.PixelHeight<=item.BH*.68+3,"Overflows");
        Finish();Require(shown!.InkPixels>20,"Custom print did not map");Render("Edit",1280,840);
        WhiteInk.IsChecked=true;Flush();Require(item.Pending.Ink==1,"Ink selection");
        Travel(false);Require(item.Pending.Ink==0&&ColorInk.IsChecked==true,"Undo ink");
        Travel(true);Require(item.Pending.Ink==1&&WhiteInk.IsChecked==true,"Redo ink");
        StockClick(this,new RoutedEventArgs());Require(item.Pending?.Mode=="STOCK","Stock change");
        Travel(false);Require(item.Pending?.Mode=="IMAGE"&&item.Pending.Ink==1,"Undo stock change");
        Library.SelectedItem=rows.Single(r=>r.Key=="2-88");ImportFile(Packs.Tool("Assets/2006.webp"));BlackInk.IsChecked=true;Flush();
        Queue.IsChecked=true;Require(Library.Items.Count==2,"Queued records");
        Guides.IsChecked=true;Finish();
        Render("Queue",1210,785);
        if(Catalog.Styled(fit!)==null){GetFabric(this,new RoutedEventArgs());WaitFor(()=>!extracting,"Fabric reader");}
        Finish();Require(model!.Styled,"Shop garment did not load "+Status.Text);
        Render("Sweatshirt",1290,820);
        DiscardClick(this,new RoutedEventArgs());Require(Library.Items.Count==1,"Discard edit");
        DiscardClick(this,new RoutedEventArgs());Require(Library.Items.Count==0,"Empty queue");
        All.IsChecked=true;
        StockClick(this,new RoutedEventArgs());Require(item?.Pending?.Mode=="STOCK","Reset to original");
        ToolClick(this,new RoutedEventArgs());Require(item?.Pending==null,"Return to TOOL");
        Guides.IsChecked=false;Finish();
        foreach(string kind in kinds){
            SetView(kind);Require(view==kind,"Unknown mode");
            if(kind!="Print")Finish();Render(kind,1220,760);
        }
        Fits.SelectedIndex=1;Finish();Render("Alternate",1260,810);
        Fits.SelectedItem=item!.Looks.First(l=>l.Shape=="tank");Finish();Render("Tank",1300,830);
        Library.SelectedItem=rows.First(p=>p.Looks.Any(g=>g.Shape=="hoodie"));
        Fits.SelectedItem=item!.Looks.First(l=>l.Shape=="hoodie");Finish();Render("Hoodie",1300,830);
        Library.SelectedItem=rows.First(r=>r.Looks.Length>0&&r.Looks.All(l=>l.source!="shop"));Finish();Render("Outfit",1240,800);
        Library.SelectedItem=rows.Single(r=>r.Key=="1-1023");Finish();
        Require(view=="Back"&&shown!.InkPixels>100,"Back artwork");Render("BackPrint",1300,830);
        Library.SelectedItem=rows.Single(r=>r.Key=="0-5");Finish();
        Require(fit!.layers.Any(d=>d.Mask!=null)&&shown!.InkPixels>0,"Masked print");Render("Masked",1300,830);
        jumpFit="570e59da";Library.SelectedItem=rows.Single(r=>r.Key=="0-610");Finish();
        Require(view=="Top"&&shown!.InkPixels>0,"Shoes seen from above");Render("Footwear",1290,808);
        Library.SelectedItem=rows.Single(r=>r.Key=="2-487");Require(fit==null&&view=="Print","Unverified model placement");
        Library.SelectedItem=rows.Single(r=>r.Key=="0-794");Require(fit==null&&view=="Print","Unknown lost flat fallback");Render("Flat",1230,810);
        File.WriteAllText(Path.Combine(Scratch,"ok.txt"),"Passed "+DateTime.Now+". Models "+rows.Count(p=>p.Looks.Length>0)+", associations "+rows.Sum(r=>r.Looks.Length)+", meshes "+rows.SelectMany(r=>r.Looks).Select(g=>g.BaseFile).Distinct().Count());
    }
}
