const fs=require('fs'),z=require('zlib'),assert=require('assert/strict')
const {compress}=require('../../../Threadline/tools/catalog/exact.cjs')
const a=fs.readFileSync(__dirname+'/garments.tsv','utf8').trim().split('\n').map(r=>r.split('\t'))
const fd=fs.openSync('packs.rpf','r')
function test(row,color){
  const pos=+row[6],size=+row[7],u=+row[8],k=+row[9]
  const packed=Buffer.alloc(size)
  assert.equal(fs.readSync(fd,packed,0,size,pos),size)
  let original=z.inflateSync(packed)
  assert.equal(original.length,u)
  assert.equal(original.readUInt32LE(k),parseInt(row[20],16))
  const wanted=Buffer.from(original)
  wanted.writeUInt32LE(parseInt(color,16),k)
  let newPage
  try{ newPage=compress(wanted,[pos,size,u],u<=65536?packed:undefined)}
  catch(e){console.log('declined:',row[4],row[2],e.message);return false}
  assert.equal(newPage.length,size)
  const proof=z.inflateSync(newPage,{info:true})
  assert.equal(proof.engine.bytesWritten,size)
  assert.deepEqual(proof.buffer,wanted)
  proof.buffer.writeUInt32LE(original.readUInt32LE(k),k)
  assert.deepEqual(proof.buffer,original)
  console.log('verified',row[4],row[2],row[20],color)
  return true
}
for(const id of ['3588636a','b8299a82','6e1c4d17','1e8b042d','2c9ce420','ebc6c619']){
  for(const r of a.filter(r=>r[4]===id))test(r,'34579dd0')
}
fs.closeSync(fd)
