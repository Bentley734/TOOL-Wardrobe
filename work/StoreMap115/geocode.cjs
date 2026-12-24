const f=require('fs'),path=require('path'),{hash}=require('./names.cjs')
const xml=f.readFileSync(path.join(__dirname,'common-132000.raw'),'utf8')
const locationData=xml.split('<InteriorNames>')[1].split('</InteriorNames>')[0]
const textpath=path.join(__dirname,'../StoreText115/text/data')
const keys=Object.assign({},...f.readdirSync(textpath).filter(n=>n.endsWith('.json')).map(v=>require(path.join(textpath,v)).strings))
const locations=[]
for(const section of locationData.split('<Item key="').slice(1)){
 const id=section.split('"')[0]
 for(const m of section.matchAll(/<Name>([\w]+)<\/Name>\s*<Pos x="([^"]+)" y="([^"]+)" z="([^"]+)"/g)){
 const key=hash(m[1].toLowerCase()).toString(16).padStart(8,'0')
 locations.push({id,loc:m[1],key,name:keys[key],x:Number(m[2]),y:Number(m[3]),z:Number(m[4])})
 }
}
const nearest=(x,y,z=0,places=locations)=>places.map(p=>({...p,d:Math.round(10*Math.hypot(p.x-x,p.y-y,p.z-z))*.1})).sort((a,b)=>a.d-b.d)
if(require.main===module){
 console.log(locations.length,locations.filter(v=>v.name).length,locations.slice(0,3));console.log(locations.filter(l=>/subur|lero[y]|247_name|dynamix|venus|_ajax|_eris_|ammunation/i.test(l.loc)).slice(0,21).map(l=>[l.id,l.name,l.x,l.y,l.z]))
 for(const filename of ['script-1e3000','script-3c9000','script-3be000']){
 const b=f.readFileSync(path.join(__dirname,'../StoreText115',filename+'.raw'));let q=b.indexOf(Buffer.from('7fd3219b','hex'))
 console.log(filename,q,b.length)
 for(let i=Math.max(0,q-64);i<Math.min(q+32,b.length);i+=4)console.log(i,b.readUInt32LE(i).toString(16),Number(b.readFloatLE(i).toPrecision(6)))
 }
}
module.exports={locations,nearest,keys}
