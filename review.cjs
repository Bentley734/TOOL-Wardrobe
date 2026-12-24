const sharp=require('sharp'),fs=require('fs'),cp=require('node:child_process')
const folder='work/review/';fs.mkdirSync(folder,{recursive:true})
let type={color:[],mask:[],other:[]}
for(let j=0;j<4;j++)for(let l of fs.readFileSync('work/decorations_'+j+'_3.log','utf8').trim().split(/\r?\n/)){
const [s,...rest]=l.split(' ');const [id,dx,w,h,n,af,pk,rd,tl,wt,bk,cl,op,li,bl,red,x,y,X,Y]=rest.map(Number)
const fg=Math.max(1,n-af),bw=X-x+1,bh=Y-y+1
const group=w===h && w>=256 && fg>10 && af>50 && [98,99,78].includes(dx)?(dx==98?'mask':'color'):'other'
const center=Math.abs(x+X-127)+Math.abs(y+Y-127)
const score=(center>36 ? 2 : 0)+(group=='color'&&li/fg<0.025 ? 4:0)
type[group].push({key:s+' '+id,dx,w,id,pack:j,center,ar:bw/bh,score})
}
;(async()=>{
for(let [group,arr] of Object.entries(type)){
  arr.sort((a,b)=>a.score-b.score||b.ar-a.ar||a.pack-b.pack||a.id-b.id)
  console.log(group,arr.length)
  const col=10, size=68, width=col*size;
  for(let j=0;j<arr.length;j+=200){
    let page=folder+group+(j/200),items=arr.slice(j,j+200)
    fs.writeFileSync(page,items.map(e=>e.key).join('\n'))
    cp.execFileSync('target/release/wardrobe.exe',['gallery',page,String(size),'10','bg'])
    const cols=10,rows=Math.ceil(items.length/cols)
    const svg='<svg xmlns="http://www.w3.org/2000/svg" width="'+(width+38)+'" height="'+(rows*size+22)+'"><g font-family="Arial" fill="white" font-weight="bold" font-size="16">'+Array.from({length:10},(_,i)=>'<text x="'+(i*size+66)+'" y="16">'+i+'</text>').join('')+Array.from({length:rows},(_,i)=>'<text x="2" y="'+(i*size+60)+'">'+(i*10)+'</text>').join('')+'</g></svg>'
    const buf=await sharp(page+'.png').extend({top:22,left:38,bottom:0,right:0,background:'#12121a'}).png().toBuffer()
    fs.writeFileSync(page+'.png',await sharp(buf).composite([{input:Buffer.from(svg)}]).png().toBuffer())
  }
}
})()
