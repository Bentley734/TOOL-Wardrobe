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
if (!game || !cache || !dest) throw Error('Expected game root, SixNG work directory and output file')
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
    for (let i=1;i<n;i++) if(b.readBigUInt64LE(16*n+8*i)<=b.readBigUInt64LE(16*n+8*i-8)) throw Error("Unsorted hash list "+name)
    packCount++
    for (let id=0;id<n;id++) {
      const a=b.readUInt32LE(16*id), d=b.readUInt32LE(16*id+4), dx=(d>>3)&127
      const w=(a&16383)+1, h=((a>>14)&16383)+1
      if (((d>>10)&2047)>0 || ((d>>21)&3)!==1 || ((d>>24)&15)>3 || w>4096 || h>4096 ||
          ![28,71,72,77,78,91,98,99].includes(dx)) continue
      const hash=b.readBigUInt64LE(16*n+8*id).toString(16).padStart(16,'0')
      if (hash==='0000000000000000') continue
      const rec={name,id,hash,dx,character:group==='peds'}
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
const safe=s=>typeof s==='string'&&/^[A-Za-z0-9_\-.$ +()]+$/.test(s)&&s.length<160
function cleanName(name){return safe(name)?name:''}
function output() {
  let count=0,ids=0,lines='',byGroup={}
  const temporary=dest+'.'+process.pid+'.tmp'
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
  if (!fs.existsSync(file)) return supported
  const levels = JSON.parse(fs.readFileSync(file,'utf8'))
  for (const e of levels.entries) {
    // Only standalone drawables and fragments. Dictionary members require
    // distinct extraction paths. Their names still help with a search.
    if ((e.rtype==='dr'||e.rtype==='ft') && !e.members?.length && e.name && !skip.test(e.name))
      supported.add(e.id)
  }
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
const records=fs.readFileSync(path.join(__dirname,'named2.tsv'),'utf8').trim().split('\n')
for(let line of records){
  const [pack,n,h,name,id]=line.split('\t')
  const i=refs.get(h)
  if(i==null||i<0||skip.test(name))continue
  const t=textures[i]
  if(t.name!==pack||t.id!==+n)throw Error('Mismatch '+line)
  const slot=supported.has(id)&&!t.character&&[72,78,91,99].includes(t.dx)?{key:'',priority:0}:searchOnly
  addUse(i,name,id,slot,'',-1)
}
output()
console.log('Color candidates',textures.filter(t=>t.uses?.some(u=>u.slot==='')).length)
