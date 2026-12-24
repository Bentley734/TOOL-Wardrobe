const fs=require('fs'),path=require('path')
process.chdir(path.join(__dirname,'../StoreMap115'))
const {roads,shapes}=require('../StoreMap115/addresses.cjs')
const {locations,keys}=require('../StoreMap115/geocode.cjs')
const root='../../../ViceLine-Studio/Editor/'
function lines(file){return fs.readFileSync(root+file,'utf8').split(/\r?\n/g).filter(x=>x.length&&!x.startsWith('#')).map(x=>x.split('\t'))}
const stores=lines('Stores.tsv').map(([id,name,near,pos])=>({name,near,x:+pos.split(' ')[1],y:+pos.split('Y ')[1].split(' ')[0]}))
const companies=lines('Businesses.tsv').map(x=>x[0])
const text=fs.readFileSync(root+'WorldBusiness.cs','utf8')
const brands=[...text.matchAll(/(?:Add|new Entry|Register)\("([^"]+)"/g)].map(x=>x[1])
const more=[...text.split('foreach(var brand in new[]{')[1].split('})Register(brand);')[0].matchAll(/"([^"]+)"/g)].map(x=>x[1])
const tidy=v=>v.toLowerCase().replace(/[^a-z0-9]+/g,'')
const brand=new Map([...companies,...brands,...more].map(x=>[tidy(x),x]))
const aliases={'247 Gas Station':'24/7','Xero Gas Station':'Xero','Xero Gas + 247':'24/7','RON Gas Station':'RON','LTD Gas Station':'LTD','Fleeca Bank':'Fleeca','Alpha Gas Station':'Alpha Gasoline','247':'24/7','Kingpin Bowling':'Kingpin Bowl','Gifts A GoGo':'Gifts GoGo','A Better You':'A Better You Salon'}
const match=n=>brand.get(tidy(aliases[n]||n.replace(/ Counter$| \+ Hucks$| \+ Randy's$/g,'')))
const cc=new Map(),other=new Map()
const unique=[]
for(const {id,loc,x,y,z,name} of locations){
  if(!name||name==='Warehouse'||name==='Liquor Store')continue
  const b=match(name)
  if(!b){other.set(name,1+(other.get(name)||0));continue}
  if(stores.some(s=>match(s.name)===b&&Math.hypot(x-s.x,y-s.y)<40))continue
  if(unique.some(s=>s.b===b&&Math.hypot(x-s.x,y-s.y)<30))continue
  unique.push({id,loc,x,y,z,name,b});cc.set(name,1+(cc.get(name)||0))
}
console.log('Business pins',unique.length,Array.from(cc).sort().join(' | '));console.log('Shops also have links',Array.from(new Set(stores.filter(s=>match(s.name)).map(x=>x.name))).sort().join(' | '));
console.log('Other repeated',Array.from(other).filter(x=>x[1]>1).sort((a,b)=>b[1]-a[1]).slice(0,50).join(' | '))
console.log('Store-count',stores.length,[...new Set(stores.map(s=>s.name+' '+s.x+' '+s.y))].length)
if(!process.argv.includes('--write'))process.exit()
const out=['# Interior name\tNearest named road and area\tPosition\tAsset directory key']
for(const t of unique.sort((a,b)=>a.b.localeCompare(b.b))){
   const {x,y,z,name,b}=t,ss=shapes(x,y),road=roads(x,y,z)[0]
   const area=[8,5,4,3,1].map(type=>ss.find(s=>s.name&&s.type===type&&s.name!==name)?.name).filter(Boolean)
   const near=[...new Set(area)].slice(0,2).join(', ')+'  ·  near '+road.name
   out.push([name,near,'X '+x.toFixed(1)+'   Y '+y.toFixed(1)+'   Z '+z.toFixed(1),b].join('\t'))
}
fs.writeFileSync(root+'MapPlaces.tsv',out.join('\n')+'\n')
console.log('Done')
