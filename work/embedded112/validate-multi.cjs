'use strict'
const fs=require('fs'),p=require('path'),assert=require('node:assert/strict')
const read=n=>fs.readFileSync(p.join(__dirname,n),'utf8').split(/\n/).filter(Boolean)
const old=read('verified.tsv'), rows=read('multi.tsv'), both=read('both.tsv')
assert.equal(old.length,rows.length)
assert.equal(rows.length,139831)
const pages=new Map()
function range(stem,pos,n,raw,start,bytes) {
 assert(bytes>0 && start>=0 && start+bytes<=raw)
 const key=stem+':'+pos
 if(!pages.has(key))pages.set(key,{n,raw,ranges:[]})
 const observed=pages.get(key)
 assert.equal(n,observed.n);assert.equal(raw,observed.raw)
 observed.ranges.push([start,start+bytes])
}
let split=0
rows.forEach((line,i)=>{
 const a=line.split('\t')
 assert.equal(a[19],'ok')
 const pos=Number(a[6]),n=Number(a[7]),raw=Number(a[8]),start=Number(a[9]),bytes=Number(a[10])
 if(a.length===22){
   assert(old[i].includes('\tsplit-stream\t'))
   assert.equal(line,both[split++])
   const [pos2,n2,raw2]=a[21].split(',').map(Number)
   assert.equal(Math.ceil((pos+n)/16)*16,pos2)
   range(a[1],pos,n,raw,start,raw-start)
   range(a[1],pos2,n2,raw2,0,bytes-(raw-start))
 }else{
   assert.equal(a.length,21);assert.equal(line,old[i])
   range(a[1],pos,n,raw,start,bytes)
 }
})
for(const {ranges} of pages.values()) {
 ranges.sort((a,b)=>a[0]-b[0])
 for(let i=1;i<ranges.length;i++)assert(ranges[i-1][1]<=ranges[i][0])
}
assert.equal(split,2)
console.log({rows:rows.length,unchanged:rows.length-split,split,pages:pages.size})
