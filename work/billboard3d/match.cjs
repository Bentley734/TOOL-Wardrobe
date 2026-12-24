const fs=require('fs')
const labels=require('./ads.json'), dir='../WorldModels/ads/models/levels'
const hits=Object.fromEntries(fs.readFileSync('hits.txt','utf8').split(/\r?\n/).filter(x=>x.startsWith('levels.rpf@')).map(r=>r.split(' ')))
const entries=fs.existsSync('named.json')?require('./named.json'):{}
const out=[],stats={},missing=[],total=new Set()
for(const path of fs.readdirSync(dir)){
 const token=path.split('_').at(-1)
 const id='levels.rpf@'+token
 const m=JSON.parse(fs.readFileSync(dir+'/'+path+'/model.json'))
 if(!fs.existsSync(dir+'/'+path+'/model.glb'))continue
 const fd=fs.openSync(dir+'/'+path+'/model.glb','r')
 const head=Buffer.alloc(20);fs.readSync(fd,head,0,20,0)
 const buf=Buffer.alloc(head.readUInt32LE(12));fs.readSync(fd,buf,0,buf.length,20)
 const gl=JSON.parse(buf);fs.closeSync(fd)
 const name=m.name||entries[id]||hits[id]?.split('/').sort((a,b)=>b.length-a.length)[0]||path
 let count=0
 m.materials.forEach((mat,i)=>{
   for(let tex of mat.textures){
    const key=tex.stored_as||tex.hash64
    if(!labels[key])continue
    const slot=tex.param_name||tex.param_hash
    let g=gl.meshes.flatMap(m=>m.primitives).filter(x=>x.material===i)
    if(!g.length){missing.push([name,key,slot,i]);continue}
    let desc=slot+' '+mat.shader_name_hash+' '+g[0].attributes.TEXCOORD_0!==undefined
    let sig=slot+' '+mat.shader_name_hash+' uv'+Object.keys(g[0].attributes).filter(k=>k.includes('TEXCOORD')).length
    stats[sig]=(stats[sig]||0)+1
    const ad=labels[key];total.add(key);count++
    out.push([ad.store,ad.id,key,name,id,slot,mat.shader_name_hash,i,'ads/models/levels/'+path+'/model.glb'])
   }
 })
}
out.sort((a,b)=>a[0].localeCompare(b[0])||a[1]-b[1]||a[3].localeCompare(b[3]))
const rows=out.map(row=>row.join('\t')).join('\n')+'\n'
fs.writeFileSync('candidate.tsv',rows)
console.log(total.size,'textures',out.length,'links',stats)
console.log('unmapped',missing.slice(0,6),missing.length)
console.log('remaining billboards',Object.entries(labels).filter(([k,v])=>v.name.startsWith('Billboard')&&!total.has(k)))
