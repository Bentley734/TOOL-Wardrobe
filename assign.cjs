// Choose by geometry, never by the departing graphic's inks.
const fs=require('fs')
const read=file=>fs.readFileSync('work/'+file+'.txt','utf8').trim().split(/\r?\n/).map(r=>r.split(/\s+/).map(Number))
const art=read('arts').map(([id,w,h])=>({id,ar:w/h,assigned:0}))
const sizes=read('sizes')
const appearances=new Map()
const boxes=new Set([104,108,118,129,143,156,157,167,165,168,3,8])
const uses={}, named={}, rows=[]
let seed=448761
const random=()=>(seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296
for(let [n,k,dx,W,H,x,y,r,b,s,m] of sizes){
    const cap=(n==2&&k==88)||(n==3&&k==854),tee=n==3&&k==1080
    if(cap){x=0;y=0;r=W;b=H}
    let w=r-x-4,h=b-y-4,ar=w/h
    // Keep detailed illustrations on sizable, single-panel prints.
    const compact=dx==71||dx==72||w<325||h<118||W<=256
    const scores=art.map(a=>{
        const fill=Math.min(a.ar/ar,ar/a.ar)
        let pref=boxes.has(a.id)?1.85:1
        if(a.id==104||a.id==108)pref=5.5
        if(a.id==130||a.id==154||a.id==116||a.id==149)pref*=.48
        if(compact&&a.id>9) pref=0
        if(a.id===1&&ar>.92) pref=0
        if(a.id>9&&ar<.56)pref=0
        let weight=pref*fill**6
        return {a,weight,fill}
    })
    const best=Math.max(...scores.filter(t=>t.weight>0).map(t=>t.fill))
    let valid=scores.filter(t=>t.fill>=best*.69&&t.weight>0)
    let pick=random()*valid.reduce((a,t)=>a+t.weight,0)
    let chosen=(valid.find(t=>(pick-=t.weight)<=0)??valid.at(-1)).a.id
    if(cap)chosen=7
    else if(tee)chosen=108
    else if(appearances.has(s))chosen=appearances.get(s)
    appearances.set(s,chosen)
    uses[chosen]=(uses[chosen]||0)+1
    rows.push([n,k,dx,W,H,x,y,r,b,chosen])
}
console.log('assigned',uses,'missing',art.filter(a=>!uses[a.id]).map(a=>a.id))
if(art.find(a=>!uses[a.id]))throw Error('missing artwork')
fs.writeFileSync('Collection/plan.txt',rows.map(r=>r.join(' ')).join('\n')+'\n')

