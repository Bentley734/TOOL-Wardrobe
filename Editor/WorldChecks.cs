using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

public partial class Studio {
    // --check --world exercises the UI without installing textures.
    private void CheckWorld(){
        var key=item?.Key;
        var root=(FrameworkElement)Content;
        void Render(string name,int width,int height){
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            image.Render(root);Pixels.Save(image,Path.Combine(Scratch,name+".png"));
        }
        Render("Wardrobe",1330,825);
        WorldTab.IsChecked=true;
        World.CheckLibrary(Render,()=>{WardrobeTab.IsChecked=true;WorldTab.IsChecked=true;},ApplyAllDrafts);
        WardrobeTab.IsChecked=true;
        if(item?.Key!=key||rows.Any(p=>p.Pending!=null)||World.Drafts!=0)throw new Exception("Section state leaked");
    }
}
public partial class WorldBrowser {
    internal void CheckLibrary(Action<string,int,int> renderShot,Action switchTabs,UIElement applyAll){
        void Check(bool ok,string why){if(!ok)throw new Exception(why+"   ·   "+Status.ToolTip);}
        void CheckBatch(bool available){
            Check(CanApplyAll==available&&(applyAll.Visibility==Visibility.Visible)==available&&
                (!available||applyAll.IsEnabled),"Apply all state with "+Drafts+" drafts");
        }
        void Wait(Func<bool> done){
            var limit=DateTime.UtcNow.AddSeconds(80);
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
            timer.Tick+=(_,_)=>{if(done()||DateTime.UtcNow>=limit)frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
            Check(done(),"World preview timed out "+selected?.Key);
        }
        void Finish()=>Wait(()=>!loading&&!searching&&current!=null&&preview!=null&&Tiles.Items.Cast<Card>().All(c=>c.Thumb!=null));
        var folder=Path.Combine(Packs.Editor,"Preview");
        Finish();
        CheckBatch(false);
        Check(selected!.Id==8256&&Scope=="ads"&&selected.W==2048&&filtered.Length>12,"Missing Paradise Taxi");
        Check(lib.Skipped.Count==0,"Unreadable packs: "+string.Join(", ",lib.Skipped));
        Check(lib.PacksFound.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==lib.PacksFound.Count,
            "Pack names must be unique across game folders");
        var variant=WorldPack.Resolve("ui","core_restofworld001__ttdb_ui.ttpf");
        Check(variant==Path.Combine(WorldCatalog.Game,"pack","core_restofworld001","data","ttdb","ui","ttdb_ui.ttpf")
            &&variant!=WorldPack.Resolve("ui","ttdb_ui.ttpf"),"Expansion and base UI paths");
        foreach(var name in new[]{"../ttdb_ui.ttpf","unknown__ttdb_ui.ttpf","story000__ttdb_maps.ttpf"}){
            try{WorldPack.Resolve("ui",name);Check(false,"Unexpected world store "+name);}
            catch(InvalidDataException){}
        }
        Check(lib.Textures.Where(t=>t.Sheet!="").All(t=>!t.HasModel&&!t.IsPlate&&!t.Ad&&t.Business==null
            &&t.Search.Contains(t.Sheet)&&t.Format.Contains(t.Sheet)),"Layer sheet labeling and 2D preview");
        renderShot("World",1380,910);
        renderShot("WorldSmall",1010,622);
        void InspectModel(){
            ModelClick(this,new RoutedEventArgs());
            UpdateLayout();
            Wait(()=>ObjectImage.Source!=null||ModelStatus.Text.StartsWith("No ")||ModelStatus.Text.StartsWith("Could not"));
            Check(scene!=null&&ObjectImage.Source!=null,"Model preview "+selected?.Key+" "+ModelStatus.ToolTip);
        }
        if(selected.HasModel&&File.Exists(Path.Combine(WorldCatalog.Home,"ads.tsv"))){
            InspectModel();
            renderShot("World3D",1380,910);
            var initial=ObjectImage.Source;
            Wait(()=>initial!=ObjectImage.Source);
            renderShot("World3D",1380,910);
            BackToLibrary(this,new RoutedEventArgs());
        }
        if(counts.ContainsKey("plates")){
            Query.Text="license plates";Finish();
            Check(Scope=="plates"&&filtered.Length==counts["plates"],"Plate category");
            Query.Text="licence plate oranges #257";Finish();
            Check(selected!.IsPlate&&selected.Id==257,"License plate search");
            if(selected.HasModel&&File.Exists(Path.Combine(WorldCatalog.Home,"ads.tsv"))){
                InspectModel();renderShot("Plate3D",1380,910);
                var before=ObjectImage.Source;
                Original.IsChecked=true;
                Wait(()=>before!=ObjectImage.Source);
                Preview.IsChecked=true;
                WalkTexture(NextTexture,new RoutedEventArgs());
                BackToLibrary(this,new RoutedEventArgs());
            }
            Query.Clear();Finish();renderShot("WorldPlates",1380,910);
            if(filtered.Length>1&&filtered[0].HasModel&&File.Exists(Path.Combine(WorldCatalog.Home,"ads.tsv"))){
                InspectModel();
                var start=selected;
                WalkTexture(NextTexture,new RoutedEventArgs());Finish();
                Wait(()=>ObjectImage.Source!=null);
                Check(selected!=start&&selected!.IsPlate,"Plate cycling");
                CycleModel(NextModel,new RoutedEventArgs());Wait(()=>ObjectImage.Source!=null);
                Check(modelIndex==1,"Plate mesh switching");
                BackToLibrary(this,new RoutedEventArgs());
            }
            Nav.SelectedItem=categories.First(c=>c.Key=="ads");Finish();
        }
        string file=Path.Combine(folder,"world-original.png");
        SavePage(original!,file);
        Import(file);
        Check(CanApply&&ReferenceEquals(preview,Draft!.Source),"Full page refit");
        ResetDraft(Discard,new RoutedEventArgs());
        Query.Text="vice city fm #2152";Finish();
        Check(selected!.Top==342&&filtered.Length==1,"Top strip metadata or exact ID");
        string logo=Path.Combine(folder,"world-test.png");
        Pixels.Save(BitmapSource.Create(48,48,96,96,PixelFormats.Bgra32,null,
            Enumerable.Repeat(0xffccff77u,48*48).ToArray(),48*4),logo);
        Import(logo);
        Check(Draft!.KeepTop&&CanApply,"Keep top strip");
        uint Pixel(BitmapSource src,int x,int y){
            var data=new uint[1];
            new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(x,y,1,1),data,4,0);
            return data[0];
        }
        Check(Pixel(preview!,824,333)==Pixel(original!,824,333)&&Pixel(preview!,824,650)==0xffccff77,"Padded billboard layout");
        KeepTop.IsChecked=false;Compose();
        Check(Pixel(preview!,824,333)==0xffccff77,"Full texture replacement");
        Fit.IsChecked=true;Compose();
        Check(Pixel(preview!,10,618)==0&&Pixel(preview!,1024,512)==0xffccff77,"Fit");
        Stretch.IsChecked=true;Compose();
        Check(Pixel(preview!,10,618)==0xffccff77,"Stretch");
        Overlay.IsChecked=true;Scale.Value=45;PanX.Value=35;Compose();
        Check(Pixel(preview!,10,618)==Pixel(current!,10,618),"Overlay");
        Original.IsChecked=true;Check(ReferenceEquals(Texture.Source,original)&&!CanApply,"Original toggle");
        Preview.IsChecked=true;Check(ReferenceEquals(Texture.Source,preview)&&CanApply,"Preview toggle");
        Magnify(this,new RoutedEventArgs());ZoomMode(true);
        Check(Full.Width==2048&&Full.Height==1024,"Zoom");
        CloseImage(this,new RoutedEventArgs());
        switchTabs();Check(CanApply&&Drafts==1,"Lost draft on section switch");
        CheckBatch(false);
        var firstKey=selected!.Key;
        var firstPng=PackImage.Encode(preview!);
        Query.Clear();Finish();
        Check(selected!.Id==8256&&!CanApply,"Draft applied to wrong record");
        string icon=Path.Combine(folder,"ViceLineStudio.png");
        Import(File.Exists(icon)?icon:Path.Combine(folder,"Samples","ViceLineStudio.png"));
        Overlay.IsChecked=true;Scale.Value=38;PanX.Value=-65;Compose();
        Check(CanApply&&Drafts==2,"Multiple drafts");
        CheckBatch(true);
        var secondKey=selected!.Key;
        var secondPng=PackImage.Encode(preview!);
        renderShot("WorldDraft",1380,910);
        if(selected!.HasModel&&File.Exists(Path.Combine(WorldCatalog.Home,"ads.tsv"))){
            InspectModel();
            renderShot("World3DDraft",1380,910);
            BackToLibrary(this,new RoutedEventArgs());
        }
        SavePage(preview!,Path.Combine(folder,"world-edit.png"));
        // Review must include the hidden draft and preserve both independent
        // overlay layouts. Preparing the batch alone must never consume edits.
        Query.Text="vice city fm #2152";Finish();
        Check(filtered.Length==1&&selected?.Key==firstKey,"Batch filter");
        CheckBatch(true);
        var preparation=Studio.WorkSTA(()=>GatherDrafts());
        Wait(()=>preparation.IsCompleted);
        var batch=preparation.GetAwaiter().GetResult();
        Check(batch.Length==2&&batch.All(i=>i.Slot.World?.Key==i.Slot.Key&&i.Mode=="IMAGE")&&
            batch.Single(i=>i.Slot.Key==firstKey).Bytes.SequenceEqual(firstPng)&&
            batch.Single(i=>i.Slot.Key==secondKey).Bytes.SequenceEqual(secondPng),"Apply all lost a draft or its layout");
        Check(Drafts==2&&CanApply&&selected?.Key==firstKey,"Preparing Apply all changed the queue or selection");
        var owner=(Studio)Window.GetWindow(this);
        var review=new BusinessReview(owner,"World texture drafts",batch,true,i=>Installed(i.Slot.World!),true);
        Check(review.Selection.Length==2&&!review.AsDrafts,"Batch review should include all drafts by default");
        var panel=(FrameworkElement)review.Content;
        panel.Measure(new Size(930,650));panel.Arrange(new Rect(0,0,930,650));panel.UpdateLayout();
        var shot=new RenderTargetBitmap(930,650,96,96,PixelFormats.Pbgra32);
        shot.Render(panel);Pixels.Save(shot,Path.Combine(folder,"DraftReview.png"));
        review.Close();
        Original.IsChecked=true;
        CheckBatch(true);
        Check(!CanApply,"Original must still block single-draft apply");
        Preview.IsChecked=true;
        Query.Text="missing-test-result";Wait(()=>!searching&&selected==null);
        CheckBatch(true);
        Query.Clear();Finish();
        Check(selected?.Key==secondKey&&Draft?.Scale==38,"Lost other draft after review");
        ResetDraft(Discard,new RoutedEventArgs());
        CheckBatch(false);
        Nav.SelectedItem=categories.First(c=>c.Key=="drafts");Finish();
        Check(selected!.Id==2152&&Draft?.Scale==45,"Draft filter");
        ResetDraft(Discard,new RoutedEventArgs());Wait(()=>!searching&&selected==null);
        CheckBatch(false);
        Nav.SelectedItem=categories.First(c=>c.Key=="all");Wide.IsChecked=true;Large.IsChecked=true;Finish();
        Check(filtered.All(t=>t.W>t.H&&t.W>=1024)&&PageCount>1,"Shape filters");
        Turn(Next,new RoutedEventArgs());Finish();Check(page==1,"Next page");
        Query.Text="missing-test-result";Wait(()=>!searching&&selected==null);
        Check(!CanApply&&Drafts==0&&Texture.Source==null,"Empty filter");
        if(Environment.GetCommandLineArgs().Contains("--object-test")){
            AnyShape.IsChecked=true;Large.IsChecked=false;Has3D.IsChecked=true;
            Query.Text="ecola can";Finish();
            Check(filtered.All(t=>t.HasModel)&&filtered.Length>0,"Object search");
            InspectModel();renderShot("WorldProp",1380,910);
            Check(selected!.Links![modelIndex].Model.Contains("ecola_can",StringComparison.OrdinalIgnoreCase),"Preferred model ignored search");
            BackToLibrary(this,new RoutedEventArgs());
        }
        var taco=BusinessTextures.Where(t=>t.BelongsTo("Taco Bomb")).ToArray();
        if(taco.Any(t=>t.BusinessKind=="Menus")){
            OpenBusiness("Taco Bell","Menus");Finish();
            Check(Scope=="businesses"&&filtered.Length==taco.Count(t=>t.BusinessKind=="Menus")&&
                filtered.All(t=>t.BelongsTo("Taco Bomb")&&t.BusinessKind=="Menus"),"Business menus");
            if(taco.Any(t=>t.CounterScreen)){
                OpenBusiness("Taco Bomb","Menus counter screens");Finish();
                int[] screens={4003,3188,4873,1251,11228,8494};
                Check(filtered.Select(t=>t.Id).SequenceEqual(screens)&&filtered.All(t=>t.CounterScreen&&t.W==1024&&t.H==512),"Counter screen order");
                renderShot("CounterScreens",1380,910);
                for(int i=0;i<screens.Length;i++){
                    Tiles.SelectedIndex=i;Finish();
                    Check(selected!.Id==screens[i]&&Inspector.IsEnabled&&original!.PixelWidth==1024,"Screen selection");
                    if(selected.HasModel){
                        InspectModel();
                        if(i==1)renderShot("CounterModel",1380,910);
                        BackToLibrary(this,new RoutedEventArgs());
                    }
                }
                Import(logo);Fit.IsChecked=true;Compose();
                Check(CanApply&&Pixel(preview!,0,0)==0xff000000&&Pixel(preview!,512,256)==0xffccff77,"Opaque menu screen");
                ResetDraft(Discard,new RoutedEventArgs());
                Query.Text="Taco Bell Favorites";Finish();
                Check(filtered.Select(t=>t.Id).SequenceEqual(new[]{3188,4873}),"Find both Favorites screens");
                Query.Text="Taco Bomb cheese bombs";Finish();
                Check(filtered.Length==1&&selected!.Id==8494,"Find screen by dish");
            }
            Query.Text="tacobomb";Finish();
            Check(filtered.Length==taco.Length&&filtered.All(t=>t.BelongsTo("Taco Bomb")),"Business filter reset");
            Nav.SelectedItem=categories.First(c=>c.Key=="ads");Finish();
            Check(Query.Text==""&&selected!.Id==8256,"Stale business filter");
            Query.Text="Taco Bell";Finish();
            Check(Scope=="businesses"&&filtered.Length==taco.Length,"Business alias");
            Query.Clear();Finish();
            Check(filtered.Length==BusinessTextures.Count(),"Cleared business filter");
        }
        if(EmployeeFabrics.FirstOrDefault(t=>t.W>=256&&t.H>=256) is { } cloth){
            OpenFabric(cloth);Finish();
            Check(Scope=="peds"&&filtered.Length==1&&selected==cloth&&Inspector.IsEnabled&&
                Query.Text.Contains(cloth.Pack.Name)&&Query.Text.Contains("#"+cloth.Id),"Employee fabric link");
            Nav.SelectedItem=categories.First(c=>c.Key=="ads");Finish();
            Check(Query.Text==""&&selected!.Id==8256,"Stale fabric filter");
        }
        ShowAllTextures(this,new RoutedEventArgs());Finish();
        Check(Scope=="all"&&filtered.Length==lib.Textures.Count&&Query.Text=="","Show all must include every indexed texture");
        if(lib.Textures.Any(t=>t.Sheet!="")){
            OpenFilter("sheets","");Finish();
            Check(filtered.Length==lib.Textures.Count(t=>t.Sheet!="")&&Inspector.IsEnabled,"Missing layered preview");
            renderShot("WorldLayers",1240,860);
        }
        File.WriteAllText(Path.Combine(folder,"world-ok.txt"),$"{lib.Textures.Count} textures, {lib.PacksFound.Count} packs, {lib.Textures.Count(t=>t.Tag!=null)} labeled, {lib.Textures.Count(t=>t.HasModel)} linked, {lib.Textures.Count(t=>t.Ad&&t.HasModel)} ads in 3D, {lib.Textures.Count(t=>t.IsPlate&&t.HasModel)} plates in 3D. Filters, drafts, import, export, sizing, top strip and section switch passed.");
    }
}
