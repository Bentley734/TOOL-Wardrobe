const fs=require('fs'),{keys}=require('./geocode.cjs'),{hash}=require('./names.cjs'),{inside,locations}=require('./addresses.cjs')
const xml=fs.readFileSync('common-132000.raw','utf8')
const lookup=new Map([...xml.matchAll(/<Item key="([^"]+)">\s*<Name>([^<]+)<\/Name>/g)].map(([_,a,b])=>[hash(a.toLowerCase()),keys[hash(b.toLowerCase()).toString(16).padStart(8,'0')]||b]))
for(const f of fs.readdirSync('all/pso/levels')){
 const rows=require('./all/pso/levels/'+f).root['2feea5d2']||[]
 const valid=[]
 for(const r of rows)for(const o of (r['183b01c0']||[]).filter(v=>v._struct==='b9a10baf')){
  if(o.Type<3||o.Type===7||o.Type===10)continue
  const key=o['1ee7be1e'].toString(16).padStart(8,'0'),name=keys[key],lookupName=lookup.get(o['9feae987'])
  if(name&&(f==='f96b7000.json'||f==='f96c6000.json'||f==='f96d1000.json'))continue
  if(!name&&!lookupName)continue
  const vs=r.Shape['34c0a703']?.map(v=>v.Verts)
  if(!vs){console.log('other shape',o.Type,name,lookupName,r.Shape._struct);continue}
  for(const t of locations)if(vs.some(v=>inside(t.x,t.y,v)))valid.push([f,name,lookupName,t.id,t.name])
 }
 if(valid.length)console.log(valid.length,valid.slice(0,6))
}
