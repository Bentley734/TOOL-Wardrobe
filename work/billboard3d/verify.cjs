'use strict'
// Run from this folder after checking the generated ad meshes with probe/Check.csproj.
// This reads local assets only, and never writes game packs.
const fs=require('fs'),path=require('path'),assert=require('assert/strict')
const root=path.resolve('../WorldModels')
const read=name=>fs.readFileSync(name,'utf8').trim().split(/\r?\n/).map(s=>s.split('\t'))
const labels=require('./ads.json')
const trials=read('geometry.tsv').filter(row=>Number(row[8])>0)
const solo=read(path.join(root,'prefer-solo.tsv')).map(([hash,asset])=>hash+'/'+asset)
const rows=read(path.join(root,'ads.tsv'))
const pairs=new Map(trials.map(t=>[t[3]+'/'+t[5],t]))
const unique=new Set(),objects=new Map(),links=new Set(),maps=new Set(),tags={}
let n=0
for(const [pack,id,key,name,resource,slot,shader,ordinal,relative] of rows){
 const label=labels[key],pair=key+'/'+resource
 assert(label&&label.store===pack&&label.id===Number(id))
 assert(pairs.has(pair))
 if(!Number(pairs.get(pair)[7]))assert(solo.includes(pair))
 assert(/^ads\/models\/levels\/unnamed_[a-f0-9]+\/model\.glb$/.test(relative))
 const file=path.join(root,relative)
 if(!objects.has(file)){
   const data=fs.readFileSync(file),m=JSON.parse(fs.readFileSync(path.join(path.dirname(file),'model.json'))),g=JSON.parse(data.subarray(20,20+data.readUInt32LE(12)))
   const used=new Set(g.meshes.flatMap(x=>x.primitives.map(y=>y.material)))
   for(const material of g.materials){
     const index=material.pbrMetallicRoughness?.baseColorTexture?.index
     if(index==null)continue
     const img=g.images[g.textures[index].source].uri
     if(!img)continue
     const png=path.resolve(path.dirname(file),img)
     assert(fs.existsSync(png));maps.add(png)
   }
   objects.set(file,{used,materials:m.materials.map(x=>[x.shader_name_hash,x.textures?.map(t=>[t.param_name,t.stored_as||t.hash64])])})
 }
 const item=objects.get(file)
 assert(item.used.has(Number(ordinal)))
 const [hash,slots]=item.materials[ordinal]
 assert.equal(hash,shader)
 assert(slots.some(([s,h])=>s===slot&&h===key))
 if(!unique.has(key)){
   const type=label.name.split(' · ')[0];tags[type]=1+(tags[type]||0)
   unique.add(key)
 }
 links.add(pair);n++
}
console.log({materials:n,models:objects.size,pairs:links.size,baseImages:maps.size,textures:unique.size,tags})
console.log('No verified mesh',Object.keys(labels).filter(key=>!unique.has(key)).map(k=>labels[k]))
