'use strict'
const fs=require('node:fs')
const ad=fs.readFileSync('../WorldModels/ads.tsv','utf8').trim().split('\n').map(l=>l.split('\t'))
const expected=new Map(ad.map(a=>[a[2]+'|'+a[4],a]))
let hits=0,shaderHits=0,slotHits=0,orderHits=0,ids=new Set,exact=new Set,wrong=[],slots={},colors=0,count=0,main=0
for(let l of fs.readFileSync(process.argv[2],'utf8').trim().split('\n')){
  let row=l.split('\t')
  if(row.length!==8||!(/^(levels|packs)\.rpf@[a-f0-9]{1,14}$/.test(row[4]))||!(/^\w{16}$/.test(row[2]))||!(/^\w{8}$/.test(row[6])))throw Error('Invalid TSV row')
  ids.add(row[2]);count++;slots[row[5]]=(slots[row[5]]||0)+1
  if(/^(?:diffusetex[123]?|emissiveanimatedtexture|emissivetex|dirtdiffusetex|albedotex|decaltex|plate|basetex|diffusesampler|colortex)$/i.test(row[5])){colors++;exact.add(row[2])}
  const target=expected.get(row[2]+'|'+row[4])
  if(!target)continue
  ++hits
  if(target[6]===row[6])shaderHits++
  if(target[5]===row[5])slotHits++
  if(target[7]===row[7])orderHits++
  else if(wrong.length<5)wrong.push([target.slice(5,8),row.slice(5,8),row[4]])
}
console.log({expected:expected.size,ids:ids.size,rows:count,hits,shaderHits,slotHits,orderHits,colors,models:exact.size})
console.log('samples wrong',JSON.stringify(wrong))
console.log('slots',Object.entries(slots).sort((a,b)=>b[1]-a[1]).slice(0,22))
