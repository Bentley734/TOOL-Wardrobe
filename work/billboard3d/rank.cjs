const fs=require('fs'),ads=require('./ads.json')
const rows=fs.readFileSync('geometry.tsv','utf8').trim().split(/\r?\n/).map(l=>{let [i,p,id,h,name,model,slot,n,s]=l.split('\t');return {i:+i,p,id:+id,h,name,model,slot,n:+n,s:+s,err:n==='ERR'?s:null}})
const mat=fs.readFileSync('candidate.tsv','utf8').trim().split(/\r?\n/).map(l=>l.split('\t'))
const output=[],first=[],ordered=[]
for(let h of new Set(mat.map(r=>r[2]))){
 const group=rows.filter(r=>r.h===h).filter(r=>!r.err&&r.s>0)
 for(let r of group){
   const file=mat.find(row=>row[2]===h&&row[4]===r.model)[8]
   const mb=fs.statSync('../WorldModels/'+file).size/1e6
   r.score=(r.n+.32*r.s)/Math.sqrt(1+mb)
 }
 group.sort((a,b)=>b.score-a.score)
 if(!group.length){console.log('No match',h);continue}
 first.push(group[0]);ordered.push(...group)
 for(let r of group){
   const lines=mat.filter(l=>l[2]===h&&l[4]===r.model)
   output.push(...lines)
 }
}
console.log(rows.length,'models tried',ordered.length,'retained links',output.length,'materials',first.length,'textures',first.filter(r=>r.i!==0).length,'first choice changed')
for(let group of ['Billboard','Sign','Mural','Poster']){
 let active=first.filter(r=>ads[r.h].name.startsWith(group))
 console.log(group,active.length,'worst front:',Math.min(...active.map(r=>r.n)),'worst isolated:',Math.min(...active.map(r=>r.s)))
}
console.log('worst',first.filter(r=>r.n<500).length,'<500px')
for(let r of first.filter(r=>r.n<500)) console.log(r.h,ads[r.h].name,r.n,r.s)
fs.writeFileSync('ranked.tsv',output.map(r=>r.join('\t')).join('\n')+'\n')
fs.writeFileSync('prefer-solo.tsv',ordered.filter(r=>r.n<r.s*.5).map(r=>[r.h,r.model].join('\t')).join('\n')+'\n')
