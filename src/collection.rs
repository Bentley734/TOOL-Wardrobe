//! Stage a local collection. No live files are opened for writing.
use super::*;
use std::{path::Path,fs,collections::{HashMap,HashSet}};
use image::{RgbaImage,imageops};

pub(super) fn source(n:usize) -> PathBuf {
    let key=format!("decorations_{n}_3");
    for path in [format!("original/{key}.ttpf"),format!("Collection/original/{key}.ttpf")] {
        if Path::new(&path).exists(){return PathBuf::from(path)}
    }
    base(&key)
}
fn bounds(im:&Rgba) -> [usize;4] {
    let mut bb=[im.w,im.h,0,0];
    for (i,p) in im.px.chunks_exact(4).enumerate(){
        if p[3]<48 {continue}
        let (x,y)=(i%im.w,i/im.w);
        bb=[bb[0].min(x),bb[1].min(y),bb[2].max(x+1),bb[3].max(y+1)];
    }
    bb
}
pub fn measure(dir:Option<&str>) {
    let list=fs::read_to_string(Path::new(dir.unwrap_or("Collection")).join("records.txt")).unwrap();
    let list=list.trim_start_matches('\u{feff}');
    let mut result=vec![];
    for n in 0..4 {
        let f=Pack::open(&source(n));
        let keys:Vec<_>=list.lines().filter_map(|s|s.strip_prefix(&format!("decorations_{n}_3 ")).map(|v|v.parse::<usize>().unwrap())).collect();
        let rows:Vec<_>=keys.par_iter().map(|&k|{
            let t=Tex::load(&f,k).unwrap();
            let im=t.read(&f,0);
            let [x,y,r,b]=bounds(&im);
            let shape=im.px.chunks_exact(4).step_by(3).fold(0x811c9dc5u32,|h,p|(h^u32::from(p[3]>127)).wrapping_mul(16777619));
            assert!(x<r && y<b,"{n} {k} empty bbox");
            format!("{n} {k} {} {} {} {x} {y} {r} {b} {shape} {}",t.dx,im.w,im.h,t.chain.levels.len())
        }).collect();
        println!("pack {n} measured {} records",rows.len());
        result.extend(rows);
    }
    fs::write(Path::new(dir.unwrap_or("work")).join("sizes.txt"),result.join("\n")).unwrap()
}

include!("phase.rs");
#[path="editor.rs"] pub(super) mod editor;

