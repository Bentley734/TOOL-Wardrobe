using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Atelier;

public partial class WorldBrowser {
    private void BindDraft(bool modified){
        if(selected==null||current==null)return;
        var d=Draft;
        locked=true;
        Placement.Visibility=d?.Source!=null?Visibility.Visible:Visibility.Collapsed;
        KeepTop.Visibility=selected.Top>0?Visibility.Visible:Visibility.Collapsed;
        KeepTop.Content=$"Keep top strip ({selected.Top} px)";
        KeepTop.IsChecked=d?.KeepTop??false;
        Scale.Value=d?.Scale??100;PanX.Value=d?.X??0;PanY.Value=d?.Y??0;
        new[]{Fill,Fit,Stretch,Overlay}[d?.Mode??0].IsChecked=true;
        Restore.IsEnabled=lib.Changed.Contains(selected.Key)&&!Restoring;
        Discard.IsEnabled=d!=null;
        FileTitle.Text=d!=null?d.Restore?"Draft   ·   Restore original":"Draft   ·   "+d.File:
            lib.Changed.Contains(selected.Key)?"Installed replacement":"Original texture";
        FileTitle.ToolTip=FileTitle.Text;
        if(modified)Preview.IsChecked=true;
        locked=false;
        Compose();
        if(!modified)return;
        if(Tiles.SelectedItem is Card c)c.Label(Mark(selected));
        RebuildMenu(Scope);
        if(Scope=="drafts"&&d==null)SearchNow();
    }
    private void Place(object sender,RoutedEventArgs e){
        if(locked||!started||Draft is not {Source:not null} d)return;
        d.Mode=Overlay.IsChecked==true?3:Stretch.IsChecked==true?2:Fit.IsChecked==true?1:0;
        d.KeepTop=KeepTop.IsChecked==true;
        d.Scale=Scale.Value;d.X=PanX.Value;d.Y=PanY.Value;
        ScaleText.Text=$"{d.Scale:0}%";
        Preview.IsChecked=true;
        render.Stop();render.Start();
    }
    private void Compose(){
        render.Stop();preview=null;
        if(current==null||selected==null)return;
        try{
            var d=Draft;
            ScaleText.Text=$"{Scale.Value:0}%";
            preview=d==null?current:d.Restore?original:WorldLibrary.Layout(selected,d,current);
            ShowImage(this,new RoutedEventArgs());
        }catch(Exception ex){Texture.Source=null;Failure(ex);}
        Sync();
    }
    private void ShowImage(object sender,RoutedEventArgs e){
        if(!started||locked)return;
        Texture.Source=Original.IsChecked==true?original:preview;
        Zoom.IsEnabled=Export.IsEnabled=Texture.Source!=null;
        RenderObject();
        Sync();
    }
    private void ResetDraft(object sender,RoutedEventArgs e){
        if(selected==null||Working)return;
        if(sender==Restore)drafts[selected.Key]=new WorldDraft();
        else drafts.Remove(selected.Key);
        BindDraft(true);
        Report(sender==Restore?"Original ready to restore. Apply to confirm.":"Draft discarded.");
    }
    private void ImportClick(object sender,RoutedEventArgs e){
        if(!Inspector.IsEnabled||Working)return;
        var pick=new OpenFileDialog{Title="Replace world texture",Filter="Images|*.svg;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff",CheckFileExists=true};
        var target=selected;
        if(pick.ShowDialog(Window.GetWindow(this))!=true)return;
        if(selected!=target){Report("Selection changed. Select the intended texture and choose the image again.");return;}
        Import(pick.FileName);
    }
    private void Import(string path){
        if(Working||current==null||selected==null)return;
        try{
            var image=Path.GetExtension(path).Equals(".svg",StringComparison.OrdinalIgnoreCase)?
                SvgArtwork.Load(path,Math.Max(selected.W,selected.H)*2):Pixels.Load(path);
            bool exact=image.PixelWidth==selected.W&&image.PixelHeight==selected.H;
            drafts[selected.Key]=new WorldDraft{Source=image,File=Path.GetFileName(path),KeepTop=selected.Top>0&&!exact};
            BindDraft(true);
            Report(selected.Dx is 95 or 96?"Opaque HDR. Transparent areas appear black. Choose Overlay to retain the existing artwork.":
                exact?"Full-size draft. Transparent pixels and positions are preserved.":
                "Fill can crop image edges. Use Fit for the entire image or Overlay to keep the existing background.");
        }catch(Exception ex){Failure(ex);}
    }
    internal void DragArtwork(DragEventArgs e){
        e.Effects=!Working&&current!=null&&Lightbox.Visibility!=Visibility.Visible&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
        e.Handled=true;
    }
    internal void DropArtwork(DragEventArgs e){
        e.Handled=true;
        if(Lightbox.Visibility==Visibility.Visible)return;
        if(e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1&&File.Exists(paths[0]))Import(paths[0]);
        else Report("Drop one image onto the selected world texture.");
    }
    private void SaveImage(object sender,RoutedEventArgs e){
        if(selected==null||Working)return;
        if(render.IsEnabled)Compose();
        var image=sender==Save?original:Texture.Source as BitmapSource;
        if(image==null)return;
        var pick=new SaveFileDialog{Title="Save texture PNG",FileName=selected.File+(sender==Save?"-original.png":"-preview.png"),
            Filter="PNG image|*.png",DefaultExt=".png",AddExtension=true,OverwritePrompt=true};
        if(pick.ShowDialog(Window.GetWindow(this))!=true)return;
        try{
            if(!Path.GetExtension(pick.FileName).Equals(".png",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a .png file.");
            SavePage(image,pick.FileName);
            Report($"Saved {image.PixelWidth} × {image.PixelHeight}   ·   {pick.FileName}");
        }catch(Exception ex){Failure(ex);}
    }
    private static void SavePage(BitmapSource image,string path){
        string tmp=Path.Combine(Path.GetDirectoryName(path)!,".threadline-"+Guid.NewGuid().ToString("N")+".tmp");
        try{Pixels.Save(image,tmp);File.Move(tmp,path,true);}
        finally{File.Delete(tmp);}
    }
    private void Magnify(object sender,RoutedEventArgs e){
        if(Texture.Source==null||selected==null||searching)return;
        ImageTitle.Text=selected.Code+"    /    "+selected.Size+(Original.IsChecked==true?"    /    Original":"    /    Preview");
        Lightbox.Visibility=Visibility.Visible;Body.IsEnabled=false;Full.Source=Texture.Source;ZoomMode(false);
    }
    private void ZoomMode(bool native){
        ZoomPane.HorizontalScrollBarVisibility=ZoomPane.VerticalScrollBarVisibility=native?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
        NativeSize.Content=native?"Fit to window":"Actual size";
        Full.Width=native?selected!.W:double.NaN;
        Full.Height=native?selected!.H:double.NaN;
    }
    private void ChangeSize(object sender,RoutedEventArgs e)=>ZoomMode(double.IsNaN(Full.Width));
    private void CloseImage(object sender,RoutedEventArgs e){
        Lightbox.Visibility=Visibility.Collapsed;Body.IsEnabled=!Working;Full.Source=null;
    }
    internal void Shortcut(KeyEventArgs e){
        if(Working)return;
        if(Lightbox.Visibility==Visibility.Visible){
            if(e.Key==Key.Escape)CloseImage(this,e);
            return;
        }
        if(Stage.Visibility==Visibility.Visible){
            if(e.Key==Key.Escape){BackToLibrary(this,e);e.Handled=true;return;}
            if((Keyboard.FocusedElement is TextBox or Slider)&&!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))return;
            if(e.Key is Key.Left or Key.Right or Key.PageUp or Key.PageDown){
                WalkTexture(e.Key is Key.Left or Key.PageUp?LastTexture:NextTexture,e);
                e.Handled=true;return;
            }
        }
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
            switch(e.Key){
                case Key.O:ImportClick(this,e);break;
                case Key.F:if(Open3D)BackToLibrary(this,e);Query.Focus();Query.SelectAll();break;
                case Key.Enter:Review(false);break;
                case Key.S when Keyboard.Modifiers.HasFlag(ModifierKeys.Shift):SaveImage(Save,e);break;
                default:return;
            }
            e.Handled=true;
        }else if(Keyboard.FocusedElement is not TextBox){
            if(e.Key==Key.PageDown&&Next.IsEnabled){Turn(Next,e);e.Handled=true;}
            if(e.Key==Key.PageUp&&Prev.IsEnabled){Turn(Prev,e);e.Handled=true;}
        }
    }
    internal async void Review(bool undo){
        if(undo?!CanUndo:!CanApply)return;
        if(render.IsEnabled)Compose();
        if(!undo&&!CanApply)return;
        var t=selected;
        var confirmed=Draft;
        var image=preview;
        string question=undo?"Undo the last world install?\n\n"+Last:
            (Restoring?"Restore the original texture?":"Apply the selected texture?")+"\n\n"+
            t!.Name+"\n"+t.Key+"    ·    "+t.Size+"\n"+
            (Restoring?"Original texture":Draft!.File)+
            "\n\nAll uses of this texture will change. Check the whole image for other graphics. ViceLine Studio saves the original pack on its first edit."+
            (Drafts>1?" Other drafts will stay in the editor.":"");
        if(MessageBox.Show(Window.GetWindow(this),question+"\n\nClose VODKA and GTA VI before continuing.","ViceLine Studio   ·   World textures",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if(!undo&&(!CanApply||selected!=t||Draft!=confirmed||preview!=image)){
            Report("The selection changed. Review the new preview before installing.");return;
        }
        CloseImage(this,new RoutedEventArgs());
        try{await Commit(undo);}
        catch(Exception ex){
            Failure(ex);
            MessageBox.Show(Window.GetWindow(this),ex.Message,"ViceLine Studio   ·   World textures",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
    private async Task Commit(bool undo){
        Working=true;Body.IsEnabled=false;Sync();
        filter?.Cancel();tilesLoad?.Cancel();selection?.Cancel();
        var t=selected;
        var image=Restoring?null:preview;
        bool ok=false;
        try{
            using var tmp=new WorldLibrary.Temp();
            string? file=null;
            if(!undo&&image!=null){
                file=tmp.File("replacement.png");
                Pixels.Save(image,file);
            }
            void Progress(string message)=>Dispatcher.Invoke(()=>Report(message));
            await Task.Run(()=>{
                // A failed multi-pack undo can have restored some of its
                // members. Refresh the remaining undo point on that path too.
                try{
                    if(undo)WorldInstall.Undo(lib.PacksFound,Progress);
                    else WorldInstall.Apply(t!.Pack,t.Id,file,Progress);
                }finally{lib.RefreshHistory();}
            });
            if(!undo)drafts.Remove(t!.Key);
            ok=true;
        }finally{
            Body.IsEnabled=true;Working=false;
            if(ok||undo||current==null){
                RebuildMenu(Scope);
                filtered=Array.Empty<WorldTexture>();
                ShowPage(0);
                SearchNow(false,t?.Key);
            }
            Sync();
        }
        Report(undo?"Last world texture install undone.":"World texture verified. Launch VODKA to see it in the game.");
    }
}
