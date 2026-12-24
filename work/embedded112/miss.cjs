const fs=require('fs'),z=require('zlib'), entries=require('../objectindex/cache/index/levels.json').entries;const fd=fs.openSync('levels.rpf','r')
const rows=fs.readFileSync('TOOL-Wardrobe/work/embedded112/embedded.tsv','utf8').trimEnd().split('\n').map(v=>v.split('\t'))
let refs=new Map(fs.readFileSync('TOOL-Wardrobe/Coverage/Model tint references.csv','utf8').trim().split('\n').slice(1).map(l=>{const a=l.split('\x22');return [a[3]+'/'+a[1],a[5]]}))
for(const row of rows)if(row[0]==='palette')refs.delete(row[2]+'/'+row[4])
const m=new Set([...refs.keys()].map(x=>x.split('/')[0]))
m.add('levels.rpf@2fdc30010')
for(const e of entries.filter(e=>m.has(e.id))){
 const stream=([a,s,r])=>{const x=Buffer.alloc(s);fs.readSync(fd,x,0,s,a);return z.inflateSync(x)}
 const sys=stream(e.streams[0]); const map=sys.readUInt32LE(8)-0x50000000
 const h=Buffer.concat(e.streams.slice(0,-1).map(stream))
 console.log(e.id,e.name,e.streams.map(s=>s[2]),map,h[map+8],h[map+9])
 for(let t=0;t+80<=h.length;t+=16){
 if(h.readUInt16LE(t+14)!==8||![2432,2434].includes(h.readUInt16LE(t+16)))continue
 const tag=h.readUInt32LE(t+48)-0x50000000
 if(tag<0||tag+16>h.length)continue
 const hash=h.readBigUInt64LE(tag+8).toString(16).padStart(16,'0')
 if(!refs.has(e.id+'/'+hash)) continue
 console.log(t,{hash,tag,ptr:h.readUInt32LE(tag)-0x50000000,ref:h.readUInt32LE(t+40)-0x50000000,pix:h.readUInt32LE(t+24)-0x60000000},h.subarray(t,t+80).toString('hex'))
 }
}
