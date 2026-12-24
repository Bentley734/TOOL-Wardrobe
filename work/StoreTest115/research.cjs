const fs=require('fs'),z=require('zlib'),o=require('./index/shops_v1.json')
const ids=new Map([...o.stores,...o.shop_types].map((s,i)=>[s.hash,i]))
let strings=new Set(),hits=[],count=0,bad=0
function examine(b,label){
 const r=new Map()
 for(let k=0;k+4<=b.length;k+=4){let i=ids.get(b.readUInt32LE(k));if(i!=null){if(!r.has(i))r.set(i,[]);r.get(i).push(k)}}
 if(r.size){hits.push({label,r:[...r]});if(r.size>1)console.log(label,r.size,[...r.keys()].slice(0,12).join(','))}
 if(b.length<32000000)for(const s of b.toString('latin1').match(/[a-zA-Z][0-9a-zA-Z_]{4,86}/g)||[])if(/shop|cloth|store|boutiq|tatt[o0]|barber|retail|outlet|skatesh|binco|suburban|ponson|thrift/i.test(s))strings.add(s.toLowerCase())
}
for(const name of process.argv.slice(2)){
 const t=require((name.startsWith('pack__')?'./index/':'../objectindex/cache/index/')+name+'.json')
 const fd=fs.openSync(t.path,'r')
 for(const e of t.entries){
 if(!['pso','xml','rbf','resource','text','bin'].includes(e.kind)||e.kind==='resource'&&e.sub!=='7a'||e.usize>40000000)continue
 let b;try{b=Buffer.concat(e.streams.map(([offset,n,size])=>{const c=Buffer.alloc(n);fs.readSync(fd,c,0,n,offset);return z.inflateSync(c,{maxOutputLength:size})}))}catch{bad++;continue}
 examine(b,e.id);count++
 }
 fs.closeSync(fd)
 console.log(name,'records',count,'errors',bad,'matches',hits.length,'names',strings.size)
 fs.writeFileSync(__dirname+'/hits-'+name+'.json',JSON.stringify(hits))
 fs.writeFileSync(__dirname+'/words-'+name+'.txt',[...strings].sort().join('\n'))
}
