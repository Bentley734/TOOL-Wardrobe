
use super::*;
const PRINTS:[(&str,usize,&str);3]=[
  ("decorations_2_3",88,"cap-a"),
  ("decorations_3_3",854,"cap-b"),
  ("decorations_3_3",1080,"shirt")
];
fn bounds(im:&Rgba)->[usize;4] {
 let mut bb=[im.w,im.h,0,0];
 for (i,p) in im.px.chunks_exact(4).enumerate(){
   if p[3]<128{continue;}
   let (x,y)=(i%im.w,i/im.w);
   bb=[bb[0].min(x),bb[1].min(y),bb[2].max(x),bb[3].max(y)];
 }
 bb
}
pub fn inspect(){
 let logo=image::open("TOOL.webp").unwrap().into_rgba8();
 println!("logo {:?} bounds {:?}",logo.dimensions(),bounds(&Rgba{w:logo.width() as usize,h:logo.height() as usize,px:logo.into_raw()}));
 for (s,i,name) in PRINTS {
    let f=Pack::open(&base(s));
    let t=Tex::load(&f,i).unwrap();
    let im=t.read(&f,0);
    let mut hist=std::collections::HashMap::<[u8;4],usize>::new();
    for p in im.px.chunks_exact(4) {*hist.entry(p.try_into().unwrap()).or_default()+=1;}
    let mut bins=hist.into_iter().collect::<Vec<_>>();
    bins.sort_by_key(|(_,n)|std::cmp::Reverse(*n));
    println!("{s} {i} ({name}) size {} offset {} {:?} {:?} bounds {:?} colors {:?}",t.chain.size,t.start,t.tile,t.fmt,bounds(&im),&bins[..15]);
    println!("mips {:?}",t.chain.levels.iter().map(|l|(l.w,l.off,l.ox,l.oy)).collect::<Vec<_>>());
    let a=t.thumb(&f,128);
    let mut results=Vec::new();
    for j in 0..4 {
        let n=format!("decorations_{j}_3");let other=Pack::open(&base(&n));
        results.extend((0..other.records().len()/16).into_par_iter().filter_map(|k|{
            let b=Tex::load(&other,k)?;
            let b=b.thumb(&other,128);
            if (b.w,b.h)!=(a.w,a.h){return None}
            let d=a.px.chunks_exact(4).zip(b.px.chunks_exact(4)).map(|(p,q)|p[3].abs_diff(q[3]) as usize).sum::<usize>();
            Some((d,j,k))
        }).collect::<Vec<_>>());
    }
    results.sort_unstable();
    println!("alpha peers (difference,pack,id) {:?}", &results[..6]);
 }
}

use image::{GrayImage,Luma};
use std::path::Path;

struct Print {
    // center of the original graphic, visible width with webp margins removed
    cx:u32,cy:u32,width:u32,
    offset:usize,original:[usize;4],
    // DXGI 98 records are color-selection masks. Retain the former letter fill.
    ink:[u8;3], premult:bool,
}
impl Print {
    fn of(name:&str)->Self {
        match name {
            "cap-a"=>Self{cx:512,cy:512,width:824,offset:123584512,original:[100,200,922,822],ink:[255,128,0],premult:false},
            "cap-b"=>Self{cx:512,cy:512,width:824,offset:1191297024,original:[104,203,920,821],ink:[0,128,255],premult:false},
            "shirt"=>Self{cx:504,cy:513,width:880,offset:1496961024,original:[88,342,919,684],ink:[0,128,0],premult:true},
            _=>panic!()
        }
    }
    fn endpoint(&self,a:u8)->[u8;4] {
        let [r,g,b]=self.ink;
        [r, if self.premult { (a as u16 * g as u16).div_ceil(255) as u8 } else {g}, b, a]
    }
    fn levels(&self)->Vec<GrayImage> {
        // Import only the supplied transparency as coverage. Avoid font substitution
        // or fitting the wide wordmark to the tall original two-line rectangle.
        let source=image::open("TOOL.webp").unwrap().into_rgba8();
        assert_eq!(source.dimensions(),(960,247));
        let alpha=GrayImage::from_fn(960,247,|x,y| Luma([source.get_pixel(x,y)[3]]));
        self.levels_from_alpha(&alpha)
    }
    fn levels_from_alpha(&self, alpha:&GrayImage)->Vec<GrayImage> {
        let w=(self.width*960+464)/928;
        let h=(w*247+480)/960;
        let mask=image::imageops::resize(alpha,w,h,image::imageops::FilterType::Lanczos3);
        let mut page=GrayImage::new(1024,1024);
        image::imageops::replace(&mut page,&mask,(self.cx-w/2) as i64,(self.cy-h/2) as i64);
        let mut list=vec![page];
        for _ in 1..9 {
            let src=list.last().unwrap();
            let dst=GrayImage::from_fn(src.width()/2,src.height()/2,|x,y|{
              let get=|i,j|src.get_pixel(2*x+i,2*y+j)[0] as u16;
              Luma([((get(0,0)+get(0,1)+get(1,0)+get(1,1)+2)/4) as u8])
            });
            list.push(dst)
        }
        list
    }
    fn layout(&self,t:&Tex){
        assert_eq!((t.dx,t.start,t.chain.size,t.chain.levels.len(),t.tile),(98,self.offset,1441792,9,Tile::T64K));
        for (i,l) in t.chain.levels.iter().enumerate(){
            assert_eq!((l.w,l.h),(1024>>i,1024>>i));
        }
    }
    fn import(&self,t:&Tex,f:&Pack)->Vec<u8>{
        self.layout(t);
        assert_eq!(bounds(&t.read(f,0)), self.original, "stock print mismatch, refusing to patch");
        let mut data=f.read(t.start,t.chain.size);
        let mut visited=vec![false;t.chain.size/16];
        for (m,l) in self.levels().iter().zip(&t.chain.levels){
            // Invert the console's physical tile map, retaining untouched mip-tail slack.
            let mut offsets=vec![0;l.len];
            for (i,q) in offsets.chunks_exact_mut(16).enumerate(){
                q[..4].copy_from_slice(&(i as u32).to_le_bytes())
            }
            let map=tile::untile(&offsets,16,l.pw/4,l.ph/4,t.tile);
            for y in (0..l.h).step_by(4){
                for x in (0..l.w).step_by(4){
                    let src=((l.oy+y)/4*(l.pw/4)+(l.ox+x)/4)*16;
                    let block=l.off/16+u32::from_le_bytes(map[src..src+4].try_into().unwrap()) as usize;
                    assert!(!std::mem::replace(&mut visited[block],true), "mip overlap");
                    let coverage:[u8;16]=std::array::from_fn(|i|m.get_pixel((x+i%4)as u32,(y+i/4)as u32)[0]);
                    let lo=*coverage.iter().min().unwrap();
                    let hi=*coverage.iter().max().unwrap();
                    let d=(hi-lo).max(1) as u16;
                    let scaled=coverage.map(|a|(((a-lo) as u16*255+d/2)/d) as u8);
                    data[block*16..block*16+16].copy_from_slice(&encode::bc7(self.endpoint(lo),self.endpoint(hi),scaled));
                }
            }
        }
        data
    }
}
pub fn build(){
    let dir=Path::new("replacement");
    std::fs::create_dir_all(dir).unwrap();
    for s in ["decorations_2_3","decorations_3_3"] {
        let f=Pack::open(&base(s));
        let mut edits=vec![];
        for (pack,i,name) in PRINTS {
            if pack!=s {continue}
            let t=Tex::load(&f,i).unwrap();
            for (j,r) in f.records().chunks_exact(16).enumerate() {
                let pos=(u32::from_le_bytes(r[8..12].try_into().unwrap()) as usize &0x1fffff)<<12;
                if j!=i { assert!(!(t.start..t.start+t.chain.size).contains(&pos),"shared texture range") }
            }
            edits.push((t.start,Print::of(name).import(&t,&f)));
        }
        f.save_copy(&dir.join(format!("{s}.ttpf")),&edits);
        println!("Verified {s} container, {} new prints",edits.len());
    }
    check(dir)
}


pub fn check(dir:&Path){
    let mut preview=image::RgbImage::new(512,380);
    for (s,i,name) in PRINTS {
        let f=Pack::open(&dir.join(format!("{s}.ttpf")));
        let print=Print::of(name);
        let t=Tex::load(&f,i).unwrap();
        print.layout(&t);
        let mut max_error=0;
        let mut count=0;
        for (j,mask) in print.levels().iter().enumerate(){
            let im=t.read(&f,j);
            let mut sum=0;
            for (p,&a) in im.px.chunks_exact(4).zip(mask.as_raw()){
                max_error=max_error.max(a.abs_diff(p[3]));
                assert!((a!=0 || p[3]==0) && (a!=255 || p[3]==255),"opaque or clear pixel mismatch");
                let expected=print.endpoint(p[3]);
                for k in 0..3 {assert!(p[k].abs_diff(expected[k])<=2, "material select mismatch")}
                sum+=u64::from(p[3]);
                count+=1;
            }
            assert!(sum>0,"missing coverage at mip {j}");
            if j==0{println!("  {name} main bounds {:?}",bounds(&im))}
            if j==1 && name!="cap-a" {
                // Diagnostic check of the decoded mask, using representative
                // fabric and ink swatches. Shader tint is applied by the game.
                let (start,background,ink)=if name=="cap-b" {(0,[25u32,24,26],[235u32,47,99])} else {(190,[185,51,35],[244,234,204])};
                for y in 0..190{
                    for x in 0..512{
                        let a=im.px[4*((y+161)*512+x)+3] as u32;
                        let color=std::array::from_fn(|k|((ink[k]*a+background[k]*(255-a)+127)/255) as u8);
                        preview.put_pixel(x as u32,(start+y) as u32,image::Rgb(color));
                    }
                }
            }
        }
        println!("  {name}: decoded {} mips, {count} pixels, peak mask error {max_error}/255",t.chain.levels.len());
        assert!(max_error<=10)
    }
    preview.save("TOOL-decals.png").unwrap()
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn logo_import(){
        // Exercise the same mip chain with synthetic coverage, without personal artwork.
        let alpha=GrayImage::from_fn(960,247,|x,y| {
            let ink=(16..944).contains(&x) && (20..227).contains(&y) && (x%190)<100;
            Luma([if ink {255} else {0}])
        });
        for (_,_,name) in PRINTS {
            let print=Print::of(name);
            let levels=print.levels_from_alpha(&alpha);
            let area=|im:&GrayImage| im.as_raw().iter().map(|&a|a as u64).sum::<u64>() as f64 / (im.width() as f64).powi(2);
            let full=area(&levels[0]);
            assert!(full>5. && full<40.);
            for im in &levels[1..] {assert!((area(im)-full).abs()<0.6);}
        }
    }
}
