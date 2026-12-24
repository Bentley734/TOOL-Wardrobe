'use strict'
const fs=require('node:fs'),cp=require('node:child_process'), path=require('node:path')
const roles=require('./staff.json')
const output=[], av={}
for(let ix=0;ix<roles.length;ix+=40){
 const ids=roles.slice(ix,ix+40).map(x=>x.resource)
 const data=JSON.parse(cp.execFileSync(path.resolve(__dirname,'../../tools/sixng/sixng.exe'),['--game',path.resolve(__dirname,'../Models/input'),'--work',__dirname,'--quiet','ped-variations',...ids],{windowsHide:true,maxBuffer:512*1024*1024,encoding:'utf8'}))
 for(const [resource,looks] of Object.entries(data)){
    if(!Array.isArray(looks))continue
    const set=new Set()
    const types=new Set()
    for(const look of looks)for(const part of look.items||[]){
      const {item,drawable,guid,decorations,preset,tint,colour_tag,colour,skins}=part
      if(drawable)types.add(drawable.split('_')[0])
      if(!decorations?.length)continue
      const mark=[item,guid,decorations.join('/'),preset].join(':')
      if(set.has(mark))continue
      set.add(mark)
      const cols=look.preset_colours?.[drawable]
      const preset_colours=cols?.preset===preset?cols?.sub_materials:undefined
      output.push({item,drawable,guid,decorations,preset,tint,colour_tag,colour,skins,preset_colours,
        resource,variation:look.id,model:look.listed?.model})
    }
    av[resource]={looks:looks.length,parts:[...types]}
 }
}
fs.writeFileSync(path.join(__dirname,'staff-rescan.json'),JSON.stringify(output))
fs.writeFileSync(path.join(__dirname,'staff-summary.json'),JSON.stringify(av))
console.log(roles.length,Object.keys(av).length,output.length)
