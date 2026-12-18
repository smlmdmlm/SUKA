SUKA 0.9.3 (Apocars fork) by smlmdmlm for Apocalypter • BepInEx 5 x64 • Unity Mono

INSTALL
SUKA replaces the shared Apocars plugin. Overwrite Apocars.dll in place.
Close the game. Extract the Apocars folder into BepInEx/plugins.
Check for BepInEx/plugins/Apocars/Apocars.dll and MoonSharp.Interpreter.dll.
Merge car packages into the same folder and keep the latest shared DLLs.
Each vehicle belongs in Apocars/apocars/<id>/ with its own Lua, GLB and textures.
Move old standalone copies outside BepInEx before installing their replacements.

SAVES
Back up your saves before changing mods. Keep the shared plugin installed.
Unavailable Apocars vehicles are skipped when the cached car list loads.
If vehicles are missing unexpectedly, quit without saving and reinstall them.
Saving after removal can permanently omit the skipped cars. Loose parts may be lost.

SETTINGS
Use Apocasetter or BepInEx/config/com.apocalypter.apocars.cfg.
[Tools] Spawn accepts a vehicle ID such as kiri86 while in a loaded game.
[Tools] DumpVanilla prepares game data for the Blender add-on.
[General] HotExport checks edits every second and new IDs every five seconds.
[General] VerboseLog enables additional diagnostics.
Check BepInEx/LogOutput.log and BepInEx/Apocars-<id>.txt for details.

Authors can use Blender add-on 0.11.3 to export new vehicles and convert older
packages. Stock parts activate matching fitted models automatically.
Existing shared vehicle packages do not need to be re-exported.

Based on Apocars by Maxim Loginov. See LICENSE and MoonSharp.LICENSE.txt.
Vehicle authors and model licensing are listed separately in Vehicle.txt.
