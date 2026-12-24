using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Atelier;

internal sealed partial record WorldTexture {
    internal string? Business, SharedBusiness, BusinessKind, BusinessTitle, BusinessSearch;
    internal bool SharedAsset;
    internal bool BelongsTo(string business)=>Business==business||SharedBusiness==business;
    internal IEnumerable<string> BusinessNames {
        get {
            if(Business!=null)yield return Business;
            if(SharedBusiness!=null)yield return SharedBusiness;
        }
    }
    internal bool CounterScreen=>Dx==95&&BusinessKind=="Menus";
}

// A 3D model name describes the mesh, not necessarily its current tenant.
// Some "burgershot" storefronts carry Peewees or Chacey’s artwork. Use the
// actual print and the same pack + record + size safeguards as WorldLabels.
internal static class WorldBusiness {
    private sealed record Entry(string Business,string Kind,string Title,string? ScreenTerms=null,
        string? SharedBusiness=null,bool District=false);
    private static readonly Dictionary<(string Pack,int Id,int W,int H),Entry> Reviewed=Build();
    private static readonly Dictionary<string,string> BrandNames=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,string> SearchNames=new(StringComparer.Ordinal);

    static WorldBusiness(){
        foreach(var item in Reviewed.Values){
            Register(item.Business);
            if(item.SharedBusiness!=null)Register(item.SharedBusiness);
        }
        // Additional named businesses with signs and ads reviewed in WorldLabels.
        foreach(var brand in new[]{
            "Paradise Taxi","Brian’s Boat Storage","Sheepe!","Juice Loose",
            "Stepdad","Cougar’s Cave","Tucker’s","Ambrosia Raceway Park",
            "Snappy Saks","Cruzair","Ron Tufty Mattresses","Sweet Taytor Farm",
            "ManMan","Discount Jeff’s Center","Esperanza Insurance","University of Vice City",
            "Binco","Frontier Adventure Tour","Kingpin Bowl","Dino Golf",
            "Dorado Pawn Shop","Brad Law","Wheelz Car Wash","Endzone",
            "Marshland Animal Park","Quokka","Citrus Stop","Honest Nurses",
            "Badger","Henderson Law","Slinger","Watkins Auto Parts",
            "Grey Gulf","Eager Beaver","Hog House","Patriot Beer",
            "Vice City FM","FlyUS","Caipira","Hillside Winery",
            "Ledford Motorcycle Workshop","Buck’s Pawn Shop","Vice City Pawn","Suburban",
            "Circoloco Records Radio","Regal Furniture","Nerina’s Flowers","Gifts GoGo",
            "Little Cuba Liquor","Downtown Fashion Emporium","Big Rigatoni","Dollar Laundry",
            "The Captain’s Cabin","Stacked Storage","Belch","Lola’s Sweet Shop",
            "Super Friki","Edin Dollar Store","Party Popper","Luanne’s Fabrics and Crafts",
            "Pablo’s Barbers","Maximo Grill","Paper Trail","Touchdown Car Rentals",
            "Chuck’s Service Center","Fashion Flare","Metco Heating Solutions","McClane",
            "Rodrigo’s Hardware","Kikiwood Distribution","Rio Tailors","Little Capri Farm",
            "Barnacle Beauties","Hook, Line and Sinker","Fontane Tires","Antonio’s Auto Repairs",
            "Levelheaded Machining","Rosalina Cuban Cafe","Vice Electronics","Hog Stars",
            "Lakeside Food Market","Crafts by the Sea","Backyard Barbers","Mirlande Store",
            "Uppercuts","Ted’s Pediatric Dentistry","Vice City Boat Storage","Ambrosia Copperheads",
            "Downtown Style","Grease Nation","Hugo’s Motors","Coastal Auto Care",
            "Gelato Gels","Thrillbilly Mud Club","Tangelo Fruit Packing","The Vault",
            "Pilok",
        })Register(brand);

        Register("Taco Bomb","Taco Bell");
        Register("Burger Shot","Burger Shots");
        Register("Peewees","Peewee’s","Pee Wee","Pee Wees");
        Register("Marbles","Marble’s");
        Register("Chacey’s","Chacey");
        Register("Pollo Diablo","El Pollo Diablo");
        Register("Cluckin’ Bell","Clucking Bell");
        Register("Hank’s Waffles","Hank Waffles","Hank’s");
        Register("Frank’s Waffles","Frank Waffles","Frank’s");
        Register("Wiener Club","Weiner Club");
        Register("Chihuahua Hotdogs","Chihuahua Hot Dogs","Chihuahua Hot Dog");
        Register("Billie Bob’s","Billy Bob’s","Billie Bob");
        Register("Fin & Farm","Fin and Farm");
        Register("Bean Machine","The Bean Machine");
        Register("Calypso’s Crab House","Calypso’s","Calypso Crab House");
        Register("The Rusty Anchor","Rusty Anchor");
        Register("King Gator Adventure Golf","King Gator","King Gator Golf");
        Register("Hotbox","Hot Box");
        Register("24/7","24 7","24 Seven","24/7 Supermarket");
        Register("Globe Oil","Globe Oil Gas");
        Register("RON","Ron Oil","Ron Gas");
        Register("Xero","Xero Gas","Xero Oil");
        Register("Alpha Gasoline","Alpha Gas");
        Register("LTD","Limited Gasoline","LTD Gasoline","LTD Gas");
        Register("Fleeca","Fleeca Bank");
        Register("Lombank","Lom Bank");
        Register("ShoreFront","Shore Front");
        Register("eCola","E Cola","E-Cola");
        Register("Weazel News","Weazel");
        Register("Pißwasser","Pisswasser","Piss Wasser");
        Register("Delights Cabaret","Delights");
        Register("Bump & Grind","Bump and Grind");
        Register("The Cherry Popper Ice Cream Company","Cherry Popper","Cherry Popper Ice Cream");
        Register("Tucker’s","Tucker");
        Register("Chuck Hapley’s","Chuck Hapley");
        Register("Boone Speedway","Boone");
        Register("Logger Beer","Logger");
        Register("Mr Enigma","Mister Enigma");
        Register("Steamboat Beer","Steamboat");
        Register("Cerveza Barracho","Barracho");
    }

    private static string Fold(string name)=>new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static void Register(string name,params string[] aliases){
        if(aliases.Length==0&&SearchNames.ContainsKey(name))return;
        var terms=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var value in aliases.Prepend(name)){
            var folded=Fold(value);
            BrandNames[folded]=name;
            terms.Add(value);
            terms.Add(value.Replace('’','\''));
            terms.Add(value.Replace("’",""));
            terms.Add(folded);
        }
        SearchNames[name]=string.Join(" ",terms);
    }

    internal static string? Match(string? text)=>
        !string.IsNullOrWhiteSpace(text)&&BrandNames.TryGetValue(Fold(text),out var name)?name:null;

    private static readonly HashSet<string> Kinds=new(Reviewed.Values.Select(x=>x.Kind),StringComparer.OrdinalIgnoreCase);

    // Prefer the longest complete brand, then a section name, then any
    // additional words. For example "Taco Bell Menus #9144".
    internal static (string? Name,string? Kind,string[] Words) ParseQuery(string text,bool recognize=true){
        var words=text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(recognize){
            for(int count=Math.Min(8,words.Length);count>0;count--){
                var name=Match(string.Join(" ",words,0,count));
                if(name==null)continue;
                string? kind=null;
                if(count<words.Length&&Kinds.TryGetValue(words[count],out kind))count++;
                return (name,kind,words[count..]);
            }
        }
        return (null,null,words);
    }

    private static Entry? FromLabel(string? tag){
        if(tag==null)return null;
        int split=tag.IndexOf(" · ",StringComparison.Ordinal);
        if(split<0)return null;
        var type=tag[..split];
        var kind=type switch{"Billboard"=>"Billboards","Sign"=>"Signs","Poster"=>"Posters",_=>null};
        if(kind==null)return null;
        string text=tag[(split+3)..];
        int slogan=text.IndexOf(" – ",StringComparison.Ordinal);
        var name=Match(slogan<0?text:text[..slogan]);
        if(name==null)return null;
        return new Entry(name,kind,slogan<0?type:type+" · "+text[(slogan+3)..]);
    }

    private static string Keywords(Entry entry){
        var kind=entry.Kind switch{
            "Packaging"=>"packages takeaway takeout take out wrappers",
            "Storefronts"=>"store exterior shop building",
            "Signs"=>"signage",
            "Menus"=>"food restaurant ordering",
            "Posters"=>"ads flyers",
            "Billboards"=>"ads advertising",
            "Interiors"=>"inside walls",
            _=>""
        };
        var extra=entry.Title.Contains("Drive-thru",StringComparison.OrdinalIgnoreCase)
            ?" drive thru drivethru drive-through drive through":"";
        if(entry.Title.Contains("cup",StringComparison.OrdinalIgnoreCase))extra+=" cups drinks beverage";
        if(entry.Title.Contains("bag",StringComparison.OrdinalIgnoreCase))extra+=" bags";
        if(entry.Title.Contains("Fountain",StringComparison.Ordinal))
            extra+=" drink drinks soda pop beverage dispenser machine labels taps ecola";
        if(entry.Title.Contains("distant",StringComparison.Ordinal))
            extra+=" lod slod distance far";
        if(entry.SharedBusiness!=null)extra+=" shared "+SearchNames[entry.SharedBusiness];
        if(entry.District)extra+=" shared district buildings";
        if(entry.ScreenTerms!=null)
            extra+=" indoor inside interior counter overhead digital screens displays TVs menu boards menuboard panels illuminated HDR BC6H "+entry.ScreenTerms;
        return $"{SearchNames[entry.Business]} {entry.Kind} {entry.Title} {kind}{extra}";
    }

    internal static void Index(IEnumerable<WorldTexture> textures,CancellationToken stop){
        foreach(var t in textures){
            stop.ThrowIfCancellationRequested();
            if(t.IsPlate||t.Sheet.Length!=0)continue;
            if(!Reviewed.TryGetValue((t.Pack.Name.ToLowerInvariant(),t.Id,t.W,t.H),out var entry))
                entry=FromLabel(t.Tag);
            if(entry==null||entry.ScreenTerms!=null&&t.Dx!=95)continue;
            t.Business=entry.Business;
            t.SharedBusiness=entry.SharedBusiness;
            t.SharedAsset=entry.SharedBusiness!=null||entry.District;
            t.BusinessKind=entry.Kind;
            t.BusinessTitle=entry.Title+(entry.SharedBusiness!=null?" · Shared with "+entry.SharedBusiness:
                entry.District?" · Shared with nearby buildings":"");
            t.BusinessSearch=Keywords(entry);
        }
    }

    private const string I0="ttdb_interiors_0_3.ttpf";
    private const string I1="ttdb_interiors_1_3.ttpf";
    private const string I2="ttdb_interiors_2_3.ttpf";
    private const string I3="ttdb_interiors_3_3.ttpf";
    private const string M0="ttdb_maps_0_7.ttpf";
    private const string M1="ttdb_maps_1_7.ttpf";
    private const string M2="ttdb_maps_2_7.ttpf";
    private const string M3="ttdb_maps_3_7.ttpf";
    private const string M4="ttdb_maps_4_7.ttpf";
    private const string M5="ttdb_maps_5_7.ttpf";
    private const string M6="ttdb_maps_6_7.ttpf";
    private const string M7="ttdb_maps_7_7.ttpf";
    private const string P0="ttdb_props_0_3.ttpf";
    private const string P1="ttdb_props_1_3.ttpf";
    private const string P2="ttdb_props_2_3.ttpf";
    private const string P3="ttdb_props_3_3.ttpf";

    private static Dictionary<(string Pack,int Id,int W,int H),Entry> Build(){
        var rows=new Dictionary<(string Pack,int Id,int W,int H),Entry>();
        void Link(Entry entry,params (string Pack,int Id,int W,int H)[] textures){
            foreach(var key in textures)rows.Add(key,entry);
        }
        void Add(string business,string kind,string title,params (string Pack,int Id,int W,int H)[] textures)=>
            Link(new Entry(business,kind,title),textures);

        Add("Taco Bomb","Signs","Restaurant logo sign",(P0,8410,512,256));
        Add("Taco Bomb","Signs","Drive-thru sign",(M0,8993,1024,1024));
        Add("Taco Bomb","Storefronts","Drive-thru storefront (distant)",(M0,11358,512,512));
        // The distant models use baked textures. The outermost district tiles
        // include other buildings, so keep that visible when editing or exporting.
        Add("Taco Bomb","Storefronts","Storefront and roadside sign (distant)",(M0,4106,256,512));
        Add("Taco Bomb","Storefronts","Storefront trim (distant)",(M2,17639,512,512),(M3,11399,512,512));
        Link(new Entry("Taco Bomb","Storefronts","District exterior (distant)",District:true),
            (M1,11095,1024,1024),(M3,16225,512,512),(M5,12626,1024,1024),(M6,373,1024,1024));
        Add("Taco Bomb","Interiors","Walls and window blinds (distant)",
            (M1,5543,256,256),(M1,8944,256,256),(M5,16233,256,256),(M6,2427,256,256));
        // One record per shared atlas. The 24/7 distant machine uses a model
        // tint instead, so the small baked texture only belongs to Taco Bomb.
        Link(new Entry("Taco Bomb","Props","Fountain headers and side logos",SharedBusiness:"24/7"),
            (P1,3710,1024,512));
        Link(new Entry("Taco Bomb","Props","Fountain tap labels",SharedBusiness:"24/7"),
            (P2,2762,1024,1024));
        Add("Taco Bomb","Props","Fountain dispenser (distant)",(P2,10623,128,128));
        Add("Taco Bomb","Signs","Illuminated taco logo",(M4,9423,1024,1024));
        Add("Taco Bomb","Signs","Taco slogan lettering",(M7,12847,512,512));
        Add("Taco Bomb","Signs","Taco slogan lettering (distant)",(M2,15234,128,128));
        // Each overhead display has its own emissive material. Order by physical
        // position, including both Favorites boards. Keep drive-thru artwork separate.
        void Screen(string pack,int id,string label,string terms) =>
            rows.Add((pack,id,1024,512),new Entry("Taco Bomb","Menus",label,terms));
        Screen(P3,4003,"01 · Burrito Binge","sharing combo bellyload burritos left");
        Screen(P1,3188,"02 · Favorites 1–2","the detonator el gusto eruption tacos favourites");
        Screen(P0,4873,"03 · Favorites 3–5","the ruiner bean blast burrito beef-ish bazooka favourites");
        Screen(P2,1251,"04 · Specialties","salsa dynamite belly buster quesadillas");
        Screen(P3,11228,"05 · Sharing","da bomb loco combo");
        Screen(P1,8494,"06 · Extras & Cheese Bombs","sides dips desserts drinks right");
        Add("Taco Bomb","Menus","Drive-thru menu",(M1,15755,1024,1024));
        Add("Taco Bomb","Menus","Menu board",(M3,14077,1024,1024));
        Add("Taco Bomb","Menus","Menu board (distant)",(M3,11282,256,256));
        Add("Taco Bomb","Menus","Table menu",(P2,9144,512,512));
        Add("Taco Bomb","Packaging","Takeout bag",(P0,3615,512,512));
        Add("Taco Bomb","Packaging","Soda cup",(P3,514,256,256));
        Add("Taco Bomb","Packaging","Drinkable soda cup",(P3,9672,1024,1024));
        Add("Taco Bomb","Billboards","Explosive Flavor billboard",(M0,3735,2048,1024));
        Add("Taco Bomb","Posters","The Ruiner poster",(I1,2647,1024,1024));
        Add("Taco Bomb","Posters","The Detonator poster",(I2,323,1024,256));
        Add("Taco Bomb","Posters","Pick up Tac-Go poster",(I2,480,1024,1024));
        Add("Taco Bomb","Posters","Da Bomb combo poster",(I3,1322,1024,1024));
        Add("Taco Bomb","Posters","Burrito Binge poster",(I3,1644,1024,1024));

        Add("Burger Shot","Packaging","Drinkable soda cup",(P0,8386,1024,1024));
        Add("Burger Shot","Packaging","Takeout bag",(P2,5392,512,512));
        Add("Burger Shot","Packaging","The Big Shot burger box",(P1,9423,128,128));
        Add("Burger Shot","Billboards","Bleedin’ Tasty billboard",(M0,3172,2048,1024));
        Add("Burger Shot","Billboards","Kill Your Hunger billboard",(M1,884,2048,1024));
        Add("Burger Shot","Posters","Kill Your Hunger and The Bleeder",(M3,7033,1024,1024));
        Add("Burger Shot","Posters","Paired burger posters",(M5,5074,1024,1024));
        Add("Burger Shot","Interiors","Jumbo wall lettering",(I2,793,1024,1024));
        Add("Burger Shot","Interiors","A shot a day wall lettering",(I3,5002,1024,1024));
        Add("Burger Shot","Interiors","You miss the shots wall lettering",(I3,703,1024,1024));
        Add("Burger Shot","Interiors","Children’s drawings",(I1,1567,1024,1024),(I1,3085,1024,1024));

        Add("Peewees","Packaging","Drinkable soda cup",(P1,4485,1024,1024));
        Add("Peewees","Packaging","Fries carton",(P2,10111,512,256));
        Add("Peewees","Packaging","Food box",(P2,6307,1024,512));
        Add("Peewees","Packaging","Fried chicken box",(P2,8016,512,512));
        Add("Peewees","Packaging","Takeout bag",(P3,2034,512,512));
        Add("Peewees","Menus","Table menu",(P0,7571,256,256));
        Add("Peewees","Signs","Rooster logo",(I3,2848,1024,1024));
        Add("Peewees","Posters","Flock Box posters",(I0,1875,1024,1024));
        Add("Peewees","Interiors","Chicken slogan wall lettering",(I0,1889,1024,1024),(I0,3008,1024,1024));
        Add("Peewees","Menus","Order board",(M0,9314,256,256));
        Add("Peewees","Menus","Menu and logo",(M0,9749,256,128));
        Add("Peewees","Signs","Drive-thru sign",(M2,1256,1024,512));
        Add("Peewees","Menus","Menu board",(M2,3133,1024,512),(M7,9466,256,256));
        Add("Peewees","Signs","Drive-thru decals",(M2,14709,256,256));
        Add("Peewees","Signs","Mobile ordering sign",(M3,11915,256,256));
        Add("Peewees","Posters","Rebel Rooster and Hotbox delivery",(M0,7230,1024,1024));
        Add("Peewees","Menus","Fried chicken menu",(M6,8561,1024,1024));
        Add("Peewees","Menus","Fried chicken menu (distant)",(M5,6554,256,256));
        Add("Peewees","Menus","Menu boards",(M7,11451,512,512));
        Add("Peewees","Signs","Logo panels",(M7,9583,1024,1024));
        Add("Peewees","Billboards","Pink chicken billboard",
            (M1,3072,2048,1024),(M1,3909,2048,1024),(M5,17205,2048,1024),(M6,13126,2048,1024));
        Add("Peewees","Billboards","Taste of Victory billboard",(M2,12563,2048,1024),(M3,706,2048,1024));

        Add("Marbles","Packaging","Drinkable soda cup",(P0,7374,1024,1024));
        Add("Marbles","Signs","Restaurant sign",(P3,317,512,256));
        Add("Marbles","Menus","Table menu",(P1,3236,256,256));
        Add("Marbles","Menus","Menu board",(P1,4565,128,128),(I3,2838,1024,1024),(M2,14916,1024,1024));
        Add("Marbles","Menus","Table menu insert",(P2,5136,128,128));
        Add("Marbles","Packaging","Takeout bag",(P3,3647,512,512));
        Add("Marbles","Signs","Breakfast signs",(M2,207,1024,1024),(M3,9294,512,512));
        Add("Marbles","Posters","Family Sack posters",(M3,625,1024,1024));
        Add("Marbles","Posters","Big Ball ads",(M3,12452,1024,1024));
        Add("Marbles","Billboards","Burger billboard",(M3,3282,2048,1024));
        Add("Marbles","Signs","Restaurant flags",(M2,9301,256,256));
        Add("Marbles","Signs","Drive-thru lettering",(M7,446,256,256));
        Link(new Entry("Marbles","Signs","Store signs",SharedBusiness:"24/7"),
            (M6,4061,256,256),(M2,8898,256,256),(M6,6733,256,256));

        Add("Chacey’s","Packaging","Drinkable soda cup",(P0,329,1024,1024));
        Add("Chacey’s","Menus","Table menu",(P1,4724,256,256));
        Add("Chacey’s","Packaging","Takeout bag",(P2,6183,512,512));
        Add("Chacey’s","Packaging","Food box",(P3,2892,256,256));
        Add("Chacey’s","Packaging","Lasso Fries carton",(P2,1237,512,256));
        Add("Chacey’s","Posters","Prairie Sandwich poster",(P0,5630,64,128),(P2,6265,256,512));
        Add("Chacey’s","Signs","Drive-thru logo",(M0,17329,1024,1024));
        Add("Chacey’s","Signs","Drive-thru sign",(M1,3209,1024,1024),(M3,2344,128,128));
        Add("Chacey’s","Signs","Cowboy logo and sandwich mural",(M2,7589,512,512),(M5,7524,2048,2048),(M7,12705,512,512));
        Add("Chacey’s","Signs","Hungry sign",(M2,12337,1024,1024));
        Add("Chacey’s","Menus","Menu board",(M2,15617,1024,1024));
        Add("Chacey’s","Menus","Menu board (distant)",(M6,10060,256,256));
        Add("Chacey’s","Storefronts","Restaurant exterior (distant)",(M4,8995,256,256));
        Add("Chacey’s","Posters","Rancher poster",(M4,13549,1024,1024));
        Add("Chacey’s","Posters","Grazing Box ad",(M4,15618,1024,1024));
        Add("Chacey’s","Signs","Restaurant signs",(M5,4751,128,128));
        Add("Chacey’s","Posters","Dining ads",(M6,958,256,256));
        Add("Chacey’s","Posters","Great Meat and Prairie Sandwich",(I3,4425,1024,1024));
        Add("Chacey’s","Billboards","Hungry billboard",(M4,9088,2048,1024),(M5,3421,2048,1024));

        Add("Pollo Diablo","Packaging","Drinkable soda cup",(P1,2955,1024,1024),(P2,5162,1024,1024));
        Add("Pollo Diablo","Signs","Restaurant logo",(P3,1261,512,256),(M0,1834,1024,512),(M0,12165,128,64));
        Add("Pollo Diablo","Packaging","Takeout bag",(P0,258,512,512));
        Add("Pollo Diablo","Packaging","Fries carton",(P3,5193,512,256));
        Add("Pollo Diablo","Menus","Table menu",(P3,6734,256,256));
        Add("Pollo Diablo","Posters","Devil posters",(I1,1073,1024,1024));
        Add("Pollo Diablo","Posters","Cuban Sandwich poster",(I0,5099,1024,1024));
        Add("Pollo Diablo","Interiors","Serving Satan wall lettering",(I2,3595,1024,1024));
        Add("Pollo Diablo","Signs","Rooster logo",(M0,14233,1024,1024),(M5,1543,128,128),(M6,3664,1024,1024));
        Add("Pollo Diablo","Signs","Drive-thru sign",(M4,10544,512,512),(M5,3052,1024,1024));
        Add("Pollo Diablo","Menus","Menu board",(M4,8592,1024,1024),(M5,11043,128,128));
        Add("Pollo Diablo","Menus","Menu posters",(M4,43,128,64),(M5,5485,1024,512));
        Add("Pollo Diablo","Signs","Restaurant signs",(M6,12249,256,256));

        Add("Cluckin’ Bell","Packaging","Takeout bag",(P1,7450,512,512));
        Add("Cluckin’ Bell","Signs","Shop sign",(M2,16893,1024,256));
        Add("Cluckin’ Bell","Storefronts","Restaurant exterior (distant)",(M1,6012,512,512));

        Add("Hank’s Waffles","Posters","Promotional leaflet",(P0,2112,512,512));
        Add("Hank’s Waffles","Menus","Table menu",(P1,289,512,512));
        Add("Hank’s Waffles","Posters","House rules poster",(P2,7654,512,512));
        Add("Hank’s Waffles","Interiors","Employee notice",(I3,2661,128,512));

        Add("Frank’s Waffles","Menus","Logo and breakfast board",(M3,5586,1024,1024));

        Add("Wiener Club","Signs","Restaurant sign",(I1,3820,1024,512),(M1,6457,1024,1024));
        Add("Wiener Club","Signs","Roadside sign",(P2,8819,512,256));
        Add("Wiener Club","Menus","Menu board",(P1,4186,512,512),(M1,8635,1024,1024));
        Add("Wiener Club","Menus","Meal options",(M1,5838,1024,1024));
        Add("Wiener Club","Signs","Drive-thru sign",(M1,12892,1024,512),(M2,12824,128,64));
        Add("Wiener Club","Signs","Entrance and exit signs",(M2,1960,256,256));
        Add("Wiener Club","Signs","Parking sign",(M3,16187,128,128));

        Add("Chihuahua Hotdogs","Signs","Restaurant logo",(M0,15789,1024,1024));
        Add("Chihuahua Hotdogs","Signs","Slogan lettering",(M3,3849,512,256));
        Add("Chihuahua Hotdogs","Menus","Menu board",(M3,13309,512,256),(P3,2895,512,512));
        Add("Chihuahua Hotdogs","Props","Hot dog stand",(P3,5169,1024,1024));

        Add("Billie Bob’s","Signs","Twins logo",(M0,10433,1024,512));
        Add("Billie Bob’s","Signs","Twin signs",(M3,17253,256,256));
        Add("Billie Bob’s","Signs","Drive-thru sign",(M5,13831,256,256));
        Add("Billie Bob’s","Signs","Restaurant logo",(M6,912,1024,1024));
        Add("Billie Bob’s","Posters","Drive-thru promotional poster",(M7,1598,1024,1024));
        Add("Billie Bob’s","Signs","Roadside sign",(P3,9442,1024,512));

        Add("Taco Jonudo","Menus","Menu board",(I3,1898,1024,1024));
        Add("Taco Jonudo","Signs","Restaurant logo",(M1,5255,1024,1024));
        Add("Taco Jonudo","Posters","Burrito combo",(I2,1984,1024,1024));
        Add("Taco Jonudo","Posters","New management",(I0,1763,1024,1024));

        Add("Carilla Taco","Menus","Menu board",(M2,5571,1024,1024));
        Add("Carilla Taco","Storefronts","Food trailer",(M3,16642,512,512));

        Add("Taco Fuel","Storefronts","Food truck logo",(M7,15014,1024,1024));

        Add("Skully’s Pizza","Storefronts","Food truck",(M0,3627,1024,1024));

        Add("Pizza This","Packaging","Pizza box",(P0,4587,512,512));

        Add("Cousin Carlo’s","Signs","Restaurant sign",(M4,1983,1024,1024));
        Add("Cousin Carlo’s","Signs","Restaurant graphics",(M2,15765,1024,1024));

        Add("Buck’s Burgers","Storefronts","Food trailer",(M2,10110,1024,1024));

        Add("Blazed Burgers","Storefronts","Food trailer",(M6,14116,1024,1024));

        Add("Bembe’s Kitchen","Storefronts","Food trailer",(M5,16599,1024,1024));

        Add("Chum Box","Storefronts","Food trailer",(M7,12548,1024,1024));

        Add("Fin & Farm","Menus","Table menu",(P0,2208,512,512));
        Add("Fin & Farm","Menus","Ribs special",(P0,10575,512,512));

        Add("Bean Machine","Signs","Roadside sign",(P1,1438,1024,512));
        Add("Bean Machine","Props","Coffee shop parasol logo",(P1,8118,64,64),(P3,7619,1024,1024));
        Add("Bean Machine","Packaging","Takeaway cup",(P0,6231,128,256));
        Add("Bean Machine","Posters","Coffee poster",(P2,10463,512,512));

        Add("Calypso’s Crab House","Billboards","Crab house billboard",(M4,14957,2048,1024));
        Add("Cleave’s Seafood","Menus","Table menu",(P3,370,512,512));

        Add("The Rusty Anchor","Signs","Shared signs with Captain’s Cabins",
            (M2,598,256,256),(M5,13011,128,128),(M5,16767,128,128),(M6,13032,1024,1024));
        Add("The Rusty Anchor","Billboards","Restaurant billboard",(M2,13049,2048,1024));

        Add("King Gator Adventure Golf","Posters","Golf brochure",(P0,4297,1024,1024));
        Add("King Gator Adventure Golf","Props","Leaflet stand",(P0,7719,256,256));
        Add("King Gator Adventure Golf","Billboards","Adventure golf billboard",(M3,15194,2048,1024));
        Add("King Gator Adventure Golf","Signs","Putt-Putt sign",(M3,13689,1024,512));

        Add("Conch King","Packaging","Paper cup",(P1,866,512,512));
        Add("Conch King","Billboards","Restaurant billboard",(M1,16225,2048,1024));
        Add("Conch King","Signs","Restaurant sign",(M5,4814,1024,1024));

        Add("Hotbox","Signs","Delivery logo",(P0,1245,512,512));
        Add("Hotbox","Posters","Promotional flyer",(P1,433,256,512));
        Add("Hotbox","Storefronts","Storefront stickers",(P0,5054,512,512),(P0,7916,1024,1024));

        Add("24/7","Signs","Roadside sign",(P0,6674,512,256));
        Add("24/7","Packaging","Big Chug cup",(P0,7894,1024,1024));
        Add("24/7","Signs","Big Chug Sub Zero logo",(P1,13,256,256));
        Add("24/7","Signs","Big Chug store logo",(P1,10192,256,256));
        Add("24/7","Packaging","Big Chug bucket",(P2,4509,256,256));
        Add("24/7","Signs","Chuggernaut sign",(P3,6414,512,512));
        Add("24/7","Props","Wall clock",(P2,6793,512,512));
        Add("24/7","Signs","Gas station sign",(P3,8079,512,512));
        Add("24/7","Interiors","Shop floor mat",(P1,3163,1024,512));
        Add("24/7","Signs","Price board",(P0,7822,256,256),(P3,4088,256,256));
        Add("24/7","Signs","Wall logo",(M0,12839,256,128));
        Add("24/7","Storefronts","Shop exterior",(M3,4310,128,128),(M6,5401,128,128));
        Add("24/7","Billboards","Store billboard",(M3,2850,2048,1024),(M7,13458,2048,1024));
        Add("24/7","Posters","Drinks poster",(I1,4112,512,256));

        Add("Globe Oil","Signs","Roadside sign",(P0,8956,512,256));
        Add("Globe Oil","Signs","Gas price board",(P0,3655,256,256),(P3,1056,512,512),(P3,994,256,512),(P2,8735,256,512));
        Add("Globe Oil","Signs","Station logo",(P2,8348,512,256));
        Add("Globe Oil","Props","Fuel pump",(P2,666,1024,1024));
        Add("Globe Oil","Interiors","Logo decals",(I3,2859,1024,1024));
        Add("Globe Oil","Billboards","Gas station billboard",(M7,7775,2048,1024));

        Add("RON","Props","Fuel pump",(P0,3842,1024,1024));
        Add("RON","Signs","Stop N logo",(P2,4902,512,512));
        Add("RON","Signs","Gas price board",(P3,7438,512,512),(M2,14578,512,512),(M4,9271,256,256),(M4,13776,1024,1024));
        Add("RON","Billboards","Gas station billboard",(M1,5061,2048,1024),(M3,13278,2048,1024));

        Add("Xero","Signs","Station logo",(P2,8682,256,256),(P3,4472,1024,512),(P3,9703,512,256));
        Add("Xero","Props","Fuel dispenser",(P3,2189,1024,1024));
        Add("Xero","Signs","Gas station signs",(P3,3702,256,256),(P2,3958,256,256));
        Add("Xero","Signs","Wall logo",(P3,3866,1024,1024));
        Add("Xero","Posters","Gas station promotion",(P0,3374,512,512),(P3,5102,512,256));
        Add("Xero","Billboards","Gas station billboard",(M7,13097,2048,1024),(M2,3824,2048,1024));

        Add("Alpha Gasoline","Signs","Gas station sign",(P1,4998,512,256),(P2,7674,512,128));

        Add("LTD","Signs","Gas station sign",(P0,10597,512,512),(P2,2181,256,256),(P3,5946,512,512));

        Add("Fleeca","Storefronts","Bank door logo",(P0,36,512,256));
        Add("Fleeca","Posters","Bank flyer",(P0,8337,512,512));
        Add("Fleeca","Props","ATM logo",(P1,685,512,256),(P3,950,512,256));
        Add("Fleeca","Posters","Bank poster",(P1,4010,1024,512));
        Add("Fleeca","Props","ATM screen",(P1,6735,512,512));
        Add("Fleeca","Posters","Bank brochures",(P2,9690,256,256),(P0,485,128,128),(P0,2156,1024,1024));

        Add("Lombank","Posters","Bank poster",(P0,493,1024,512));
        Add("Lombank","Posters","Bank flyer",(P1,4696,512,512));
        Add("Lombank","Props","ATM logo",(P1,9987,1024,512),(P3,9781,512,256));
        Add("Lombank","Props","ATM screen",(P2,457,512,512),(P3,7270,512,512));
        Add("Lombank","Posters","Bank brochures",(I2,145,1024,1024),(P2,8076,128,128));
        Add("Lombank","Billboards","Bank billboard",(M6,4737,2048,1024));

        Add("Maze Bank","Posters","Bank brochure",(P0,792,512,512),(P1,2836,128,128));
        Add("Maze Bank","Posters","Bank flyer",(P2,10601,256,256));

        Add("ShoreFront","Posters","Business flyer",(P3,7679,256,256));
        Add("ShoreFront","Posters","Greeting flyer",(P3,8446,512,512));
        Add("ShoreFront","Posters","Debt flyers",(P0,1348,128,128),(P3,1934,1024,1024));
        Add("ShoreFront","Billboards","Debt billboard",(M0,6272,2048,1024),(M2,17142,2048,1024),(M6,2742,2048,1024));

        Add("eCola","Products","Soda can artwork",(P0,1566,1024,1024),(P2,3471,1024,1024),(P3,10779,1024,1024));
        Add("eCola","Products","Soda bottle label",(P2,4765,512,512));
        Add("eCola","Products","Soda drink",(P2,3143,1024,1024));
        Add("eCola","Props","Parasol logo",(P3,230,256,256));
        Add("eCola","Products","Beverage graphics",(P3,271,512,512));
        Add("eCola","Props","Wall clock",(P2,9295,512,512));

        Add("Sprunk","Products","Soda can artwork",(P0,3800,1024,1024),(P0,6321,1024,1024),(P0,9103,512,512));
        Add("Sprunk","Signs","A-frame soda sign",(P1,2979,512,512));
        Add("Sprunk","Props","Wall clock",(P1,9413,512,512),(P2,5894,512,512));
        Add("Sprunk","Products","Soda can graphics",(P3,404,256,256),(P3,5995,256,256));
        Add("Sprunk","Signs","Drink banner",(M2,1141,512,512),(M6,4862,256,256));
        Add("Sprunk","Billboards","Soda billboard",(M6,15166,2048,1024),(M0,7370,2048,1024));
        Add("Sprunk","Products","Sprunk Light can",(P3,4883,1024,1024));

        Add("Weazel News","Props","Reporter microphone logo",(P3,4930,256,256));
        Add("Weazel News","Billboards","News billboard",(M0,1623,2048,1024));

        Add("Pißwasser","Packaging","Beer crate logo",(P3,8164,512,256));
        Add("Pißwasser","Billboards","Beer billboard",(M2,17555,2048,1024),(M4,16026,2048,1024),(M7,12748,2048,1024));

        Add("Delights Cabaret","Billboards","Cabaret billboard",(M5,8636,2048,1024),(M3,10786,2048,1024));

        Add("Bump & Grind","Signs","Coffee cup logo",(I0,377,1024,1024));
        Add("Bump & Grind","Interiors","Croissant wall art",(I2,4165,1024,1024));
        Add("Bump & Grind","Posters","Café and coffee posters",(I3,2291,1024,1024));

        Add("Cone Castle","Signs","Ice cream flag",(P3,2328,256,256));

        Add("The Cherry Popper Ice Cream Company","Packaging","Ice cream tub",(P3,2402,256,256));

        Add("Audacity","Signs","Company logo",(M1,4160,1024,1024),(M3,10790,128,128),(M7,4874,256,256));
        Add("Audacity","Signs","DacityCoin branding",
            (M0,448,128,256),(M3,13169,1024,1024),(M6,8555,64,128),(P0,7932,128,512),(P1,9162,16,64));
        Add("Audacity","Signs","Logo and QR code",(P3,6558,512,512));

        Add("Tucker’s","Signs","Citrus farm signs",(M5,7300,256,256),(M5,9034,1024,1024));
        Add("Tucker’s","Products","Orange juice label",(P0,10561,256,256),(P1,8910,256,256));

        Add("Marshland Burger Shack","Signs","Burger shack sign",(M2,5626,1024,1024));

        Add("Chuck Hapley’s","Signs","Marina and resort signage",(M4,204,1024,1024),(M4,6629,512,512));

        Add("Boone Speedway","Signs","Speedway flag",(M0,11172,128,128));
        Add("Boone Speedway","Signs","Speedway logo",
            (M6,12259,1024,1024),(P0,5617,512,256),(P2,3584,128,64),(P2,8777,512,256),(P3,1196,1024,512),(P1,2520,128,32),(P3,8187,1024,256));
        Add("Boone Speedway","Signs","Sponsor decals",(M0,4549,1024,1024),(M1,4048,256,256));

        Add("Big Chug","Posters","Sub Zero slush poster",(P1,4275,512,512));

        Add("Logger Beer","Signs","Beer logo",(M1,1372,1024,512),(M2,11470,1024,512));
        Add("Logger Beer","Products","Beer label",
            (P0,1107,1024,512),(P0,1323,1024,1024),(P0,2651,1024,1024),(P1,9401,1024,1024),(P2,7596,512,256));

        Add("Logger Light","Products","Light and regular beer labels",(P1,7725,512,512),(P2,8613,1024,1024));

        Add("Mr Enigma","Products","Soda label",
            (P0,353,1024,1024),(P0,5722,256,256),(P1,127,512,512),(P1,1994,1024,1024),(P2,7659,256,256));
        Add("Mr Enigma","Products","Diet soda label",(P1,1589,1024,1024),(P2,7709,256,256),(P2,7953,1024,1024));
        Add("Mr Enigma","Products","Soda packaging",(P2,4760,128,128));

        Add("Kryo","Signs","Race sponsor logo",(P0,5178,256,256),(P1,7625,128,512),(P3,3041,16,64),(P3,8370,1024,512));

        Add("Crudo’s","Products","Vodka bottle label",(P1,1860,256,256));

        Add("Steamboat Beer","Products","Beer label",(P3,4860,1024,512));
        Add("Steamboat Beer","Products","Steamboat and Patriot beer labels",(P0,1135,512,512));

        Add("Cerveza Barracho","Products","Beer labels",
            (P1,2157,1024,1024),(P2,6400,512,256),(P3,3154,1024,512),(P3,6423,1024,1024));
        Add("Cerveza Barracho","Packaging","Beer case",(P3,4915,256,256));

        Add("Marshland Boat Ride","Signs","Boat ride sign",(P1,5860,256,512));
        return rows;
    }
}
