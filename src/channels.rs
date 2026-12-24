//! Reversible display conventions for data textures. PNG previews are 8-bit.
//! The writer leaves unedited texels/blocks in their native precision.
use crate::{Fmt, bcn::half_to_f32 as half};
use std::sync::LazyLock;

pub fn half_bits(value:f32)->u16 {
    let bits=value.to_bits();
    let sign=((bits>>16) as u16)&0x8000;
    let e=((bits>>23)&255) as i32-127;
    let m=bits&0x7fffff;
    let magnitude=match e {
        ..= -26 => 0,
        -25..= -15 => ((m|0x800000)+(1<<(-e-2)))>>(-e-1),
        -14..=15 => (((e+15) as u32)<<10)+((m+4096)>>13),
        _ => 0x7bff
    };
    sign | magnitude.min(0x7bff) as u16
}

#[derive(Clone, Copy)]
pub struct Range(pub f32,pub f32);
impl Range {
    pub fn heights(words:impl Iterator<Item=u16>)->Self{
        let (a,b)=words.map(half).filter(|v|v.is_finite())
            .fold((f32::INFINITY,f32::NEG_INFINITY),|(a,b),v|(a.min(v),b.max(v)));
        if b>a {Self(a,b-a)} else if a.is_finite(){Self(a.min(0.),a.abs().max(1.))} else {Self(0.,1.)}
    }
    pub fn gray(self,s:&[u8])->u8{
        let v=half(u16::from_le_bytes([s[0],s[1]]));
        ((v-self.0)/self.1*255.).round() as u8
    }
    pub fn pixel(self,fmt:Fmt,dst:&mut[u8],p:[u8;4]){
        match fmt {
            Fmt::R8|Fmt::A8=>dst[0]=p[0],
            Fmt::R16F=>dst.copy_from_slice(&half_bits(self.0+self.1*(p[0] as f32/255.)).to_le_bytes()),
            Fmt::RGBA8=>dst.copy_from_slice(&p),
            Fmt::BGRA8=>dst.copy_from_slice(&[p[2],p[1],p[0],p[3]]),
            Fmt::RGBA16|Fmt::RGBA16F=>{
                for (i,v) in p.into_iter().enumerate(){
                    let x=if fmt==Fmt::RGBA16 {v as u16*257}
                        else if i==3 {half_bits(v as f32/255.)}
                        else {half_bits(inverse(v,false))};
                    dst[i*2..i*2+2].copy_from_slice(&x.to_le_bytes());
                }
            }
            _=>unreachable!(),
        }
    }
}

fn inverse(v:u8,signed:bool)->f32 {
    let x=if signed {(v as f32-128.)/128.}else{(v as f32/255.).powf(2.2)};
    if x.abs()==1. {x*255.}else{x/(1.-x.abs())}
}

pub fn display(h:u16,signed:bool)->u8{
    let x=half(h);
    if !x.is_finite(){return 0}
    if signed{(128.+128.*x/(1.+x.abs())).round() as u8}
    else{(255.*(x/(1.+x)).powf(1./2.2)).round() as u8}
}

// Mode 11 has two independent RGB endpoints. Match indices against the
// actual interpolated half values. Keep the six calibrated displays separate.
const W:[i32;16]=[0,4,9,13,17,21,26,30,34,38,43,47,51,55,60,64];
fn expanded(q:i32,signed:bool)->i32{
    match (signed,q.abs()){
        (_,0)=>0,(true,511)=>q.signum()*32767,(true,_)=>64*q+32*q.signum(),
        (false,1023)=>65535,(false,_)=>64*q+32,
    }
}
fn finish(v:i32,signed:bool)->u16 {
    let magnitude=(v.abs()*31>>if signed{5}else{6}) as u16;
    if v<0 {0x8000|magnitude}else{magnitude}
}
fn quant(signed:bool)->[i32;256]{
    std::array::from_fn(|i|{
        let goal=half_bits(inverse(i as u8,signed)) & 0x7fff;
        let q=(0..=if signed{511}else{1023})
            .min_by_key(|&q|finish(expanded(q,signed),signed).abs_diff(goal)).unwrap();
        if signed&&i<128 {-q}else{q}
    })
}
fn hdr(p:[[u8;4];16], signed:bool)->[u8;16]{
    static SIGNED:LazyLock<[i32;256]>=LazyLock::new(||quant(true));
    static UNSIGNED:LazyLock<[i32;256]>=LazyLock::new(||quant(false));
    let lut=if signed{&SIGNED}else{&UNSIGNED};
    let error=|a:[u8;4],b:[u8;4]|(0..3).map(|c|(a[c] as i32-b[c] as i32).pow(2)).sum::<i32>();
    let far=|a|*p.iter().max_by_key(|&&b|error(a,b)).unwrap();
    let a=far(p[0]);
    let mut ends=[a,far(a)].map(|e|[0,1,2].map(|c|lut[e[c] as usize]));
    let [start,end]=ends.map(|e|e.map(|q|expanded(q,signed)));
    let palette=W.map(|t|{
        let mut entry=[255;4];
        for c in 0..3 {
            let v=(start[c]*(64-t)+end[c]*t+32)>>6;
            entry[c]=display(finish(v,signed),signed);
        }
        entry
    });
    let mut index=p.map(|v|(0..16).min_by_key(|&i|error(v,palette[i])).unwrap());
    if index[0]>=8 {ends.swap(0,1);index=index.map(|i|15-i)}
    let mut bits=3u128;
    for (i,q) in ends.into_iter().flatten().enumerate(){bits|=((q&1023) as u128)<<(5+i*10)}
    for (i,j) in index.into_iter().enumerate(){bits|=(j as u128)<<(if i==0{65}else{64+i*4})}
    bits.to_le_bytes()
}

pub fn block(fmt:Fmt,p:[[u8;4];16])->[u8;16]{
    match fmt{
        Fmt::BC2=>{
            let mut b=crate::inks::block(Fmt::BC3,p);
            for i in 0..8 {b[i]=((p[i*2][3] as u16+8)/17) as u8 | ((((p[i*2+1][3] as u16+8)/17) as u8)<<4)}
            b
        },
        Fmt::BC4|Fmt::BC5=>{
            let mut b=[0;16];
            for c in 0..fmt.bytes()/8 {
                let channel=crate::encode::bc3([0;3],p.map(|v|v[c]));
                b[c*8..c*8+8].copy_from_slice(&channel[..8]);
            }
            b
        },
        Fmt::BC6H|Fmt::BC6HS=>hdr(p,fmt==Fmt::BC6HS),
        _=>crate::inks::block(fmt,p),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn finite_half_values_roundtrip(){
        for h in 0..0x7c00 {for s in [0,0x8000] {assert_eq!(half_bits(half(h|s)),h|s)}}
    }
    #[test]
    fn signed_and_unsigned_hdr_endpoints(){
        for signed in [false,true] {
            for v in 0..=255 {
                let px=std::array::from_fn(|i|if i%2==0{[v,0,255,255]}else{[255-v,255,0,255]});
                let mut decoded=[[0;3];16];
                crate::bc6h::decode_block(&hdr(px,signed),&mut decoded,signed);
                for (a,b) in px.iter().zip(decoded) {for k in 0..3{assert!(a[k].abs_diff(display(b[k],signed))<=3,"{signed} {v} {a:?} {b:?}")}}
            }
        }
    }
}
