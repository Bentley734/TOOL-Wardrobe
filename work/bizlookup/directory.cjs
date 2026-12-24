const fs=require('fs')
const lines=p=>fs.readFileSync(p,'utf8').trim().split(/\r?\n/)
const ids=p=>lines(p).map(l=>l.split(' ').slice(0,2).join('-'))
const keys=new Set(ids('../Threadline/resources/prints.txt'))
const local=new Set([...ids('Two-Marks/mix.txt'),...ids('Editor/Outfits.txt')])
const table=lines('work/bizlookup/roles.tsv').map(l=>l.split('\t')).filter(a=>keys.has(a[1])&&local.has(a[1]))
const n=table.length
for(let l of lines('work/bizlabels/verified.tsv')){
 const [k,b,detail]=l.split('\t')
 if(!local.has(k)) {console.log('Missing',k);continue}
 if(table.some(r=>r[1]==k&&(r[0]==b||b==='Restaurant uniforms')))continue
 
 const role=k==='3-144'?'Shop cap · side':k==='1-272'?'Shop cap · front':detail
 table.push([b,k,role,'',detail+' '+(b==='Taco Bomb'?'tacobomb taco bell':'')+' '+(role.includes('cap')?'hat':'')])
}
console.log('links',n,'prints',new Set(table.slice(0,n).map(a=>a[1])).size,'groups',new Set(table.slice(0,n).map(a=>a[0])).size,'all rows',table.length,'employers',new Set(table.map(a=>a[0])).size)
const out=table.map(a=>a.join('\t')).join('\n')+'\n'
for(const path of ['Editor/','../Threadline/Editor/'])fs.writeFileSync(path+'Businesses.tsv',path==='Editor/'?out:table.filter(a=>keys.has(a[1])).map(a=>a.join('\t')).join('\n')+'\n')
