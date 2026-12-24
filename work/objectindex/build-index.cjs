'use strict'
// Join a local SixNG texture-users report with the local TTPF hash table.
// Run node tools/catalog/world.cjs <game> <sixng-work> <destination.tsv>.
// Inputs come from 'sixng index levels packs textures data common' and
// 'sixng texture-users levels packs' in the same SixNG work directory.
// Columns: pack file, texture ID, original local hash, resource name,
// SixNG resource ID, material slot, shader hash, zero-based material ordinal.
const fs = require('node:fs')
const path = require('node:path')
const zlib = require('node:zlib')
const readline = require('node:readline')
const [game, cache, dest] = process.argv.slice(2)
if (!game || !cache || !dest || path.extname(dest).toLowerCase()!=='.tsv') throw Error('Expected game root, SixNG work directory and output file')
const index = path.join(cache, 'index')
const allowed = {
  maps: /^ttdb_maps_[0-7]_7$/,
  props: /^(ttdb_props_[0-3]_3|octa_imposters)$/,
  interiors: /^ttdb_interiors_[0-3]_3$/,
  vehicles: /^ttdb_vehicles(_loose_[01]_1)?$/,
  peds: /^(peds_loose|ttdb_peds_[0-3]_3)$/,
  graphics: /^ttdb_graphics$/,
  ui: /^(platform|ttdb_ui)$/,
  terrain: /^ttdb_terrain_([0-7]_7|image_based_[01]_1)$/,
  vfx: /^ttdb_vfx$/,
  lighting: /^lighting$/
}
// Restrict HDR indexing to the reviewed unsigned restaurant screens.
const menuScreens = new Set([
  '5c24456a4f75e247','49da9b5fbb874dad','73131de3f8f6a4f0',
  '1ef947b9b5acbfe6','ff9c9c569245685f','c9b0f60ae0b6b235'
])
const refs = new Map()
const textures = []
let packCount = 0
let entire = 0
function parsePack(folder, name, group) {
  const fd = fs.openSync(path.join(folder,name), 'r')
  const read = (offset,size) => {
    const b = Buffer.alloc(size)
    if (fs.readSync(fd,b,0,size,offset) !== size) throw Error('Incomplete texture header '+name)
    return b
  }
  try {
    const h = read(0,32)
    if (h.toString('ascii',0,4) !== 'RDS5') throw Error('Unknown texture pack '+name)
    const base = (h.readUInt32LE(16) & 0x3ffffff) * 256
    const t = read(base,16), n=t.readUInt32LE(8)
    if (t.toString('ascii',0,4) !== 'ETPF' || n > 1000000 || n*16 > t.readUInt32LE(12)) throw Error('Invalid texture catalog '+name)
    entire+=n
    const b = read(base+16,n*24)
    for (let i=1;i<n;i++) if(b.readBigUInt64LE(16*n+8*i)<=b.readBigUInt64LE(16*n+8*i-8)) throw Error('Unsorted hash list '+name)
    packCount++
    for (let id=0;id<n;id++) {
      const a=b.readUInt32LE(16*id), d=b.readUInt32LE(16*id+4), dx=(d>>3)&127
      const w=(a&16383)+1, h=((a>>14)&16383)+1
      if (((d>>10)&2047)>0 || ((d>>21)&3)!==1 || ((d>>24)&15)>3 || w>4096 || h>4096 ||
          ![28,71,72,77,78,91,95,98,99].includes(dx)) continue
      const hash=b.readBigUInt64LE(16*n+8*id).toString(16).padStart(16,'0')
      if (dx===95 && (group!=='props'||w!==1024||h!==512||!menuScreens.has(hash))) continue
      if (hash==='0000000000000000') continue
      const rec={name,id,hash,character:group==='peds'}
      if (refs.has(hash)) { refs.set(hash,-1); continue } // Never guess among duplicate store keys.
      refs.set(hash,textures.length)
      textures.push(rec)
    }
  } finally { fs.closeSync(fd) }
}
for(const [group, test] of Object.entries(allowed)) {
  const folder = path.join(game,'data','ttdb',group)
  if (!fs.existsSync(folder) || fs.lstatSync(folder).isSymbolicLink()) continue
  for (const f of fs.readdirSync(folder,{withFileTypes:true})) {
    if (!f.isFile()||!f.name.endsWith('.ttpf')||!test.test(f.name.slice(0,-5))) continue
    parsePack(folder,f.name,group)
  }
}
console.log({packs:packCount, records:entire, uniqueKeys:textures.length, ambiguousKeys:[...refs.values()].filter(x=>x<0).length})

const limit=8
const skip = /(?:^|_)w_|wpn|weap|gun|rifle|pistol|glock|grenade|bazooka|launcher|sniper|revolver|ammo|ammunition|missile|bomb|rocket|ar15|(?:^|_)uzi|suppressor|firearm|(?:^|_)smg|sawnoff|knife|dagger|machete|molotov|explosive|taser|ballistic|crossbow|lockon|flamethrower/i
// Match the exact display family so the brand name can pass the generic filter.
const excluded = name => skip.test(name) && !/^le_screen_b_fastfood_menu_taco_bomb_0[1-6]a$/i.test(name)
const safe=s=>typeof s==='string'&&/^[A-Za-z0-9_\-.$ +()]+$/.test(s)&&s.length<160
function cleanName(name){return safe(name)?name:''}
function output() {
  let count=0,ids=0,lines='',byGroup={}
  const temporary=dest+'.'+process.pid+'.tmp'
  fs.mkdirSync(path.dirname(dest),{recursive:true})
  const dst=fs.openSync(temporary,'wx')
  try{
    for(const t of textures){
      if(!t.uses?.length) continue
      ids++
      byGroup[t.name]=(byGroup[t.name]||0)+1
      for (const u of t.uses){
        lines+=[t.name,t.id,t.hash,u.name,u.id,u.slot,u.shader,u.order].join('\t')+'\n'
        if(++count%4096===0){fs.writeSync(dst,lines);lines=''}
      }
    }
    fs.writeSync(dst,lines)
  }finally{fs.closeSync(dst)}
  fs.renameSync(temporary,dest)
  console.log({count,ids,byGroup})
}
function drawableIDs(){
  const supported = new Set()
  const file = path.join(index,'levels.json')
  if (!fs.existsSync(file)) throw Error('Run the SixNG levels index first')
  const levels = JSON.parse(fs.readFileSync(file,'utf8'))
  for (const e of levels.entries) {
    // Only standalone drawables and fragments. Dictionary members require
    // distinct extraction paths. Their names still help with a search.
    if ((e.rtype==='dr'||e.rtype==='ft') && !e.members?.length && e.name && !excluded(e.name))
      supported.add(e.id)
  }
  if (!supported.size) throw Error('SixNG levels name recovery has not finished')
  return supported
}
const supported = drawableIDs()
const searchOnly = {key:'name-only', priority:10}

// Compact material records keep the full map index bounded. SixNG stores
// each unique material once and refers to it from a model's "mats" list.
const slots=[],slotIds=new Map()
function getSlot(key){
  if(slotIds.has(key))return slotIds.get(key)
  const id=slots.length
  if(id>=4096)throw Error('Unexpected slot count')
  slotIds.set(key,id)
  slots.push({key, priority:key==='diffusetex'?0:key==='diffusetex2'?1:/diffuse|albedo|emissive|decal/.test(key)?2:/norm|bump|spec|rough|dirt|height|mask/.test(key)?4:3})
  return id
}
function addUse(i,name,id,slot,shader,order){
  const t=textures[i]
  const uses=(t.uses??=[])
  const rank=slot.priority*100+ (!name?20:0)+ (/(?:^|_)(?:v?s?lod|low|distant|proxy|far)\d*(?:_|$)/i.test(name)?10:0)
  if(uses.length>=limit&&uses[uses.length-1].rank<=rank)return
  let duplicate=uses.findIndex(u=>name?u.name===name:u.id===id)
  if(duplicate>=0){
    if(uses[duplicate].rank<=rank)return
    uses.splice(duplicate,1)
  }
  let position=uses.length
  while(position&&uses[position-1].rank>rank)--position
  uses.splice(position,0,{name,id,slot:slot.key,rank,shader,order})
  if(uses.length>limit)uses.pop()
}
const aliasPath=path.join(index,'texture_dupes.json')
if(fs.existsSync(aliasPath)) {
  const aliases=JSON.parse(fs.readFileSync(aliasPath,'utf8'))
  for(const [from,to] of aliases.pairs)if(!refs.has(from)&&refs.has(to))refs.set(from,refs.get(to))
}
async function join(){
  const file=fs.createReadStream(path.join(index,'texture_users.jsonl.gz'))
  const input=file.pipe(zlib.createGunzip())
  file.on('error',e=>input.destroy(e))
  const source=readline.createInterface({input,crlfDelay:Infinity})
  let meta=null,mats=0,models=0,bindings=0,skipped=0
  let offsets,shaders,rows
  const cell=1<<20
  if(textures.length>=cell)throw Error('Too many textures')
  for await(const line of source){
    const row=JSON.parse(line)
    if(!meta){
      meta=row
      if(meta.texture_users!==1||!Number.isInteger(meta.materials)||meta.materials>4000000)throw Error('Unsupported SixNG material format')
      offsets=new Uint32Array(meta.materials+1)
      shaders=new Uint32Array(meta.materials)
      rows=new Uint32Array(Math.max(meta.materials*5,128))
      continue
    }
    if(row.m){
      if(mats>=meta.materials)throw Error('Additional materials')
      const [shader,list]=row.m
      if(!/^[0-9a-f]{8}$/i.test(shader))throw Error('Invalid shader ID')
      shaders[mats]=parseInt(shader,16)
      for (const [slot,h] of list) {
        const idx=refs.get(h)
        if(idx==null||idx<0||!safe(slot))continue
        if(bindings===rows.length){const grow=new Uint32Array(rows.length*2);grow.set(rows);rows=grow}
        rows[bindings++]=idx+getSlot(slot)*cell
      }
      offsets[++mats]=bindings
    }else{
      if(mats!==meta.materials||!Array.isArray(row.mats))throw Error('Unexpected record')
      ++models
      const asset=/^((?:levels|packs)\.rpf@[a-f0-9]{1,14})(?:#([^\t\n\r]+))?$/i.exec(row.id)
      if(!asset){skipped++;continue}
      const name=cleanName(row.name||asset[2])
      if(excluded(name))continue
      const id=asset[1], displayable=!asset[2]&&supported.has(id)
      for(let order=0;order<row.mats.length;order++){
        const m=row.mats[order]
        if(!Number.isInteger(m)||m<0||m>=mats)throw Error('Missing material '+m)
        for(let j=offsets[m];j<offsets[m+1];j++){
          const packed=rows[j],idx=packed&(cell-1)
          // Character appearances and assigned variants come from other
          // game tables. Do not infer 3D placement from a shared image.
          const slot=displayable&&!textures[idx].character?slots[packed>>>20]:searchOnly
          if(slot===searchOnly&&!name)continue
          addUse(idx,name,id,slot,shaders[m].toString(16).padStart(8,'0'),order)
        }
      }
    }
  }
  if(!meta||!bindings||mats!==meta.materials||models!==meta.models)throw Error('Incomplete SixNG report')
  console.log({mats,models,bindings,skipped,slots:slots.length})
  output()
}
join().catch(e=>{console.error(e);process.exitCode=1})
