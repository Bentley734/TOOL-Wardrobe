//! Sample the print area directly from each reference at import time.
//! Input textures and the game's fabric colors remain untouched.
use image::{RgbaImage,imageops};
use rayon::prelude::*;
use std::{fs,collections::BTreeMap};

fn bound(a:&RgbaImage) -> (u32,u32,u32,u32) {
    let (mut x0,mut y0,mut x1,mut y1)=(a.width(),a.height(),0,0);
    for(x,y,p) in a.enumerate_pixels(){
        if p[3]==0 {continue}
        x0=x0.min(x);y0=y0.min(y);x1=x1.max(x+1);y1=y1.max(y+1);
    }
    assert!(x0<x1 && y0<y1,"empty material");
    (x0,y0,x1-x0,y1-y0)
}
fn median(mut q:Vec<u8>)->u8{q.sort_unstable();q[q.len()/2]}
fn coverage(a:&mut RgbaImage,mode:&str,low:i32,hi:i32) {
    let (w,h)=a.dimensions();
    if mode=="flat" {return}
    let fabric:[u8;3]=std::array::from_fn(|k|median(a.enumerate_pixels()
        .filter(|&(x,y,p)|p[3]>180 && (x<5||y<5||x+5>=w||y+5>=h)).map(|(_,_,p)|p[k]).collect()));
    let mut mask=vec![0u8;(w*h)as usize];
    for (i,p) in a.pixels().enumerate(){
        if p[3]<200{continue}
        let dif:[i32;3]=std::array::from_fn(|k|i32::from(p[k])-i32::from(fabric[k]));
        let dark=*dif.iter().min().unwrap();
        let light=*dif.iter().max().unwrap();
        let contrast=match mode {
            "light"=>-dark,
            "both"=>light.max(-dark),
            "color"=>(light-dark).max(light),
            _=>light,
        };
        let t=((contrast-low) as f32/(hi-low) as f32).clamp(0.,1.);
        mask[i]=(255.*t*t*(3.-2.*t)+0.5) as u8;
    }
    // A printed shape can contain dark detail exactly the shade of the cotton.
    // Keep enclosed details opaque for illustrated tees. Leave the counters of
    // individual letters open for wordmarks.
    let width=w as usize;
    let height=h as usize;
    let mut outside=vec![false;mask.len()];
    if mode=="art" || mode=="color" {
        let mut stack=Vec::new();
        for i in 0..mask.len(){
            if i%width==0||i%width==width-1||i<width||i>=mask.len()-width{
                stack.push(i)
            }
        }
        while let Some(i)=stack.pop(){
            if outside[i]||mask[i]>=110{continue}
            outside[i]=true;
            if i%width>0{stack.push(i-1)}
            if i%width+1<width{stack.push(i+1)}
            if i>=width{stack.push(i-width)}
            if i+width<mask.len(){stack.push(i+width)}
        }
        for (i,m) in mask.iter_mut().enumerate(){
            if !outside[i] {*m=255}
        }
    }
    // Ignore isolated specks on heathered fabric, never change the artwork's RGB.
    let mut seen=vec![false;mask.len()];
    let mut stack=Vec::new();
    let mut connected=Vec::new();
    for i in 0..mask.len(){
        if seen[i]||mask[i]==0{continue}
        stack.push(i);
        connected.clear();
        let mut strength=0u64;
        while let Some(j)=stack.pop(){
            if seen[j]||mask[j]==0{continue}
            seen[j]=true;connected.push(j);strength+=mask[j] as u64;
            let (x,y)=(j%width,j/width);
            for v in y.saturating_sub(1)..=(y+1).min(height-1){
                for u in x.saturating_sub(1)..=(x+1).min(width-1){
                    let k=v*width+u;
                    if !seen[k] && mask[k]!=0{stack.push(k)}
                }
            }
        }
        if strength<if low>=25{2000}else{600}{
            for &j in &connected{mask[j]=0}
        }
    }
    for (p,v) in a.pixels_mut().zip(mask){p[3]=v}
}
pub fn load(root:&std::path::Path)->BTreeMap<usize,RgbaImage> {
    let path=root.join("inputs.txt");
    let data=fs::read_to_string(if path.is_file(){path}else{"work/inputs.txt".into()}).unwrap();
    data.par_lines().map(|row|{
        let fields:Vec<_>=row.split_whitespace().collect();
        let num=|i:usize|fields[i].parse::<u32>().unwrap();
        let id=num(0) as usize;
        let mut raw=image::open(fields[1]).unwrap().into_rgba8();
        if id>=100 {
            let (x,y,r,b)=(num(2),num(3),num(4),num(5));
            assert!(x<r&&y<b&&r<=raw.width()&&b<=raw.height());
            raw=imageops::crop_imm(&raw,x,y,r-x,b-y).to_image();
            coverage(&mut raw,fields[6],num(7) as i32,num(8) as i32);
        }else if fields.len()==3 {
            let ink=match fields[2] {"white"=>255,"black"=>0,_=>panic!("invalid logo ink")};
            for p in raw.pixels_mut(){p.0[..3].fill(ink)}
        }
        let raw=panel(id,raw); let (x,y,w,h)=bound(&raw);
        let mut image=imageops::crop_imm(&raw,x,y,w,h).to_image();
        // Premultiply for filtering so empty texels cannot darken the edges.
        for p in image.pixels_mut(){
            for k in 0..3 {p[k]=((p[k] as u32*p[3] as u32+127)/255) as u8}
        }
        if w.max(h)>1536 {
            let scale=1536./w.max(h) as f64;
            image=imageops::resize(&image,(w as f64*scale).round() as u32,(h as f64*scale).round() as u32,imageops::FilterType::Lanczos3)
        }
        (id,image)
    }).collect()
}
pub fn review(){
    let images=load(std::path::Path::new("work"));
    let mut out=String::new();
    fs::create_dir_all("work/check").unwrap();
    for(id,im)in images{
        out.push_str(&format!("{} {} {}\n",id,im.width(),im.height()));
        let r=(280./f64::from(im.width())).min(175./f64::from(im.height()));
        let small=imageops::resize(&im,(im.width() as f64*r).round() as u32,(im.height() as f64*r).round()as u32,imageops::FilterType::Lanczos3);
        let mut dst=image::RgbImage::new(small.width(),small.height());
        for (p,q) in small.pixels().zip(dst.pixels_mut()){
            *q=image::Rgb(std::array::from_fn(|k|(p[k] as u32+((255-p[3]) as u32*[103,66,75][k]+127)/255).min(255) as u8))
        }
        dst.save(format!("work/check/{id}.png")).unwrap();
    }
    fs::write("work/arts.txt",out).unwrap()
}

// Front panel landmarks in the garment photo's local pixel coordinates.
// The shader samples along the measured top, baseline and side seams.
// Interpolate displacement outside the frame so artwork extending beyond
// the wordmark (e.g. the flames above Riot Bardo) remains entirely visible.
struct Guide {
    rect:[i32;4], // output plane, including original front-panel margin
    top:&'static [(i32,i32)],
    bottom:&'static [(i32,i32)],
    sides:&'static [(i32,i32,i32)],
}
fn segment(a:f32,b:f32,t:f32)->f32{a+(b-a)*t}
fn curve(nodes:&[(i32,i32)],x:f32)->f32{
    for edge in nodes.windows(2) {
        let (a,y)=edge[0];let (b,z)=edge[1];
        if x<=b as f32 {return segment(y as f32,z as f32,((x-a as f32)/(b-a) as f32).clamp(0.,1.))}
    }
    nodes.last().unwrap().1 as f32
}
fn panel(id:usize,raw:RgbaImage)->RgbaImage {
    let g=match id {
        201=>Guide{rect:[38,343,339,440],top:&[(38,341),(339,345)],
          bottom:&[(38,437),(339,443)],sides:&[(0,38,340),(100,38,339)]},
        104=>Guide{rect:[29,84,537,280],
          top:&[(27,100),(45,97),(67,91),(93,90),(122,87),(193,83),(269,85),(368,83),(408,86),(460,93),(483,99),(514,106),(524,112),(538,119)],
          bottom:&[(46,287),(64,281),(120,279),(180,277),(240,280),(310,280),(380,278),(429,281),(474,284),(516,293)],
          sides:&[(0,27,537),(23,30,540),(51,31,537),(75,37,531),(100,46,518)]},
        107=>Guide{rect:[26,239,538,398],
          top:&[(26,254),(67,243),(142,240),(235,240),(400,237),(490,237),(538,248)],
          bottom:&[(64,394),(114,398),(240,400),(407,397),(498,400),(564,402)],
          sides:&[(0,26,538),(65,36,522),(100,40,516)]},
        129=>Guide{rect:[72,99,513,315],
          top:&[(71,106),(127,100),(235,95),(310,96),(370,100),(428,106),(483,109),(513,113)],
          bottom:&[(77,313),(116,316),(197,313),(246,315),(351,314),(438,317),(502,323),(513,322)],
          sides:&[(0,72,513),(75,72,513),(100,77,512)]},
        143=>Guide{rect:[50,132,560,272],
          top:&[(56,145),(82,138),(137,134),(213,132),(290,132),(400,131),(440,134),(485,142),(541,156)],
          bottom:&[(60,286),(160,279),(234,276),(335,270),(401,271),(462,276),(530,290),(572,301)],
          sides:&[(0,50,560),(100,50,560)]},
        147=>Guide{rect:[42,26,392,123],
          top:&[(46,34),(99,29),(180,25),(240,26),(312,30),(385,38)],
          bottom:&[(59,128),(129,124),(202,122),(260,123),(343,126),(403,132)],
          sides:&[(0,40,398),(100,49,388)]},
        157=>Guide{rect:[52,26,544,159],
          top:&[(60,48),(135,33),(216,26),(300,26),(393,27),(472,33),(532,40)],
          bottom:&[(69,175),(140,163),(243,158),(384,160),(475,160),(558,167)],
          sides:&[(0,52,544),(100,52,544)]},
        159=>Guide{rect:[24,31,548,617],
          top:&[(22,50),(64,40),(138,33),(230,30),(380,28),(455,32),(540,39)],
          bottom:&[(45,610),(89,624),(160,621),(236,617),(383,617),(455,610),(536,598)],
          sides:&[(0,22,551),(20,16,559),(49,22,537),(75,30,533),(100,48,536)]},
        167=>Guide{rect:[37,31,598,219],top:&[(37,35),(200,31),(373,31),(598,35)],
          bottom:&[(37,222),(240,219),(393,219),(598,222)],sides:&[(0,37,598),(100,37,598)]},
        162=>Guide{rect:[36,37,738,253],top:&[(36,38),(261,37),(440,37),(738,36)],
          bottom:&[(36,258),(226,253),(439,253),(731,255)],sides:&[(0,36,738),(100,36,738)]},
        _=>return raw,
    };
    let [l,t,r,b]=g.rect.map(|k|k as f32);
    let (w,h)=raw.dimensions();
    let axis=|x:f32,lo:f32,hi:f32,a:f32,z:f32| x+segment(a-lo,z-hi,((x-lo)/(hi-lo)).clamp(0.,1.));
    // Reserve a guard band for any artwork outside the projected side edges.
    let pad=32;
    RgbaImage::from_fn(w+2*pad,h+2*pad,|x,y|{
        let (x,y)=(x as f32-pad as f32,y as f32-pad as f32);
        let v=((y-t)/(b-t)).clamp(0.,1.)*100.;
        let pair=g.sides.windows(2).find(|p|v<=p[1].0 as f32).unwrap();
        let (q,a,c)=pair[0];let (p,d,e)=pair[1];
        let u=(v-q as f32)/(p-q)as f32;
        let sx=axis(x,l,r,segment(a as f32,d as f32,u),segment(c as f32,e as f32,u));
        let sy=axis(y,t,b,curve(g.top,sx),curve(g.bottom,sx));
        if sx<0.||sy<0.||sx>=(w-1)as f32||sy>=(h-1)as f32{return image::Rgba([0;4])}
        let (i,j)=(sx as u32,sy as u32);
        let px=|a,b|raw.get_pixel(i+a,j+b);
        let (f,g)=(sx.fract(),sy.fract());
        // Bilinear filtering on premultiplied channels.
        let weight=[(1.-f)*(1.-g),f*(1.-g),(1.-f)*g,f*g];
        let pts=[px(0,0),px(1,0),px(0,1),px(1,1)];
        let mut sum=[0.;4];
        for (q,v) in pts.into_iter().zip(weight) {
            let a=q[3] as f32*v;sum[3]+=a;
            for k in 0..3{sum[k]+=q[k]as f32*a}
        }
        image::Rgba(std::array::from_fn(|k|if k==3{sum[3].round()as u8}else{(sum[k]/sum[3].max(0.001)).round()as u8}))
    })
}

