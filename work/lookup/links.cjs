// Join only explicit ped decoration IDs and exact declared model asset IDs.
// Discard SixNG's texture-based model fallback when it fails GUID validation.
const fs=require('node:fs')
const assert=require('node:assert/strict')
process.chdir(__dirname)
const p=require('./placement.json')
const packs=require('./cache/index/packs.json')
const shops=require('./cache/index/shops_v1.json')
const presets=require('./cache/index/material_presets.json').presets
const allKeys=process.argv.includes('--all')
const variations=fs.readdirSync('variations').filter(x=>x.endsWith('.json')).sort().map(f=>require('./variations/'+f))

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
const byDecoration=new Map()
const matched={}
const misses={}
for(const [key,rec] of Object.entries(p))if(rec.group==='garment'||rec.group==='unknown'||allKeys&&rec.group==='shop') {
  for(const id of new Set(rec.layers.map(l=>l.decoration))) {
    if(!byDecoration.has(id))byDecoration.set(id,[])
    byDecoration.get(id).push(key)
  }
}
const seen=new Set()
let missingNames=0,guidMismatch=0
for(const row of variations.flatMap(v=>v.items)) {
  const keys=[...new Set(row.decorations.flatMap(d=>byDecoration.get(d)||[]))]
  if(!keys.length)continue
  const {item,guid:asset_guid,decorations,preset,skins,colour_tag,colour,tint,resource,variation,model}=row
  const signature=JSON.stringify([item,asset_guid,decorations,preset,tint,skins,colour_tag,colour])
  if(seen.has(signature))continue
  seen.add(signature)
  const drawable=byGuid.get(asset_guid)
  if(!drawable) {
    missingNames++
    for(const k of keys)(misses[k]??=[]).push({item,asset_guid,decorations,resource,variation})
    continue
  }
  if(row.drawable!==drawable)guidMismatch++
  const found=byDrawable.get(drawable)
  const fitToken=drawable.split('_').find(t=>/^[fm][rbocki0]\d$/.test(t))
  const fit=found?.fit||(fitToken?(fitToken[0]==='f'?'female':'male'):'unisex')
  const palette=presets[preset]?.map(swatches=>swatches?.[0])||row.preset_colours
  const preset_colours=palette?.map(s=>s?Array.from(Buffer.from(s,'hex')).slice(0,3):null)
  const styling={decorations,preset,preset_colours,colour_tag,colour,skins}
  if(tint)Object.assign(styling,{tint_rows:tint.rows,tint_palette:tint.palette,
    tint_from_item:tint.from_item,tint_default_palette:tint.default_palette})
  for(const key of keys) {
    const layers=p[key].layers.filter(l=>decorations.includes(l.decoration)).map(l=>({...l,hash:p[key].hash}))
    const slot=found?.slot||layers[0].slot||(/^(apronbib|patchswat)/.test(drawable)?'Accessories':
      drawable.startsWith('coatrain_')?'Tops':'')
    const label=found?.label_hash?drawable:found?.label||drawable
    const record={item,asset_guid,drawable,slot,fit,label,styling,layers,source:'ped-variations',
      resource,variation,model}
    ;(matched[key]??=[]).push(record)
  }
}
const all=Object.values(matched).flat()
const count=g=>Object.keys(matched).filter(k=>p[k].group===g).length
console.log({verifiedDrawableCount:byGuid.size,shopDrawableCount:byDrawable.size,
  files:variations.length,resources:variations.reduce((a,x)=>a+x.counts.resources,0),
  variations:variations.reduce((a,x)=>a+x.counts.variations,0),matched:Object.keys(matched).length,
  garment:count('garment'),unknown:count('unknown'),links:all.length,missingNames,guidMismatch,
  shopDrawables:all.filter(x=>byDrawable.has(x.drawable)).length,drawables:new Set(all.map(x=>x.drawable)).size,
  remaining:Object.keys(p).filter(k=>!matched[k]&&p[k].group==='garment')})
if(!allKeys) {
  fs.writeFileSync('ped-links.json',JSON.stringify(matched))
  fs.writeFileSync('ped-unresolved.json',JSON.stringify(misses))
} else {
  const output={}
  const names=new Set()
  for(const key of Object.keys(p)) {
    const variants=new Map()
    for(const rec of matched[key]||[]) {
      if(rec.drawable.startsWith('crm_'))continue // animal-only hats
      assert(!/(^|_)(head|hair|face|skin|body|hand|feet|eyes|legs|teeth|bodyupper|bodylower)_/.test(rec.drawable))
      assert(rec.slot && rec.fit)
      const {preset_colours,preset,colour,tint_palette,tint_rows,skins}=rec.styling
      const positions=rec.layers.map(l=>[l.uv,l.zone,l.record_uv,l.clip,l.flags,l.opacity,
        l.saturation,l.mode,l.colours,l.textures])
      const signature=JSON.stringify([rec.drawable,positions,preset_colours||preset,colour,tint_palette,tint_rows,skins])
      if(variants.has(signature)) {
        const saved=variants.get(signature)
        if(rec.item!==saved.item) {
          saved.other_items??=[]
          if(!saved.other_items.includes(rec.item))saved.other_items.push(rec.item)
        }
      } else variants.set(signature,rec)
      names.add(rec.drawable)
    }
    output[key]=[...variants.values()]
  }
  const rows=Object.values(output).flat()
  console.log('After deduplication',Object.values(output).filter(a=>a.length).length,
    'records,',rows.length,'variants,',names.size,'drawables')
  console.log('Variations on earlier non-shop hits',Object.keys(output).filter(k=>p[k].group!=='shop'&&output[k].length).length)
  fs.writeFileSync('all-ped-links.json',JSON.stringify(output))
}
