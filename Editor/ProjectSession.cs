using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Atelier;

public partial class Studio {
    private ProjectDisk projectDisk=new(Path.Combine(Packs.Editor,"Projects"));
    private readonly DispatcherTimer projectTimer=new(){Interval=TimeSpan.FromSeconds(4)};
    private Task projectWrite=Task.CompletedTask;
    private bool projectReady,projectBusy;
    private ProjectItem[] lastFrame=Array.Empty<ProjectItem>();
    private string? projectName,projectPath;
    private string studioTitle="";
    private bool ProjectLocked=>busy||World.Working||Archives.Working||World.Indexing||savingOriginal;

    private void InitProjects(){
        if(Environment.GetCommandLineArgs().Contains("--check"))return;
        studioTitle=Title;
        ContentRendered+=ResumeSession;
        Closed+=(_,_)=>projectTimer.Stop();
        projectTimer.Tick+=(_,_)=>AutoProject();
        PreviewKeyDown+=(_,e)=>{
            if(ThemeVisible||FinderVisible||!projectReady||projectBusy)return;
            if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.S){
                e.Handled=true;ManageProjects(true);
            }else if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)&&e.Key==Key.P){
                e.Handled=true;OpenProjects();
            }
        };
    }
    private void ProjectTitle(string? status=null){
        Title=studioTitle+(projectName==null?"":"   ·   "+projectName)+(status==null?"":"   ·   "+status);
    }
    private async void ResumeSession(object? sender,EventArgs e){
        ContentRendered-=ResumeSession;
        try{
            if(File.Exists(projectDisk.Recovery)){
                string path=projectDisk.Recovery;
                var last=projectDisk.Read(path,false);
                string note=$"Continue your unfinished session from {last.SavedUtc.ToLocalTime():g}?\n\n"+
                    ProjectDoc.Summary(last.Items)+"\n\nNo opens a clean session and keeps these drafts in Projects.";
                if(MessageBox.Show(this,note,"ViceLine Studio   ·   Recover drafts",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.Yes)==MessageBoxResult.Yes){
                    projectBusy=true;IsEnabled=false;ProjectTitle("Restoring drafts…");
                    var doc=await Task.Run(()=>projectDisk.Read(path));
                    await SetProjectQueue(doc.Items);
                    lastFrame=CaptureProject();
                    if(lastFrame.Length==0)projectDisk.ClearSession();
                    ProjectTitle("Recovered drafts");
                }else projectDisk.Park();
            }
        }catch(Exception ex){
            try{projectDisk.Park();}
            catch(Exception error){
                Error(new IOException("The previous recovery file could not be moved. Autosave is paused to preserve it.\n"+error.Message));
                return;
            }
            ProjectTitle();
            Error(new IOException("Could not recover this project. Its file is preserved in Editor\\Projects.\n"+ex.Message));
        }finally{
            IsEnabled=true;projectBusy=false;
            projectReady=!File.Exists(projectDisk.Recovery)||lastFrame.Length!=0;
            if(projectReady)projectTimer.Start();
        }
    }
    // The UI thread takes a cheap, immutable snapshot of coordinates, labels
    // and frozen image references. Only changed snapshots reach the disk worker.
    private Task StartAutosave(ProjectItem[] frame){
        if(frame.SequenceEqual(lastFrame))return Task.CompletedTask;
        var label=projectName??"Untitled session";
        return Task.Run(()=>{
            if(frame.Length==0)projectDisk.ClearSession();
            else projectDisk.Write(projectDisk.Recovery,label,true,frame);
            lastFrame=frame;
        });
    }
    private void AutoProject(){
        if(projectBusy||ProjectLocked||block||delay.IsEnabled||!projectWrite.IsCompleted)return;
        if(projectWrite.IsFaulted){
            _=projectWrite.Exception;
            ProjectTitle("Autosave failed · Save via Projects");
        }else if(projectWrite.Status==TaskStatus.RanToCompletion&&Title.EndsWith("Saving drafts…"))
            ProjectTitle(lastFrame.Length==0?null:"Autosaved");
        var frame=CaptureProject();
        if(frame.SequenceEqual(lastFrame))return;
        if(!projectWrite.IsFaulted)ProjectTitle("Saving drafts…");
        projectWrite=StartAutosave(frame);
    }
    private bool CloseProjects(){
        if(projectBusy)return false;
        Flush();
        var frame=CaptureProject();
        try{
            try{projectWrite.GetAwaiter().GetResult();}catch{ /* Retry the latest snapshot below. */ }
            if(!projectReady){
                if(frame.Length==0)return true;
                projectDisk.Park();
            }
            projectWrite=StartAutosave(frame);
            projectWrite.GetAwaiter().GetResult();
            return true;
        }catch(Exception ex){
            return MessageBox.Show(this,"Unable to save the latest drafts.\n\n"+ex.Message+
                "\n\nClose anyway and lose the unsaved changes?","ViceLine Studio   ·   Projects",
                MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
    }
    private void OpenProjects()=>ManageProjects(false);
    private async void ManageProjects(bool quick){
        if(projectBusy||!projectReady)return;
        if(ProjectLocked||trial!=null){
            MessageBox.Show(this,trial!=null?"Choose Use image or cancel the artwork preview before switching projects.":
                "Wait for the current operation to finish.", "ViceLine Studio   ·   Projects");
            return;
        }
        projectBusy=true;
        try{
            Flush();
            var frame=CaptureProject();
            string? name=projectName,path=projectPath;
            var action=ProjectChoice.Save;
            if(!quick||name==null||path==null||frame.Length==0){
                var dialog=new ProjectWindow(this,projectDisk.Files().OrderByDescending(f=>f.Doc.SavedUtc).ToArray(),frame,name);
                if(dialog.ShowDialog()!=true)return;
                action=dialog.Choice;path=dialog.Path;name=dialog.ProjectName;
            }
            IsEnabled=false;
            try{await projectWrite;}catch{ /* Each action writes a fresh snapshot if necessary. */ }
            projectWrite=Task.CompletedTask;
            if(action==ProjectChoice.Save){
                ProjectTitle("Saving project…");
                path??=projectDisk.NewPath();
                await Task.Run(()=>projectDisk.Write(path,name!,false,frame));
                projectDisk.ClearSession();
                projectName=name;projectPath=path;lastFrame=frame;
                ProjectTitle("Project saved");
                return;
            }
            // Park unsaved work before opening another document. Explicit
            // saves are stable snapshots and never overwritten by autosave.
            ProjectTitle("Preparing project…");
            await StartAutosave(frame);
            ProjectDoc? next=path==null?null:await Task.Run(()=>projectDisk.Read(path));
            await SetProjectQueue(next?.Items??Array.Empty<ProjectItem>());
            projectDisk.Park();
            projectName=next is {Recovery:false}?next.Name:null;
            projectPath=projectName==null?null:path;
            lastFrame=CaptureProject();
            ProjectTitle(next==null?"New session":next.Recovery?"Recovered drafts":"Project opened");
        }catch(Exception ex){
            IsEnabled=true;ProjectTitle("Check Projects");
            Error(ex);
        }finally{IsEnabled=true;projectBusy=false;}
    }
}

