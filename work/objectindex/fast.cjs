'use strict'
// Join a local SixNG texture-users report with the local TTPF hash table.
// Run node build-index.cjs <game> <sixng-work> <destination.tsv>.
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
const byPack = new Map()
let entire = 0
function parsePack(folder, name) {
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
    const pack = byPack.size
    byPack.set(name, pack)
    for (let id=0;id<n;id++) {
      const a=b.readUInt32LE(16*id), d=b.readUInt32LE(16*id+4), dx=(d>>3)&127
      const w=(a&16383)+1, h=((a>>14)&16383)+1
      if (((d>>10)&2047)>0 || ((d>>21)&3)!==1 || ((d>>24)&15)>3 || w>4096 || h>4096 ||
          ![28,71,72,77,78,91,98,99].includes(dx)) continue
      const hash=b.readBigUInt64LE(16*n+8*id).toString(16).padStart(16,'0')
      if (hash==='0000000000000000') continue
      const rec={name,id,hash,w,h,dx}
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
    parsePack(folder,f.name)
  }
}
console.log({packs:byPack.size,entire,eligible:textures.length,ambiguous:[...refs.values()].filter(x=>x<0).length,taxi:textures[refs.get('7802156b851c984f')]})

const limit = Number(process.env.MAX_MODELS || 8)
if(!Number.isInteger(limit)||limit<1||limit>64) throw Error('Invalid model count')
const skip = /(?:^|_)w_|wpn|weap|gun|rifle|pistol|glock|grenade|bazooka|launcher|sniper|revolver|ammo|ammunition|missile|bomb|rocket|ar15|(?:^|_)uzi|suppressor|firearm|(?:^|_)smg|sawnoff|knife|dagger|machete|molotov|explosive|taser|ballistic|crossbow|lockon|flamethrower/i
const safe=s=>typeof s==='string'&&/^[A-Za-z0-9_\-.$ +()]+$/.test(s)&&s.length<160
function cleanName(name){return safe(name)?name:''}
function recordDirect(i,name,id){
  const t=textures[i]
  const uses=(t.uses??=[])
  if (uses.length<limit&&!uses.some(x=>x.name===name)) uses.push({name,id,slot:'',shader:'',order:-1})
}
function output() {
  let count=0,ids=0,lines='',byGroup={}
  let dst=fs.openSync(dest+'.tmp','w')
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
  fs.renameSync(dest+'.tmp',dest)
  console.log({count,ids,byGroup})
}

const named=process.argv.includes('--named')
for(const archive of ['levels','packs']){
   const entries=named?JSON.parse(fs.readFileSync(archive==='packs'&&process.env.PACKS_INDEX?process.env.PACKS_INDEX:path.join(index,archive+'.json'),'utf8')).entries:null
   const names = entries?new Map(entries.filter(e=>e.rtype==='dr'||e.rtype==='ft').map(e=>[e.off,e.name||''])):null
   let raw = fs.readFileSync(path.join(__dirname,archive==='levels'?'early.tsv':'early-packs.tsv'),'utf8')
   if(archive==='levels'&&process.env.EXTRA_PAGE)raw+=fs.readFileSync(process.env.EXTRA_PAGE,'utf8')
   if(archive==='levels'&&process.env.EXTRA_TAIL)raw+=fs.readFileSync(process.env.EXTRA_TAIL,'utf8')
   if(archive==='levels'&&process.env.EXTRA_TAIL2)raw+=fs.readFileSync(process.env.EXTRA_TAIL2,'utf8')
   const all=raw.trim().split('\n').sort((a,b)=>parseInt(a,16)-parseInt(b,16))
   for(const line of all){
     let [off,name,hashes]=line.split('\t')
     if(names){name=names.get(parseInt(off,16));if(name==null)continue}
     else if(!/^[a-z0-9]{1,20}_[a-z0-9_]{4,}$/i.test(name))continue
     name=cleanName(name)
     if(!name||skip.test(name)) continue
     for(const hash of hashes.split(',')){
       let i=refs.get(hash)
       if(i!=null&&i>=0)recordDirect(i,name,archive+'.rpf@'+off)
     }
   }
}
output()
