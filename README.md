# VopSound - Spanish Navy Compatibility (v1.0.2)

Runtime Harmony compatibility bridge between **VopSound (`3812985631`)** and the Spanish Navy mods for *Sea Power: Naval Combat in the Missile Age*:

- **Spanish Navy Mod (Cold War)** (`3630495619`)
- **Spanish Navy Mod (Modern)** (`3731208477`)
- **Spanish Navy Canarias Heavy Cruiser** (`3791951913`)

No files or audio assets from VopSound or the Spanish Navy mods are modified or redistributed. All hooks are applied in memory at runtime.

---

## Why this mod is necessary

VopSound does not ship `.ini` files or loose audio folders. It hooks Sea Power at runtime through `VopSound.dll`, using hardcoded nation checks, carrier name checks, and helicopter transform-name substrings:

1. **Closed nation list for 1MC and shipboard alarms:** VopSound checks `Vessel.Nation` against US/Commonwealth, Soviet/Russian, and partial German lists. Any other nation—including `Spain`—receives no fallback and stays completely silent for General Quarters, fire/flooding/missile alerts, EMCON, damage control, and the manual 1MC menu.
2. **Carrier Flight Quarters detection:** VopSound only triggers carrier Flight Quarters and hangar fire alarms for hardcoded US carrier/LHA hull names, leaving Spanish flight-deck ships (*Dédalo*, *Príncipe de Asturias*, *Juan Carlos I*, *Galicia*) out.
3. **Helicopter rotor profiles:** `GenericHelicopterDistantLayer.ResolveProfile` matches helicopter types by substring (`sh-3`, `ah-1`, `alouette`, etc.). Spanish `SH-60B` (`spa_sh-60b*`), `AB-212` (`spa_ab212*`), `MD-500` (`spa_md500`), and `S-55` (`spa_s-55`) do not match any pattern, so they stay on vanilla audio with no distant rotor layer.
4. **37 mm / 40 mm AA emitters:** Spanish Bofors 40 mm and 37 mm Flak guns use `AK725_fire_emitter`, whereas `MediumDistantGunLayer.IsMediumGun` only checks for `AK726`, leaving those mounts without VopSound's distant medium-gun layer.

Because all four checks live inside compiled C# code in `VopSound.dll`, they cannot be fixed through `.ini` overrides alone.

---

## What the source code does (`src/VopSoundSpainCompatMod.cs`)

### Entry points and load-order safety
- **`VopSoundSpainCompatPlugin` (`[BepInPlugin]`, `BaseUnityPlugin`):** Loads cleanly under **Keel / BepInEx 5**, declaring a `SoftDependency` on `community.realistic-gun-sounds` (`VopSound`). If `VopSound.dll` is not loaded yet at `Awake()`, a coroutine retries every `0.5 s` (up to 20 s) until `VopSound` appears in `AppDomain.CurrentDomain`.
- **`VopSoundSpainCompatMod` (`IAnchorChainMod`):** Also implements Anchor Chain's entry point so it works whether the user runs Keel or standalone Anchor Chain.
- **Fault isolation:** Every Harmony patch is applied through `SafePatch(...)` inside its own `try/catch` and uses positional parameters (`__0`, `__1`) so minor parameter renames in future VopSound updates will not break startup.

### Summary of the 16 Harmony patches

| Area | Target in `VopSound.dll` | Patch type | Behavior |
|---|---|---|---|
| **1MC & alarms (8)** | `ClearMountEngageTaskPatch.IsUS`<br>`ShipFloodingAlarmPatch.IsUS`<br>`AbandonShipAlarmPatch.IsUS`<br>`FlightQuartersAirOpsPatch.IsUS`<br>`HelicopterEngineStartFlightQuartersPatch.IsUS`<br>`ShipFireAlarmPatch.IsUS`<br>`VesselMissileAlertPatch.IsUS`<br>`EmconAnnouncementPatch.IsUS` | Postfix | Returns `true` when the nation string contains `spain` or `spanish`, enabling the NATO/US 1MC & alarm set on Spanish vessels. |
| **General Quarters (1)** | `GeneralQuartersNationalPatch.HasGqNation` | Postfix | Enables GQ alerts for `Spain`. |
| **Ship announcements (1)** | `ShipAnnouncementScheduler.English` | Postfix | Reads the ship's `Nation` field/property via reflection and enables English/NATO announcements for Spanish ships. |
| **Manual 1MC menu (1)** | `ManualShipAudio.CuesFor` | Prefix | Remaps `Spain` to `"US"` so the manual 1MC cue menu populates for Spanish vessels. |
| **Flight Quarters & hangar alarms (3)** | `FlightQuartersAirOpsPatch.IsCarrierOrTarawa`<br>`HelicopterEngineStartFlightQuartersPatch.IsCarrier`<br>`ShipFireAlarmPatch.IsCVNOrTarawa` | Postfix | Recognizes Spanish flight-deck ships by name (`dedalo`, `principe_asturias`, `juan_carlos`, `galicia`) or by the presence of a `FlightDeck` component on any Spanish vessel. |
| **Helicopter rotors (1)** | `GenericHelicopterDistantLayer.ResolveProfile` | Postfix | When VopSound returns `null`, inspects the transform hierarchy for `sh-60`/`sh60`/`seahawk`/`s-55` (mapped to VopSound's `sh-3` profile), `ab212`/`ab-212` (`ah-1` profile), and `md500` (`alouette` profile). Profiles are queried dynamically from `ResolveProfile` once via a temporary proxy `GameObject` and cached—no internal `.wav` names are hardcoded. |
| **37/40 mm AA distant layer (1)** | `MediumDistantGunLayer.IsMediumGun` | Postfix | Returns `true` when the clip/emitter name contains `ak725`, enabling distant medium-gun propagation for Spanish Bofors 40 mm and 37 mm mounts. |

---

## Installation (ready to test)

1. Extract `VopSound_Spain_Compat/` into `Sea Power/Sea Power_Data/StreamingAssets/`.
2. Enable **VopSound - Spanish Navy Compatibility** in the Mod Manager (after Anchor Chain/Keel, VopSound, and the Spanish Navy mods).

## Building from source

Requires **.NET SDK** targeting `netstandard2.1`. Pass your Sea Power installation folder via `-p:SeaPowerDir` if it is not in the default Steam path:

```bash
dotnet build src/VopSoundSpainCompat.csproj -c Release -p:SeaPowerDir="/path/to/SteamLibrary/steamapps/common/Sea Power" -o .
```
