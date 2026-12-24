using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Atelier;

public partial class ModWindow:Window {
    private readonly Studio studio;
    private readonly ModLibrary library;
    private ModEntry[] mods=Array.Empty<ModEntry>();
    private bool working;
    private ModEntry? Selected=>Mods.SelectedItem as ModEntry;
    internal ModWindow(Studio owner,ModLibrary storage){
        studio=owner;library=storage;
        InitializeComponent();
        Resources[typeof(Button)]=owner.FindResource(typeof(Button));
        if(owner.IsVisible)Owner=owner;
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        Closing+=(_,e)=>{if(working)e.Cancel=true;};
        Reload();
        Report("Add a ViceLine Studio pack to manage it here. Existing manual installs stay separate.");
    }
    private void Reload(string? id=null){
        mods=library.Read();
        Stats.Text=$"{mods.Length} in library    ·    {mods.Count(m=>m.Enabled)} active    ·    {mods.Count(m=>!m.Enabled&&m.Conflicts(mods).Any())} blocked";
        Prompt.Visibility=mods.Length==0?Visibility.Visible:Visibility.Collapsed;
        Mods.ItemsSource=mods;
        Mods.SelectedItem=mods.FirstOrDefault(m=>m.Id==id)??mods.FirstOrDefault();
        Detail();
    }
    private void Pick(object sender,SelectionChangedEventArgs e)=>Detail();
    private void Detail(){
        var m=Selected;
        var overlaps=m?.Conflicts(mods).ToArray()??Array.Empty<string>();
        Heading.Text=m?.Title??"Add your first pack";
        Summary.Text=m==null?"LOCAL LIBRARY":m.State+"   ·   "+m.Label;
        var keys=m?.Targets.Select(t=>t.Key).ToHashSet();
        var matches=mods.Where(x=>x.Id!=m?.Id&&x.Targets.Any(t=>keys?.Contains(t.Key)==true)).Select(x=>x.Title).ToArray();
        Notice.Text=m==null?"Select a business pack or combined collection. Review its contents, then enable it when you are ready.":
            overlaps.Length>0?"Blocked by "+overlaps.Length+" overlapping assets. Disable the other mod first.\n"+string.Join("\n",overlaps.Take(3)):
            m.State=="Partial"?"This install stopped early. Disable it to undo completed changes. Unverified targets will be kept.":
            matches.Length!=0?"Shares assets with "+string.Join(", ",matches.Take(3))+". Only one overlapping mod can be active.":
            m.Enabled?"Disable restores the previous versions. Later edits are checked before any changes.":
            "No conflicts with enabled mods. Existing edits are checked and backed up before installation.";
        Notice.ToolTip=overlaps.Length==0?Notice.Text:string.Join("\n",overlaps.Take(20));
        Notice.Foreground=StudioTheme.Paint(overlaps.Length==0?"#F4F5F6":"#FFD397");
        Targets.ItemsSource=m?.Targets;
        Members.Text=m==null?"":$"CONTENTS   ·   {m.Targets.Length:N0}";
        Toggle.Content=m?.Enabled==true?"Disable":"Enable";
        Toggle.IsEnabled=m!=null&&(m.Enabled||overlaps.Length==0);
        Review.IsEnabled=Remove.IsEnabled=m!=null;
    }
    internal void Report(string status){
        if(!Dispatcher.CheckAccess()){Dispatcher.Invoke(()=>Report(status));return;}
        Message.Text=status;
    }
    private async Task Run(Func<Task<string?>> job){
        if(working)return;
        working=true;Body.IsEnabled=Done.IsEnabled=Add.IsEnabled=false;
        string? id=Selected?.Id;
        try{
            id=await job()??id;
        }catch(Exception ex){
            Report("The operation stopped. Review the mod status before trying again.");
            MessageBox.Show(this,ex.GetBaseException().Message,"Mod manager",MessageBoxButton.OK,MessageBoxImage.Warning);
        }finally{
            working=false;Body.IsEnabled=Done.IsEnabled=Add.IsEnabled=true;
            try{Reload(id);}catch(Exception ex){Body.IsEnabled=Add.IsEnabled=false;Report(ex.Message);}
        }
    }
    private async void AddClick(object sender,RoutedEventArgs e){
        var pick=new OpenFileDialog{Filter="ViceLine Studio packs|*.zip",CheckFileExists=true};
        if(pick.ShowDialog(this)==true)await AddZip(pick.FileName);
    }
    private async void DropZip(object sender,DragEventArgs e){
        e.Handled=true;
        if(e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length==1&&Path.GetExtension(files[0]).Equals(".zip",StringComparison.OrdinalIgnoreCase))
            await AddZip(files[0]);
        else Report("Drop a single ViceLine Studio ZIP.");
    }
    private Task AddZip(string file)=>Run(async ()=>{
        Report("Checking ZIP and matching assets…");
        var (label,images,hash)=await studio.ReadMod(file);
        var dialog=new BusinessReview(studio,label,images,true,studio.ModInstalled,libraryAction:"Add selected"){Owner=this};
        if(dialog.ShowDialog()!=true){Report("No mod added.");return null;}
        var chosen=dialog.Selection;
        var mod=await Task.Run(()=>library.Add(file,label,hash,chosen));
        Report("Added to library. Use Enable to install the selected assets.");
        return mod.Id;
    });
    private async void ReviewClick(object sender,RoutedEventArgs e){
        if(Selected is not {} mod)return;
        await Run(async ()=>{
            Report("Checking ZIP…");
            var (_,images,_)=await studio.ReadMod(library.Zip(mod.Id),mod);
            new BusinessReview(studio,mod.Title,images,true,studio.ModInstalled,libraryAction:"Close"){Owner=this}.ShowDialog();
            Report("Preview closed.");return mod.Id;
        });
    }
    private async void ToggleClick(object sender,RoutedEventArgs e){
        if(Selected is not {} mod)return;
        await Run(async ()=>{
            bool enable=!mod.Enabled;
            bool done=await studio.ToggleMod(this,library,mod,enable);
            Report(!done?"Canceled.":enable?"Mod enabled.":"Mod disabled. Previous assets restored where applicable.");
            return mod.Id;
        });
    }
    private async void RemoveClick(object sender,RoutedEventArgs e){
        if(Selected is not {} mod)return;
        await Run(async ()=>{
            if(MessageBox.Show(this,"Remove "+mod.Title+" from the library? "+(mod.Enabled?"You will review the restore first. ":"")+
                "Your source ZIP stays in place.","Uninstall mod",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return mod.Id;
            if(mod.Enabled&&!await studio.ToggleMod(this,library,mod,false)){Report("Canceled.");return mod.Id;}
            library.Uninstall(mod);Report("Mod removed from this library.");return null;
        });
    }
}
