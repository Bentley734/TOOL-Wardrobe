//! CLI for the local print editor. Live packs are read-only. Only the
//! separate installer can put verified staged files into the game.
use super::*;
use std::io::BufReader;

const PLAN: &str = "Two-Marks/mix.txt";
const OUTFITS: &str = "Editor/Outfits.txt";

// The editor can also change original employee/NPC prints. Keep the
// standalone collection plan and restore set unchanged.
fn prints()->Vec<Row>{
    let mut all=rows(PLAN);
    let outfits=rows(OUTFITS);
    let mut seen:HashSet<_>=all.iter().map(|r|(r[0],r[1])).collect();
    assert!(outfits.iter().all(|r|r[9]==0&&seen.insert((r[0],r[1]))));
    all.extend(outfits);
    all
}

// These records have no curated print rectangle. Keep all channels,
// coordinates and format bits intact. Never treat them as printable masks.
const PAGE: usize = 65535;
const SUPPLEMENT: &str = "decorations-v1.txt";
fn raw_page(row:&Row)->bool { row[9]==PAGE }
fn catalog()->Vec<Row>{
    let mut all=prints();
    let index=Path::new("Editor/Atlas").join(SUPPLEMENT);
    if index.is_file(){
        let mut seen:HashSet<_>=all.iter().map(|r|(r[0],r[1])).collect();
        for row in rows(index.to_str().unwrap()){
            assert!(raw_page(&row)&&row[5..9]==[0,0,row[3],row[4]]&&seen.insert((row[0],row[1])),
                "Invalid decoration index. Rebuild the print library.");
            all.push(row);
        }
    }
    all
}

// Generate the supplemental index and thumbnails from the local originals.
// Publish the index last so interrupted setup can safely regenerate it.
pub fn supplement(dir:&Path){
    use std::fmt::Write;
    let stock_dir=dir.join("stock");
    fs::create_dir_all(&stock_dir).unwrap();
    let reserved:HashSet<_>=prints().into_iter().map(|r|(r[0],r[1])).collect();
    let mut index=String::new();
    for n in 0..4 {
        let f=stock(n);
        let mut jobs=Vec::new();
        for (k,entry) in crate::world::eligible(&f).into_iter().enumerate(){
            if reserved.contains(&(n,k)){continue;}
            let Some(t)=entry else{continue;};
            if !matches!(t.dx,71|72|77|78|83|98|99){continue;}
            let (w,h,dx)=(t.chain.levels[0].w,t.chain.levels[0].h,t.dx);
            jobs.push([n,k,dx,w,h,0,0,w,h,PAGE]);
            writeln!(index,"{n} {k} {dx} {w} {h} 0 0 {w} {h} {PAGE}").unwrap();
        }
        jobs.par_iter().for_each(|row|{
            swatch(&f,row,true).save(stock_dir.join(format!("{n}-{}.png",row[1]))).unwrap();
        });
        println!("Indexed {} additional decoration textures in pack {n}",jobs.len());
    }
    let temp=dir.join(format!("decorations-{}.tmp",std::process::id()));
    fs::write(&temp,index).unwrap();
    fs::rename(temp,dir.join(SUPPLEMENT)).unwrap();
}

fn live(n:usize)->PathBuf { base(&format!("decorations_{n}_3")) }
fn stock(n:usize)->Pack {
    let path=source(n);
    assert_ne!(path,live(n),"Missing original backup for pack {n}");
    Pack::open(&path)
}

fn texture(f:&Pack,row:&Row)->Tex {
    let [n,k,dx,w,h,x,y,r,b,_]=*row;
    assert!(k<f.records().len()/16,"Missing record {n}-{k}");
    let t=Tex::load(f,k).expect("Unsupported print format");
    assert!(if raw_page(row){matches!(dx,71|72|77|78|83|98|99) && t.dx==dx}
        else{matches!(dx,71|72|77|78|98|99) && (t.dx==dx || (dx==98 && t.dx==99))},
        "Unexpected format for print {n}-{k}");
    let l=t.chain.levels[0];
    assert_eq!((l.w,l.h),(w,h),"Unexpected dimensions for print {n}-{k}");
    assert!(x<r && y<b && r<=w && b<=h,"Invalid bounds for print {n}-{k}");
    t
}

fn premultiply(im:&mut RgbaImage) {
    for pixel in im.pixels_mut() {
        let a=u16::from(pixel[3]);
        for ch in &mut pixel.0[..3] { *ch=((u16::from(*ch)*a+127)/255) as u8; }
    }
}

fn trim(im:RgbaImage)->RgbaImage {
    let (mut x,mut y,mut r,mut b)=(im.width(),im.height(),0,0);
    for (u,v,p) in im.enumerate_pixels() {
        if p[3]!=0 { x=x.min(u); y=y.min(v); r=r.max(u+1); b=b.max(v+1); }
    }
    // A deliberately hidden print has no bounding box. Keep its full
    // transparent image for the preview and the thumbnail generator.
    if r<=x || b<=y || (r-x,b-y)==im.dimensions() { im }
    else { imageops::crop_imm(&im,x,y,r-x,b-y).to_image() }
}

fn swatch(f:&Pack,row:&Row,thumbnail:bool)->RgbaImage {
    let t=texture(f,row);
    let level=if thumbnail&&raw_page(row){
        t.chain.levels.iter().rposition(|l|l.w.max(l.h)>=160).unwrap_or(0)
    }else{0};
    let mut raw=t.read(f,level);
    if !raw_page(row)&&t.dx==98 {
        // Shader-controlled material, not literal green ink.
        for px in raw.px.chunks_exact_mut(4) { px[..3].fill(255); }
    }
    let mut im=RgbaImage::from_raw(raw.w as u32,raw.h as u32,raw.px).unwrap();
    if !raw_page(row){im=trim(im);}
    let longest=im.width().max(im.height());
    if thumbnail && longest>160 {
        let scale=|v:u32| ((v*160+longest/2)/longest).max(1);
        premultiply(&mut im);
        im=imageops::resize(&im,scale(im.width()),scale(im.height()),imageops::FilterType::Lanczos3);
        for p in im.pixels_mut() { p.0=straight(p.0); }
    }
    im
}

pub fn preview(dir:&Path,n:usize,k:usize) {
    let row=catalog().into_iter().find(|p|(p[0],p[1])==(n,k)).expect("Unknown print");
    fs::create_dir_all(dir).unwrap();
    swatch(&stock(n),&row,false).save(dir.join("stock.png")).unwrap();
    swatch(&Pack::open(&live(n)),&row,false).save(dir.join("current.png")).unwrap();
}

// The original print is independent of the installed packs and the preview.
// Keep the full top mip, including transparent margins and raw ink weights.
pub fn original(path:&Path,n:usize,k:usize) {
    use image::{ImageEncoder,codecs::png::PngEncoder};
    let row=catalog().into_iter().find(|p|(p[0],p[1])==(n,k)).expect("Unknown print");
    let f=stock(n);
    let raw=texture(&f,&row).read(&f,0);
    let file=fs::File::create_new(path).expect("Cannot create the original PNG");
    PngEncoder::new(file)
        .write_image(&raw.px,raw.w as u32,raw.h as u32,image::ExtendedColorType::Rgba8).unwrap();
}

// The model viewer uses full atlas coordinates, including transparent margins.
pub fn canvas(dir:&Path,n:usize,k:usize) {
    let row=catalog().into_iter().find(|p|(p[0],p[1])==(n,k)).expect("Unknown print");
    fs::create_dir_all(dir).unwrap();
    for (name,f) in [("stock",stock(n)),("live",Pack::open(&live(n))),("tool",Pack::open(&Path::new("Editor/baseline").join(format!("decorations_{n}_3.ttpf"))))] {
        let t=texture(&f,&row);
        let mut raw=t.read(&f,0);
        // Keep the original mask channels so the viewer can shade each
        // stock layer independently when another layer is turned off.
        if !raw_page(&row) && t.dx==98 && name!="stock"{for px in raw.px.chunks_exact_mut(4){px[..3].fill(255);}}
        let mut file=std::io::BufWriter::new(std::fs::File::create(dir.join(format!("{n}-{k}-{name}.png"))).unwrap());
        use image::codecs::png::{PngEncoder,CompressionType,FilterType};
        use image::ImageEncoder;
        PngEncoder::new_with_quality(&mut file,CompressionType::Fast,FilterType::NoFilter)
            .write_image(&raw.px,raw.w as u32,raw.h as u32,image::ExtendedColorType::Rgba8).unwrap();
    }
}

pub fn atlas(dir:&Path) {
    let jobs=prints();
    let (before,after)=(dir.join("stock"),dir.join("current"));
    fs::create_dir_all(&before).unwrap();
    fs::create_dir_all(&after).unwrap();
    for n in 0..4 {
        let path=live(n);
        let name=path.file_name().unwrap();
        let staged=Path::new("Two-Marks/replacement").join(name);
        let stock=stock(n);
        let current=if staged.is_file() && !Path::new("Two-Marks/original").join(name).exists() {
            Pack::open(&staged)
        } else { Pack::open(&path) };
        jobs.par_iter().filter(|row|row[0]==n).for_each(|row|{
            let png=format!("{n}-{}.png",row[1]);
            swatch(&stock,row,true).save(before.join(&png)).unwrap();
            swatch(&current,row,true).save(after.join(&png)).unwrap();
        });
        println!("Rendered pack {n}");
    }
    supplement(dir);
}

// Reduced, untrimmed pages for checking placement on the whole local mesh
// library in one pass. Only the verification harness uses these images.
pub fn projection_pages(dir:&Path) {
    fs::create_dir_all(dir).unwrap();
    let jobs=prints();
    for n in 0..4 {
        let f=stock(n);
        jobs.par_iter().filter(|row|row[0]==n).for_each(|row|{
            let t=texture(&f,row);
            let thumb=t.thumb(&f,192);
            let image=RgbaImage::from_raw(thumb.w as u32,thumb.h as u32,thumb.px).unwrap();
            image.save(dir.join(format!("{}-{}.png",n,row[1]))).unwrap();
        });
    }
}

enum Edit { Stock, Tool, Hide, Png { path:PathBuf, full:bool } }

// Expanding is explicit for each image. A large ordinary PNG still fits
// inside the original ink bounds, as in earlier versions of the editor.
fn png_action(action:&str)->(&str,bool) {
    let (name,full)=match action.strip_prefix("FULL ") {
        Some(file)=>(file.trim_start(),true),
        None=>(action,false)
    };
    assert!(!name.contains(['/', '\\', ':']) && name.to_ascii_lowercase().ends_with(".png"),
        "Expected a local PNG filename");
    (name,full)
}

// Share the same placement bounds for encoding and post-write verification.
// The original row, texture dimensions, tiling and mip allocation never change.
fn print_area(row:&Row,full:bool)->Row {
    let mut area=*row;
    if full {
        assert!(row[3]>4 && row[4]>4,"Texture is too small to extend");
        area[5..9].copy_from_slice(&[0,0,row[3],row[4]]);
    }
    area
}

fn print_page(row:&Row,image:&RgbaImage,full:bool)->RgbaImage {
    let area=print_area(row,full);
    if full {
        // surface() adds two transparent pixels at every edge. Reject a
        // stale or misplaced canvas instead of silently rescaling it.
        assert_eq!(image.dimensions(),((area[3]-4) as u32,(area[4]-4) as u32),
            "Wrong full canvas dimensions for print {}-{}",row[0],row[1]);
    }
    surface(&area,image)
}

fn edits(dir:&Path)->Vec<(Row,Edit)> {
    let mut eligible:HashMap<_,_>=catalog().into_iter().map(|r|((r[0],r[1]),r)).collect();
    let text=fs::read_to_string(dir.join("edits.txt")).expect("Cannot read edits.txt");
    let mut jobs=vec![];
    for line in text.trim_start_matches('\u{feff}').lines().map(str::trim).filter(|s|!s.is_empty()) {
        let (n,rest)=line.split_once(char::is_whitespace).expect("Missing record number");
        let (k,file)=rest.trim_start().split_once(char::is_whitespace).expect("Missing edit");
        let key=(n.parse().unwrap(),k.parse().unwrap());
        let row=eligible.remove(&key).unwrap_or_else(||panic!("Unknown or duplicate print {n}-{k}"));
        let edit=match file.trim_start() {
            "STOCK"=>Edit::Stock,
            "TOOL" if row[9]!=0 && !raw_page(&row)=>Edit::Tool,
            "HIDE" if row[2]!=83=>Edit::Hide,
            action=>{
                let (name,full)=png_action(action);
                assert!(!full || !raw_page(&row),"A full-page texture cannot be extended");
                let path=dir.join(name);
                assert!(fs::symlink_metadata(&path).is_ok_and(|m|m.is_file()),"Invalid PNG {name}");
                Edit::Png{path,full}
            }
        };
        jobs.push((row,edit));
    }
    assert!(!jobs.is_empty(),"No prints selected");
    jobs
}

fn artwork(path:&Path,raw:bool)->RgbaImage {
    let mut reader=image::ImageReader::with_format(BufReader::new(fs::File::open(path).unwrap()),image::ImageFormat::Png);
    let mut limits=image::Limits::default();
    limits.max_image_width=Some(4096);
    limits.max_image_height=Some(4096);
    reader.limits(limits);
    // The GUI uses transparent margins to position the print in its
    // (r-x-4, b-y-4) canvas. Only previews are cropped to visible pixels.
    let mut im=reader.decode().expect("Expected a 1 to 4096 pixel PNG").into_rgba8();
    if raw{return im;}
    assert!(im.pixels().any(|p|p[3]>0),"The print is completely transparent");
    premultiply(&mut im);
    im
}

// Allow the BC7 mask/sRGB flag to differ. No other descriptor change
// is valid when copying an entire tiled mip chain from a backup.
fn check_record(f:&Pack,backup:&Pack,row:&Row,dx:usize) {
    let t=texture(backup,row);
    assert_eq!(t.dx,dx,"Wrong backup format");
    let at=16*row[1];
    let mut record:[u8;16]=backup.records()[at..at+16].try_into().unwrap();
    record[4]^=((texture(f,row).dx^dx)<<3) as u8;
    assert_eq!(f.records()[at..at+16],record,"Incompatible backup record");
}

// Encode a legal transparent block for the existing BC format. An all-zero
// byte range is opaque in BC1 and has no valid mode selector in BC7.
// Only write mapped blocks so padding in shared mip tails stays untouched.
fn hide(fmt:Fmt,mut data:Vec<u8>,map:&[Vec<usize>])->Vec<u8>{
    let block=inks::block(fmt,[[0;4];16]);
    let bytes=fmt.bytes();
    for &at in map.iter().flatten(){
        data[at..at+bytes].copy_from_slice(&block[..bytes]);
    }
    data
}

fn audit_record(f:&Pack,row:&Row,dx:usize,edit:&(usize,Vec<u8>),action:&Edit) {
    let t=texture(f,row);
    let [n,k,_,_,_,x,y,r,b,_]=print_area(row,matches!(action,Edit::Png{full:true,..}));
    assert_eq!((t.dx,t.start,t.chain.size),(dx,edit.0,edit.1.len()));
    let data=f.read(t.start,t.chain.size);
    assert!(data==edit.1,"Failed to verify {n}-{k}");
    for (level,l) in t.chain.levels.iter().enumerate() {
        let got=decode(&t,&data,level);
        assert_eq!((got.w,got.h,got.px.len()),(l.w,l.h,l.w*l.h*4));
        if matches!(action,Edit::Hide) {
            assert!(got.px.chunks_exact(4).all(|p|p[3]==0),
                "Hidden print {n}-{k} still has coverage at mip {level}");
            continue
        }
        if level!=0 || raw_page(row) {continue}
        let mut visible=false;
        for (i,p) in got.px.chunks_exact(4).enumerate() {
            if p[3]==0 {continue}
            visible=true;
            if matches!(action,Edit::Png{..}) && p[3]>2 {
                assert!((x..r).contains(&(i%l.w)) && (y..b).contains(&(i/l.w)),
                    "Print {n}-{k} exceeds the selected bounds");
            }
        }
        assert!(visible,"Print {n}-{k} is empty after texture compression");
    }
}

pub fn build(dir:&Path) {
    let jobs=edits(dir);
    let out=dir.join("replacement");
    fs::create_dir_all(&out).unwrap();
    let mut maps=Maps::new();
    for n in 0..4 {
        let subset:Vec<_>=jobs.iter().filter(|(row,_)|row[0]==n).collect();
        if subset.is_empty() {continue}
        let path=live(n);
        let name=path.file_name().unwrap();
        let dest=out.join(name);
        assert!(!dest.exists(),"Replacement already exists");
        let f=Pack::open(&path);
        let original=stock(n);
        let pages=subset.iter().any(|(row,_)|raw_page(row)).then(||crate::world::eligible(&f));
        let baseline=Path::new("Editor/baseline").join(name);
        let tool=(subset.iter().any(|(_,e)|matches!(e,Edit::Tool)) && baseline.exists())
            .then(||Pack::open(&baseline));
        let mut starts:Vec<_>=f.records().chunks_exact(16)
            .map(|r|(u32::from_le_bytes(r[8..12].try_into().unwrap()) as usize&0x1fffff)<<12).collect();
        starts.sort_unstable();
        let (mut srgb,mut linear,mut changes,mut modes)=(vec![],vec![],vec![],vec![]);
        println!("Staging {} prints in pack {n}",subset.len());
        for (row,edit) in &subset {
            let t=texture(&f,row);
            let k=row[1];
            check_record(&f,&original,row,row[2]);
            assert_eq!(starts.partition_point(|&s|s<t.start+t.chain.size)-starts.partition_point(|&s|s<t.start),1,"Overlapping texture");
            if raw_page(row){
                assert!(pages.as_ref().unwrap()[k].is_some(),"Decoration {n}-{k} is not editable");
            }
            let dx=if !raw_page(row)&&row[2]==98 && !matches!(edit,Edit::Stock) {99} else {row[2]};
            match (t.dx,dx) {
                (98,99)=>srgb.push(k),
                (99,98)=>linear.push(k),
                (a,b)=>assert_eq!(a,b),
            }
            let data=match edit {
                Edit::Stock=>original.read(t.start,t.chain.size),
                Edit::Tool=>{
                    let backup=tool.as_ref().unwrap_or(&f);
                    check_record(&f,backup,row,dx);
                    backup.read(t.start,t.chain.size)
                }
                Edit::Png{path,..} if raw_page(row)=>{
                    let mut bytes=f.read(t.start,t.chain.size);
                    let previous=decode(&t,&bytes,0);
                    crate::world::encode(&t,&mut bytes,artwork(path,true),&previous.px);
                    bytes
                }
                Edit::Hide=>{
                    let map=maps.entry(key(&t)).or_insert_with(||addresses(&t));
                    hide(t.fmt,f.read(t.start,t.chain.size),map)
                }
                Edit::Png{path,full}=>{
                    let map=maps.entry(key(&t)).or_insert_with(||addresses(&t));
                    import(&t,&f,print_page(row,&artwork(path,false),*full),map)
                }
            };
            assert_eq!(data.len(),t.chain.size);
            changes.push((t.start,data));
            modes.push(dx);
        }
        f.save_batch(&dest,&changes);
        f.set_bc7_modes(&dest,&srgb,&linear);
        let saved=Pack::open(&dest);
        for (((row,edit),dx),change) in subset.iter().zip(modes).zip(&changes) {
            audit_record(&saved,row,dx,change,edit);
        }
        println!("Verified {} prints in pack {n}",subset.len());
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn full_page_preserves_placement_and_does_not_expand_ordinary_edits() {
        assert_eq!(png_action("3-1080.png"),("3-1080.png",false));
        assert_eq!(png_action("FULL 3-1080.png"),("3-1080.png",true));
        let row=[3,1080,98,64,48,12,10,52,38,0];
        let canvas=RgbaImage::from_pixel(60,44,image::Rgba([80,20,150,255]));
        let full=print_page(&row,&canvas,true);
        assert_eq!(full.dimensions(),(64,48));
        for (x,y,p) in full.enumerate_pixels() {
            let inside=(2..62).contains(&x)&&(2..46).contains(&y);
            assert_eq!(p[3],if inside {255} else {0});
        }
        assert_eq!(print_area(&row,false),row);
        let ordinary=print_page(&row,&canvas,false);
        assert_eq!(ordinary,surface(&row,&canvas));
        assert_eq!(ordinary.get_pixel(2,2)[3],0);
        assert_eq!(ordinary.get_pixel(32,24)[3],255);
    }

    #[test]
    #[should_panic(expected="Wrong full canvas dimensions")]
    fn full_page_rejects_original_sized_canvas() {
        let row=[3,1080,98,64,48,12,10,52,38,0];
        print_page(&row,&RgbaImage::new(36,24),true);
    }

    #[test]
    #[should_panic(expected="Expected a local PNG filename")]
    fn full_command_keeps_local_path_checks() {
        png_action("FULL ../other.png");
    }

    #[test]
    fn hidden_art_keeps_its_preview_dimensions() {
        let blank=trim(RgbaImage::new(128,64));
        assert_eq!(blank.dimensions(),(128,64));
        assert!(blank.pixels().all(|p|p[3]==0));
    }

    #[test]
    fn hide_clears_every_mip_without_changing_padding() {
        for (fmt,dx) in [(Fmt::BC1,71),(Fmt::BC3,78),(Fmt::BC7,99)]{
            for tile in [Tile::T4K,Tile::T64K]{
                let chain=layout::chain(fmt,tile,256,128,6).unwrap();
                let t=Tex{fmt,dx,start:0,tile,chain,menu:None};
                let map=addresses(&t);
                let data=hide(fmt,vec![0xaa;t.chain.size],&map);
                for j in 0..map.len(){
                    let got=decode(&t,&data,j);
                    assert!(got.px.chunks_exact(4).all(|p|p[3]==0));
                }
                let used=map.iter().map(Vec::len).sum::<usize>()*fmt.bytes();
                assert_eq!(data.iter().filter(|&&v|v==0xaa).count(),t.chain.size-used);
            }
        }
    }

    #[test]
    fn canvas_padding_positions_art_and_only_previews_trim() {
        let row=[0,4,98,64,64,10,4,54,36,6];
        let mut canvas=RgbaImage::from_pixel(40,28,image::Rgba([240,255,0,0]));
        canvas.put_pixel(7,19,image::Rgba([255,0,128,128]));
        premultiply(&mut canvas);
        let page=surface(&row,&canvas);
        assert_eq!(page.get_pixel(19,25).0,[128,0,64,128]);
        assert_eq!(page.get_pixel(18,25).0,[0;4]);
        let crop=trim(page);
        assert_eq!(crop.dimensions(),(1,1));
        assert_eq!(straight(crop.get_pixel(0,0).0),[255,0,128,128]);
    }
}
