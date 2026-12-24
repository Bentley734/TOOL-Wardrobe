using System.Threading;
using System.Threading.Tasks;

namespace Atelier;

public partial class Studio {
    private async Task InitStores(){
        using var cancelled=new CancellationTokenSource();
        void Stop(object? sender,System.EventArgs args)=>cancelled.Cancel();
        Closed+=Stop;
        try{
            await Stores.EnsureAsync(cancelled.Token);
            if(cancelled.IsCancellationRequested)return;
            Buy.Set(fit?.item,fit?.source=="shop");
            Archives.RefreshStores();
            if(Stores.Ready&&Search.Text.Length!=0&&!busy&&!block)Populate(matchFit:true);
        }finally{Closed-=Stop;}
    }
}
public partial class ArchiveBrowser {
    internal void RefreshStores(){
        if(ActiveRecord is {Garment:true} r)Buy.Set(r.Key,r.Shop,r.Inherited);
        if(Stores.Ready&&mode=="shirt"&&Search.Text.Length!=0&&!Working&&!ignore)Filter();
    }
}
