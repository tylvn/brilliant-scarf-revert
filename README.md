# Brilliant Scarf Revert

**English** | [简体中文](README.zh-CN.md)

A standalone mod for **Slay the Spire 2** that reverts the Ancient Relic **Brilliant Scarf** to its pre-nerf value (Beta v0.113.0), using three independent guard layers so the effect can never silently stop working.

| | Official v0.113.0+ (nerfed) | This mod |
|---|---|---|
| Trigger | The **6th** card you play from your hand each turn is free | The **5th** card you play from your hand each turn is free |
| Relic counter | `x / 6` | `x / 5` |
| Relic description | "6th card" | "5th card" (all 17 languages updated) |

> Background: in Beta v0.113.0 (2026-11-12), Mega Crit nerfed Nounpepuh's Brilliant Scarf from "5th card" to "6th card". As of v0.115.0 it has not been reverted.

## Installation

Subscribe to the [Steam Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=3866333352), or download `BrilliantScarfRevert-1.2.0.zip` from [GitHub Releases](https://github.com/tylvn/brilliant-scarf-revert/releases) and extract it:

```
BrilliantScarfRevert/
├─ BrilliantScarfRevert.json   # mod manifest (622 B)
├─ BrilliantScarfRevert.dll    # three-layer guard patches (Harmony, 15.9 KB)
└─ BrilliantScarfRevert.pck    # localization overrides for 17 languages (3.8 KB)
```

For manual installation, place the whole `BrilliantScarfRevert` folder into:

```
<Steam>\steamapps\common\Slay the Spire 2\mods\
```

Then launch via Steam's **Play with Mods**. **No framework dependency** — RitsuLib, BaseLib, etc. are not required. To uninstall, delete `mods\BrilliantScarfRevert\`.

## How it works: three independent guard layers (v1.2.0)

Decompiling `sts2.dll` (v0.115.0) shows that every Brilliant Scarf behavior reads the same dynamic variable, `DynamicVars.Cards`:

- `ShouldModifyCost`: sets the cost to 0 when `CardsPlayedThisTurn == DynamicVars.Cards.BaseValue - 1`;
- `ShowCounter` / `UpdateDisplay`: displays the counter up to `DynamicVars.Cards.IntValue`;
- that variable originates from `new CardsVar(6)` in `BrilliantScarf.CanonicalVars`.

Instead of relying on a single patch, v1.2.0 installs three **mutually independent** protections. If any one layer fails to install (for example after a game update renames a member), the others still keep the effect alive:

| Layer | Patch target | What it does | Failure modes covered |
|---|---|---|---|
| 1. `CanonicalVars` | `BrilliantScarf.CanonicalVars` getter (resolved dynamically by type name, so a namespace move is handled) | Changes the freshly created `CardsVar(6)` to 5 in place and reuses the instance | Primary activation path |
| 2. `DynamicVarsGuard` | `RelicModel.DynamicVars` getter | Every time Brilliant Scarf's `DynamicVars` is read, self-heals `Cards` back to 5 if it differs; logs the first verification / self-heal | ① Layer 1 fails (`CanonicalVars` renamed/refactored); ② another mod sets the value back to 6 or overrides `CanonicalVars`; ③ any code path that bypasses `CanonicalVars` |
| 3. `LocalizationGuard` | `LocManager.SetLanguageInternal` | After the game merges the base table and all mod tables, checks `BRILLIANT_SCARF.description` in the `relics` table and restores the 5th-card text from an embedded 17-language table if it does not match | ① Another mod overwrites the entry later in load order; ② the PCK failed to mount; ③ the text still says "6th card" |

Additional details:

- Each patch is installed inside its own `try/catch`. At startup, `godot.log` gets a summary line: `Active: 3/3 protection layers installed (CanonicalVars, DynamicVarsGuard, LocalizationGuard)`; if a layer fails, its name and reason are logged explicitly instead of failing silently.
- The first time Brilliant Scarf's `DynamicVars` is read, the log prints `Runtime check passed: BrilliantScarf.DynamicVars.Cards = 5 (5th-card threshold is active).`; if a self-heal happened, it prints `Self-heal: ... Cards var was 6, restored to 5`.
- Description text has a single source of truth (`localization/<lang>/relics.json`). The build generates both the PCK and the embedded table `generated/Descriptions.g.cs` from it, so they can never drift apart.
- Only the minimal 6→5 ordinal change is made (`6th→5th`, `sexta→quinta`, `여섯 번째→다섯 번째`, etc.); the Arabic text already means "fifth" (الخامسة) and is left untouched.

## Memory & performance

| Item | Cost / behavior |
|---|---|
| Disk | 3 files, ~20 KB total (dll 15.9 KB + json 0.6 KB + pck 3.8 KB) |
| Allocation per patch call | **0 bytes** (measured with `GC.GetAllocatedBytesForCurrentThread()` over 10,000 calls for layers 1 and 2) |
| Extra resident memory | ~2–3 KB (17 embedded descriptions + cached `Type` reference + 3 Harmony patches; no cached collections, no threads, no textures/nodes/scene resources, no per-frame hooks) |
| Execution frequency | Layer 1 only when `CanonicalVars` is read (once per `RelicModel` instance); layer 2 does a single type check on each `DynamicVars` read (returns immediately for non-scarf relics); layer 3 only on language load/switch |
| Localization | From the PCK, the game parses only 2 JSONs ("current language + English fallback"); the embedded table simply carries the same texts in the DLL as a fallback |

> In short, trading a little memory for stability here costs only KB-scale memory: the reliability comes from redundancy and self-healing, not from caching.

## Verification (v1.2.0)

- `dotnet build`: 0 warnings, 0 errors; the output contains only the 3 mod files and never bundles `sts2.dll` or `0Harmony.dll`.
- 17/17 isolated tests passed (referencing the real `CardsVar` / `DynamicVarSet` / `LocTable` types from `sts2.dll`):
  - Layer 1: the same `CardsVar(6)` instance becomes `Base/Preview/Enchanted = 5`, idempotent, 0 bytes allocated over 10,000 calls;
  - Layer 2: `Cards=6` self-healed to 5 (`IntValue=5`), no-op when already 5, no error when the `Cards` variable is missing, 0 bytes allocated over 10,000 calls;
  - Layer 3: embedded table matches `localization/*/relics.json` for all 17 languages; all 17 "6th card" strings corrected and idempotent; Chinese 6→5 correct; unknown languages untouched; missing table/key does not throw.
- Headless launch of game v0.115.0:
  - `[BrilliantScarfRevert] Active: 3/3 protection layers installed (CanonicalVars, DynamicVarsGuard, LocalizationGuard). Brilliant Scarf threshold = 5.`
  - `Found loc table from mod: zhs relics.json. Merging with base loc table`
  - `[BrilliantScarfRevert] Localization verified for 'zhs': Brilliant Scarf description already shows the 5th-card text.`
  - No errors related to this mod.
- Layer 2's `Runtime check passed` / `Self-heal` messages appear the first time the game reads Brilliant Scarf's `DynamicVars` (e.g. opening the relic compendium or obtaining the relic); a headless launch does not open the compendium, so they are absent from that log.

## Note on the 2026-12-30 startup crashes

Two `SlayTheSpire2.exe` crashes recorded in the Windows Event Log (05:57:30 `ucrtbase.dll`, 06:01:24 `coreclr.dll`, both `0xc0000005`) both ended with native allocation failure `ERROR: Parameter "mem" is null. at: alloc_static (core/os/memory.cpp:111)`, while `StatTheRelics` was loading 553 run histories and while `MoreFoolAnimations` was pre-decoding tarot textures respectively. At the time only 0.77 GB of 7.85 GB RAM was free and the commit charge was 26.7 / 31.9 GB. This was a startup peak OOM unrelated to this mod. Closing memory-heavy applications before launching (or temporarily disabling those two mods to verify) is recommended.

## Repository layout

```
BrilliantScarfRevert/
├─ BrilliantScarfRevert.csproj   # net9.0 class library; references game's sts2.dll / 0Harmony.dll (Private=false)
├─ ModEntry.cs                   # [ModInitializer] entry: installs the 3 guard layers and logs a summary
├─ RelicValuePatches.cs          # Layers 1 & 2: in-place CanonicalVars value + DynamicVars read self-heal
├─ LocalizationPatch.cs          # Layer 3: verifies/restores description after loc tables are merged
├─ generated/Descriptions.g.cs   # 17-language embedded table generated by build.py from localization/*/relics.json
├─ BrilliantScarfRevert.json     # mod manifest (id/has_dll/has_pck/min_game_version...)
├─ localization/<lang>/relics.json  # 17-language description overrides (single source of truth)
├─ tools/build.py                # one-shot build: generate embedded table → dotnet build → pack PCK → dist + zip
└─ dist/                         # build output (gitignored)
```

## Building from source

Requires the .NET 9 SDK and Python 3. `build.py` looks for `dotnet` in this order: `--dotnet`, the `DOTNET_EXE` environment variable, `../.tools/dotnet/dotnet.exe`, then `PATH`. The game directory defaults to the Steam Windows path and can be overridden with `--sts2-dir`:

```bash
python tools/build.py                              # generate embedded table + build into dist/
python tools/build.py --install                    # build and copy into the game's mods/ folder
python tools/build.py --sts2-dir "D:\Steam\steamapps\common\Slay the Spire 2"
python tools/build.py --dotnet "C:\path\to\dotnet.exe"
```

## Notes & caveats

- **Game version**: `min_game_version` is set to `0.113.0` (the version that introduced the nerf). Main-branch v0.111.x never had this nerf, so the game disables the mod there by design.
- **Game updates**: the three layers resolve members dynamically by name and install independently; even if one target is renamed, the remaining layers keep the effect active and `godot.log` names the failed layer. If all three fail (e.g. the relic is completely reworked), the log will read `Partially active: 0/3 ...`, at which point the mod needs an update.
- **Multiplayer**: the manifest declares `affects_gameplay: true`, so all players must install the same mod in multiplayer.
- **Achievements / stats**: as with other mods, enabling it disables official achievement and stat uploads, and modded saves are kept separate from vanilla.
- If you also use another balance mod that changes Brilliant Scarf (such as the R13 toggle in STS2-Balance-MOD), layer 2 will pull the value back to 5 on every read. With both enabled, this mod takes precedence — it is recommended to keep only one.
