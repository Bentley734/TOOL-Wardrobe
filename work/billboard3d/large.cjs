const {Worker, workerData, isMainThread, parentPort}=require('node:worker_threads')
const zlib=require('node:zlib'),fs=require('node:fs'), path=require('node:path')
if (isMainThread) {
  const [game,cache,archive,out]=process.argv.slice(2)
  const entries=JSON.parse(fs.readFileSync(path.join(cache,archive+'.json'),'utf8')).entries
  const records=entries.filter(e=>e.kind==='rageobj'&&(!e.rtype||/^(dr|dd|ft)$/.test(e.rtype))).filter(e=>e.streams[0][2]>65536).map(e=>[...e.streams[0],e.streams[1]])
  console.log('models in scope',records.length)
  const size=1<<20, buf=new SharedArrayBuffer(size*8), lo=new Uint32Array(buf,0,size),hi=new Uint32Array(buf,size*4,size)
  const hash=v=>Math.imul(v,2654435761)>>>12
  for(let hex of fs.readFileSync('../objectindex/keys.txt','utf8').trim().split('\n')){
     let a=parseInt(hex.slice(8),16),b=parseInt(hex.slice(0,8),16)
     let i=hash(a)
     while(lo[i]) i=(i+1)&(size-1)
     lo[i]=a;hi[i]=b
  }
  const n=6;let done=0, rows=0
  const file=fs.openSync(out,'w')
  for(let i=0;i<n;i++){
    let worker=new Worker(__filename,{workerData:{buf,records:records.slice(i*records.length/n,(i+1)*records.length/n),file:path.join(game,archive+'.rpf')}})
    worker.on('message',m=>{fs.writeSync(file,m.s);rows+=m.rows})
    worker.on('exit',x=>{if(x!==0)throw Error('worker failed');if(++done===n){fs.closeSync(file);console.log('matched',rows)}})
  }
} else {
  const {buf,records,file}=workerData
  const size=1<<20, lo=new Uint32Array(buf,0,size),hi=new Uint32Array(buf,size*4,size)
  const fd=fs.openSync(file,'r')
  const input=Buffer.alloc(8388608)
  let s='',rows=0
  for (const [off,len,raw,next] of records) {
     if(len>input.length||fs.readSync(fd,input,0,len,off)!==len)continue
     let b=input.subarray(0,len)
     if(len!==raw)try{b=zlib.inflateSync(b,{maxOutputLength:raw})}catch{continue}
     if (b.length!==raw) continue
     if(next && b.length>=16 && (b.readUInt32LE(8)&0xfffffff)>=b.length) {
        const [offset,l,r]=next
        if(l<=input.length&&r<=65536&&fs.readSync(fd,input,0,l,offset)===l) {
           try{
              let tail=input.subarray(0,l)
              if(l!==r)tail=zlib.inflateSync(tail,{maxOutputLength:r})
              if(tail.length===r)b=Buffer.concat([b,tail])
           }catch{}
        }
     }
     const hit=new Set()
     for(let j=0;j+8<=b.length;j+=8){
        let a=b.readUInt32LE(j)
        if(!a) continue
        let i=Math.imul(a,2654435761)>>>12
        while(lo[i]){
           if(lo[i]===a&&b.readUInt32LE(j+4)===hi[i]){
              hit.add(hi[i].toString(16).padStart(8,'0')+a.toString(16).padStart(8,'0'));break
           }
           i=(i+1)&(size-1)
        }
     }
     if(hit.size){
        let name=b.toString('latin1').match(/[a-z0-9][a-z0-9_]{6,}/i)?.[0]||''
        s+=off.toString(16)+'\t'+name+'\t'+[...hit].join(',')+'\n';rows++
        if(rows===512){parentPort.postMessage({s,rows});s='';rows=0}
     }
  }
  if(rows)parentPort.postMessage({s,rows})
  fs.closeSync(fd)
}

