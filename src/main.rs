#![allow(dead_code)]
#[path="../tools/ttpf-viewer/src/bcn.rs"] mod bcn;
#[path="../tools/ttpf-viewer/src/bc6h.rs"] mod bc6h;
#[path="../tools/ttpf-viewer/src/layout.rs"] mod layout;
#[path="../tools/ttpf-viewer/src/tile.rs"] mod tile;
mod pack;
mod encode;
mod decal;
mod inks;
mod collection;
mod world;
mod embedded;
mod channels;
mod sheets;
mod volume;
mod menu_bc6;
mod prints;
use pack::Pack;
use tile::Tile;
use bcn::{Fmt,Rgba};
use std::{env,path::PathBuf};
use rayon::prelude::*;

struct Tex { fmt:Fmt, dx:usize, start:usize, tile:Tile, chain:layout::Chain, menu: Option<&'static menu_bc6::Codec> }
impl Tex {
 fn load(f:&Pack,idx:usize)->Option<Self>{
  Self::parse(f,idx,false)
 }
 fn parse(f:&Pack,idx:usize,layered:bool)->Option<Self>{
  let r=&f.records()[idx*16..][..16];
  let word=|i|u32::from_le_bytes(r[i..i+4].try_into().unwrap()) as usize;
  let (a,b)=(word(0),word(4));
  let (w,h,dx,m)=((a&16383)+1,((a>>14)&16383)+1,(b>>3)&127,(a>>28)+(b&7));
  if !layered && (((b>>10)&2047)>0 || (b>>21)&3!=1 || (b>>24)&15>3) {return None}
  if m==0 || m>16 {return None}
  let menu=if dx==95 && (w,h,m)==(1024,512,8) {
   f.texture_key(idx).and_then(|key|menu_bc6::screen(idx,key))
  } else {None};
  let fmt=match dx {
   10=>Fmt::RGBA16F,11=>Fmt::RGBA16,28|29=>Fmt::RGBA8,54=>Fmt::R16F,
   61=>Fmt::R8,65=>Fmt::A8,71|72=>Fmt::BC1,74=>Fmt::BC2,77|78=>Fmt::BC3,
   80=>Fmt::BC4,83=>Fmt::BC5,87|91=>Fmt::BGRA8,95=>Fmt::BC6H,96=>Fmt::BC6HS,
   98|99=>Fmt::BC7,_=>return None
  };
  let tile=if (b>>24)&15==0{Tile::T64K}else{Tile::T4K};
  let chain=layout::chain(fmt,tile,w,h,m)?;
  Some(Self{fmt,dx,start:(word(8)&0x1fffff)<<12,tile,chain,menu})
 }
 fn read(&self,f:&Pack,mip:usize)->Rgba {
  let p=&self.chain.levels[mip];
  let d=f.read(self.start+p.off,p.len);
  let lin=bcn::linear(&d,self.fmt,p.pw,p.ph,self.tile).unwrap();
  let image=match self.menu {
   Some(menu)=>menu.decode(&lin,p.pw,p.ph),
   None=>bcn::decode_linear(&lin,self.fmt,p.pw,p.ph).unwrap()
  };
  image.crop_at(p.ox,p.oy,p.w,p.h)
 }
 fn thumb(&self,f:&Pack,n:usize)->Rgba {
  let i=self.chain.levels.iter().rposition(|p|p.w.max(p.h)>=n).unwrap_or(0);
  self.read(f,i).thumbnail(n)
 }
}
fn base(s:&str)->PathBuf{PathBuf::from(format!("../data/ttdb/peds/{s}.ttpf"))}
fn scan(s:&str){
 let f=Pack::open(&base(s));
 let metrics=(0..f.records().len()/16).into_par_iter().filter_map(|i|{
  let t=Tex::load(&f,i)?;
  let p=t.chain.levels[0];
  if p.w.max(p.h)<64 || t.dx==83 {return None}
  let img=t.thumb(&f,128);
  let mut count=[0usize;11];let mut bb=[999,999,0,0];
  for (j,p) in img.px.chunks_exact(4).enumerate(){
   let (r,g,b,a)=(p[0] as i32,p[1] as i32,p[2] as i32,p[3] as i32);
   if a<60 {count[0]+=1;continue;}
   let x=j%img.w;let y=j/img.w;
   bb=[bb[0].min(x),bb[1].min(y),bb[2].max(x),bb[3].max(y)];
   if r>90 && r-g>45 && r-b>25 && b>g+10{count[1]+=1}
   if r>90 && r-g>45 && r-b>25 {count[2]+=1}
   if b>45 && g>45 && g-r>25 && b-r>20 && (b-g).abs()<70 {count[3]+=1}
   if r>150 && g>150 && b>125 && r.max(g).max(b)-r.min(g).min(b)<75{count[4]+=1}
   if r.max(g).max(b)<65{count[5]+=1}
   if r.max(g).max(b)-r.min(g).min(b)>40 {count[6]+=1}
   if a>230 {count[7]+=1}
   if r.max(g).max(b)>145 {count[8]+=1}
   if g>r+10 && b>r+10 {count[9]+=1}
   if r>g+24 && r>b+24 {count[10]+=1}
  }
  Some(format!("{} {} {} {} {} {} {} {}",s,i,t.dx,p.w,p.h,img.w*img.h, count.iter().map(usize::to_string).collect::<Vec<_>>().join(" "),bb.iter().map(usize::to_string).collect::<Vec<_>>().join(" ")))
 }).collect::<Vec<_>>();
 std::fs::write(format!("work/{s}.log"),metrics.join("\n")).unwrap();
 println!("{s} => {} images analyzed",metrics.len());
}
fn gallery(file:&str,n:usize,cols:usize,mode:&str){
 let ids=std::fs::read_to_string(file).unwrap();
 let mut packs=std::collections::HashMap::new();
 let mut out=image::RgbImage::new((cols*n)as u32,(ids.lines().count().div_ceil(cols)*n)as u32);
 for (j,row) in ids.lines().enumerate(){
  let (s,k)=row.split_once(' ').unwrap();
  let f=packs.entry(s).or_insert_with(|| if mode=="stock" && s.starts_with("decorations_") {
    Pack::open(&collection::source(s.split('_').nth(1).unwrap().parse().unwrap()))
  }else{Pack::open(&base(s))});
  let t=Tex::load(f,k.parse().unwrap()).unwrap();
  let im=t.thumb(f,n-2);
  for (i,p) in im.px.chunks_exact(4).enumerate(){
   let x=j%cols*n+(n-im.w)/2+i%im.w;
   let y=j/cols*n+(n-im.h)/2+i/im.w;
   let col=match mode {
    "a"=>[p[3];3],"r"=>[p[0];3],"g"=>[p[1];3],"b"=>[p[2];3],"rgb"=>[p[0],p[1],p[2]],
    _=>std::array::from_fn(|k| ((p[k]as u32*p[3]as u32+70*(255-p[3]as u32))/255)as u8)
   };
   out.put_pixel(x as u32,y as u32,image::Rgb(col));
  }
 }
 out.save(format!("{file}.png")).unwrap()
}
fn main(){
 let a:Vec<_>=env::args().collect();
 std::fs::create_dir_all("work").unwrap();
 match a[1].as_str(){
  "embedded-read"|"embedded-build"=>embedded::run(&a),
  "world-audit"|"world-list"|"world-thumbs"|"world-read"|"world-build"|"world-restore"|"world-snapshot"|"world-reinstate"=>world::run(&a),
  "editor-preview"=>collection::editor::preview(a[2].as_ref(),a[3].parse().unwrap(),a[4].parse().unwrap()),
  "editor-canvas"=>collection::editor::canvas(a[2].as_ref(),a[3].parse().unwrap(),a[4].parse().unwrap()),
  "editor-original"=>collection::editor::original(a[2].as_ref(),a[3].parse().unwrap(),a[4].parse().unwrap()),
  "editor-supplement"=>collection::editor::supplement(a[2].as_ref()),
  "editor-atlas"=>collection::editor::atlas(a[2].as_ref()),
  "editor-projection-pages"=>collection::editor::projection_pages(a[2].as_ref()),
  "editor-webp"=>{
    let mut input=image::ImageReader::open(&a[2]).unwrap().with_guessed_format().unwrap();
    assert_eq!(input.format(),Some(image::ImageFormat::WebP));
    let mut limits=image::Limits::default();
    limits.max_image_width=Some(8192);limits.max_image_height=Some(8192);
    input.limits(limits);
    input.decode().unwrap().into_rgba8().save("Editor/Preview/webp.png").unwrap();
  },
  "editor-build"=>collection::editor::build(a[2].as_ref()),
  "measure"=>collection::measure(a.get(2).map(String::as_str)),
  "originals"=>collection::originals(&a[2]),
  "samples"=>prints::review(),
  "collection"=>collection::build(&a[2],&a[3]),
  "audit"=>collection::audit(&a[2],&a[3]),
  "inspect"=>decal::inspect(),
  "build"=>decal::build(),
  "check"=>decal::check(&PathBuf::from(&a[2])),
  "scan"=>for s in &a[2..]{scan(s)},
  "gallery"=>gallery(&a[2],a[3].parse().unwrap(),a[4].parse().unwrap(),&a[5]),
  _=>panic!()
 }
}
