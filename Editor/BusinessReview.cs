using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;

namespace Atelier;

internal sealed class BusinessReview : Window {
    private readonly List<(CheckBox Toggle,PackImage Item)> choices=new();
    private readonly TextBlock count=Text("",14,true);
    private readonly TextBlock distance=Text("",12,true,"#FFD397");
    private readonly Button accept,load;
    private readonly int modelCount;
    private bool choosing;
    internal bool AsDrafts {get;private set;}
    internal PackImage[] Selection=>choices.Where(c=>c.Toggle.IsChecked==true).Select(c=>c.Item).ToArray();
    private static SolidColorBrush ColorOf(string value)=>StudioTheme.Paint(value);
    private static TextBlock Text(string text,double size=13,bool strong=false,string color="#F4F5F6")=>
        new(){Text=text,FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
            Foreground=ColorOf(color),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    private void Update(){
        if(choosing)return;
        var set=Selection;
        accept.IsEnabled=set.Length!=0;
        bool large=set.Length>512||set.Sum(x=>(long)x.Width*x.Height)>180_000_000;
        load.IsEnabled=set.Length!=0&&!large;
        load.ToolTip=large?"Select fewer prints for drafts, or apply the full collection directly.":null;
        ToolTipService.SetShowOnDisabled(load,true);
        var shared=set.Count(x=>x.Slot.Shared);
        if(modelCount==0){
            count.Text=$"{set.Length} of {choices.Count} selected   ·   {shared} shared";
            return;
        }
        var models=set.Where(x=>x.Slot.Model!=null).ToArray();
        int textures=choices.Count-modelCount;
        count.Text=$"{models.Length} of {modelCount} model {(modelCount==1?"group":"groups")}"+
            (textures==0?"":$"   ·   {set.Length-models.Length} of {textures} {(textures==1?"texture":"textures")}   ·   {shared} shared");
        if(choices.Any(x=>x.Item.Slot.Collection!=null)){
            count.Text=$"{set.Length:N0} of {choices.Count:N0} selected   ·   {models.Length} model groups";
        }
        int missing=models.SelectMany(x=>x.Slot.Model!.DistantKeys).Except(set.Select(x=>x.Slot.Key)).Count();
        distance.Visibility=missing==0?Visibility.Collapsed:Visibility.Visible;
        distance.Text=(missing==1?"1 distant texture is missing":$"{missing} distant textures are missing")+
            " from this selection. Building colors may change as you move away.";
    }
    internal BusinessReview(Studio owner,string business,PackImage[] items,bool importing,Func<PackImage,bool> edited,bool worldDrafts=false,string? libraryAction=null){
        modelCount=items.Count(x=>x.Slot.Model!=null);
        Title="ViceLine Studio   ·   "+(libraryAction!=null?"Mod manager":worldDrafts?"World textures":importing?"Open business pack":"Export business pack");
        bool combined=items.Any(x=>x.Slot.Collection!=null);
        if(owner.IsVisible)Owner=owner;
        ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Math.Min(955,SystemParameters.WorkArea.Width);Height=Math.Min(715,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(720,Width);MinHeight=Math.Min(455,Height);
        Background=ColorOf("#18191D");FontFamily=owner.FontFamily;FontSize=13;
        var body=new DockPanel();Content=new Border{Background=Background,Padding=new Thickness(23,20,23,20),Child=body};
        void DockTo(UIElement child,Dock side){DockPanel.SetDock(child,side);body.Children.Add(child);}
        Button Btn(string label,Action action,bool primary=false){
            var b=new Button{Content=label,Style=(Style)owner.FindResource(typeof(Button)),Margin=new Thickness(6,0,0,0)};
            if(primary){b.Background=ColorOf("#C7FA75");b.Foreground=ColorOf("#182013");}
            b.Click+=(_,_)=>action();
            return b;
        }
        var header=new StackPanel();
        header.Children.Add(Text(worldDrafts?"REVIEW DRAFTS":importing?"REVIEW PACK":"EXPORT PACK",11,true,"#C7FA75"));
        header.Children.Add(Text(business,25,true));
        var note=Text(importing?"Review replacements before applying. Shared textures change everywhere they appear.":
            "Select the edits to save as PNGs. Shared textures can appear at other locations.",13,false,"#C4C6CF");
        if(modelCount!=0){
            if(importing)note.Text="Choose Load as drafts to stage models and textures together. Shared textures affect every location that uses them.";
            else note.Text=items.Length==modelCount?"Save the selected 3D changes and material colors in a ZIP.":
                "Save model groups and editable PNGs together. Choose Exclude models for a texture pack that opens in older editors.";
        }
        if(combined){
            note.Text="Choose Apply selected to install with backups. Select fewer designs to load drafts. Shared prints affect every garment that uses them.";
        }
        if(worldDrafts)note.Text="Includes drafts outside the current filter. Uncheck any you want to keep for later. Shared textures change everywhere they appear.";
        if(libraryAction!=null)note.Text=libraryAction=="Close"?"Preview the assets included in this mod.":"Choose which assets to manage. Adding the ZIP leaves game files unchanged.";
        note.Margin=new Thickness(0,4,0,14);header.Children.Add(note);DockTo(header,Dock.Top);
        var bottom=new DockPanel{Margin=new Thickness(0,16,0,0)};
        void End(UIElement b){DockPanel.SetDock(b,Dock.Right);bottom.Children.Add(b);}
        accept=Btn(libraryAction??(importing?"Apply selected…":"Save ZIP…"),()=>DialogResult=true,true);End(accept);
        load=Btn("Load as drafts",()=>{AsDrafts=true;DialogResult=true;});if(importing&&!worldDrafts&&libraryAction==null)End(load);
        var cancel=Btn("Cancel",()=>DialogResult=false);cancel.IsCancel=true;End(cancel);
        bottom.Children.Add(count);DockTo(bottom,Dock.Bottom);
        distance.Visibility=Visibility.Collapsed;
        distance.Margin=new Thickness(0,10,0,0);
        DockTo(distance,Dock.Bottom);
        var fields=new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.06,GridUnitType.Star)});
        fields.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        body.Children.Add(fields);
        var left=new DockPanel{Margin=new Thickness(0,0,15,0)};
        fields.Children.Add(left);
        var actions=new WrapPanel{Margin=new Thickness(-6,0,0,2)};
        void Choice(string label,bool check,Func<PackImage,bool> match,bool invertOthers=false){
            var b=Btn(label,()=>{
                choosing=true;
                try{
                    foreach(var (box,item) in choices.DistinctBy(c=>c.Toggle)){
                        if(match(item))box.IsChecked=check;
                        else if(invertOthers)box.IsChecked=!check;
                    }
                }
                finally{choosing=false;Update();}
            });
            b.Margin=new Thickness(6,0,0,6);
            if(modelCount!=0)b.Padding=new Thickness(9,8,9,8);
            actions.Children.Add(b);
        }
        Choice("All",true,_=>true);
        Choice("None",false,_=>true);
        if(combined){
            Choice("Wardrobe only",false,x=>x.Slot.Collection==null,true);
            Choice("Business only",false,x=>x.Slot.Collection!=null,true);
        }else if(items.Any(x=>x.Slot.Shared))Choice("Exclude shared",false,x=>x.Slot.Shared);
        if(modelCount!=0&&modelCount<items.Length)Choice("Exclude models",false,x=>x.Slot.Model!=null);
        DockPanel.SetDock(actions,Dock.Top);left.Children.Add(actions);
        var list=new StackPanel();
        left.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var right=new DockPanel{Margin=new Thickness(0,0,0,4)};
        Grid.SetColumn(right,1);fields.Children.Add(right);
        var info=new StackPanel{Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(info,Dock.Bottom);right.Children.Add(info);
        var title=Text("",16,true);var detail=Text("",12,false,"#BFC3CD");var warning=Text("",12,true,"#FFD397");
        var reference=Text("REFERENCE RENDER   ·   3D MODEL & MATERIAL COLORS",11,true,"#C7FA75");
        reference.Margin=new Thickness(0,0,0,4);reference.Visibility=Visibility.Collapsed;info.Children.Add(reference);
        detail.Margin=new Thickness(0,5,0,5);info.Children.Add(title);info.Children.Add(detail);info.Children.Add(warning);
        var image=new Image{Stretch=Stretch.Uniform};
        var frame=new Border{Background=ColorOf("#41434A"),Padding=new Thickness(14),CornerRadius=new CornerRadius(9),Child=image};
        frame.MouseLeftButtonDown+=(_,_)=>frame.Background=ColorOf(((SolidColorBrush)frame.Background).Color.R==65?"#DDDFE4":"#41434A");
        frame.ToolTip="Click to switch between a dark and light backdrop";right.Children.Add(frame);
        Button? current=null;
        foreach(var group in items.GroupBy(x=>(Model:x.Slot.Model!=null,Name:x.Slot.Model!=null?"3D models and materials":x.Slot.Section))
            .OrderByDescending(g=>g.Key.Model).ThenByDescending(g=>g.Key.Name=="Wardrobe collection").ThenBy(g=>g.Key.Name)){
            var section=Text(group.Key.Name+"   ·   "+group.Count().ToString("N0"),13,true,"#BFC3CD");section.Margin=new Thickness(2,9,0,6);list.Children.Add(section);
            foreach(var design in group.GroupBy(e=>e.Slot.Collection!=null?e.Slot.Title:e.Slot.Key)
                    .OrderByDescending(g=>g.Count()).ThenBy(g=>g.First().Slot.Title)){
                var members=design.OrderByDescending(e=>(long)e.Width*e.Height).ToArray();
                var entry=members[0];
                var slot=entry.Slot;
                var row=new DockPanel{Margin=new Thickness(0,0,6,4)};
                var toggle=new CheckBox{IsChecked=true,VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(3,9,6,9),Cursor=Cursors.Hand};
                AutomationProperties.SetName(toggle,"Include "+slot.Title+" "+slot.Key);
                foreach(var member in members)choices.Add((toggle,member));
                toggle.Checked+=(_,_)=>Update();toggle.Unchecked+=(_,_)=>Update();
                row.Children.Add(toggle);
                var label=new StackPanel();
                label.Children.Add(Text(slot.Title,13,true));
                var flags=new List<string>{slot.Model is {} m?m.Regions.Length==1?"1 archive region":$"{m.Regions.Length} archive regions":slot.Key};
                if(members.Length>1)flags[0]=$"{members.Length:N0} prints";
                if(slot.Shared)flags.Add("Shared");
                if(entry.Mode=="HIDE")flags.Add("Blank");
                if(!importing&&entry.Draft)flags.Add("Draft");
                if(worldDrafts&&entry.Mode=="RESTORE")flags.Add("Restore original");
                else if(importing&&members.Any(edited))flags.Add(slot.Model==null?"Replaces edit":"Already installed");
                label.Children.Add(Text(string.Join("  ·  ",flags),11,false,slot.Shared?"#FFD397":"#B8BDCA"));
                var view=new Button{Style=(Style)owner.FindResource(typeof(Button)),Content=label,Padding=new Thickness(10,8,10,8),
                    Background=ColorOf("#272930"),HorizontalContentAlignment=HorizontalAlignment.Left};
                AutomationProperties.SetName(view,"Preview "+slot.Title);
                view.SizeChanged+=(_,_)=>label.Width=Math.Max(60,view.ActualWidth-23);
                int cursor=-1;
                if(members.Length>1)view.ToolTip="Click again to cycle through matching prints";
                void Inspect(){
                    cursor=(cursor+1)%members.Length;
                    entry=members[cursor];slot=entry.Slot;
                    if(current!=null)current.Background=ColorOf("#272930");
                    current=view;view.Background=ColorOf("#35432D");image.Source=entry.Decode();
                    title.Text=slot.Title+(members.Length>1?$"   ·   {cursor+1} / {members.Length}":"");
                    reference.Visibility=slot.Model==null?Visibility.Collapsed:Visibility.Visible;
                    detail.Text=slot.Model?.Description??slot.File+"   ·   "+entry.Width+" × "+entry.Height+
                        (entry.Expanded?"   ·   Extended UV":"")+(entry.Mode=="HIDE"?"   ·   Blank print":"");
                    warning.Text=members.Length>1?"This selection applies to all "+members.Length+" prints. Click the design again to preview the next one.":
                        slot.Businesses.Length>1?"Shared by "+string.Join(", ",slot.Businesses.Take(6))+(slot.Businesses.Length>6?" and others":""):
                        slot.Shared?"Shared texture. Check the entire image for other buildings or outfits.":"";
                }
                view.Click+=(_,_)=>Inspect();row.Children.Add(view);list.Children.Add(row);
                if(current==null)Inspect();
            }
        }
        Update();
        if(libraryAction=="Close"){
            actions.Visibility=cancel.Visibility=Visibility.Collapsed;
            foreach(var choice in choices)choice.Toggle.Visibility=Visibility.Collapsed;
            accept.IsCancel=true;
        }
    }
}
