const fs=require('fs')
const lines=s=>fs.readFileSync(s,'utf8').trim().split(/\r?\n/), out=(s,rows)=>fs.writeFileSync('Two-Marks/'+s,rows.join('\n')+'\n')
const rv=name=>lines('work/review/'+name)
const omit=new Set([0,1,2,3,4,6,7,8,10,13].map(i=>rv('possible')[i]))
const keys=[...new Set([...lines('Collection/records.txt'),...rv('extra-mask.txt'),...rv('extra-color.txt')])].filter(k=>!omit.has(k)).sort((a,b)=>a.localeCompare(b,'en',{numeric:true}))
if(!keys.every(k=>/^decorations_[0-3]_3 \d+$/.test(k))) throw Error('invalid slot')
out('records.txt',keys)
out('inputs.txt',['6 Two-Marks/Assets/Lateralus.png white','7 Two-Marks/Assets/2006.webp white','16 Two-Marks/Assets/Lateralus.png black','17 Two-Marks/Assets/2006.webp black',...lines('work/inputs.txt').filter(s=>parseInt(s)>100),'201 Two-Marks/Assets/Blue.png 0 0 385 463 color 15 38'])
console.log('selected', keys.length)
if(!fs.existsSync('Two-Marks/sizes.txt'))process.exit(0)
const old=new Map(lines('Collection/mix.txt').map(line=>{const [n,k,,,,,,,,art]=line.split(' ').map(Number);return [n+'-'+k,art]}))
const blue=new Set(['3-1618','1-1447','2-157','2-730','2-1595','1-620','3-1099','2-1391','1-1491','0-532','1-1433','0-909'])
const align={'2-1602':[207,240,590,409],'3-27':[220,237,555,397],'3-1287':[219,230,558,384],'0-864':[491,777,814,930],'0-738':[491,777,814,930],'3-1456':[224,139,766,598],'1-97':[75,732,943,1013],'3-1662':[24,640,437,1019],'3-165':[178,15,867,658],'0-1543':[124,205,971,687]}
let seed=0xab6144c3
const random=()=>(seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296
const logs=[0,1,2,3].map(n=>new Map(lines('work/decorations_'+n+'_3.log').map(line=>{let fields=line.split(' ').map(Number);return [fields[1],fields]})))
const counts={}, inks=new Map(), plan=lines('Two-Marks/sizes.txt').map((line,i)=>{
 let [n,k,dx,W,H,x,y,r,b,signature]=line.split(' ').map(Number), key=n+'-'+k
 if(keys[i]!=='decorations_'+n+'_3 '+k)throw Error('re-measure')
 const cap=key==='2-88'||key==='3-854'
 if(cap){x=y=0;r=W;b=H}
 if(align[key]) [x,y,r,b]=align[key].map((u,j)=>Math.round(u*(j%2?H:W)/1024))
 let id=old.get(key)
 if(blue.has(key)) {if(dx!=99||id>=100) throw Error(key); id=201}
 if(!id||id<100) {
  const [,,,,,all,af,,,,wt,bk]=logs[n].get(k)
  // Keep pure black for bold dark-ink prints, and prefer white on mask-based clothing.
  const black=dx===99 && bk>(all-af)*.5 && wt<(all-af)*.18
  const rounded=random() < ((r-x)/(b-y)>3.2?.68:.36)
  const sig=[W,H,signature,x,y,r,b,black].join('.')
  id=cap?7:inks.get(sig)??((rounded?7:6)+(black?10:0))
  inks.set(sig,id)
 }
 counts[id]=(counts[id]??0)+1
 return [n,k,dx,W,H,x,y,r,b,id].join(' ')
})
if(keys.length!==plan.length||counts[201]!==blue.size||Object.keys(counts).length!==49)throw Error('check coverage')
console.log(counts)
out('mix.txt',plan)
const src=JSON.parse(fs.readFileSync('Collection/sources.json','utf8'))
for(let i=1;i<=9;i++)delete src[i]
for(const id of [6,7,16,17])src[id]={title:(id%10===6?'Lateralus':'10,000 Days')+' · '+(id<10?'White':'Black'),...(id%10===6?{url:'https://cdn.freebiesupply.com/logos/large/2x/tool-logo-svg-vector.svg'}:{file:'2006.webp'})}
src[201]={title:'Blue face · Boxed TOOL',file:'Blue.png'}
out('sources.json',[JSON.stringify(src,null,2)])

