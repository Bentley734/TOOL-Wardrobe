using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
namespace Atelier;
internal sealed record WorldPack(string Name);
internal sealed partial record WorldTexture(WorldPack Pack,int Id,int W,int H,int Dx=0,string Sheet=""){
 internal string? Tag {get;}=WorldLabels.Find(Pack.Name,Id,W,H);
 internal bool IsPlate=>Tag?.StartsWith("License plate")==true;
}
class Program{
 static void Require(bool value,string msg){if(!value)throw new Exception(msg);}
 static void Main(){
  var all=new List<WorldTexture>();
  foreach(string path in Directory.EnumerateFiles(".","*.ttpf.list")){
    var pack=new WorldPack(Path.GetFileNameWithoutExtension(path));
    foreach(var line in File.ReadLines(path)){
      var x=line.Split('\t');
      if (x[0]=="records") continue;
      all.Add(new WorldTexture(pack,int.Parse(x[0]),int.Parse(x[1]),int.Parse(x[2]),x.Length>3?int.Parse(x[3]):0,x.Length>5?x[5]:""));
    }
  }
  WorldBusiness.Index(all,CancellationToken.None);
  var classified=all.Where(t=>t.Business!=null).ToArray();
  var taco=classified.Where(t=>t.Business=="Taco Bomb").ToArray();
  Console.WriteLine($"Classification {classified.Length}/{all.Count}. Unique brands {classified.Select(t=>t.Business).Distinct().Count()}. Taco Bomb {taco.Length}.");
  foreach(var t in taco)Console.WriteLine($"{t.Pack.Name} #{t.Id} {t.BusinessKind} {t.BusinessTitle}");
  Require(taco.Length==19,"Taco Bomb missing");
  Require(classified.All(x=>WorldBusiness.Match(x.Business)==x.Business),"Alias split");
  Require(classified.All(x=>x.BusinessKind!=null&&x.BusinessTitle!=null&&x.BusinessSearch!=null),"Missing fields");
  foreach(var alias in new[]{"taco bell","Taco Bomb","tAcObOMb","TaCoBeLl","Taco-Bomb","Taco_Bomb"}){
   Require(WorldBusiness.Match(alias)=="Taco Bomb",alias);
   if(!alias.Contains('-')&&!alias.Contains('_')) Require(taco.All(t=>t.BusinessSearch!.Contains(alias,StringComparison.OrdinalIgnoreCase)),alias+" missing from search");
  }
  foreach(var query in new[]{"Taco","Taco Night","Taco Jonudo","Stepdad Taco","Taco Fuel","Carilla Taco","Taco truck",""}){
    Require(WorldBusiness.Match(query)!="Taco Bomb","Bad match "+query);
  }
  Require(WorldBusiness.Match("Hanks waffles")=="Hank’s Waffles"&&WorldBusiness.Match("Franks waffles")=="Frank’s Waffles","Waffles");
  var invalid=taco.Select(t=>new WorldTexture(t.Pack,t.Id,t.W+1,t.H)).ToArray();
  WorldBusiness.Index(invalid,CancellationToken.None);
  Require(!invalid.Any(t=>t.Business!=null),"Resolution mismatch");
  var wrong=taco.Select(t=>new WorldTexture(new WorldPack("x"+t.Pack.Name),t.Id,t.W,t.H)).ToArray();
  WorldBusiness.Index(wrong,CancellationToken.None);
  Require(!wrong.Any(t=>t.Business!=null),"Pack mismatch");
  try{WorldBusiness.Index(all,new CancellationToken(true));throw new Exception("Missing cancellation");}
  catch(OperationCanceledException){}
  foreach(var item in classified){
   foreach(var include in new[]{true,false}){
    var query=include?item.Business+" "+item.BusinessKind:item.Business!;
    var parsed=WorldBusiness.ParseQuery(query);
    Require(parsed.Name==item.Business&&parsed.Kind==(include?item.BusinessKind:null)&&parsed.Words.Length==0,"Query route "+query);
   }
  }
  var menu=WorldBusiness.ParseQuery("Taco   BELL mEnUs #9144");
  Require(menu.Name=="Taco Bomb"&&menu.Kind=="Menus"&&menu.Words.Single()=="#9144","Alias query route");
  var food=WorldBusiness.ParseQuery("Taco Bell bag");
  Require(food.Name=="Taco Bomb"&&food.Kind==null&&food.Words.Single()=="bag","Loose search");
  var unrelated=WorldBusiness.ParseQuery("Taco Bomb",false);
  Require(unrelated.Name==null&&unrelated.Kind==null&&unrelated.Words.SequenceEqual(new[]{"Taco","Bomb"}),"Unfiltered search");
  var empty=WorldBusiness.ParseQuery("");
  Require(empty.Name==null&&empty.Kind==null&&empty.Words.Length==0,"Cleared query");
  Console.WriteLine("Pass");
 }
}
