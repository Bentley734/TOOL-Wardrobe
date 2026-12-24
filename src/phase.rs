type Row=[usize;10];
fn rows(path:&str)->Vec<Row>{
    let text=fs::read_to_string(path).unwrap();
    let mut valid=HashSet::new();
    text.lines().map(|s|{
        let row:Row=s.split_whitespace().map(|t|t.parse::<usize>().unwrap()).collect::<Vec<_>>().try_into().unwrap();
        assert!(row[0]<4 && valid.insert((row[0],row[1])));
        row
    }).collect()
}
fn fit(row:&Row,im:&RgbaImage)->[usize;4]{
    let [_,_,_,w,h,x,y,r,b,_]=*row;
    assert!(x+4<r && y+4<b && r<=w && b<=h);
    let (u,v)=(im.width() as usize,im.height() as usize);
    let scale=((r-x-4) as f64/u as f64).min((b-y-4) as f64/v as f64);
    let p=(u as f64*scale).round() as usize;
    let q=(v as f64*scale).round() as usize;
    assert!(p>0&&q>0&&p<=r-x-4&&q<=b-y-4);
    assert!((p*v).abs_diff(q*u)*2<=u.max(v),"aspect ratio drift");
    [(r+x-p)/2,(b+y-q)/2,p,q]
}
fn surface(row:&Row,img:&RgbaImage)->RgbaImage{
    let [x,y,p,q]=fit(row,img);
    let scaled=imageops::resize(img,p as u32,q as u32,imageops::FilterType::Lanczos3);
    let mut page=RgbaImage::new(row[3]as u32,row[4]as u32);
    imageops::replace(&mut page,&scaled,x as i64,y as i64);
    page
}
fn down(im:&RgbaImage)->RgbaImage{
    let (w,h)=(im.width()/2,im.height()/2);
    RgbaImage::from_fn(w,h,|x,y|{
        let get=|i,j|im.get_pixel(2*x+i,2*y+j).0;
        let (a,b,c,d)=(get(0,0),get(1,0),get(0,1),get(1,1));
        image::Rgba(std::array::from_fn(|k|((u16::from(a[k])+b[k]as u16+c[k]as u16+d[k]as u16+2)/4) as u8))
    })
}
fn straight(mut p:[u8;4])->[u8;4]{
    let a=p[3] as u32;
    if a==0{return [0;4]}
    for v in &mut p[..3] {*v=((u32::from(*v)*255+a/2)/a).min(255)as u8}
    p
}
type LayoutKey=(usize,usize,Tile,usize,usize);
type Maps=HashMap<LayoutKey,Vec<Vec<usize>>>;
fn key(t:&Tex)->LayoutKey{
    let l=t.chain.levels[0];(l.w,l.h,t.tile,t.fmt.bytes(),t.chain.levels.len())
}
fn addresses(t:&Tex)->Vec<Vec<usize>>{
    let bytes=t.fmt.bytes();
    let mut visited=vec![false;t.chain.size/bytes];
    t.chain.levels.iter().map(|l|{
        assert!(l.w%4==0 && l.h%4==0);
        let mut labels=vec![0;l.len];
        for (i,v) in labels.chunks_exact_mut(bytes).enumerate(){v[..4].copy_from_slice(&(i as u32).to_le_bytes())}
        let lut=tile::untile(&labels,bytes,l.pw/4,l.ph/4,t.tile);
        let mut offsets=vec![];
        for y in (0..l.h).step_by(4){for x in (0..l.w).step_by(4){
            let i=((y+l.oy)/4*(l.pw/4)+(x+l.ox)/4)*bytes;
            let at=l.off+bytes*u32::from_le_bytes(lut[i..i+4].try_into().unwrap())as usize;
            assert!(!std::mem::replace(&mut visited[at/bytes],true),"overlapping mip blocks");
            offsets.push(at)
        }}
        offsets
    }).collect()
}
fn import(t:&Tex,f:&Pack,mut im:RgbaImage,map:&[Vec<usize>])->Vec<u8>{
    let mut data=f.read(t.start,t.chain.size);
    let bytes=t.fmt.bytes();
    for (level,(l,offsets)) in t.chain.levels.iter().zip(map).enumerate(){
        if level>0{im=down(&im)}
        assert_eq!(im.dimensions(),(l.w as u32,l.h as u32));
        let mut peak=0;
        // Very small BC1 levels have no fractional coverage. Keep a nearest
        // sample for thin lettering that would vanish below the cutout threshold.
        if t.fmt==Fmt::BC1&&l.w<=64 {
            peak=im.pixels().map(|p|p[3]).max().unwrap();
        }
        for (j,&at) in offsets.iter().enumerate(){
            let x=j%(l.w/4)*4;let y=j/(l.w/4)*4;
            let samples=std::array::from_fn(|k|{
                let mut p=straight(im.get_pixel((x+k%4)as u32,(y+k/4)as u32).0);
                if peak>0&&peak<128&&p[3]==peak{p[3]=255}
                p
            });
            let block=inks::block(t.fmt,samples);
            data[at..at+bytes].copy_from_slice(&block[..bytes]);
        }
    }
    data
}
pub fn build(plan:&str,dir:&str){
    let jobs=rows(plan);
    let images=prints::load(Path::new(plan).parent().unwrap());
    let dest=Path::new(dir);
    fs::create_dir_all(dest).unwrap();
    let mut maps=Maps::new();
    for n in 0..4{
        let subset=jobs.iter().filter(|p|p[0]==n).collect::<Vec<_>>();
        if subset.is_empty(){continue}
        let stock=source(n);
        let f=Pack::open(&stock);
        let filename=dest.join(stock.file_name().unwrap());
        assert!(!filename.exists(),"output already exists");
        let mut convert=vec![];
        let mut starts:Vec<_>=f.records().chunks_exact(16).map(|r|(u32::from_le_bytes(r[8..12].try_into().unwrap()) as usize&0x1fffff)<<12).collect();
        starts.sort_unstable();
        for &&row in &subset{
            let [_,k,dx,w,h,_,_,_,_,_]=row;
            let t=Tex::load(&f,k).unwrap();
            assert_eq!((t.dx,t.chain.levels[0].w,t.chain.levels[0].h),(dx,w,h));
            assert_eq!(starts.partition_point(|&s|s<t.start+t.chain.size)-starts.partition_point(|&s|s<t.start),1,"texture alias");
            if dx==98{convert.push(k)}
            maps.entry(key(&t)).or_insert_with(||addresses(&t));
        }
        println!("Encoding pack {n}, {} records, {} switch to sRGB",subset.len(),convert.len());
        let edits:Vec<_>=subset.par_iter().map(|&&p|{
            let t=Tex::load(&f,p[1]).unwrap();
            let im=surface(&p,&images[&p[9]]);
            (t.start,import(&t,&f,im,&maps[&key(&t)]))
        }).collect();
        println!("Writing and checking pack {n}");
        f.save_batch(&filename,&edits);
        f.set_srgb(&filename,&convert);
        println!("Verified {n} with {} added bytes",filename.metadata().unwrap().len()-stock.metadata().unwrap().len());
    }
    audit(plan,dir)
}
fn decode(t:&Tex,data:&[u8],j:usize)->Rgba{
    let l=t.chain.levels[j];
    let d=bcn::linear(&data[l.off..l.off+l.len],t.fmt,l.pw,l.ph,t.tile).unwrap();
    bcn::decode_linear(&d,t.fmt,l.pw,l.ph).unwrap().crop_at(l.ox,l.oy,l.w,l.h)
}
pub fn audit(plan:&str,dir:&str){
    let jobs=rows(plan);
    let out=Path::new(plan).parent().unwrap();
    let preview=out.join("Decoded");
    fs::create_dir_all(&preview).unwrap();
    let images=prints::load(out);
    let monochrome=out.join("inputs.txt").exists();
    let mut reps=HashMap::new();
    for p in &jobs{
        let [_,_,w,h]=fit(p,&images[&p[9]]);
        let score=w*h+if p[2]>=98{2000000}else{0};
        let cur=reps.entry(p[9]).or_insert((0,p[0],p[1]));
        if score>cur.0{*cur=(score,p[0],p[1])}
    }
    let mut report=vec![String::from("pack,record,art,format,levels,left,top,width,height,ink_error,alpha_error")];
    for n in 0..4 {
        let subset=jobs.iter().filter(|p|p[0]==n).collect::<Vec<_>>();
        if subset.is_empty(){continue}
        let path=Path::new(dir).join(format!("decorations_{n}_3.ttpf"));
        let f=Pack::open(&path);
        let results:Vec<_>=subset.par_iter().map(|&&p|{
            let [_,k,dx,w,h,_,_,_,_,art]=p;
            let t=Tex::load(&f,k).unwrap();
            let data=f.read(t.start,t.chain.size);
            assert_eq!(t.dx,if dx==98{99}else{dx});
            let [x,y,u,v]=fit(&p,&images[&art]);
            let expected=surface(&p,&images[&art]);
            let mut ink=0u64;let mut alpha=0u64;let mut weight=0u64;
            for j in 0..t.chain.levels.len(){
                let got=decode(&t,&data,j);
                assert!(got.px.chunks_exact(4).any(|c|c[3]>0),"blank level {n} {k} {j}");
                if j>0{continue}
                assert_eq!((got.w,got.h),(w,h));
                for(i,(q,c))in expected.pixels().zip(got.px.chunks_exact(4)).enumerate(){
                    if monochrome && art<100 && c[3]>0 {
                        let ink=if art==6||art==7 {255}else{0};
                        assert_eq!(c[..3],[ink;3],"unexpected logo color {n} {k}");
                    }
                    if c[3]>0{assert!((x..x+u).contains(&(i%w))&&(y..y+v).contains(&(i/w)),"out of bounds {n} {k}")}
                    if q[3]>=230 {
                        weight+=1;
                        ink+=(0..3).map(|s|straight(q.0)[s].abs_diff(c[s])as u64).sum::<u64>();
                    }
                    alpha+=q[3].abs_diff(c[3]) as u64;
                }
                if n==2&&k==88||n==3&&k==854 {
                    assert_eq!(art,7);
                    assert!(got.px.chunks_exact(4).filter(|c|c[3]>=250).all(|c|c[..3].iter().all(|&v|v>=250)));
                    println!("White cap {n} {k} bounds {:?}",bounds(&got))
                }
                if (n,k)==(reps[&art].1,reps[&art].2)||matches!((n,k),(2,88)|(3,854)|(3,1080)){
                    let raw=RgbaImage::from_raw(w as u32,h as u32,got.px).unwrap();
                    if (n,k)==(reps[&art].1,reps[&art].2){
                        imageops::crop_imm(&raw,x as u32,y as u32,u as u32,v as u32).to_image().save(preview.join(format!("{art}.png"))).unwrap()
                    }
                    if matches!((n,k),(2,88)|(3,854)|(3,1080)){
                        raw.save(preview.join(format!("slot-{n}-{k}.png"))).unwrap()
                    }
                }
            }
            assert!(weight>0,"no opaque pixels {n} {k}");
            let rgb=ink as f64/(3*weight) as f64;
            let alpha=alpha as f64/(u*v) as f64;
            assert!(rgb<15.0 && alpha<12.0,"review ink {n} {k} {art} {rgb} {alpha}");
            format!("{n},{k},{art},{},{},{x},{y},{u},{v},{rgb:.3},{alpha:.3}",t.dx,t.chain.levels.len())
        }).collect();
        println!("Audited {} prints in pack {n}",results.len());
        report.extend(results)
    }
    fs::write(out.join("verified.csv"),report.join("\n")).unwrap()
}
#[cfg(test)]
mod tests{
    use super::*;
    #[test]fn within_box(){
        for u in [35,123,1100,4028] {for v in [65,123,600]{
            let im=RgbaImage::new(u,v);
            let [x,y,w,h]=fit(&[0,0,0,512,512,20,30,491,282,1],&im);
            assert!(x>=22&&y>=32&&x+w<=489&&y+h<=280);
            assert!(w==467||h==248);
        }}
    }
}

pub fn originals(plan:&str){
    let dir=Path::new(plan).parent().unwrap().join("Before");
    fs::create_dir_all(&dir).unwrap();
    let jobs=rows(plan);
    for n in 0..4{
        let f=Pack::open(&source(n));
        for p in jobs.iter().filter(|p|p[0]==n&&p[9]>=100){
            let t=Tex::load(&f,p[1]).unwrap();
            let mut im=t.read(&f,1);
            if t.dx==98 {
                // Display the known Vice City Leonida main fill as cream in
                // the swatch. Its green selector is a material mask.
                assert_eq!((n,p[1]),(3,1080));
                for px in im.px.chunks_exact_mut(4){px[..3].copy_from_slice(&[246,236,211]);}
            }
            let name=if p[9]==201 {format!("201-{n}-{}.png",p[1])}else{format!("{}.png",p[9])};
            RgbaImage::from_raw(im.w as u32,im.h as u32,im.px).unwrap().save(dir.join(name)).unwrap();
        }
    }
}
