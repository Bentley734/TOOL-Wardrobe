//! One PNG per record. Slices are row-major with no resampling or gutters.
//! Each array slice or cube face keeps an independent mip pyramid.
use crate::{Pack, Tex, Fmt, Rgba, bcn, channels, layout, volume, world};
use image::RgbaImage;

#[derive(Copy,Clone,Debug,PartialEq)]
enum Kind { Flat, Array, Cube(usize), Volume }
#[derive(Copy,Clone,Debug)]
pub struct Sheet {
    kind:Kind, depth:usize, columns:usize,
    pub width:usize,pub height:usize,pub size:usize
}

impl Sheet {
    pub fn new(f:&Pack,id:usize,t:&Tex)->Option<Self> {
        let r=&f.records()[id*16..];
        let b=u32::from_le_bytes(r[4..8].try_into().unwrap()) as usize;
        Self::layout(t, (b>>21)&3, (b>>24)&15, ((b>>10)&2047)+1)
    }
    fn layout(t:&Tex,dim:usize,mode:usize,d:usize)->Option<Self>{
        let p=t.chain.levels[0];
        let (kind,size)=match (dim,mode,d) {
            (1,0..=3,1)=>(Kind::Flat,t.chain.size),
            (1,0..=3,2..)=>(Kind::Array,t.chain.size.checked_mul(d)?),
            (2,9..=12,6) if p.w==p.h=>
                (Kind::Cube(mode-8),layout::cube_copies(&t.chain,mode-8)?.1),
            (3,1,_) if t.chain.levels.len()==1 && matches!(t.fmt,Fmt::R16F|Fmt::RGBA16F)=>
                (Kind::Volume,volume::size(p.w,p.h,d,t.fmt.bytes())?),
            _=>return None
        };
        // Keep complete rows and avoid a blank editable cell.
        let columns=if let Kind::Cube(_)=kind{3}else{
            (1..=d).filter(|&n|d%n==0)
                .min_by_key(|&n|((n*p.w).abs_diff((d/n)*p.h),d/n))?
        };
        let (width,height)=(p.w*columns,p.h*(d/columns));
        if width.max(height)>4096 || size>256<<20{return None}
        Some(Self{kind,depth:d,columns,width,height,size})
    }
    pub fn description(self)->String {
        let (label,unit)=match self.kind{
            Kind::Flat=>return String::new(),Kind::Array=>("Array","slices"),
            Kind::Cube(_)=>("Cube","faces"),Kind::Volume=>("Volume","slices")
        };
        format!("{} · {} {} · {}×{}",label,self.depth,unit,self.columns,self.depth/self.columns)
    }
    pub fn flat(self)->bool{self.kind==Kind::Flat}
    fn origin(self,s:usize,w:usize,h:usize)->(usize,usize){(s%self.columns*w,s/self.columns*h)}
    fn offset(self,t:&Tex,s:usize,l:&layout::Place)->usize{
        match self.kind{
            Kind::Flat=>l.off,
            Kind::Array=>l.off*self.depth+s*l.len,
            Kind::Cube(n)=>layout::cube_copies(&t.chain,n).unwrap().0+s*t.chain.size+l.off,
            Kind::Volume=>unreachable!()
        }
    }
    fn voxel(self,t:&Tex,x:usize,y:usize,z:usize)->usize{
        let p=t.chain.levels[0];
        volume::offset(x,y,z,p.w,p.h,t.fmt.bytes())
    }
    // Use the original top level, never unused tile padding, for height limits.
    fn heights(self,t:&Tex,data:&[u8])->channels::Range{
        if t.fmt!=Fmt::R16F{return channels::Range(0.,1.)}
        let p=t.chain.levels[0];
        if self.kind==Kind::Volume {
            return channels::Range::heights((0..p.w*p.h*self.depth).map(|i|{
                let a=self.voxel(t,i%p.w,i/p.w%p.h,i/(p.w*p.h));
                u16::from_le_bytes([data[a],data[a+1]])
            }))
        }
        let linear=bcn::linear(&data[p.off..p.off+p.len],t.fmt,p.pw,p.ph,t.tile).unwrap();
        channels::Range::heights((0..p.w*p.h).map(|i|{
            let a=((i/p.w+p.oy)*p.pw+i%p.w+p.ox)*2;
            u16::from_le_bytes([linear[a],linear[a+1]])
        }))
    }
    pub fn read(self,t:&Tex,data:&[u8],level:usize)->Rgba{
        let p=t.chain.levels[level];
        let (w,h)=(p.w*self.columns,p.h*(self.depth/self.columns));
        let mut result=Rgba{w,h,px:vec![0;w*h*4]};
        let range=self.heights(t,data);
        for s in 0..self.depth {
            let (x0,y0)=self.origin(s,p.w,p.h);
            let (linear,pw,ph,ox,oy)=if self.kind==Kind::Volume{
                let bytes=t.fmt.bytes();
                let mut lin=Vec::with_capacity(p.w*p.h*bytes);
                for y in 0..p.h {for x in 0..p.w {
                    let a=self.voxel(t,x,y,s);
                    lin.extend_from_slice(&data[a..a+bytes]);
                }}
                (lin,p.w,p.h,0,0)
            }else{
                let start=self.offset(t,s,&p);
                let lin=bcn::linear(&data[start..start+p.len],t.fmt,p.pw,p.ph,t.tile).unwrap();
                (lin,p.pw,p.ph,p.ox,p.oy)
            };
            let image=if t.fmt==Fmt::R16F {
                Rgba{w:pw,h:ph,px:linear.chunks_exact(2).flat_map(|v|{let g=range.gray(v);[g,g,g,255]}).collect()}
            }else if t.fmt==Fmt::BC6HS {
                let mut px=vec![255;pw*ph*4];
                for (i,block) in linear.chunks_exact(16).enumerate(){
                    let mut colors=[[0;3];16];
                    crate::bc6h::decode_block(block,&mut colors,true);
                    for (j,c) in colors.iter().enumerate(){
                        let at=((i/(pw/4)*4+j/4)*pw+i%(pw/4)*4+j%4)*4;
                        px[at..at+3].copy_from_slice(&c.map(|x|channels::display(x,true)));
                    }
                }
                Rgba{w:pw,h:ph,px}
            }else if let Some(menu)=t.menu {menu.decode(&linear,pw,ph)}
            else {bcn::decode_linear(&linear,t.fmt,pw,ph).unwrap()};
            for row in 0..p.h{
                let a=((row+oy)*pw+ox)*4;
                let b=((row+y0)*w+x0)*4;
                result.px[b..b+p.w*4].copy_from_slice(&image.px[a..a+p.w*4]);
            }
        }
        result
    }
    pub fn preview(self,t:&Tex,f:&Pack,n:usize)->Rgba{
        if self.flat()&&!matches!(t.fmt,Fmt::R16F|Fmt::BC6HS){return t.thumb(f,n)}
        let i=t.chain.levels.iter().rposition(|l|l.w.max(l.h)>=n).unwrap_or(0);
        self.read(t,&f.read(t.start,self.size),i).thumbnail(n)
    }
    pub fn replace(self,t:&Tex,data:&mut[u8],im:RgbaImage){
        assert_eq!(im.dimensions(),(self.width as u32,self.height as u32));
        let old=self.read(t,data,0);
        if old.px==*im.as_raw(){return}
        let range=self.heights(t,data);
        if self.flat(){return world::encode_range(t,data,im,&old.px,range)}
        let p=t.chain.levels[0];
        for s in 0..self.depth {
            let (x0,y0)=self.origin(s,p.w,p.h);
            let mut previous=Vec::with_capacity(p.w*p.h*4);
            for y in 0..p.h {
                let i=((y0+y)*self.width+x0)*4;
                previous.extend_from_slice(&old.px[i..i+p.w*4]);
            }
            let face=image::imageops::crop_imm(&im,x0 as u32,y0 as u32,p.w as u32,p.h as u32).to_image();
            if previous==*face.as_raw(){continue}
            if self.kind==Kind::Volume {
                for (i,(a,b)) in previous.chunks_exact(4).zip(face.pixels()).enumerate(){
                    if a!=b.0{
                        let at=self.voxel(t,i%p.w,i/p.w,s);
                        range.pixel(t.fmt,&mut data[at..at+t.fmt.bytes()],b.0);
                    }
                }
                continue
            }
            let mut slice=vec![0;t.chain.size];
            for l in &t.chain.levels {
                let a=self.offset(t,s,l);
                slice[l.off..l.off+l.len].copy_from_slice(&data[a..a+l.len]);
            }
            world::encode_range(t,&mut slice,face,&previous,range);
            match self.kind{
                Kind::Array=>for l in &t.chain.levels{
                    let a=self.offset(t,s,l);
                    data[a..a+l.len].copy_from_slice(&slice[l.off..l.off+l.len]);
                }
                Kind::Cube(copies)=>{
                    // Only propagate changed blocks to each streamed copy.
                    // Ignore per-copy tail padding and independently authored blocks.
                    let full=self.offset(t,s,&t.chain.levels.last().unwrap());
                    let mut base=0;
                    let b=t.fmt.bytes();
                    for copy in 1..=copies{
                        let n=t.chain.units.len()-copies+copy;
                        let len=t.chain.units[..n].iter().sum::<usize>();
                        let dst=base+s*len;
                        for at in (0..len).step_by(b){
                            if slice[at..at+b]!=data[full+at..full+at+b] {
                                data[dst+at..dst+at+b].copy_from_slice(&slice[at..at+b]);
                            }
                        }
                        base+=if copies>1&&6*len>128<<10{(6*len).next_multiple_of(64<<10)}else{6*len};
                    }
                    assert_eq!(base,self.size);
                }
                _=>unreachable!()
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::Tile;
    fn tex(fmt:Fmt,w:usize,h:usize,m:usize)->Tex {
        let tile=Tile::T4K;
        Tex{fmt,dx:0,chain:layout::chain(fmt,tile,w,h,m).unwrap(),start:0,tile,menu:None}
    }
    #[test]
    fn independent_array_slices_and_repeated_cube_mips(){
        let t=tex(Fmt::RGBA8,128,128,8);
        for (dim,mode,n) in [(1,1,3),(2,11,6)] {
            let grid=Sheet::layout(&t,dim,mode,n).unwrap();
            let mut bytes=vec![0;grid.size];
            let (u,v)=grid.origin(n-1,128,128);
            let mut im=RgbaImage::new(grid.width as u32,grid.height as u32);
            for x in u..u+128 {for y in v..v+128 {
                im.put_pixel(x as u32,y as u32,image::Rgba([19,120,150,255]));
            }}
            grid.replace(&t,&mut bytes,im);
            for i in 0..8 {
                let p=grid.read(&t,&bytes,i);
                assert_eq!(p.px.chunks_exact(4).filter(|x|x[3]>0).count(),(128>>i)*(128>>i));
                assert_eq!(&p.px[p.px.len()-4..],&[19,120,150,255]);
            }
            if dim==2 {
                let mut base=0;
                let full=layout::cube_copies(&t.chain,3).unwrap().0+5*t.chain.size;
                for k in 0..3{
                    let len=t.chain.units[..t.chain.units.len()-2+k].iter().sum::<usize>();
                    assert_eq!(&bytes[base+5*len..base+6*len],&bytes[full..full+len]);
                    base+=if 6*len>128<<10{(6*len).next_multiple_of(64<<10)}else{6*len};
                }
            }
            let original=bytes.clone();
            let decoded=grid.read(&t,&bytes,0);
            grid.replace(&t,&mut bytes,RgbaImage::from_raw(grid.width as u32,grid.height as u32,decoded.px).unwrap());
            assert_eq!(original,bytes);
        }
    }
    #[test]
    fn masked_channels_and_small_tiles(){
        for tile in [Tile::T4K,Tile::T64K]{
            for fmt in [Fmt::A8,Fmt::R8,Fmt::R16F,Fmt::RGBA16,Fmt::RGBA16F,Fmt::BC2,Fmt::BC4,Fmt::BC5,Fmt::BC6HS,Fmt::BC6H]{
                let t=Tex{fmt,dx:0,tile,chain:layout::chain(fmt,tile,257,63,8).unwrap(),start:0,menu:None};
                let sheet=Sheet::layout(&t,1,1,1).unwrap();
                let mut bytes=vec![0;sheet.size];
                let image=RgbaImage::from_fn(257,63,|x,_|image::Rgba([x.min(255) as u8,120,50,255]));
                sheet.replace(&t,&mut bytes,image);
                let result=sheet.read(&t,&bytes,0);
                for k in [0,80,250,256,257*63-1] {
                    assert!(result.px[k*4].abs_diff((k%257).min(255) as u8)<=5,"{fmt:?} at {k}");
                }
            }
        }
    }
    #[test]
    fn unsupported_layer_combinations_are_rejected(){
        let t=tex(Fmt::BC1,64,64,6);
        for (d,m,n) in [(2,10,4),(2,15,6),(3,1,8),(1,4,2)]{
            assert!(Sheet::layout(&t,d,m,n).is_none());
        }
    }
}
