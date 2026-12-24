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
  let system = h[map+8]
  const graphics = h[map+9]
  if (!graphics || system<i || system>=streams.length ||
      h.readBigUInt64LE(map)!==0n || h.readUInt16LE(map+10)!==0 || h.readUInt32LE(map+12)!==0) return null
  // A zero-length last page still counts as a logical page on some
  // 64 KiB boundaries. Only collapse a system page if a validated model
  // descriptor proves the last stream alone cannot contain its address.
  if (system===2 && graphics===2 && i===1 && streams.length===3 &&
      e.rtype!=='txd' && h.length%65536===0 && streams[1][2]%65536===0) {
    const gpu = streams[1][2]+streams[2][2]
    if (model({h,gpu}).some(d=>d.address>=streams[2][2] && d.address+d.allocated<=gpu)) system=1
  }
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
function describe(fd,e,file,length,wanted,emit,previous) {
  checkEntry(e,file,length)
  stats.resources++
  const txd = e.rtype==='txd'
  let info = resource(fd,e)
  // An aligned stream can be split into a separate SixNG resource. Accept
  // the preceding orphan only when it is physically contiguous, its page
  // map declares exactly the combined layout and it points into this page.
  if (!info && !txd && previous?.kind==='rageobj' && !previous.rtype && previous.streams?.length===1) {
    const [pos,len,raw] = previous.streams[0]
    if (Math.ceil((pos+len)/16)*16===e.off && previous.off===pos &&
        previous.id===file+'@'+pos.toString(16) && raw%65536===0) {
      const combined = {...e, off:pos, id:previous.id, streams:[previous.streams[0],...e.streams],
        csize:e.csize+len, usize:e.usize+raw}
      checkEntry(combined,file,length)
      const data = resource(fd,combined)
      if (data && data.system===2 && data.h[ptr(data.h,8,SYS)+9]===combined.streams.length-2 &&
          model(data).some(d=>d.t<raw && d.tag>=raw)) {
        e = {...combined,id:e.id}
        info = data
      }
    }
  }
  if (!info) {
    requireValid(!txd,'Missing dictionary page map')
    stats.omitted++
    return
  }
  if (txd) stats.dictionaries++
  const rows = txd ? dictionary(info) : model(info)
  if (!rows.length) return
  const guard = crypto.createHash('sha256')
    .update(JSON.stringify([file,length,e.id,e.rtype,e.streams])).update(info.h).digest('hex')
  const streams = e.streams
  let index = info.system, start = 0, lastPage = -1
  rows.sort((a,b)=>a.address-b.address)
  for (let i=0; i<rows.length; i++) {
    const d = rows[i]
    requireValid(d.address+d.allocated<=(rows[i+1]?.address ?? info.gpu), 'Overlapping or truncated texture slot')
    if (check && !wanted.has(e.id+'/'+d.t)) continue
    while (d.address >= start+streams[index][2]) start += streams[index++][2]
    const [offset,size,raw] = streams[index]
    const local = d.address-start, palette = d.dim===0
    const bytes = palette ? d.w*4 : d.allocated
    // Split slots continue at byte zero of the immediately following
    // inflated stream. Keep its complete framing as one optional field.
    const continuation = local+bytes>raw ? streams[index+1] : undefined
    let status = 'ok'
    if (local+d.allocated>raw+(continuation?.[2] ?? 0)) status='split-stream'
    else if (d.key==='0000000000000000') status='missing-key'
    else if (unitBytes[d.dx]!==d.unit) status='unknown-format'
    else if (palette) {
      if (d.dx!==29 || d.mode!==0 || d.depth!==1 || d.height!==1 ||
          d.mips!==1 || d.units!==Math.ceil(d.w/64)*64) status='unknown-palette'
    } else if (d.mode!==5 || d.address%4096 || d.allocated%4096) status='unknown-tiling'
    // Only active pixels of a linear palette are editable. Keep alignment
    // bytes, adjacent model buffers and unused page tails outside the slot.
    const type = palette ? 'palette' : 'txd'
    const fields = [type,file.slice(0,-4),e.id,nameOf(e.name),d.key,d.t,offset,size,raw,local,
      bytes,d.w,d.height,d.depth,d.dim,d.mips,d.dx,d.mode,guard,status,d.name]
    const end = continuation && status==='ok' ? index+1 : index
    if (end!==index) fields.push(continuation.join(','))
    const row = fields.join('\t')
    if (check) {
      const id = e.id+'/'+d.t
      requireValid(status==='ok' && row===wanted.get(id),'Resource identity or metadata changed for '+id)
      // Validate the entire chain of aligned streams through the target.
      for (let j=Math.max(info.system,lastPage+1); j<=end; j++) page(fd,streams[j])
      lastPage = Math.max(lastPage,end)
      wanted.delete(id)
    } else {
      if (txd || end!==index) {
        for (let j=Math.max(index,lastPage+1); j<=end; j++) page(fd,streams[j])
        lastPage = Math.max(lastPage,end)
      }
      emit(row)
    }
    stats[type]++
    if (!txd && !palette) stats.modelTextures++
    stats.status[status]=(stats.status[status]||0)+1
  }
}
function requestedRows() {
  const wanted = new Map(), targets = new Set(), selected = new Set()
  if (check) {
    regular(tsv,16*MiB)
    for (const line of fs.readFileSync(tsv,'utf8').replace(/^\uFEFF/,'').split(/\r?\n/)) {
      if (!line) continue
      const cells = line.split('\t'), stem = cells[1], id = cells[2], at = cells[5]
      const key = id+'/'+at
      requireValid((cells.length===21 || cells.length===22 && /^\d{1,16},\d{1,9},\d{1,9}$/.test(cells[21])) &&
        archives.includes(stem) && id.startsWith(stem+'.rpf@') &&
        /^[a-f0-9]{1,13}$/.test(id.slice(stem.length+5)) && /^\d{1,9}$/.test(at) &&
        cells[19]==='ok' && !wanted.has(key),'Invalid, unsupported or repeated embedded texture')
      selected.add(stem)
      wanted.set(key,line)
      targets.add(id)
    }
    requireValid(wanted.size>0,'Empty selection')
  }
  return {wanted,targets,selected}
}
function scan(emit) {
  const {wanted,targets,selected} = requestedRows()
  for (const stem of archives) {
    if (check && !selected.has(stem)) continue
    const file = stem+'.rpf'
    const input = path.join(cache,'index',stem+'.json')
    regular(input,512*MiB)
    const tab = JSON.parse(fs.readFileSync(input,'utf8'))
    const archive = path.join(game,file)
    const length = regular(archive,Number.MAX_SAFE_INTEGER)
    requireValid(tab.container==='rpf9' && tab.archive===file && tab.size===length &&
      Array.isArray(tab.entries), 'Wrong SixNG index for '+file)
    const fd = fs.openSync(archive,'r')
    try {
      requireValid(read(fd,0,4).toString('latin1')==='9FPR','Unrecognized '+file)
      const seen = new Set()
      for (const [i,e] of tab.entries.entries()) {
        if (!['txd','dr','ft'].includes(e.rtype) || !Array.isArray(e.streams) || e.streams.length<2 ||
            (check && !targets.has(e.id))) continue
        requireValid(!seen.has(e.id),'Repeated resource in '+file)
        seen.add(e.id)
        try { describe(fd,e,file,length,wanted,emit,tab.entries[i-1]) }
        catch (err) { throw Error(e.id+': '+err.message) }
      }
    } finally { fs.closeSync(fd) }
  }
  requireValid(!wanted.size, 'Missing or unsupported embedded texture')
}
function main() {
  requireValid(game && cache && tsv && /\.tsv(?:[0-9a-f]{32})?$/i.test(tsv) &&
    process.argv.length===(check ? 6 : 5),'Expected GAME SIXNG_WORK [--check] TSV')
  if (check) scan()
  else {
    const tmp = tsv+'.'+process.pid+'.tmp'
    const out = fs.openSync(tmp,'wx')
    let lines=''
    try {
      try {
        scan(line=>{
          lines += line+'\n'
          if (lines.length>1024*1024) { fs.writeFileSync(out,lines); lines='' }
        })
        requireValid(stats.dictionaries>0 && stats.palette>0,'Incomplete embedded index')
        fs.writeFileSync(out,lines)
      } finally { fs.closeSync(out) }
      fs.renameSync(tmp,tsv)
    } catch (err) { fs.unlinkSync(tmp); throw err }
  }
  console.log(JSON.stringify(stats))
}
try { main() } catch (err) { console.error(err.message); process.exitCode=1 }

