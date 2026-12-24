const fs=require('fs')
const dir=process.argv[2]||'taxi/models/levels/unnamed_2afa16010'
const b=fs.readFileSync(dir+'/'+(process.argv[3]||'model.glb'));const j=JSON.parse(b.subarray(20,20+b.readUInt32LE(12)));const offset=28+b.readUInt32LE(12)
function accessor(k) {
 const a=j.accessors[k],v=j.bufferViews[a.bufferView],s={SCALAR:1,VEC2:2,VEC3:3,VEC4:4}[a.type],n={5121:1,5123:2,5125:4,5126:4}[a.componentType]
 const off=offset+(v.byteOffset||0)+(a.byteOffset||0)
 return Array.from({length:a.count},(_,i)=> Array.from({length:s},(_,l)=>{
   let p=off+i*(v.byteStride||s*n)+l*n
   return a.componentType===5126?Math.round(b.readFloatLE(p)*1000)/1000:b.readUIntLE(p,n)
 }))
}
for(const m of j.meshes)for(const geo of m.primitives){
 let a=Object.fromEntries(Object.entries(geo.attributes).map(([k,A])=>[k,accessor(A)]))
 console.log(m.name,geo.material,Object.keys(a))
 for(let [k,arr] of Object.entries(a)){
   let stats={};for(let p of arr)stats[p]=(stats[p]||0)+1
   console.log(k,arr[0].map((_,ix)=>[Math.min(...arr.map(v=>v[ix])),Math.max(...arr.map(v=>v[ix]))]),Object.entries(stats).sort((a,b)=>b[1]-a[1]).slice(0,3))
 }
 let ix=accessor(geo.indices).flat(),max=0,large=[]
 let td=i=>Object.fromEntries(Object.entries(a).map(([k,arr])=>[k,arr[i]]))
 for(let i=0;i<ix.length;i+=3){
   let [u,v,w]=ix.slice(i,i+3).map(k=>a.POSITION[k])
   let p=u.map((x,j)=>x-v[j]),q=u.map((x,j)=>x-w[j])
   let area=Math.hypot(...[0,1,2].map(k=>p[k]*q[(k+1)%3]-q[k]*p[(k+1)%3]))/2
   if(area>0.45)large.push([area,ix.slice(i,i+3)])
 }
 console.log('LARGE',large.length)
 let inds=[...new Set(large.sort((a,b)=>b[0]-a[0]).slice(0,5).flatMap(r=>r[1]))]
 for(let i of inds)console.log(i,...Object.values(td(i)).map(x=>x.join(',')))
}
