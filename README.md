# TOOL-Wardrobe

Source for the original local wardrobe workspace, including the .NET 6 edition of ViceLine Studio 1.16.1, the Rust texture reader, collection and two-mark installers, and authoring scripts for catalogs, business lookup, object indexing, model matching and garment placement.

This edition requires **an existing private workspace**. For a fresh editor setup, see [ViceLine Studio](https://github.com/Bentley734/ViceLine-Studio). For the standalone workspace importer see [migrate_data.py](https://github.com/Bentley734/ViceLine-Studio/blob/e9b4c324945ee01c2f71defd3fae231ae11491e5/standalone/README.md).

## Build on Windows x64

Use .NET SDK 6.0.428 with Windows Desktop, a Rust toolchain supporting Edition 2024 and the MSVC C++ build tools. The original application targets .NET 6. Use this build for archival compatibility. Check out [ViceLine Studio at e9b4c32](https://github.com/Bentley734/ViceLine-Studio/tree/e9b4c324945ee01c2f71defd3fae231ae11491e5/standalone/Editor) beside this repository for its ViceLineStudio.ico and ViceLineStudio.png inputs, or put your own matching icon and PNG in Editor and omit the property below.

~~~powershell
$branding = (Get-Item ..\ViceLine-Studio\standalone\Editor).FullName
dotnet publish Editor\Threadline.csproj -c Release -o Editor\App "-p:ViceLineBranding=$branding"
cargo test --release --locked
cargo build --release --locked
Copy-Item target\release\wardrobe.exe Editor\App\wardrobe.exe
~~~

For vector imports, build the SVG utility from ViceLine Studio and place threadline-svg.exe in Editor. Install [SixNG](https://github.com/holdmysocks/SixNG) locally under tools/sixng. Use Node.js 24, Python 3.10+ and PowerShell 7 for the authoring tools. The business classification probe in work/bizworld builds separately with the .NET 6 SDK and expects local reader listings. Its assertions refer to the original catalog version. Most work scripts are intermediate authoring steps tied to the original input layout.

Stored and zlib data are supported in the public build. The optional local-bcpack feature needs your own licensed bcpack-tables.bin. See the [decoder notice](tools/ttpf-viewer/vendor/victory-bcpack/NOTICE), [viewer license](tools/ttpf-viewer/LICENSE) and [other notices](THIRD-PARTY.txt).

## What to keep privately

The expected working layout is **game/TOOL-Wardrobe**, beside game/data and game/levels.rpf. Keep the entire original working folder, including Editor history and projects, the unchanged packs, mod replacements, artwork, licensed format tables, game-specific indexes, extracted models and material caches. These files do not come from a source checkout. Rebuilding the editor does not reconstruct your installed state. Use a separate working copy when testing any switcher. The command files and historical guides assume the corresponding payload and backups are present.

See the [legacy project notes](LEGACY.md), [collection](Collection/README.md), [two marks](Two-Marks/README.md) and [editor guide](Editor/README.md). The project file retains its old Threadline name and now produces ViceLineStudio.exe. Older executable paths in these notes refer to historical layouts.
