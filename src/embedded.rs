//! Codec for ONE already inflated RPF graphics allocation. No archive IO.
//! The caller supplies the original descriptor values and isolates the exact
//! payload (active RGBA bytes only for linear palettes). Sizes must agree.
//! Dictionary arrays store complete chains by slice, unlike bulk-store arrays.

use crate::{Fmt, Tex, Tile, bcn, channels, layout, world};
use image::{RgbaImage, ImageEncoder, codecs::png::{CompressionType,FilterType,PngEncoder}};
use std::{fs::File,io::{Read,Write,BufReader,BufWriter}};

struct Slot {
    tex: Tex, depth: usize, columns: usize, volume: bool, palette: bool,
    size: usize,
    // Dimensions in elements (pixels or BC blocks) and addressing within 4 KiB.
    brick: [usize;3], local: Vec<usize>,
}

// Gfx10 standard swizzle, low bits first. Volume positions checked against
// SixNG gfx10 (102a534a). S3 tiles interleave depth with both image axes.
fn brick_map(bytes:usize, volume:bool)->Option<([usize;3],Vec<usize>)>{
    let order = if volume {
        match bytes {
            1=>"xxzyzyxzyxzy", 2=>"xzyzyxzyxzy", 4=>"xyzyxzyxzy",
            8=>"xzyxzyxzy",16=>"zyxzyxzy",_=>return None
        }
    } else {Tile::T4K.pattern(bytes)};
    let mut shape=[1;3];
    for c in order.bytes(){shape[(c-b'x') as usize]*=2;}
    let [w,h,d]=shape;
    if w*h*d*bytes!=4096{return None}
    let mut offsets=vec![0;w*h*d];
    for (i,at) in offsets.iter_mut().enumerate(){
        let mut coords=[i%w,i/w%h,i/(w*h)];
        for (shift,c) in order.bytes().enumerate(){
            let axis=&mut coords[(c-b'x') as usize];
            *at+=(*axis&1)*(bytes<<shift);
            *axis>>=1;
        }
    }
    Some((shape,offsets))
}

// Each layer of bricks reserves the full pyramid, even for levels whose
// depth no longer reaches that layer. Tail locations are in brick fractions.
fn volume_chain([bw,bh,_]:[usize;3],fmt:Fmt,w:usize,h:usize,m:usize)->Option<layout::Chain>{
    let b=fmt.block();
    let (tw,th)=(bw*b,bh*b);
    let mut size=0;
    let mut levels=Vec::new();
    let mut slots=[(0,2),(1,1),(1,0),(0,1),(0,0)].into_iter();
    for i in 0..m {
        let (w,h)=((w>>i).max(1),(h>>i).max(1));
        let mut p=layout::Place{w,h,off:0,len:4096,pw:tw,ph:th,ox:0,oy:0};
        if m>1 && w<=tw && h<=th/2 {
            let (x,y)=slots.next()?;
            p.ox=x*tw/2;
            p.oy=y*th/4;
        }else{
            p.pw=w.next_multiple_of(tw);
            p.ph=h.next_multiple_of(th);
            p.len=(p.pw/tw)*(p.ph/th)*4096;
            size+=p.len;
            p.off=size;
        }
        levels.push(p);
    }
    if m>1 {size+=4096}
    for p in &mut levels {
        if p.off!=0 {p.off=size-p.off}
    }
    Some(layout::Chain {levels,size,units:vec![]})
}

impl Slot {
    fn new([w,h,d,dim,dx,m,mode]:[usize;7])->Option<Self>{
        let limit=if dim==0{16384}else{4096};
        if !(1..=limit).contains(&w)||!(1..=4096).contains(&h)||!(1..=256).contains(&d)||
            !(1..=13).contains(&m)||m>w.max(h).max(d).ilog2() as usize+1 {return None}
        let palette=dim==0;
        let volume=dim==3;
        match (dim,mode){
            (0,0) if (h,d,dx,m)==(1,1,29,1)=>(),
            (1,5)=>(),
            (2,5) if w==h && d%6==0=>(),
            (3,5) if m==1 && matches!(dx,10|24|28|34|49|61)=>(),
            (3,5) if matches!((w,h,d,dx,m),(32,32,32,61,6)|(128,128,128,83,8))=>(),
            _=>return None
        }
        // For formats absent in the bulk stores, use a same-size layout
        // only. Their pixel conversion is handled separately below.
        let fmt=match dx{
            10=>Fmt::RGBA16F,24|28|29|34|41=>Fmt::RGBA8,49|54|56=>Fmt::R16F,
            61=>Fmt::R8,65=>Fmt::A8,71|72=>Fmt::BC1,74=>Fmt::BC2,
            77|78=>Fmt::BC3,80=>Fmt::BC4,83=>Fmt::BC5,87|91=>Fmt::BGRA8,
            95=>Fmt::BC6H,98|99=>Fmt::BC7,_=>return None
        };
        let columns=(1..=d).filter(|&n|d%n==0)
            .min_by_key(|&n|((n*w).abs_diff((d/n)*h),d/n))?;
        if (columns*w).max(d/columns*h)>limit { return None }
        let (brick,local)=brick_map(fmt.bytes(),volume)?;
        let tile=Tile::T4K;
        let chain=if volume {volume_chain(brick,fmt,w,h,m)?}
                  else {layout::chain(fmt,tile,w,h,m)?};
        let size=if palette {w*4} else {chain.size*d.div_ceil(brick[2])};
        if size>256<<20 {return None}
        let tex=Tex {fmt,dx,start:0,tile,chain,menu:None};
        Some(Self {tex,depth:d,columns,volume,palette,size,brick,local})
    }

    fn dimensions(&self)->(u32,u32){
        let p=self.tex.chain.levels[0];
        ((p.w*self.columns) as u32,(p.h*(self.depth/self.columns)) as u32)
    }
    fn origin(&self,z:usize)->(u32,u32){
        let p=self.tex.chain.levels[0];
        ((z%self.columns*p.w) as u32,(z/self.columns*p.h) as u32)
    }
    fn offset(&self,level:usize,x:usize,y:usize,z:usize)->usize {
        if self.palette{return x*4}
        let p=self.tex.chain.levels[level];
        let b=self.tex.fmt.block();
        let (x,y)=((x+p.ox)/b,(y+p.oy)/b);
        let [bw,bh,bd]=self.brick;
        let page=(y/bh)*(p.pw/b/bw)+x/bw;
        let i=((z%bd)*bh+y%bh)*bw+x%bw;
        self.tex.chain.size*(z/bd)+p.off+page*4096+self.local[i]
    }
    fn linear(&self,data:&[u8],z:usize)->Vec<u8>{
        let p=self.tex.chain.levels[0];
        let b=self.tex.fmt.block();
        let bytes=self.tex.fmt.bytes();
        let mut out=Vec::with_capacity(p.w.div_ceil(b)*p.h.div_ceil(b)*bytes);
        for y in (0..p.h).step_by(b) {
            for x in (0..p.w).step_by(b) {
                let a=self.offset(0,x,y,z);
                out.extend_from_slice(&data[a..a+bytes]);
            }
        }
        out
    }

    fn decode(&self,raw:&[u8],range:channels::Range)->RgbaImage{
        let p=self.tex.chain.levels[0];
        let fmt=self.tex.fmt;
        let dx=self.tex.dx;
        let (w,h)=(p.w as u32,p.h as u32);
        if matches!(dx,24|34|41|49|54|56){
            let mut out=RgbaImage::new(w,h);
            for (q,r) in out.pixels_mut().zip(raw.chunks_exact(fmt.bytes())){
                let gray=|v|[v,v,v,255];
                q.0=match dx {
                    24=>{
                        let v=u32::from_le_bytes(r.try_into().unwrap());
                        [(v>>2) as u8,(v>>12) as u8,(v>>22) as u8,(v>>30) as u8*85]
                    },
                    34=>{
                        let c=|i|((bcn::half_to_f32(u16::from_le_bytes([r[i],r[i+1]]))+1.)*127.5).round() as u8;
                        [c(0),c(2),0,255]
                    },
                    41=>{
                        let v=f32::from_le_bytes(r.try_into().unwrap());
                        gray((128.+128.*v/(1.+v.abs())).round() as u8)
                    },
                    49=>[r[0],r[1],0,255],
                    54=>gray(range.gray(r)),
                    56=>gray(r[1]),
                    _=>unreachable!()
                };
            }
            out
        }else{
            let b=fmt.block();
            let decoded=bcn::decode_linear(raw,fmt,p.w.next_multiple_of(b),p.h.next_multiple_of(b)).unwrap();
            let px=if (decoded.w,decoded.h)==(p.w,p.h){decoded.px}else{decoded.crop_at(0,0,p.w,p.h).px};
            RgbaImage::from_raw(w,h,px).unwrap()
        }
    }

    fn read(&self,data:&[u8])->RgbaImage{
        assert_eq!(data.len(),self.size);
        let (w,h)=self.dimensions();
        if self.palette{return RgbaImage::from_raw(w,h,data.to_vec()).unwrap()}
        let mut sheet=RgbaImage::new(w,h);
        for z in 0..self.depth{
            let raw=self.linear(data,z);
            let image=self.decode(&raw,self.range(&raw));
            let (x,y)=self.origin(z);
            image::imageops::replace(&mut sheet,&image,x.into(),y.into());
        }
        sheet
    }

    fn range(&self,raw:&[u8])->channels::Range{
        if self.tex.dx==54{
            channels::Range::heights(raw.chunks_exact(2).map(|v|u16::from_le_bytes([v[0],v[1]])))
        }else{channels::Range(0.,1.)}
    }

    fn replace(&self,data:&mut[u8],sheet:&RgbaImage){
        assert_eq!(sheet.dimensions(),self.dimensions(),"Expected an exact-size sheet");
        assert_eq!(data.len(),self.size);
        if self.palette {data.copy_from_slice(sheet.as_raw());return}
        let p=self.tex.chain.levels[0];
        let custom=self.volume || matches!(self.tex.dx,24|34|41|49|56);
        let mut pixels=Vec::new();
        let mut dirty=Vec::new();
        for z in 0..self.depth {
            let (x,y)=self.origin(z);
            let next=image::imageops::crop_imm(sheet,x,y,p.w as u32,p.h as u32).to_image();
            let source=self.linear(data,z);
            let range=self.range(&source);
            let prev=self.decode(&source,range);
            if custom {
                pixels.extend(next.pixels().map(|v|v.0));
                dirty.extend(prev.pixels().zip(next.pixels()).map(|(a,b)|a!=b));
            }else if prev!=next {
                let stride=self.tex.chain.size;
                world::encode_range(&self.tex,&mut data[z*stride..(z+1)*stride],next,prev.as_raw(),range);
            }
        }
        if custom && dirty.contains(&true) {
            self.write_field(data,pixels,dirty);
        }
    }

    fn encode_pixel(&self,dst:&mut[u8],p:[u8;4]){
        match self.tex.dx{
            24=>{
                let v=|i:usize|(u32::from(p[i])*1023+127)/255;
                let bits=v(0)|(v(1)<<10)|(v(2)<<20)|(((u32::from(p[3])+42)/85)<<30);
                dst.copy_from_slice(&bits.to_le_bytes());
            },
            34=>for i in 0..2 {
                let c=channels::half_bits(p[i] as f32/127.5-1.);
                dst[i*2..i*2+2].copy_from_slice(&c.to_le_bytes());
            },
            41=>{
                let x=(p[0] as f32-128.)/128.;
                let v=x/(1.-x.abs()).max(1./255.);
                dst.copy_from_slice(&v.to_le_bytes());
            },
            49=>dst.copy_from_slice(&p[..2]),
            56=>dst.copy_from_slice(&(p[0] as u16*257).to_le_bytes()),
            _=>channels::Range(0.,1.).pixel(self.tex.fmt,dst,p),
        }
    }

    // Only regenerate edited blocks and their mip ancestors. A volume mip
    // averages x, y and z, while a 2D array must never mix adjacent slices.
    fn write_field(&self,data:&mut[u8],mut pixels:Vec<[u8;4]>,mut dirty:Vec<bool>){
        let fmt=self.tex.fmt;
        let b=fmt.block();
        let mut d=self.depth;
        for (i,p) in self.tex.chain.levels.iter().enumerate() {
            if i>0 {
                let prev=self.tex.chain.levels[i-1];
                let next_d=if self.volume{(d/2).max(1)}else{d};
                let mut next=Vec::with_capacity(p.w*p.h*next_d);
                let mut mask=Vec::with_capacity(next.capacity());
                for z in 0..next_d{
                    for y in 0..p.h {
                        for x in 0..p.w {
                            let mut sum=[0u32;4];
                            let mut n=0;
                            let mut changed=false;
                            for zz in z*d/next_d..(z+1)*d/next_d{
                                for yy in y*prev.h/p.h..(y+1)*prev.h/p.h{
                                    for xx in x*prev.w/p.w..(x+1)*prev.w/p.w{
                                        let at=(zz*prev.h+yy)*prev.w+xx;
                                        changed|=dirty[at];
                                        for c in 0..4{sum[c]+=pixels[at][c] as u32}
                                        n+=1;
                                    }
                                }
                            }
                            next.push(sum.map(|v|((v+n/2)/n) as u8));
                            mask.push(changed);
                        }
                    }
                }
                (pixels,dirty,d)=(next,mask,next_d);
            }
            for z in 0..d{
                for y in (0..p.h).step_by(b){
                    for x in (0..p.w).step_by(b){
                        let at=|u:usize,v:usize|(z*p.h+v)*p.w+u;
                        if !(y..(y+b).min(p.h)).any(|v|dirty[at(x,v)..at((x+b).min(p.w),v)].contains(&true)){continue}
                        let a=self.offset(i,x,y,z);
                        let dst=&mut data[a..a+fmt.bytes()];
                        if b==1{
                            self.encode_pixel(dst,pixels[at(x,y)]);
                        }else{
                            let patch=std::array::from_fn(|k|pixels[at((x+k%4).min(p.w-1),(y+k/4).min(p.h-1))]);
                            dst.copy_from_slice(&channels::block(fmt,patch)[..fmt.bytes()]);
                        }
                    }
                }
            }
        }
    }
}

pub fn run(args:&[String]){
    let build=args[1]=="embedded-build";
    assert_eq!(args.len(),11+usize::from(build),
        "Expected input.bin output w h depth dim dxgi mips mode [replacement.png]");
    let slot=Slot::new(std::array::from_fn(|i|args[4+i].parse().expect("Invalid descriptor")))
        .expect("Unsupported embedded layout");
    let mut input=File::open(&args[2]).expect("Cannot read embedded payload");
    assert_eq!(input.metadata().unwrap().len(),slot.size as u64,"Embedded allocation size mismatch");
    let mut data=vec![0;slot.size];
    input.read_exact(&mut data).unwrap();
    let (w,h)=slot.dimensions();
    let create=||BufWriter::new(File::create_new(&args[3]).expect("Expected a new output file"));
    if build{
        let mut source=image::ImageReader::with_format(BufReader::new(File::open(&args[11]).unwrap()),image::ImageFormat::Png);
        let mut limits=image::Limits::default();
        limits.max_image_width=Some(w);
        limits.max_image_height=Some(h);
        source.limits(limits);
        let png=source.decode().expect("Expected a valid PNG").into_rgba8();
        slot.replace(&mut data,&png);
        let mut file=create();
        file.write_all(&data).unwrap();
        file.flush().unwrap();
    }else{
        let png=slot.read(&data);
        let mut file=create();
        PngEncoder::new_with_quality(&mut file,CompressionType::Fast,FilterType::Adaptive)
            .write_image(png.as_raw(),w,h,image::ExtendedColorType::Rgba8).unwrap();
        file.flush().unwrap();
    }
}

#[cfg(test)]
mod tests{
    use super::*;

    #[test]
    fn palette_edit_is_one_rgba_swatch(){
        assert_eq!(Slot::new([8194,1,1,0,29,1,0]).unwrap().dimensions(),(8194,1));
        let slot=Slot::new([513,1,1,0,29,1,0]).unwrap();
        let mut data:Vec<_>=(0..513*4).map(|v|v as u8).collect();
        let original=data.clone();
        let mut sheet=slot.read(&data);
        assert_eq!(sheet.dimensions(),(513,1));
        let swatch=[32,12,76,99];
        sheet.put_pixel(256,0,image::Rgba(swatch));
        slot.replace(&mut data,&sheet);
        assert_eq!(&data[..1024],&original[..1024]);
        assert_eq!(&data[1024..1028],&swatch);
        assert_eq!(&data[1028..],&original[1028..]);
    }

    #[test]
    fn array_edit_leaves_other_chains_untouched(){
        let slot=Slot::new([512,512,2,1,98,8,5]).unwrap();
        assert_eq!(slot.size,704512);
        assert_eq!(slot.dimensions(),(1024,512));
        let mut data=vec![0;slot.size];
        let mut sheet=slot.read(&data);
        slot.replace(&mut data,&sheet);
        assert!(data.iter().all(|&v|v==0));
        for y in 0..512{
            for x in 512..1024{
                sheet.put_pixel(x,y,image::Rgba([204,0,40,255]));
            }
        }
        slot.replace(&mut data,&sheet);
        assert!(data[..slot.size/2].iter().all(|&v|v==0));
        for m in 0..8{
            let a=slot.offset(m,0,0,1);
            assert!(data[a..a+16].iter().any(|&v|v!=0));
        }
        assert!(slot.read(&data).get_pixel(768,256)[0]>190);
    }

    #[test]
    fn volume_tail_and_depth_mips(){
        let slot=Slot::new([32,32,32,3,61,6,5]).unwrap();
        assert_eq!(slot.size,49152);
        assert_eq!(slot.offset(0,0,0,0),8192);
        assert_eq!(slot.offset(0,0,0,16),8192+24576);
        for (l,off) in [2048,768,512,256].into_iter().enumerate(){
            assert_eq!(slot.offset(l+2,0,0,0),off);
        }
        let mut data=vec![0;slot.size];
        let mut sheet=slot.read(&data);
        for z in 0..16 {
            let (x,y)=slot.origin(z);
            for u in x..x+32{
                for v in y..y+32{
                    sheet.put_pixel(u,v,image::Rgba([240,240,240,255]));
                }
            }
        }
        slot.replace(&mut data,&sheet);
        assert_eq!(slot.read(&data),sheet);
        assert_eq!(data[256],120);
        assert!(data[24576..].iter().all(|&v|v==0));

        let cloud=Slot::new([128,128,128,3,83,8,5]).unwrap();
        assert_eq!(cloud.size,2818048);
        assert_eq!(cloud.offset(0,0,0,0),4096*11);
        for (l,off) in [2048,768,512,256,0].into_iter().enumerate(){
            assert_eq!(cloud.offset(l+3,0,0,0),off);
        }
    }

    #[test]
    fn height_changes_keep_native_precision_elsewhere(){
        let slot=Slot::new([64,64,32,1,56,1,5]).unwrap();
        let mut data:Vec<_>=(0..slot.size).map(|i|(i*17) as u8).collect();
        let mut expected=data.clone();
        let mut sheet=slot.read(&data);
        let (x,y)=slot.origin(1);
        let a=slot.offset(0,3,5,1);
        sheet.put_pixel(x+3,y+5,image::Rgba([120,120,120,255]));
        expected[a..a+2].copy_from_slice(&[120,120]);
        slot.replace(&mut data,&sheet);
        assert!(data==expected);
    }

    #[test]
    fn reject_unsupported_layouts(){
        for spec in [
            [32,32,1,1,98,1,0], [0,1,1,0,29,1,0], [256,2,1,0,29,1,0],
            [32,32,2,2,98,1,5], [32,32,32,3,61,3,5], [32,32,1,1,113,1,5],
            [4096,4096,2,1,98,1,5]
        ]{assert!(Slot::new(spec).is_none())}
    }
}
