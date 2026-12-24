const fs=require('fs'),{get,extract}=require('../StoreMap115/scan.cjs'),idx=get('levels'),fd=fs.openSync(idx.path,'r')
const id=1064919847,k=Buffer.alloc(4),h=Buffer.from('13f81ffcf0017372','hex').reverse()
k.writeUInt32LE(id)
let count=0, bytes=0
for(const e of idx.entries.filter(t=>t.off>=Number(process.argv[2])&&t.off<Number(process.argv[3])&&t.sub==='7a'&&t.usize<2e6)){
 let b
 try{b=extract(e,fd)}catch{continue}
 count++; bytes+=b.length
 let i=b.indexOf(k)
 for(;i>=12;i=b.indexOf(k,i+1)){
  if(!b.subarray(i-60,i-52).equals(h))continue
  const [x,y,z]=[12,8,4].map(j=>b.readFloatLE(i-j)),dist=Math.hypot(x+6524.902,y-2959.866)
  console.log(e.id,i,x,y,z,dist)
 }
}
console.log('entries',count,'bytes',bytes)
