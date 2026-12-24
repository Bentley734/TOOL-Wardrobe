using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace Atelier;

public partial class Studio {
    // A print ID can be used on several meshes. Visibility belongs only to
    // this fit, and never modifies the texture replacement queue.
    private readonly HashSet<(string item,string mesh,string key)> hidden=new();
    private static (string,string,string) LayerID(Look g,string key)=>(g.item,g.drawable,key);
    private bool IsHidden(Look g,string key)=>hidden.Contains(LayerID(g,key));
    private static string[] Keys(Look g)=>g.All.Select(l=>l.Key).Distinct().ToArray();
    private static string LayerName(Print p)=>p.Key switch {
        "0-290"=>"Lettering", "3-1376"=>"Crest", "2-1078"=>"Front emblem", "2-631"=>"Back slogan",
        "1-272"=>"Shop cap front", "3-144"=>"Shop cap side", _=>p.Label
    };
    private static bool SameFit(Look? a,Look? b)=>a!=null&&b!=null&&a.item==b.item&&a.drawable==b.drawable;
    private static SolidColorBrush Paint(string hex){
        return StudioTheme.Paint(hex);
    }
    private void RefreshLayers(){
        LayerList.Children.Clear();
        var g=fit;
        bool multi=g?.Partner!=null;
        LayerPanel.Visibility=multi?Visibility.Visible:Visibility.Collapsed;
        ReplaceLabel.Text=multi?"REPLACE PRINT   /   "+item!.Key:"REPLACE PRINT";
        if(!multi||g==null)return;
        bool originalView=Before.IsChecked==true;
        var ids=Keys(g);
        if(g.item=="1e8b042d")ids=ids.OrderBy(k=>k=="3-1376"?0:1).ToArray();
        foreach(string key in ids){
            var p=rows.First(r=>r.Key==key);
            bool selected=p==item,testing=selected&&trial!=null&&!originalView,off=!testing&&IsHidden(g,key);
            var panel=new DockPanel{LastChildFill=true,Margin=new Thickness(0,2,0,1)};
            var eye=new Grid{Width=19,Height=15};
            var path=Geometry.Parse("M1,7.5 Q9.5,-4 18,7.5 Q9.5,19 1,7.5 Z M12,7.5 A2.5,2.5 0 1 1 7,7.5 A2.5,2.5 0 1 1 12,7.5"+(off?" M2,0 L17,15":""));
            eye.Children.Add(new System.Windows.Shapes.Path{Data=path,Stroke=off?Paint("#A1A4AE"):(Brush)FindResource("Lime"),StrokeThickness=1.6});
            var eyeButton=new Button{Content=eye,Padding=new Thickness(8,0,8,0),Margin=new Thickness(5,0,0,0),
                Background=Paint(off?"#23252A":"#303238"),ToolTip=(off?"Show ":"Hide ")+key+" in the preview",Tag=key};
            AutomationProperties.SetName(eyeButton,(off?"Show print ":"Hide print ")+key);
            eyeButton.Click+=(_,_)=>ToggleVisibility(key);
            DockPanel.SetDock(eyeButton,Dock.Right);panel.Children.Add(eyeButton);
            var label=new Grid{Width=193};
            label.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(40)});
            label.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var thumb=new Border{CornerRadius=new CornerRadius(4),Padding=new Thickness(3),Height=29,
                Background=Paint(originalView?"#656970":p.Matte),Child=new Image{Source=originalView?p.Original:testing?trial!.Preview:p.Thumbnail,Stretch=Stretch.Uniform}};
            var info=new StackPanel{Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            info.Children.Add(new TextBlock{Text=LayerName(p),FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis,
                Foreground=selected?(Brush)FindResource("Lime"):Brushes.White});
            string state=testing?"Trying":off?"Hidden":originalView?"Original":p.Pending?.Mode=="HIDE"?"Blank queued":p.Pending!=null?"Queued":p.Installed=="HIDE"?"Blank":"Installed";
            info.Children.Add(new TextBlock{Text=p.Key+"   ·   "+state,FontSize=11,FontWeight=FontWeights.Normal,Foreground=Paint("#BCC0CA")});
            Grid.SetColumn(info,1);label.Children.Add(thumb);label.Children.Add(info);
            var edit=new Button{Content=label,Padding=new Thickness(5,4,5,4),Tag=key,ToolTip="Edit "+p.Label+" ("+p.Key+"). Drop an image on this row to replace only this print.",
                BorderBrush=selected?(Brush)FindResource("Lime"):Paint("#3B3D45"),Background=Paint(selected?"#29332A":"#25272D"),AllowDrop=true};
            AutomationProperties.SetName(edit,"Edit "+LayerName(p)+" "+key);
            edit.Click+=(_,_)=>EditLayer(key);
            edit.Drop+=(_,e)=>{e.Handled=true;EditLayer(key);if(item==p)DropFile(this,e);};
            panel.Children.Add(edit);LayerList.Children.Add(panel);
        }
    }
    private void JumpTo(Print target,Look? garment){
        if(item==target&&SameFit(garment,fit))return;
        var match=garment==null?null:target.Looks.FirstOrDefault(g=>SameFit(g,garment));
        if((match!=null&&!target.VisibleLooks.Contains(match))||(target.VisibleLooks.Length==0&&SelectedType!="")){
            block=true;
            if(match==null||match.Category!=SelectedType)GarmentType.SelectedIndex=0;
            if(PairsOnly&&match?.Partner==null)Models.IsChecked=true;
            block=false;
            Populate(target);
        }
        if(item==target){
            if(match!=null)Fits.SelectedItem=match;
            return;
        }
        jumpFit=match?.item;jumpMesh=match?.drawable;
        if(!Library.Items.Contains(target)){
            block=true;Search.Clear();
            if(target.Looks.Length>0)Models.IsChecked=true;else All.IsChecked=true;
            block=false;Populate(target);
        }else Library.SelectedItem=target;
        Library.ScrollIntoView(target);
    }
    private void EditLayer(string key){
        Flush();
        if(fit==null||busy||item?.Key==key||!Keys(fit).Contains(key))return;
        var target=rows.Single(r=>r.Key==key);
        JumpTo(target,fit);
    }
    private void ChangeEyes(string? key,bool off){
        if(fit==null||item==null||busy)return;
        Flush();
        if(key==null||key==item.Key)CancelTrial();
        var keys=Keys(fit).Where(k=>(key==null||key==k)&&IsHidden(fit,k)!=off).ToArray();
        if(keys.Length==0)return;
        Remember("layer visibility");
        foreach(string k in keys){
            if(off)hidden.Add(LayerID(fit,k));else hidden.Remove(LayerID(fit,k));
        }
        RefreshLayers();DrawSurface();Buttons();
    }
    private void ToggleVisibility(string key){
        if(fit!=null)ChangeEyes(key,trial!=null&&item?.Key==key&&Before.IsChecked!=true||!IsHidden(fit,key));
    }
    private void HideLayers(object sender,RoutedEventArgs e)=>ChangeEyes(null,true);
    private void ShowLayers(object sender,RoutedEventArgs e)=>ChangeEyes(null,false);
    private void RevealActive(){
        if(fit!=null&&item!=null)hidden.Remove(LayerID(fit,item.Key));
    }
    private void BlankClick(object sender,RoutedEventArgs e){
        CancelTrial();
        if(busy||item==null||item.Dx==83||item.Pending?.Mode=="HIDE"||item.Pending==null&&item.Installed=="HIDE")return;
        Flush();Remember("blank print");RevealActive();After.IsChecked=true;
        var blank=Pixels.Blank(item.BW,item.BH);
        item.Pending=item.Installed=="HIDE"?null:new Draft{Mode="HIDE",File="Blank for game",Source=blank,Preview=blank};
        string key=item.Key;
        bool queued=item.Pending!=null;
        SyncEdit();if(Queue.IsChecked==true)Populate();RefreshList();
        Status.Text=queued?"Blank print queued for "+key+". Apply changes to hide it on every garment sharing this ID.":"Returned to the installed blank print.";
    }
}
