# SUKA (Apocars fork)

**SUKA** adds custom vehicles, removable parts and fitted models to **Apocalypter**. It replaces Apocars and keeps your existing car folders and vehicle IDs. Maintained by **smlmdmlm**.

**SUKA**, also known as

- **S**edans, **U**nimogs, **K**amions and **A**utobuses
- **S**upport for **K**ars
- **S**upplier of **C**ars (a.k.a. Supplifier of Cars)
- **S**ubstitute for **A**pocars

Build vehicles and parts in Blender and run them with one shared BepInEx 5 plugin. Players find and fit ordinary game parts. On a car with a matching preset, the part takes on the model, placement and collision its author chose in Blender. Remove it and the original item returns.

**Runtime 0.10.4** · **Blender extension 0.12.4** · [Release notes](CHANGELOG.md) · [Authoring guide](FITTED_MODELS.md) · [Build and test](CONTRIBUTING.md)

**Virtual garage** — Press F8 or choose Virtual garage in the painter. Survival offers 20 slots per save. Exit the car, unload it and disconnect trailers before storage. Save the game after each transfer. Optional creative presets use a separate bank. [Setup, limits and test checklist](VIRTUAL_GARAGE.md). Use a backup save for testing.

**Interaction and collision** — SUKA doors, hoods and trunks get a box on the moving item. With authored collision helpers the extra box is a trigger. Otherwise it is solid and can fill openings. Set General / HingeTargets to false and restart to revert. 

**Change model** — Ordinary replacement GLBs add no physical collision by default. To include collision, export separate mesh objects in the same GLB with names beginning with `collider_`, for example `collider_exhaust_01`. Use one solid mesh per convex piece. Helpers need no material. Boxes use box colliders where possible and other solid helpers use convex hulls. Helpers are hidden and excluded from visual sizing. Invalid helpers are skipped. Existing donor colliders remain. Disable Painter.Features / PartCollisions to ignore packed helpers on ordinary parts. Wheels use rolling radius and gear levers retain stock controls. Seats retain the separate SeatCollisions option, with packed helpers taking precedence over the existing seat fallback.

**Decorations** — Select a placed decoration and tick **Mirror across car (left / right)** below Size for a linked copy.

**Fine tuning** — Type a number next to a slider to centre it on that value. Drag to adjust around it, or type another value to centre again. Physical limits and colour bounds still apply.

**Stance** opens from the painter (Page Up by default), even with model editing disabled. Select Front wheels, Rear wheels or both. An asterisk marks differing values when both are selected. Only edited rows are synchronized. Reset applies to the selected axles. Older single-stance records load on both axles. Height moves the suspension mounts from −15 to +25 cm. Stiffness scales spring force from 40% to 250%. Wheel size scales both the model and rolling radius from 70% to 150%. X moves each side from −10 to +30 cm, so +5 cm adds 10 cm of track. Camber adds up to ±15° to the original tilt, subject to the controller limit of ±16°. Try small changes while parked. Large changes can cause clipping or unstable handling. Back up the painter file before downgrading, since older releases cannot read split settings. Use the usual Apply or payment button if enabled.

**Blender 0.12.4** includes editable wire boxes for the chassis, fitted variants and removable parts. Use the triangles in **Attachment points** to expand individual groups and points. See [editing boxes](FITTED_MODELS.md#editable-collision-boxes). Use runtime 0.10.4 for painter recovery and manual wheel sizing.

**Upgrading from 0.9.4 for missing fitted models?** Start with the shared runtime update and restart the game. Existing Blender-authored fitted groups need no edits. Blender 0.12.4 includes the same runtime for new packages. See [checking fitted GLBs](SAVE_TEST.md#checking-fitted-glbs-after-a-094-upgrade).

**Testing the bumper fix from 0.9.5?** Update the runtime with the game closed. Confirm that an existing manually assigned bumper can be removed. To test the wildcard, enable **Any vanilla bumper** on the first fitted group and export once if your last export used an explicit list.

## Upgrading an Apocars pack

**Use a backup save for the first run.** This build targets the Apocars 0.7.16 runtime and 0.10.1 exporter formats. Test the first load from a fresh game launch before saving. The [compatibility checklist](SAVE_TEST.md) covers the cold start, custom parts, hot export and CarRecolorizator.

- Keep every vehicle and part Lua/GLB pair together with its textures. Preserve the file stems, including case. The vehicle model alone cannot supply meshes originally exported as separate parts.
- Keep one copy of each ID. If the log lists two paths, move the obsolete pack outside BepInEx. When a pack contains its own old runtime, use **Repackage old mods** to migrate it to the shared plugin.
- Existing SUKA save keys stay in use. On load the plugin also recognizes Apocars 0.7.16 references to matching objects in the vehicle and item hierarchies. Deleted items and overwritten saves require a backup.

## Install or update

**Upgrading from Apocars?** Close the game and overwrite the old shared DLL with the one in the SUKA ZIP. Keep `BepInEx/plugins/Apocars/apocars/<id>/` exactly as it is. SUKA intentionally uses the same `Apocars.dll` filename, plugin GUID, config path and Blender extension ID. Use one runtime and one extension at a time.

1. Install BepInEx 5 x64 for the Unity Mono version of Apocalypter. Start the game once, then close it.
2. If you have the full release bundle, unpack it first. Move the standalone `CarRecolorizator.dll` outside BepInEx. Extract `SUKA-0.10.4.zip` into `Apocalypter/BepInEx/plugins`. Install vehicle packs separately.
3. Merge the `Apocars` folders. Keep the newer DLL if versions differ. The shared plugin belongs at `BepInEx/plugins/Apocars/Apocars.dll`. Each car has its own folder, such as `BepInEx/plugins/Apocars/apocars/<id>/`.
4. Load a test save. In Apocasetter or the `[Tools]` section of `BepInEx/config/com.apocalypter.apocars.cfg`, set `Spawn` to the ID of an installed vehicle or part while the game is running. Stand somewhere with clear space ahead. The setting clears after use.

Players only need the game, BepInEx and their chosen car packages. Apocasetter is optional. This update keeps the existing plugin GUID and vehicle save IDs. Cars without custom presets still accept stock parts. Existing shared installs need no re-export.

### Painting and manual models

Aim at a vehicle part, press **Page Up**, choose a colour or skin and select **Apply changes**. The CarRecolorizator painter is built into `Apocars.dll`. Keep the included MoonSharp Lua dependency beside it. With an active standalone CarRecolorizator, SUKA leaves painting to that plugin to prevent two writers.

Back up `BepInEx/config/CarRecolorizator.txt` before updating. SUKA uses this same paint file and preserves stored model placements. Keep your `carskins` and `carmodels` folders beside the plugin or in `BepInEx/plugins/CarRecolorizator/`. Configure preferences in `BepInEx/config/com.apocalypter.apocars.cfg` after the first launch. Reapply any customised preferences from the old plugin there.

```ini
[Painter]
Hotkey = PageUp
EnableGlbEditor = false
```

With the game closed, set `EnableGlbEditor = true` to allow manual GLB replacements and decoration editing. Switching it off hides saved manual models and decorations while retaining their settings. Painting, vehicle packs and [author-defined models](FITTED_MODELS.md#multiple-models-on-one-mount) work in either mode.

### Placement packs and recovery

Set `EnableGlbEditor = true`. Choose a GLB, position it, and apply or pay before switching. Each car remembers the size, rotation, offset and size mode for each part path and GLB path. Use **Export saved placements for this car** on the model page to write a `.sukaposes` file in the root of `carmodels`. Share that file alongside the model subfolders. Reopen the painter and select the matching GLB on the same vehicle model and part. A personal placement wins over a pack. Removing one model keeps its settings. A whole-car reset with editing enabled clears the personal placements.

The wheel editor starts with all hubs selected. Use **Aimed wheel only**, **All wheels** or individual toggles. New manual wheel models use GLB size by default. The wheel controller radius follows the scaled mesh diameter in the hub's Y/Z plane. Grip, width and suspension location stay unchanged.

If the original paint file has unreadable lines, SUKA preserves it and uses `CarRecolorizator.recovered.txt` in the same folder for subsequent saves. Back up both. Paint with a saved identity requires its current or previous Easy Save ID. Proximity and RestoreUniqueModel recovery are restricted to legacy records with no IDs and vehicles present when loading the saved car list. Fresh spawns cannot claim an unloaded car’s paint by model or location. This is shared paint data across saves and cannot restore changes that never reached disk.

### Removing or replacing cars

**Back up the save folder first.** Close the game, leave the shared plugin installed and move the unwanted car directory outside BepInEx. When replacing a vehicle, keep its original ID and make sure only one copy is installed. Renaming a folder inside plugins can leave it discoverable.

On load, SUKA skips unavailable cars it can identify in the cached vehicle list. Check the skip message in `BepInEx/LogOutput.log` and verify the remaining cars before saving. If anything unexpected is missing, quit without saving and restore the old folders. Saving can permanently omit skipped vehicles. Recovery of their loose parts is not guaranteed. See [save compatibility and testing](SAVE_TEST.md).

Older standalone car folders can have their own plugin DLL. Use [Repackage old mods](FITTED_MODELS.md#repackage-old-mods) to generate shared packages. Move each replaced standalone folder out of plugins before installing the replacement.

## Build a vehicle in Blender

Install `Blender-addon-SUKA-0.12.4.zip` through **Preferences → Install from Disk**. The manifest requires Blender 4.2 or newer. The 0.12.4 export tests ran on Blender 4.3.2. Open the **SUKA** tab in the 3D View sidebar with **N**.

1. Choose a stable ID using letters, digits and underscores. Check the game directory. Select the body mesh, choose **Use selected**, then **Set up**.
2. For stock previews, enable `DumpVanilla` under **Tools** in a loaded game. Wait for the dump in `BepInEx/Apocars-vanilla`. In Blender, choose **Export → Build vanilla library**. This optional step reads your game files locally.
3. Add engine, radiator and wheel points. Set steering and power. Add a driver position, view, exit, ignition and solid body collision. Use **Test** to preview a donor.
4. To customize a part, position its mesh on the car, select it, choose **Fit selected model** and specify the vanilla donor. Add collision helpers where needed.
5. Set mass, suspension, braking and spawn rules. Resolve errors in **Export**. **Hot export** updates local files. **Build mod** installs the car locally and creates a shareable ZIP beside the saved Blender file.

The [fitted model guide](FITTED_MODELS.md) covers linked wheels, brake torque, opening doors, seat sleep triggers, headlight textures, exhaust smoke outlets and convex collision. Fitted levers follow the game’s shift joint. Use **Add vanilla part** for more donors and **Add variant from selection** for more models on one point.

## Choose how a part works

| Goal | Blender workflow | In the game |
| --- | --- | --- |
| Give a stock item a new appearance | **Fit selected model** on an attachment point | The donor keeps its identity. **Any vanilla bumper** is on by default for bumpers. Turn it off to restrict the model to the listed donors. |
| Create a removable item | **Make mesh into attachment** or **Making → Attachment** | The item gets its own ID and optional spawn lists. A matching stock donor can also display the linked mesh on that car. |
| Keep a panel permanently attached | Fit the closed mesh and enable **Permanent hinge (Rustcargo)** | The door, hood or lid opens without a detachable item. See [cargo door setup](FIXED_DOORS.md). |

Keep each published item ID stable. Give auto-numbered parts explicit IDs before reordering or removing earlier slots. The repackage tool includes adjacent part definitions linked by `for_car`. Package independent item packs separately.

## Driver and camera

Rebuild the vanilla library once if your Driver preview has no armature. Place **Driver** and **Pedals** under **Attachment points**. Pose the seated player in Pose Mode. SUKA applies the exported bone transforms and keeps the game's pedal actions. The Apocars pose format stores a pose, without an animation timeline.

Under **Collision boxes → Driver's seat**, use **Third-person pivot** for the orbit centre, **Driver's view** for the eyes, and **Exit collider** and **Exit point** for exit clearance. Without an orbit marker, the pivot follows the vehicle centre line at local X = 0. A new marker or permanent hinge needs a new export.

## Performance and diagnostics

With `HotExport` on, the runtime checks known Lua and GLB files once per second and discovers new IDs every five seconds. It waits for a stable pair of file timestamps before swapping. Leave the vehicle to release a pending swap. If a populated mount was removed, restore the mount and export again before saving. Players who never edit vehicles can turn it off in **General** to stop both checks. Restart the game after removing cars.

Check `BepInEx/Apocars-<id>.txt` for assembly warnings. Turn on `VerboseLog` temporarily for fitment and save diagnostics. When reporting an issue, include the vehicle ID, versions, reproduction steps and relevant redacted log lines.

## Credits and licensing

This fork builds on [Apocars by Maxim Loginov](https://github.com/Maxim-Loginov/Apocars). The project code uses the [MIT license](LICENSE). The bundled [MoonSharp interpreter](runtime/lib/MoonSharp.LICENSE.txt) has its own notice. Blender can install UnityPy and CoACD on demand for the optional vanilla library and collision decomposition tools.
