// Companion mask lookup for the linked garments, from a read-only SixNG export.
'use strict'
const fs = require('node:fs')
const cp = require('node:child_process')
const path = require('node:path')
const assert = require('node:assert/strict')
process.chdir(__dirname)
const game=path.resolve('../Models/input')
const packs=path.join(game,'data/ttdb/peds')
const work=path.resolve('cache')
const hash64=n=>BigInt(n).toString(16).padStart(16,'0')
const names=require('./hashes.json')
const slots=new Map()
function read(fd,n,offset) {
  const b=Buffer.alloc(n)
  assert.equal(fs.readSync(fd,b,0,n,offset),n)
  return b
}
function index(store) {
  const fd=fs.openSync(path.join(packs,store),'r')
  try {
    const hdr=read(fd,32,0)
    assert.equal(hdr.toString('ascii',0,4),'RDS5')
    const at=(hdr.readUInt32LE(16)&0x3ffffff)*256
    const e=read(fd,16,at)
    assert.equal(e.toString('ascii',0,4),'ETPF')
    const n=e.readUInt32LE(8)
    assert(n<=100000 && n*24<=e.readUInt32LE(12))
    const rows=read(fd,n*24,at+16)
    const pack=store.match(/^decorations_(\d)_3\.ttpf$/)?.[1]
    for(let record=0;record<n;record++) {
      const hash=hash64(rows.readBigUInt64LE(n*16+8*record))
      const key=pack!=null?pack+'-'+record:store.slice(0,-5)+':'+record
      if(pack!=null)assert.equal(names[key],hash)
      const word=rows.readUInt32LE(record*16)
      const width=(word&16383)+1,height=((word>>>14)&16383)+1
      const dx=(rows.readUInt32LE(record*16+4)>>>3)&127
      if(!slots.has(hash)||pack!=null)slots.set(hash,{key,store,record,width,height,dx})
    }
  } finally {fs.closeSync(fd)}
}
for(const p of fs.readdirSync(packs)) if(p.endsWith('.ttpf'))index(p)
const decoded=JSON.parse(fs.readFileSync('cache/index/ped_decorations.json','utf8'),
  (k,v,t)=>typeof v==='number'&&!Number.isSafeInteger(v)&&/^\d+$/.test(t.source)?BigInt(t.source):v)
const decorations=new Map(decoded.decorations.map(d=>[d.name.toString(16).padStart(8,'0'),d]))
const aliases=new Map(require('./cache/index/texture_dupes.json').pairs)
const masks={}
const keys=new Set()
const todo=new Map()
const missing=new Set()
for(const listing of [require('../Models/catalog.json'),require('./all-ped-links.json'),require('./staff-looks.json')]) {
  for(const [key,looks] of Object.entries(listing)) for(const look of looks) for(const l of look.layers) {
    const d=decorations.get(l.decoration)
    assert.equal(hash64(d.layers[l.layer].textures[0]),names[key])
    const mask=d.layers[l.layer+1]
    if(!(mask?.flags&4))continue
    assert(!['3817131d','378ad10c','44925bfd'].includes(l.category),'Unexpected body layer')
    assert.equal(mask.record_uv,l.record_uv)
    assert.deepEqual(mask.zone,l.zone)
    assert(!(l.flags&4),'Expected a diffuse layer before the mask')
    const hash=hash64(mask.textures[0])
    const stored=slots.has(hash)?hash:aliases.get(hash)
    const info=slots.get(stored)
    if(info) {
      if(!todo.has(info.store))todo.set(info.store,new Set())
      todo.get(info.store).add(stored)
    } else missing.add(hash)
    const {uv,zone,record_uv,clip,opacity,flags,mode}=mask
    const entry={decoration:l.decoration,previous:l.layer,layer:l.layer+1,print:key,
      category:l.category,projection:hash64(d.projection),hash,stored,...info,uv,zone,
      record_uv,mode,clip,opacity,flags,wrap_u:!!(flags&8),wrap_v:!!(flags&16),
      inverted:!!(flags&0x80000000),png:info?'masks/'+stored+'_m0.png':''}
    const id=l.decoration+':'+l.layer
    if(masks[id])assert.deepEqual(masks[id],entry)
    masks[id]=entry
    keys.add(key)
  }
}
console.log('Mask applications',Object.keys(masks).length,'linked prints',keys.size,'unresolved', [...missing])
console.log([...todo].map(([store,set])=>[store,set.size]))
if(process.argv.includes('--decode')) {
  fs.mkdirSync('masks',{recursive:true})
  const six=path.resolve('../../tools/sixng/sixng.exe')
  for(const [store,set] of todo) {
    const needs=[...set].filter(h=>!fs.existsSync('masks/'+h+'_m0.png'))
    if(needs.length) {
      const res=JSON.parse(cp.execFileSync(six,['--game',game,'--work',work,'ttpf',store,
        '--out','masks','--quiet','--hash',needs.join(',')],{windowsHide:true,encoding:'utf8'}))
      assert.equal(res.length,needs.length)
      for(const r of res)assert(!r.partial&&r.undecoded_bytes===0&&r.png,r.hash)
    }
    for(const hash of set) {
      const {width,height}=slots.get(hash)
      const b=fs.readFileSync('masks/'+hash+'_m0.png')
      assert.equal(b.toString('ascii',1,4),'PNG')
      assert.equal(b.readUInt32BE(16),width)
      assert.equal(b.readUInt32BE(20),height)
      assert.equal(b[25],6,'Expected RGBA PNG')
    }
  }
  fs.writeFileSync('masks.json',JSON.stringify(masks))
}
