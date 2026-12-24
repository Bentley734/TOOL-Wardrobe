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
fs.writeFileSync(dest,[...refs].filter(([h,i])=>i>=0).map(([h,i])=>h).join('\n'))
