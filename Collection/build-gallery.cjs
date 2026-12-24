'use strict';
const fs = require('node:fs');
const path = require('node:path');
const read = file => fs.readFileSync(path.join(__dirname,file),'utf8').replace(/^\uFEFF/,'');
const sources = JSON.parse(read('sources.json'));
const verified = new Map(read('verified.csv').trim().split(/\r?\n/).slice(1).map(line=>{
  const [pack,id,art,format,levels,left,top,width,height]=line.split(',').map(Number);
  return [pack+'/'+id,{art,format,width,height}]
}));
const first = [104,108,167,129,7,170];
const items = Object.entries(sources).map(([key,src]) => ({
  id: +key, title: src.title, file: src.file, store: +key>100,
  rank:first.includes(+key)?first.indexOf(+key):1000+ +key, records:[]
})).sort((a,b)=>a.rank-b.rank);
const seen = new Set();
for (const line of read('mix.txt').trim().split(/\r?\n/)) {
  const fields = line.trim().split(/\s+/).map(Number);
  const [pack,id,format,w,h,x,y,r,b,art]=fields;
  const item = items.find(entry=>entry.id===art);
  const key=pack+'/'+id;
  if(fields.length!==10 || !fields.every(Number.isInteger) || !item || seen.has(key)) throw Error('Check mix row '+line);
  seen.add(key);
  const decoded=verified.get(key);
  if(!decoded||decoded.art!==art)throw Error('Missing verification for '+key);
  item.records.push([pack,id,decoded.width,decoded.height,decoded.format]);
}
if(items.some(it=>!it.records.length || (it.store && it.records.length!==1))) throw Error('Check assignment counts');
const storeCount = items.filter(x=>x.store).length;
const html = `<!doctype html>
<html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' file:; style-src 'unsafe-inline'; script-src 'unsafe-inline'">
<title>TOOL · Wardrobe print archive</title>
<style>
*{box-sizing:border-box}
:root{color-scheme:dark;--bg:#101110;--line:#373835;--ink:#f2efe5;--muted:#b7b5ac;--accent:#eaca85;--cloth:#1d1e1d}
body{margin:0;background:var(--bg);color:var(--ink);font:16px/1.5 "Segoe UI",system-ui,sans-serif}
main{width:min(1480px,92%);margin:auto}
header,nav,.flex,.label,footer,.types{display:flex;align-items:center;flex-wrap:wrap;gap:12px}
header,.label,footer{justify-content:space-between}
header{padding:24px 0;border-bottom:1px solid var(--line)}
small,.mono,.label,footer,summary{font:12px/1.55 Consolas,monospace;letter-spacing:.075em;text-transform:uppercase}
small,.gold,summary{color:var(--accent)}
.muted,p,footer,.label{color:var(--muted)}
h1{font-size:clamp(44px,6.4vw,96px);font-weight:500;line-height:1.08;letter-spacing:-.055em;margin:32px 0 12px}
h1 b{display:inline-block;letter-spacing:-.03em;font: bold .83em/1 Georgia,serif;border:.055em solid;padding:0 .12em .05em}
p{margin:0 0 18px;max-width:77ch}
input,button{border:1px solid var(--line);color:inherit;background:transparent;font:inherit;border-radius:6px;padding:9px 14px}
button,summary{cursor:pointer}
button:hover,button:focus-visible,input:focus-visible,summary:focus-visible{border-color:var(--accent);outline:2px solid var(--accent);outline-offset:2px}
nav{margin:24px 0 16px;gap:16px;padding:16px 0;border-block:1px solid var(--line)}
.types{gap:4px}
.types button{border-color:transparent;padding:8px 11px}
button[aria-pressed=true]{background:var(--ink);color:var(--bg)}
input{flex:1;min-width:215px}
input::placeholder{color:#aaa}
.dot{background:var(--sample);border-radius:100%;height:28px;width:28px;padding:0;border:1px solid #83847f}
.dot[aria-pressed=true]{background:var(--sample);outline:1px solid var(--ink);outline-offset:3px}
#grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(288px,100%),1fr));gap:26px 18px;margin:18px 0 45px}
.card{text-align:left;overflow:hidden;border:1px solid var(--line);background:#161716;padding:0;display:flex;flex-direction:column;position:relative}
.art{width:100%;aspect-ratio:1.29;display:grid;place-items:center;background:var(--cloth);padding:8%;position:relative}
.art img{position:absolute;width:82%;height:80%;object-fit:contain}
.tag{display:block;background:#161716e8;color:var(--ink);padding:3px 7px;position:absolute;top:8px;left:8px;font-size:11px;border-radius:4px}
.card .info{width:100%;padding:15px}
.card strong{display:block;line-height:1.24;font-weight:570;font-size:18px;letter-spacing:-.018em;margin:7px 0}
.note{font-size:14px;line-height:1.4;color:var(--muted);display:block}
.card .note{margin-top:9px}
.mini{display:flex;align-items:center;gap:10px;border-top:1px solid var(--line);padding:10px 15px;width:100%;margin-top:auto;color:var(--muted);font-size:13px}
.mini img{background:#303231;width:68px;height:49px;padding:4px;object-fit:contain;border-radius:3px}
.mini span:last-child{margin-left:auto;color:var(--accent)}
footer{margin-bottom:32px;border-top:1px solid var(--line);padding:20px 0}
dialog{background:var(--bg);color:inherit;border:1px solid var(--line);width:min(94vw,1040px);padding:clamp(14px,3vw,32px);max-height:92dvh;border-radius:10px}
dialog::backdrop{background:#000c}
h2{margin:14px 0;line-height:1.1;font-weight:500;font-size:clamp(22px,3vw,36px)}
.compare{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(270px,100%),1fr));gap:12px;margin:20px 0}
.compare .art{aspect-ratio:1.15;max-height:47vh;margin-top:7px;border-radius:5px}
.compare .art img{width:94%;height:94%}
details{margin-top:14px}
pre{white-space:pre-wrap;background:#1a1b19;padding:14px;max-height:240px;overflow:auto}
@media(max-width:680px){nav{gap:10px}.types{width:100%}input{flex-basis:100%}.compare .art{max-height:28vh}.types button{font-size:14px;padding:8px}}
</style></head>
<body><main>
<header><small>VODKA &nbsp; / &nbsp; Wardrobe</small><span class="mono muted">${seen.size.toLocaleString('en-US')} records &nbsp; · &nbsp; 4 packs</span></header>
<h1><b>TOOL</b> Print archive</h1>
<p>Find a garment by its original graphic. Open a design to compare prints and see its pack and record numbers.</p>
<p class="note">These swatches show decoded game textures. Fabric and ink colors can vary in play.</p>
<nav aria-label="Gallery controls">
<div class="types"><button data-filter="all" aria-pressed="true">All ${items.length}</button><button data-filter="store" aria-pressed="false">Store ${storeCount}</button><button data-filter="logos" aria-pressed="false">Logos ${items.length-storeCount}</button></div>
<input id="find" type="search" aria-label="Search titles, garment names or records" placeholder="Search prints, caps, or 3/1080">
<button id="mode" aria-pressed="false">Original prints</button>
<div class="flex"><small class="muted">Fabric</small>
${[['Charcoal','#1d1e1d'],['Gray','#77787a'],['Cream','#e7dfca'],['Red','#90282f']].map(([name,color],i)=>'<button class="dot" style="--sample:'+color+'" data-cloth="'+color+'" aria-pressed="'+(i===0)+'" title="'+name+'" aria-label="'+name+' fabric"></button>').join('')}
</div></nav>
<div class="label"><span id="count" aria-live="polite"></span><span id="hint"></span></div>
<section id="grid" aria-label="Prints"></section>
<footer><span>TOOL / Wardrobe collection</span><span>Original thumbnails available for store designs</span></footer>
</main>
<dialog aria-labelledby="heading"><div class="label"><span id="meta"></span><button id="close">Close ×</button></div><div id="panel"></div></dialog>
<script>
const items=${JSON.stringify(items).replace(/</g,'\\u003c')};
const $=s=>document.querySelector(s);
const esc=s=>String(s).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
let filter='all',original=false;
const caption=i=>i.id===108?'Red Vice City Leonida crewneck':i.id===7?'Stacked Vice City cap · both variants':i.id===104?'Leonida Vice City · sunset lettering':'';
const ref=r=>'Pack '+r[0]+' / Record '+r[1];
const art=(id,before)=>'<span class="art"><img src="'+(before?'Before':'Decoded')+'/'+id+'.png" alt="'+(before?'Original print':'TOOL print')+'"></span>';
function render(){
 const q=$('#find').value.toLowerCase().trim();
 const results=items.filter(i=>
   (filter==='all'||i.store===(filter==='store'))&&
   (!q || (i.title+' '+(i.file||'')+' '+caption(i)+' '+(i.id===108?'red tee shirt':i.id===7?'hat':'')+' #'+i.id).toLowerCase().includes(q) ||
   i.records.some(r=>r[0]+'/'+r[1]===q || String(r[1])===q || ref(r).toLowerCase()===q)));
 $('#count').textContent=results.length+' of '+items.length+' designs';
 $('#hint').textContent=original?'Originals where available':'Decoded prints';
 $('#grid').innerHTML=results.map(i=>{
 const before=original&&i.store;
 return '<button class="card" data-id="'+i.id+'">'+art(i.id,before)+
 (before?'<span class="tag">Original</span>':'')+
 '<span class="info"><span class="label"><span class="gold">'+(i.store?'Store':'Logo')+' · '+i.id+'</span><span>'+(i.store?ref(i.records[0]):i.records.length+' records')+'</span></span><strong>'+esc(i.title)+'</strong>'+
 (caption(i)?'<span class="note">'+caption(i)+'</span>':'')+'</span>'+
 '<span class="mini">'+(i.store?'<img alt="" loading="lazy" src="'+(before?'Decoded':'Before')+'/'+i.id+'.png">'+(before?'TOOL print':'Original print'):'Shared logo')+'<span>'+(i.store?'Compare':'View records')+' ↗</span></span></button>'
 }).join('')||'<p>No matching designs. Try a title, a record number or another filter.</p>';
}
$('#grid').onclick=e=>{
 const card=e.target.closest('[data-id]'); if(!card)return;
 const i=items.find(x=>x.id===+card.dataset.id);
 $('#meta').textContent=(i.store?'Store design':'Logo')+' / '+i.id;
 $('#panel').innerHTML='<h2 id="heading">'+esc(i.title)+'</h2>'+esc(caption(i))+
 '<div class="compare">'+(i.store?'<div><small>Original print</small>'+art(i.id,true)+'</div>':'')+
 '<div><small>Decoded TOOL print</small>'+art(i.id,false)+'</div></div>'+
 (i.store?'<p>'+ref(i.records[0])+' · '+i.records[0][2]+' × '+i.records[0][3]+' px</p>':'<p>This logo appears in '+i.records.length+' records. The preview shows one example.</p>')+
 '<details><summary>Texture records ('+i.records.length+')</summary><pre>'+i.records.map(r=>'decorations_'+r[0]+'_3.ttpf   #'+r[1]+'   '+r[2]+' × '+r[3]+'   DXGI '+r[4]).join('\\n')+'</pre></details>';
 $('dialog').showModal();$('dialog').scrollTop=0;
};
$('#close').onclick=()=>$('dialog').close();
$('#find').oninput=render;
$('nav').onclick=e=>{
 const b=e.target.closest('button');if(!b)return;
 if(b.id==='mode'){original=!original;b.setAttribute('aria-pressed',original)}
 if(b.dataset.filter){filter=b.dataset.filter;document.querySelectorAll('[data-filter]').forEach(x=>x.setAttribute('aria-pressed',x===b))}
 if(b.dataset.cloth){document.documentElement.style.setProperty('--cloth',b.dataset.cloth);document.querySelectorAll('[data-cloth]').forEach(x=>x.setAttribute('aria-pressed',x===b));return}
 render()
};
render();
</script></body></html>`;
new Function(html.split('<script>')[1].split('</script>')[0]);
fs.writeFileSync(path.join(__dirname,'Gallery.html'),html);
console.log(items.length,'designs,',storeCount,'comparisons,',seen.size,'records');

