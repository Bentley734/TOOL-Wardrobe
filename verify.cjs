// Independent read-only check of installed packs with Node's zlib.
const fs = require("node:fs");
const assert = require("node:assert/strict");
const path = require("node:path");
const {inflateSync} = require("node:zlib");
function read(handle, pos, count) {
  const buf = Buffer.alloc(count);
  assert.equal(fs.readSync(handle,buf,0,count,pos),count);
  return buf;
}
for (const [id,targets] of [[2,[88]],[3,[854,1080]]]) {
  const name = "decorations_"+id+"_3.ttpf";
  const orig = fs.openSync(path.join(__dirname,"original",name),"r");
  const live = fs.openSync(path.join(__dirname,"../data/ttdb/peds",name),"r");
  try {
    const size = fs.fstatSync(orig).size;
    assert.equal(fs.fstatSync(live).size,size);
    const h = read(orig,0,131072);
    const n = h.readUInt32LE(4);
    const dir = Array.from({length:n},(_,k)=>{
      const v=h.readBigUInt64LE(16+k*8);
      return {p:Number(v&0x3ffffffn)*256,c:Number(v>>26n&15n),a:Number(v>>30n&0x3fffffn)*4096,z:Number(v>>52n)};
    });
    const tex = targets.map(i=>({i,a:(h.readUInt32LE(dir[0].p+16+i*16+8)&0x1fffff)*4096}));
    const found = new Map(tex.map(({i})=>[i,0]));
    let cursor = 0;
    function sameThrough(end){
      while(cursor<end){
        const count = Math.min(end-cursor,4*1024*1024);
        assert(read(live,cursor,count).equals(read(orig,cursor,count)),"Unrelated bytes changed at "+cursor);
        cursor+=count;
      }
    }
    for(let j=0;j<n-1;j++){
      const a=dir[j], b=dir[j+1];
      const target=tex.find(t=>a.a>=t.a && b.a<=t.a+1441792);
      if(!target)continue;
      sameThrough(a.p);
      const len=b.p-a.p-a.z;
      assert.equal(a.c,8);
      const data=read(live,a.p,len);
      const unpacked=inflateSync(data,{info:true,maxOutputLength:b.a-a.a});
      assert.equal(unpacked.engine.bytesWritten,len);
      assert.equal(unpacked.buffer.length,b.a-a.a);
      assert(!unpacked.buffer.equals(inflateSync(read(orig,a.p,len))));
      found.set(target.i,found.get(target.i)+1);
      cursor+=len;
    }
    sameThrough(size);
    for(const [k,v] of found) assert.equal(v,4,"expected 4 changed chunks on "+k);
    console.log(name,"verified all other bytes unchanged. New texture records and verified chunk counts",Object.fromEntries(found));
  } finally {fs.closeSync(live);fs.closeSync(orig);}
}
