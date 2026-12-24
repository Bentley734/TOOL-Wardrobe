//! Row-major 4×4 blocks of straight-alpha artwork.
use crate::{bcn::Fmt, encode};

type Pixel = [u8; 4];

pub fn block(fmt: Fmt, pixels: [Pixel; 16]) -> [u8; 16] {
    let alpha = pixels.map(|p| p[3]);
    let lo = *alpha.iter().min().unwrap();
    let hi = *alpha.iter().max().unwrap();
    let cutoff = if fmt == Fmt::BC1 { 128 } else { 1 };
    if hi < cutoff && (fmt == Fmt::BC1 || pixels == [[0; 4]; 16]) {
        let mut blank = [0; 16];
        match fmt {
            Fmt::BC1 => blank[4..8].fill(255), // all indices select transparent black
            Fmt::BC3 => {}
            Fmt::BC7 => blank[0] = 64, // mode 6 with both endpoints zero
            _ => panic!("unsupported ink format {fmt:?}"),
        }
        return blank;
    }

    // Ignore the matte behind the artwork when finding endpoints. Retain
    // supplied bleed colors on entirely transparent BC3 and BC7 blocks.
    let visible = || pixels.iter().copied().filter(move |p| hi == 0 || p[3] >= cutoff);
    let farthest = |p| visible().max_by_key(|&q| dot(p, q, q)).unwrap();
    let a = farthest(visible().next().unwrap());
    let b = farthest(a);
    let span = dot(a, b, b);
    let project = |p| (dot(a, b, p).clamp(0, span) * 255 + span / 2) / span.max(1);

    if fmt == Fmt::BC7 {
        // Pure logo inks need independent alpha. Mode 6 shares the low
        // endpoint bit with RGB and turns black (0) into charcoal (1).
        if span==0 && (a[..3]==[0;3] || a[..3]==[255;3]) {
            let mut bits=1u128<<5;
            if a[0]==255 { bits|=((1u128<<42)-1)<<8; }
            let mut indices=0u32;
            for (j,v) in alpha.into_iter().enumerate() {
                let k=(((v-lo) as u32*3+(hi-lo) as u32/2)/(hi-lo).max(1) as u32).min(3);
                indices|=k<<(j*2);
            }
            let (first,last)=if indices&2!=0 {indices=!indices;(hi,lo)}else{(lo,hi)};
            bits|=u128::from(first)<<50|u128::from(last)<<58;
            bits|=u128::from((indices&1)|((indices>>1)&!1))<<97;
            return bits.to_le_bytes();
        }
        // Mode 6 has one index for RGBA. Keep coverage exact at clear and
        // opaque edges. On opaque gradients use the full range of RGB.
        if lo != hi && (lo == 0 || hi - lo > 10 || span <= 100) {
            let (left, right) = if span == 0 {
                let [r, g, b, _] = a;
                ([r, g, b, lo], [r, g, b, hi])
            } else {
                fit_edge(&pixels, lo, hi)
            };
            let d = u16::from(hi - lo);
            let coverage = alpha.map(|x| ((u16::from(x - lo) * 255 + d / 2) / d) as u8);
            let shared = encode::bc7(left, right, coverage);
            if span >= 24 * 24 && hi >= 24 {
                return choose_edge(&pixels, shared, lo, hi, a, b);
            }
            return shared;
        }
        return encode::bc7(a, b, pixels.map(|p| project(p) as u8));
    }

    let cutout = fmt == Fmt::BC1 && lo < cutoff;
    let (mut out, offset) = match fmt {
        Fmt::BC1 => ([0; 16], 0),
        Fmt::BC3 => (encode::bc3([a[0], a[1], a[2]], alpha), 8),
        _ => panic!("unsupported ink format {fmt:?}"),
    };
    if fmt == Fmt::BC3 && span == 0 {
        return out;
    }
    // BC1 reserves index 3 for transparency when color0 <= color1.
    let (mut c0, mut c1) = (rgb565(a), rgb565(b));
    let flip = (c0 > c1) == cutout;
    if flip {
        std::mem::swap(&mut c0, &mut c1);
    }
    let mut indices = 0u32;
    for (i, &p) in pixels.iter().enumerate() {
        let idx: u32 = if cutout && p[3] < cutoff {
            3
        } else if c0 == c1 {
            0
        } else {
            // Extend the nearest foreground color through the transparent
            // part of a BC3 edge to avoid a dark bilinear filtering fringe.
            let source = if p[3] == 0 && hi > 0 { nearest(&pixels, i) } else { p };
            let t = project(source);
            let t = (if flip { 255 - t } else { t }) as usize;
            if cutout { [0, 2, 1][(2 * t + 127) / 255] }
            else { [0, 2, 3, 1][(3 * t + 127) / 255] }
        };
        indices |= idx << (2 * i);
    }
    out[offset..offset + 2].copy_from_slice(&c0.to_le_bytes());
    out[offset + 2..offset + 4].copy_from_slice(&c1.to_le_bytes());
    out[offset + 4..offset + 8].copy_from_slice(&indices.to_le_bytes());
    out
}

fn nearest(pixels: &[Pixel; 16], i: usize) -> Pixel {
    *pixels.iter().enumerate().filter(|(_, q)| q[3] > 0)
        .min_by_key(|&(j, _)| (i % 4).abs_diff(j % 4).pow(2) + (i / 4).abs_diff(j / 4).pow(2))
        .unwrap().1
}

// Compare decoded mode 6 with mode 5's independent RGB and alpha palettes.
// Coverage counts four times as much as an opaque color channel. Weight RGB
// by squared opacity, matching its contribution after compositing.
fn choose_edge(pixels: &[Pixel; 16], shared: [u8; 16], mut lo: u8, mut hi: u8,
               mut a: Pixel, mut b: Pixel) -> [u8; 16] {
    const WEIGHTS: [u16; 4] = [0, 21, 43, 64];
    const ALPHA: u32 = 4 * 255;
    let mix = |x: u8, y: u8, w: u16| {
        ((u16::from(x) * (64 - w) + u16::from(y) * w + 32) >> 6) as u8
    };
    let weight = |p: Pixel| (u32::from(p[3]).pow(2) + 127) / 255;
    let mut actual = [0u32; 16];
    texture2ddecoder::decode_bc7_block(&shared, &mut actual);
    let mut baseline = 0u32;
    let mut error = 0u32;
    let mut alpha = 0u32;
    let levels = WEIGHTS.map(|w| mix(lo, hi, w));
    for (i, &p) in pixels.iter().enumerate() {
        let [blue, green, red, opacity] = actual[i].to_le_bytes();
        let q = [red, green, blue, opacity];
        baseline += weight(p) * dot(p, q, q) as u32 + ALPHA * u32::from(p[3].abs_diff(opacity)).pow(2);
        let k = (0..4).min_by_key(|&k| p[3].abs_diff(levels[k])).unwrap();
        error += ALPHA * u32::from(p[3].abs_diff(levels[k])).pow(2);
        alpha |= (k as u32) << (i * 2);
    }
    if error >= baseline { return shared; }

    // Tiny alpha values amplify rounding noise when unpremultiplying.
    // Don't waste either endpoint on these outliers.
    if a[3].min(b[3]) < hi / 8 {
        let visible = || pixels.iter().copied().filter(move |p| p[3] >= hi / 8);
        let farthest = |p| visible().max_by_key(|&q| dot(p, q, q)).unwrap();
        a = farthest(visible().next().unwrap());
        b = farthest(a);
    }
    // RGB endpoints have seven bits. Expand by replicating the high bit.
    let expand = |x: u8| (x & 0xfe) | (x >> 7);
    let palette: [Pixel; 4] = WEIGHTS.map(|w| {
        std::array::from_fn(|c| mix(expand(a[c]), expand(b[c]), w))
    });
    let mut color = 0u32;
    for (i, &p) in pixels.iter().enumerate() {
        let source = if p[3] == 0 { nearest(pixels, i) } else { p };
        let (dist, k) = palette.iter().enumerate()
            .map(|(k, &q)| (dot(source, q, q) as u32, k)).min().unwrap();
        error += weight(p) * dist;
        if error >= baseline { return shared; }
        color |= (k as u32) << (i * 2);
    }

    // The two index streams each omit the high bit of texel zero.
    // Reverse each palette independently before removing that bit.
    if color & 2 != 0 {
        std::mem::swap(&mut a, &mut b);
        color = !color;
    }
    if alpha & 2 != 0 {
        std::mem::swap(&mut lo, &mut hi);
        alpha = !alpha;
    }
    let indices = |x: u32| u128::from((x & 1) | ((x >> 1) & !1));
    let mut bits = 1u128 << 5; // mode 5, rotation zero
    for c in 0..3 {
        bits |= u128::from(a[c] >> 1) << (8 + 14 * c);
        bits |= u128::from(b[c] >> 1) << (15 + 14 * c);
    }
    bits |= u128::from(lo) << 50 | u128::from(hi) << 58;
    bits |= indices(color) << 66 | indices(alpha) << 97;
    bits.to_le_bytes()
}

fn rgb565([r, g, b, _]: Pixel) -> u16 {
    let q = |x: u8, n: u16| (u16::from(x) * n + 127) / 255;
    (q(r, 31) << 11) | (q(g, 63) << 5) | q(b, 31)
}

fn dot(a: Pixel, b: Pixel, p: Pixel) -> i32 {
    (0..3).map(|i| (b[i] as i32 - a[i] as i32) * (p[i] as i32 - a[i] as i32)).sum()
}

// Weighted least-squares fit of straight RGB against alpha. A single
// visible color at a hard edge yields the same color at both endpoints.
fn fit_edge(pixels: &[Pixel; 16], lo: u8, hi: u8) -> (Pixel, Pixel) {
    let (mut w, mut x, mut xx) = (0., 0., 0.);
    let (mut y, mut xy) = ([0.; 3], [0.; 3]);
    for p in pixels {
        let a = f64::from(p[3]);
        w += a;
        x += a * a;
        xx += a * a * a;
        for c in 0..3 {
            y[c] += a * f64::from(p[c]);
            xy[c] += a * a * f64::from(p[c]);
        }
    }
    let endpoint = |alpha: u8| {
        let mut p = [alpha; 4];
        for c in 0..3 {
            let slope = (w * xy[c] - x * y[c]) / (w * xx - x * x).max(1.);
            p[c] = ((y[c] + slope * (w * f64::from(alpha) - x)) / w).round() as u8;
        }
        p
    };
    (endpoint(lo), endpoint(hi))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn decode(fmt: Fmt, src: [Pixel; 16]) -> [Pixel; 16] {
        let bytes = block(fmt, src);
        assert!(bytes[fmt.bytes()..].iter().all(|&x| x == 0));
        let image = crate::bcn::decode_linear(&bytes[..fmt.bytes()], fmt, 4, 4).unwrap();
        std::array::from_fn(|i| image.px[i * 4..][..4].try_into().unwrap())
    }

    #[test]
    fn transparent_and_solid_blocks() {
        for fmt in [Fmt::BC1, Fmt::BC3, Fmt::BC7] {
            assert_eq!(decode(fmt, [[0; 4]; 16]), [[0; 4]; 16]);
            for p in decode(fmt, [[233, 120, 31, 255]; 16]) {
                assert_eq!(p[3], 255);
                assert!(p[0].abs_diff(233) <= 4 && p[1].abs_diff(120) <= 2 && p[2].abs_diff(31) <= 4);
            }
        }
    }

    #[test]
    fn grayscale_and_opposing_color_ramps() {
        for fmt in [Fmt::BC1, Fmt::BC3, Fmt::BC7] {
            for gray in [true, false] {
                let src = std::array::from_fn(|i| {
                    let t = (i % 4 * 85) as u8;
                    [t, if gray { t } else { 255 - t }, t, 255]
                });
                for (p, q) in decode(fmt, src).into_iter().zip(src) {
                    assert_eq!(p[3], 255);
                    for k in 0..3 { assert!(p[k].abs_diff(q[k]) <= 3); }
                }
            }
        }
    }

    #[test]
    fn independent_bc7_color_and_alpha_anchors() {
        for flip in [false, true] {
            // Opposing magenta/green ramps across each row. All four exact
            // opacity steps vary down the columns, independently of RGB.
            let src = std::array::from_fn(|i| {
                let t = [0, 84, 171, 255][i % 4];
                let row = if flip { 3 - i / 4 } else { i / 4 };
                [t, 255 - t, t, [0, 84, 171, 255][row]]
            });
            assert_eq!(block(Fmt::BC7, src)[0], 1 << 5);
            assert_eq!(decode(Fmt::BC7, src), src);
        }
    }

    #[test]
    fn mixed_color_edges() {
        let src = std::array::from_fn(|i| {
            let t = (i * 17) as u8;
            [t, 255 - t, t, t]
        });
        assert_eq!(block(Fmt::BC7, src)[0] & 127, 1 << 6);
        for (p, q) in decode(Fmt::BC7, src).into_iter().zip(src) {
            for k in 0..4 { assert!(p[k].abs_diff(q[k]) <= 3); }
        }
        let src = std::array::from_fn(|i| [[0; 4], [255, 0, 0, 255], [0, 0, 255, 255], [0; 4]][i % 4]);
        assert_eq!(decode(Fmt::BC1, src), src);
        for row in decode(Fmt::BC3, src).chunks_exact(4) {
            assert_eq!(row, &[[255, 0, 0, 0], [255, 0, 0, 255], [0, 0, 255, 255], [0, 0, 255, 0]]);
        }
    }

    #[test]
    fn straight_alpha_edges() {
        let src = std::array::from_fn(|i| if i == 0 { [0; 4] } else { [255, 128, 0, i as u8 * 17] });
        for fmt in [Fmt::BC1, Fmt::BC3, Fmt::BC7] {
            for (p, q) in decode(fmt, src).into_iter().zip(src) {
                if fmt == Fmt::BC1 {
                    assert_eq!(p[3], if q[3] < 128 { 0 } else { 255 });
                    if p[3] == 0 { continue; }
                } else {
                    assert!(p[3].abs_diff(q[3]) <= if fmt == Fmt::BC7 { 2 } else { 19 });
                }
                assert!(p[0] >= 254 && p[1].abs_diff(128) <= 2 && p[2] <= 1);
            }
        }
    }
}
