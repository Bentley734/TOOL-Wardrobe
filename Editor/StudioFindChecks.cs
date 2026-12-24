using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

public partial class Studio {
    // --check --finder uses a private scratch history, with no writes to the user's edits or game.
    private void CheckFinder(){
        void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException("Find · "+msg+"   "+FindStats.Text);}
        var root=(FrameworkElement)Content;
        void Render(string name,int w=1330,int h=825){
            root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
            var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            image.Render(root);Pixels.Save(image,Path.Combine(Scratch,name+".png"));
        }
        void Wait(Func<bool> test,string stage){
            if(test())return;
            var end=DateTime.UtcNow.AddSeconds(100);
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
            timer.Tick+=(_,_)=>{if(test()||DateTime.UtcNow>=end)frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);timer.Stop();Check(test(),stage);
        }
        void Ready()=>Wait(()=>!World.LibraryLoading&&!findBusy&&!readingIndexes&&!Archives.Working,"Finder not ready");
        Hit[] Results(string query){
            FindQuery.Text=query;Ready();
            return FindResults.Items.Cast<Hit>().ToArray();
        }
        var file=Path.Combine(Scratch,"finder-"+Guid.NewGuid().ToString("N")+".tsv");
        try{
            finderHistory=new FinderHistory(file);
            Render("FindSmall",1114,625);
            FindAssets(this,new RoutedEventArgs());Ready();
            Check(worldReady&&FindResults.Items.Count>0&&FindResults.SelectedIndex==0,"First open");
            Render("FindHome");
            var hits=Results("Taco Bell employee cap");
            Check(hits.FirstOrDefault()?.Target is StaffTarget st&&st.Uniform.Print.Key=="0-1461"&&
                hits.All(h=>!h.Title.Contains("Shop cap")),"Should lead with the correct uniform");
            FavoriteHit(this,new RoutedEventArgs());Ready();
            Render("FindStaff");
            Check(FindResults.SelectedItem is Hit { Star:"★" },"Star");
            OpenFinderHit(this,new RoutedEventArgs());
            Check(WardrobeTab.IsChecked==true&&item?.Key=="0-1461"&&fit?.source!="shop","Employee navigation");
            finderHistory=new FinderHistory(file);
            Check(finderHistory.Recent.Count==1&&finderHistory.Stars.SequenceEqual(finderHistory.Recent),"Persisted history");
            FindAssets(this,new RoutedEventArgs());FindSaved.IsChecked=true;Ready();
            Check(FindResults.Items.Count==1,"Restore favorites");
            FavoriteHit(this,new RoutedEventArgs());Ready();
            Check(FindResults.Items.Count==0&&new FinderHistory(file).Stars.Count==0,"Remove favorite");
            FindWorld.IsChecked=true;Ready();
            Check(findItems.Length==World.FinderTextures.Count&&FindPageSize==FindResults.Items.Count,"All world records reachable");
            FindTurn(FindNext,new RoutedEventArgs());
            Check(findPage==1&&FindBack.IsEnabled,"Paging");
            FindAny.IsChecked=true;
            FindQuery.Text="Taco Bomb";FindQuery.Text="license";
            hits=Results("Taco Bell counter screens");
            Check(hits.Length==6&&hits.All(h=>h.Target is WorldTexture { CounterScreen:true }),"Menu boards "+hits.Length);
            Render("FindMenus",1114,625);
            FindResults.SelectedIndex=4;
            var screen=(WorldTexture)hits[4].Target;
            OpenFinderHit(this,new RoutedEventArgs());
            Wait(()=>World.ActiveTexture==screen,"Exact world target");
            Check(WorldTab.IsChecked==true,"World navigation");
            FindAssets(this,new RoutedEventArgs());
            hits=Results("license plates");
            Check(hits[0].Target is Collection {Key:"plates"},"Collection navigation");
            hits=Results("Taco Bell map icons");
            Check(hits.Count(h=>h.Group=="Embedded")==4,"Archive icon match");
            FindResults.SelectedItem=hits.First(h=>h.Group=="Embedded");
            OpenFinderHit(this,new RoutedEventArgs());Ready();
            Check(ArchiveTab.IsChecked==true&&Archives.ActiveRecord?.Title.StartsWith("blip_")==true,"Archive navigation");
            FindAssets(this,new RoutedEventArgs());
            hits=Results("Taco Bell");
            Check(hits[0].Group=="Business"&&hits.Any(h=>h.Group=="3D models")&&hits.Any(h=>h.Group=="Staff print"),"Company and model search");
            Render("FindCompany");
            OpenFinderHit(this,new RoutedEventArgs());
            Check(BusinessTab.IsChecked==true&&BrandList.SelectedItem==companies["Taco Bomb"],"Company navigation");
            CheckBusinessNavigation();
            Render("FinderDirectory");
            BrandQuery.Text="Burger Shot";
            Render("DirectoryShowcase",1352,840);
            var args=Environment.GetCommandLineArgs();
            var packTest=Array.IndexOf(args,"--read-pack");
            if(packTest>=0){
                var report=Path.Combine(Scratch,"pack-read.txt");
                using var log=new StreamWriter(report,false);
                foreach(string path in args.Skip(packTest+1)){
                    var pack=BusinessArchive.Open(path,PackCatalog,rows);
                    Check(pack.Items.Length>0,"Expected a nonempty pack");
                    log.WriteLine($"{pack.Business}: {pack.Items.Length} items, including {pack.Items.Count(p=>p.Slot.Model!=null)} models");
                }
            }
            var original=selectedTheme;
            var scratchTheme=file+".theme";
            try{
                ShowThemes(ThemeButton,new RoutedEventArgs());
                Check(ThemeVisible,"Themes should open");
                foreach(var scheme in StudioTheme.Choices){
                    ThemeOptions.SelectedItem=scheme;
                    Render("Theme-"+scheme.Key,1352,840);
                    Check(ThemeCard.Background is SolidColorBrush panel&&panel.Color==(Color)ColorConverter.ConvertFromString(scheme.Panel),"Live theme "+scheme.Key);
                    Check(ExportPack.Background is SolidColorBrush accent&&accent.Color==(Color)ColorConverter.ConvertFromString(scheme.Accent),"Button theme");
                    scheme.Save(scratchTheme);
                    Check(StudioTheme.Load(scratchTheme)==scheme,"Saved preference");
                }
                File.WriteAllText(scratchTheme,"unknown");
                Check(StudioTheme.Load(scratchTheme)==StudioTheme.Choices[0],"Invalid theme fallback");
                EndTheme(false);
                Check(!ThemeVisible&&selectedTheme==original&&StudioTheme.Paint("#C7FA75").Color==(Color)ColorConverter.ConvertFromString(original.Accent),"Theme cancel");
            }finally{if(File.Exists(scratchTheme))File.Delete(scratchTheme);}
            FindAssets(this,new RoutedEventArgs());
            hits=Results("Taco Bomb counter screens");
            Check(hits.Length==6,"Find should show all boards");
            Render("FinderShowcase",1352,840);
            hits=Results("Taco Bomb");
            Check(!hits[0].Note.StartsWith("0 of "),"Global results must not inherit the directory filter");
            Render("FinderCompanyShowcase",1352,840);
            CloseFinder(this,new RoutedEventArgs());
            BrandQuery.Text="Taco Bomb counter screens";
            Wait(()=>businessPictures.Count==6&&businessPictures.Values.All(p=>p.Source!=null),"Six original thumbnails");
            Render("FinderCounter",1114,625);
            Render("FinderCounterLarge",1352,840);
            FindAssets(this,new RoutedEventArgs());hits=Results("Taco Bell");
            FindResults.SelectedItem=hits.First(h=>h.Group=="3D models");
            OpenFinderHit(this,new RoutedEventArgs());
            Check(BrandList.SelectedItem is Company c&&c.Matches.Length==1&&c.Matches[0].Source is ModelSet,"Model path from Find");
            WorldTab.IsChecked=true;
            Wait(()=>World.ActiveTexture!=null,"World ready");
            Render("PickerLibrary");
            World.CheckSurfacePicking(Render);
            Check(rows.All(p=>p.Pending==null)&&World.Drafts==0,"Leaked edits");
            File.WriteAllText(Path.Combine(Scratch,"finder-ok.txt"),$"Finder, persistence, exact navigation, business filters and 3D picking passed. {companies.Count} businesses, {rows.Count} prints, {World.FinderTextures.Count} world textures, {Archives.CachedRecords(true)?.Count} garments, {Archives.CachedRecords(false)?.Count} embedded records.");
        }finally{if(File.Exists(file))File.Delete(file);}
    }
}
