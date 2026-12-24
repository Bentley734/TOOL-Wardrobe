const fs=require('fs'),z=require('zlib'),p=require('path')
const d=fs.createReadStream(p.join(__dirname,'../objectindex/cache/index/texture_users.jsonl.gz')).pipe(z.createGunzip())
const input=require('node:readline').createInterface({input:d})
;(async()=>{
const mats=[],keys=new Set(),map=new Map(),tab={}
let m=null,t=Date.now()
for await (const line of input) {
 const row=JSON.parse(line)
 if(row.m){const e=row.m[1].filter(([k,h])=>k==='tintpalettetex'&&h!=='0000000000000000').map(x=>x[1]);for(const h of e)keys.add(h);mats.push(e.length?e:null)}
 else if(row.mats){const id=row.id.split('#')[0];for(const n of row.mats)if(mats[n]){if(!map.has(id))map.set(id,new Set());for (const key of mats[n])map.get(id).add(key)}}
 else m=row
}
let m1=0,m2=0,s=[]
for(const line of fs.readFileSync('TOOL-Wardrobe/Coverage/Model tint references.csv','utf8').trim().split('\n').slice(1)){
 const [key,id,name]=line.split('","');if(!map.has(id)){m1++;continue}
 if(!map.get(id).has(key.substring(1))){if(s.length<2)s.push({key,id,name});m2++}
}
console.log({mats:mats.length,meta:m,keys:keys.size,resources:map.size,m1,m2,s,seconds:(Date.now()-t)/1000})
})()
