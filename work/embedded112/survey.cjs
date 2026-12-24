const fs=require('node:fs'), z=require('node:zlib'), p=require('node:path')
for(const file of ['textures','data','levels','packs']) {
const fd=fs.openSync(file+'.rpf','r'), table=JSON.parse(fs.readFileSync(p.join(__dirname,'../objectindex/cache/index',file+'.json'),'utf8'))
const kinds={}, errors={}, stats={}, samples={}
const add=(key,ex)=>{stats[key]=(stats[key]??0)+1;if(ex&&!samples[key])samples[key]=ex}
let now=Date.now()
for(const e of table.entries){
if(!['txd','ft','dr'].includes(e.rtype)||!e.streams||e.streams.length<2)continue
try{
if(e.id!==file+'.rpf@'+e.off.toString(16)||e.off!==e.streams[0][0])add('id',e)
if(e.name&&!/^[a-zA-Z0-9_. +()$-]{1,160}$/.test(e.name))add('nonAscii',e.name)
for(let i=1;i<e.streams.length;i++){const [a,b]=e.streams[i-1];if(e.streams[i][0]!==Math.ceil((a+b)/16)*16)add('align',e)}
if(e.usize!==e.streams.reduce((a,r)=>a+r[2],0)||e.csize!==e.streams.reduce((a,r)=>a+r[1],0))add('sum',e)
let i=0
function stream(){
const [a,s,r]=e.streams[i++];if(s>2**27||r>2**27)throw Error('bounds')
const x=Buffer.alloc(s);if(fs.readSync(fd,x,0,s,a)!==s)throw Error('short')
const {buffer:h,engine}=z.inflateSync(x,{info:true,maxOutputLength:r})
if(h.length!==r||engine.bytesWritten!==s) throw Error('stream')
return h
}
let h=stream(),tag=h.readUInt32LE(8)-0x50000000
if(tag<0||tag>2**24)throw Error('tag')
while(tag+16>h.length&&i<e.streams.length-1) h=Buffer.concat([h,stream()])
const n=h[tag+8],g=h[tag+9]
if(!g||i>n||n+g!==e.streams.length){add('page mismatch '+n+' '+g+' '+e.streams.length,e);continue}
while(i<n)h=Buffer.concat([h,stream()])
if(h.readUInt32LE(12)!==0||h.readBigUInt64LE(tag)!==0n||h.readUInt16LE(tag+10)||h.readUInt32LE(tag+12))add('unknown page',h.subarray(tag,tag+16).toString('hex'))
add('valid '+e.rtype)
const total=e.streams.slice(n).reduce((a,r)=>a+r[2],0)
const list=[]
for(let t=0;t+80<=h.length;t+=16){
 if(h.readUInt16LE(t+14)!==8||![2432,2434].includes(h.readUInt16LE(t+16)))continue
 const gpu=h.readUInt32LE(t+24)-0x60000000,tag=h.readUInt32LE(t+48)-0x50000000
 if(gpu<0||gpu>=total||tag<0||tag>=h.length||h.readUInt32LE(t+28)!==0||h.readUInt32LE(t+52)!==0)continue
 const w=h.readUInt16LE(t+56),height=h.readUInt16LE(t+58),depth=h.readUInt16LE(t+60),dim=h[t+62],dx=h[t+63],mode=h[t+64],mips=h[t+66],unit=h.readUInt16LE(t+12),units=h.readUInt32LE(t+8)
 if(!w||!height||dim>3||dx<1||dx>120||mips<1||mips>16) continue
 if(h.readUInt32LE(t+40)-0x50000000!==t+80||h.readUInt32LE(t+44)!==0)add('bad pointer',e)
 if(h.readBigUInt64LE(t)!==0n||h.readBigUInt64LE(t+32)!==0n)add('extra pointer')
 let hash=''
 if(e.rtype!=='txd'){
 hash=h.readBigUInt64LE(tag+8).toString(16).padStart(16,'0')
 const kind=[dim,dx,mode,unit,mips].join('_');kinds[kind]=(kinds[kind]||0)+1
 if(dim===0){
 if(units!==Math.ceil(w/64)*64)add('odd palette', {e,t,w,unit,units,gpu})
 if(h.readUInt32LE(tag)-0x50000000!==tag-11)add('nonstandard tag',{e,t,tag,ptr:h.readUInt32LE(tag)-0x50000000})
 }else add('other',{e,tag,t,w,height,dx,hash})
 }
 list.push({gpu,t,bytes:units*unit,hash})
}
if(e.rtype==='txd'){
 const count=h.readUInt16LE(40), keys=h.readUInt32LE(32)-0x50000000,ptr=h.readUInt32LE(48)-0x50000000
 if(count!==list.length)add('different count',e)
 for(let i=0;i<count;i++) {
 const t=h.readUInt32LE(ptr+8*i)-0x50000000
 const tag=h.readUInt32LE(t+48)-0x50000000
 const offset=h[tag]===0?tag+8:tag
 const key=h.readUInt32LE(keys+4*i), name=h.toString('utf8',offset,h.indexOf(0,offset))
 if(!/^[a-zA-Z0-9_. +()$-]{1,160}$/.test(name))add('nonAsciiTx',JSON.stringify({name,t,e,tag,raw:h.subarray(tag,tag+36).toString('hex')}).slice(0,1000))
 let str=name.toLowerCase(),j=0
 for(let i=0;i<str.length;i++){j+=str.charCodeAt(i);j+=j<<10;j^=j>>>6}
 j+=j<<3;j^=j>>>11;j+=j<<15
 if((j>>>0)!==key)add('key mismatch',{key,j:j>>>0,name,t,offset,tag,e})
 }
}
list.sort((a,b)=>a.gpu-b.gpu)
for(let i=0;i<list.length;i++) {
 const x=list[i]
 const next=list[i+1]?.gpu??total
 if(x.gpu+x.bytes>next)add('overlap '+e.rtype,{x,next,e})
 let j=n, local=x.gpu;while(local>=e.streams[j][2])local-=e.streams[j++][2]
 if(local+x.bytes>e.streams[j][2])add('cross '+e.rtype,{x,next,e})
 if(x.gpu%256)add('unaligned')
}
add('meta n='+n)
}catch(err){const message=err.message;errors[message]=(errors[message]||0)+1;if(!samples[message])samples[message]={message,e}}
}
console.log(JSON.stringify({file,stats,kinds,errors,samples,seconds:(Date.now()-now)/1000}))
fs.closeSync(fd)
}
