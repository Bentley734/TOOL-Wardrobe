const fs=require('fs'),geo=require('./geocode.cjs'),{locations}=require('./interiorhits.cjs')
const g=require('./paths/levels/graph.json')
const shapeFiles=fs.readdirSync('pso/levels').filter(f=>f.endsWith('.json'))
const allShapes=shapeFiles.flatMap(file=>require('./pso/levels/'+file).root['2feea5d2'].flatMap(r=>r['183b01c0'].filter(x=>x._struct==='b9a10baf').map(x=>({file,key:x['1ee7be1e'].toString(16).padStart(8,'0'),name:geo.keys[x['1ee7be1e'].toString(16).padStart(8,'0')],type:x.Type,patches:(r.Shape['34c0a703']||[]).map(v=>v.Verts)}))))
const streetLinks=g.links.filter(l=>l.from<l.to&&g.nodes[l.from].street_text&&g.nodes[l.to].street_text===g.nodes[l.from].street_text).map(l=>[g.nodes[l.from],g.nodes[l.to]])
const roads=(x,y,z)=>{
 const map=new Map()
 for(const [a,b]of streetLinks){
   const [x0,y0,z0]=a.p,[x1,y1,z1]=b.p,dx=x1-x0,dy=y1-y0,dz=z1-z0
   const t=Math.max(0,Math.min(1,((x-x0)*dx+(y-y0)*dy+(z-z0)*dz)/(dx*dx+dy*dy+dz*dz||1)))
   const d=(x0+t*dx-x)**2+(y0+t*dy-y)**2+(z0+t*dz-z)**2
   const name=a.street_text
   if(!map.has(name)||map.get(name).sq>d)map.set(name,{name,hash:a.street,d:Math.round(Math.sqrt(d)),sq:d})
 }
 return [...map.values()].sort((a,b)=>a.sq-b.sq)
}
function inside(x,y,v){
 let yes=false
 for(let i=0,j=v.length-1;i<v.length;j=i++){
  const [xa,ya]=v[i],[xb,yb]=v[j]
  if((ya>y)!==(yb>y)&&x<(xb-xa)*(y-ya)/(yb-ya)+xa)yes=!yes
 }
 return yes
}
const shapes=(x,y)=>allShapes.filter(s=>s.patches.some(v=>inside(x,y,v))).sort((a,b)=>b.type-a.type)
if(require.main===module){
 let rows=[['location','name','x','y','z','zone','county','near','meters','zone_key','street_hash','all_zones','venue','district','city','area'].join('\t')]
 const no=new Set()
 for(const t of locations){
   const {x,y,z,id,name}=t,ss=shapes(x,y),street=roads(x,y,z)[0],zone=ss.find(s=>s.type>=3&&s.type<=8&&s.name),county=ss.find(s=>s.type===1&&s.name)
   const all=ss.filter(s=>s.name).map(s=>s.type+' '+s.name).join('|')
   if(!zone)no.add(id)
   const row=[id,name,x,y,z,zone?.name||'',county?.name||'',street?.name,street?.d,zone?.key,street?.hash,all,...[8,5,4,3].map(type=>ss.find(s=>s.name&&s.type===type)?.name||'')]
   rows.push(row.join('\t'))
 }
 fs.writeFileSync('addresses.tsv',rows.join('\n')+'\n')
 console.log('Records:',rows.length-1,'no type 3:',no.size)
}
module.exports={roads,shapes,locations,inside}


