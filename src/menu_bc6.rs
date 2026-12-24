//! Unsigned BC6H for lit menu panels. Fit RGB in the same display space used
//! by the editor. The caller composites opacity before entering this codec.
use std::{array::from_fn, sync::LazyLock};

const WEIGHT: [u32; 16] = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];
type Color = [u8; 3];
type End = [u16; 3];

pub struct Codec {
    srgb: Vec<u8>,
    quant: [u16; 256],
}

// Match white to the original screen artwork's 99th percentile of max(R,G,B).
// Do not normalize each replacement independently. Dark art must stay dark.
const SCREENS: [(usize,f32); 6] = [
    (4003,3.693), (3188,6.340), (4873,6.445), (1251,7.473), (11228,7.625), (8494,4.023),
];

pub fn codec(id: usize) -> &'static Codec {
    static TABLES: LazyLock<[Codec; 6]> = LazyLock::new(|| SCREENS.map(|(_,w)| Codec::new(w)));
    let i = SCREENS.iter().position(|&(key,_)| key==id).expect("Unsupported menu screen");
    &TABLES[i]
}

// A numerical ID by itself is ambiguous across packs. Do not open arbitrary
// HDR materials as displays or assign a different screen's exposure to them.
pub fn screen(id:usize, hash:u64) -> Option<&'static Codec> {
    let expected = match id {
        4003 => 0x5c24456a4f75e247, 3188 => 0x49da9b5fbb874dad,
        4873 => 0x73131de3f8f6a4f0, 1251 => 0x1ef947b9b5acbfe6,
        11228 => 0xff9c9c569245685f, 8494 => 0xc9b0f60ae0b6b235,
        _ => return None,
    };
    (hash==expected).then(|| codec(id))
}

impl Codec {
    pub fn decode(&self, blocks:&[u8], w:usize, h:usize) -> crate::bcn::Rgba {
        assert!(w%4==0 && h%4==0 && blocks.len()==w*h);
        let mut px=vec![255;w*h*4];
        let mut rgb=[[0;3];16];
        for (i,block) in blocks.chunks_exact(16).enumerate() {
            crate::bc6h::decode_block(block,&mut rgb,false);
            let top=i/(w/4)*4*w + i%(w/4)*4;
            for (j,components) in rgb.iter().enumerate() {
                let at=4*(top+j/4*w+j%4);
                px[at..at+3].copy_from_slice(&components.map(|v|self.display(v)));
            }
        }
        crate::bcn::Rgba { w, h, px }
    }

    fn new(white: f32) -> Self {
        // Positive finite half floats are sorted by their bit pattern.
        // Export, quantization, and the palette search use the same transfer.
        let srgb: Vec<u8> = (0..0x7c00).map(|h| {
            let v = (crate::bcn::half_to_f32(h) / white).min(1.);
            let y = if v <= 0.0031308 { 12.92*v } else { 1.055*v.powf(1./2.4)-0.055 };
            (255.*y+0.5) as u8
        }).collect();
        let value = |q| srgb[((expand(q)*31)>>6) as usize];
        let quant = from_fn(|byte| {
            let hi = (0..1024).find(|&q| value(q) >= byte as u8).unwrap();
            let lo = hi.saturating_sub(1);
            if value(lo).abs_diff(byte as u8) < value(hi).abs_diff(byte as u8) { lo } else { hi }
        });
        Self { srgb, quant }
    }

    pub fn display(&self, half: u16) -> u8 {
        self.srgb.get(half as usize).copied().unwrap_or(0)
    }

    pub fn block(&self, pixels: [[u8; 4]; 16]) -> [u8; 16] {
        encode(pixels, &self.srgb, &self.quant)
    }
}

// BC6H mode 11 stores two untransformed 10-bit RGB endpoints. Interpolation
// happens in unsigned half-float bit space before conversion to linear RGB.
fn expand(q: u16) -> u32 {
    match q { 0 => 0, 1023 => 65535, _ => 64*q as u32 + 32 }
}

fn ramp(a: u16, b: u16, lut: &[u8]) -> [u8; 16] {
    let (x, y) = (expand(a), expand(b));
    WEIGHT.map(|t| {
        let value = (x*(64-t)+y*t+32)>>6;
        lut[((value*31)>>6) as usize]
    })
}

fn error(a: Color, b: Color) -> u32 {
    let d = |i: usize| (a[i] as i32-b[i] as i32).unsigned_abs();
    d(0)*d(0)+d(1)*d(1)+d(2)*d(2)
}

fn assign(rgb: &[Color; 16], a: End, b: End, lut: &[u8]) -> (u32, [usize; 16]) {
    let colors = [0,1,2].map(|c| ramp(a[c],b[c],lut));
    let mut sum = 0;
    let indices = rgb.map(|p| {
        let mut best = (u32::MAX, 0);
        for i in 0..16 {
            let e = error(p, [colors[0][i],colors[1][i],colors[2][i]]);
            if e < best.0 { best = (e, i); }
        }
        sum += best.0;
        best.1
    });
    (sum, indices)
}

fn encode(pixels: [[u8; 4]; 16], lut: &[u8], table: &[u16;256]) -> [u8; 16] {
    let rgb = pixels.map(|[r,g,b,_]| [r,g,b]);
    let far = |p| *rgb.iter().max_by_key(|&&q| error(p,q)).unwrap();
    let x = far(rgb[0]);
    let y = far(x);
    let mut a = x.map(|v| table[v as usize]);
    let mut b = y.map(|v| table[v as usize]);
    let (mut score, mut indices) = assign(&rgb,a,b,lut);

    // Refine endpoints with fixed indices and reassign after each pass.
    // Each candidate is evaluated against the actual decoded palette, so
    // neither a fit nor a reassignment can increase the displayed error.
    for step in [32,8,2,1] {
        if score <= 16 { break; }
        for c in 0..3 {
            let loss = |u,v| {
                let channel = ramp(u,v,lut);
                let mut cost = 0u32;
                for i in 0..16 {
                    let d = channel[indices[i]].abs_diff(rgb[i][c]) as u32;
                    cost += d*d;
                }
                cost
            };
            let mut best = loss(a[c],b[c]);
            for delta in [-step,step] {
                let u = a[c].saturating_add_signed(delta).min(table[255]);
                let cost = loss(u,b[c]);
                if cost < best { a[c]=u; best=cost; }
                let v = b[c].saturating_add_signed(delta).min(table[255]);
                let cost = loss(a[c],v);
                if cost < best { b[c]=v; best=cost; }
            }
        }
        (score,indices) = assign(&rgb,a,b,lut);
    }

    // Texel zero has only three bits. Reverse both endpoints and weights
    // if its missing high bit would otherwise be one.
    if indices[0] >= 8 {
        std::mem::swap(&mut a,&mut b);
        indices = indices.map(|i| 15-i);
    }
    let mut bits = 0b00011u128;
    for (k,q) in a.into_iter().chain(b).enumerate() {
        bits |= (q as u128) << (5+10*k);
    }
    bits |= (indices[0] as u128) << 65;
    for (i,k) in indices.into_iter().enumerate().skip(1) {
        bits |= (k as u128) << (64+4*i);
    }
    bits.to_le_bytes()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn roundtrip(codec: &Codec, pixels: [[u8; 4]; 16]) -> [Color;16] {
        let encoded = codec.block(pixels);
        assert_eq!(encoded[0]&31, 3);
        let mut half = [[0;3];16];
        crate::bc6h::decode_block(&encoded,&mut half,false);
        assert!(half.iter().flatten().all(|&h| h<0x7c00));
        half.map(|rgb| rgb.map(|h| codec.display(h)))
    }

    #[test]
    fn solid_colors_and_text() {
        for (id,white) in SCREENS {
            let codec = codec(id);
            let mut result = [[0;3];16];
            crate::bc6h::decode_block(&codec.block([[255;4];16]), &mut result, false);
            let decoded = crate::bcn::half_to_f32(result[0][0]);
            assert!((decoded / white - 1.).abs() < 0.03);
            for v in 0..=255 {
                let p = [v,255-v,v/3,255];
                for q in roundtrip(codec,[p;16]) {
                    assert!((0..3).all(|c| p[c].abs_diff(q[c]) <= 2));
                }
            }
            for start in [0,1] {
                let pixels = from_fn(|i| if i%2 == start {[255;4]} else {[0,0,0,255]});
                assert_eq!(roundtrip(codec,pixels),pixels.map(|[r,g,b,_]| [r,g,b]));
            }
        }
    }

    #[test]
    fn interpolation_matches_decoder() {
        let pixels = from_fn(|i| [40+11*i as u8, 26+8*i as u8, 60+7*i as u8, 255]);
        let rgb = pixels.map(|[r,g,b,_]| [r,g,b]);
        for (id,_) in SCREENS {
            let decoded = roundtrip(codec(id), pixels);
            let sum = (0..16).map(|i| error(rgb[i],decoded[i])).sum::<u32>();
            assert!(sum < 48*8*8, "gradient SSE {sum}");
        }
    }
}
