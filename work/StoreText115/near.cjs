const fs=require('fs'),{get,extract}=require('../StoreMap115/scan.cjs'),{hash}=require('../StoreMap115/names.cjs'),idx=get('levels'),fd=fs.openSync(idx.path,'r')
const ids=new Map(idx.entries.filter(t=>t.name).map(t=>[hash(t.name.toLowerCase()),t.name]))
const entity=Buffer.from('831450ce','hex')
let count=0, maps=0
for(const e of idx.entries.filter(t=>t.off>=Number(process.argv[2])&&t.off<Number(process.argv[3])&&t.sub==='7a'&&t.usize<1200000)){
 let b
 try{b=extract(e,fd)}catch{continue}
 count++
 if(!b.includes(entity))continue
 maps++
 let nearest=Infinity
 for(let i=60;i<=b.length-4;i+=4){
  if(!(b.readFloatLE(i-12)<-6510&&b.readFloatLE(i-12)>-6540))continue
  const [x,y,z]=[12,8,4].map(j=>b.readFloatLE(i-j)),dist=Math.hypot(x+6524.902,y-2959.866)
  if(dist>15||!Number.isFinite(dist)||dist>=nearest)continue
  nearest=dist
  console.log(e.id,ids.get(b.readUInt32LE(i)),x,y,z,dist)
 }
 if(nearest<2)break
}
console.log('entries',count,'maps',maps)

