# TOOL wardrobe · Two marks

Open [Threadline](../Editor/App/Threadline.exe) to browse, preview or replace prints. See the [editor guide](../Editor/README.md).

The installed collection covers 1,593 selected graphics across four packs. It includes 44 full-color [store designs](https://store.toolband.com/collections/t-shirts), 12 placements of the supplied blue face design and 1,537 monochrome prints. The two standalone designs use the supplied [angular SVG](https://cdn.freebiesupply.com/logos/large/2x/tool-logo-svg-vector.svg) and the original 2006 WebP. Both stacked Vice City graphics use the white 1,020-pixel print. The garment catalog identifies **3-854** as the cap and **2-88** as a sweatshirt and tank print.

We added 163 likely clothing graphics, including alternate and worn marks, and returned 10 ambiguous or unrelated earlier selections to stock. Existing prints can be on either side of an item. The game also reuses graphics on other garments. The first selection relied on visual matches. Threadline’s 3D catalog subsequently identified 180 of those replacements as body or head decorations and 7 as supporting textures. See [the flat records list](../Editor/Flat-records.csv) for all entries that lack verified 3D placement. The model viewer does not change the installed collection.

## Restore or reinstall

Close the game and VODKA. If you used Threadline, use **Reset all editor changes** to get back to this exact version and close the editor before using the scripts.

1. Run **Restore.cmd** here to return to the previous nine-logo and store collection.
2. Run **Restore.cmd** in the sibling **Collection** folder to return to the original cap and tee edit.
3. Run **Restore.cmd** in the parent **TOOL-Wardrobe** folder to return to vanilla.

To reinstall after a full restore, run the Install scripts in reverse folder order. Do not delete backups. Each script checks the pack hashes before switching.

The record list, artwork inputs, print coordinates, decoded swatches and audit results are in this folder. Run the following from TOOL-Wardrobe while this exact version is installed to verify every replacement and mip level.

    Editor\wardrobe.exe audit Two-Marks/mix.txt ../data/ttdb/peds

