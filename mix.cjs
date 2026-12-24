// Keep one copy of each shop print, then fill remaining slots by weighted
// random choice. Persist the seed so identical installs have identical assignments.
const fs=require('fs')
const read=file=>fs.readFileSync('work/'+file+'.txt','utf8').trim().split(/\r?\n/).map(r=>r.split(/\s+/).map(Number))
const materials=read('arts').map(([id,w,h])=>({id,ar:w/h}))
const sizes=read('sizes').map(([n,k,dx,W,H,x,y,r,b])=>{
  const cap=(n==2&&k==88)||(n==3&&k==854)
  if(cap){x=y=0;r=W;b=H}
  return {n,k,dx,W,H,x,y,r,b,ar:(r-x-4)/(b-y-4),area:(r-x-4)*(b-y-4)}
})
const combos=new Map()
function assign(n,k,id){
 const v=sizes.find(q=>q.n==n&&q.k==k)
 if(!v||v.id||!materials.find(m=>m.id===id))throw Error('bad pin '+[n,k,id])
 v.id=id
 if (id>=100)combos.set(id,v)
}
assign(2,88,7);assign(3,854,7)
assign(3,1080,108) // Red Bardo on the original arched Vice City tee
assign(2,54,104);assign(2,982,129) // two Leonida sunset prints
assign(3,1283,159);assign(1,1653,102);assign(2,1031,122)
assign(2,1350,167)
const fit=(a,v)=>Math.min(v.ar/a.ar,a.ar/v.ar)
for(let a of materials.filter(a=>a.id>=100&&!combos.has(a.id)).sort((a,b)=>Math.abs(Math.log(b.ar))-Math.abs(Math.log(a.ar)))){
    let chosen,score=0
    for(let v of sizes){
       if(v.id||v.W<1024||v.dx<98)continue
       let quality=(v.dx===99?1:.72)*Math.pow(fit(a,v),3)*Math.pow(v.area,.58)
       if(quality>score){chosen=v;score=quality}
    }
    assign(chosen.n,chosen.k,a.id)
}
let seed=0x604186bf
const random=()=>(seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296
const logos=materials.filter(a=>a.id<=9)
const totals={},plan=[]
for(let v of sizes){
   if(!v.id){
      // BC1's binary coverage needs a clean silhouette, especially in small mips.
      const pool=logos.filter(a=>v.dx>72?(a.id!==9 || v.W>=1024 && (v.b-v.y)>=100):[7].includes(a.id))
      const best=Math.max(...pool.map(a=>fit(a,v)))
      let valid=pool.filter(a=>fit(a,v)>=best*.50)
      const weight=a=>Math.pow(fit(a,v),1.67)*([2,4,5,7,9].includes(a.id)?2.65:1)
      let pick=random()*valid.reduce((s,a)=>s+weight(a),0)
      v.id=(valid.find(a=>(pick-=weight(a))<=0)??valid.at(-1)).id
   }
   totals[v.id]=(totals[v.id]||0)+1
   plan.push([v.n,v.k,v.dx,v.W,v.H,v.x,v.y,v.r,v.b,v.id])
}
if(materials.some(a=>!totals[a.id]||a.id>9&&totals[a.id]!=1))throw Error('missing/duplicate art')
console.log('Shop',combos.size,'Logos',logos.map(a=>totals[a.id]),'Total',plan.length)
console.log('Minimum shop fit',Math.min(...materials.filter(a=>a.id>9).map(a=>fit(a,combos.get(a.id)))))
fs.writeFileSync('Collection/mix.txt',plan.map(p=>p.join(' ')).join('\n')+'\n')
fs.writeFileSync('work/tee-slots',[...combos].sort((a,b)=>a[0]-b[0]).map(([id,v])=>'decorations_'+v.n+'_3 '+v.k).join('\n'))


