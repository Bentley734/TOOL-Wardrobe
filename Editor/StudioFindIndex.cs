using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace Atelier;

public partial class Studio {
    private static (object[] List,string Status) FindInLibraries(string scope,string query,Hit? current,string[] stars,string[] recent,
        (Company company,BusinessAsset[] assets)[] companies,Print[] prints,IReadOnlyList<WorldTexture> world,
        IReadOnlyList<RpfSlot>[] archives,CancellationToken token){
        bool all=scope=="all",empty=query.Length==0,home=empty&&all;
        bool list=scope=="saved"||scope=="recent"||home;
        var ids=scope=="saved"?stars:scope=="recent"?recent:stars.Take(6).Concat(recent.Take(5)).Distinct().ToArray();
        var wanted=list?ids.ToHashSet():null;
        if(list&&!home&&ids.Length==0)return (Array.Empty<Hit>(),scope=="saved"?
            "Select a result and choose Add favorite. You can also save the current asset from All.":"Assets opened through Find appear here.");
        var output=new Dictionary<string,(Hit hit,int rank)>();
        void Add(Hit h,int rank){
            if(list&&!wanted!.Contains(h.Id))return;
            if(!output.TryGetValue(h.Id,out var existing)||rank<existing.rank)output[h.Id]=(h,rank);
        }
        string[] words=query.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var (company,kind,terms)=WorldBusiness.ParseQuery(query);
        if(kind!=null)terms=terms.Prepend(kind).ToArray();
        var normalized=terms.Select(BusinessText).Where(t=>t.Length>0).ToArray();
        bool Match(string text)=>words.All(w=>text.Contains(w,StringComparison.OrdinalIgnoreCase));
        bool Need(char prefix)=>!list||ids.Any(k=>k.StartsWith(prefix+"/",StringComparison.Ordinal));
        var matchedPrints=new HashSet<string>();
        if((all||list||scope=="world")&&Need('c')){
            foreach(var c in Collections)if((!empty||list)&&Match(c.Name+" "+c.Hint))Add(CollectionHit(c),0);
        }
        if(scope!="archive"){
            foreach(var (c,assets) in companies){
                token.ThrowIfCancellationRequested();
                if(company!=null&&company!=c.Name)continue;
                if((all||list||scope=="business")&&(company==c.Name&&normalized.Length==0||Match(c.Name)))
                    Add(CompanyHit(c),company==c.Name?0:2);
                if(empty&&!list)continue;
                foreach(var a in assets){
                    if(!normalized.All(a.Matches))continue;
                    switch(a.Source){
                        case Uniform u when scope!="world":
                            Add(UniformHit(c.Name,u),u.Print.Key==query?0:u.Employee?2:4);
                            matchedPrints.Add(u.Print.Key);break;
                        case ModelSet m when scope!="world"&&scope!="prints":
                            Add(ModelHit(m),3);break;
                        case Cloth f when scope!="prints":Add(WorldHit(f.Texture),5);break;
                        case WorldTexture t when scope!="prints":Add(WorldHit(t),t.CounterScreen?2:3);break;
                    }
                }
            }
        }
        if((all||list||scope=="prints")&&Need('p')){
            foreach(var p in prints){
                token.ThrowIfCancellationRequested();
                if(list&&!wanted!.Contains("p/"+p.Key)||!list&&matchedPrints.Contains(p.Key))continue;
                if(!empty&&p.Key!=query&&!Match(p.Label+" "+p.Tags+" "+string.Join(" ",p.Looks.Select(l=>l.Tags))))continue;
                Add(PrintHit(p),p.Key==query?0:p.RawPage?8:6);
            }
        }
        // Keep matches ranked across sections without allocating a WPF row, thumbnail
        // or concatenated search string for every single item in a large game pack.
        var buckets=Enumerable.Range(0,10).Select(_=>new List<object>()).ToArray();
        if((all||list||scope=="world")&&Need('w')){
            var packNames=new Dictionary<WorldPack,string>();
            var known=words.Where(w=>w.StartsWith('#')).ToArray();
            var validId=known.Length==1&&int.TryParse(known[0].AsSpan(1),out var number)?number:-1;
            foreach(var t in world){
                token.ThrowIfCancellationRequested();
                if(list&&!wanted!.Contains("w/"+t.Key))continue;
                if(known.Length>0&&t.Id!=validId)continue;
                if(!empty){
                    if(!packNames.TryGetValue(t.Pack,out var names))
                        packNames[t.Pack]=names=t.Pack.Name+" "+t.Pack.Short+" "+t.CategoriesLabel;
                    if(!MatchesWorld(t,names,words))continue;
                }
                if((t.Business!=null||t.Pack.Group=="peds")&&output.ContainsKey("w/"+t.Key))continue;
                bool label=t.ObjectTitle!=null||t.Tag!=null||t.Business!=null;
                if(list)Add(WorldHit(t),1);
                else buckets[t.Key==query||t.Id==validId?1:label?6:9].Add(t);
            }
        }
        if((all||list||scope=="archive")&&Need('a')){
            var test=ArchiveBrowser.SearchTest(query);
            foreach(var records in archives){
                foreach(var r in records){
                    token.ThrowIfCancellationRequested();
                    if(!test(r)||list&&!wanted!.Contains(RecordId(r)))continue;
                    bool exact=r.Key.Equals(query,StringComparison.OrdinalIgnoreCase);
                    if(list)Add(RecordHit(r),1);
                    else buckets[exact?0:r.Garment?5:7].Add(r);
                }
            }
        }
        if(list){
            var sequence=ids.Where(output.ContainsKey).Select(k=>output[k].hit);
            if(home){
                if(current!=null)sequence=sequence.Prepend(current);
                sequence=sequence.Concat(Collections.Take(4).Select(CollectionHit));
            }
            var saved=sequence.DistinctBy(x=>x.Id).ToArray();
            return (saved,home?(current!=null?"Current asset   ·   ":"")+"Favorites, recent picks and collections":
                saved.Length==0?"No matching items in the available indexes.":saved.Length+" "+(scope=="saved"?"favorites":"recent picks"));
        }
        foreach(var (hit,rank) in output.Values.OrderBy(x=>x.hit.Title,StringComparer.OrdinalIgnoreCase))
            buckets[rank].Add(hit);
        var hits=buckets.SelectMany(b=>b).ToArray();
        return (hits,hits.Length==0?"No results. Try fewer words or another section.":
            hits.Length==1?"1 result":$"{hits.Length:N0} results");
    }
    private static bool MatchesWorld(WorldTexture t,string pack,string[] words){
        foreach(string w in words){
            if(w.StartsWith('#'))continue; // exact numeric IDs were checked above
            const StringComparison comparison=StringComparison.OrdinalIgnoreCase;
            if(t.FoodTerms?.Contains(w,comparison)==true||pack.Contains(w,comparison)||(w.Contains('#')&&t.Key.Contains(w,comparison))||
                t.Tag?.Contains(w,comparison)==true||t.Words?.Contains(w,comparison)==true||
                t.BusinessSearch?.Contains(w,comparison)==true||t.ObjectTitle?.Contains(w,comparison)==true||
                t.EncodingName.Contains(w,comparison)||t.Sheet.Contains(w,comparison))continue;
            if((t.IsPlate||t.Ad||char.IsDigit(w[0])||w.Contains('_')||w.Contains('#'))&&t.Search.Contains(w,comparison))continue;
            return false;
        }
        return true;
    }
}

