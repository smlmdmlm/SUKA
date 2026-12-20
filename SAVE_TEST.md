# SUKA 0.10.4 attachment persistence test

This build keeps the existing vehicle prefab IDs. It preserves SUKA's stable local Easy Save IDs and translates matching Apocars 0.7.16 references during loading. Fitted donors stay game-owned. Separately exported parts have their own prefab IDs. SUKA does not reconstruct missing items or edit save files on disk.

## Before changing vehicle mods

Keep the shared SUKA plugin installed when removing individual cars. Version 0.10.4 checks the cached vehicle list at load time and skips unavailable Apocars vehicles. Saving afterwards can permanently remove those vehicles and their attached items. Check the surviving cars before saving.

Back up the entire save folder before changing mods. Test new cars in a separate slot. If cars are missing, quit without saving, reinstall the original mods and check again. If you already saved, you may need a backup from before the change.

## First pass for a tester

Start on vanilla with one shared plugin and a backup of the full mod pack. Record versions and check for duplicate asset IDs. Keep this copy of the save unchanged for repeat runs. Enable verbose logging and use a separate working copy.

1. **Cold start.** Close the game completely. Launch and load once, without returning to the menu. Check for `ES3 prefab vehicle/` and `ES3 prefab part/` entries before any skips. Verify every expected vehicle, including duplicates of the same model. Repeat with HotExport off. A readiness warning or unexpected skip is a reason to quit without saving.
2. **Old items.** Use a car exported by Apocars 0.10.1 with a linked bumper, hood and doors. Check each item in place, detached, and on the ground. Spawn the custom part by ID. Test two different vanilla bumpers on the same configured mount. Each should use the custom appearance and recover its original appearance when detached. Test an exact donor opt-out separately.
3. **Driver.** Use a centred seat with no pivot, then an explicitly offset pivot. Check camera orbit and zoom, first-person eyes, entering and exiting, arm pose and pedal motion. Open and close a removable panel.
4. **Hot export.** Park with an engine, wheels, attached door and nested cargo. Export a part and the car, then export twice while seated. Exit, wait a few seconds and check for duplicate items, lost cargo, stale collision and changed fuel. If a populated mount was removed, restore it and export again before saving.
5. **Permanent panels.** Test both leaves of a [cargo door pair](FIXED_DOORS.md). Check the wrench, collision, clearance and reopening after reload. A permanent panel has no separate item to spawn.
6. **Persistence.** Save to the working copy only after verifying the above. Fully restart and compare names, counts, item condition and attachments. Set `[Painter] EnableGlbEditor = true` and repeat with a manual CarRecolorizator model applied. Verify that the manual replacement takes precedence and its stored settings survive.

7. **Paint.** Move the standalone painter DLL out of BepInEx. Back up the paint file. With the default settings, confirm that Page Up offers paint and skins with no manual model controls. Apply paint, hot export while the window is open, close it and check the new car and its neighbour. Reload and verify paint. Enable the editor, add a model and a decoration, disable it, repaint and then re-enable it. Check their placements.
8. **Variants.** Test the [three-model example](FITTED_MODELS.md#multiple-models-on-one-mount). Install each donor, save and reload, detach and verify the loose item. Check an unlisted bumper with the fallback both on and off.

For a failure include the first and second launch logs, build reports for the car and part, affected Lua/GLB pairs and reproduction steps. Remove personal paths before sharing publicly.

## Checking fitted GLBs after a 0.9.4 upgrade

Leave the existing car Lua and GLB untouched. Install the new plugin, enable `[General] VerboseLog`, restart and open a backup save. Compare the build lines such as `hinge_door_L: junker_door_FL -> Fit_A_doorFL` with the live car's `Fitted GLB` entries. A successful build alone only verifies the template.

Confirm that all mounts are bound and look for `applied Fit_A_doorFL` on an occupied matching hinge. Visually check the donor, then remove and reinstall it. Test once more after a hot export with a visible change to the mesh. Empty mounts count toward the binding total but have no model to display. A manual replacement or hidden stock mesh can prevent a fitted overlay from taking over.

## Install on Linux

1. Close the game and back up the entire save folder. Use a disposable save or a copy.
2. Run `bash build.sh "/path/to/Apocalypter"` in this source directory with the .NET SDK and Python 3 available. This installs the plugin in `BepInEx/plugins/Apocars` and creates the release ZIPs in `dist`.
3. Check that the BepInEx log reports SUKA (Apocars fork) 0.10.4. For detailed diagnostics set `VerboseLog = true` under `[General]` in `BepInEx/config/com.apocalypter.apocars.cfg` before launch.
4. Look for an `ES3 prefab vehicle/...` line with a nonzero reference count for each car. Existing vehicles loaded by the shared plugin need no re-export. Separate standalone car DLLs containing an older runtime must be rebuilt with the newly packaged add-on to include this fix.

## Retest with newly fitted items

1. Spawn the Volvo, DoorCheck and a Poloska. Fit the same type of wheel on each, and a door with a crate on DoorCheck and the Poloska. For an extra check, use a second Volvo with a different wheel layout. Leave a hinge empty.
2. Allow five seconds for diagnostics. With verbose logging, `ES3 clone` reports the number of mapped hinges on each live car, how many have a scene ID, and the directly fitted item names. The number in brackets beside a hinge is its scene transform ID. A value of -1 means no ID was available at that instant. Nested crate attachment is checked visually.
3. Save, wait for the save to finish and copy the logs. Load again, then also try a full restart. Compare the attached items, their condition, crate contents and the empty hinge. Remove a wheel, save again and check it stays removed.
4. If parts disappear, keep both runs of `BepInEx/LogOutput.log` and `Player.log` plus a copy of the test save made immediately before the failed reload. Avoid overwriting that copy. A complete local mapping alone cannot prove that the game wrote the attachment relationships.

Older saves without the new mappings may require refitting surviving items and saving again. This build cannot recover an item already absent from the save.

## Missing car test for 0.10.4

1. Close the game. Back up the entire save folder and use a copy that still contains all test cars. Keep Apocars/Apocars.dll installed.
2. Move only the test vehicle folders outside BepInEx. Leave the other cars in place. A renamed folder under plugins may still be discovered.
3. Restart the game. Look for "Missing vehicle protection enabled" and then "Skipped ... unavailable Apocars vehicle(s)" in LogOutput.log. Check the list against the cars intentionally removed. A failed export can also make a car unavailable.
4. Verify all vanilla cars, all other modded vehicles and their attachments before saving. If the skip log is absent or anything unexpected is missing, quit without saving and restore the original folders.
5. On a disposable copy, save and reload again. Confirm the surviving cars remain. To restore a skipped vehicle after saving, reinstall it and restore the pre-removal backup.

The filter is for the game's cached PlayMaker car array. It requires a vehicle name and an exact match to the Apocars vehicle prefab hash. It leaves registered prefabs alone and tries to register any existing template missing from the current manager. It does not repair previously overwritten saves, manually edited names, unrelated missing prefabs, corrupt data or the contents of the separate items list. Loose parts from unavailable cars are not guaranteed to return.

### Offline regression test

After building, run this from the source directory with .NET 8. Supply the actual paths and all distinct modded vehicle IDs present in a test save with vanilla cars. This test reads the compiled filter and a copy of the input save, simulates availability combinations, and never writes to the save.

```sh
dotnet run --project tests/MissingVehicles.csproj -- /path/to/Apocars.dll /path/to/Apocalypter_Data/Managed /path/to/SaveGame1.es3 car_a car_b car_c
```
