'use strict';
// Employer-qualified clothing albedos only, never stand-in decoration IDs.
// Use the drawable GUID, not the generic "skins" list in each wardrobe entry.
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),assert=require('node:assert/strict');
const staff=require('../business-investigation/staff.json');
const at=(...p)=>path.resolve(__dirname,...p);
const idx=at('../Models/cache/index');
const byGuid=JSON.parse(fs.readFileSync(path.join(idx,'cloth_skins.json'),'utf8').replace(/:(\d+)/g,':"$1"')).by_guid;
const aliases=new Map(require(path.join(idx,'texture_dupes.json')).pairs);
const packs=new Map(), dir=at('../../../data/ttdb/peds');
const hex=x=>BigInt(x).toString(16).padStart(16,'0');
for(const file of fs.readdirSync(dir).filter(z=>/^(?:ttdb_peds_[0-3]_3|peds_loose)\.ttpf$/.test(z))) {
    const fd=fs.openSync(path.join(dir,file),'r');
    try{
        function read(off,len){
            const a=Buffer.alloc(len);
            assert.equal(fs.readSync(fd,a,0,len,off),len);
            return a;
        }
        const header=read(0,32);
        assert.equal(header.toString('ascii',0,4),'RDS5');
        const start=(header.readUInt32LE(16)&0x3ffffff)*256;
        const e=read(start,16);
        assert.equal(e.toString('ascii',0,4),'ETPF');
        const n=e.readUInt32LE(8);
        assert(n>0&&n<100000&&n*24<=e.readUInt32LE(12));
        const desc=read(start+16,n*24);
        for(let j=0;j<n;j++){
            const hash=hex(desc.readBigUInt64LE(n*16+8*j)),d=desc.readUInt32LE(j*16),dx=(desc.readUInt32LE(j*16+4)>>>3)&127;
            const w=1+(d&16383),h=1+((d>>>14)&16383);
            if([71,72,77,78,98,99,28,91].includes(dx)&&w>=128&&h>=128)packs.set(hash,{file,id:j,w,h,dx});
        }
    }finally{fs.closeSync(fd)}
}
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

const more={
    'Parkingattendant':'Parking Attendant','Constructionworker':'Construction',
    'Ferry Operator':'Ferry','Ferry Driver':'Ferry','Kalaga Barnacle Beauties Stylist':'Barnacle Beauties',
    'Leonida County Salon Perez Stylist':'Salon Parez','Prison Security Guard':'Prison Security',
    'Sprunk Security Guard':'Sprunk Security','Logging Worker':'Logging','Postal Worker':'Postal Service',
    'Sanitation Worker':'Sanitation','Municipal Worker':'Municipal Services','Kalaga Waitstaff':'Kalaga Waitstaff',
    'Navy Officer (Off-Duty)':'Navy','Navy Pilot':'Navy'
};
const garments={
    apronwaist:'Waist apron',apronbib:'Apron',hatcapcasual:'Cap',hatbucket:'Bucket hat',
    hatcampaign:'Campaign hat',hatvisor:'Visor',hatbeanie:'Beanie',hatcaparmy:'Cap',hatcowboy:'Cowboy hat',
    hatfedora:'Fedora',shirtcuban:'Shirt',shirtcasual:'Shirt',shirtdress:'Dress shirt',
    shirtduty:'Duty shirt',shirttactical:'Tactical shirt',shirtblouse:'Blouse',shirtcrop:'Shirt',
    tshirtpolo:'Polo',tshirtcrewneck:'Tee',tshirtscoop:'Tee',tshirtraglan:'Raglan tee',
    tshirtcrop:'Crop tee',tshirtvneck:'V-neck tee',tshirthenley:'Henley shirt',tshirtscrubs:'Scrub top',
    tshirtoffshoulder:'Tee',tanktopcasual:'Tank top',tanktopcropped:'Cropped tank',
    coatrain:'Raincoat',coatturnout:'Turnout coat',jacketcardigan:'Cardigan',jacketsuit:'Suit jacket',
    jacketblazer:'Blazer',jackettrack:'Track jacket',jacketbiker:'Biker jacket',jacketracer:'Racing jacket',
    hoodiezip:'Hoodie',hoodiepullover:'Hoodie',sweatshirtcrewneck:'Sweatshirt',
    pantscargo:'Cargo pants',pantsduty:'Duty pants',pantswork:'Work pants',pantstactical:'Tactical pants',
    pantsturnout:'Turnout pants',pantsscrubs:'Scrub pants',pantsdress:'Dress pants',pantschinos:'Chinos',
    shortscargo:'Cargo shorts',shortschinos:'Chino shorts',skirtpencil:'Skirt',fullbodyflightsuit:'Flight suit',
    fullbodyboilersuit:'Coveralls',gilethivis:'Safety vest',giletlifevest:'Life vest',vestnolapel:'Vest',
    helmetfirefighter:'Fire helmet',helmetmotor:'Motorcycle helmet',tagname:'Name tag',
    neckweartie:'Tie',gloveswork:'Work gloves',glovesheatresistant:'Protective gloves'
};
const groups=new Map(), seen=new Set(), skipped=new Map(), roles=new Set(),found=new Set(),formats=new Set();
let special=0,remapped=0;
for(let i=0;i<staff.length;i+=40){
    const batch=staff.slice(i,i+40);
    const args=['--game',at('../Models/input'),'--work',at('../business-investigation'),'--quiet','ped-variations',...batch.map(t=>t.resource)];
    const data=JSON.parse(cp.execFileSync(at('../../tools/sixng/sixng.exe'),args,{windowsHide:true,maxBuffer:512*1024*1024,encoding:'utf8'}));
    for(const person of batch){
        const name=person.name.replace(/ \([MF]\).*$/,'').replaceAll("'",'’');
        const business=more[name]||employer(name);
        const outfits=data['packs.rpf@'+person.resource];
        assert(Array.isArray(outfits),name);
        roles.add(business);
        for(const outfit of outfits)for(const part of outfit.items||[]){
            const drawable=part.drawable||'';
            const kind=drawable.replace(/^player_story\d+_\d+_/,'').split('_')[0];
            const role=garments[kind];
            if(!role||!part.guid)continue;
            const unique=[person.resource,part.guid,part.item].join('/');
            if(seen.has(unique))continue;
            seen.add(unique);
            if(part.tex_remap?.length){remapped++;continue}
            const skin=byGuid[BigInt('0x'+part.guid).toString()];
            if(!skin||!skin.albedo||skin.albedo==='0')continue;
            let hash=hex(skin.albedo);
            if(!packs.has(hash))hash=aliases.get(hash);
            const pack=packs.get(hash);
            if(!pack)continue;
            if(!skin.srgb_painted){skipped.set(hash,[pack.file,pack.id,pack.dx,role]);continue}
            const id=[business,pack.file,pack.id].join('\t');
            if(!groups.has(id))groups.set(id,{business,pack,roles:new Set(),tags:new Set()});
            const row=groups.get(id);
            row.roles.add(role);
            row.tags.add(person.name.includes('(F)')?'female women':'male men');
            row.tags.add(name);
            row.tags.add(kind);
            if(kind.startsWith('hat'))row.tags.add('hat hats headwear');
            if(kind.includes('cap'))row.tags.add('cap caps baseball');
            if(kind.includes('shirt'))row.tags.add('shirt shirts top');
            if(kind.startsWith('tshirt'))row.tags.add('t-shirt tshirt');
            if(kind.startsWith('apron'))row.tags.add('apron aprons');
            if(kind.startsWith('pants'))row.tags.add('pants trousers');
            if(kind.startsWith('gilethivis'))row.tags.add('hi-vis high visibility');
            found.add(business);formats.add(pack.dx);
        }
    }
}
const lines=[...groups.values()].map(({business,pack,roles,tags})=>{
    if(synonyms[business])tags.add(synonyms[business]);
    if(business.includes('’')) {
        tags.add(business.replaceAll('’',"'"));
        tags.add(business.replaceAll('’',''));
    }
    tags.add(business.replace(/[^\p{L}\p{N}]/gu,'').toLowerCase());
    tags.add('shared fabric base material employee staff worker uniform outfit npc clothing');
    const fields=[business,pack.file,pack.id,pack.w,pack.h,[...roles].sort().join(' / '),[...tags].join(' ')];
    assert(fields.every(f=>String(f)&&!/[\t\r\n]/.test(f)));
    return fields.join('\t');
}).sort((a,b)=>a.localeCompare(b,'en',{numeric:true}));
assert(lines.some(l=>l.startsWith('Taco Bomb\tttdb_peds_0_3.ttpf\t2961\t512\t512\tCap\t')));
assert(lines.some(l=>l.startsWith('Home Slice\tttdb_peds_2_3.ttpf\t551\t512\t512\tApron\t')));
fs.writeFileSync(at('fabrics.tsv'),lines.join('\n')+'\n','utf8');
console.log({roles:roles.size,found:found.size,parts:seen.size,links:groups.size,textures:new Set([...groups.values()].map(x=>x.pack)).size,formats:[...formats],remapped,skipped:skipped.size});
console.log('No verified albedo:',[...roles].filter(x=>!found.has(x)).join(', '));
console.log('Nonpainted:',[...skipped.values()].slice(0,10));
