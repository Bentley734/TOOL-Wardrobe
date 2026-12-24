using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Atelier;

// Only editor chrome is themed. Artwork, color swatches and the neutral model
// backgrounds keep their original colors, including during a hover preview.
internal sealed record StudioTheme(string Key,string Name,string Accent,string Shell,string Panel,string Field,
    string Control,string Edge,string Selected,string Tint,string Muted){
    internal static readonly StudioTheme[] Choices={
        new("lime","Studio Lime","#C7FA75","#17181B","#1C1D21","#24252A","#303238","#41434B","#29312A","#35432D","#B7BAC3"),
        new("vice","Vice Pink","#FF8CC3","#191421","#231B2E","#30243D","#41304F","#584461","#432740","#57304C","#CCBBD5"),
        new("ocean","Atlantic","#62E2CE","#0D191D","#122328","#1A3036","#254149","#33555E","#193D3D","#1A514D","#ABC6CE"),
        new("dusk","After Hours","#BBACFF","#101423","#191E32","#232A42","#313955","#465274","#33305A","#423B68","#BEC3E1"),
        new("amber","Amber","#FFBD72","#1D1816","#27201D","#332A26","#453831","#594942","#433227","#583E28","#D2C1B6"),
        new("mono","Graphite","#E2E5EA","#101112","#191A1C","#232527","#303234","#45494D","#35393E","#41454A","#BDC0C6")
    };
    private static readonly Dictionary<string,SolidColorBrush> brushes=new();
    private static readonly Dictionary<string,SolidColorBrush> sources=new();
    internal static StudioTheme Load(string file){
        try{
            if(File.Exists(file)){
                string key=File.ReadAllText(file).Trim();
                return Choices.FirstOrDefault(p=>p.Key==key)??Choices[0];
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return Choices[0];
    }
    internal void Save(string file){
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,Key);
            File.Move(temp,file,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static SolidColorBrush Paint(string hex){
        var key=hex switch{
            "#C7FA75"=>"Lime","#18191D"=>"Shell","#182013"=>"AccentText",
            "#25272D" or "#272930" or "#292B31" or "#23252A"=>"Field",
            "#303238"=>"ControlFill","#383A42" or "#3B3D45"=>"Edge",
            "#29332A"=>"SelectedFill","#33402D" or "#35432D"=>"Tint",
            "#BDC1CB" or "#AFB3BD" or "#B7BAC3" or "#BCC0CA"=>"Mute",
            _=>""
        };
        return brushes.TryGetValue(key,out var brush)?brush:new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
    internal void Show(){
        var resources=Application.Current.Resources;
        void Set(string key,string hex){
            var color=(Color)ColorConverter.ConvertFromString(hex);
            // WPF freezes plain brushes placed in application resources.
            // Binding keeps the resource and existing generated cards live.
            if(!sources.TryGetValue(key,out var source)){
                sources[key]=source=new SolidColorBrush(color);
                var brush=new SolidColorBrush();
                BindingOperations.SetBinding(brush,SolidColorBrush.ColorProperty,
                    new Binding(nameof(source.Color)){Source=source,Mode=BindingMode.OneWay});
                brushes[key]=brush;
                resources[key]=brush;
            }else source.Color=color;
        }
        Set("Lime",Accent);Set("Shell",Shell);Set("PanelFill",Panel);Set("Field",Field);
        Set("ControlFill",Control);Set("Edge",Edge);Set("SelectedFill",Selected);
        Set("Tint",Tint);Set("Mute",Muted);Set("AccentText","#141519");
    }
}

public partial class Studio {
    private static string ThemeFile=>Path.Combine(Packs.Editor,"theme.txt");
    private StudioTheme selectedTheme=StudioTheme.Choices[0];
    private bool ThemeVisible=>ThemeLayer?.Visibility==Visibility.Visible;
    private void InitThemes(){
        selectedTheme=StudioTheme.Load(ThemeFile);
        selectedTheme.Show();
        ThemeOptions.ItemsSource=StudioTheme.Choices;
        ThemeOptions.SelectedItem=selectedTheme;
        ThemeButton.ToolTip="Theme   ·   "+selectedTheme.Name+"   Ctrl+,";
    }
    private void ShowThemes(object sender,RoutedEventArgs e){
        if(FinderVisible||!FinderAllowed)return;
        ThemeOptions.SelectedItem=selectedTheme;
        ThemeLayer.Visibility=Visibility.Visible;
        PositionThemes();
        ThemeOptions.UpdateLayout();
        (ThemeOptions.ItemContainerGenerator.ContainerFromItem(selectedTheme) as ListBoxItem)?.Focus();
    }
    private void PositionThemes(){
        if(!ThemeVisible||ThemeButton==null)return;
        var pt=ThemeButton.TranslatePoint(new Point(0,ThemeButton.ActualHeight),ThemeLayer);
        ThemeCard.Margin=new Thickness(Math.Max(12,pt.X-8),pt.Y+10,0,0);
    }
    private void PreviewTheme(object sender,SelectionChangedEventArgs e){
        if(ThemeVisible&&ThemeOptions.SelectedItem is StudioTheme choice)choice.Show();
    }
    private void ThemeHover(object sender,MouseEventArgs e){
        if(ItemsControl.ContainerFromElement(ThemeOptions,e.OriginalSource as DependencyObject) is ListBoxItem row)
            ThemeOptions.SelectedItem=row.DataContext;
    }
    private void ChooseTheme(object sender,MouseButtonEventArgs e){
        if(ItemsControl.ContainerFromElement(ThemeOptions,e.OriginalSource as DependencyObject) is not ListBoxItem row)return;
        ThemeOptions.SelectedItem=row.DataContext;e.Handled=true;EndTheme(true);
    }
    private void EndTheme(bool commit){
        if(commit&&ThemeOptions.SelectedItem is StudioTheme choice){
            try{choice.Save(ThemeFile);selectedTheme=choice;}
            catch(Exception ex){Error(ex);}
        }
        ThemeLayer.Visibility=Visibility.Collapsed;
        selectedTheme.Show();
        ThemeButton.ToolTip="Theme   ·   "+selectedTheme.Name+"   Ctrl+,";
        ThemeButton.Focus();
    }
    private void ThemeBackdrop(object sender,MouseButtonEventArgs e){
        if(e.OriginalSource==ThemeLayer){e.Handled=true;EndTheme(false);}
    }
    private bool ThemeKeys(KeyEventArgs e){
        if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.OemComma){
            if(ThemeVisible)EndTheme(false);else ShowThemes(ThemeButton,e);
            e.Handled=true;return true;
        }
        if(!ThemeVisible)return false;
        if(e.Key==Key.Escape)EndTheme(false);
        else if(e.Key is Key.Enter or Key.Space)EndTheme(true);
        else if(e.Key is Key.Up or Key.Down or Key.Home or Key.End or Key.Tab)return true;
        e.Handled=true;return true;
    }
}
