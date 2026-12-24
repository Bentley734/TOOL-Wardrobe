const fs=require('fs'),labels=require('./ads.json')
const old=new Set(fs.readFileSync('candidate.tsv','utf8').trim().split('\n').map(r=>r.split('\t')[2]))
const entries=['larger.tsv','tail.tsv'].map(f=>fs.readFileSync(f,'utf8').trim()).join('\n').trim().split('\n').filter(Boolean).map(row=>row.split('\t'))
const dupes=new Map(require('./cache/index/texture_dupes.json').pairs)
let seen=new Set()
const hits=[]
for(let [off,n,hashes] of entries){
 if(!hashes)continue
 let used=hashes.split(',').map(k=>dupes.get(k)||k).filter(k=>labels[k])
 if(!used.length)continue
 hits.push('levels.rpf@'+off+' '+n+' '+used.join(','))
 used.forEach(k=>seen.add(k))
}
const newHashes=[...seen].filter(k=>!old.has(k))
console.log('hits',hits.length,'textures',seen.size,'new',newHashes.length,'boards',newHashes.filter(k=>labels[k].name.startsWith('Billboard')))
fs.writeFileSync('next.txt',hits.map(r=>r.split(' ')[0]).join('\n')+'\n')
fs.writeFileSync('next-hits.txt',hits.join('\n')+'\n')

