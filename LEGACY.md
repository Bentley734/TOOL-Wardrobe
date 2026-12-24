# TOOL wardrobe for VODKA

Open [Threadline 1.7](Editor/App/Threadline.exe) to browse or change the installed prints and world textures in 3D. See the [editor guide](Editor/README.md) and [current collection and restore steps](Two-Marks/README.md). The instructions below describe the first cap and tee version.

The game uses the TOOL wordmark from your original WebP on the black stacked Vice City cap, a similar sweatshirt and tank graphic, and the red Vice City Leonida crewneck. Equip the existing garments as usual. The wardrobe thumbnails, descriptions, and garment models are unchanged. Other clothing that uses exactly the same decals may inherit the change.

## Restore or reinstall

1. Close GTA VI and VODKA.
2. Double-click **Restore.cmd** to put the stock prints back. Double-click **Install.cmd** to reapply the TOOL prints later.
3. Start VODKA normally.

Keep this folder beside the game's data folder. The original packs live in **original** while the mod is installed. After restoration, the original packs are back in the game and the modded packs live in **replacement**. The switcher verifies SHA-256 hashes before and after each change and stops for unknown file versions. Restore before updating the game or installing another mod that edits the same packs. These files are specific to this local installation.

## Artwork and checks

**TOOL-decals.png** shows the actual decoded cap and tee masks at half resolution on illustrative colors. The game supplies the final ink and fabric colors. **TOOL-preview.png** is an earlier image_gen concept with different ink colors. Its prompt is in **preview-prompt.txt**. Neither is a gameplay capture.

The material loader uses the original stock lettering channels on both stacked Vice City graphics and the primary fill channel on the shirt. The nine sizes of each decal come from the transparency of **TOOL.webp**. The changes affect only the following 1024 × 1024 BC7 graphics in data/ttdb/peds.

| Pack | Record | Graphic |
| --- | --- | --- |
| decorations_2_3.ttpf | 88 | Alternate stacked cap print |
| decorations_3_3.ttpf | 854 | Stacked cap print with teal fade |
| decorations_3_3.ttpf | 1080 | Arched tee print with Leonida badge |

The replacement files retain the original lengths, catalogs, offsets, and padding. With the mod installed, **node verify.cjs** compares all unaffected bytes with the backups and checks the twelve changed compressed chunks. The Rust utility checks the decoded texture levels with **target\release\wardrobe.exe check ../data/ttdb/peds** when run in this folder.

Texture reading and tile layout use [TTPF Viewer by paryzius](https://github.com/paryzius/ttpf-viewer) in tools/ttpf-viewer. The included project retains its source and license notices. The custom decal importer and fixed-size writer operate on local graphics only.
