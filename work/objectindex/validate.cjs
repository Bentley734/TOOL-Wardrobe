'use strict'
const fs = require('node:fs')
const records=fs.readFileSync('../WorldModels/ads.tsv','utf8').trim().split('\n').map(l=>l.split('\t'))
const known=new Map
for(const r of records){
  const k=r[2]+'|'+r[4]
  if(!known.has(k))known.set(k,[])
  known.get(k).push(r.slice(5,8).join('|'))
}
const color=/^(?:diffusetex[123]?|emissiveanimatedtexture|emissivetex|dirtdiffusetex|albedotex|decaltex|plate|basetex|diffusesampler|colortex)$/i
const identifiers=new Set, candidates=new Set, groups={},slots={},tags=new Set,knownNames=new Set
let rows=0,linked=0,verified=0,correct=0,matched=0,taxi=0,displayed=0
for(const l of fs.readFileSync(process.argv[2],'utf8').trim().split('\n')){
  const cells=l.split('\t'), [pack,id,hash,name,asset,slot,shader,order]=cells
  if(cells.length!==8 || !/^[a-z0-9_]+\.ttpf$/.test(pack) || !/^\d+$/.test(id) || !/^(levels|packs)\.rpf@[0-9a-f]+$/.test(asset) ||
      !/^[0-9a-f]{16}$/.test(hash)||!/^[a-f0-9]{8}$/.test(shader)||!/^\d+$/.test(order))throw Error('Invalid row')
  if(slot!=='name-only' && (pack.includes('peds')||asset.startsWith('packs.rpf')))throw Error('Character texture linked')
  if(!identifiers.has(hash)){groups[pack]=(groups[pack]||0)+1;identifiers.add(hash)}
  if(name)knownNames.add(hash)
  ++rows
  if(!color.test(slot))continue
  if(!candidates.has(hash)){ slots[slot]=(slots[slot]||0)+1;candidates.add(hash) }
  if(pack==='ttdb_maps_7_7.ttpf'&&id==='8256'&&hash==='7802156b851c984f'&&asset==='levels.rpf@2afa16010'&&slot==='diffusetex2')taxi++
  ++linked
  const source=known.get(hash+'|'+asset)
  if(source){
    ++matched
    if(source.includes(cells.slice(5,8).join('|'))) ++correct
  }
}
if(!taxi||matched<400||correct<matched*.95)throw Error('Failed cross-check '+matched+'/'+correct)
console.log({rows,linked,matched,correct,taxi,known:knownNames.size,ids:identifiers.size,preview:candidates.size})
console.log({groups,slots})
