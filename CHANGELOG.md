# SUKA release notes

## 0.10.4 · Blender 0.12.4 · 2026-12-20

- Initialize garage parts on the installed layer and correct stale installed state when a part moves directly to Hand. Leave grip physics and PhysicsLock cargo under game control. Skip redundant native mount actions.
- Temporarily ignore solid contacts between carried vehicle parts and nearby vehicle bodies, including outside garage use. Preserve interaction triggers and ground collisions. Keep fitted solids with no stock counterpart off the wheel ground layers.
- Verify each recorded part at activation and report capture and retrieval counts with verbose logging. Older slots remain readable. Parts absent from the source record cannot be reconstructed.
- Blender changes only update its bundled runtime.

## 0.10.3 · Blender 0.12.3 · 2026-12-20

- On a failed garage detach, restore the loose item layer, correct stale mounted tags and run native CheckTag before falling back to rigidbody repair.
- Finish reattachment on a known socket even when the item was temporarily hidden. Cancel pending repairs on another parent change.
- Verbose logging includes parent, tag, layer, CheckTag state and body status. The bundled Blender runtime is updated. Garage slot data is unchanged.

## 0.10.2 · Blender 0.12.2 · 2026-12-20

- Accept dedicated sockets for the 13 vanilla forced induction parts during garage storage and retrieval.
- Preserve the original part body through initialization and check loose parts after detachment. Refresh the installed part on reattachment.
- No slot format changes. The Blender package only updates the bundled runtime.

## 0.10.1 · Blender 0.12.1 · 2026-12-20

- Measure garage clearance from local collider shapes and ignore invalid or distant bounds. Read back vehicle records with an explicit codec and report individual validation errors before removal.
- Require an exact or historical save ID for identified paint records. Limit legacy recovery to vehicles present at save load.
- Keep the 0.10.0 spawner integration. The Blender package only updates the bundled runtime.

## 0.10.0 · Blender 0.12.0 · 2026-12-20

- Add an optional virtual garage. F8 opens 20 survival slots with names and preview images. Enable creative mode separately for reusable preset files.
- Keep the vehicle assembly, local painter settings and supported meters. Unload cargo first and use a test save. See [Virtual garage](VIRTUAL_GARAGE.md).
- Replace the five-second spawner registration check with scene and catalog events. Keep registration on template creation and invalidate the catalog after changes. Reduce idle refit and file watcher allocations.
- Blender bundles the updated runtime. Existing models need no re-export.

## 0.9.12 · Blender 0.11.14 · 2026-12-20

- Supply registered vehicle and part templates to Apocaspawner 2.0.10 even when no copies exist in the world.
- Refresh the catalog after builds, scene changes and hot exports. Repair missing ES3 registrations in loaded scenes, including inactive managers.
- Keep existing IDs and save formats. The Blender package bundles the updated runtime.

## 0.9.11 · Blender 0.11.13 · 2026-12-20

- Remove automatic collision generation from ordinary manual GLB parts. Only embedded collider_ helper meshes add contact shapes.
- Preserve the wheel and seat exceptions. Keep manual visuals out of hinge target measurements.
- Verify the existing decoration mirror setting survives a save round trip.

## 0.9.10 · Blender 0.11.12 · 2026-12-20

- Give removable doors, hoods and trunks a moving interaction target on SUKA cars.
- Add contact boxes to manual part models. Keep seat, wheel and shift behaviour separate.
- Fit custom lever visuals to the installed donor inside the vanilla shift joint and rebase its anchor. Re-export lever projects with the new add-on.

## 0.9.9 · Blender 0.11.11 · 2026-12-19

- Centre painter sliders after numeric edits, including GLB moves, rotations and fractional sizes.
- Select front and rear independently for all five stance settings. Store different axle values per vehicle and load older settings on both axles.
- Bundle the runtime in Blender without changing the export format.

## 0.9.8 · Blender 0.11.10 · 2026-12-19

- Add Stance to the painter with per-car suspension, wheel size, track and camber controls.
- Preserve custom wheel radius changes and restore the underlying setup on reset.
- Blender 0.11.10 bundles the updated runtime. No re-export needed.

## 0.9.7 · Blender 0.11.9 · 2026-12-19

- Keep damaged paint data untouched and persist readable records separately. Track previous save IDs and retry matching older saves.
- Remember approved placements per car, part and GLB. Export placement packs from the model window.
- Route wheel targeting through the hub, including fitted rims. Select all, one or individual wheels. Update rolling radius from the manual GLB and restore the previous radius on removal.
- Collision helpers respect viewport depth in Blender, including older projects. Blender 0.11.8 is the standalone viewport fix with runtime 0.9.6. Version 0.11.9 bundles the new runtime.
- Back up paint data and saves. Live wheel physics and cross-save restoration need in-game testing.

## Blender 0.11.7 · SUKA runtime unchanged · 2026-12-19

- Add editable wire boxes to the chassis, removable parts and individual fitted models. Use **Make editable** on eligible legacy solid boxes.
- Export plain boxes as native boxes and edited shapes as convex collision. Permanent hinge helpers retain the runtime's box bounds.
- Collapse attachment categories, individual points and removable part settings with triangles. The project saves the fold state.
- Install the Blender ZIP only. The bundled plugin for **Build mod** is still SUKA 0.9.6.

## 0.9.6 · Blender 0.11.6 · 2026-12-19

- **Any vanilla bumper** recognises the 23 stock IDs shipped in the Blender catalogue even when the game prefab cache lacks those entries. Registered custom items stay excluded from the fallback. Explicit donor variants still win.
- Fitted bumpers keep their native colliders. SUKA puts temporary interaction triggers on the removable item for the fitted collision helpers. Removing or replacing a bumper cleans up these triggers. Single donors, donor lists and the fallback use the same path.
- Install the shared runtime and restart the game. Existing exports need no changes unless you want to switch from a donor list back to the wildcard. Blender 0.11.6 bundles the updated runtime.
- The automated checks use scene doubles for interaction targets. Verify aiming, wrench removal and physics in game on a copy of the save.

## 0.9.5 · Blender 0.11.5 · 2026-12-19

- Resolve fitted GLB groups on spawned cars from the registered vehicle template. This removes the dependency on Unity copying nested variant arrays. Each live hinge still tracks its own donor, collision and visible meshes.
- Check mounted models again on refit after loading and hot export. Restore missing controllers on existing mounts. Under **General → VerboseLog**, look for `Fitted GLB` entries showing the binding count, selected model or reason a mount is waiting.
- Report unreadable paint file line numbers without exposing their contents. An unreadable paint file stays protected from writes. Blender-authored fitted models work independently of paint records and the manual editor.
- Blender 0.11.5 bundles the updated runtime. The export format is unchanged. For testing, update the shared runtime and restart the game before editing any existing pack.

Offline checks cover missing variant data on a clone, late registration, detach and refit, model changes after hot export, and opening a 0.11.3 Blender test project. In-game rendering still needs verification.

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
