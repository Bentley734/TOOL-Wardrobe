using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Atelier;

public partial class WorldBrowser {
    internal WorldTexture? ActiveTexture=>selected;
    internal IReadOnlyList<WorldTexture> FinderTextures=>lib.Textures;
    internal bool LibraryLoading=>loading;
    internal async Task LoadBusinessCards(WorldTexture[] maps,CancellationToken token,Action<string,System.Windows.Media.Imaging.BitmapSource> show){
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,token);
        var stop=linked.Token;
        var catalog=lib;
        await thumbnails.WaitAsync(stop);
        try{
            await Task.Run(()=>catalog.Thumbnails(maps,stop,(t,img)=>
                Dispatcher.BeginInvoke(new Action(()=>{if(!stop.IsCancellationRequested)show(t.Key,img);}))),stop);
        }finally{thumbnails.Release();}
    }
    internal void FindCollection(string scope)=>OpenFilter(scope,"");
    internal void FindExact(WorldTexture t)=>OpenFilter(t.Pack.Group,t.Pack.Name+" #"+t.Id,t.Key);
}

public partial class ArchiveBrowser {
    internal RpfSlot? ActiveRecord=>Assets.SelectedItem as RpfSlot;
    internal IReadOnlyList<RpfSlot>? CachedRecords(bool fabric)=>fabric?garments:graphics;
    // Only load completed local indexes. A search must never kick off a game archive rebuild.
    private Task? finderLoading;
    internal Task ReadFinderIndexes(){
        if(finderLoading is { IsCompleted:false })return finderLoading;
        return finderLoading=ReadExisting();
    }
    private async Task ReadExisting(){
        foreach(bool fabric in new[]{true,false}){
            var file=EmbeddedStore.FileIndex(fabric);
            if(CachedRecords(fabric)!=null||!File.Exists(file)||
                fabric&&(!File.Exists(file+".colors")||!File.Exists(file+".shared")))continue;
            var list=await Task.Run(()=>EmbeddedStore.Load(fabric));
            if(Working||CachedRecords(fabric)!=null)continue;
            if(fabric){
                var old=ignore;
                try{
                    ignore=true;LoadFabrics();garments=list;LoadCategories();
                }finally{ignore=old;}
            }else graphics=list;
        }
    }
}

// Saved keys are opaque identifiers. They are only resolved against local catalogs,
// never interpreted as filenames, asset data, commands or user-supplied archive offsets.
internal sealed class FinderHistory {
    internal readonly List<string> Stars=new(),Recent=new();
    private readonly string path;
    internal FinderHistory(string path){
        this.path=path;
        if(!File.Exists(path))return;
        foreach(string line in File.ReadLines(path).Take(530)){
            if(line.Length is <3 or >800||line[1]!='\t'||line[0] is not ('*' or '>'))continue;
            var ids=line[0]=='*'?Stars:Recent;
            if(!ids.Contains(line[2..]))ids.Add(line[2..]);
        }
    }
    internal void Visit(string id){
        Recent.Remove(id);Recent.Insert(0,id);
        if(Recent.Count>24)Recent.RemoveRange(24,Recent.Count-24);
        Write();
    }
    internal void Toggle(string id){
        if(!Stars.Remove(id)){
            if(Stars.Count>=500)throw new IOException("The favorites list is full. Remove a favorite first.");
            Stars.Insert(0,id);
        }
        Write();
    }
    private void Write(){
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(temp,Stars.Select(x=>"*\t"+x).Concat(Recent.Select(x=>">\t"+x)));
            File.Move(temp,path,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
