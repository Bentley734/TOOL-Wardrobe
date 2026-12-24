//! Read-only RDS5 source and logical ETPF ranges.
//! Layout and codec references: TTPF Viewer, src/archive.rs and src/archive/xbox.rs.
use flate2::{Compression, Decompress, FlushDecompress, Status, write::ZlibEncoder};
use memmap2::Mmap;
use std::{
    borrow::Cow,
    collections::{BTreeMap, HashMap},
    fs::File,
    io::{BufWriter, Seek, SeekFrom, Write},
    ops::Range,
    path::{Path, PathBuf},
    sync::Mutex,
};
#[cfg(feature="local-bcpack")]
use {victory_bcpack as bcpack, std::sync::OnceLock};

const POSITION: u64 = (1 << 26) - 1;

#[derive(Clone, Copy, PartialEq)]
struct Entry(u64);

impl Entry {
    fn physical(self) -> usize { ((self.0 & POSITION) << 8) as usize }
    fn codec(self) -> u8 { ((self.0 >> 26) & 15) as u8 }
    fn logical(self) -> usize { (((self.0 >> 30) & 0x3f_ffff) << 12) as usize }
    fn padding(self) -> usize { (self.0 >> 52) as usize }

    fn shifted(self, bytes: usize) -> Self {
        assert_eq!(bytes % 4096, 0, "RDS5 shift must be a whole number of pages");
        let pos = (self.physical() + bytes) >> 8;
        assert!(pos as u64 <= POSITION, "RDS5 physical offset overflow");
        Self((self.0 & !POSITION) | pos as u64)
    }

    fn with_storage(self, codec: u8, padding: usize) -> Self {
        assert!(codec < 16 && padding <= 4095);
        let fields = (15u64 << 26) | (4095u64 << 52);
        Self((self.0 & !fields) | ((codec as u64) << 26) | ((padding as u64) << 52))
    }
}

fn inflate(input: &[u8], len: usize) -> Vec<u8> {
    let mut z = Decompress::new(true);
    let mut bytes = vec![0; len + 1];
    let status = z.decompress(input, &mut bytes, FlushDecompress::Finish)
        .expect("decompress RDS5 zlib");
    assert_eq!(status, Status::StreamEnd);
    assert_eq!(z.total_in(), input.len() as u64, "extra zlib data");
    assert_eq!(z.total_out(), len as u64, "bad decompressed length");
    bytes.truncate(len);
    bytes
}

fn compress(bytes: &[u8]) -> Vec<u8> {
    compress_level(bytes, Compression::best())
}

fn compress_level(bytes: &[u8], level: Compression) -> Vec<u8> {
    let mut z = ZlibEncoder::new(Vec::new(), level);
    z.write_all(bytes).expect("compress RDS5 payload");
    z.finish().expect("finish RDS5 zlib")
}

/// Fit one zlib stream into its original slot without trailing junk. Store a
/// prefix literally, then use the encoder's final DEFLATE stream for the suffix.
fn exact_zlib(raw: &[u8], header: &[u8], target: usize) -> Vec<u8> {
    assert!(header.len() == 2 && header[0] == 0x78 && header[1] & 0x20 == 0
            && u16::from_be_bytes([header[0], header[1]]) % 31 == 0,
            "unsupported zlib header");
    let mut suffix = compress(raw);
    let checksum: [u8; 4] = suffix[suffix.len()-4..].try_into().unwrap();
    assert!(suffix.len() <= target, "compressed chunk needs {} bytes, slot is {target}", suffix.len());
    if suffix.len() == target {
        suffix[..2].copy_from_slice(header);
        return suffix;
    }

    // A stored block holds up to 65535 bytes plus five header bytes. Keep
    // room for two headers to absorb any remainder modulo five. Compression
    // need not be monotone, so retain a known fitting candidate at all times.
    let mut prefix = 0;
    let mut upper = target.min(raw.len() + 1);
    while upper > prefix + 1 {
        let n = (prefix + upper) / 2;
        let trial = compress(&raw[n..]);
        if n + trial.len() + 5 * n.div_ceil(65535).max(2) <= target {
            prefix = n;
            suffix = trial;
        } else {
            upper = n;
        }
    }
    assemble_zlib(&raw[..prefix], header, target, &suffix, &checksum)
}

fn assemble_zlib(literal: &[u8], header: &[u8], target: usize, suffix: &[u8], checksum: &[u8]) -> Vec<u8> {
    let overhead = target - literal.len() - suffix.len();
    let blocks = overhead / 5;
    let mut extra = overhead % 5;
    assert!(blocks >= literal.len().div_ceil(65535) && extra <= 2 * blocks,
            "no exact zlib fit at {target} bytes");

    let mut out = Vec::with_capacity(target);
    out.extend_from_slice(header);
    let mut literal = literal;
    for left in (1..=blocks).rev() {
        // An empty non-final fixed-Huffman block is 10 bits (010 followed
        // by EOB 0000000). Zero, one or two before a non-final stored block
        // put its 000 header and alignment padding in 1, 2 or 3 bytes.
        let count = extra.min(2);
        out.extend_from_slice(match count {
            0 => &[0][..],
            1 => &[2, 0][..],
            _ => &[2, 8, 0][..],
        });
        extra -= count;
        let n = literal.len().div_ceil(left);
        let len = u16::try_from(n).unwrap();
        out.extend_from_slice(&len.to_le_bytes());
        out.extend_from_slice(&(!len).to_le_bytes());
        out.extend_from_slice(&literal[..n]);
        literal = &literal[n..];
    }
    out.extend_from_slice(&suffix[2..suffix.len()-4]);
    out.extend_from_slice(checksum); // Adler-32 over all raw bytes, including the prefix.
    assert_eq!(out.len(), target);
    out
}

/// Batch mode never binary-searches by repeatedly compressing a texture. Reuse
/// the original complete stream, with an optional fast suffix pass to carry
/// most of a large size difference in literal data instead of empty blocks.
fn batch_zlib(raw: &[u8], packed: &[u8], header: &[u8], slot: usize, span: usize) -> Vec<u8> {
    let mut target = slot.max(packed.len());
    let gap = target - packed.len();
    // A non-final empty stored block needs five bytes. Tiny gaps that
    // cannot be filled by this encoder go into the RDS5 padding field.
    if matches!(gap, 1..=4 | 8 | 9) {
        target = if span - packed.len() <= 4095 { packed.len() } else { packed.len() + 10 };
    }
    let checksum = &packed[packed.len()-4..];
    if gap > 256 {
        let n = gap.saturating_sub(5 * gap.div_ceil(65535).max(2)).min(raw.len());
        let suffix = compress_level(&raw[n..], Compression::fast());
        if n + suffix.len() + 5 * n.div_ceil(65535).max(2) <= target {
            return assemble_zlib(&raw[..n], header, target, &suffix, checksum);
        }
    }
    assemble_zlib(&[], header, target, packed, checksum)
}

/// Deduplicate identical raw artwork even when the stock slots differ.
struct Streams {
    fast: Vec<u8>,
    best: Option<Vec<u8>>,
}

impl Streams {
    fn fitting(&mut self, raw: &[u8], slot: usize) -> &[u8] {
        if self.fast.len() > slot {
            let best = self.best.get_or_insert_with(|| compress(raw));
            if best.len() < self.fast.len() {
                return best;
            }
        }
        &self.fast
    }
}

#[derive(Default)]
struct Change {
    raw: Vec<u8>,
    dirty: bool,
    compressed: Vec<u8>,
}

pub struct Pack {
    map: Mmap,
    // Includes a final sentinel giving the end offsets for the last chunk.
    index: Vec<Entry>,
    catalog: Range<usize>,
    // Keep the exclusively created output handle for one optional metadata
    // pass. Never reopen a caller-supplied path for writing.
    staged: Mutex<Option<(PathBuf, File)>>,
}

fn bc7_records(records: &[u8], to_srgb: &[usize], to_linear: &[usize]) -> Vec<u8> {
    let mut expected = records.to_vec();
    for (ids, from) in [(to_srgb, 98), (to_linear, 99)] {
        for &id in ids {
            assert!(id < records.len() / 16, "ETPF texture {id} out of range");
            // DXGI occupies bits 3..9 of the second little-endian record word.
            let at = 16 * id + 4;
            let word = u16::from_le_bytes([records[at], records[at + 1]]);
            assert_eq!((word >> 3) & 127, from, "ETPF texture {id} is not BC7_UNORM format {from}");
            expected[at] = records[at] ^ (1 << 3);
        }
    }
    expected
}

impl Pack {
    pub fn open(path: &Path) -> Self {
        let source = File::open(path).unwrap_or_else(|e| panic!("{}: {e}", path.display()));
        // SAFETY: the source is read-only and must remain unchanged while mapped.
        let map = unsafe { Mmap::map(&source) }.expect("map source RDS5");
        assert!(map.len() >= 16 && &map[..4] == b"RDS5", "expected Xbox RDS5");
        let word = |at: usize| u32::from_le_bytes(map[at..at+4].try_into().unwrap()) as usize;
        let count = word(4);
        let total = word(8) | (usize::from(map[12]) << 32);
        assert!(count >= 2 && count <= (map.len() - 16) / 8, "bad RDS5 count");
        let end = 16 + count * 8;
        let index: Vec<Entry> = map[16..end].chunks_exact(8)
            .map(|b| Entry(u64::from_le_bytes(b.try_into().unwrap()))).collect();
        assert_eq!(index[0].logical(), 0);
        assert_eq!(index[count-1].logical(), total, "bad RDS5 logical size");
        for pair in index.windows(2) {
            let (a, b) = (pair[0], pair[1]);
            assert!(a.logical() < b.logical() && a.physical() + a.padding() < b.physical(),
                    "bad RDS5 chunk range");
            let payload_end = b.physical() - a.padding();
            assert!(payload_end <= map.len(), "truncated RDS5 chunk");
            if a.codec() == 0 {
                assert_eq!(payload_end - a.physical(), b.logical() - a.logical(),
                           "invalid stored chunk length");
            }
        }
        let start = index[0].physical();
        assert!(start >= end && index[0].codec() == 0, "invalid catalog chunk");
        assert_eq!(&map[start..start+4], b"ETPF");
        let size = word(start + 8) * 16;
        let area = word(start + 12);
        assert!(size <= area && 16 + area <= index[1].logical(), "bad ETPF catalog");
        Self { map, index, catalog: start+16..start+16+size, staged: Mutex::new(None) }
    }

    pub fn records(&self) -> &[u8] { &self.map[self.catalog.clone()] }

    // The archive index precedes the 64-bit texture keys. Only trust keys
    // that fit inside the first, uncompressed ETPF chunk.
    pub fn texture_key(&self, id: usize) -> Option<u64> {
        let count = self.catalog.len() / 16;
        let start = self.catalog.end;
        let limit = self.index[0].physical() + self.index[1].logical();
        if id >= count || start + 8 * count > limit { return None; }
        let pos = start + 8 * id;
        Some(u64::from_le_bytes(self.map.get(pos..pos+8)?.try_into().ok()?))
    }

    // Cover the entire mip chain. Some records cross chunks with different codecs.
    pub fn world_readable(&self, start: usize, end: usize) -> bool {
        if start < self.index[1].logical() || end > self.index.last().unwrap().logical() || start >= end {
            return false;
        }
        let first = self.index.partition_point(|e| e.logical() <= start) - 1;
        self.index[first..].windows(2).take_while(|pair| pair[0].logical() < end).all(|pair| {
            (matches!(pair[0].codec(), 0 | 8) || cfg!(feature="local-bcpack") && matches!(pair[0].codec(),1|3..=7)) && pair[1].logical()-pair[0].logical() <= 16 << 20
        })
    }

    // Read every data chunk once for the optional offline coverage audit.
    pub fn verify_chunks(&self) {
        use rayon::prelude::*;
        (1..self.index.len()-1).into_par_iter().for_each(|i| {
            let expected=self.index[i+1].logical()-self.index[i].logical();
            assert!(expected<=16<<20);
            assert_eq!(self.chunk(i).len(),expected,"invalid chunk {i}");
        });
    }

    fn chunk(&self, i: usize) -> Cow<'_, [u8]> {
        let (a, b) = (self.index[i], self.index[i+1]);
        let input = &self.map[a.physical()..b.physical()-a.padding()];
        let len = b.logical() - a.logical();
        match a.codec() {
            0 => Cow::Borrowed(input),
            8 => Cow::Owned(inflate(input, len)),
            #[cfg(feature="local-bcpack")]
            codec @ (1 | 3..=7) => {
                assert!(len <= 16 << 20, "oversized BCPack chunk");
                static TABLES: OnceLock<bcpack::Tables> = OnceLock::new();
                let tables = TABLES.get_or_init(|| bcpack::Tables::builtin().expect("BCPack tables"));
                let mut bytes = vec![0; len];
                bcpack::decode(codec, input, &mut bytes, tables).expect("decode RDS5 BCPack");
                Cow::Owned(bytes)
            }
            other => panic!("unsupported RDS5 codec {other} at chunk {i}"),
        }
    }

    pub fn read(&self, offset: usize, len: usize) -> Vec<u8> {
        let end = offset.checked_add(len).expect("range overflow");
        assert!(end <= self.index.last().unwrap().logical(), "read past logical EOF");
        if len == 0 { return Vec::new(); }
        let mut out = Vec::with_capacity(len);
        let mut i = self.index.partition_point(|e| e.logical() <= offset) - 1;
        while self.index[i].logical() < end {
            let start = self.index[i].logical();
            let chunk = self.chunk(i);
            out.extend_from_slice(&chunk[offset.saturating_sub(start)..chunk.len().min(end - start)]);
            i += 1;
        }
        out
    }

    /// Stage equal-length substitutions in decoded texture data. The catalog,
    /// logical offsets, and every unmodified chunk stay exactly as supplied.
    fn changes(&self, edits: &[(usize, Vec<u8>)]) -> BTreeMap<usize, Change> {
        let mut ordered: Vec<_> = edits.iter().filter(|(_, v)| !v.is_empty()).collect();
        ordered.sort_unstable_by_key(|e| e.0);
        let mut previous_end = self.index[1].logical();
        let mut changes = BTreeMap::new();
        for (offset, bytes) in ordered {
            let mut pos = *offset;
            let end = pos.checked_add(bytes.len()).expect("edit range overflow");
            assert!(pos >= previous_end, "overlapping edits or ETPF catalog edit");
            assert!(end <= self.index.last().unwrap().logical(), "edit past logical EOF");
            previous_end = end;
            let mut i = self.index.partition_point(|e| e.logical() <= pos) - 1;
            while pos < end {
                let next = end.min(self.index[i+1].logical());
                let start = self.index[i].logical();
                let change = changes.entry(i).or_insert_with(|| Change {
                    raw: self.chunk(i).into_owned(),
                    ..Change::default()
                });
                let src = &bytes[pos-*offset..next-*offset];
                let dst = &mut change.raw[pos-start..next-start];
                if dst != src {
                    dst.copy_from_slice(src);
                    change.dirty = true;
                }
                pos = next;
                i += 1;
            }
        }
        changes.retain(|_, c| c.dirty);
        changes
    }

    /// Only codec 8 payloads may change. All metadata, padding and physical
    /// ranges are copied byte-for-byte. Validate before creating the output.
    pub fn save_copy(&self, dest: &Path, edits: &[(usize, Vec<u8>)]) {
        let mut changes = self.changes(edits);
        for (&i, change) in &mut changes {
            let e = self.index[i];
            assert_eq!(e.codec(), 8, "only zlib chunks can be edited (chunk {i})");
            let range = e.physical()..self.index[i+1].physical() - e.padding();
            let original = &self.map[range];
            change.compressed = exact_zlib(&change.raw, &original[..2], original.len());
            assert!(inflate(&change.compressed, change.raw.len()) == change.raw,
                    "failed zlib round-trip for chunk {i}");
        }

        let file = File::create_new(dest).unwrap_or_else(|e| panic!("{}: {e}", dest.display()));
        let mut out = BufWriter::new(file);
        let mut cursor = 0;
        for (&i, change) in &changes {
            let start = self.index[i].physical();
            out.write_all(&self.map[cursor..start]).unwrap();
            out.write_all(&change.compressed).unwrap();
            cursor = start + change.compressed.len();
        }
        out.write_all(&self.map[cursor..]).unwrap();
        out.flush().unwrap();
        out.get_ref().sync_all().unwrap();
        drop(out);

        let saved = Self::open(dest);
        assert_eq!(saved.map.len(), self.map.len(), "archive size changed");
        assert!(saved.index == self.index, "RDS5 index changed");
        cursor = 0;
        for (&i, change) in &changes {
            let start = self.index[i].physical();
            assert!(self.map[cursor..start+2] == saved.map[cursor..start+2],
                    "unrelated data or zlib header changed before chunk {i}");
            assert!(saved.chunk(i).as_ref() == change.raw.as_slice(),
                    "edited chunk {i} did not round-trip");
            cursor = self.index[i+1].physical() - self.index[i].padding();
        }
        assert!(self.map[cursor..] == saved.map[cursor..], "unrelated trailing data changed");
    }

    /// Batch imports may outgrow a stock slot. Keep every logical byte in
    /// place. Consume existing padding first, then grow by whole 4 KiB pages.
    pub fn save_batch(&self, dest: &Path, edits: &[(usize, Vec<u8>)]) {
        let changes = self.changes(edits);
        let mut cache = HashMap::<&[u8], Streams>::new();
        let mut payloads = BTreeMap::<usize, Cow<'_, [u8]>>::new();
        let mut index = self.index.clone();
        let mut shift = 0;
        for (i, entry) in index.iter_mut().enumerate() {
            let old = self.index[i];
            *entry = old.shifted(shift);
            let Some(change) = changes.get(&i) else { continue };
            let next = self.index[i+1];
            let span = next.physical() - old.physical();
            let slot = span - old.padding();
            let raw = change.raw.as_slice();
            assert_eq!(raw.len(), next.logical() - old.logical(), "chunk {i} changed size");
            let (codec, data) = if old.codec() == 0 {
                (0, Cow::Borrowed(raw))
            } else {
                // BCPack is decode-only. Its changed chunks can use ordinary
                // RDS5 zlib or stored bytes, just as a compressed overrun can.
                let streams = cache.entry(raw).or_insert_with(|| Streams {
                    fast: compress_level(raw, Compression::fast()),
                    best: None,
                });
                let packed = streams.fitting(raw, slot);
                if packed.len() > slot && packed.len() >= raw.len() && raw.len() >= slot {
                    (0, Cow::Borrowed(raw))
                } else {
                    let pos = old.physical();
                    let header = if old.codec() == 8 && self.map[pos] == 0x78 {
                        &self.map[pos..pos+2]
                    } else {
                        &packed[..2]
                    };
                    let encoded = batch_zlib(raw, packed, header, slot, span);
                    assert!(inflate(&encoded, raw.len()) == raw, "invalid new zlib chunk {i}");
                    (8, Cow::Owned(encoded))
                }
            };
            let growth = data.len().saturating_sub(span).next_multiple_of(4096);
            *entry = entry.with_storage(codec, span + growth - data.len());
            shift += growth;
            payloads.insert(i, data);
        }
        drop(cache);

        // Only rewrite the index and changed payloads. Copy every interleaved
        // region verbatim, including catalog, gap bytes and untouched padding.
        let file = File::create_new(dest).unwrap_or_else(|e| panic!("{}: {e}", dest.display()));
        let mut out = BufWriter::new(file);
        out.write_all(&self.map[..16]).unwrap();
        for e in &index {
            out.write_all(&e.0.to_le_bytes()).unwrap();
        }
        let table_end = 16 + index.len() * 8;
        let mut cursor = table_end;
        for (&i, data) in &payloads {
            out.write_all(&self.map[cursor..self.index[i].physical()]).unwrap();
            out.write_all(data).unwrap();
            let end = self.index[i+1].physical();
            if index[i].padding() == self.index[i].padding() {
                cursor = end - self.index[i].padding();
            } else {
                out.write_all(&[0u8; 4096][..index[i].padding()]).unwrap();
                cursor = end.min(self.map.len());
            }
        }
        out.write_all(&self.map[cursor..]).unwrap();
        out.flush().unwrap();
        out.get_ref().sync_all().unwrap();
        let output = out.into_inner().expect("finish batch output");

        // Compare each untouched span at its new physical location. Grouping
        // these also verifies any bytes beyond the sentinel or partial end pad.
        let saved = Self::open(dest);
        assert!(saved.map[..16] == self.map[..16] && saved.index == index,
                "RDS5 header or index mismatch");
        let (mut before, mut after) = (table_end, table_end);
        for (&i, change) in &changes {
            assert!(self.map[before..self.index[i].physical()] == saved.map[after..index[i].physical()],
                    "unrelated bytes changed before chunk {i}");
            assert!(saved.chunk(i).as_ref() == change.raw.as_slice(), "bad batch chunk {i}");
            before = self.index[i+1].physical();
            after = index[i+1].physical();
            if index[i].padding() == self.index[i].padding() {
                before -= self.index[i].padding();
                after -= index[i].padding();
            } else {
                before = before.min(self.map.len());
            }
        }
        assert!(self.map[before..] == saved.map[after..], "unrelated trailing data changed");
        *self.staged.lock().unwrap() = Some((dest.canonicalize().unwrap(), output));
    }

    /// Only the output most recently created and verified by this Pack's
    /// save_batch is eligible. Validate the entire selection before writing.
    pub fn set_srgb(&self, dest: &Path, ids: &[usize]) {
        self.set_bc7_modes(dest, ids, &[]);
    }

    pub fn set_bc7_modes(&self, dest: &Path, to_srgb: &[usize], to_linear: &[usize]) {
        if to_srgb.is_empty() && to_linear.is_empty() { return; }
        let records = self.records();
        let expected = bc7_records(records, to_srgb, to_linear);
        let (path, mut output) = self.staged.lock().unwrap().take()
            .expect("BC7 mode changes need a freshly verified save_batch output");
        assert_eq!(path, dest.canonicalize().unwrap(), "wrong staged archive");

        let saved = Self::open(dest);
        assert!(saved.catalog == self.catalog && saved.records() == records,
                "staged texture table differs from the source");
        let len = saved.map.len();
        let mut prefix = saved.map[..saved.index[1].physical().min(len)].to_vec();
        prefix[saved.catalog.clone()].copy_from_slice(&expected);
        drop(saved); // Do not change a file while its read-only mapping is live.

        for (offset, (&old, &new)) in records.iter().zip(&expected).enumerate() {
            if old == new { continue; }
            assert_eq!(old ^ new, 8);
            output.seek(SeekFrom::Start((self.catalog.start + offset) as u64)).unwrap();
            output.write_all(&[new]).unwrap();
        }
        output.sync_all().unwrap();
        drop(output);
        let checked = Self::open(dest);
        assert!(checked.map.len() == len && checked.map[..prefix.len()] == prefix[..],
                "unexpected change to the archive header or texture table");
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn srgb_preserves_every_other_record_bit() {
        let mut records = [0xcd; 48];
        let word = (98u16 << 3) | 0xc407;
        for i in [0, 2] {
            records[16*i+4..16*i+6].copy_from_slice(&word.to_le_bytes());
        }
        let converted = bc7_records(&records, &[2, 0, 2], &[]);
        for i in 0..records.len() {
            assert_eq!(records[i] ^ converted[i], if i == 4 || i == 36 { 8 } else { 0 });
        }
        assert_eq!((u16::from_le_bytes([converted[4], converted[5]]) >> 3) & 127, 99);
        assert_eq!(bc7_records(&converted, &[], &[2, 0]), records);
    }

    #[test]
    #[should_panic(expected = "not BC7_UNORM")]
    fn srgb_rejects_wrong_formats() {
        bc7_records(&[0; 16], &[0], &[]);
    }

    #[test]
    fn exact_size_and_adler_with_multi_block_prefixes() {
        let mut raw = vec![0; 200_704];
        raw[70_000..90_000].fill(197);
        raw[199_999..].fill(33);
        let base = compress(&raw).len();
        for n in [base, base + 10, base + 11, base + 12, base + 13, base + 14, 134_901] {
            let stream = exact_zlib(&raw, &[0x78, 0x9c], n);
            assert_eq!(stream.len(), n);
            assert_eq!(&stream[..2], &[0x78, 0x9c]);
            assert!(inflate(&stream, raw.len()) == raw);
        }
    }

    #[test]
    fn batch_streams_fit_shrink_and_expand_without_trailing_data() {
        let mut raw = vec![0; 196_608];
        let mut seed = 23u32;
        for b in &mut raw[80_000..82_000] {
            seed = seed.wrapping_mul(1664525).wrapping_add(1013904223);
            *b = (seed >> 24) as u8;
        }
        let packed = compress_level(&raw, Compression::fast());
        let span = packed.len().next_multiple_of(4096);
        for gap in [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 130_999] {
            let slot = packed.len() + gap;
            let stream = batch_zlib(&raw, &packed, &[0x78, 0x9c], slot, slot.next_multiple_of(4096));
            assert!(stream.len() <= slot || stream.len() - slot <= 10);
            if !matches!(gap, 1..=4 | 8 | 9) {
                assert_eq!(stream.len(), slot);
            }
            assert!(inflate(&stream, raw.len()) == raw);
        }
        let stream = batch_zlib(&raw, &packed, &[0x78, 0x9c], 24, 256);
        assert_eq!(stream.len(), packed.len());
        assert!(inflate(&stream, raw.len()) == raw);
        assert!(stream.len() > 256);
        let growth = (stream.len() - 256).next_multiple_of(4096);
        let original = Entry((11 << 30) | 1).with_storage(8, 232);
        let changed = original.shifted(growth).with_storage(8, 256 + growth - stream.len());
        assert_eq!(changed.physical(), 256 + growth);
        assert_eq!(changed.logical(), original.logical());
        assert_eq!(changed.codec(), original.codec());
        assert_eq!(changed.padding() + stream.len(), 256 + growth);
        assert!(growth <= span);
    }

    #[test]
    fn batch_ignores_unchanged_bytes_across_raw_and_zlib_boundary() {
        let packed = compress(&[29; 4096]);
        let mut map = memmap2::MmapMut::map_anon(8192 + 256).unwrap();
        map[4096..8192].fill(35);
        map[8192..8192+packed.len()].copy_from_slice(&packed);
        let pack = Pack {
            map: map.make_read_only().unwrap(),
            index: vec![
                Entry(0), Entry((1 << 30) | 16),
                Entry((2 << 30) | 32).with_storage(8, 256 - packed.len()),
                Entry((3 << 30) | 33),
            ],
            catalog: 16..16,
            staged: Mutex::new(None),
        };
        assert_eq!(pack.read(8190, 4), [35, 35, 29, 29]);
        assert!(pack.changes(&[(8190, vec![35, 35, 29, 29])]).is_empty());
        let changed = pack.changes(&[(8190, vec![1, 2, 29, 29])]);
        assert_eq!(changed.len(), 1);
        assert_eq!(&changed[&1].raw[4094..], &[1, 2]);
    }
}
