// Node >= 22. Join SixNG shop and decoration exports to stock print IDs.
// No asset payloads are needed. Read only the public ETPF descriptor/hash tables.
// Schemas: github.com/holdmysocks/SixNG, crates/sixng-core/src/{ttpf,shops,peddeco}.rs
'use strict'
const fs = require('node:fs')
const path = require('node:path')
const assert = require('node:assert/strict')
const root = path.resolve(__dirname, '../..')
const models = path.join(root, 'work/Models')
const index = path.join(models, 'cache/index')
const local = name => path.join(__dirname, name)
const pad64 = n => BigInt(n).toString(16).padStart(16,'0')
const pad32 = n => n.toString(16).padStart(8,'0')
const zero = pad64(0)

// JSON numeric texture hashes may exceed Number.MAX_SAFE_INTEGER. Preserve
// their source tokens rather than rounding before converting to fixed hex.
function parse(s) {
  return JSON.parse(s,(k,v,context) =>
    typeof v === 'number' && !Number.isSafeInteger(v) && /^\d+$/.test(context.source)
      ? BigInt(context.source) : v)
}
assert.equal(parse('[18446744073709551615]')[0], 0xffffffffffffffffn,
  'This script needs a Node release with JSON.parse context.source')
function data(name) {
  return parse(fs.readFileSync(path.join(index,name+'.json'),'utf8'))
}
function read(fd,offset,size) {
  const b=Buffer.alloc(size)
  assert.equal(fs.readSync(fd,b,0,size,offset),size,'Truncated texture store')
  return b
}

function readStore(n) {
  const name='decorations_'+n+'_3.ttpf'
  const stock=['original','Collection/original'].map(d=>path.join(root,d,name)).find(f=>fs.existsSync(f))
  assert(stock,'Missing stock backup '+name)
  const fd=fs.openSync(stock,'r')
  try {
    const r=read(fd,0,32)
    assert.equal(r.toString('ascii',0,4),'RDS5')
    const start=(r.readUInt32LE(16)&0x3ffffff)*256
    assert.equal(start,Math.ceil((16+8*r.readUInt32LE(4))/256)*256)
    const e=read(fd,start,16)
    assert.equal(e.toString('ascii',0,4),'ETPF')
    const count=e.readUInt32LE(8)
    assert(count>0 && count<100000 && count*24<=e.readUInt32LE(12))
    const records=read(fd,start+16,count*24)
    const list=[]
    for(let k=0;k<count;k++) {
      const hash=pad64(records.readBigUInt64LE(count*16+8*k))
      if(k) assert(list[k-1].hash < hash,'Invalid stock hash table at '+n+'-'+k)
      const d=records.readUInt32LE(k*16)
      list.push({key:n+'-'+k,hash,dx:(records.readUInt32LE(k*16+4)>>>3)&127,
        width:1+(d&16383),height:1+((d>>>14)&16383)})
    }
    return list
  } finally { fs.closeSync(fd) }
}

const stores=[0,1,2,3].map(readStore)
const byHash=new Map()
for(const rec of stores.flat()) {
  assert(!byHash.has(rec.hash),'Duplicate texture hash '+rec.hash)
  byHash.set(rec.hash,rec)
}
const selected=new Set()
for(const line of fs.readFileSync(path.join(root,'Two-Marks/mix.txt'),'utf8').trim().split(/\r?\n/)) {
  const [n,k,dx,w,h]=line.trim().split(/\s+/).map(Number)
  const rec=stores[n][k]
  assert.deepEqual([rec.dx,rec.width,rec.height],[dx,w,h])
  assert(!selected.has(rec.key))
  selected.add(rec.key)
}
fs.writeFileSync(local('hashes.json'),JSON.stringify(Object.fromEntries(stores.flat().map(t=>[t.key,t.hash]))))
console.log('Validated',byHash.size,'stock hashes and',selected.size,'editor prints')
if(process.argv.includes('--hashes')) process.exit(0)

const shops=data('shops_v1')
const prints=data('ped_decorations')
const aliases=fs.existsSync(path.join(index,'texture_dupes.json')) ?
  new Map(data('texture_dupes').pairs) : new Map()
const lookup=hash=>byHash.get(hash) || byHash.get(aliases.get(hash))
const decals=new Map()
for(const d of prints.decorations) {
  const id=pad32(d.name)
  assert(!decals.has(id),'Duplicate decoration '+id)
  decals.set(id,d)
}

const catalog=Object.fromEntries(Array.from(selected,key=>[key,[]]))
const extra={}
const misses=new Set(), unmapped=new Set()
let linked=0, references=0, viaAlias=0, noDiffuse=0
for(const it of shops.items) {
  if(it.kind!=='clothing'||!it.styling?.decorations?.length) continue
  const grouped=new Map()
  for(const id of it.styling.decorations) {
    const rec=decals.get(id)
    if(!rec) { misses.add(id); continue }
    rec.layers.forEach((layer,i)=>{
      // A normal/specular map is never evidence for a print. Retain those
      // hashes in slot order for callers needing the whole styling record.
      const textures=layer.textures.map(pad64)
      if(!textures.length || textures[0]===zero) { noDiffuse++; return }
      const hit=lookup(textures[0])
      if(!hit) { unmapped.add(textures[0]); return }
      if(hit.hash!==textures[0]) viaAlias++
      if(!grouped.has(hit.key)) grouped.set(hit.key,[])
      const {uv,zone,record_uv,clip,flags,opacity,saturation,mode,colours,const_diffuse}=layer
      grouped.get(hit.key).push({decoration:id,layer:i,hash:hit.hash,textures,
        category:pad32(rec.category),projection:pad64(rec.projection??0),uv,zone,record_uv,
        clip,flags,opacity,saturation,mode,colours,const_diffuse})
    })
  }
  if(grouped.size) linked++
  for(const [key,layers] of grouped) {
    const record={item:it.id,drawable:it.drawable||'',fit:it.fit,slot:it.slot,
      category:it.category,label:it.label,label_hash:it.label_hash,styling:it.styling,layers}
    assert.equal(record.item,pad32(it.id_hash))
    if(selected.has(key)) { catalog[key].push(record); references++ }
    else (extra[key]??=[]).push(record)
  }
}
const matches=Object.values(catalog).filter(a=>a.length)
assert(matches.length,'No matches. Check the cache and the game build before exporting.')
const report={stock:byHash.size,selected:selected.size,linked,matched:matches.length,references,
  shared:matches.filter(x=>x.length>1).length,maxUses:Math.max(...matches.map(x=>x.length)),
  unselected:Object.keys(extra).length,aliases:aliases.size,viaAlias,noDiffuse,
  missingDecoration:misses.size,unmappedHashes:unmapped.size}
console.log(report)
fs.writeFileSync(local('additional.json'),JSON.stringify(extra))
fs.writeFileSync(local('report.json'),JSON.stringify({...report,missing:[...misses],unmapped:[...unmapped]},null,2))
fs.writeFileSync(path.join(models,'catalog.json'),JSON.stringify(catalog))
