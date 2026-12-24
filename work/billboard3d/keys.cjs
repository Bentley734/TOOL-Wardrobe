const fs=require('fs'),z=require('zlib'), {isMainThread, Worker, workerData,parentPort}=require('worker_threads')
if (isMainThread){
 const entries=require('./cache/index/levels.json').entries
 const small=entries.filter(e=>e.kind==='rageobj'&&e.streams[0][2]<=65536).map(e=>e.streams[0])
 console.log(small.length,small.reduce((p,[o,n])=>p+n,0))
 const n=5, found=[]
 let ended=0
 for(let i=0;i<n;i++){
   let worker=new Worker(__filename,{workerData:small.slice(i*small.length/n,(i+1)*small.length/n)})
   worker.on('message',m=>{console.log(m.id,m.name,m.keys.join(','));found.push(m);if(m.keys.includes('7802156b851c984f'))fs.writeFileSync('taxi.json',JSON.stringify(m,null,2))})
   worker.on('exit',()=>{if(++ended===n)console.log('done',found.length,new Set(found.flatMap(r=>r.keys)).size)})
 }
} else {
 const ads=require('./ads.json')
 const lookup=new Map(Object.keys(ads).map(hex=>[parseInt(hex.slice(8),16),hex]))
 const filter=new Uint8Array(65536);for(let k of lookup.keys())filter[k&65535]=1
 const fd=fs.openSync('../../../levels.rpf','r')
 const buf=Buffer.alloc(131072)
 for(let [offset,len,size] of workerData){
    if(len>buf.length)continue
    fs.readSync(fd,buf,0,len,offset);let b=buf.slice(0,len)
    if(size!==len)try{b=z.inflateSync(b)}catch{continue}
    let hit=[]
    for(let i=0;i<=b.length-8;i+=8){
       if(!filter[b[i]|(b[i+1]<<8)])continue
       let hash=lookup.get(b.readUInt32LE(i))
       if(hash&&hash.slice(0,8)===b.readUInt32LE(i+4).toString(16).padStart(8,'0'))hit.push(hash)
    }
    if(hit.length)parentPort.postMessage({id:'levels.rpf@'+offset.toString(16),name:b.toString('latin1').match(/[a-z_0-9]{7,}/gi)?.slice(0,2).join('/')||'-',keys:[...new Set(hit)]})
 }
}
