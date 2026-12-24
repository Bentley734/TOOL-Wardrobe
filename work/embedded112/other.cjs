'use strict'
// node embedded.cjs GAME SIXNG_WORK OUTPUT.tsv
// node embedded.cjs GAME SIXNG_WORK --check SELECTED.tsv
//
// Local metadata only. Never read a filename or use a byte range supplied by
// a TSV to access the game. To validate a subset, regenerate each row from
// its resource, including the zlib framing and identity of the system pages.
// The digest detects local drift. It isn't a signature from a publisher.
const fs = require('node:fs')
const path = require('node:path')
const zlib = require('node:zlib')
const crypto = require('node:crypto')
const [game, cache, action, subset] = process.argv.slice(2)
const check = action === '--check'
const tsv = check ? subset : action
const archives = ['textures','data','levels','packs','common']
const MiB = 1024 * 1024
const SYS = 0x50000000, GPU = 0x60000000
const unitBytes = {
  10:8, 24:4, 28:4, 29:4, 34:4, 41:4, 49:2, 54:2, 56:2, 61:1, 65:1,
  71:8, 72:8, 74:16, 77:16, 78:16, 80:8, 83:16, 87:4, 91:4, 95:16, 98:16, 99:16
}
const stats = {resources:0, dictionaries:0, txd:0, modelTextures:0, palette:0, omitted:0, status:{}}
function requireValid(value, message) {
  if (!value) throw Error(message)
}
function bounded(n, min, max) {
  return Number.isSafeInteger(n) && n >= min && n <= max
}
function regular(file, maxSize) {
  const stat = fs.lstatSync(file)
  requireValid(stat.isFile() && bounded(stat.size,1,maxSize), 'Invalid local file '+path.basename(file))
  return stat.size
}
function read(fd, offset, size) {
  const bytes = Buffer.allocUnsafe(size)
  requireValid(fs.readSync(fd,bytes,0,size,offset) === size, 'Truncated resource')
  return bytes
}
function page(fd, [offset,size,raw]) {
  const {buffer,engine} = zlib.inflateSync(read(fd,offset,size),{info:true,maxOutputLength:raw})
  requireValid(buffer.length === raw && engine.bytesWritten === size, 'Stale zlib page index')
  return buffer
}
function nameOf(s) {
  return typeof s === 'string' && /^[A-Za-z0-9_.$() +\-]{1,160}$/.test(s) && !/^[ +\-]/.test(s) ? s : ''
}
function checkEntry(e, file, length) {
  requireValid(e.kind === 'rageobj' && bounded(e.off,16,length-1) && e.off % 16 === 0 &&
    e.id === file+'@'+e.off.toString(16) && bounded(e.streams.length,2,64), 'Invalid resource identity')
  let pos = e.off, compressed = 0, inflated = 0
  for (const s of e.streams) {
    requireValid(Array.isArray(s) && s.length===3 && s[0]===pos &&
      bounded(s[1],6,64*MiB) && bounded(s[2],1,64*MiB) &&
      pos+s[1]<=length, 'Invalid page layout in '+e.id)
    compressed += s[1]
    inflated += s[2]
    pos = Math.ceil((pos+s[1])/16)*16
  }
  requireValid(compressed===e.csize && inflated===e.usize && inflated<=128*MiB, 'Incorrect resource sizes in '+e.id)
}
function ptr(h, at, base) {
  if (h.readUInt32LE(at+4) !== 0) return -1
  return h.readUInt32LE(at)-base
}
function resource(fd, e) {
  // Page-map bytes 8 and 9 count system and GPU pages. A large GPU
  // page can span several zlib streams. Never guess the system boundary
  // from stream sizes, especially for partial pages in model dictionaries.
  const streams = e.streams
  let i = 1, h = page(fd,streams[0])
  if (h.length<64) return null
  const map = ptr(h,8,SYS)
  if (map < 16 || map+16 > 16*MiB) return null
  function ensure() {
    if (i >= streams.length-1 || h.length+streams[i][2] > 16*MiB) return false
    h = Buffer.concat([h,page(fd,streams[i++])])
    return true
  }
  while (map+16>h.length) if (!ensure()) return null
  const system = h[map+8], graphics = h[map+9]
  if (!graphics || system<i || system>=streams.length ||
      h.readBigUInt64LE(map)!==0n || h.readUInt16LE(map+10)!==0 || h.readUInt32LE(map+12)!==0) return null
  while (i < system) if (!ensure()) return null
  return {h,system,gpu:streams.slice(system).reduce((sum,s)=>sum+s[2],0)}
}
function descriptor(h,t,gpu) {
  if (t<0 || t%16 || t+112>h.length || h.readUInt16LE(t+14)!==8 ||
      (h.readUInt16LE(t+16)!==0x980 && h.readUInt16LE(t+16)!==0x982) ||
      h.readBigUInt64LE(t)!==0n || h.readBigUInt64LE(t+32)!==0n ||
      ptr(h,t+40,SYS)!==t+80) return null
  const address = ptr(h,t+24,GPU), tag = ptr(h,t+48,SYS)
  if (address<0 || address>=gpu || address%256 || tag<0 || tag>=h.length) return null
  const units = h.readUInt32LE(t+8), unit = h.readUInt16LE(t+12)
  const w = h.readUInt16LE(t+56), height = h.readUInt16LE(t+58), depth = h.readUInt16LE(t+60)
  const dim = h[t+62], dx = h[t+63], mode = h[t+64], mips = h[t+66]
  if (!w || !height || !depth || !mips || mips>16 || dim>3 || !units || !unit) return null
  return {t,tag,address,unit,units,allocated:units*unit,w,height,depth,dim,dx,mode,mips}
}
function hashName(str) {
  let hash = 0
  for (const c of str.toLowerCase()) {
    hash += c.charCodeAt(0)
    hash += hash<<10
    hash ^= hash>>>6
  }
  hash += hash<<3
  hash ^= hash>>>11
  hash += hash<<15
  return hash>>>0
}
function dictionary({h,gpu}) {
  const records = []
  const count = h.readUInt16LE(40), keys = ptr(h,32,SYS), ptrs = ptr(h,48,SYS)
  requireValid(count>0 && count===h.readUInt16LE(42) && count===h.readUInt16LE(56) &&
    count===h.readUInt16LE(58) && keys>=64 && keys+4*count<=h.length &&
    ptrs>=64 && ptrs+8*count<=h.length, 'Invalid dictionary')
  for (let i=0; i<count; i++) {
    const d = descriptor(h,ptr(h,ptrs+8*i,SYS),gpu)
    requireValid(d && d.dim!==0,'Invalid dictionary descriptor')
    const key = h.readUInt32LE(keys+4*i)
    const offset = d.tag+(h[d.tag]===0 ? 8 : 0), end = h.indexOf(0,offset)
    requireValid(end>offset && end-offset<=512,'Missing texture name')
    const name = h.toString('latin1',offset,end)
    requireValid(hashName(name)===key,'Dictionary name/hash disagreement')
    d.key = key.toString(16).padStart(16,'0')
    d.name = nameOf(name)
    records.push(d)
  }
  return records
}
function model({h,gpu}) {
  const records = []
  for (let t=0; t+112<=h.length; t+=16) {
    if (h[t+14]!==8 || h[t+17]!==9) continue
    const d = descriptor(h,t,gpu)
    if (!d) continue
    if (d.tag+16>h.length || d.tag%8 || ptr(h,d.tag,SYS)<0 || ptr(h,d.tag,SYS)>=h.length) continue
    d.key = h.readBigUInt64LE(d.tag+8).toString(16).padStart(16,'0')
    d.name = ''
    records.push(d)
  }
  return records
}
for(const stem of ['levels','packs','data','textures','common']) {
 const entries=require('../objectindex/cache/index/'+stem+'.json').entries
 const fd=fs.openSync(stem+'.rpf','r')
 let n=0,v=0,c=0,ok=0,p=0,d=0,unknown=0
 for(const e of entries.filter(e=>e.kind==='rageobj'&&!['ft','txd','dr'].includes(e.rtype)&&e.streams.length>1)){
   try{
   n++
   const obj=resource(fd,e)
   if(!obj)continue
   v++
   const rows=model(obj)
   if(rows.length>0){
      if(c++<3)console.log(stem,e.id,JSON.stringify(rows[0]))
      ok+=rows.length;p+=rows.filter(r=>r.dim===0).length
   }
   if(obj.h.readUInt16LE(40)===obj.h.readUInt16LE(56)&&obj.h.readUInt16LE(40)>0){
     try{const tx=dictionary(obj);if(tx.length)d+=tx.length}catch{}
   }
   }catch(err){unknown++}
 }
 fs.closeSync(fd)
 console.log({stem,n,v,c,ok,p,d,unknown})
}
