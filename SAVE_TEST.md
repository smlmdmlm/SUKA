# SUKA 0.9.3 attachment persistence test

This build keeps the existing vehicle prefab IDs. It adds stable local Easy Save IDs to the generated vehicle hierarchy before registration. A vehicle's live items remain game-owned. The mod does not create replacement items, edit save files directly or try to guess which missing part belonged to which car.

## Before changing vehicle mods

Keep the shared SUKA plugin installed when removing individual cars. Version 0.9.3 checks the cached vehicle list at load time and skips unavailable Apocars vehicles. Saving afterwards can permanently remove those vehicles and their attached items. Check the surviving cars before saving.

Back up the entire save folder before changing mods. Test new cars in a separate slot. If cars are missing, quit without saving, reinstall the original mods and check again. If you already saved, you may need a backup from before the change.

## Install on Linux

1. Close the game and back up the entire save folder. Use a disposable save or a copy.
2. Run `bash build.sh "/path/to/Apocalypter"` in this source directory with the .NET SDK and Python 3 available. This installs the plugin in `BepInEx/plugins/Apocars` and creates the release ZIPs in `dist`.
3. Check that the BepInEx log reports SUKA (Apocars fork) 0.9.3. For detailed diagnostics set `VerboseLog = true` under `[General]` in `BepInEx/config/com.apocalypter.apocars.cfg` before launch.
4. Look for an `ES3 prefab vehicle/...` line with a nonzero reference count for each car. Existing vehicles loaded by the shared plugin need no re-export. Separate standalone car DLLs containing an older runtime must be rebuilt with the newly packaged add-on to include this fix.

## Retest with newly fitted items

1. Spawn the Volvo, DoorCheck and a Poloska. Fit the same type of wheel on each, and a door with a crate on DoorCheck and the Poloska. For an extra check, use a second Volvo with a different wheel layout. Leave a hinge empty.
2. Allow five seconds for diagnostics. With verbose logging, `ES3 clone` reports the number of mapped hinges on each live car, how many have a scene ID, and the directly fitted item names. The number in brackets beside a hinge is its scene transform ID. A value of -1 means no ID was available at that instant. Nested crate attachment is checked visually.
3. Save, wait for the save to finish and copy the logs. Load again, then also try a full restart. Compare the attached items, their condition, crate contents and the empty hinge. Remove a wheel, save again and check it stays removed.
4. If parts disappear, keep both runs of `BepInEx/LogOutput.log` and `Player.log` plus a copy of the test save made immediately before the failed reload. Avoid overwriting that copy. A complete local mapping alone cannot prove that the game wrote the attachment relationships.

Older saves without the new mappings may require refitting surviving items and saving again. This build cannot recover an item already absent from the save.

## Missing car test for 0.9.3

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
