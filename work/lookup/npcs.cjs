// Build a local, compact index of SixNG's character wardrobe exports.
const fs=require('node:fs')
const cp=require('node:child_process')
const path=require('node:path')
const {promisify}=require('node:util')
const exec=promisify(cp.execFile)
process.chdir(__dirname)
const packs=require('./cache/index/packs.json')
const input=path.resolve('../Models/input')
if(path.resolve(packs.path)!==path.join(input,'packs.rpf'))throw Error('Use the isolated input only')
const ids=packs.entries.filter(x=>x.kind==='resource' && x.sub==='7a').map(x=>x.off.toString(16))
const program=path.resolve('../../tools/sixng/sixng.exe')
fs.mkdirSync('variations',{recursive:true})
let done=0
async function extract(items) {
  if(!items.length)return
  const out='variations/'+items[0]+'-'+items.length+'.json'
  if(fs.existsSync(out))return
  const args=['--game',input,'--work',path.resolve('cache'),'ped-variations','--quiet',...items]
  try {
    const res=await exec(program,args,{env:{...process.env,RAYON_NUM_THREADS:'2'},
      maxBuffer:512*1024*1024,windowsHide:true})
    const variations=JSON.parse(res.stdout)
    if(variations.error)throw Error(variations.error)
    const map=new Map()
    const counts={resources:0,variations:0,other:0}
    for (const [resource,looks] of Object.entries(variations)) {
      if(!Array.isArray(looks)||looks.length===0){counts.other++; continue}
      counts.resources++
      for (const look of looks) {
        counts.variations++
        for(const part of look.items||[]) {
          if(!part.decorations?.length)continue
          const {item,drawable,guid,decorations,preset,tint,colour_tag,colour,skins}=part
          const mark=[item,guid,decorations.join('/'),preset].join(':')
          if(map.has(mark))continue
          const cols=look.preset_colours?.[drawable]
          const preset_colours=cols && cols.preset===preset?cols.sub_materials:undefined
          map.set(mark,{item,drawable,guid,decorations,preset,tint,colour_tag,colour,skins,preset_colours,
            resource,variation:look.id,model:look.listed?.model})
        }
      }
    }
    fs.writeFileSync(out,JSON.stringify({counts,items:[...map.values()]}))
  } catch(err) {
    if(items.length===1) {console.log('Failed',items[0],err.message.slice(0,120));return}
    const m=Math.ceil(items.length/2)
    await extract(items.slice(0,m));await extract(items.slice(m))
  }
}
let cursor=0
async function worker() {
  while(cursor<ids.length) {
    const batch=ids.slice(cursor,cursor+60)
    cursor+=batch.length
    await extract(batch)
    done+=batch.length
    if(done%600===0||done===ids.length)console.log(done,'/',ids.length)
  }
}
Promise.all(Array.from({length:6},worker)).catch(e=>{console.error(e);process.exitCode=1})
