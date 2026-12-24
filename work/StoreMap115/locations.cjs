const fs=require("fs"),m=require("./scan.cjs")
for(let name of process.argv.slice(2)){
 const d=m.get(name)
 const fd=fs.openSync(d.path,"r")
 const candidates=new Set()
 const entries=d.entries.filter(e=>e.kind!=='rageobj'&&(name!=='levels'||e.kind!=='resource'))
 for(const e of entries){
  let b
  try{b=m.extract(e,fd)}catch{continue}
  const txt=b.toString("latin1")
  if(!/location_|shop|clerk|clothing|clt_|xmas|barber|tattoo|suburban|ponsonby|clothes|thrift|barber|souvenir|gun_store|tactical_outlet|big_chug/i.test(txt))continue
  const strs=txt.match(/[a-zA-Z][A-Za-z_0-9]{4,78}/g)||[]
  const rel=strs.filter(str=>/location_|shop|clerk|clothing|clt_|barber|tattoo|suburban|ponsonby|clothes|thrift|barber|souvenir|gun_store|tactical_outlet|big_chug/i.test(str))
  if(rel.length>=5){
   console.log(e.id,e.kind,b.length,rel.length,rel.slice(0,2))
   for(const s of strs)candidates.add(s.toLowerCase())
   if(rel.filter(s=>/location_/i.test(s)).length>10)fs.writeFileSync(name+'-'+e.off.toString(16)+'.raw',b)
  }
 }
 fs.writeFileSync(name+'-candidate.txt',[...candidates].join('\n'))
 fs.closeSync(fd)
}

