const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict')
const base=path.resolve(__dirname,'..'),o=require('./index/shops_v1.json')
function load(file){
 const [head,...rows]=fs.readFileSync(path.join(base,file),'utf8').replace(/\r/g,'').split('\n').filter(Boolean)
 return rows.map(line=>Object.fromEntries(head.split('\t').map((k,i)=>[k,line.split('\t')[i]])))
}
const places=new Map(load('StoreMap115/addresses.tsv').map(p=>[p.location,p]))
const sources=load('StoreText115/locations.tsv')
const ids=new Set(o.items.filter(x=>x.kind==='clothing').flatMap(x=>x.stores||[]).map(i=>o.stores[i].hash_hex))
const out=[]
for(let key of [...ids].sort()){
 if(['ea939636','4e9b7cd3','0442ade0'].includes(key))continue // shared displays, unlinked nails
 const branches=[]
 for(let s of sources.filter(x=>x.store===key)){
  const p=places.get(s.location)
  assert(p&&p.near&&p.zone)
  let name=s.name||({'script.rpf@1a6000':'Nola','script.rpf@22b000':'247','script.rpf@1eb000':'Key Lento Yard Sale','script.rpf@20c000':'Port Gellhorn Yard Sale'})[s.location]||p.venue||'Unnamed vendor'
  const [x,y,z]=[+s.x,+s.y,+s.z]
  if(branches.some(b=>b.name===name&&((p.venue===name&&b.venue===p.venue)||(Math.hypot(b.x-x,b.y-y)<15&&Math.abs(b.z-z)<8))))continue
  const loc=[...new Set([p.venue,p.district,p.city||p.area].filter(v=>v&&v!==name))].join(', ')||p.county
  const near=loc+'  ·  near '+p.near
  branches.push({name,x,y,z,venue:p.venue,near})
  out.push([key,name,near,'X '+x.toFixed(1)+'   Y '+y.toFixed(1)+'   Z '+z.toFixed(1)].join('\t'))
 }
 assert(branches.length>0,key)
}
const dest=path.resolve(base,'../../ViceLine-Studio/Editor/Stores.tsv')
fs.writeFileSync(dest,['# Inventory ID\tStore\tArea and nearest named road\tGame position','# Story 1.0.2.1. Named branches use script.rpf vendor records, localized labels and map zones.','# Co-located registers are grouped. Shared eyewear displays are excluded.',...out,''].join('\n'))
console.log(dest,out.length,new Set(out.map(s=>s.slice(0,8))).size)
for(let k of ['0a6cb888','1e8b042d','8a3cfd91']){
 const hashes=o.items.find(x=>x.id===k).stores.map(i=>o.stores[i].hash_hex)
 console.log(k,out.filter(s=>hashes.includes(s.slice(0,8))).map(x=>x.split('\t').slice(1,3)))
}
