const fs=require('fs'),path=require('path')
const interiors=fs.readFileSync('placements/levels/interiors.jsonl','utf8').trim().split(/\r?\n/).map(v=>JSON.parse(v))
const names=require('./geocode.cjs')
const locations=[...new Map(fs.readFileSync('../StoreText115/locations.tsv','utf8').trimEnd().split(/\r?\n/).slice(1).map(line=>{const [store,id,name,x,y,z,key]=line.split('\t');return [id,{store,id,name,x:+x,y:+y,z:+z,key}]})).values()]
function nearby(x,y,z){
 return interiors.map(item=>{const [p,q]=item.bbox_world,d=Math.hypot(...[x,y,z].map((n,i)=>Math.max(0,p[i]-n,n-q[i])));return{item,d}}).sort((a,b)=>a.d-b.d)
}
if(require.main===module)for(const l of locations.filter(l=>!l.name||['script.rpf@1e3000','script.rpf@3c9000'].includes(l.id))){
 const {x,y,z}=l
 if(!x&&!y)continue
 const a=nearby(x,y,z),b=names.nearest(x,y,z)
 console.log(l.id,l.store,x,y,z,Math.round(a[0].d),a[0].item.interior_file,a[0].item.rooms?.slice(0,3).map(r=>r.name),Math.round(b[0].d),b[0].name)
}
module.exports={interiors,locations,nearby}
