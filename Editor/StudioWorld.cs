using System;
using System.Windows;
using System.Windows.Controls;

namespace Atelier;

public partial class Studio {
    private void SwitchSection(object sender,RoutedEventArgs e){
        if(!ready)return;
        Flush();
        bool world=WorldTab.IsChecked==true;
        bool directory=BusinessTab.IsChecked==true;
        if(!directory)businessThumbs?.Cancel();
        PackActions.Visibility=Businesses.Visibility=directory?Visibility.Visible:Visibility.Collapsed;
        bool archive=ArchiveTab.IsChecked==true;
        Archives.Visibility=archive?Visibility.Visible:Visibility.Collapsed;
        if(archive)Archives.Start(value=>Sections.IsEnabled=!busy&&!value);
        var clothes=world||directory||archive?Visibility.Collapsed:Visibility.Visible;
        foreach(var c in new FrameworkElement[]{Workspace,WardrobeStatus,Apply,Undo,UndoEdit,RedoEdit,Queued})
            c.Visibility=clothes;
        WorldActions.Visibility=World.Visibility=world?Visibility.Visible:Visibility.Collapsed;
        if(directory){ScanBuildings();ShowDirectory();}
        if(!world&&!directory)return;
        World.Sync=()=>{
            WorldSummary.Text=World.Drafts==0?"No drafts":World.Drafts==1?"1 draft":World.Drafts+" drafts";
            WorldUndo.IsEnabled=World.CanUndo;
            WorldUndo.ToolTip=World.Last==null?"Undo the last world texture install":"Undo "+World.Last;
            WorldApply.IsEnabled=World.CanApply;
            WorldApply.ToolTip="Choose Preview to review and install the selected draft.";
            WorldApply.Content=World.Restoring?"Restore texture":"Apply texture";
            ApplyAllDrafts.Visibility=World.Drafts>1?Visibility.Visible:Visibility.Collapsed;
            ApplyAllDrafts.IsEnabled=World.CanApplyAll;
            ApplyAllDrafts.Content=$"Apply all ({World.Drafts})";
            WorldSummary.Visibility=World.Drafts>1?Visibility.Collapsed:Visibility.Visible;
            Sections.IsEnabled=!World.Working&&!Archives.Working&&!busy;
            if(BusinessTab.IsChecked==true)RefreshPackButtons(BrandList.SelectedItem as Company);
        };
        World.Start();
    }
    private void ApplyWorld(object sender,RoutedEventArgs e)=>World.Review(false);
    private void ApplyDrafts(object sender,RoutedEventArgs e)=>World.ReviewDrafts(this);
    private void UndoWorld(object sender,RoutedEventArgs e)=>World.Review(true);
}
