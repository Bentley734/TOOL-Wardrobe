const fs=require('node:fs'),z=require('node:zlib'),path=require('node:path')
const base=path.resolve(__dirname,'..')
const game=path.resolve(base,'../..')
const d=require(base+'/StoreTest115/index/shops_v1.json')
const ids=new Map([...d.stores,...d.shop_types].map(t=>[t.hash,t.label]))
const table=path.join(__dirname,'text/data')
const names=Object.fromEntries(fs.readdirSync(table).filter(f=>f.endsWith('.json')).flatMap(f=>Object.entries(require(path.join(table,f)).strings)).filter(([k,s])=>s.length<100&&s.length>2).map(([k,s])=>[parseInt(k,16),s]))
const places=new Set(Object.keys(names).filter(k=>/~n~~n~.*~n~|[Ss]ub[Uu]rban|cloth(ing|es) (shop|store)|~BLIP_STYLE_STORE|tailor|clothes store/i.test(names[k])).map(Number))
console.log('place names',places.size)
for(const name of process.argv.slice(2)){
 const idx=require(path.join(__dirname,'index/'+name+'.json')), fd=fs.openSync(idx.path,'r')
 const hits=[]
 for(const e of idx.entries) {
  if(e.kind==='resource'||e.kind==='rageobj'||e.kind==='gfx')continue
  const buffers=e.streams.map(([start,len,raw])=>{
   const compressed=Buffer.alloc(len)
   fs.readSync(fd,compressed,0,len,start)
   try{return z.inflateSync(compressed,{maxOutputLength:raw})}catch{return Buffer.alloc(0)}
  })
  const raw=buffers.length>1?Buffer.concat(buffers):buffers[0]
  const store=new Set(), text=new Set(), place=new Set()
  for(let i=0;i<=raw.length-4;i+=e.kind==='pso'?4:1){
   const val=raw.readUInt32LE(i)
   if(ids.has(val))store.add(val)
   if(places.has(val))place.add(val)
  }
  if(store.size||place.size){
   hits.push({id:e.id,kind:e.kind,stores:store.size,places:place.size,labels:[...store].slice(0,3).map(i=>i.toString(16)).join(' '),sample:[...place].slice(0,3).map(i=>names[i].slice(0,21)).join(' ')})
   if(store.size||place.size>0)fs.writeFileSync(path.join(__dirname,name+'-'+e.off.toString(16)+'.raw'),raw)
  }
 }
 console.table(hits.sort((a,b)=>b.stores-a.stores||b.places-a.places).slice(0,25))
}

