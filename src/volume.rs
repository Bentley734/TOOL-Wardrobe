//! Single-level Gfx10 4 KiB standard-swizzle volume textures.
//! Addressing checked against SixNG gfx10 at 102a534a and the three local
//! volume allocations. A z slice shares each brick with adjacent slices.

const PAGE: usize = 4096;
const WIDTH: usize = 8;

fn brick_height_and_depth(bytes: usize) -> Option<usize> {
    match bytes {
        2 => Some(16), // R16F
        8 => Some(8),  // RGBA16F
        _ => None,
    }
}

/// Complete allocation including edge padding and unused z slices.
pub fn size(w: usize, h: usize, d: usize, bytes: usize) -> Option<usize> {
    if w == 0 || h == 0 || d == 0 {
        return None;
    }
    let side = brick_height_and_depth(bytes)?;
    w.div_ceil(WIDTH)
        .checked_mul(h.div_ceil(side))?
        .checked_mul(d.div_ceil(side))?
        .checked_mul(PAGE)
}

/// Interleave a coordinate's low three bits with room for two other axes.
fn spread(v: usize) -> usize {
    (v & 1) | ((v & 2) << 2) | ((v & 4) << 4)
}

/// Byte address of an in-range voxel in a volume validated by size().
pub fn offset(x: usize, y: usize, z: usize, w: usize, h: usize, bytes: usize) -> usize {
    debug_assert!(x < w && y < h);
    let side = brick_height_and_depth(bytes).expect("Unsupported volume element size");
    let row = (z / side) * h.div_ceil(side) + y / side;
    let page = row * w.div_ceil(WIDTH) + x / WIDTH;
    let (x, y, z) = (x % WIDTH, y % side, z % side);

    // The first octet follows X,Z,Y for both formats. Half-float scalar
    // bricks rotate the remaining bit planes to Z,Y,X.
    let low = (x & 1) | ((z & 1) << 1) | ((y & 1) << 2);
    let (a, b, c) = if bytes == 2 { (z, y, x) } else { (x, z, y) };
    let high = spread(a >> 1) | (spread(b >> 1) << 1) | (spread(c >> 1) << 2);
    page * PAGE + (low | (high << 3)) * bytes
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn volume_allocations_and_unused_slices() {
        for (w, h, d, bytes, len) in [
            (32, 64, 32, 8, 524_288),
            (32, 32, 32, 8, 262_144),
            (256, 32, 8, 2, 262_144),
        ] {
            assert_eq!(size(w, h, d, bytes), Some(len));
            let mut seen = vec![false; len / bytes];
            for z in 0..len / (w * h * bytes) {
                for y in 0..h {
                    for x in 0..w {
                        let at = offset(x, y, z, w, h, bytes);
                        assert_eq!(at % bytes, 0);
                        assert!(!seen[at / bytes]);
                        seen[at / bytes] = true;
                    }
                }
            }
            assert!(seen.into_iter().all(|v| v));
        }
        assert_eq!(size(0, 1, 1, 2), None);
        assert_eq!(size(2, 1, 1, 4), None);
        assert_eq!(size(usize::MAX, 1, 1, 8), None);
    }

    #[test]
    fn volume_axis_order_and_page_steps() {
        for (bytes, x2, y2, z2, side) in [(2, 64, 32, 16, 16), (8, 64, 256, 128, 8)] {
            let at = |x, y, z| offset(x, y, z, 32, 32, bytes);
            assert_eq!([at(2, 0, 0), at(0, 2, 0), at(0, 0, 2)], [x2, y2, z2]);
            assert_eq!(at(7, side - 1, side - 1), PAGE - bytes);
            assert_eq!(at(8, 0, 0), PAGE);
            assert_eq!(at(0, side, 0), 4 * PAGE);
            assert_eq!(at(0, 0, side), 4 * (32 / side) * PAGE);
        }
    }
}
