const fs=require('fs'), path=require('path')
const code=fs.readFileSync('../../Editor/WorldLabels.cs','utf8')
const packs=Object.fromEntries(Array.from(code.matchAll(/const string (\w+)="(.+?)"/g),([_,k,p])=>{
   const fd=fs.openSync('../../../data/ttdb/'+p.split('_')[1]+'/'+p,'r')
   const b=Buffer.alloc(24); fs.readSync(fd,b,0,24,0)
   const base=(b.readUInt32LE(16)&0x3ffffff)*256
   fs.readSync(fd,b,0,16,base)
   const n=b.readUInt32LE(8)
   if(b.slice(0,4).toString()!=='ETPF'||b.readUInt32LE(12)<n*24)throw Error(p+' missing keys')
   const table=Buffer.alloc(n*24)
   fs.readSync(fd,table,0,n*24,base+16)
   fs.closeSync(fd)
   return [k,{name:p,table,n}]
}))
function lookup(k,i,w,h) {
   const {name,table,n}=packs[k]
   const a=table.readUInt32LE(i*16)
   if((a&0x3fff)+1!==w||((a>>>14)&0x3fff)+1!==h)throw Error(name+' #'+i+' geometry mismatch')
   const hash=table.readBigUInt64LE(n*16+i*8).toString(16).padStart(16,'0')
   return [name,hash]
}
const ads=Object.fromEntries(Array.from(code.matchAll(/\{ \((\w+), (\d+), (\d+), (\d+)\), \("(.+?)", (\d+)\) \}/g),([_,k,i,w,h,name,crop])=>{
   const [store,key]=lookup(k,+i,+w,+h)
   return [key,{store,id:+i,name,crop:+crop}]
}))
console.log(Object.keys(ads).length,ads['7802156b851c984f'])
fs.writeFileSync('ads.json',JSON.stringify(ads,null,2))
