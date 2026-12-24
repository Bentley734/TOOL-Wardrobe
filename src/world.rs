//! Read and stage world texture records and their full mip/slice allocations.
use crate::{sheets::Sheet,channels};
use crate::{Fmt, Pack, Rgba, Tex};
use image::{ImageEncoder, RgbaImage, codecs::png::{CompressionType, FilterType, PngEncoder}};
use rayon::prelude::*;
use std::{fs::{self, File}, io::{BufReader, BufWriter, Write}, path::Path};

fn non_overlapping(t: &Tex) -> bool {
    // The packed tail levels share a tile, but never a pixel or BC block.
    let block = t.fmt.block();
    let levels = &t.chain.levels;
    levels.iter().enumerate().all(|(i,p)| {
        let right = p.ox + p.w.next_multiple_of(block);
        let bottom = p.oy + p.h.next_multiple_of(block);
        p.ox % block == 0 && p.oy % block == 0 && right <= p.pw && bottom <= p.ph
        && levels[..i].iter().all(|q| {
            p.off >= q.off + q.len || q.off >= p.off + p.len
            || (p.off == q.off && p.len == q.len && p.pw == q.pw && p.ph == q.ph
                && (right <= q.ox || bottom <= q.oy || p.ox >= q.ox + q.w || p.oy >= q.oy + q.h))
        })
    })
}

pub(crate) fn eligible(f: &Pack) -> Vec<Option<Tex>> {
    // Check the whole allocation against every neighbouring record, including
    // arrays, cube maps or unsupported materials that the UI does not list.
    let mut starts: Vec<_> = f.records().chunks_exact(16).enumerate().map(|(i,r)| {
        let page = u32::from_le_bytes(r[8..12].try_into().unwrap()) & 0x1fffff;
        ((page as usize) << 12, i)
    }).collect();
    starts.sort_unstable();
    let mut result: Vec<_> = (0..starts.len()).map(|_| None).collect();
    let mut prev_end = 0;
    for (j,&(start,id)) in starts.iter().enumerate() {
        let Some(t) = Tex::parse(f,id,true) else { continue };
        let Some(sheet) = Sheet::new(f,id,&t) else {continue};
        let overlaps = start < prev_end || j > 0 && starts[j-1].0 == start;
        let end = start + sheet.size;
        prev_end = prev_end.max(end);
        if overlaps || starts.get(j+1).is_some_and(|&(next,_)| end > next)
            || !f.world_readable(start,end) || !non_overlapping(&t) { continue; }
        result[id] = Some(t);
    }
    result
}

fn texture(textures: &[Option<Tex>], id: usize) -> &Tex {
    textures.get(id).and_then(Option::as_ref).unwrap_or_else(|| panic!("Unsupported texture {id}"))
}

fn png(path: &Path, im: Rgba) {
    let file = File::create_new(path).unwrap_or_else(|e| panic!("Cannot create {}: {e}",path.display()));
    let mut out = BufWriter::new(file);
    PngEncoder::new_with_quality(&mut out,CompressionType::Fast,FilterType::Adaptive)
        .write_image(&im.px,im.w as u32, im.h as u32,image::ExtendedColorType::Rgba8).unwrap();
    out.flush().unwrap();
}

// Invert a single tile's existing decoder, then repeat its offsets for every
// tile. The lookup is bounded by 64 KiB, regardless of the texture size.
fn tile_offsets(t: &Tex) -> (usize,usize,Vec<usize>) {
    let bytes = t.fmt.bytes();
    let (tw,th) = crate::tile::tile_elems(t.tile.pattern(bytes));
    // Encode each byte of the 16-bit tile offset separately. A mask
    // texel may be only one byte wide even on a 64 KiB tile.
    let mut offsets = vec![0;tw*th];
    for shift in [0,8] {
        let mut labels = vec![0;tw*th*bytes];
        for i in 0..tw*th {labels[i*bytes]=((i*bytes)>>shift) as u8}
        let decoded=crate::tile::untile(&labels,bytes,tw,th,t.tile);
        for (i,v) in offsets.iter_mut().enumerate(){*v|=(decoded[i*bytes] as usize)<<shift}
    }
    (tw,th,offsets)
}

// Box-filter the exact mip dimensions. Average by coverage to avoid dark
// fringes around transparent artwork. Preserve RGB under fully clear areas.
fn smaller(src: &RgbaImage, w:u32, h:u32) -> RgbaImage {
    let (sw,sh)=src.dimensions();
    RgbaImage::from_fn(w,h,|x,y|{
        let mut weighted=[0;3];
        let mut sums=[0;4];
        let mut n=0;
        for row in y*sh/h..(y+1)*sh/h {
            for col in x*sw/w..(x+1)*sw/w {
                let p=src.get_pixel(col,row).0.map(u32::from);
                for i in 0..3 {
                    weighted[i]+=p[i]*p[3];
                    sums[i]+=p[i];
                }
                sums[3]+=p[3];
                n+=1;
            }
        }
        image::Rgba(std::array::from_fn(|i|{
            if i==3 || sums[3]==0 { ((sums[i]+n/2)/n) as u8 }
            else { ((weighted[i]+sums[3]/2)/sums[3]) as u8 }
        }))
    })
}

// Preserve existing BC blocks, including hand-authored mips, outside an overlay.
// Propagate only changed footprints using the same box extents as smaller().
fn smaller_mask(mask: &[bool], sw:usize, sh:usize, w:usize, h:usize) -> Vec<bool> {
    let mut next=vec![false;w*h];
    for y in 0..h {
        for x in 0..w {
            next[y*w+x]=(y*sh/h..(y+1)*sh/h).any(|row|{
                mask[row*sw+x*sw/w..row*sw+(x+1)*sw/w].contains(&true)
            });
        }
    }
    next
}

pub(crate) fn encode(t:&Tex,data:&mut [u8],im:RgbaImage,previous:&[u8]){
    encode_range(t,data,im,previous,channels::Range(0.,1.))
}

pub(crate) fn encode_range(t:&Tex, data:&mut [u8], mut im:RgbaImage, previous:&[u8], range:channels::Range) {
    let (tw,th,lut)=tile_offsets(t);
    let block=t.fmt.block();
    let bytes=t.fmt.bytes();
    let p=t.chain.levels[0];
    assert_eq!(im.dimensions(),(p.w as u32,p.h as u32),"Expected a full {} × {} PNG",p.w,p.h);
    assert_eq!(previous.len(),im.len());
    if matches!(t.fmt,Fmt::BC6H|Fmt::BC6HS) {
        // A BC6H screen emits RGB only. Match the editor's black backing
        // even for a source PNG supplied directly to the command line.
        for p in im.pixels_mut() {
            let alpha=p[3] as u16;
            for c in &mut p.0[..3] { *c=((*c as u16*alpha+127)/255) as u8; }
            p[3]=255;
        }
    }
    let mut changed:Vec<_>=previous.chunks_exact(4).zip(im.pixels())
        .map(|(old,new)|old!=new.0).collect();
    for (level,l) in t.chain.levels.iter().enumerate() {
        if level>0 {
            changed=smaller_mask(&changed,im.width() as usize,im.height() as usize,l.w,l.h);
            im=smaller(&im,l.w as u32,l.h as u32);
        }
        let tiles_per_row = l.pw/block/tw;
        let chunk=&mut data[l.off..l.off+l.len];
        for y in (0..l.h).step_by(block) {
            for x in (0..l.w).step_by(block) {
                if !(y..(y+block).min(l.h)).any(|row|
                    changed[row*l.w+x..row*l.w+(x+block).min(l.w)].contains(&true)
                ) { continue; }
                let tx=(x+l.ox)/block;
                let ty=(y+l.oy)/block;
                let tile_index=ty/th*tiles_per_row+tx/tw;
                let at=tile_index*tw*th*bytes+lut[ty%th*tw+tx%tw];
                let dst=&mut chunk[at..at+bytes];
                if block==1 {
                    range.pixel(t.fmt,dst,im.get_pixel(x as u32,y as u32).0);
                } else {
                    // Clamp partial edge blocks and mip tails smaller than 4x4.
                    let pixels=std::array::from_fn(|i|{
                        let u=(x+i%4).min(l.w-1);
                        let v=(y+i/4).min(l.h-1);
                        im.get_pixel(u as u32,v as u32).0
                    });
                    let encoded=match t.menu {
                        Some(menu)=>menu.block(pixels),
                        None=>channels::block(t.fmt,pixels),
                    };
                    dst.copy_from_slice(&encoded[..bytes]);
                }
            }
        }
    }
}

// A local mod backup stores only the original encoded page, including its
// mips and slices. This lets us restore one edit without rolling back a
// different mod in the same archive or recompressing a decoded PNG.
fn backup_header(f:&Pack,t:&Tex,id:usize)->Vec<u8>{
    let mut bytes=b"VLSHEET1".to_vec();
    for n in [id as u64, f.texture_key(id).unwrap_or_default(), t.start as u64, f.records().len() as u64]{
        bytes.extend_from_slice(&n.to_le_bytes());
    }
    bytes
}
fn stage(f:&Pack,t:&Tex,id:usize,out:&Path,source:&Path,mode:&str) {
    let sheet=Sheet::new(f,id,t).unwrap();
    let data = if mode=="world-reinstate" {
        let header=backup_header(f,t,id);
        assert_eq!(fs::metadata(source).unwrap().len(),(header.len()+sheet.size) as u64,"Wrong backup size");
        let bytes=fs::read(source).unwrap();
        assert!(bytes.starts_with(&header),"Backup does not match this texture");
        bytes[header.len()..].to_vec()
    } else if mode=="world-restore" {
        let stock=Pack::open(source);
        assert!(stock.records()==f.records(),"Original texture catalog does not match this pack");
        assert_eq!(stock.texture_key(id), f.texture_key(id), "Texture key changed");
        assert!(stock.world_readable(t.start,t.start+sheet.size),"Cannot read original texture");
        stock.read(t.start,sheet.size)
    } else {
        let mut reader=image::ImageReader::with_format(BufReader::new(File::open(source).unwrap()),image::ImageFormat::Png);
        let mut limits=image::Limits::default();
        limits.max_image_width=Some(sheet.width as u32);
        limits.max_image_height=Some(sheet.height as u32);
        reader.limits(limits);
        let im=reader.decode().expect("Expected a full-size PNG").into_rgba8();
        let mut data=f.read(t.start,sheet.size);
        sheet.replace(t,&mut data,im);
        data
    };
    // save_batch exclusively creates the output, then verifies all changed
    // blocks and byte-compares unrelated ranges against the input.
    let edits=[(t.start,data)];
    f.save_batch(out,&edits);
    let saved=Pack::open(out);
    assert!(saved.records()==f.records(),"Texture catalog changed");
    let actual=saved.read(t.start,sheet.size);
    assert!(actual==edits[0].1,"Saved texture differs from staged bytes");
    for (level,l) in t.chain.levels.iter().enumerate() {
        let decoded=sheet.read(t,&actual,level);
        let top=t.chain.levels[0];
        assert_eq!((decoded.w,decoded.h),(l.w*(sheet.width/top.w),l.h*(sheet.height/top.h)),"Cannot verify texture {id}, mip {level}");
    }
}

pub fn run(args: &[String]) {
    let f = Pack::open(Path::new(&args[2]));
    let out = Path::new(&args[3]);
    let textures = eligible(&f);
    match args[1].as_str() {
        "world-list" | "world-audit" => {
            let audit=args[1]=="world-audit";
            if audit { f.verify_chunks(); }
            let mut file = BufWriter::new(File::create_new(out).expect("Cannot create world texture list"));
            if args.get(4).is_some_and(|arg|arg=="--totals") { writeln!(file,"records\t{}",textures.len()).unwrap(); }
            for (id,t) in textures.iter().enumerate() {
                let Some(t) = t else {
                    if audit {writeln!(file,"{id}\tSKIPPED").unwrap();}
                    continue
                };
                let sheet=Sheet::new(&f,id,t).unwrap();
                let desc=if sheet.flat(){String::new()}else{format!("\t{}",sheet.description())};
                writeln!(file,"{id}\t{}\t{}\t{}\t{}{}",sheet.width,sheet.height,t.dx,t.chain.levels.len(),desc).unwrap();
            }
            file.flush().unwrap();
        }
        "world-thumbs" => {
            fs::create_dir_all(out).unwrap();
            let mut ids: Vec<usize> = args[4].split(',').map(|id|id.parse().unwrap()).collect();
            ids.sort_unstable();
            ids.dedup();
            ids.par_iter().for_each(|&id| {
                let path = out.join(format!("{id}.png"));
                if !path.exists() { let t=texture(&textures,id);png(&path,Sheet::new(&f,id,t).unwrap().preview(t,&f,160)); }
            });
        }
        "world-read" => {
            let id=args[4].parse().unwrap();
            let t=texture(&textures,id);
            let sheet=Sheet::new(&f,id,t).unwrap();
            png(out,sheet.read(t,&f.read(t.start,sheet.size),0));
        }
        "world-snapshot" => {
            let id=args[4].parse().unwrap();
            let t=texture(&textures,id);
            let sheet=Sheet::new(&f,id,t).unwrap();
            let mut file=File::options().write(true).create_new(true).open(out).unwrap();
            file.write_all(&backup_header(&f,t,id)).unwrap();
            file.write_all(&f.read(t.start,sheet.size)).unwrap();
            file.sync_all().unwrap();
        }
        "world-build" | "world-restore" | "world-reinstate" => {
            let id=args[4].parse().unwrap();
            stage(&f,texture(&textures,id),id,out,Path::new(&args[5]),&args[1]);
        }
        _ => unreachable!(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{Tile, bcn, layout};

    fn sample(fmt: Fmt, tile: Tile) -> Tex {
        let chain = layout::chain(fmt, tile, 521, 123, 10).unwrap();
        Tex { fmt, tile, chain, dx: 0, start: 0, menu: None }
    }

    #[test]
    fn world_levels_round_trip_including_odd_edges_and_one_pixel_tail() {
        let formats = [Fmt::BC1, Fmt::BC3, Fmt::BC7, Fmt::RGBA8, Fmt::BGRA8];
        for tile in [Tile::T4K, Tile::T64K] {
            for fmt in formats {
                let t = sample(fmt, tile);
                assert!(non_overlapping(&t));
                let mut img = RgbaImage::from_fn(521, 123, |x, y| {
                    image::Rgba([(x*220/521) as u8, (y*180/123) as u8, 168, 255])
                });
                let mut a = vec![0u8; t.chain.size];
                let mut b = vec![0x55; t.chain.size];
                let blank=vec![0;img.len()];
                encode(&t, &mut a, img.clone(), &blank);
                encode(&t, &mut b, img.clone(), &blank);
                let mut written = 0;
                for (i,l) in t.chain.levels.iter().enumerate() {
                    if i > 0 { img = smaller(&img, l.w as u32, l.h as u32); }
                    let linear = bcn::linear(&a[l.off..l.off+l.len], fmt, l.pw, l.ph, tile).unwrap();
                    let decoded = bcn::decode_linear(&linear, fmt, l.pw, l.ph).unwrap()
                        .crop_at(l.ox, l.oy, l.w, l.h);
                    if fmt.block() == 1 {
                        assert_eq!(&decoded.px, img.as_raw());
                    } else {
                        for (got, expected) in decoded.px.chunks_exact(4).zip(img.pixels()) {
                            assert_eq!(got[3], 255);
                            assert!(got[2].abs_diff(168) < 8);
                            if i == 0 {
                                assert!(got[0].abs_diff(expected[0]) < 12);
                                assert!(got[1].abs_diff(expected[1]) < 12);
                            }
                        }
                    }
                    written += l.w.div_ceil(fmt.block()) * l.h.div_ceil(fmt.block()) * fmt.bytes();
                }
                // Anything other than the used pixels or blocks must retain its old padding.
                assert_eq!(a.iter().zip(&b).filter(|(x,y)| x == y).count(), written);
            }
        }
    }

    #[test]
    fn tiny_overlay_only_touches_one_block_per_mip() {
        let t = sample(Fmt::BC7, Tile::T4K);
        let mut data = vec![0x55; t.chain.size];
        let mut img = RgbaImage::new(521,123);
        let blank=img.as_raw().clone();
        encode(&t, &mut data, img.clone(), &blank);
        assert!(data.iter().all(|&x|x==0x55));
        img.put_pixel(520,122,image::Rgba([255,128,0,255]));
        encode(&t, &mut data, img, &blank);
        assert_eq!(data.chunks_exact(16).filter(|b|**b!=[0x55;16]).count(),10);
    }

    #[test]
    fn reject_aliased_mip_tail() {
        let mut t = sample(Fmt::BC1, Tile::T4K);
        t.chain.levels[9] = t.chain.levels[8];
        assert!(!non_overlapping(&t));
    }

    #[test]
    #[should_panic(expected="Expected a full")]
    fn reject_wrong_world_image_dimensions() {
        let t = sample(Fmt::BC7, Tile::T64K);
        encode(&t, &mut vec![0; t.chain.size], RgbaImage::new(520,123), &[]);
    }

    #[test]
    fn downsample_accounts_for_odd_edges_and_alpha() {
        let mut img = RgbaImage::new(3,1);
        img.put_pixel(2,0,image::Rgba([140,24,60,255]));
        assert_eq!(smaller(&img,1,1).get_pixel(0,0).0, [140,24,60,85]);
    }
}
