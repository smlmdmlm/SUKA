# SUKA 0.10.0 • Virtual garage

**Test on a copy of your save first.** Back up the save and BepInEx/config/CarRecolorizator.txt. The new storage and retrieval flow has been tested with simulated game state and still needs an in-game round trip. Keep the vehicle packs and the shared SUKA runtime installed.

## Park and retrieve

1. Stop, exit the car, disconnect any trailer and remove all loose cargo. Apply or cancel pending painter edits. Stand beside the vehicle.
2. Press **F8** or open **Page Up → Virtual garage**. Check the nearby car name. Choose one of 20 empty slots, enter a name and confirm **Store vehicle**.
3. The car leaves the world. Save the game normally to persist the transfer. Loading an earlier save should restore its own garage and world state.
4. To retrieve a car, face level, open ground with room about six metres ahead. Press **F8**, select the occupied slot and choose **Summon and empty slot**. Save again. If blocked, try flatter, more open terrain.
5. Rename a build in its text field and press **Rename**. Confirming **Delete** permanently discards the stored vehicle in that save once saved. Retrieve parked vehicles before uninstalling or downgrading.

Survival is the default. Each transfer moves one build. The garage uses an additional key in the same Easy Save context as the car list. A small preview is rendered once on storage. No parked car or preview camera stays active.

The snapshot records the vehicle, supported mounted parts and their attachment points, approved local paint and model settings, decoration mirroring, placements and axle settings. It captures the fuel amount when exposed by the vehicle's Fuel / LiquidAmount script. Condition, wear, oil, coolant, charge and other named meters are best effort. Script-specific state, loose items, inventory contents, cargo and trailer connections are outside this release. Empty the vehicle manually. Unsupported attachments can block storage. Remove web skins before parking.

## Settings and creative presets

Edit BepInEx/config/com.apocalypter.apocars.cfg with the game closed.

```ini
[VirtualGarage]
Enabled = true
Hotkey = F8
AllowPresetSpawning = false
```

Set Enabled to false to hide the garage and disable its input. Save hooks preserve existing slots while disabled. Set Hotkey to None for button-only access. The shared runtime provides the interface through the integrated painter. Remove the older standalone painter if it disables the integrated one.

Set AllowPresetSpawning to true to show **Creative**. This switches to a separate bank of 20 reusable builds shared across saves. Saving a preset leaves the original in place. Spawning copies is unlimited.

Creative slots are the export files. Share the corresponding Slot01.suka.json through Slot20.suka.json in BepInEx/config/SUKA/Presets. Import a trusted preset by copying it into an unused numbered filename and reopening the garage. Match the exact filename on Linux. A preset references vehicle packs, parts, local GLBs and skins. Install those assets separately. Missing vehicle or part templates should block spawning until restored.

## In-game release checks

- Back up first. On a copied save, try a vanilla car and a SUKA car with different wheels, fuel levels, bumpers and front/rear settings. Record condition and fuel before parking.
- Store, save to a new slot, quit completely and reload. Check the garage and world for duplicates. Summon, check the installed parts, drive, save and restart. Load the original save and compare.
- Verify that a blocked spawn, missing donor and cancelled deletion leave the stored build intact. Test with the garage switched off and back on.
- Try creative mode on a separate save. Spawn two copies and check that removing a part from one leaves the other intact.
- Check BepInEx/LogOutput.log for garage save and restore messages. If a car or a slot is missing, quit without overwriting the backup.

## 0.10.2 Chaser regression test

Use a backup save. Store the Chaser with Big Brutus installed, retrieve it and check the turbo, hood, engine and radiator. Remove the hood, radiator, turbo and engine one by one. Drop each on level ground and check gravity, collision and pickup. Refit the engine before the turbo. Verify visibility and interaction on all four parts, then repeat with a quick detach and refit. Save and restart. Confirm all parts remain attached. Check two differently painted Poloskas in separate slots as a control.

## 0.10.3 reattachment test

Use a backup save and retrieve a freshly stored Poloska and Chaser. Remove, drop, pick up and refit each Poloska door and each Chaser bumper twice. Reverse the order on the second pass. Check that the part is visible, can be removed again, and survives a save and reload. Repeat with the trunk and engine cover. If a part disappears, keep the full BepInEx log with verbose logging enabled. Check the lines containing "Garage part" for its clone number.

## 0.10.4 interaction and wheel test

Use a copy of the old save. With verbose logging on, compare the garage capture and retrieval counts. Test the first retrieval before fitting anything. Then replace parts, store, retrieve and try removing each wheel directly into the hand. Refit without dropping first. Check steering, driving and reset after all wheels are installed. Compare a freshly spawned car outside the garage. Carry an engine past the chassis on both cars. Check that the engine still fits, drops, collides with the ground, and can be picked up again. The log shows "Held part" when SUKA shields a contact.
