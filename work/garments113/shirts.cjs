'use strict'
// Match the separate clothing material reference, never the global palette.
// Only index a resolved variation with one unique item/preset pair in its own RPF resource.
const fs=require('node:fs'),path=require('node:path'),z=require('node:zlib'),crypto=require('node:crypto')
const [game,work,output,subset]=process.argv.slice(2)
const index=path.join(work,'Models','cache','index')
const read=file=>JSON.parse(fs.readFileSync(file,'utf8'))
const presets=read(path.join(index,'material_presets.json')).presets
const packs=read(path.join(index,'packs.json')).entries
const check=output==='--check'?fs.readFileSync(subset,'utf8').trim().split('\t'):null
// Keep the 'shirt' wire tag for compatibility with earlier color edits.
// Resolve verified garment assets only. Exclude body, hair and mannequin meshes.
const wearable=/^(?:apron|armor|bagstrap|bandana|basebottoms|basetops|beltattachment|bodice|bodysuit|boots|bra|cape|coat|costume|dress|fullbody|gilet|gloves|goggles|hat|headphones|helmet|hoodie|jacket|jersey|lingerie|masks|medicaldressing|necklace|pants|piercing|rings|schelmet|scupperaccs|shades|shirt|shoes|shorts|skirt|socks|specs|sweater|sweatshirt|swimsuit|tagname|tanktop|towel|tshirt|undies|vest|watch|wrap)/
function garment(name){
  return wearable.test(name.replace(/^(?:cs_(?:dj_)?[a-z0-9]+_|player_story[0-9]+_[0-9]+_|u_m_m_farm_monster_man_|s01_)/,''))
}

// Match the GUID routine in links.cjs. The drawable text in the variation
// cache can be a fallback chosen by matching textures.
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
const drawables=new Map()
for(const t of packs){
  if(t.rtype!=='dr'||!t.name)continue
  const name=t.name.toLowerCase()
  if(!garment(name)||!/^[a-z0-9_]+$/.test(name))continue
  const id=guid(name)
  if(drawables.has(id)&&drawables.get(id)!==name)throw Error('Ambiguous clothing GUID')
  drawables.set(id,name)
}

// Previous catalog labels can differ. Preserve the full item/header guard,
// resource and material identity while correcting the displayed mesh name.
function identity(line){
  const fields=line.split('\t')
  fields[3]=''
  return fields.join('\t')
}
const prior=new Set()
if(!check)for(const file of ['shirts.tsv','garments.tsv']){
  const existing=path.join(work,'Embedded',file)
  if(fs.existsSync(existing))for(const line of fs.readFileSync(existing,'utf8').trim().split(/\r?\n/))prior.add(identity(line))
}
const byID=new Map()
const variations=path.join(work,'lookup','variations')
for(const f of fs.readdirSync(variations).filter(f=>f.endsWith('.json')).sort()){
  for(const v of read(path.join(variations,f)).items){
    if(check&&v.resource!==check[2])continue
    const drawable=drawables.get(v.guid)
    if(!drawable||!/^[a-f\d]{8}$/.test(v.item)||!presets[v.preset]?.[0]?.[0])continue
    if(!byID.has(v.resource))byID.set(v.resource,new Map())
    const map=byID.get(v.resource)
    // Multiple poses (e.g. tucked and untucked shirts) can use one item.
    // Pick one declared mesh, preferably the one matching the cache label.
    const previous=map.get(v.item)
    if(!previous)map.set(v.item,{...v,drawable})
    else if(previous.preset!==v.preset)previous.ambiguous=true
    else if(drawable===v.drawable)previous.drawable=drawable
  }
}
const fd=fs.openSync(path.join(game,'packs.rpf'),'r')
let rows=[],skipped=0
const hex=n=>n.toString(16).padStart(8,'0')
function page([pos,n,u]){
  if(!(n>0&&n<=64e6&&u>0&&u<=64e6&&Number.isSafeInteger(pos)&&pos>0))throw Error('Invalid clothing page')
  const b=Buffer.alloc(n)
  if(fs.readSync(fd,b,0,n,pos)!==n)throw Error('Short clothing page')
  const {buffer,engine}=z.inflateSync(b,{info:true,maxOutputLength:u})
  if(buffer.length!==u||engine.bytesWritten!==n)throw Error('Clothing stream changed size')
  return buffer
}
// 7A NPC variation directories use resource-relative pointers and the
// same typed 88-byte apparel structures as the shop PSIN table below.
function variationBlocks(raw){
  if(raw.length<80||raw.toString('ascii',16,20)!=='0DRP'||raw.readUInt32LE(20)!==0x7a)return []
  const count=raw.readUInt16LE(76),table=raw.readUInt32LE(56)-0x50000000
  if(table<0||table+16*count>raw.length)return []
  const blocks=[]
  for(let i=table;i<table+16*count;i+=16){
    if(raw.readUInt32LE(i)!==0xf795e8ba)continue
    const size=raw.readUInt32LE(i+4),start=raw.readUInt32LE(i+8)-0x50000000
    if(!size||size%88||start<0||start+size>raw.length)return []
    blocks.push({start,size})
  }
  return blocks.sort((a,b)=>a.start-b.start)
}

// Resolve otherwise unnamed official hat/eyewear parents. Inheritance is
// resource-local. Never offer a write to a zero-valued child, and never
// infer a parent if an unverified sibling might inherit the same change.
function inheritedOwners(raw,blocks,items){
  const parents=new Map(),ownerType=new Map(),duplicates=new Set(),seen=new Set()
  for(const {start,size} of blocks){
    for(let pos=start;pos<start+size;pos+=88){
      const id=hex(raw.readUInt32LE(pos)),type=raw.readUInt32LE(pos+24)
      if(seen.has(id))duplicates.add(id)
      seen.add(id)
      if(!raw.readUInt32LE(pos+36)){
        const parent=hex(raw.readUInt32LE(pos+4))
        if(parent==='00000000')continue
        if(!parents.has(parent))parents.set(parent,[])
        parents.get(parent).push({id,type})
      }else if(type===0x9925c067||type===0xd49a5421)ownerType.set(id,type)
    }
  }
  for(const [id,type] of ownerType){
    if(items.has(id)||duplicates.has(id)||!parents.has(id))continue
    const children=parents.get(id)
    const first=items.get(children[0].id)
    if(!first||first.ambiguous)continue
    const shape=v=>v.drawable.replace(/_ws0[01]_full$/,'_full')
    const valid=children.every(child=>{
      const v=items.get(child.id)
      return v&&!v.ambiguous&&!duplicates.has(child.id)&&!parents.has(child.id)&&
        (child.type===0||child.type===type)&&v.preset===first.preset&&shape(v)===shape(first)&&
        (type===0x9925c067?/^hat/:/^(?:shades|specs)/).test(v.drawable)
    })
    if(valid)items.set(id,{preset:first.preset,drawable:first.drawable})
  }
}

// Only the actual material owner is editable. A zero preset inherits
// through the parent item at +4 and is recorded as an affected child.
function clothing(e,blocks,raw,items){
  const starts=[0]
  for(const [, ,size] of e.streams)starts.push(starts.at(-1)+size)
  if(starts.at(-1)!==raw.length||raw.length!==e.usize)throw Error('Clothing resource size mismatch')
  const owners=new Map(),parents=new Map(),seen=new Set(),duplicate=new Set()
  let pageIndex=0
  for(const {start,size} of blocks){
    for(let pos=start;pos<start+size;pos+=88){
      const id=hex(raw.readUInt32LE(pos)),current=hex(raw.readUInt32LE(pos+36))
      if(seen.has(id)){duplicate.add(id);continue}
      seen.add(id)
      if(current==='00000000'){
        parents.set(id,hex(raw.readUInt32LE(pos+4)))
        continue
      }
      const v=items.get(id)
      if(!v||v.ambiguous||!presets[current]?.[0]?.[0])continue
      // A record may straddle a stream boundary. Verify the full header
      // while binding the edit only to the page containing its four bytes.
      while(pos+36>=starts[pageIndex+1])pageIndex++
      if(pos+40>starts[pageIndex+1])continue
      const at=pos-starts[pageIndex]
      const guard=crypto.createHash('sha256').update(raw.subarray(pos,pos+36)).digest('hex')
      const row=['shirt','packs',e.id,v.drawable,id,at,...e.streams[pageIndex],at+36,4,1,1,1,0,1,29,0,guard,'ok',v.preset].join('\t')
      if(check||current===v.preset||prior.has(identity(row)))owners.set(id,{row,children:[]})
    }
  }
  for(const id of duplicate){parents.delete(id);owners.delete(id)}
  for(const [id,parent] of parents){
    let target=parent
    const visited=new Set([id])
    while(parents.has(target)&&!visited.has(target)){
      visited.add(target)
      target=parents.get(target)
    }
    owners.get(target)?.children.push(id)
  }
  return owners
}
const shared=[]
function include(resource,id,{row,children}){
  rows.push(row)
  if(children.length)shared.push([resource,id,children.sort().join(',')].join('\t'))
}
for(const e of packs){
  const items=byID.get(e.id)
  if(!items||e.sub!=='7a'||e.id!=='packs.rpf@'+e.off.toString(16)||e.usize>64e6)continue
  let raw
  try{raw=Buffer.concat(e.streams.map(page))}catch(ex){if(check)throw ex;skipped+=items.size;continue}
  const blocks=variationBlocks(raw)
  inheritedOwners(raw,blocks,items)
  const found=clothing(e,blocks,raw,items)
  for(const [id,record] of found)include(e.id,id,record)
  skipped+=items.size-found.size
}
// The player's wardrobe is a PSIN table in a separate packs.rpf entry.
// Read its typed block directory. A repeated player/NPC item hash does not
// imply a shared material record. Keep the resource ID in the edit key.
function wardrobeBlocks(first,size) {
  if(first.length<24||first.toString('ascii',0,4)!=='PSIN')return []
  const limit=first.readUInt32BE(4)
  if(limit>size||limit<24)return []
  const blocks=[]
  let pos=8
  while(pos+16<=first.length&&first.readUInt32LE(pos+8)===0xaaaaaaaa&&first.readUInt32LE(pos+12)===0xaaaaaaaa) {
    blocks.push({type:first.readUInt32LE(pos),size:first.readUInt32LE(pos+4)})
    pos+=16
  }
  const align=n=>Math.ceil(n/16)*16
  pos=align(pos)
  for(const block of blocks){block.start=pos;pos+=align(block.size)}
  if(pos!==limit)return []
  return blocks.filter(b=>b.type===0xf795e8ba&&b.size>0&&b.size%88===0)
}

const shops=path.join(index,'shops_v1.json')
let shopCount=0
if(fs.existsSync(shops)&&(!check||packs.some(e=>e.id===check[2]&&e.kind==='pso'))){
  const byHash=new Map()
  for(const v of read(shops).items){
    if(v.kind!=='clothing'||!v.drawable||drawables.get(v.asset_guid)!==v.drawable||!presets[v.styling?.preset]?.[0]?.[0])continue
    if(!Number.isInteger(v.id_hash)||hex(v.id_hash)!==v.id)continue
    byHash.set(v.id,byHash.has(v.id)?null:{drawable:v.drawable,preset:v.styling.preset})
  }
  const matches=new Map()
  for(const e of packs){
    if(e.kind!=='pso'||e.id!=='packs.rpf@'+e.off.toString(16)||!e.streams?.length||e.usize>64e6||e.usize<byHash.size*88)continue
    if(check&&e.id!==check[2])continue
    let first,blocks,raw
    try{
      first=page(e.streams[0])
      blocks=wardrobeBlocks(first,e.usize)
      if(!blocks.length)continue
      raw=Buffer.concat([first,...e.streams.slice(1).map(page)])
    }catch(ex){if(check)throw ex;continue}
    const found=clothing(e,blocks,raw,byHash)
    for(const [id,record] of found)matches.set(id,matches.has(id)?null:{resource:e.id,record})
  }
  for(const [id,hit] of matches){
    if(hit){include(hit.resource,id,hit.record);shopCount++}
  }
  skipped+=byHash.size-shopCount
}
fs.closeSync(fd)
if(check){
  const line=check.join('\t')
  const legacy=path.join(work,'Embedded','shirts.tsv')
  if(!rows.includes(line)&&!(fs.existsSync(legacy)&&rows.some(r=>identity(r)===identity(line))&&
    fs.readFileSync(legacy,'utf8').trim().split(/\r?\n/).includes(line)))throw Error('The garment no longer matches its resource. Recheck the clothing index.')
}else{
  const colors=Object.entries(presets).filter(([id,p])=>/^[a-f\d]{8}$/.test(id)&&/^[a-f\d]{8}$/.test(p[0]?.[0])).map(([id,p])=>[id,...p.map(s=>s?.[0]?.slice(0,6)||'-')].join('\t'))
  fs.writeFileSync(output+'.shared',shared.length?shared.join('\n')+'\n':'')
  fs.writeFileSync(output+'.colors',colors.join('\n')+'\n')
  fs.writeFileSync(output,rows.join('\n')+'\n')
  console.log({garments:rows.length,shopCount,sharedParents:shared.length,
    indirectOrSkipped:skipped,presets:colors.length})
}
