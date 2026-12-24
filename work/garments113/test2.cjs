const fs=require('fs'),path=require('path'),cp=require('child_process'),assert=require('assert/strict')
const dir=__dirname,script=path.resolve(process.argv[2]||'Threadline/tools/catalog/shirts.cjs')
const load=name=>fs.readFileSync(path.resolve(dir,name),'utf8').trim().split(/\r?\n/).map(line=>line.split('\t'))
const id=r=>r[2]+':'+r[4]
const rows=load(process.argv[3]||'garments.tsv')
const prior=load('../Embedded/shirts.tsv')
const map=new Map(rows.map(r=>[id(r),r]))
assert.equal(map.size,rows.length)
assert.equal(new Set(rows.map(r=>r[6]+':'+r[9])).size,rows.length)
for(const row of prior){
  const now=map.get(id(row))
  assert(now)
  for(const key of row.keys())if(key!==3)assert.equal(now[key],row[key])
}
const shared=load((process.argv[3]||'garments.tsv')+'.shared')
let n=0
for(const [res,owner,children] of shared){
  assert(map.has(res+':'+owner))
  for(const c of children.split(',')){assert(!map.has(res+':'+c));n++}
}
console.log('rows',rows.length,'prior verified',prior.length,'parents',shared.length,'children',n)
const out=path.join(dir,'selected.tsv')
function validate(row,expected=true){
  assert(row)
  fs.writeFileSync(out,row.join('\t')+'\n')
  const r=cp.spawnSync(process.execPath,[script,'.','TOOL-Wardrobe/work','--check',out],{encoding:'utf8',windowsHide:true})
  assert.equal(r.status===0,expected,r.stderr)
}
for(const item of ['b8299a82','3588636a','6e1c4d17','1e8b042d','a7e55eec','2c9ce420','4958941b']){
  const records=rows.filter(r=>r[4]===item)
  console.log(item,records.map(r=>r[2]))
  records.forEach(r=>validate(r))
}
for(const row of rows.filter(a=>+a[5]<0))validate(row)
const old=prior.find(r=>r[3]!==map.get(id(r))[3])
validate(old)
validate(map.get(id(old)))
for(const field of [3,6,7,8,9,18,20]){
  let target=rows.find(r=>r[4]==='3588636a').slice()
  target[field]+='0'
  validate(target,false)
}
console.log('Confirmed caps, crossover records, legacy and tamper checks')
