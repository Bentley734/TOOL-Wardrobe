const fs=require('fs'),m=require('./scan.cjs')
const ids=new Map(m.shop.stores.concat(m.shop.shop_types).map((e,i)=>[e.hash,i]))
function hash(s){
 let h=0
 for(let i=0;i<s.length;i++){h=(h+s.charCodeAt(i))|0;h=(h+(h<<10))|0;h^=h>>>6}
 h=(h+(h<<3))|0;h^=h>>>11;return (h+(h<<15))>>>0
}
const names=new Set()
const add=(s)=>{if(s&&s.length>=2){names.add(s);names.add(s.replace(/[\W_]/g,''));}}
if(require.main===module){
for(const file of fs.readdirSync(__dirname).filter(n=>n.endsWith('-candidate.txt'))){
 for(const s of fs.readFileSync(file,'utf8').split(/\r?\n/)){
  add(s)
  if(/^location_|clerk|_clt/.test(s))add(s.replace(/^location_/,'').replace(/_name$|_clerk.*$|_gf.*$/,''))
 }
}
for(const line of fs.readFileSync('../../Editor/Businesses.tsv','utf8').split(/\r?\n/)){
 const rep=line.toLowerCase().split('\t')[0];add(rep.replace(/['’]/g,'').replace(/\W/g,'_'))
}
for(const e of m.get('levels').entries){
 if(!e.name)continue
 const s=e.name.toLowerCase()
 if(ids.has(hash(s)))console.log('exact',ids.get(hash(s)),s)
 if(/clt_|_tat_|_cnv_|_gun_|_gas_|_gym_|_bbr_|souvenir|tattoo|clothing|barber|shopfront|clothes|convenience|gunshop/.test(s)){
  add(s)
  let v=s.split('_')
  for(let i=2;i<=v.length;++i)add(v.slice(0,i).join('_'))
 }
}
console.log('Checking',names.size)
let n=0
for(const s of names){
 for(const pre of ['','shop_','clothing_','shop_clothing_','store_','store_clothing_','clothing_store_','location_','clothes_','shop_clothes_','clothes_shop_','shop_cloth_','barber_','clothing_shop_','clothing_store_male_','clothing_store_female_','clothing_shop_male_','clothing_shop_female_','male_','female_','shop_male_','shop_female_','player_','store_male_','store_female_','hat_']){
  for(const post of ['','_m','_f','_male','_female','_jason','_lucia','_j','_l','_01','_02','_a','_b','_m_01','_f_01','_01_m','_01_f']){
   let text=pre+s+post
   const h=hash(text)
   if(ids.has(h))console.log('matched',ids.get(h),h.toString(16),text)
   ++n
  }
 }
}
console.log('Checked',n)
}
module.exports={hash}
