// Indices in the post-review grids. Exclude standalone uniform identifiers,
// flags, numbers, insignia, narrow seams and ambiguous multi-part layouts.
const fs=require('fs')
const grid=n=>fs.readFileSync('work/review/'+n,'utf8').trim().split(/\r?\n/)
const accept=new Set()
function rows(name,omit) {grid('check-'+name).forEach((key,i)=>{if(!omit.includes(i))accept.add(key)})}
function add(name,nums) {let all=grid(name);for(let n of nums)accept.add(all[n])}
rows('mask',[51,89,167,187,244,255,266,284,351,406,407,471,493,527,531,545,557,558,584,608,613,642,645,662,690,732,749,775,783,809,815,816,821,841,849,850,853,854,859,860,861])
rows('color',[57,59,110,118,119,159,173,214,245,269,274,309+14,333,344,365,393+18,551,562,571])
add('ex-mask',[37,44,46,48,89,150,182,268,306,317,367,420,527,562])
add('ex-color',[20])
add('other0',[0,1,2,3])
add('other2',[14])
for(const key of ['decorations_2_3 88','decorations_3_3 854','decorations_3_3 1080'])accept.add(key)
const keys=[...accept].sort((a,b)=>a.localeCompare(b, 'en',{numeric:true}))
if(!keys.every(k=>/^decorations_[0-3]_3 \d+$/.test(k))) throw Error('bad ID')
console.log(keys.length)
fs.writeFileSync('Collection/records.txt',keys.join('\n')+'\n')
