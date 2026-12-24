const fs=require('fs'),p=require('path'),z=require('zlib')
const d=fs.createReadStream(p.join(__dirname,'../objectindex/cache/index/texture_users.jsonl.gz')).pipe(z.createGunzip())
const input=require('node:readline').createInterface({input:d})
;(async()=>{
const mats=[],keys=new Set(),map=new Map(),allHash=new Set()
let m=null,t=Date.now()
for await (const line of input) {
 const row=JSON.parse(line)
 if(row.m){const e=row.m[1].filter(([k,h])=>k==='tintpalettetex'&&h!=='0000000000000000').map(x=>x[1]);for(const h of e)keys.add(h);mats.push(e.length?e:null)}
 else if(row.mats){const id=row.id.split('#')[0];for(const n of row.mats)if(mats[n]){if(!map.has(id))map.set(id,new Set());for (const key of mats[n])map.get(id).add(key)}}
 else m=row
}
let missingModel=0,missingKey=0,unmatched=0,total=0,examples=[]
for(const line of fs.readFileSync(p.join(__dirname,'verified.tsv'),'utf8').split('\n')){
 const [type,stem,id,name,key]=line.split('\t')
 if(type!=='palette')continue
 total++;allHash.add(key)
 if(!keys.has(key)){unmatched++;if(examples.length<2)examples.push({id,name,key})}
 if(!map.has(id))missingModel++
 else if(!map.get(id).has(key))missingKey++
}
const refs=[...keys].filter(k=>!allHash.has(k))
console.log({total,missingModel,missingKey,unmatched,keys:keys.size,embedded:allHash.size,noLocalModel:refs.length,examples})
})()
