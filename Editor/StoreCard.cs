using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Atelier;

public partial class StoreCard : UserControl {
    public StoreCard()=>InitializeComponent();
    internal string Caption=>Label.Text;
    internal string Detail=>Summary.Text;
    internal bool Available=>Open.Visibility==Visibility.Visible&&Visibility==Visibility.Visible;
    internal FrameworkElement DetailsPanel=>Panel;
    private string copyText="";

    internal void Set(string? item,bool shop,string[]? shared=null){
        Flyout.IsOpen=false;
        Rows.ItemsSource=null;
        copyText=Cost.Text=Label.Text=Summary.Text=Title.Text=Note.Text="";
        Visibility=item==null?Visibility.Collapsed:Visibility.Visible;
        if(item==null)return;
        Unavailable.Visibility=Visibility.Visible;
        Open.Visibility=Visibility.Collapsed;
        Unavailable.ToolTip=null;
        if(!shop){
            Unavailable.Text="Character outfit · No shop link";
            return;
        }
        if(!Stores.Ready){
            Unavailable.Text=Stores.Error==null?"Looking up stores…":"Shop inventory unavailable";
            Unavailable.ToolTip=Stores.Error??"The first lookup reads the local story inventory in the background.";
            return;
        }
        // Shared material owners can have their own retail listing and also
        // affect child items. Keep each child's price and branches separate.
        var matches=new[]{item}.Concat(shared??Array.Empty<string>()).Select(Stores.Find)
            .OfType<Offer>().DistinctBy(x=>x.Item).ToArray();
        if(matches.Length==0){
            Unavailable.Text="No shop listed for this variant";
            return;
        }
        var first=matches[0];
        bool several=matches.Length>1;
        bool linked=first.Item!=item;
        string Price(Offer offer)=>offer.Price is int n?"$"+n.ToString("N0"):"";
        string count=first.Locations.Length==1?"1 location":first.Locations.Length+" locations";
        string summary=first.Locations.Length==1?first.Locations[0].Name:count;
        Label.Text=several?"Where to buy":first.Name;
        Cost.Text=several?"":Price(first);
        Summary.Text=several?matches.Length+" retail variants":(linked?"Matching variant":"Where to buy")+" · "+summary;
        Title.Text=several?"Shared fabric · "+matches.Length+" retail items":(first.Name+"   "+Cost.Text).TrimEnd();
        Note.Text=several?"Each variant has its own store inventory.":
            (linked?(shared?.Contains(first.Item)==true?"Linked garment ":"Matching retail version "):"Item ")+first.Item+"  ·  "+count;
        if(matches.Any(x=>x.SharedEyewear))Note.Text+="\nShared eyewear displays may also carry this item.";
        var branches=matches.SelectMany(m=>m.Locations.Select(b=>several?
            b with {Name=m.Name+"  "+Price(m)+"  ·  "+m.Item+"\n"+b.Name}:b)).ToArray();
        Rows.ItemsSource=branches;
        copyText=Title.Text+"\n"+Note.Text+"\n"+string.Join("\n",branches.Select(b=>b.Name+"  ·  "+b.Near+"  ·  "+b.Coordinates));
        AutomationProperties.SetName(Open,"Where to buy · "+Label.Text+" "+Cost.Text+" · "+Summary.Text);
        Open.ToolTip=Title.Text+"\n"+Note.Text+"\nView shops and coordinates";
        Open.Visibility=Visibility.Visible;
        Unavailable.Visibility=Visibility.Collapsed;
    }
    private void ShowLocations(object sender,RoutedEventArgs e){
        Copy.Content="Copy locations";
        Flyout.IsOpen=true;
    }
    private void Opened(object? sender,EventArgs e){Scroll.ScrollToTop();Scroll.Focus();}
    private void Dismiss(object sender,RoutedEventArgs e)=>Flyout.IsOpen=false;
    private void ClosePopup(object sender,RoutedEventArgs e){Flyout.IsOpen=false;Open.Focus();}
    private void PopupKeys(object sender,KeyEventArgs e){
        if(e.Key==Key.Escape){ClosePopup(sender,e);e.Handled=true;}
    }
    private void CopyList(object sender,RoutedEventArgs e){
        try{Clipboard.SetText(copyText.Replace("\n",Environment.NewLine));Copy.Content="Locations copied";}
        catch(ExternalException){Copy.Content="Clipboard busy · Retry";}
    }
}
