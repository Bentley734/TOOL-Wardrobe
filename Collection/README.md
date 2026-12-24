# TOOL print collection

This gallery documents the previous collection. For current prints, use [Threadline](../Editor/README.md). Read the [newer restore instructions](../Two-Marks/README.md) before running these older scripts.

Open [Gallery.html](Gallery.html) in a browser. Choose **Original prints** to find a garment, then open its card to compare the original with the new print. You can search for TLCT233, TLCT376, cap, or the pack and record number. The swatches show decoded textures on sample colors. The Vice City Leonida before image uses cream to represent the game's ink mask.

- **Red Vice City Leonida tee** gets the Red Bardo boxed print (TLCT233).
- **Leonida Vice City sunset lettering** gets the Riot Festival Bardo box (TLCT376) on record 2/54. The second version at 2/982 has the Kuno box.
- **Black stacked Vice City cap** uses the same white 10,000 Days graphic for both versions, 1,020 pixels across in a 1,024 pixel texture. The previous print was 824 pixels across.

The collection uses 44 front designs based on the [official TOOL store](https://store.toolband.com/collections/t-shirts) and 1,396 other prints drawn from the nine logos. The random selection is saved so clothing stays consistent. Each design fits inside its assigned print area with a clear margin. The print regions come from the stock designs, with the expanded cap area as the exception.

This changes clothing graphics. The base fabrics, garment shapes, inventory names and thumbnails stay as they were. Prints were matched visually since the files contain no reliable wardrobe names. Shared designs can also appear on other garments. The game may tint some graphics, particularly those that previously used color masks. The gallery and file checks cannot verify the final appearance on the character.

## Restore or reinstall

Close VODKA and GTA VI before switching. Keep this folder in place.

1. Run **Restore.cmd** in this folder to return to the previous two-item TOOL version.
2. For the original game graphics, then run **Restore.cmd** in the parent TOOL-Wardrobe folder.
3. To install from original game graphics, run **Install.cmd** in the parent folder first. Then run **Install.cmd** here to restore the full collection.

The switcher checks the SHA-256 hashes before and after each change. It stores the preceding four packs in this folder's **original** directory while the collection is installed. The earlier stock backups for packs 2 and 3 remain in the parent folder's **original** directory. Restore before updating the game or applying another mod to these same packs.

## Verification

- **mix.txt** records the assigned artwork, original format, texture dimensions and print boundaries.
- **verified.csv** records placement, codec, mip count and mean error after decoding each installed print. Ink error is measured across opaque source pixels. Alpha error covers the full fitted region.
- **sources.json** lists the shop reference images and logo names.
- **baseline.csv** and **hashes.csv** identify all three installation states.

Run `target\release\wardrobe.exe audit Collection/mix.txt ../data/ttdb/peds` from TOOL-Wardrobe to repeat the check with the collection installed. The import uses the local TTPF Viewer layout and decoder listed in the parent README.
