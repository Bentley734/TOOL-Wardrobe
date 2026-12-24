using System;
using System.Windows;
using System.Windows.Threading;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using System.Windows.Media;

namespace Atelier;

public partial class Studio {
    private void CheckArchiveNavigation(){
        var screen=(FrameworkElement)Content;
        void Render(string name){
            var size=new Size(1300,810);screen.Measure(size);screen.Arrange(new Rect(size));screen.UpdateLayout();
            var shot=new RenderTargetBitmap(1300,810,96,96,PixelFormats.Pbgra32);
            shot.Render(screen);Pixels.Save(shot,Path.Combine(Scratch,name+".png"));
        }
        Archives.FindGarment("4f30a9dc",false);
        ArchiveTab.IsChecked=true;
        Archives.TestNavigation(Render);
        WardrobeTab.IsChecked=true;
        if(Workspace.Visibility!=Visibility.Visible||Archives.Visibility!=Visibility.Collapsed)
            throw new IOException("Failed to return to wardrobe.");
        File.AppendAllText(Path.Combine(Scratch,"archive-check.txt"),"Archive navigation passed.\n");
    }
}
public partial class ArchiveBrowser {
    internal void TestNavigation(Action<string> render){
        void Wait(){
            if(!Working)return;
            var deadline=DateTime.UtcNow.AddSeconds(30);var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
            timer.Tick+=(_,_)=>{if(!Working||DateTime.UtcNow>deadline)frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
            if(Working)throw new IOException("Archive UI timed out.");
        }
        Wait();
        if(loaded?.Slot.Key!="4f30a9dc")throw new IOException("Shirt selection: "+Status.Text);
        Search.Text="Taco Bomb";ShadeQuery.Text="#732C8C";Choices.SelectedIndex=0;
        if(draft==null||!Install.IsEnabled)throw new IOException("Preset selection failed.");
        ChooseGroup("Shop");
        if(Assets.Items.Cast<RpfSlot>().Any(r=>!r.Shop)||draft==null||OutsideFilters.Visibility!=Visibility.Visible)
            throw new IOException("Changing source lost a draft or mixed sources.");
        ChooseGroup("Staff");
        if(loaded?.Slot!=Assets.SelectedItem||OutsideFilters.Visibility!=Visibility.Collapsed)
            throw new IOException("Staff filter did not retain the selected staff shirt.");
        render("ArchiveColor");DiscardClick(this,new RoutedEventArgs());
        CategoryFilter.SelectedItem=AllHats;Search.Text="Taco Bomb";
        if(loaded!=null||Options.IsEnabled||Assets.Items.Count<2)throw new IOException("Hat filter retained an unrelated shirt.");
        CategoryFilter.SelectedItem="Caps";Search.Text="Taco Bomb";
        if(Assets.Items.Count!=2)throw new IOException("Expected both Taco Bomb staff caps.");
        Search.Text="Taco Bell employee cap";
        if(Assets.Items.Count!=2||Assets.Items.Cast<RpfSlot>().Any(r=>r.Shop))throw new IOException("Staff alias search mismatch.");
        Search.Text="Taco Bell employee cap men";
        if(Assets.Items.Count!=1||Assets.Items.Cast<RpfSlot>().Single().Name.Contains("_fr"))throw new IOException("Men’s filter included a women’s cap.");
        Search.Text="Taco Bell employee cap";
        Assets.SelectedItem=Assets.Items.Cast<RpfSlot>().Single(t=>t.Key=="3588636a");Wait();
        if(loaded?.Slot.Key!="3588636a"||garmentMesh==null)throw new IOException("Staff cap selection: "+Status.Text);
        ShadeQuery.Text="#732C8C";Choices.SelectedIndex=0;
        if(draft==null||!Install.IsEnabled)throw new IOException("Hat color swatch selection failed.");
        render("ArchiveHat");DiscardClick(this,new RoutedEventArgs());
        foreach(var cap in Catalog.Get("0-1461").Where(x=>x.source!="shop")){
            FindGarment(cap.item,false,cap.resource);Wait();
            if(loaded?.Slot.Key!=cap.item||loaded.Slot.Resource!=cap.resource||garmentMesh==null)
                throw new IOException($"Employee cap shortcut {cap.item} {cap.resource} vs {loaded?.Slot.Key} {loaded?.Slot.Resource} / mesh {garmentMesh!=null} / {Status.Text}");
        }
        FindGarment("6e1c4d17",true);Wait();
        if(loaded?.Slot.Shop!=true||loaded.Slot.Key!="6e1c4d17")throw new IOException("Expected shop cap.");
        FindGarment("6e1c4d17",false,"packs.rpf@4b07010");Wait();
        if(loaded?.Slot.Shop!=false||loaded.Slot.Key!="6e1c4d17")throw new IOException("Expected separate outfit cap.");
        var shared=garments!.FirstOrDefault(t=>t.Shop&&t.Inherited.Length!=0);
        if(shared!=null){
            FindGarment(shared.Inherited[0],true);Wait();
            if(loaded?.Slot!=shared||!Impact.Text.Contains("Shared"))throw new IOException("Shared material warning missing.");
        }
        FindGarment("e6c064f9",true);Wait();
        if(loaded?.Slot.Category!="Pants"||garmentMesh==null)throw new IOException("Jeans preview: "+Status.Text);
        Search.Clear();CategoryFilter.SelectedItem="Pants";
        ShadeQuery.Text="#175569";Choices.SelectedIndex=0;render("ArchivePants");DiscardClick(this,new RoutedEventArgs());
        Palettes.IsChecked=true;Wait();ChooseGroup("Signs");Search.Text="int_ffd_5b_branding";Assets.SelectedIndex=0;Wait();
        if(loaded?.Slot.Palette!=true||Swatches.Children.Count==0)throw new IOException("Palette selection: "+Status.Text);
        render("ArchivePalette");
        var prior=loaded.Bytes();SelectColor(2,prior);Ink.Text="#732C8C";ApplyColor(this,new RoutedEventArgs());
        if(draft==null||!draft.AsSpan(8,3).SequenceEqual(Convert.FromHexString("732C8C"))||draft[11]!=prior[11])
            throw new IOException("Palette swatch did not retain alpha.");
        DiscardClick(this,new RoutedEventArgs());
        var samePalette=loaded.Slot;
        Textures.IsChecked=true;Wait();ChooseGroup("Icons");Search.Text="Nagasaki";
        if(Assets.Items.Count==0||Assets.Items.Cast<RpfSlot>().Any(r=>!r.Title.Contains("nagasaki")))
            throw new IOException("A dictionary name matched unrelated map icons.");
        Search.Text="Taco Bell map icons 64x64";
        if(Assets.Items.Count!=4||Assets.Items.Cast<RpfSlot>().Any(r=>!MapIcon(r)||!r.Title.Contains("tacobomb")))
            throw new IOException("Missing Taco Bomb map icons.");
        var icon=Assets.Items.Cast<RpfSlot>().Last();
        Search.Text="unmatched-archive-check";
        if(Assets.Items.Count!=0||NoMatches.Visibility!=Visibility.Visible)throw new IOException("Missing empty results hint.");
        if(!OpenFound(samePalette))throw new IOException("Could not return to palette.");
        Wait();
        if(loaded?.Slot.EditKey!=samePalette.EditKey||Search.Text!=""||Palettes.IsChecked!=true)
            throw new IOException("Archive finder matched a different palette.");
        if(!OpenFound(icon))throw new IOException("Could not open map icon.");
        Wait();
        if(loaded?.Slot.EditKey!=icon.EditKey||Surface.Source==null||Textures.IsChecked!=true)
            throw new IOException("Archive finder matched a different map icon.");
        ChooseGroup("Icons");Search.Text="Taco Bell";render("ArchiveIcons");
        ResetArchiveFilters(this,new RoutedEventArgs());
        if(Assets.Items.Count!=graphics!.Count(r=>r.Kind=="txd")||loaded?.Slot!=icon)throw new IOException("Archive filter reset lost selected item.");
        Search.Text="trophy";Assets.SelectedIndex=0;Wait();
        if(loaded?.Slot.Kind!="txd"||Surface.Source==null)throw new IOException("Texture selection: "+Status.Text);
        render("ArchiveTexture");
    }
    // Exercise the real archive reader and writer using tiny disposable files.
    // No test writes are permitted in the game folder.
    internal void Check(){
        Visibility=Visibility.Visible;
        var preview=Path.Combine(Packs.Editor,"Preview");Directory.CreateDirectory(preview);
        string log=Path.Combine(preview,"archive-check.txt");File.WriteAllText(log,"");
        void Report(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        void Assert(bool test,string message){if(!test)throw new IOException(message);}
        garments=EmbeddedStore.Load(true);graphics=EmbeddedStore.Load(false);LoadFabrics();LoadCategories();
        Report($"{garments.Count} garment records, {fabrics.Count} presets, {graphics.Count(x=>x.Palette)} palettes, {graphics.Count(x=>!x.Palette)} textures");
        Report($"{garments.Count(t=>t.Headwear)} hats and caps, {garments.Count(t=>t.Shop)} shop, {garments.Count(t=>!t.Shop)} outfit, {garments.Count(t=>t.Inherited.Length!=0)} shared");
        Assert(garments.Select(t=>t.EditKey).Distinct().Count()==garments.Count,"Duplicate material record");
        var slots=new[]{
            garments.First(t=>t.Key=="0a6cb888"&&t.Resource=="packs.rpf@11ccb2000"),
            garments.First(t=>t.Key=="786572f9"),
            garments.Single(t=>t.Key=="3588636a"),
            garments.Single(t=>t.Key=="b8299a82"),
            garments.Single(t=>t.Key=="6e1c4d17"&&t.Shop),
            garments.Single(t=>t.Key=="1e8b042d"&&t.Shop),
            garments.Single(t=>t.Key=="17a74d9a"&&t.Shop),
            garments.Single(t=>t.Key=="5f672835"&&t.Shop),
            garments.Single(t=>t.Key=="e6c064f9"&&t.Shop),
            garments.Single(t=>t.Key=="0b0194a6"&&t.Shop),
            graphics.First(t=>t.Resource=="textures.rpf@9160010"),
            graphics.First(t=>t.Resource=="levels.rpf@f9c02010"&&t.Palette),
            graphics.Single(t=>t.Palette&&t.Pages.Length==2),
            graphics.First(t=>t.Resource=="levels.rpf@100876010"&&t.Palette)
        };
        var sandbox=Directory.CreateDirectory(Path.Combine(preview,"check-"+Guid.NewGuid().ToString("N"))).FullName;
        foreach(var r in slots){
            Report(r.Line);
            EmbeddedStore.Validate(r);
            var s=EmbeddedStore.Read(r);
            var bytes=s.Bytes();
            if(r.Garment){
                Assert(fabrics.ContainsKey(Preset(bytes)),"Missing preset");
                bytes=BitConverter.GetBytes(Convert.ToUInt32(r.Key is "0a6cb888" or "786572f9"?"f878ec80":"34579dd0",16));
                if(bytes.SequenceEqual(s.Bytes()))bytes=BitConverter.GetBytes(Convert.ToUInt32("7a7c9492",16));
            }else{
                var png=Path.Combine(sandbox,r.Key+".png");
                EmbeddedStore.SaveOriginal(s,png);
                Assert(EmbeddedStore.Encode(s,png).SequenceEqual(s.Bytes(true)),"Export changed the source");
                if(r.Palette){
                    for(int i=0;i<bytes.Length;i+=4){bytes[i]=115;bytes[i+1]=44;bytes[i+2]=140;}
                }else{
                    Pixels.Save(Pixels.Blank(r.Width,r.Height),png);
                    bytes=EmbeddedStore.Encode(s,png);
                }
            }
            loaded=s;installed=r.Garment||r.Palette?null:EmbeddedStore.Decode(r,s.Bytes());
            if(r.Garment){
                garmentMesh=System.Threading.Tasks.Task.Run(()=>GarmentMesh.Load(r)).GetAwaiter().GetResult();Report("Garment mesh: "+(garmentMesh!=null));
                ShowPresets(this,new RoutedEventArgs());
            }
            Display();Draft(bytes,r.Garment||r.Palette?null:EmbeddedStore.Decode(r,bytes));
            Assert(draft!=null&&Install.IsEnabled,"Preview failed");
            if(r.Garment&&r.Key=="786572f9"){
                Search.Text="Taco Bomb";ShadeQuery.Text="#212121";Filter();
                Assert(Assets.Items.Count>=4,"Employee search mismatch");
                Assets.SelectedItem=r;
                Meta.Text=r.Detail+"\n"+r.Name;Identifier.Text=r.Key;Heading.Text=r.Title;
                Impact.Text="Replaces this item’s fabric preset for every outfit using this record. Prints stay separate.";
                Status.Text="Preview only    ·    Check fit to verify compression before you confirm installation.";
                var size=new Size(1270,740);Measure(size);Arrange(new Rect(0,0,size.Width,size.Height));UpdateLayout();
                var bmp=new RenderTargetBitmap(1270,740,96,96,PixelFormats.Pbgra32);bmp.Render(this);
                Pixels.Save(bmp,Path.Combine(preview,"archive-shirts.png"));
            }
            var a=r.Line.Split('\t');a[6]="32";
            int gap=0;
            if(r.Pages.Length==2){
                gap=(16-r.Pages[0].Size%16)%16;
                a[21]=(32+r.Pages[0].Size+gap)+","+r.Pages[1].Size+","+r.Pages[1].Inflated;
                Array.Clear(bytes,0,bytes.Length);
            }
            var test=new RpfSlot(string.Join('\t',a));
            var file=Path.Combine(sandbox,test.FileName);
            var sentinel=Enumerable.Repeat((byte)93,32).ToArray();
            var initial=sentinel.Concat(s.Packed.Take(r.Pages[0].Size)).Concat(sentinel.Take(gap))
                .Concat(s.Packed.Skip(r.Pages[0].Size)).Concat(sentinel).ToArray();
            File.WriteAllBytes(file,initial);
            var history=Path.Combine(sandbox,"history",r.Position.ToString(),r.Start.ToString());
            RpfState Read()=>EmbeddedStore.Read(test,sandbox,history);
            var before=Read();var plan=EmbeddedStore.Prepare(before,bytes);
            EmbeddedStore.Commit(plan,sandbox,history);
            var after=Read();
            Assert(File.ReadAllBytes(file).AsSpan(32+r.Pages[0].Size,gap).SequenceEqual(sentinel.AsSpan(0,gap)),"Alignment gap modified");
            Assert(after.Changed&&after.Bytes().SequenceEqual(bytes)&&after.Bytes(true).SequenceEqual(before.Bytes()),"Test archive readback failed");
            bool rejected=false;
            try{EmbeddedStore.Commit(plan,sandbox,history);}catch(IOException){rejected=true;}
            Assert(rejected,"Stale writes accepted");
            EmbeddedStore.Commit(EmbeddedStore.Prepare(after,after.Bytes(true)),sandbox,history);
            Assert(File.ReadAllBytes(file).SequenceEqual(initial),"Restore mismatch");
            Report("Passed fitting, isolated write, readback, stale rejection and exact restore.");
            Clear();
        }
        var tint=graphics.Single(t=>!t.Palette&&t.Pages.Length==2);
        EmbeddedStore.Validate(tint);
        var tintState=EmbeddedStore.Read(tint);var tintPng=Path.Combine(sandbox,"ped-tint.png");
        EmbeddedStore.SaveOriginal(tintState,tintPng);
        Assert(EmbeddedStore.Encode(tintState,tintPng).SequenceEqual(tintState.Bytes(true)),"Split texture PNG mismatch");
        Report("Two-stream clothing tint PNG and descriptor verified.");
        Report("OK");
    }
}
