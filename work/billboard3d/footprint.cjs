const fs=require('fs'),path=require('path')
const root=path.resolve('../WorldModels/ads')
const all=fs.readdirSync(root,{recursive:true,withFileTypes:true}).filter(d=>d.isFile()).map(d=>path.resolve(d.parentPath,d.name))
const glbs=new Set(fs.readFileSync('candidate.tsv','utf8').trim().split('\n').map(r=>path.resolve('../WorldModels/'+r.split('\t')[8])))
const required=new Set(),images=new Set(),base=new Set(),modelJson=new Set()
for(let file of glbs){
 let b=fs.readFileSync(file),g=JSON.parse(b.slice(20,b.readUInt32LE(12)+20)),dir=path.dirname(file)
 modelJson.add(path.resolve(dir,'model.json'))
 for(let i of g.images||[])if(i.uri)images.add(path.resolve(dir,i.uri))
 for(let m of g.materials||[]){
   const idx=m.pbrMetallicRoughness?.baseColorTexture?.index
   if(idx==null)continue
   const uri=g.images[g.textures[idx].source].uri
   if(uri)base.add(path.resolve(dir,uri))
 }
}
for(let set of [glbs,images,modelJson])for(let file of set)required.add(file)
let getSize=file=>fs.existsSync(file)?fs.statSync(file).size:0
for(let [name,set] of Object.entries({all,glbs,modelJson,images,base,required})){
 const files=[...set]
 console.log(name,files.length,'missing',files.filter(f=>!fs.existsSync(f)).length,'MB',Math.round(files.reduce((a,b)=>a+getSize(b),0)/1e6))
}
