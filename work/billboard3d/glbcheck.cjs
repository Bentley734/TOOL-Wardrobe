const fs=require('fs')
const dir=process.argv[2]||'taxi/models/levels/unnamed_2afa16010'
const b=fs.readFileSync(dir+'/model.glb');const j=JSON.parse(b.subarray(20,20+b.readUInt32LE(12)))
const src=require('./'+dir+'/model.json')
console.log('model',src.name,src.type,src.vertex_count,src.triangle_count)
console.log(j.images)
for(const [i,mat] of j.materials.entries()){
 let info=src.materials[i]
 console.log(i,mat.name,info?.base_color,mat.extras?.classification?.shader,mat.alphaMode,JSON.stringify(mat.pbrMetallicRoughness?.baseColorTexture))
}
for(const m of j.meshes){
 for(const geo of m.primitives){
  let a=geo.attributes
  let p=j.accessors[a.POSITION]
  let uv=j.accessors[a.TEXCOORD_0]
  console.log(m.name,geo.material,p.count,p.min,p.max,uv?.min,uv?.max)
 }
}
