using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;

namespace Atelier;

internal enum ProjectChoice { Save, Open, New }

internal sealed class ProjectWindow:Window {
    internal ProjectChoice Choice {get;private set;}
    internal string? Path {get;private set;}
    internal string? ProjectName {get;private set;}
    internal ProjectWindow(Studio owner,ProjectFile[] files,ProjectItem[] frame,string? current){
        if(owner.IsVisible)Owner=owner;
        Title="ViceLine Studio   ·   Projects";
        ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Math.Min(790,SystemParameters.WorkArea.Width);
        Height=Math.Min(620,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(625,Width);MinHeight=Math.Min(505,Height);
        Background=StudioTheme.Paint("#18191D");FontFamily=owner.FontFamily;FontSize=13;
        var muted=StudioTheme.Paint("#BCC0CA");var accent=StudioTheme.Paint("#C7FA75");
        var fill=StudioTheme.Paint("#25272D");
        TextBlock Label(string text,double size=13,bool bold=false,Brush? color=null)=>new(){
            Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=TextWrapping.Wrap,Foreground=color??Brushes.White,VerticalAlignment=VerticalAlignment.Center};
        Button Button(string name,Action action,bool primary=false){
            var b=new Button{Content=name,Style=(Style)owner.FindResource(typeof(Button)),VerticalAlignment=VerticalAlignment.Center};
            if(primary){b.Foreground=StudioTheme.Paint("#182013");b.Background=accent;}
            b.Click+=(_,_)=>action();
            return b;
        }
        void Finish(ProjectChoice choice,string? path=null,string? label=null){
            Choice=choice;Path=path;ProjectName=label;DialogResult=true;
        }
        var body=new DockPanel();
        Content=new Border{Background=Background,Padding=new Thickness(24,20,24,20),Child=body};
        void DockIn(DockPanel parent,UIElement child,Dock side){
            DockPanel.SetDock(child,side);parent.Children.Add(child);
        }
        var top=new StackPanel();
        DockIn(body,top,Dock.Top);
        var title=new DockPanel();
        var next=Button("New session",()=>Finish(ProjectChoice.New));
        next.ToolTip="Keep unfinished work in Projects and clear the current drafts";
        DockIn(title,next,Dock.Right);
        title.Children.Add(Label("Projects",24,true));top.Children.Add(title);
        var desc=Label("Switch projects without installing changes. Unfinished edits stay available here.",13,false,muted);
        desc.Margin=new Thickness(0,5,0,19);top.Children.Add(desc);
        var currentPanel=new StackPanel();
        top.Children.Add(new Border{Child=currentPanel,CornerRadius=new CornerRadius(10),Background=fill,Padding=new Thickness(15)});
        var summary=new DockPanel{Margin=new Thickness(0,0,0,10)};
        DockIn(summary,Label(frame.Length==0?"Empty session":"Autosaves every 4 seconds",12,false,muted),Dock.Right);
        summary.Children.Add(Label("CURRENT DRAFTS",11,true,accent));
        currentPanel.Children.Add(summary);
        currentPanel.Children.Add(Label(ProjectDoc.Summary(frame),15,true));
        var row=new DockPanel{Margin=new Thickness(0,14,0,0)};
        var name=new TextBox{MaxLength=72,FontSize=14,Text=current??"New project",CaretBrush=Brushes.White,
            Foreground=Brushes.White,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(9,7,9,7),
            Background=StudioTheme.Paint("#18191D"),BorderBrush=StudioTheme.Paint("#383A42")};
        AutomationProperties.SetName(name,"Project name");
        void Save(){
            if(!ProjectDisk.ValidName(name.Text)||frame.Length==0)return;
            var title=name.Text.Trim();
            var existing=files.FirstOrDefault(f=>!f.Doc.Recovery&&string.Equals(title,f.Doc.Name,StringComparison.OrdinalIgnoreCase));
            if(existing!=null&&MessageBox.Show(this,"Replace the saved version of “"+title+"” with these drafts?",
                "Save project",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Finish(ProjectChoice.Save,existing?.Path,title);
        }
        var save=Button("Save project",Save,true);save.Margin=new Thickness(10,0,0,0);
        save.ToolTip="Type a different name to save a copy";
        save.IsEnabled=name.IsEnabled=frame.Length!=0;
        name.TextChanged+=(_,_)=>save.IsEnabled=ProjectDisk.ValidName(name.Text)&&frame.Length!=0;
        name.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Save();}};
        DockIn(row,save,Dock.Right);row.Children.Add(name);currentPanel.Children.Add(row);
        var caption=Label("Saved projects   ·   "+files.Length,15,true);caption.Margin=new Thickness(0,21,0,10);
        top.Children.Add(caption);
        var footer=new DockPanel{Margin=new Thickness(0,16,0,0)};
        var close=Button("Done",()=>DialogResult=false);close.IsCancel=true;
        DockIn(footer,close,Dock.Right);
        var hint=Label("Ctrl+S saves the current project. Choose a new name to save a copy.",12,false,muted);
        hint.Margin=new Thickness(0,0,14,0);footer.Children.Add(hint);DockIn(body,footer,Dock.Bottom);
        var cards=new StackPanel();
        if(files.Length==0){
            var empty=Label("Your saved projects and paused sessions will appear here.",13,false,muted);
            empty.Margin=new Thickness(16,17,16,17);
            cards.Children.Add(new Border{CornerRadius=new CornerRadius(8),Child=empty,BorderThickness=new Thickness(1),BorderBrush=StudioTheme.Paint("#383A42")});
        }
        foreach(var file in files){
            var doc=file.Doc;
            var card=new DockPanel();
            var open=Button(doc.Recovery?"Resume":"Open",()=>Finish(ProjectChoice.Open,file.Path));
            open.Margin=new Thickness(12,0,0,0);open.MinWidth=90;
            AutomationProperties.SetName(open,open.Content+" "+doc.Name);
            DockIn(card,open,Dock.Right);
            var info=new StackPanel();
            var line=Label(doc.Name,14,true);line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;
            info.Children.Add(line);
            var details=Label((doc.Recovery?"Autosave   ·   ":"")+doc.SavedUtc.ToLocalTime().ToString("g")+"   ·   "+
                ProjectDoc.Summary(doc.Items),12,false,muted);details.Margin=new Thickness(0,5,0,0);info.Children.Add(details);
            card.Children.Add(info);
            cards.Children.Add(new Border{Child=card,Background=fill,CornerRadius=new CornerRadius(8),
                Margin=new Thickness(0,0,8,7),Padding=new Thickness(14,12,14,12),ToolTip=file.Path});
        }
        body.Children.Add(new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Loaded+=(_,_)=>{if(name.IsEnabled){name.Focus();name.SelectAll();}};
    }
}

