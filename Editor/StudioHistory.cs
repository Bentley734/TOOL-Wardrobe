using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Atelier;

public partial class Studio {
    private sealed record Step(string Name,Print Target,Look? Fit,Draft? Draft,bool Original,string[] Hidden);
    private readonly List<Step> past=new(),future=new();
    private Slider? gesture;
    private bool replay;
    private Step SnapshotOf(string action,Print target,Look? garment)=>new(action,target,garment,target.Pending?.Copy(),
        Before.IsChecked==true,garment==null?Array.Empty<string>():Keys(garment).Where(k=>IsHidden(garment,k)).ToArray());
    private static void Push(List<Step> stack,Step step){
        stack.Add(step);
        // Snapshot bitmaps are frozen and shared. Limit retained history on large imports.
        long retained=0;
        var seen=new HashSet<System.Windows.Media.Imaging.BitmapSource>();
        for(int i=stack.Count-1;i>=0;i--){
            if(stack[i].Draft is Draft d)
                foreach(var bmp in new[]{d.Source,d.Preview})if(seen.Add(bmp))retained+=4L*bmp.PixelWidth*bmp.PixelHeight;
            if(i<stack.Count-1&&(stack.Count-i>48||retained>240L*1024*1024)){stack.RemoveRange(0,i+1);break;}
        }
    }
    private void Remember(string name,Slider? slider=null){
        if(item==null||busy||replay)return;
        bool draggingSlider=slider!=null&&Mouse.LeftButton==MouseButtonState.Pressed;
        if(draggingSlider&&slider==gesture)return;
        gesture=draggingSlider?slider:null;
        Push(past,SnapshotOf(name,item,fit));future.Clear();HistoryButtons();
    }
    private void HistoryButtons(){
        UndoEdit.IsEnabled=past.Count>0&&!busy;
        RedoEdit.IsEnabled=future.Count>0&&!busy;
        UndoEdit.ToolTip=past.Count>0?"Undo "+past[^1].Name+"   ·   "+past[^1].Target.Key+"   Ctrl+Z":"Undo edit   Ctrl+Z";
        RedoEdit.ToolTip=future.Count>0?"Redo "+future[^1].Name+"   ·   "+future[^1].Target.Key+"   Ctrl+Y":"Redo edit   Ctrl+Y";
    }
    private void UndoEditClick(object sender,RoutedEventArgs e)=>Travel(false);
    private void RedoEditClick(object sender,RoutedEventArgs e)=>Travel(true);
    private void Travel(bool redo){
        if(busy||replay)return;
        CancelTrial();Flush();gesture=null;
        var from=redo?future:past;var to=redo?past:future;
        if(from.Count==0)return;
        replay=true;
        try{
            var step=from[^1];from.RemoveAt(from.Count-1);
            Push(to,SnapshotOf(step.Name,step.Target,step.Fit));
            step.Target.Pending=step.Draft?.Copy();
            if(step.Fit is Look garment){
                foreach(var k in Keys(garment))hidden.Remove(LayerID(garment,k));
                foreach(var k in step.Hidden)hidden.Add(LayerID(garment,k));
            }
            if(Queue.IsChecked==true)Populate(step.Target);
            if(!Queue.IsChecked.GetValueOrDefault()||step.Target.Pending!=null){
                JumpTo(step.Target,step.Fit);
                block=true;
                if(step.Original)Before.IsChecked=true;else After.IsChecked=true;
                block=false;SyncEdit();
            }else Draw();
            step.Target.Refresh();RefreshLayers();Buttons();
            Status.Text=(redo?"Redid ":"Undid ")+step.Name+"   ·   "+step.Target.Key;
        }finally{replay=false;}
    }
}
