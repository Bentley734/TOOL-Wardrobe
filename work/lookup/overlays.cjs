// Preserve the categorical evidence for review. A source texture alone
// cannot distinguish a printed emblem from a larger shirt design.
const fs=require('node:fs')
const other=require('./additional.json')
const defs=require('./cache/index/ped_decorations.json')
const active=l=>l.textures[0]&&l.opacity>0 && !(l.flags&(0x4|0x100000))
const visible=new Map(defs.decorations.map(d=>[d.name.toString(16).padStart(8,'0'),d.layers.filter(active).length]))
const candidates={}
const raw=new Set()
for(const [key,items] of Object.entries(other)) {
  for(const item of items) {
    const layers=item.layers.filter(l=>l.category==='b7174333'||l.category==='9925c067')
    if(!layers.length)continue
    raw.add(key)
    const overlays=layers.filter(active)
    if(!overlays.length)continue
    const count=item.styling.decorations.reduce((a,id)=>a+visible.get(id),0)
    ;(candidates[key]??=[]).push({...item,layers:overlays,visibleDiffuseLayers:count})
  }
}
fs.writeFileSync(require('node:path').join(__dirname,'additional-overlays.json'),JSON.stringify(candidates))
const keys=Object.keys(candidates)
const count=fn=>keys.filter(k=>candidates[k].some(r=>r.layers.some(l=>fn(l,r)))).length
console.log({total:raw.size,active:keys.length,tee:count(l=>l.category==='b7174333'),
  hat:count(l=>l.category==='9925c067'),sole:count((l,r)=>r.visibleDiffuseLayers===1),
  soleTee:count((l,r)=>r.visibleDiffuseLayers===1&&l.category==='b7174333'),
  soleHat:count((l,r)=>r.visibleDiffuseLayers===1&&l.category==='9925c067'),
  mode1:count(l=>l.mode===1),soleMode1:count((l,r)=>r.visibleDiffuseLayers===1&&l.mode===1),
  first:count(l=>l.layer===0),soleNoWrap:count((l,r)=>r.visibleDiffuseLayers===1&&!(l.flags&0x18))})
