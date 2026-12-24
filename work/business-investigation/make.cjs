// Run from work/business-investigation after placement.cjs and npcs.cjs.
'use strict'
const fs=require('node:fs')
const path=require('node:path')
const assert=require('node:assert/strict')
const models=path.resolve(__dirname,'../Models/cache/index')
const lookup=path.resolve(__dirname,'../lookup')
const packs=require(path.join(models,'packs.json'))
const shops=require(path.join(models,'shops_v1.json'))
const presets=require(path.join(models,'material_presets.json')).presets
const missing=require(path.join(lookup,'missing-placements.json'))
const present=require(path.join(lookup,'placement.json'))
const variations=fs.readdirSync(path.join(lookup,'variations')).filter(x=>x.endsWith('.json')).sort().flatMap(x=>require(path.join(lookup,'variations',x)).items)
const write=(file,data)=>fs.writeFileSync(path.join(__dirname,file),typeof data==='string'?data:JSON.stringify(data))
// First 64 bits of MurmurHash3 x64, seed zero, ASCII lowercase name.
// Public asset ID format as documented by SixNG in meta7a.rs.
function guid(s) {
  const bytes=Buffer.from(s.toLowerCase())
  const word=x=>BigInt.asUintN(64,x)
  const rot=(v,k)=>word((v<<k)|(v>>(64n-k)))
  const c=0x87c37b91114253d5n, d=0x4cf5ad432745937fn
  const mix=(v,a,k,b)=>word(rot(word(v*a),k)*b)
  const avalanche=v=>{
    v=word((v^(v>>33n))*0xff51afd7ed558ccdn)
    v=word((v^(v>>33n))*0xc4ceb9fe1a85ec53n)
    return v^(v>>33n)
  }
  let a=0n,b=0n,i=0
  while(i+16<=bytes.length) {
    a^=mix(bytes.readBigUInt64LE(i),c,31n,d)
    a=word((rot(a,27n)+b)*5n+0x52dce729n)
    b^=mix(bytes.readBigUInt64LE(i+8),d,33n,c)
    b=word((rot(b,31n)+a)*5n+0x38495ab5n)
    i+=16
  }
  const tail=Buffer.alloc(16)
  bytes.copy(tail,0,i)
  a^=mix(tail.readBigUInt64LE(),c,31n,d)^BigInt(bytes.length)
  b^=mix(tail.readBigUInt64LE(8),d,33n,c)^BigInt(bytes.length)
  a=word(a+b)
  b=word(a+b)
  return word(avalanche(a)+avalanche(b)).toString(16).padStart(16,'0')
}
assert.equal(guid('hatvisor_fr1_002_regular_ws00_full'),'1d50c86112d1ce3a')
const byGuid=new Map()
for(const t of packs.entries) {
  if(t.rtype==='dr'&&t.name) {
    const name=t.name.toLowerCase(),id=guid(name)
    assert(!byGuid.has(id)||byGuid.get(id)===name)
    byGuid.set(id,name)
  }
}
const byDrawable=new Map()
for(const item of shops.items) {
  if(item.drawable && item.asset_guid===guid(item.drawable)) byDrawable.set(item.drawable,item)
}

const excluded=new Set(['3817131d','378ad10c','44925bfd'])
const placements={...present,...missing}
const byDecoration=new Map()
const omitted=new Map()
for(const [key,rec] of Object.entries(placements)) {
  // Reject a record shared with body or face decorations, even if it also has a clothing role.
  if(rec.layers.some(l=>excluded.has(l.category))) {omitted.set(key,'body or head');continue}
  for(const id of new Set(rec.layers.map(l=>l.decoration))) {
    if(!byDecoration.has(id))byDecoration.set(id,[])
    byDecoration.get(id).push(key)
  }
}
const looks={}, slots={}, assignments={}
let invalid=0,ignored=0
for(const row of variations){
  const keys=[...new Set(row.decorations.flatMap(d=>byDecoration.get(d)||[]))]
  if(keys.length===0)continue
  const {item,guid:asset_guid,decorations,preset,skins,colour_tag,colour,tint,resource,variation,model}=row
  const drawable=byGuid.get(asset_guid)
  if(!drawable){invalid++;continue}
  if(/^(?:crm_|crb_|fingernails)|(?:^|_)(?:head|hair|face|skin|body|hand|feet|eyes|legs|teeth|bodyupper|bodylower)(?:_|$)/.test(drawable)){ignored++;continue}
  const found=byDrawable.get(drawable)
  const fitToken=drawable.split('_').find(t=>/^[fm][rbocki0]\d$/.test(t))
  const fit=found?.fit||(fitToken?(fitToken[0]==='f'?'female':'male'):'unisex')
  const palette=presets[preset]?.map(swatches=>swatches?.[0])||row.preset_colours
  const preset_colours=palette?.map(s=>s?Array.from(Buffer.from(s,'hex')).slice(0,3):null)
  const styling={decorations,preset,preset_colours,colour_tag,colour,skins}
  if(tint)Object.assign(styling,{tint_rows:tint.rows,tint_palette:tint.palette,
    tint_from_item:tint.from_item,tint_default_palette:tint.default_palette})
  for(const key of keys) {
    const layers=placements[key].layers.filter(l=>decorations.includes(l.decoration)).map(l=>({...l,hash:placements[key].hash}))
    const slot=found?.slot||layers.find(l=>l.slot)?.slot||(/^(apronbib|patchswat|tagname)/.test(drawable)?'Accessories':
      drawable.startsWith('coatrain_')?'Tops':'')
    if(!slot)continue
    const label=found?.label_hash?drawable:found?.label||drawable
    const record={item,asset_guid,drawable,slot,fit,label,styling,layers,source:'ped-variations',
      resource,variation,model}
    const positions=layers.map(l=>[l.uv,l.zone,l.record_uv,l.clip,l.flags,l.opacity,
        l.saturation,l.mode,l.colours,l.textures])
    const signature=JSON.stringify([drawable,positions,preset_colours||preset,colour,tint?.palette,tint?.rows,skins])
    const variants=(slots[key]??=new Map())
    if(variants.has(signature)) {
      const saved=variants.get(signature)
      if(item!==saved.item) {
        saved.other_items??=[]
        if(!saved.other_items.includes(item))saved.other_items.push(item)
      }
    } else variants.set(signature,record)
    const person=resource.slice('packs.rpf@'.length)
    ;(assignments[person]??=[]).push({key,item,variation,drawable})
  }
}
for(const [k,records] of Object.entries(slots))if(missing[k]) looks[k]=[...records.values()]
for(const k of Object.keys(missing))if(!looks[k]&&!omitted.has(k))omitted.set(k,'no confirmed NPC garment')
const items=Object.values(looks).flat()
const names=new Set(items.map(r=>r.drawable))
const ids=packs.entries.filter(e=>e.rtype==='dr'&&names.has(e.name)).map(e=>e.id)
assert(ids.length&&ids.every(x=>/^packs\.rpf@[a-f0-9]+$/.test(x)))
write('staff-looks.json',looks)
write('staff-ids.txt',ids.join('\n')+'\n')
write('staff-assignments.json',assignments)
write('staff-omitted.json',Object.fromEntries([...omitted].filter(([k])=>missing[k])))
console.log({additional:Object.keys(looks).length,looks:items.length,drawables:names.size,totalPacks:ids.length,invalid,ignored,omitted:omitted.size})
for(const key of ['0-1461','1-1636','3-516','3-1441','1-1392','1-1049','0-1087','3-1210','2-1035','2-401','0-1151'])console.log(key,looks[key]?.length,looks[key]?.[0].drawable,omitted.get(key))
