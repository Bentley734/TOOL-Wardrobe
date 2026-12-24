# ViceLine Studio

Open **App\ViceLineStudio.exe** and choose **Wardrobe**, **Businesses**, **Archives** or **World textures**. Keep the app, Editor folder and the rest of TOOL-Wardrobe in place beside the game data. ViceLine Studio uses the Windows .NET 6 Desktop Runtime installed on this PC.

Press **Ctrl+K** to find assets across all sections. Inside Find, **Ctrl+D** stars a result and **Enter** opens it. Use Favorites or Recent to get back to it. Select a surface in a matched 3D world preview to inspect its textures.

## New in 1.16

### Save and resume a project

Press **Ctrl+S** to save your queued work. Open **Projects** with **Ctrl+Shift+P** to switch projects, save a copy under a new name or start a **New session**. ViceLine keeps unfinished work when you switch. A project can include print artwork and placement, world texture drafts, model groups and one pending archive edit. Opening it loads drafts for review without installing them.

The editor checks for changed drafts every four seconds while idle. After an interruption, you can recover the session at startup or find it in Projects. Named saves stay separate from automatic recovery. Keep the `.vlproject` files in `Editor/Projects`.

### Explore the map

Open **Map**, search for a shop, business or area, then select a result or a pin. Drag to pan, scroll to zoom and click a group to see nearby locations. Use **Only this garment** to find shops selling the current selection. A shop with a linked inventory lets you browse items and choose **Open print** or **Edit color**. Some locations have no verified inventory. **Open business assets** takes you to the matching business, whose textures can be shared across branches.

### Copy artwork to linked textures

Start a draft in **World textures**, then open **Linked textures**. Compare other sizes, distant versions, similar artwork and surfaces on related models. Review the thumbnails and select the targets you want. **Queue drafts** creates independent drafts and leaves existing drafts alone. Check each result before using **Apply all**, which includes other pending texture drafts too.

### Manage ZIP packs

Choose **Mods → Add ZIP**, review a supported ViceLine business pack or combined collection, then choose **Add selected**. This creates a local library copy. Existing manual installations stay separate. Close VODKA and the game before enabling or disabling a pack. Use **Preview** to inspect the contents and **Enable** to install them. Shared textures change everywhere they appear.

Only one enabled pack can control an asset at a time. **Disable** restores the previous state and asks you to review any later edits it cannot safely restore. If an install stops partway, disable the pack to restore the completed changes. **Uninstall** removes a disabled pack from the library and leaves the source ZIP intact. Keep `Editor/Mods` and the editor's history folders together with your installation.

## Find clothing shops

Choose a garment in **Wardrobe** or **Archives → Garments** and click the location pin for **Where to buy**. You can copy the shop names, areas, nearby roads and game coordinates or search for a store such as `Bargain World`. Switching variants updates the price and locations. **Matching variant** means an identical model and styling were found under another retail ID. Character outfits and unlisted garments have no confirmed shop link. The catalog cannot check stock or unlocks in a save.

## Choose a theme

Click the palette beside **Find** or press **Ctrl+,**. Hover over a theme to preview it, then click to keep it. You can also use the arrow keys and **Enter**. **Esc** restores the previous choice.

Choose **Studio Lime**, **Vice Pink**, **Atlantic**, **After Hours**, **Amber** or **Graphite**. Your choice stays in `Editor/theme.txt`. Themes leave the artwork, material swatches and model lighting unchanged.

## Install the TOOL + Taco Bell collection

Open **Businesses → Open pack…** in ViceLine Studio. Choose [TOOL + Taco Bell - Threadline.zip](../Business%20Packs/TOOL%20+%20Taco%20Bell%20-%20Threadline.zip) directly. The changes are already present on the computer that exported it.

1. Close VODKA and the game. On a fresh installation allow about 30 GB of free space for backups and staging, in addition to editor setup.
2. Keep **All** selected or choose **Wardrobe only** for the 1,580 TOOL print placements or **Business only** for the 51 Taco Bell entries. Shared prints can appear on other items. Click a design repeatedly to cycle through placements.
3. Choose **Apply selected…** and confirm. Large selections install directly. **Load as drafts** is available for up to 512 entries and 180 megapixels.

The business group includes eight clothing prints, 39 world textures including the menus, distant textures and Pepsi designs, and four model groups for the exterior, interior, dispenser and black employee shirts. Model changes require matching local archives. Restore conflicting garment color edits before switching uniform groups.

Keep the editor history folders. **Wardrobe → Undo install** reverses the clothing group. Restore each model group under **Businesses → Taco Bomb**. World textures install one file at a time. **Undo install** in World textures covers the latest file. Use **Edited** to restore earlier changes individually. A later failure can leave earlier groups installed.

## Archives and garment colors

Open **Archives** for material presets, embedded images and model palettes. Run wardrobe 3D setup for garments and the World textures 3D scan for embedded assets. The first scan can take a few minutes. **Rebuild index** refreshes the current library.

- Open **Garments**, choose **Hats & caps** or another garment type and search by business, item name, ID or original hex color. For example, search for **Taco Bomb** under **Caps** to see both employee caps. The **Shop** and **Outfit** labels distinguish retail items from character outfits.
- In **Wardrobe**, select the garment and use **Hat color**, **Shirt color** or **Color…** to jump to its fabric preset. Plain garments can load their 3D model on first selection. A garment that uses only texture or tint data may have no editable preset.
- A preset change applies to every outfit using the selected record. Hover over the **Shared** notice to see linked item IDs. Check the resource and IDs before applying a change. Print edits stay separate.
- Select **Pick…** or type a six-digit hex color. The list shows the closest existing game presets first. Enter an eight-digit preset ID to find a specific set of colors. The mesh shows an estimate of the primary fabric where a matched garment is available. The swatches show the other material colors. The **Installed** view reads the actual preset from the archive. The wardrobe print browser can still show its cached shade.
- **Textures** lists images stored in texture dictionaries and models. Choose **Save original PNG**, edit it and keep its exact pixel dimensions, alpha and slice order. **Replace from image** previews the encoded result. Changed HDR and high-precision pixels use 8-bit input.
- **Palettes** shows the one-row color lookups stored in individual models. Click a swatch to edit RGB with its existing alpha or import an exact-width, one-pixel-high RGBA PNG. Other copies of the same key have separate entries. The use of each swatch depends on the model's material.
- Use **Check fit and apply…** with the game closed. Threadline checks the resource, fits the compressed bytes into the original space, verifies the content and asks for confirmation. A complex image may exceed the budget. Try a simpler image or a different preset. Optional 7-Zip and Python Zopfli installations can improve compression.
- Keep **Editor/Archive backups**. **Edited here** shows records with backup history. Choose **Restore original**, then **Check fit and apply…** to restore just the selected record to its state before the first archive edit. These edits are separate from business ZIPs and World textures undo.

## Find staff uniforms and business graphics

Select **Businesses**. Search by name, print ID or item, then choose **Uniforms** to narrow the list. The original thumbnails help identify artwork even when you have already edited it. Open a card to jump to the matching print and outfit. Return to **Businesses** to pick the next piece.

- Open **Taco Bomb → Counter screens** for the six overhead menu panels, numbered from left to right. They also appear under **Menus**. Search for **Burrito Binge**, **Favorites** or **Cheese Bombs** to find a panel by name.
- Use **Save original** to export a 1024 × 512 PNG. The game displays it on a 16:9 screen. Check the shape in **View in 3D**. Threadline converts the image back to the screen’s HDR format when you apply it. Transparent areas become black unless you select **Overlay** to keep the installed background.
- For **Taco Bomb**, choose **Staff cap** (0-1461). The front and the small rear marks share a page on both employee models. Replacing the front clears those rear marks. Save the original first if you need them.
- The employee polo has separate prints for the front emblem (2-1078) and back slogan (2-631). The shop cap uses other IDs (1-272 and 3-144).
- **Shared uniform pieces** and **Base fabrics** can affect multiple outfits or businesses. A base fabric opens in **World textures**. To change only a logo, choose its print instead. Menus, signs and other identified business assets open in the same world editor.
- Some outfits use material colors, masks or embedded artwork without a separate print. The directory covers identified links. **Flat** means you can edit the texture without a verified model preview. **3D estimate** marks a placement inferred from the mesh and layer transforms. Check the result in game.

Choose **Shop logo** on the Taco Bomb staff cap to copy your saved shop front (1-272) into the queue. This fits the design on the front of both employee caps. Choose **Undo** to remove the draft, or **Apply changes** to review it before installation.

[Business directory](Preview/Businesses.png) · [Original staff cap](Preview/StaffHat.png) · [Copied front logo](Preview/StaffLogo.png)

## Replace a billboard or world texture

1. Open **World textures**. Start with **Billboards & ads** and search for **Paradise Taxi** or **#8256**. For other images, choose a category or **All textures**. Search by pack, size, format or ID, for example **maps_7**, **2048x1024** or **BC1**. Use the pack name with the ID to distinguish records across packs.
2. Select a thumbnail and click **Enlarge** to inspect the whole texture. **Save original** exports a full-size PNG for editing. **Export PNG** saves the image currently on display.
3. Drop an image into the editor. **Fill** crops the edges as needed, **Fit** leaves transparent margins, **Stretch** fills the page by changing the proportions and **Overlay** places your artwork on the installed image. Use **Keep top strip** on supported ads to preserve unused space. An image matching the full texture dimensions replaces the whole page by default.
4. Compare **Original** and **Preview**. Close VODKA and GTA VI. **Apply texture** installs one draft. When two or more drafts exist, **Apply all** reviews every world texture draft, including restores and filtered-out textures. Uncheck any you want to keep for later in this session. **Undo install** reverses the last batch together. If a pack fails, completed packs remain undoable and unfinished drafts stay queued.

The local object index is ready to use. Opening a new object for the first time can take a few seconds. Keep **work/WorldModels** and **work/objectindex** in place to reuse the local previews.

Choose **License plates** to browse by state, design or year. The game adds registration numbers separately. Other collections group road signs, car graphics, food and drink, storefronts and more. Try **All textures** to include results outside the current collection.

Select **3D** to filter for model links. Double-click a marked tile or click **View in 3D**. Drag to rotate, scroll to zoom and hold Shift while dragging to pan. **Find texture** frames the print. **Full model** shows the surrounding object. Use **Isolate** if other geometry blocks the view. The upper arrows cycle textures and the lower arrows switch models that share the texture. Compare **Original** and **Preview** as you edit. Press Esc to return to the library.

Some textures have no supported model, or a linked model may have no usable surface. You can still edit the flat image. One image may contain several graphics, and edits affect every object using that texture. In-game lighting, cropping and compression can change the final appearance. The browser lists supported 2D records up to 4096 × 4096 in recognized packs.

**Undo install** in World textures reverses the most recent world install. For an older edit, open **Edited**, select the image, choose **Restore original** and confirm **Restore texture**. Wardrobe edits have separate backups and undo controls.

Keep **Editor/WorldHistory**. Threadline backs up the whole pack as it was before your first edit, including any existing modifications. A pack can be several gigabytes. Allow space for the backup and a temporary copy when installing.

![Threadline browsing the local ad library](Preview/World.png)

## Save an original print

Select a print or click a layer on a garment with two prints. Click **Save original** or press **Ctrl+Shift+S** and choose a PNG location. The suggested name includes the print ID. The file comes from the original game backup and keeps the full texture size and transparent margins. This works even when a replacement is installed, queued, hidden or on screen.

For prints that use game-assigned inks, **Save as type** offers two options. **Editable PNG** uses the selected garment’s ink colors, or white ink when there’s no palette. **Raw mask PNG** keeps the original color channels. These channels control the game’s inks and can look green or multicolored in a paint program. Choose the editable version to recolor and reuse the print.

Edit the PNG and drop it back on the same print ID. Threadline trims transparent margins and fits the visible design on import. Check the position before applying changes. **Export PNG** still saves the artwork in the current comparison view.

## Try a folder of designs

Select a print and use the strip below the model to try images from the [Artwork folder](../Artwork). Your starter set includes 61 files. Click the folder button, press **Ctrl+Shift+O**, or drop a folder onto Threadline to switch collections. The app remembers the selected local folder.

- Click the arrows or press **[** and **]** to cycle through the images in filename order. The list wraps around. Threadline reads SVG, PNG, JPEG, WebP, BMP and TIFF files at the top level of the folder.
- **Use image** queues the design on the selected layer. Then adjust its size, ink and placement. **Ctrl+Z** undoes the edit. Press **Esc** or click **×** before committing to return to your previous preview.
- Browsing leaves your queue and game files alone. Dropping an individual image still queues that file directly.

[See a folder preview](Preview/Artwork.png)

Open an SVG directly or try your [nine vector logos](../TOOL-Logos/SVG). Threadline renders the SVG as a PNG in memory, preserves transparency, and fits the artwork to the print. The source SVG stays unchanged. Use **Export PNG** if you also want a PNG file. Embed any linked images before importing.

## Inspect a garment

Wardrobe opens on **3D**. It uses local clothing meshes and the game's texture coordinates, print transforms, masks and clipping data. The library lists print IDs. The **Garment** menu and arrow buttons switch between the shop and character outfits that share the selected print. Search by garment, original lettering, design, product code, print ID or garment ID. The left thumbnail is the original print. The right thumbnail is the installed or queued artwork.

- Choose **T-shirts**, **Caps**, **Bandanas** or another type from **All garments** below search. The type also filters the garment arrows. To review the full queue, clear search and return to **All garments**. Installing a shared print affects every fit using it.
- Drag the model to rotate. Scroll at the point you want to zoom into. Hold **Shift** and drag to pan. Double-click to reset the current angle.
- **Find print** picks the clearest of six views. **UV area** highlights the usable print area in green. **Print** shows flat artwork on a transparency grid.
- **Original** above the model compares the stock graphic. **Preview** shows the current installation and any queued images. Edits update the model immediately.
- **Load fabric** reads a shop garment's detailed material from the local game archives and caches it on this PC. It can take several seconds. **Preset shade** uses the garment's base texture and a color approximation. Character outfits stay in this mode.

## Extend a print

Turn on **Extend UV area** to use spare texture space on the selected print. The game receives the expanded artwork when you apply. Toggle **UV area** to see the original region in green and extra mapped fabric in cyan. The garment's mesh, seams and masks still limit coverage. Check each fit in 3D. **Full UV area in use** means there's no extra texture space.

Turn on extension or click **Center & fit** to measure the selected garment’s usable fabric. The result can be below 100% so the entire image has room. Different fits of a shared print use the same placement. Switching garments preserves your edit until you click **Center & fit** again. In flat view without a model, the editor can only fit to the texture.

Try **3-1080** with a square image. [See the result](Preview/Garments.png) or [check the guide](Preview/UV.png).

## Work with print layers

**Print layers** appears on garments with two editable print IDs. Search for **0-290** to open the women's baseball cap. Select **Crest** (3-1376) on the left or **Lettering** (0-290) on the right. Each row selects a different print on the same model, keeping your camera angle and zoom. Drop a file on either row to replace that print directly. You can adjust the size, position and ink separately for each one. Try **2-54** and **2-982** for two prints that overlap on the same tee.

- Use the eye on each row to show or hide that print on the model. **Hide all** shows the bare garment and **Show all** restores the layers. This works in both **Original** and **Preview**. Visibility is local to that garment during this session. The flat **Print** view and **Export PNG** still show the selected artwork.
- Eye buttons only affect the model. Installing queued changes includes edits to hidden layers. Editing a hidden layer reveals it so you can see the change.
- To remove a print in the game, select its row and choose **Blank**. You can queue a blank for either print or both. Check **Queue** before applying. A blank affects every garment that uses the same print ID. Search **blank** to find installed blanks.
- Each print keeps its original area. Hiding the crest leaves the lettering in its own position. You can change the artwork inside that area without moving the other print.

[View the cap controls](Preview/LayersOriginal.png) · [See one layer replaced and the other blanked](Preview/Blank.png) · [Check the black cap seam](Preview/Aligned.png)

| Example | Print ID | Placement |
| --- | --- | --- |
| Vice City Leonida | 3-1080 | Red crew tee, also used on other cuts |
| Vice City cap | 3-854 | Black baseball cap and other variants |
| Leonida State College | 3-1376 and 0-290 | Left crest and right lettering on the cream cap |
| Stacked Vice City | 2-88 | Sweatshirts and tank |
| Back print | 1-1023 | Back of a black crew tee |
| Masked artwork | 0-5 | Sweatshirt |
| Footwear | 0-610 | Select garment 570e59da and view from above |

## Coverage and limitations

The local library contains 2,511 prints. Of these, 2,198 have a 3D preview across 5,242 placements. The other 313 remain editable as [flat records](Flat-records.csv). The business directory includes 374 distinct employee prints and 54 base fabrics across 129 businesses and staff groups. A single print or fabric may appear under multiple employers. Opening the directory leaves the installed game files unchanged.

Threadline aligns small differences in the print coordinates on matching panel edges, including the center seam on the black cap. This correction applies to the preview only. The in-game mesh stays unchanged.

The preview shows the model at rest. Folds during animation, character fit, lighting, shader tints and material layers outside the editable collection may differ in the game. Plain garments and graphics built directly into a material stay outside this print library. Art and Logos describe the included TOOL assignments. Search for **custom** to find installed custom images.

Threadline reads the local model catalog and GLB files prepared with [SixNG](https://github.com/holdmysocks/SixNG). Keep **work/Models**, **work/lookup**, **tools/sixng**, and the original backups in place. The local model cache and source archive copies take roughly 12.6 GiB. Keep these game assets private. The mesh and material cache is specific to this installation.

## Replace artwork

1. Select a print. Drop an SVG, PNG, WebP, JPEG, BMP or TIFF onto the editor or click **Drop an image or browse**. For a cutout, use transparent artwork. An opaque background prints as part of the image.
2. Use Source for full color. White and Black use the image's opacity as a stencil. Adjust print size and position. Adjust from 10% to 300%. Above 100% the design zooms proportionally and the edges crop. Pan to choose the visible portion. **Center & fit** keeps the selected area and positions the design within it. Reload your original image to recover cropped edges after installing.
3. Repeat for other records and check **Queue**. **Discard edit** removes the selected draft. Closing the app discards uninstalled drafts after confirmation. **Export PNG** saves the print shown in the selected comparison view.
4. Close VODKA and GTA VI before clicking **Apply changes**. Confirm and wait for the verification message, then start the game normally. Previews are live in this editor. Changes in the game require relaunching it.

## Undo and redo

Use **Undo** (Ctrl+Z) or **Redo** (Ctrl+Y or Ctrl+Shift+Z) to step through changes across prints. A slider drag counts as one change. This includes replacements, placement, ink, visibility, blanking, restoring a print and discarding a draft. Hover over a button to see which print it will affect. While typing in Search, the shortcuts edit your search text.

History holds up to 48 recent actions in each direction, with fewer for large images. A new edit clears redo. Closing the editor or completing an installation clears this history. **Undo install** is separate and uses the saved pack backups.

Use Ctrl+F for search, Ctrl+O for an image and Ctrl+Enter for the installation confirmation.

## Restore

**Original** under **Replace print** in the right panel queues the vanilla artwork for that record. **TOOL pack** queues an included design when available. New uniform records default to their original print. **Undo install** restores the preceding wardrobe installation. Clear any waiting edits before using it. **Reset wardrobe edits** restores the included TOOL collection from Editor\baseline.

An install can store roughly 0.5 GB per affected pack in Editor\History. Keep this folder, installed.json, the original pack backups and Editor\baseline. Threadline verifies the four game packs and refuses unknown file versions. For a full uninstall, first restore the included collection, then follow [the collection restore steps](../Two-Marks/README.md).

## Build and check

Publish Threadline.csproj in Release mode to the App subfolder. Build the Rust wardrobe project offline in its parent directory and copy the release wardrobe.exe into Editor. Copy threadline-svg.exe from the public Threadline release into Editor for vector imports. Run Threadline.exe --check --business --world before any custom edits to exercise the catalog, views, queue, image formats, placement, ink, layer combinations, blanks, undo and redo without installing anything. The check writes previews under Editor\Preview.

