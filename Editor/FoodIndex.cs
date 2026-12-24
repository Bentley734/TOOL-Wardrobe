using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
namespace Atelier;

internal sealed partial record WorldTexture {
    internal int FoodBits;
    internal string? FoodTerms;
    internal string? BrandHint;
}

internal static class FoodIndex {
    internal static readonly (string Name,string Terms,string Pattern)[] Rules={
        ("Meals & snacks","food meals snacks","burger|hotdog|hot_dog|fries|pizza|taco|burrito|sandwich|chicken|donut|doughnut|bakery|candy|chips|chocolate|cookie|snack|crisps|icecream|ice_cream|pastry|waffle|cereal|popcorn|bread|fruit|apple|banana|orangejuice|avocado|vegetable|cheese|meat|steak|fishfood|edible|food|noodles|sushi|salad|cake|ketchup|sauce"),
        ("Soft drinks","soda pop soft drinks beverages","ecola|cola|sprunk|soda|sodabottle|sodacan|fanta|sprite|pepsi|slush[a-z]*|energy_drink|energydrink|juice|gatorade|lemonade|jarritos|monsterdrink|7up|rootbeer"),
        ("Coffee & water","beverage drinks","coffee[a-z]*|espresso|latte|tea|icedtea|milkshake|smoothie|cappuccino|raine|waterbottle|bottledwater|water_bottle|fiji|watercooler"),
        ("Beer & liquor","alcohol alcoholic drinks booze beverages","beer[a-z]*|brew|lager|ale|piswasser|lavazas|wine|champagne|champ|whisky|whiskey|vodka|tequila|rum|gin|bourbon|cognac|liquor|cocktail|cider|brandy|alcohol|budweiser|modelo|corona|bud_light|heineken"),
        ("Dispensers & vending","dispenser machine fountain vending","vending[a-z]*|vend|dispenser|fountain_drink|sodamachine|soda_machine|sodafountain|coffeemachine|coffee_machine|slushmachine"),
        ("Menus & boards","menu boards restaurant","menus?|menuboard[a-z]*|menu_board|drive_thru_menu"),
        ("Cans","can cans","cans?|sodacan|beercan|drinkcan|tin_can"),
        ("Bottles","bottle bottles","[a-z]*bottles?|bottled"),
        ("Cases & packs","cases case multipack packs cartons boxes packaging","cases?|packs?|[a-z0-9]*pack|multipack|box|boxes|cartons?|crates?|pallet|stock|6pk|12pk|24pk"),
        ("Cups & wrappers","cup cups packaging","[a-z]*cups?|wrappers?|wrap|packaging|takeaway|takeout|paperbag|bag|tray")
    };
    static readonly Regex[] Tests=Rules.Select(r=>new Regex(@"(?<![a-z])(?:"+r.Pattern+@")(?![a-z])",RegexOptions.Compiled|RegexOptions.CultureInvariant)).ToArray();
    static readonly Dictionary<string,string[]> Aliases=Read();
    static Dictionary<string,string[]> Read(){
        using var file=new StreamReader(typeof(FoodIndex).Assembly.GetManifestResourceStream("Atelier.FoodAliases.tsv")!);
        return file.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(x=>x.TrimEnd('\r').Split('\t')).ToDictionary(x=>x[0],StringComparer.OrdinalIgnoreCase);
    }
    internal static void Label(WorldTexture t){
        Aliases.TryGetValue(t.Key,out var alias);
        if(alias==null&&t.Words==null&&t.Tag==null&&t.BusinessTitle==null)return;
        string s=$"{t.Words} {t.Tag} {t.BusinessKind} {t.BusinessTitle} {alias?[1]} {alias?[2]}".ToLowerInvariant().Replace(' ','_');
        if(s.Contains("coffee"))s=s.Replace("coffee_table","furniture").Replace("coffeetable","furniture").Replace("coffeehouse","cafe");
        int bits=0;
        for(int i=0;i<Tests.Length;i++)if(Tests[i].IsMatch(s))bits|=1<<i;
        bool drink=alias!=null||(bits&14)!=0||s.Contains("drink")||s.Contains("beverage");
        if(t.BusinessKind!="Packaging"&&!drink&&(bits&63)==0&&(t.Topic!="food"||s.Contains("furniture"))&&!s.Contains("grocery")&&!s.Contains("restaurant")&&!s.Contains("soda"))return;
        t.FoodBits=bits|1024|(drink?2048:0);
        t.BrandHint=alias?[1];
        t.FoodTerms="food "+(drink?"drink drinks beverage beverages ":"")+alias?[1]+" "+alias?[2]+" "+
            (s.Contains("ecola")||s.Contains("coca-cola")?"coke coca cola coca-cola ":"")+
            (s.Contains("sprunk")?"sprite ":"")+string.Join(" ",Rules.Where((r,i)=>(bits&(1<<i))!=0).Select(r=>r.Terms));
    }
}


