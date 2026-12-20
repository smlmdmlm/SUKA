# Fitted models for SUKA

A player finds a regular item such as `door_car_1_L`. Fitting it on the configured left door hinge of this car activates the author's model. The preset only applies at that point on that car. Each model can match one or more vanilla items, called donors. The original item keeps its mesh reference, materials, scripts, condition, stats and save identity. A fitted preset alone creates no inventory item. The separate **Make mesh into attachment** workflow exports a removable item with its own ID.

See [the installation and export guide](README.md) to set up Blender and the game.

## Choose the attachment type

Use **Fit selected model** for a reversible donor replacement. If you also have an older Apocars part file declaring the same `for_car` and `slot`, the fitted preset takes priority. For a permanent moving panel, follow the [Rustcargo hinge guide](FIXED_DOORS.md). A detachable item and a permanent door need separate markers.

## Multiple models on one mount

1. In Blender, use **File → Import → glTF 2.0** for each GLB. Align each model at the same bumper point in its installed position. Keep the meshes for each model grouped separately.
2. Select the first group and click **Fit selected model**. Leave **Any vanilla bumper** checked to use this model for every stock bumper. To limit it to specific items, uncheck it, choose **Vanilla part**, then use **Add vanilla part** for each additional donor.
3. For a different look on the same mount, select the second group and choose **Add variant from selection** on that point. Set its donors. Repeat for the third group. Use the eye control to isolate each model while editing.
4. Choose **Hot export** or **Build mod**. The exported vehicle GLB contains all the groups. SUKA selects the model from the installed item. Players can leave the manual GLB editor disabled.

For example, turn off **Any vanilla bumper** and set up these assignments. Use only the first item in each row for a strict one-to-one mapping.

| Model imported in Blender | Vanilla part | Optional additional donor |
| --- | --- | --- |
| Chrome.glb | `bumper_1` | `bumper_4` |
| Rally.glb | `bumper_2` | `bumper_5` |
| Guard.glb | `bumper_3` | `bumper_6` |

Unlisted items keep their original appearance. To make Chrome the default for all other stock bumpers, turn **Any vanilla bumper** back on for the first group. Explicit variants take priority. The exporter rejects duplicate explicit assignments on a mount. Detaching a donor restores its normal appearance.

### Removing a fitted bumper

The bumper stays removable in all three modes. Its stock colliders remain under game control. Each custom collision helper adds a temporary interaction target to the original item so you can aim at the new shape. SUKA removes those targets on detach and hot export. Test both ends of the vehicle with the wrench and check that nearby parts remain accessible.

## Make a door

1. Set the game directory and build the vanilla library as described in the README. Under **Attachment points → Doors**, add the left point. Put its origin on the intended pivot. Use **Test** and choose `door_car_1_L` to see the game's part. The library is optional if you know the donor name from the bundled lists.
2. Model the closed door in place on the car, or import a GLB using Blender's glTF importer. Keep it separate from the body. Align it with the opening using the preview as a guide. Use the finished size and orientation. The runtime keeps this authored fit without resizing it to the old door's bounds.
3. In Object Mode select the door meshes and any collision helpers together. Alternatively select their common empty. Click **Fit selected model** under that particular door. It creates an editable group at the marker, preserving world placement. The current Test choice becomes **Vanilla part**. Without a preview, select a donor in that field. Changing the preview later leaves the saved choice intact.
4. Clear the Test preview with **X**. Fine-tune the fitted group or its children. The marker controls the hinge. Keep the group directly under the marker. **Unbind model** leaves the group in the scene outside the exported vehicle. The same happens when deleting the attachment point.
5. Use **Hot export** or **Build mod**. The player just fits the matching item. There is no separate part file to install or in-game configuration to export.

Apply the same workflow per seat, hood, trunk, wheel or other supported item hinge. The wheel marker is the resting centre. The visible assembly follows the game's wheel hub. Match tire radius adapts the game controller to the custom wheel. See [Wheels and brakes](#wheels-and-brakes) for setup. Gear lever presets use the moving socket. Fixed controls and lift kits retain their existing workflow.

## Wheels and brakes

Under **Properties → Brakes** set **Max brake torque (Nm)** per wheel. Zero keeps the game default. A positive value writes `brake_torque` into the Lua vehicle table. Try `brake_torque = 4000,` as a starting point for a heavy test vehicle. Increase gradually and check wheel lockup and handbrake response. The original axle coefficients still apply.

Under **Attachment points → Wheels** fit one rim and tire at a wheel point, choose a donor, then click **Link to empty wheel points**. Wheel points must already exist. Edit linked geometry in Edit Mode. The Blender preview turns the opposite side outward. Each point retains independent steering, power and suspension. **Match tire radius** reads the larger diameter across the local Y/Z plane, including scale and modifiers. Keep the axle along local X. The runtime changes the rolling radius while the matching item is fitted. This affects ground contact, wheel speed and rotational inertia. Tire width and grip stay with the donor. Disable this option to retain stock wheel physics. **Reverse rim face** adds an optional half-turn in game for a mesh authored backwards.

Select the custom lever mesh at its resting position and use **Fit selected model** on the shift point. Select the corresponding vanilla donor, then export again. The mesh follows the installed item inside the moving joint. Keep the handle near the donor grip. Custom lever collision helpers are ignored to protect the game’s shift controls.

## Position exhaust smoke

Under **Attachment points → Exhaust**, fit the custom pipe and choose the matching vanilla donor. Snap the 3D cursor to the centre of a tailpipe opening, return to Object Mode and click **Place outlet 1**. Use **G** to adjust the sphere. The cursor button places it again. The X restores that outlet to stock on the next export. Repeat for each pipe and export the vehicle.

The single and motorcycle donors have one outlet each. The duo has two, the quad has four and the V6 has six. Each marker moves one original emitter, so use a donor with the right number of outlets. Unmarked outlets retain stock placement. Only the position is changed. The game controls direction, timing and appearance. Marker offsets are saved relative to the fitted model in the vehicle Lua. A new plugin alone cannot infer pipe openings in older models.

## Editable collision boxes

Choose **Add box** in the appropriate location.

- For the chassis or a standalone part, use **Collision boxes → Solid**.
- For a part made with **Make mesh into attachment**, open its row in **Attachment points → Collision**.
- For a fitted model, open the point and use **Add box** inside the desired model or variant. Each box belongs to that group and moves with it. Leave its `collider_` prefix intact.

The new wire box is selected. Press **Tab** or click **Edit**, then move vertices, edges or faces. Press **Tab** again before exporting. Use **Make editable** on an older SUKA cube empty to convert it in place. Save a copy first. Animated, shared or constrained empties and those with children need a separate new box.

Use simple shapes with thickness. A rectangular box stays a native box. A tapered shape uses convex collision. For open areas such as a window or cargo entrance, add multiple boxes around the opening. One convex shape bridges gaps. On permanent Rustcargo hinges, SUKA 0.9.6 uses the bounds of each helper in hinge space. The wheel controller still handles rolling contact.

The triangle controls in **Attachment points** collapse categories, individual points and removable part settings. Collapsing a row leaves the objects and export unchanged. Fold settings are saved with the project.

## Create convex collision

Fit the part first. Select its visible mesh or meshes in Object Mode, then choose **Create convex collision from object** in the fitted part panel. Each selected mesh gets a wireframe collider child using its evaluated geometry, including modifiers. Repeat to refresh it after edits. Use Undo to revert. Existing hand-built helpers are retained. The button skips wheels and gear levers.

A convex hull fills openings and recesses. Split a complex part into several meshes first if a single hull would block a gap. Give flat surfaces thickness first. Dense hulls are approximated with up to 126 support points. Inspect the wireframe before exporting.

## Repackage old mods

Expand **SUKA → Repackage old mods** in the 3D View sidebar. No open vehicle project is required. Add each extracted old mod folder using **Add mod folder**, then choose an empty output folder. Keep **One ZIP per car** enabled for distribution or disable it for a combined SUKA-Cars.zip. Press **Package old cars**.

This tool supports Blender-exported vehicle Lua, adjacent part files linked by `for_car`, their GLBs, embedded or referenced textures and optional Vehicle.txt. It packages the current shared runtime once per ZIP, preserves the vehicle filenames and does not execute Lua. It leaves out old plugin binaries, standalone markers and unrelated files. Review any hand-written scripts, additional dependencies and credits separately. The tool does not add smoke presets, convert standalone parts or change saves. Existing ZIPs and duplicate vehicle IDs stop the operation.

Close the game and back up your saves and plugins. Move the replaced old plugin folders outside BepInEx. Extract the new ZIPs into BepInEx/plugins and merge Apocars. Check that all cars are installed exactly once before loading your save.

## Seat sleep interaction

Fitted seats retain the donor's native sleep interaction. For a rear bench, fit `duke_seat_rear` and aim just above the cushion. No new export is needed. The game decides when sleep is available. Donors without a sleep trigger keep their original capabilities.

For custom geometry, Blender's **Attachment points → Seats → Sleep cushion** can select a cushion mesh or collider in the fitted group. A separate flat collider is best for a one-piece seat. Leaving it blank lets SUKA look for a cushion by name and then for a wide, flat helper or mesh. If it finds no suitable surface it keeps the original zone. The field exports as `sleep_cushion` on that seat. SUKA restores the original interaction box on removal. Enable VerboseLog to see which surface it chose.

## Collision

Select simple mesh helpers inside the fitted group and click **Toggle selected colliders** to add or remove the `collider_` prefix. SUKA automatically applies this prefix when it generates a convex helper. Helpers are invisible in game. Use plain cubes for boxes and simple solid meshes for convex hulls. Separate the pieces around a window or opening. Avoid shear, zero thickness, negative scales and nonuniformly scaled parents. Apply scale to geometry if necessary.

Without helpers the game keeps its collision. For ordinary non-hinged parts with valid helpers the runtime temporarily disables enabled solid boxes, spheres, capsules and meshes local to the replaced renderers. Triggers, wheel controllers, other rigidbodies and chassis colliders remain alone. A warning in the log means no local original was found and other collision may overlap. Unity can reject complex hulls. Check contact in game.

## Compatibility and format

Only configured attachment entries gain placement fields. For example

```lua
{ kind = "door", node = "A_door_left", donor = "door_car_1_L", fitted_node = "Fit_A_door_left",
  fitted_pos = { -0.635, 0.03, 0.03 }, fitted_rot = { 0, 0, 0, 1 }, fitted_scale = { 1, 1, 1 } }
```

Move, rotate and scale the Fit_ empty with the door closed. Its origin sets the group position. The attachment point sets the pivot. The exporter writes the group position in metres, rotation as an x/y/z/w quaternion, and scale in Unity vehicle coordinates. The three arrays together replace the GLB group transform. Meshes and collider helpers keep their offsets inside the group. The donor still handles gameplay, including opening. The runtime compensates for its centre offset and local scale. If all three arrays are absent, older fitted models use the original GLB placement. Re-export an older Blender project to add explicit placement. Avoid sheared transforms. Its meshes also get existing `collision_source` exclusions so older runtimes skip them as body meshes. The vehicle definition stores these assignments independently of the bundled painter's paint file. A manual replacement takes precedence when the player opts into the GLB editor.

## Verification

Run the Blender regression from the project directory with a factory startup

```sh
blender -b --factory-startup --python-exit-code 1 -P tests/fitted_blender.py
```

Optionally append `-- "path/to/Seat_custom.glb"` to exercise the three-helper example supplied with the collision mod.

Use a backed-up test save for the following in-game checks. These require the game.

- Spawn a car with an empty point. Fit a different donor, then the correct donor. Look for a single model only on the correct point. Open the door, check the pivot and try contact at solid regions and through openings.
- Save with the door fitted, quit completely and reload. Confirm the same item, condition, hinge operation and collision. Remove the door and check pickup, stock appearance and collision on the ground. Refit it to a vanilla vehicle.
- Try a wheel on each side under steering, suspension travel and removal. Check for an empty hub after detaching. Repeat with a seat with and without collision helpers.
- Hot export while the donor is attached, then remove the preset and export again. Check for stale models and invisible collision. Test a car with no presets and, separately, a manual swap with `EnableGlbEditor = true`.

## Headlight lenses

1. Place an attachment point under Headlights. Fit your lens and housing there, choose the exact vanilla donor such as `Headlight`, then enable **Follow game headlight**. Each side has its own setting.
2. Use a separate custom Principled BSDF material for the lens. Connect the unlit PNG to Base Color and the lit PNG to Emission Color. Set Emission Strength to 1. Keep the housing non-emissive and leave the lens material unlinked from vanilla materials.
3. Export normally. Keep the resulting `textures/` folder beside the GLB and Lua. The on and off textures share UVs and geometry. Both are referenced by the GLB. The Lua attachment adds `follow_light = true`. Existing presets without this field retain their previous appearance.
4. Fit the chosen donor in game. The mod reads enabled, active, nonzero Unity lights on the fitted item or its hinge. Where no light is present it checks the stock renderer's emission keyword and color. The vanilla item supplies the actual beam. This feature does not create a beam, bypass the car's power system, or read keyboard input. If your donor uses another light system, enable General > VerboseLog and check the Headlight ON/OFF entries. Include the donor's vanilla JSON dump if reporting a failure.

## Door collision

A door, hood or trunk with valid helpers now searches for solid colliders from the donor root, including the separate colliders branch. While fitted, it suppresses stock solids even if re-enabled by a game script. It leaves triggers, the root grip sphere, separate bodies and independently saved items alone. Only colliders disabled by SUKA are enabled again on removal. With no valid helpers, stock collision is unchanged. Check the verbose log for stock solid and suppression counts. Test the actual physical opening with a small loose object, since an interaction trigger may still respond to clicks in the window.

## When the mounts appear at the same spot

Work on a copy of the .blend. In Object Mode select the A_wheel objects in the Outliner. These are attachment points. The hub and Test models under them are previews. Enable Viewport Overlays > Extras to see the points. Select a point and press G to move it. For a standard car, centre the root between the left and right sides. In the root's local axes the nose points toward -Y and the car's left side is +X. Use top view (Numpad 7) for wheel spacing and side view (Numpad 3) for height.

If several markers have lost their positions, check a previous .blend backup before moving them by hand. Avoid applying Location to the whole hierarchy. Do not delete markers with fitted children. The Export panel checks for overlapping wheel points. Hot export and Build mod also compare the exported empty markers with their car-relative positions before replacing the GLB. Do not install a standalone mod and a second hot export with the same car ID. Test on a spare save.
