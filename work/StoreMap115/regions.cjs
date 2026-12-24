const f=require('fs'),path=require('path'),{hash}=require('./names.cjs'),{get,extract}=require('./scan.cjs')
const xml=f.readFileSync('common-132000.raw','utf8')
const headers=[...xml.split('</LocationNames>')[0].matchAll(/<Item key="([^"]+)">\s*<Name>([^<]+)<\/Name>/g)].map(([a,b,c])=>[b,c]).filter(([b,c])=>b.startsWith('CustomEntity19')||c.startsWith('REGION_'))
console.log('known',headers.length)
const lookup=new Map(headers.flatMap(([entity,name])=>[entity,name].map(s=>[hash(s.toLowerCase()),s])))
for(const file of process.argv.slice(2)){
 const d=get(file),fd=f.openSync(d.path,'r')
 const hits=[]
 for(const e of d.entries){
  if(e.kind==='rageobj'||file==='levels'&&e.kind==='resource')continue
  let b
  try{b=extract(e,fd)}catch{continue}
  const found=new Set()
  for(let i=0;i<=b.length-4;i+=4){
   const word=lookup.get(b.readUInt32LE(i))
   if(word)found.add(word)
  }
  if(found.size>3){
    console.log(file,e.id,e.kind,e.sub,b.length,found.size,[...found].slice(0,5))
    f.writeFileSync(file+'-reg-'+e.off.toString(16)+'.raw',b)
  }
 }
 f.closeSync(fd)
}
