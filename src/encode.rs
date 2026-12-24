//! Single 4×4 logo blocks. Both masks are in row-major texel order.

/// BC7 mode 6 uses one pair of RGBA endpoints and a shared index per texel.
pub fn bc7(low: [u8; 4], high: [u8; 4], coverage: [u8; 16]) -> [u8; 16] {
    // Four-bit BC7 weights are measured in 64ths and are not equally spaced.
    const WEIGHTS: [u16; 16] = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];
    let mut indices = coverage.map(|c| {
        (0..16).min_by_key(|&i| (WEIGHTS[i] * 255).abs_diff(u16::from(c) * 64)).unwrap()
    });
    // The anchor at texel zero has only three bits. Reverse the entire
    // palette when its index would need the omitted high bit.
    let mut endpoints = [low, high];
    if indices[0] >= 8 {
        endpoints.swap(0, 1);
        indices = indices.map(|i| 15 - i);
    }

    let mut bits = 1u128 << 6;
    for (side, rgba) in endpoints.iter().enumerate() {
        // Each endpoint has a single low bit for all four channels. Preserve
        // alpha exactly, keeping transparent and opaque texels at their limits.
        for (ch, &value) in rgba.iter().enumerate() {
            bits |= u128::from(value >> 1) << (7 + 14 * ch + 7 * side);
        }
        bits |= u128::from(rgba[3] & 1) << (63 + side);
    }
    bits |= (indices[0] as u128) << 65;
    for (i, &index) in indices.iter().enumerate().skip(1) {
        bits |= (index as u128) << (64 + 4 * i);
    }
    bits.to_le_bytes()
}

/// BC3 uses independent alpha and color blocks. Keep the ink color even
/// where coverage is zero, so bilinear filtering doesn't add a dark fringe.
pub fn bc3(rgb: [u8; 3], alpha: [u8; 16]) -> [u8; 16] {
    let quantize = |v: u8, max: u16| (u16::from(v) * max + 127) / 255;
    let color = (quantize(rgb[0], 31) << 11) | (quantize(rgb[1], 63) << 5) | quantize(rgb[2], 31);
    let mut block = [0u8; 16];
    block[8..10].copy_from_slice(&color.to_le_bytes());
    block[10..12].copy_from_slice(&color.to_le_bytes());

    let min = *alpha.iter().min().unwrap();
    let max = *alpha.iter().max().unwrap();
    let (error, mut bits) = alpha_block(max, min, &alpha);
    // The second palette format has six adjustable levels plus exact 0 and
    // 255. It is useful around the antialiased edges of opaque lettering.
    if error > 0 && (min == 0 || max == 255) {
        let interior = alpha.iter().copied().filter(|&a| a > 0 && a < 255);
        if let (Some(lo), Some(hi)) = (interior.clone().min(), interior.max()) {
            let alternative = alpha_block(lo, hi, &alpha);
            if alternative.0 < error {
                bits = alternative.1;
            }
        }
    }
    block[..8].copy_from_slice(&bits.to_le_bytes());
    block
}

fn alpha_block(a: u8, b: u8, alpha: &[u8; 16]) -> (u32, u64) {
    let mut palette = [a, b, 0, 0, 0, 0, 0, 255];
    let steps = if a > b { 7 } else { 5 };
    for i in 1..steps {
        palette[1 + i] = (((steps - i) * a as usize + i * b as usize) / steps) as u8;
    }
    let mut bits = u64::from(a) | (u64::from(b) << 8);
    let mut error = 0;
    for (i, &value) in alpha.iter().enumerate() {
        let idx = (0..8).min_by_key(|&j| value.abs_diff(palette[j])).unwrap();
        bits |= (idx as u64) << (16 + i * 3);
        error += u32::from(value.abs_diff(palette[idx])).pow(2);
    }
    (error, bits)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::bcn::{decode_linear, Fmt};

    #[test]
    fn bc7_ramp_in_both_anchor_directions() {
        let lo = [0, 196, 88, 0];
        let hi = [255, 55, 183, 255];
        let ramp = std::array::from_fn(|i| (i * 17) as u8);
        for mask in [ramp, ramp.map(|x| 255 - x)] {
            let block = bc7(lo, hi, mask);
            assert_eq!(block[0] & 127, 64);
            let decoded = decode_linear(&block, Fmt::BC7, 4, 4).unwrap();
            for (texel, c) in decoded.px.chunks_exact(4).zip(mask) {
                for ch in 0..4 {
                    let target = (lo[ch] as u32 * (255 - c as u32) + hi[ch] as u32 * c as u32 + 127) / 255;
                    assert!(texel[ch].abs_diff(target as u8) <= 2);
                }
            }
        }
    }

    #[test]
    fn bc7_opaque_black_and_transparent_white_keep_alpha() {
        let mask = std::array::from_fn(|i| if i % 2 == 0 { 255 } else { 0 });
        let block = bc7([255, 255, 255, 0], [0, 0, 0, 255], mask);
        let decoded = decode_linear(&block, Fmt::BC7, 4, 4).unwrap();
        for (texel, c) in decoded.px.chunks_exact(4).zip(mask) {
            assert_eq!(texel[3], c);
            assert!(texel[0].abs_diff(255 - c) <= 1);
        }
    }

    #[test]
    fn bc3_solid_ink_and_alpha_palettes() {
        let rgb = [238, 131, 45];
        for mask in [
            [0; 16], [255; 16], [137; 16],
            [0, 38, 201, 255, 38, 0, 0, 201, 0, 255, 38, 201, 0, 0, 255, 201],
            std::array::from_fn(|i| [255, 0, 218, 182, 145, 109, 72, 36][i % 8]),
        ] {
            let decoded = decode_linear(&bc3(rgb, mask), Fmt::BC3, 4, 4).unwrap();
            for (texel, a) in decoded.px.chunks_exact(4).zip(mask) {
                for ch in 0..3 {
                    assert!(texel[ch].abs_diff(rgb[ch]) <= 4);
                }
                assert_eq!(texel[3], a);
            }
        }
    }
}
