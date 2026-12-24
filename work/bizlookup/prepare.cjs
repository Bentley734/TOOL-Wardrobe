const fs=require('fs'),assert=require('assert')
const src=require('../business-investigation/staff-looks.json')
const out={},rows=[],read=f=>fs.readFileSync(f,'utf8').trim(),write=(p,v)=>fs.writeFileSync(p,v+'\n')
const sizes=read('work/bizlookup/sizes.txt').split(/\r?\n/).map(l=>l.split(' ').map(Number))
const old=new Set(read('Two-Marks/mix.txt').split(/\r?\n/).map(l=>l.split(' ').slice(0,2).join('-')))
for(let [n,k,dx,w,h,x,y,r,b] of sizes){
 const id=n+'-'+k
 if(["3-807","3-1667"].includes(id)||!src[id]||w<=4||h<=4)continue
 const looks=src[id].map(q=>({...q,layers:q.layers.filter(l=>!(l.flags&4100)&&l.opacity>0).map(l=>({...l,flags:l.flags|0}))})).filter(q=>q.layers.length)
 if(!looks.length)continue
 assert(!out[id]&&!old.has(id),id)
 if(id==='0-1461') [x,y,r,b]=[307,19,733,356]
 const a=[n,k,dx,w,h,Math.max(0,x-2),Math.max(0,y-2),Math.min(w,r+2),Math.min(h,b+2),0]
 assert(a[7]-a[5]>4&&a[8]-a[6]>4)
 rows.push(a.join(' '));out[id]=looks
}
console.log(rows.length,Object.values(out).flat().length,'skipped',Object.keys(src).filter(k=>!out[k]))
write('Editor/Outfits.txt',rows.join('\n'))
write('../Threadline/resources/prints.txt',read('work/bizlookup/public17.txt')+'\n'+rows.join('\n'))
write('work/lookup/staff-looks.json',JSON.stringify(out))
write('work/lookup/staff-masks.cjs',read('work/lookup/masks.cjs').replace("require('./all-ped-links.json')","require('./all-ped-links.json'),require('./staff-looks.json')"))
