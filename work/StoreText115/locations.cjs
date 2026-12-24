const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict')
const base=path.resolve(__dirname,'..'),d=require(base+'/StoreTest115/index/shops_v1.json')
const table=path.join(__dirname,'text/data'),all=new Map()
for(const fn of fs.readdirSync(table).filter(f=>f.endsWith('.json'))){const obj=require(path.join(table,fn)).strings;for(const [k,v] of Object.entries(obj))all.set(k,v)}
const ids= new Map(d.stores.map(t=>[t.hash,t])),hex=x=>x.toString(16).padStart(8,'0')
const float=x=>new Float32Array(new Int32Array([x]).buffer)[0]
const folder=path.join(__dirname,'pso/script')
const invFields=new Map([[2,'b11ceade'],[3,'465ed567'],[4,'b11ceade'],[5,'465ed567'],[8,'b11ceade'],[6,'465ed567'],[7,'eaefe5d9']])
const records=[]
for(const fn of fs.readdirSync(folder).filter(f=>f.endsWith('.json'))){
 const doc=require(path.join(folder,fn)),root=doc.objects['20151ceade396fe2']?.[0]
 if(!root)continue
 const q=root['749dbb9e'].map(v=>({...v,k:hex(v.name),h:hex(v.valueHash),loc:all.get(hex(v.valueHash)),st:ids.get(v.valueHash)?.shop_type_index}))
 const stores=q.filter(v=>v.st!=null)
 if(!stores.length)continue
 const coords=root['d54b8545'].map(t=>[t['9303a5e5'],t['80950108'],t['b6606c9e']].map(v=>+float(v).toFixed(3)))
 const valid=([a,b,c])=>Math.abs(a)+Math.abs(b)>1&&Math.max(Math.abs(a),Math.abs(b))<25000&&Math.abs(c)<900
 const vectors=coords.filter(valid)
 if(!vectors.length)console.warn('no coords',doc.id)
 const key=stores[0].st===4?'d096561a':stores[0].st===8?'4c5679d6':'b99cbc33'
 const candidates=q.filter(t=>t.k===key&&t.loc)
 if(candidates.length>1)console.warn('multiple candidates',doc.id,candidates.map(v=>v.loc))
 const label=candidates[0],pos=q.find(x=>x.k==='548bac33'&&x.contentType===1&&coords[x.contentIndex]&&valid(coords[x.contentIndex]))
 const vec=pos?coords[pos.contentIndex]:vectors[0]??['','','']
 if(vectors.some(p=>Math.hypot(p[0]-vec[0],p[1]-vec[1])>80))console.warn('wide',doc.id,vec,vectors.find(p=>Math.hypot(p[0]-vec[0],p[1]-vec[1])>80))
 for(const t of stores){
  assert(t.isEnabled&&t.contentType===5)
  assert(t.st===9?['d75549b8','04cd249e'].includes(t.k):invFields.get(t.st)===t.k)
  records.push({store:t.h,location:doc.id,name:label?.loc??'',x:vec[0],y:vec[1],z:vec[2],label:label?.h??''})
 }
}
const header=['store','location','name','x','y','z','label']
fs.writeFileSync(path.join(__dirname,'locations.tsv'),[header.join('\t'),...records.map(r=>header.map(k=>r[k]).join('\t'))].join('\n')+'\n')
const stores=new Set(records.map(v=>v.store)),named=new Set(records.filter(v=>v.name).map(v=>v.store))
console.log('rows',records.length,'unique shops',stores.size,'shops with names',named.size,'locations',new Set(records.map(v=>v.location)).size,'unnamed stores',d.stores.filter(v=>!named.has(v.hash_hex)).map(v=>v.hash_hex))
const byHash=Object.groupBy(records,t=>t.store)
for(const [hash,list] of Object.entries(byHash)){
 const n=new Set(list.filter(t=>t.name).map(t=>t.name))
 if(n.size>1&&n.size<100)console.log('shared',hash,n.size,[...n].join(' / ').slice(0,140))
}
