# Permanent cargo doors, hoods and trunk lids

A permanent hinge is part of the vehicle. It opens with the game's door control and has no loose item, attachment socket or wrench action. The car supplies the mesh and collider geometry. SUKA borrows the two interaction FSMs and sounds from the installed Rustcargo.

## Build a pair of rear cargo doors in Blender

1. Keep each door separate from the body with both leaves closed. Leave the doorway clear of chassis collision boxes.
2. Add a **Door** attachment point to the outside edge of each leaf. Put its origin on the hinge line. The door swings around the point's local Blender Z axis. For a **Hood** or **Trunk** the axis is local X.
3. Select one leaf's meshes and any collision helpers. Use **Fit selected model** on its attachment point. Enable **Permanent hinge (Rustcargo)**. No donor item is needed.
4. Leave **Swing (degrees, 0 = auto)** at zero to choose the outward direction. With upright, unrotated rear markers, Rustcargo uses +89° on the vehicle's left and −89° on its right. Enter a signed angle from −179° to +179° to override the automatic direction. Reverse the sign if a door opens inward.
5. Repeat for the other leaf and export the vehicle. A fixed assembly belongs to the vehicle model. It does not need a separate part export.

Each mesh named `collider_*` creates one hidden solid box aligned with the hinge axes. Without helpers, the whole visible assembly gets a single bounding box. For windows or irregular openings, use multiple small boxes around the opening.

## Lua

For a hand-authored model, the `fitted_node` must name an empty group directly under its marker. Put the closed leaf meshes under this group. Blender also exports the closed group transform when available.

```lua
attach = {
    { kind = "door", node = "CargoPivotL", fitted_node = "CargoLeafL", fixed = true, open_angle = 89 },
    { kind = "door", node = "CargoPivotR", fitted_node = "CargoLeafR", fixed = true, open_angle = -89 },
},
```

Leave `fixed` unset for detachable parts. Give new cargo doors their own markers. Before converting an existing detachable slot, remove its loose item in game and save a backup. A permanent assembly has no socket for a previously attached item.

## Verification

Spawn the vehicle with empty attachment slots. Check both doors from inside and outside, walk through the opening, close them and try the wrench. Repeat after re-export and after saving and loading. A newly built car starts with the leaves closed. If the installed game has no accessible Rustcargo door FSMs, the panel stays closed and SUKA records the reason in the vehicle's build report.

For an offline check, run `dotnet run --project tests/FixedDoor.csproj -- /path/to/Rustcargo.json` from the repository root using a local Rustcargo dump. Omitting the path checks just the angle rules and missing donor handling.
