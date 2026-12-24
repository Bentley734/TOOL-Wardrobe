const fs=require("fs"),sharp=require("sharp"),path=require("path"),catalog=require("./catalog.json")
async function probe(id,key){
 const root=__dirname+'/'+id+'/models/packs/'
 const p=fs.readdirSync(root).map(d=>root+d+'/model.glb').filter(f=>fs.existsSync(f)).sort((a,b)=>fs.statSync(b).size-fs.statSync(a).size)[0]
 let buf=fs.readFileSync(p),jsonN=buf.readUInt32LE(12),j=JSON.parse(buf.subarray(20,20+jsonN)),start=28+jsonN
 let im=path.resolve(path.dirname(p),j.images[0].uri.replace('.png','_overlay.png'))
 const {data,info:{width:w,height:h}}=await sharp(im).ensureAlpha().raw().toBuffer({resolveWithObject:true})
 const lyr=catalog[key].find(r=>r.item===id).layers[0]
 const read=(i,k)=>{let a=j.accessors[i],b=j.bufferViews[a.bufferView],len=a.type==="VEC3"?3:2;return Array.from({length:len},(_,ix)=>buf.readFloatLE(start+(b.byteOffset||0)+(a.byteOffset||0)+k*(b.byteStride||len*4)+ix*4))}
 const proj=(m,[x,y])=>[0,1].map(i=>x*m[0][i]+y*m[1][i]+m[2][i])
 let results=[0,1,2,3].map(i=>({n:0,hit:0,b:[99,99,-99,-99],pos:[0,0,0],range:[99,99,-99,-99]})),N=0
 let first=j.meshes[0].primitives[0]; console.log('bounds',id,j.accessors[first.attributes.POSITION].min,j.accessors[first.attributes.POSITION].max,w,h);
 for(let geo of j.meshes.flatMap(m=>m.primitives)){
 let a=geo.attributes
 for(let k=0;k<j.accessors[a.POSITION].count;k++){
 let [x,y]=read(a.TEXCOORD_0,k),pos=read(a.POSITION,k),ok=data[((Math.floor(y*h)%h+h)%h*w+(Math.floor(x*w)%w+w)%w)*4+3]>30
 if(ok)N++;
 results.forEach((r,i)=>{
 let uv=read(a['TEXCOORD_'+i],k);let [u,v]=proj(lyr.uv,proj(lyr.zone,uv));
 let [s,t]=uv;r.range=[Math.min(r.range[0],s),Math.min(r.range[1],t),Math.max(r.range[2],s),Math.max(r.range[3],t)]
 if(u>=0&&u<=1&&v>=0&&v<=1){r.n++;if(ok)r.hit++;}
 if(ok){r.pos=pos.map((a,j)=>a+r.pos[j]); r.b=[Math.min(r.b[0],u),Math.min(r.b[1],v),Math.max(r.b[2],u),Math.max(r.b[3],v)]}
 })
 }}
 console.log(N,results[0].pos.map(a=>a/N),results.map(r=>[r.n,r.hit,[...r.b,...r.range].map(v=>v.toFixed(2)).join(' ')]))
}
(async()=>{for(let [id,key] of [['0a6cb888','3-1080'],['6e1c4d17','3-854'],['afb23555','2-54']])await probe(id,key)})()
