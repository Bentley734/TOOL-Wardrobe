const fs=require('fs'), labels=require('./ads.json')
const stats=[]
for(let line of fs.readFileSync('candidate.tsv','utf8').trim().split('\n')){
 let [pack,id,hash,name,entry,slot,shader,mat,glb]=line.split('\t')
 let path='../WorldModels/'+glb
 let b=fs.readFileSync(path);const j=JSON.parse(b.subarray(20,20+b.readUInt32LE(12)));const offset=28+b.readUInt32LE(12)
 function accessor(k) {
  const a=j.accessors[k],v=j.bufferViews[a.bufferView],s={SCALAR:1,VEC2:2,VEC3:3,VEC4:4}[a.type],n={5121:1,5123:2,5125:4,5126:4}[a.componentType]
  const off=offset+(v.byteOffset||0)+(a.byteOffset||0)
  return Array.from({length:a.count},(_,i)=> Array.from({length:s},(_,l)=>{
   let p=off+i*(v.byteStride||s*n)+l*n
   return a.componentType===5126?b.readFloatLE(p):b.readUIntLE(p,n)
  }))
 }
 let meshes=j.meshes.flatMap(m=>m.primitives).filter(p=>p.material==mat)
 const result={id,name,hash,slot,shader,mat,crop:labels[hash].crop,sets:[]}
 for(let m of meshes){
  let a=Object.fromEntries(Object.entries(m.attributes).map(([k,A])=>[k,accessor(A)])),ix=accessor(m.indices).flat()
  let pts=a.POSITION
  for(let c=0;a['TEXCOORD_'+c];c++){
    let uv=a['TEXCOORD_'+c],q=result.sets[c]??={tris:0,inside:0,deg:0,total:0,pos:0,neg:0,bounds:[Infinity,Infinity,-Infinity,-Infinity],max:0,area:0}
    for(let i=0;i<ix.length;i+=3){
     let ids=ix.slice(i,i+3),p=ids.map(k=>pts[k]),[u,v,w]=ids.map(k=>uv[k])
     let area=((v[0]-u[0])*(w[1]-u[1])-(w[0]-u[0])*(v[1]-u[1]))/2
     q.tris++
     if(Math.abs(area)<1e-9){q.deg++;continue}
     if(Math.abs(area)>q.max)q.max=Math.abs(area)
     q.total+=Math.abs(area)
     for(let [x,y] of [u,v,w]){
       q.bounds=[Math.min(q.bounds[0],x),Math.min(q.bounds[1],y),Math.max(q.bounds[2],x),Math.max(q.bounds[3],y)]
     }
     if([u,v,w].every(([x,y])=>x>=-.003&&y>=-.003&&x<=1.003&&y<=1.003)){
      q.inside++;if(area>0)q.pos+=area;else q.neg-=area
     }
    }
  }
 }
 stats.push(result)
}
fs.writeFileSync('uv-stats.json',JSON.stringify(stats))
for(let shader of [...new Set(stats.map(s=>s.shader))]){
 let rows=stats.filter(r=>r.shader===shader),seen=new Set()
 let keep=rows.length<20?rows:rows.filter(r=>seen.has(r.crop)?false:seen.add(r.crop))
 console.log(shader,rows.length)
 for(let r of keep.slice(0,4)){
 console.log(r.slot,r.id,r.name,r.crop,r.sets.map(s=>[s.tris,s.inside,s.deg,...[s.total,s.pos,s.neg,...s.bounds].map(v=>Math.round(v*100)/100)].join(' ')).join(' | '))
 }
}
