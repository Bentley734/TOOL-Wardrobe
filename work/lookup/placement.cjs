// Does each print appear in wardrobe metadata, skin-decoration metadata, or
// only as an auxiliary layer? Keep these hints separate from verified shops.
'use strict'
const fs=require('node:fs')
const path=require('node:path')
const index=path.join(__dirname,'../Models/cache/index')
const selected=require('../Models/catalog.json')
const hashes=require('./hashes.json')
const byHash=new Map(Object.entries(hashes).map(([key,h])=>[h,key]))
const pad64=n=>BigInt(n).toString(16).padStart(16,'0')
const pad32=n=>n.toString(16).padStart(8,'0')
const data=name=>JSON.parse(fs.readFileSync(path.join(index,name+'.json'),'utf8'),
  (key,val,t)=>typeof val==='number' && !Number.isSafeInteger(val) && /^\d+$/.test(t.source)
    ? BigInt(t.source) : val)
const aliases=fs.existsSync(path.join(index,'texture_dupes.json'))?
  new Map(data('texture_dupes').pairs) : new Map()
const byKey=Object.fromEntries(Object.keys(hashes).map(k=>[k,{hash:hashes[k],layers:[],aux:[]}]))
const prints=data('ped_decorations')
const slots={'3817131d':'Body upper','378ad10c':'Head','44925bfd':'Body lower'}
const skin=new Set(Object.keys(slots))
for(const [k,items] of Object.entries({...selected,...require('./additional.json')})) {
  for(const item of items) for(const layer of item.layers) slots[layer.category]??=item.slot
}
const labels={'b7174333':'tshirts','9925c067':'hats','690ffee0':'sweatshirts',
  '1b3e549c':'shirts','3f50f104':'tanktops','70d4be6a':'hoodies'}
const names=path.join(process.env.LOCALAPPDATA||'','VODKA/menyooStuff/names.json')
if(fs.existsSync(names)) {
  const db=JSON.parse(fs.readFileSync(names,'utf8'))
  for(const it of db.wardrobe_items) labels[it.cat_hash.slice(2)]??=it.slot
}
for(const d of prints.decorations) {
  const decoration=pad32(d.name)
  const category=pad32(d.category)
  const slot=slots[category]||''
  const label=labels[category]||slot
  d.layers.forEach((l,layer)=>{
    const textures=l.textures.map(pad64)
    textures.forEach((h,channel)=>{
      if(h==='0000000000000000')return
      const key=byHash.get(h)||byHash.get(aliases.get(h))
      if(!key)return
      if(channel) {
        byKey[key].aux.push({decoration,category,slot,label,layer,channel})
      } else {
        const {uv,zone,clip,record_uv,flags,opacity,saturation,mode,colours}=l
        byKey[key].layers.push({decoration,category,slot,label,layer,textures,
          uv,zone,clip,record_uv,flags,opacity,saturation,mode,colours})
      }
    })
  })
}
const out={}
const counts={}
for(const [k,items] of Object.entries(selected)) {
  const rec=byKey[k]
  const categories=[...new Set(rec.layers.map(l=>l.category))]
  const hasSkin=categories.some(c=>skin.has(c))
  const hasGarment=categories.some(c=>slots[c]&&!skin.has(c))
  const group=hasSkin&&hasGarment?'mixed':hasSkin?'skin':items.length?'shop':hasGarment?'garment':
    rec.layers.length?'unknown':rec.aux.length?'auxiliary':'unreferenced'
  counts[group]=(counts[group]||0)+1
  out[k]={group,categories,labels:[...new Set(rec.layers.map(l=>l.label).filter(Boolean))],...rec}
}
console.log(counts)
fs.writeFileSync(path.join(__dirname,'placement.json'),JSON.stringify(out))
fs.writeFileSync(path.join(__dirname,'missing-placements.json'),
  JSON.stringify(Object.fromEntries(Object.entries(byKey).filter(([k,r])=>!selected[k]
    && r.layers.some(l=>l.slot&&!skin.has(l.category))))))
