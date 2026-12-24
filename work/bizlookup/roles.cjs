'use strict';
// Rebuild from the independently scanned NPC wardrobes, not the deduplicated catalog.
// A role describes who wears an item. A shared garment is not necessarily branded.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const staff = require('../business-investigation/staff.json');
const direct = require('../business-investigation/staff-direct.json');
const looks = { ...require('../lookup/all-ped-links.json'), ...require('../business-investigation/staff-looks.json') };
const prints = new Map(fs.readFileSync(path.join(__dirname,'../bizlabels/verified.tsv'),'utf8')
    .replace(/^\uFEFF/,'').trim().split(/\r?\n/).map(line=>{const [key,brand,description]=line.split('\t');return [key,{brand,description}]}));
const employers = {
    'Fastfoodmarbles':'Marbles','Peewee’s Staff':'Peewees','The Vault Bar Staff':'The Vault',
    'Port Gellhorn Delights Strip Club Staff':'Delights Cabaret',
    'Port Gellhorn Strip Club Bar Staff':'Port Gellhorn Strip Club',
    'Port Gellhorn Strip Club Dancer':'Port Gellhorn Strip Club',
    'Hamlet Sara’s Unisex Salon':'Sara’s Unisex Salon','Hamlet Kurt’s Barber':'Kurt’s Barber',
    'Bayview A Better You Salon Stylist':'A Better You Salon','Port Gellhorn Pearl House Salon Stylist':'Pearl House Salon',
    'Watson Bay Lori Scott Hair & Beauty':'Lori Scott Hair & Beauty','Watson Bay Oomph Salon Stylist':'Oomph Salon',
    'Leonida County Salon Parez Stylist':'Salon Parez','Scooterbros':'Scooter Bros','Taxidriver':'Taxi',
    'Constructionsupervisor':'Construction','Bridgeoperator':'Bridge Operator','Tollbooth Attendant':'Tollbooth',
    'Car Rental Staff':'Car Rental','Liquor Store Clerk':'Liquor Store','Gas Station Clerk':'Gas Station',
    'Club DJ':'Nightclub','Club Bouncer':'Nightclub','Bar Staff':'Bar','Bank Security Guard':'Bank Security',
    'Warehouse Security Guard':'Warehouse Security','Zoo Security Guard':'Zoo Security',
    'Medical Staff':'Medical','EMT Paramedic':'Emergency Medical Services',
    'Chemical Farm Worker':'Chemical Farm','Dock Worker':'Docks','Warehouse Worker':'Warehouse',
    'Utilities Worker':'Utilities','Factory Worker':'Factory','Coast Guard Boat Officer':'Coast Guard',
    'Coast Guard Officer':'Coast Guard','Leonida Task Force Officer':'Leonida Task Force',
    'Airfield Operator':'Airfield','Helipad Operator':'Helipad','Navy Combat Soldier':'Navy',
    'Prisoner / Inmate':'Prison'
};
function employer(name) {
    if (employers[name]) return employers[name];
    if (name.startsWith('Ammu-Nation ')) return 'Ammu-Nation';
    return name.replace(/^Vice Dale /,'Vice-Dale ')
        .replace(/ (Dispatch|Helicopter|Airport|Bike|Boat|Patrol|Beach|Ambient) Police(?: Officer)?$/,' Police')
        .replace(/ (Uniformed|Station) Firefighter$/,' Fire Department')
        .replace(/ SWAT \/ Tactical (Heavy|Light)$/,' SWAT')
        .replace(/ (Staff|Bartender)$/,'');
}
const synonyms={
    'Taco Bomb':'Taco Bell TacoBell fast food restaurant',
    'Peewees':'Peewee’s Pee Wee Pee Wees fried chicken fast food restaurant',
    'Pollo Diablo':'El Pollo Diablo chicken fast food restaurant',
    'Marbles':'Marble’s fast food restaurant', 'Burger Shot':'Burger Shots fast food restaurant',
    'Chacey’s':'Chacey fast food restaurant','Hank’s Waffles':'Hank Waffles diner restaurant',
    'Frank’s Waffles':'Frank Waffles diner restaurant','Home Slice':'pizza pizzeria restaurant',
    'Alderney Joe’s':'restaurant','Deli Cafe':'restaurant coffee','The Vault':'nightclub bar',
    'Emergency Medical Services':'ems paramedic ambulance','Delights Cabaret':'strip club'
};
const kinds={
    jacketdenim:'Denim jacket',tanktopcasual:'Tank top',pantsjeans:'Jeans',giletbiker:'Biker vest',
    hatcapcasual:'Staff cap',tshirtcrewneck:'Staff tee',armortorsoswat:'Tactical vest',armortorsolaw:'Uniform vest',
    tagname:'Name tag',tshirtpolo:'Staff polo',brabikini:'Bikini top',shortsjeans:'Denim shorts',
    tanktopcropped:'Cropped tank',shoessneakers:'Shoes',tshirtcrop:'Crop top',skirtpencil:'Pencil skirt',
    shirtcasual:'Staff shirt',shoesclogs:'Shoes',shirtduty:'Duty shirt',tshirtvneck:'V-neck tee',
    helmetmotor:'Motorcycle helmet',basebottomssports:'Sports bottoms',shoescanvas:'Shoes',shoescourts:'Shoes',
    hatcampaign:'Campaign hat',pantsturnout:'Turnout pants',helmetfirefighter:'Fire helmet',tanktopsports:'Sports tank',
    bootscombat:'Boots',pantstactical:'Tactical pants',hoodiepullover:'Hoodie',shirttactical:'Tactical shirt',
    tshirtraglan:'Raglan tee',gloveswork:'Work gloves',hatvisor:'Visor',shirtcuban:'Staff shirt',coatrain:'Raincoat',
    shortscargo:'Cargo shorts',hatbucket:'Bucket hat',patchswatgeneric:'SWAT patch',basetopscrew:'Crew top',
    wrapneckgaiter:'Neck gaiter',pantscargo:'Cargo pants',shadeswrap:'Sunglasses',sockssports:'Socks',
    shoesloafers:'Shoes',fullbodyflightsuit:'Flight suit',undiesboxers:'Boxers',pantstrack:'Track pants',
    shortsswim:'Swim shorts',apronbib:'Apron'
};
const details={
    '0-1461':'Staff cap','2-1078':'Staff polo · front','2-631':'Staff polo · back',
    '0-1551':'Staff polo · back','2-1030':'Staff polo / shirt · front',
    '0-713':'Staff polo · back','3-966':'Staff polo · front',
    '3-378':'Staff polo · slogan','2-1035':'Staff polo · lettering',
    '1-932':'Staff cap · red logo','2-270':'Staff cap · distressed',
    '1-1049':'Staff shirt · trim','1-121':'Staff shirt · lettering','3-1210':'Staff shirt · trim',
    '0-1087':'Staff shirt · lettering','0-1151':'Staff shirt · trim','3-990':'Staff shirt · lettering'
};
const tags={
    'Staff cap':'hat hats caps baseball headwear','Staff polo':'polo shirt shirts top',
    'Staff shirt':'shirt shirts top','Staff tee':'shirt shirts t-shirt tshirt tees top',
    'Name tag':'nametag badge pin','Shoes':'footwear sneakers'
};
const groups=new Map(), usedBy=new Map();
let associations=0,aliases=0;
for(const person of staff) {
    const name=person.name.replace(/ \([MF]\).*$/,'').replaceAll("'",'’');
    const business=employer(name);
    for(const link of direct[person.resource]||[]) {
        const {key,item,drawable}=link;
        const look=looks[key]?.find(l=>l.drawable===drawable&&(l.item===item||l.other_items?.includes(item)));
        assert(look,'No catalog item for '+JSON.stringify(link));
        if(look.item!==item) aliases++;
        associations++;
        const id=business+'\t'+key;
        if(!groups.has(id))groups.set(id,{business,key,items:new Set(),kinds:new Set(),tags:new Set()});
        const row=groups.get(id);
        if(!usedBy.has(key))usedBy.set(key,new Set());
        usedBy.get(key).add(business);
        row.items.add(look.item);
        const kind=drawable.replace(/^player_story\d+_\d+_/,'').split('_')[0];
        assert(kinds[kind],'Unknown garment '+drawable);
        row.kinds.add(kinds[kind]);
        row.tags.add(look.fit==='female'?'female women':'male men');
        row.tags.add(name);
        row.tags.add(kind);
        if(tags[kinds[kind]])row.tags.add(tags[kinds[kind]]);
    }
}
function render(row) {
    const {business,key,items,kinds,tags}=row;
    const role=details[key]||[...kinds].sort().join(' / ');
    const verified=prints.get(key);
    const shared=usedBy.get(key).size>1;
    if(shared)tags.add('shared');
    if(verified)tags.add(verified.description);
    if(key==='0-1461')tags.add('front back logo emblem lettering taco fuse');
    if(synonyms[business])tags.add(synonyms[business]);
    if(business.includes('’')) {
        tags.add(business.replaceAll('’',"'"));
        tags.add(business.replaceAll('’',''));
    }
    tags.add(business.replace(/[^\p{L}\p{N}]/gu,'').toLowerCase());
    tags.add('employee staff worker uniform outfit npc');
    const fields=[business,key,role,[...items].sort().join(','),[...tags].join(' ')];
    assert(fields.every(f=>f&&!/[\t\n\r]/.test(f)),fields.join('|'));
    return fields.join('\t');
}
const lines=[...groups.values()].map(render).sort((a,b)=>a.localeCompare(b,'en',{numeric:true}));
assert(lines.some(x=>x.startsWith('Taco Bomb\t0-1461\tStaff cap\t')));
fs.writeFileSync(path.join(__dirname,'roles.tsv'),lines.join('\n')+'\n','utf8');
console.log({associations,aliases,rows:lines.length,employers:new Set([...groups.values()].map(g=>g.business)).size,prints:usedBy.size,shared:[...usedBy.values()].filter(s=>s.size>1).length});

