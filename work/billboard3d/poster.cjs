const fs=require('fs'),zlib=require('zlib')
const key=Buffer.from('c984fcd323cef15e','hex').reverse()
for(let archive of ['levels','packs']){
 const f=fs.openSync('../../../'+archive+'.rpf','r')
 const meta=require('../objectindex/cache/index/'+archive+'.json')
 const entries=meta.entries.filter(e=>e.name&&/poster|kicking|alive|kickin|music_show|recordshop|vinyl|album|framed|sleeve/.test(e.name))
 let read=0
 for(let e of entries){
   for(let [off,len,sz] of e.streams){
    if(sz>524288)continue
    let data=Buffer.alloc(len);fs.readSync(f,data,0,len,off);read+=len
    if(len!==sz)try{data=zlib.inflateSync(data)}catch{continue}
    if(data.indexOf(key)>=0)console.log('Match',archive,e.name,e.id)
   }
 }
 console.log(archive,entries.length,read)
 fs.closeSync(f)
}
