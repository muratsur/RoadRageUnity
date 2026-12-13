# Licence inventory (PC / Steam release)

Built 2026-12-13 from what the release player actually ships (`build/release_build11.log`,
"Used Assets" section, 4958 MB total), the Unity Asset Store download cache
(`%APPDATA%\Unity\Asset Store-5.x`), ATTRIBUTION/source files in the project and git history.
Not legal advice: each **CHECK** needs the store page or receipt, not this file.

## Blocker

| Shipped | Size | Source | Problem |
|---|---|---|---|
| `Resources/Biomes/CitySampleNYC` (SM_CTY_*, street lamps, bus stops, aspens) | 7 MB, 33 files | Epic **City Sample**, exported from Unreal | Epic sample content is licensed for Unreal Engine-based products only. Cannot ship in a Unity game. **Removed 2026-12-13**: folder moved to `build/not-shipped/` (git-ignored, outside Assets); build 12 contains none of it. Its sidewalk slots are refilled from owned Asset Store packs: NYC Block 6 (lamp posts, traffic lights, manholes, tree grates, bus shelters, trash baskets, news boxes, ad panels, parking meters, hydrants), the NYC-like set's tree and Demo City's bench. Parked cars, crosswalks, newsstands, cafes, scaffolding and work zones had no owned equivalent and are gone. |

## Needs the source before release (no record in the project)

Fab-store content exported from Unreal is fine **if** its Fab listing carries the Standard
(or Professional) licence and is not marked "UE-Only Content" or a legacy UE Marketplace
licence. Check each listing in your Fab library.

| Shipped | Size | What is known |
|---|---|---|
| `Assets/AsianCanal` (+ `AsianCanalPack.asset`) | 470 MB | "Asian Canal Environment", exported from Unreal (`LinkAsianCanalMenu.cs`). **CHECK** Fab listing licence. |
| `Resources/Biomes/` Synthwave, CyberpunkCity, HongKong, HollywoodHills, RedCanyon, RunicForest, ElderTreeGate, JungleRuins, ForestVillage, TireRepair, AlienBiomass, Sewers, IceStation | ~525 MB | Arrived in the initial commit (2026-08-26) with no source note. Folder layout (`Buildings_modules`, `Background_buidings`, `SM_*`) looks like Unreal/Fab environment packs. **CHECK** where each came from. |
| `Resources/Vehicles/PolygonStreetRacer_*`, `SK_Veh_Preset_*` | ~20 MB | Synty POLYGON vehicles by name; not in the Asset Store cache. **CHECK** Synty purchase (Synty's licence allows commercial games). |
| `Resources/TestAssets` (hero truck, log truck, other Rodin cars) | 680 MB | Hyper3D Rodin generations. **CHECK** your Rodin plan grants commercial rights for these downloads. Also flagged too heavy (~500k tris each). |
| `Resources/CountryCars` | 439 MB | Rodin cars ("four Rodin cars" commit). Same **CHECK** as TestAssets. |
| `Resources/Vehicles/JPickup.fbx`, `VP Sport Coupe.fbx` | 1 MB | VP Sport Coupe is likely Vehicle Physics Pro sample content (Asset Store, below); JPickup unknown. **CHECK**. |
| Megascans surfaces (FDR Drive asphalt, pavement, concrete) | small | Credits says Fab Standard License. **CHECK** they were downloaded through Fab, not under the old Quixel/Unreal-only terms. |

## Unity Asset Store (Standard EULA: commercial games allowed, no resale of the assets)

Confirmed in the download cache: vrbn studios Free Buildings Bundle 001 (1.6 GB), MARCINS
NYC-like City Buildings Set + USA Building With Terrace, NoneCG NYC Block 6, Versatile Studio
Demo City, MysticForge European Forests (`Realistic Tree`), NatureManufacture Mountain Trees,
Surdov Vadym Realistic Mobile Car (police cruiser), BxB Multiversal Vehicle Controller, Edy
Vehicle Physics Pro CE, Perfect Games Arcade Car Controller Lite, CreaTuMundo URP Dynamic
Weather, Vefects Trails VFX, Healthbar Traffic Lights System, Jens Roth EpicLeaderboard,
Soma Animus Neon Pulse music, Smashy Tech Hyper Casual UI, Unity particle packs, FMOD for Unity.

Other conditions to meet:
- **FMOD**: free Indie licence needs a registered project (budget under $200k) and the
  "Made with FMOD Studio" credit (already in Credits.txt).
- **PluginYourGames** (Yandex Games / web-store SDK): not a licence problem, but it has no
  place in a Steam build. Remove from the PC build.
- **EpicLeaderboard**: a hosted service; check its terms allow a commercial Steam game.

## Own or open data (fine; attribution already in `Resources/Credits.txt`)

Generated in-project by `Tools/`: Greenwood/B500 roads and terrain, Mosel, Big Sur, Iceland,
Cliffs, Mountains, BlackForest props, ForestFloor, Guardrail, Sky, NycKit, NYCVariants, hero
truck livery, police livery, synthesised audio. Data sources credited: OpenStreetMap (ODbL),
Copernicus DEM, USGS 3DEP, GeoBasis-DE, LGL-BW, AWS Terrain Tiles, ESA WorldCover (CC BY 4.0),
NYC Open Data, NVIDIA SimReady (CC BY 4.0), Poly Haven and ambientCG (CC0), Kenney and
OpenGameArt sounds (CC0).

- **ODbL** (OpenStreetMap roads): the credit is required and present. Data built from OSM
  is a "produced work"; keep the attribution, no further obligation for a game.
- **TextMesh Pro EmojiOne sprites** (CC BY 4.0): credit "Emoji by EmojiOne" if they ship.
- `Resources/Audio/CrashReal`: from the user's own Road Rage 3D project. Fine if that
  recording is yours.

## Trademark risk (not copyright)

- `ManhattanGIS` models named `SM_NYC_EmpireState`, `SM_NYC_OneWTC`, `SM_NYC_Flatiron`: the
  Empire State Building's owner registers and enforces its image as a trademark, and One
  World Trade Center is trademarked too. Generic towers carry no such risk. Keep them out of
  the store page and marketing at least.
- Store copy recommends the name RAMLINE over "Road Rage": search existing Steam titles and
  trademarks for both before the app is created.
