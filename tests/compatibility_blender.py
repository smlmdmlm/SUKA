"""Blender factory-startup regression for the Apocars 0.9.12 vehicle format and SUKA options."""
from pathlib import Path
import tempfile
import sys
import bpy
import shutil
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "blender"))
import apocars
from apocars import build, export, glbpack, meshparts, repack


def test(game):
    ctx = bpy.context
    s = ctx.scene.apocars
    s.body = bpy.data.objects['Cube']
    s.asset_id = 'carrier'
    s.game_dir = str(game)
    bpy.ops.apocars.setup()
    for i, x in enumerate(s.slots):
        if x.kind in ('engine', 'radiator', 'exhaust', 'wheel', 'fuelcap', 'switchpanel', 'seat', 'driver',
                      'pedals', 'ceilinglight', 'towhitch', 'door', 'steeringwheel', 'bumper'):
            assert bpy.ops.apocars.slot_add(index=i) == {'FINISHED'}
    for i, x in enumerate(s.boxes):
        if x.kind in ('driver', 'ignition', 'com') and not x.obj:
            bpy.ops.apocars.box_add(index=i)
        if x.kind == 'driver':
            assert bpy.ops.apocars.driver_point(index=i, which='third_view') == {'FINISHED'}
            assert x.exit_box and x.third_view
    bpy.ops.apocars.solid_add()
    for i, slot in enumerate(s.slots):
        if slot.kind == 'driver':
            bpy.ops.object.armature_add()
            arm = ctx.object
            arm.parent = slot.obj
            arm['apocars'] = 'mount'
            arm.pose.bones[0].name = 'UpperArm_L'
            arm.pose.bones[0].rotation_mode = 'XYZ'
            arm.pose.bones[0].rotation_euler.x = 0.5
        if slot.kind in ('door', 'bumper'):
            bpy.ops.mesh.primitive_cube_add(size=0.1)
            assert bpy.ops.apocars.fit_model(index=i) == {'FINISHED'}
            if slot.kind == 'door':
                slot.fixed = True
                slot.open_angle = 90 if slot.label == 'left' else -90
            elif slot.label == 'rear':
                slot.any_bumper = False
                slot.donor = 'bumper_1'
    bpy.ops.mesh.primitive_cube_add(size=0.2, location=(0.2, 0.7, 0.5))
    mesh = ctx.object
    mesh.name = 'Legacy_custom'
    assert bpy.ops.apocars.mesh_to_part(kind='bumper') == {'FINISHED'}
    n = next(i for i, x in enumerate(s.slots) if x.part_mesh)
    part = s.slots[n]
    part.part_id = 'legacy_bumper'
    part.any_bumper = False
    bpy.ops.apocars.collider_box(slot=n)
    bpy.ops.apocars.part_box(index=n, which='lock')
    bpy.ops.apocars.spawn_toggle(slot=n, table='item_unique')
    s.root.location = (7, 2, 1)
    s.root.rotation_euler.z = 0.43
    ctx.view_layer.update()
    saved = mesh.matrix_world.copy()
    assert not export.problems(ctx)[0], export.problems(ctx)
    assert bpy.ops.apocars.export() == {'FINISHED'}
    folder = Path(build.asset_dir(str(game), s.asset_id))
    doc, _ = glbpack._read(str(folder/'carrier.glb'))
    names = {node['name'] for node in doc['nodes']}
    assert 'P_third_view' in names and mesh.name not in names and arm.name not in names
    lua = (folder/'carrier.lua').read_text()
    for text in ('third_view = "P_third_view"', 'exit_box = "B_driver_exit"', 'pose = { ["UpperArm_L"]',
                 'open_angle = -90', 'open_angle = 90', 'any_bumper = true', 'any_bumper = false',
                 'kind = "pedals"', 'kind = "ceilinglight"', 'kind = "towhitch"'):
        assert text in lua, text
    assert lua.count('fixed = true') == 2
    assert all(abs(a - b) < 1e-5 for x, y in zip(saved, mesh.matrix_world) for a, b in zip(x, y))
    side = (folder/'legacy_bumper.lua').read_text()
    for text in ('kind = "part"', 'for_car = "carrier"', f'slot = "{part.obj.name}"', 'kind = "physlock"',
                 'table = "item_unique"', 'any_bumper = false'):
        assert text in side, text
    model = str(folder/'legacy_bumper.glb')
    doc, binary = glbpack._read(model)
    names = {node['name'] for node in doc['nodes']}
    assert {mesh.name, part.part_locks[0].obj.name, part.part_solids[0].obj.name} <= names, names
    assert 'Cube' not in names
    # Repack the part's own external texture, skipping unrelated files in the same folder.
    (folder/'textures').mkdir(exist_ok=True)
    shutil.copyfile(Path(__file__).resolve().parents[1]/'icon.png', folder/'textures/side.png')
    doc['images'] = [{'uri': 'textures/side.png'}]
    glbpack._write(model, doc, binary)
    (folder/'unrelated.lua').write_text('return { kind = "part", for_car = "other" }')
    [(car, files)] = repack.assets([folder])
    assert car == 'carrier'
    assert set(files) == {'carrier.lua', 'carrier.glb', 'legacy_bumper.lua', 'legacy_bumper.glb', 'textures/side.png'}
    before = {name: p.read_bytes() for name, p in files.items()}
    with patch.object(meshparts, "write_parts", side_effect=OSError("test interruption")):
        try:
            build.hot_export(ctx, folder)
            assert False
        except OSError as exc:
            assert str(exc) == "test interruption"
    assert before == {name: p.read_bytes() for name, p in files.items()}
    part.part_id = 'CARRIER'
    assert export.problems(ctx)[0]
    part.part_id = '../unsafe'
    assert export.problems(ctx)[0]
    part.part_id = 'new_bumper'
    (folder/'legacy_bumper.lua').write_text(side.replace('by the SUKA', 'by the Apocars'))
    assert bpy.ops.apocars.export() == {'FINISHED'}
    assert not (folder/'legacy_bumper.lua').exists() and not Path(model).exists()
    assert (folder/'new_bumper.glb').exists() and (folder/'unrelated.lua').exists()
    s.asset_id = 'loose_wheel'
    s.mode = 'PART'
    s.part_type = 'wheel'
    s.part_grip = 1.2
    assert 'type = "wheel"' in export.spec(ctx, 'loose_wheel.glb')
    assert 'grip = 1.2' in export.spec(ctx, 'loose_wheel.glb')
    assert 'attach = {' not in export.spec(ctx, 'loose_wheel.glb')


apocars.register()
with tempfile.TemporaryDirectory() as tmp:
    test(Path(tmp))
apocars.unregister()
print("Driver pose, third-person pivot, fixed doors, bumpers, part export, repack and interruption tests passed")
