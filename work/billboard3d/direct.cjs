const fs=require('fs'),z=require('zlib')
const index=require('./cache/index/levels.json')
const ads=require('./ads.json')
const lookup=new Map(Object.keys(ads).map(hex=>[parseInt(hex.slice(8),16),hex]))
const fd=fs.openSync('../../../levels.rpf','r')
const re=new RegExp(process.argv[2]||'billbo|billbr|bilbrd|billbd|bilbod|bill_b|bboard|billad|b_board|bbord|ads_|adver|_ads|bllbrd|billb','i')
let matches=index.entries.filter(e=>/^(dr|dd|ft)$/.test(e.rtype)&&re.test(e.name))
console.log('Named matching',matches.length,matches.slice(0,8).map(x=>x.name))
const output=[]
for(const e of matches){
 let bytes=e.streams[0][2], hit=new Set()
 for(let [offset,len,size] of e.streams){
    let b=Buffer.alloc(len)
    fs.readSync(fd,b,0,len,offset)
    if(size!==len)try{b=z.inflateSync(b,{finishFlush:z.constants.Z_SYNC_FLUSH})}catch{break}
    for(let i=0;i<=b.length-8;i+=4){
       let hash=lookup.get(b.readUInt32LE(i))
       if(hash&&hash.slice(0,8)===b.readUInt32LE(i+4).toString(16).padStart(8,'0'))hit.add(hash)
    }
    if(size%65536)break
 }
 if(hit.size>0)output.push({model:e.name,id:e.id,hashes:[...hit]})
}
console.log('Hits',output.length,'Unique textures',new Set(output.flatMap(r=>r.hashes)).size)
console.log('Taxi',output.filter(o=>o.hashes.includes('7802156b851c984f')),output.slice(0,3))
fs.writeFileSync(process.argv[3]||'billboard.json',JSON.stringify(output,null,2))
