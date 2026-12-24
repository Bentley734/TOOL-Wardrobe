const fs=require('fs'),ads=require('./ads.json')
const rows=fs.readFileSync('geometry.tsv','utf8').trim().split('\n').map(l=>{let [i,p,id,h,name,model,slot,n,s]=l.split('\t');return {i:+i,p,id:+id,h,name,model,slot,n:+n,s:+s,err:n==='ERR'?s:null}})
const failing=rows.filter(r=>r.err)
console.log(rows.length,'trials',new Set(rows.map(r=>r.h)).size,'textures',failing.length,'exceptions')
if(failing.length)console.log(failing.slice(0,4))
for(const group of ['Billboard','Sign','Mural','Poster']){
 const items=rows.filter(r=>r.i===0&&ads[r.h].name.startsWith(group))
 console.log(group,items.length,'worst <800 pixels',items.filter(r=>r.n<800).length,'empty',items.filter(r=>r.n===0).length)
}
console.log('Worst front views (whole, isolated updated pixels)')
for(const r of rows.filter(r=>!r.i&&r.n<1000).sort((a,b)=>a.n-b.n).slice(0,16)){
 const others=rows.filter(t=>t.h===r.h&&t.i).map(t=>' '+t.name+':'+t.n+'/'+t.s)
 console.log(r.id,r.name,r.slot,r.n,r.s,...others)
}
