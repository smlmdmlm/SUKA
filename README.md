# SUKA (Apocars fork)

**SUKA** is a scalable framework for adding custom cars and spawning chassis in **Apocalypter**. It replaces Apocars and keeps your existing car folders and vehicle IDs. Maintained by **smlmdmlm**.

**SUKA**, also known as

- **S**edans, **U**nimogs, **K**amions and **A**utobuses
- **S**upport for **K**ars
- **S**upplier of **C**ars (a.k.a. Supplifier of Cars)
- **S**ubstitute for **A**pocars

Build vehicles in Blender and run them with one shared BepInEx 5 plugin. Players find and fit ordinary game parts. On a car with a matching preset, the part takes on the model, placement and collision its author chose in Blender. Remove it and the original item returns.

| Kiri ’86 | Tiara GT ’83 |
|:---:|:---:|
| ![Red Kiri sedan, Blender preview](docs/kiri86.png) | ![White Tiara coupe, Blender preview](docs/tiara83.png) |
| [Parts and credits](vehicles/kiri86/Vehicle.txt) | [Parts and credits](vehicles/tiara83/Vehicle.txt) |

**Runtime 0.9.3** · **Blender extension 0.11.3** · [Release notes](CHANGELOG.md) · [Authoring guide](FITTED_MODELS.md) · [Build and test](CONTRIBUTING.md)

## Install or update

**Upgrading from Apocars?** Close the game and overwrite the old shared DLL with the one in the SUKA ZIP. Keep `BepInEx/plugins/Apocars/apocars/<id>/` exactly as it is. SUKA intentionally uses the same `Apocars.dll` filename, plugin GUID, config path and Blender extension ID. Use one runtime and one extension at a time.

1. Install BepInEx 5 x64 for the Unity Mono version of Apocalypter. Start the game once, then close it.
2. Open **Releases** on this repository. For the plugin alone, extract `SUKA-0.9.3.zip` into `Apocalypter/BepInEx/plugins`. Each example car ZIP already contains the plugin, so you can also start with either car.
3. Merge the `Apocars` folders. Keep the newer DLL if versions differ. The shared plugin belongs at `BepInEx/plugins/Apocars/Apocars.dll`. Each car has its own folder, such as `BepInEx/plugins/Apocars/apocars/kiri86/`.
4. Load a test save. In Apocasetter or the `[Tools]` section of `BepInEx/config/com.apocalypter.apocars.cfg`, set `Spawn` to `kiri86` or `tiara83` while the game is running. Stand somewhere with clear space ahead. The setting clears after use.

Players only need the game, BepInEx and their chosen car packages. Apocasetter is optional. This update keeps the existing plugin GUID and vehicle save IDs. Cars without custom presets still accept stock parts. Existing shared installs need no re-export.

### Removing or replacing cars

**Back up the save folder first.** Close the game, leave the shared plugin installed and move the unwanted car directory outside BepInEx. When replacing a vehicle, keep its original ID and make sure only one copy is installed. Renaming a folder inside plugins can leave it discoverable.

On load, SUKA skips unavailable cars it can identify in the cached vehicle list. Check the skip message in `BepInEx/LogOutput.log` and verify the remaining cars before saving. If anything unexpected is missing, quit without saving and restore the old folders. Saving can permanently omit skipped vehicles. Recovery of their loose parts is not guaranteed. See [save compatibility and testing](SAVE_TEST.md).

Older standalone car folders can have their own plugin DLL. Use [Repackage old mods](FITTED_MODELS.md#repackage-old-mods) to generate shared packages. Move each replaced standalone folder out of plugins before installing the replacement.

## Build a vehicle in Blender

Install `Blender-addon-SUKA-0.11.3.zip` through **Preferences → Install from Disk**. The manifest requires Blender 4.2 or newer. The test suite runs on Blender 5.3.1. Open the **SUKA** tab in the 3D View sidebar with **N**.

1. Choose a stable ID using letters, digits and underscores. Check the game directory. Select the body mesh, choose **Use selected**, then **Set up**.
2. For stock previews, enable `DumpVanilla` under **Tools** in a loaded game. Wait for the dump in `BepInEx/Apocars-vanilla`. In Blender, choose **Export → Build vanilla library**. This optional step reads your game files locally.
3. Add engine, radiator and wheel points. Set steering and power. Add a driver position, view, exit, ignition and solid body collision. Use **Test** to preview a donor.
4. To customize a part, position its mesh on the car, select it, choose **Fit selected model** and specify the vanilla donor. Add collision helpers where needed.
5. Set mass, suspension, braking and spawn rules. Resolve errors in **Export**. **Hot export** updates local files. **Build mod** installs the car locally and creates a shareable ZIP beside the saved Blender file.

The [fitted model guide](FITTED_MODELS.md) covers linked wheels, brake torque, opening doors, seat sleep triggers, headlight textures, exhaust smoke outlets and convex collision. The game keeps its stock gear lever. Manual replacements and painting remain separate from this plugin.

## Performance and diagnostics

With `HotExport` on, the runtime checks known Lua and GLB files once per second and discovers new vehicle IDs every five seconds. Players who never edit vehicles can turn it off in **General** to stop both checks. Restart the game after removing cars.

Check `BepInEx/Apocars-<id>.txt` for assembly warnings. Turn on `VerboseLog` temporarily for fitment and save diagnostics. When reporting an issue, include the vehicle ID, versions, reproduction steps and relevant redacted log lines.

## Credits and licensing

This fork builds on [Apocars by Maxim Loginov](https://github.com/Maxim-Loginov/Apocars). The project code uses the [MIT license](LICENSE). The bundled [MoonSharp interpreter](runtime/lib/MoonSharp.LICENSE.txt) has its own notice. Blender can install UnityPy and CoACD on demand for the optional vanilla library and collision decomposition tools.

Daniel Zhabotinsky created the Kiri and Tiara models. The adapted vehicles and their previews are credited separately under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See the two vehicle credit files above for source links and modifications.
