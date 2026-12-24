const fs=require('node:fs'), input=require('./work/lookup/missing-placements.json'), root='work/business-investigation/', cp=require('node:child_process')
const list=require('./work/lookup/placement.json')
const varitems=fs.readdirSync('work/lookup/variations').filter(s=>s.endsWith('.json')).flatMap(s=>require('./work/lookup/variations/'+s).items), links=new Map
for(const row of varitems)for (const d of row.decorations){if(!links.has(d))links.set(d,[]);links.get(d).push(row)}
const prev=Object.keys(input).filter(k=>input[k].layers.some(l=>links.has(l.decoration)))
const byId=Object.fromEntries(prev.map(k=>[k,input[k].layers.flatMap(l=>links.get(l.decoration)||[])]))
fs.writeFileSync(root+'miss-npc.json',JSON.stringify(byId))
console.log('Missing hats',Object.keys(input).filter(k=>input[k].layers.some(l=>l.slot==='Hats')).length,'of all',Object.keys(input).length,' npc',prev.length,'hats',prev.filter(k=>input[k].layers.some(l=>l.slot==='Hats')).length)
const rows=Object.keys(input).sort((a,b)=>Number(input[b].layers.some(l=>l.slot==='Hats'))-Number(input[a].layers.some(l=>l.slot==='Hats')))
fs.mkdirSync(root+'thumbs',{recursive:true})
for(let i=0;i<4;i++){
let pack='Editor/baseline/decorations_'+i+'_3.ttpf', out=root+'miss'+i+'.tsv', dir=root+'miss'+i
const run=(cmd,...args)=>cp.execFileSync('Editor/wardrobe.exe',[cmd,pack,...args],{windowsHide:true,cwd:process.cwd()})
if(!fs.existsSync(out))run('world-list',out)
const ids=fs.readFileSync(out,'utf8').trim().split(/\r?\n/).map(x=>x.split('\t')[0]).filter(id=>input[i+'-'+id])
console.log(i,ids.length,rows.filter(k=>k.startsWith(i+'-')).length)
if(ids.length)run('world-thumbs',dir,ids.join(','))
for(const id of ids)fs.copyFileSync(dir+'/'+id+'.png',root+'thumbs/'+i+'-'+id+'.png')
}
fs.writeFileSync(root+'all-aux.txt',rows.join('\n'))

