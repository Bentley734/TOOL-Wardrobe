const fs=require('fs'),p=require('path')
const data=name=>JSON.parse(fs.readFileSync('work/shop/'+name+'.json','utf8'))
const regions={...data('uv1'),...data('uv2'),70:[762,525,1487,770]}
const labels={}; const rows=[]
for(let f of fs.readdirSync('TOOL-Logos/PNG').filter(f=>f.endsWith('.png'))){
let i=+f.slice(0,2)
labels[i]={title:f.slice(3,-4).replaceAll('-',' ')}
rows.push(i+' TOOL-Logos/PNG/'+f)
}
const modes={
1:'ink 30 65',2:'flat 0 1',3:'ink 14 35',4:'color 16 38',5:'color 14 28',6:'art 14 40',7:'color 14 36',8:'flat 0 1',
9:'art 11 29',10:'art 14 27',12:'ink 18 45',13:'color 15 29',14:'both 8 18',15:'ink 18 49',16:'color 29 54',
17:'ink 18 48',18:'ink 16 60',19:'ink 14 42',22:'art 14 36',23:'light 40 80',25:'ink 12 30',
26:'art 34 59',27:'light 32 77',29:'color 30 68',30:'color 22 39',33:'art 14 39',35:'light 45 85',
37:'both 21 34',38:'art 32 55',39:'light 28 51',42:'light 44 71',43:'art 16 33',46:'ink 15 52',47:'light 44 95',49:'ink 9 22',
52:'art 12 25',53:'art 15 30',54:'color 22 40',56:'art 12 29',57:'ink 17 42',58:'ink 21 60',59:'color 32 53',60:'ink 16 41',
61:'ink 15 43',62:'ink 18 43',63:'ink 18 54',65:'art 16 49',66:'ink 14 33',67:'art 26 54',68:'art 17 60',70:'ink 19 51'
}
regions[2]=[428,265,794,716]
regions[4]=[473,266,1038,609]
regions[8]=[431,285,790,404]
for(let {n,title,url} of [...data('catalog'),...data('extra')]){
if(!regions[n]||!modes[n]||[14,23,27,35,37,39,42].includes(n))continue
let file=p.basename(new URL(url).pathname)
labels[n+100]={title,url,file}
rows.push([n+100,'work/shop/'+file,...regions[n],modes[n]].join(' '))
}
fs.writeFileSync('work/inputs.txt',rows.join('\n'))
fs.writeFileSync('Collection/sources.json',JSON.stringify(labels,null,2))
console.log(rows.length+' materials')


