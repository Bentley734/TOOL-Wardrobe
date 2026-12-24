const fs=require("fs"),z=require("zlib"),path=require("path")
const wd=__dirname
const shop=require("../StoreTest115/index/shops_v1.json")
const lookup=new Map(shop.stores.concat(shop.shop_types).map(e=>[e.hash,e.hash_hex]))
const get=(name)=>JSON.parse(fs.readFileSync(path.join(wd,'../objectindex/cache/index',name+'.json')))
function extract(e,fd){
 return Buffer.concat(e.streams.map(([off,n,ulen])=>{
 let buf=Buffer.allocUnsafe(n)
 if(fs.readSync(fd,buf,0,n,off)!==n)throw Error()
 if(n===ulen)return buf
 return z.inflateSync(buf,{maxOutputLength:ulen})
 }))
}
if(require.main===module){
 for(let name of process.argv.slice(2)){
  const d=get(name)
  const fd=fs.openSync(d.path,'r')
  let entries=d.entries.filter(e=>e.kind!=='rageobj'&&(name!=='levels'||e.kind!=='resource'))
  let count=0,err=0,full=0,hits=[]
  for(const e of entries){
   let b
   try{b=extract(e,fd)}catch{err++;continue}
   full+=b.length
   let array=new Uint32Array(b.buffer,b.byteOffset,Math.floor(b.length/4))
   let hit=[]
   for(let i=0;i<array.length;i++){
    if(lookup.has(array[i]))hit.push([i*4,lookup.get(array[i])])
   }
   if(hit.length){
     hits.push([e.id,e.kind,e.sub,hit])
     count+=hit.length
     console.log(e.id,e.kind,e.sub,hit.length,new Set(hit.map(v=>v[1])).size,JSON.stringify(hit.slice(0,5)))
   }
  }
  fs.closeSync(fd)
  console.log(name,entries.length,err,full,count)
  fs.writeFileSync(path.join(wd,name+'_hits.json'),JSON.stringify(hits))
 }
}
module.exports={get,shop,extract}
