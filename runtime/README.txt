SUKA 0.9.4 (Apocars fork) by smlmdmlm for Apocalypter • BepInEx 5 x64 • Unity Mono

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

Authors can use Blender add-on 0.11.4 to export new vehicles and convert older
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

TESTING 0.9.4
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
