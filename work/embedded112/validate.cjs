'use strict'
const fs=require('fs'),p=require('path'),assert=require('node:assert/strict')
const read=n=>fs.readFileSync(p.join(__dirname,n),'utf8').split(/\n/).filter(x=>x.length)
const rows=read('verified.tsv')
const old=new Set(read('embedded.tsv'))
const refs=new Set(fs.readFileSync('TOOL-Wardrobe/Coverage/Model tint references.csv','utf8').trim().split('\n').slice(1).map(l=>{const a=l.split('"');return a[3]+'/'+a[1]}))
const IDs=new Set(),keys=new Set(),ranges=new Set(),byStream=new Map(),added=[],sample=[]
let slotNum=0
for(const line of rows) {
 const a=line.split('\t')
 assert.equal(a.length,21)
 assert(['palette','txd'].includes(a[0]))
 assert(/^[0-9a-f]{16}$/.test(a[4]))
 assert(/^[0-9a-f]{64}$/.test(a[18]))
 assert(a[2].startsWith(a[1]+'.rpf@'))
 const id=a[2]+'/'+a[5],key=a[1]+'/'+a[6],address=key+'/'+a[9]
 assert(!IDs.has(id));IDs.add(id)
 assert(!ranges.has(address));ranges.add(address)
 if(a[0]==='palette'){keys.add(a[4]);refs.delete(a[2]+'/'+a[4])}
 for(let i=5;i<18;i++)assert(/^\d+$/.test(a[i]))
 if(!old.delete(line))added.push(line)
 if(a[19]==='ok'){
 const [start,bytes]=[Number(a[9]),Number(a[10])]
 assert(start+bytes<=Number(a[8]))
 if(!byStream.has(key))byStream.set(key,[])
 byStream.get(key).push({start,bytes})
 if((slotNum++)%1000===0)sample.push(line)
 } else assert.equal(a[19],'split-stream')
}
for(const stream of byStream.values()){
 const r=stream.sort((a,b)=>a.start-b.start)
 for(let i=1;i<r.length;i++)assert(r[i].start>=r[i-1].start+r[i-1].bytes)
}
console.log('rows',rows.length,'verified singles',slotNum,'palette keys',keys.size,'new slots',added.length,'displaced old',old.size,'missing audit refs',refs.size)
for (const line of added.slice(0,16))console.log(line.split('\t').slice(2,5).join(' '))
const selected=[...new Set([...added,...sample])]
fs.writeFileSync(p.join(__dirname,'subset.tsv'),'\ufeff'+selected.join('\r\n')+'\r\n')
assert.equal(old.size,0);assert.equal(refs.size,0)
