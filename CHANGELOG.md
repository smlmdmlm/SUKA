# SUKA release notes

## 0.9.4 · Blender 0.11.4 · 2026-12-19

This build integrates vehicle and part behaviour from Apocars 0.7.16 and the Blender 0.9.12 exporter. Test it on a copy of your save before wider deployment.

### Players

- Paint vehicles with the integrated CarRecolorizator 1.1.2 painter. Move the standalone DLL out of BepInEx and keep your paint file. Page Up opens the window. Manual GLB swaps and decorations require `[Painter] EnableGlbEditor = true`.

- Build installed templates before checking the saved vehicle list. Retry when scene prefabs arrive late. Early loose-item lookups can also register a template.
- Load Apocars part Lua/GLB pairs, their spawn settings, wheel properties and door behaviour. Translate matching older local references when reading saves. Preserve SUKA's prefab IDs, fitted models and manual model precedence.
- Use linked part meshes for matching stock donors. Any vanilla bumper works on a configured bumper mount by default. Custom items keep their own identity.
- Centre the third-person orbit when no pivot is supplied. Restore driver poses, animated pedals, exit boxes, interior lights and tow hitch placement.

### Authors

- Assign multiple vanilla donors per model and multiple model variants per point. Explicit assignments override the optional stock bumper fallback. See [the three-model example](FITTED_MODELS.md#multiple-models-on-one-mount).

- Export removable items, linked mesh parts, driver poses and a third-person pivot. Repackage linked parts with their vehicle and referenced textures.
- Fit permanent cargo doors, hoods or trunk lids with Rustcargo controls. See [permanent hinges](FIXED_DOORS.md).
- Stage hot exports and wait for stable Lua and GLB files. Preserve mounted items, nested cargo and compatible state through swaps. Occupied cars wait. Removing a populated mount leaves the existing copy in place until the mount is restored and exported.

### Test status

The runtime was compiled against the supplied game and BepInEx assemblies. Offline tests cover save filtering, reference conversion, fit rules, hot export, driver transforms and Rustcargo door actions. Blender 4.3.2 export tests passed. Live gameplay, other mods and existing save files still need [in-game testing](SAVE_TEST.md). WW2-specific changes are outside this update.

## 0.9.3 · Blender 0.11.3 · 2026-12-18

SUKA is the Apocars fork maintained by smlmdmlm. It retains the Apocars install paths and save IDs.

### Players

- Reuse donor lookups during vehicle assembly and copy only the chassis branches needed by the vehicle.
- Reduce temporary mesh buffers and repeated checks when loading fitted models.
- Reuse headlight material lists and avoid temporary strings when checking fitted parts.
- Keep the missing-car protection introduced in 0.9.1. The filter now scans fewer bytes and compacts retained records in one pass. Vehicle IDs are unchanged.

### Authors

- Blender validates fitted groups with one hierarchy index per operation. Mesh extraction uses bulk reads. Background tools can finish even when their output exceeds a pipe buffer.
- Edited cars are checked every second. Allow up to five seconds for discovery of a new ID.
- Shared ZIPs include project and dependency notices. Builds generate a SHA-256 manifest.
- Install the updated extension to bundle the new runtime in future exports. Existing cars do not need a new export.

### Compatibility

Keep one shared runtime installed. Gear levers remain stock. Missing car handling does not restore overwritten saves or guarantee recovery of parts from removed cars. Back up saves before testing.
