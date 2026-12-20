SUKA 0.10.4 (Apocars fork) by smlmdmlm for Apocalypter • BepInEx 5 x64 • Unity Mono

VIRTUAL GARAGE • Test on a backup save first
F8 opens 20 survival slots. Exit and unload the vehicle before parking.
Cargo and loose items are excluded. Fuel and condition depend on vehicle scripts.
Save normally after storing or summoning. Retrieve vehicles before uninstalling.
In BepInEx/config/com.apocalypter.apocars.cfg, under [VirtualGarage], set
Enabled = false to disable access, or AllowPresetSpawning = true for creative.
Creative files live in BepInEx/config/SUKA/Presets. Share the numbered JSON
files with the required assets. Use only presets from trusted authors.

INSTALL
SUKA replaces the shared Apocars plugin. Overwrite Apocars.dll in place.
Close the game. Extract the Apocars folder into BepInEx/plugins.
Check for BepInEx/plugins/Apocars/Apocars.dll and MoonSharp.Interpreter.dll.
Merge car packages into the same folder and keep the latest shared DLLs.
Each vehicle belongs in Apocars/apocars/<id>/ with its own Lua, GLB and textures.
Keep each linked part Lua and GLB beside the vehicle. Keep one copy of each ID.
Move old standalone copies outside BepInEx before installing their replacements.

PAINT
Back up BepInEx/config/CarRecolorizator.txt. The painter uses the same file.
Move standalone CarRecolorizator.dll outside BepInEx before starting SUKA.
Keep carskins and carmodels beside Apocars.dll or in plugins/CarRecolorizator.
Aim at a part, press Page Up and choose Apply changes to keep the paint.
In BepInEx/config/com.apocalypter.apocars.cfg under [Painter], the defaults are
Hotkey = PageUp
EnableGlbEditor = false
Set EnableGlbEditor to true with the game closed to enable manual GLB swaps
and decoration editing. Off hides stored models and keeps their settings.
Paint and car pack models work either way. Reapply old preferences here.

PAINTER RECOVERY
If unreadable lines are found SUKA leaves the original alone and saves valid
records and new changes in BepInEx/config/CarRecolorizator.recovered.txt.
This file takes priority once created. Back it up alongside the original.
The painter matches current and historical Easy Save IDs. Legacy records without
IDs may recover by proximity or unique model only for cars present at save load.
RestoreUniqueModel applies only to those legacy records.

PLACEMENTS
With EnableGlbEditor on, pick a GLB, position it and Apply changes (or pay)
before switching. Each car remembers each model per part. Remove model keeps
this history. Resetting the entire car with editing on clears it.
Use Export saved placements for this car in the model page. Share the
.sukaposes file in the carmodels root with the GLBs in their original
relative folders. The player selects a GLB on the same car and part to
use the placement. Personal placements win. Reopen the painter after copying.
All wheels start selected. Use Aimed wheel only or individual checkboxes.
Manual wheels start at GLB size. Size changes the rolling radius on supported
NWH hubs. Offsets do not move suspension, and width and grip stay with the
game. Use a copy of the save to verify sizing and removal before wider use.

SAVES
Back up your saves before changing mods. Keep the shared plugin installed.
Unavailable Apocars vehicles are skipped when the cached car list loads.
If vehicles are missing unexpectedly, quit without saving and reinstall them.
Saving after removal can permanently omit the skipped cars. Loose parts may be lost.

SETTINGS
Use Apocasetter or BepInEx/config/com.apocalypter.apocars.cfg.
[Tools] Spawn accepts a vehicle or part ID while in a loaded game.
[Tools] DumpVanilla prepares game data for the Blender add-on.
[General] HotExport checks edits every second and new IDs every five seconds.
[General] VerboseLog enables additional diagnostics.
Check BepInEx/LogOutput.log and BepInEx/Apocars-<id>.txt for details.

Authors can use Blender add-on 0.12.4 to export new vehicles and convert older
packages. Stock parts activate matching fitted models automatically.
Existing shared vehicle packages do not need to be re-exported.
Keep published vehicle and part IDs stable. Repackage old mods includes linked
parts in the vehicle folder. Back up the entire pack before migrating.

BUMPER VARIANTS IN BLENDER
Import and align your GLBs at one mount. Fit selected model assigns the first.
Keep Any vanilla bumper on for a fallback. Turn it off to limit that model to
Vanilla part and any extra items chosen with Add vanilla part.
Select the next model, click Add variant from selection on the same mount
and choose its items. Repeat for other models. Exact assignments win.
For example, assign bumper_1 to chrome, bumper_2 to rally and bumper_3 to
a guard. Add bumper_4 to chrome to make two items use that model.

TESTING 0.10.4
Test both front and rear bumpers on a backup save. With Any vanilla bumper
enabled, attach bumper_1 and bumper_2 in turn. Aim at each new bumper, remove
it and refit it. Repeat with an explicit donor list after hot export. Look for
"bumper removal targets" under VerboseLog when the model has collider helpers.
The original bumper keeps its native colliders and interaction controls.

For missing fitted models, close the game and update the shared plugin.
Leave your car files in place. Try a copy of the save before re-exporting.
Enable [General] VerboseLog and look for Fitted GLB in LogOutput.log.
"mounts bound" confirms a live car has its model rules. "applied Fit_..."
identifies the model selected when an item is installed. No matching donor
means the installed item is outside the configured list. The Blender models
work with EnableGlbEditor off. The switch is only for manual painter models.

Start from a full game restart and a copy of the save. Check the cars, custom
parts, cargo and item condition before saving. Try two stock bumpers on a
custom bumper mount. Test a centred seat, third-person orbit and pedal movement.
When editing, leave the car for a pending hot export to finish. If a populated
mount was removed, restore it in Blender and export again before saving.
To author permanent cargo doors, place each Door point at the hinge axis,
fit its closed mesh and enable Permanent hinge (Rustcargo). Leave the opening
clear of body colliders. These panels do not need a removable item.

Based on Apocars by Maxim Loginov. See LICENSE and MoonSharp.LICENSE.txt.
Vehicle authors and model licensing are listed separately in Vehicle.txt.
