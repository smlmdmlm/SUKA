"""blender -b --factory-startup --python-exit-code 1 -P tests/fitted_blender.py [-- Seat_custom.glb]"""
import math
import sys
import tempfile
from pathlib import Path
import bpy

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'blender'))
import apocars
from apocars import export, fitted, glbpack, ops


def test(folder):
    ctx = bpy.context
    s = ctx.scene.apocars
    s.body = bpy.data.objects['Cube']
    bpy.ops.apocars.setup()
    for i, x in enumerate(s.slots):
        if x.kind in ('engine', 'radiator', 'exhaust', 'wheel', 'fuelcap', 'switchpanel', 'door', 'seat'):
            bpy.ops.apocars.slot_add(index=i)
    for i, x in enumerate(s.boxes):
        if x.kind in ('driver', 'ignition', 'com') and not x.obj:
            bpy.ops.apocars.box_add(index=i)
    bpy.ops.apocars.solid_add()
    assert not export.problems(ctx)[0], export.problems(ctx)
    baseline = export.spec(ctx, 'my_car.glb')
    assert 'fitted_node' not in baseline
    indexes = []
    for kind in ('door', 'seat', 'wheel'):
        i = next(i for i, x in enumerate(s.slots) if x.kind == kind)
        indexes.append(i)
        slot = s.slots[i]
        donor = fitted.donors(slot)[0]
        if kind == 'seat' and '--' in sys.argv:
            path = str(Path(sys.argv[-1]).resolve())
            ops.place_preview(ctx, slot, path)
            slot.preview = donor
            bpy.ops.object.select_all(action='DESELECT')
            bpy.ops.import_scene.gltf(filepath=path)
            assert sum(fitted.helper(o) for o in ctx.selected_objects) == 3
        else:
            bpy.ops.mesh.primitive_cube_add(size=0.4, location=(0.7, -0.5, 0.1))
            ctx.object.name = 'custom_' + kind
        ctx.view_layer.update()
        selected = {o: o.matrix_world.copy() for o in ctx.selected_objects}
        assert bpy.ops.apocars.fit_model(index=i) == {'FINISHED'}
        ctx.view_layer.update()
        for o, m in selected.items():
            assert all(abs(a - b) < 1e-5 for x, y in zip(o.matrix_world, m) for a, b in zip(x, y))
        if slot.preview:
            bpy.ops.apocars.slot_untest(index=i)
            assert slot.donor == donor
        slot.donor = 'wrong donor'
        assert export.problems(ctx)[0]
        slot.donor = donor
        if kind == 'seat':
            assert 'sleep_cushion' not in export.spec(ctx, 'my_car.glb')
            slot.sleep_cushion = s.body
            assert any('sleep cushion' in msg for msg in export.problems(ctx)[0])
            pieces = [o for o in fitted.nodes(slot) if o.type == 'MESH']
            slot.sleep_cushion = next((o for o in pieces if 'collider_cushion' in o.name.lower()), pieces[0])
            assert not export.problems(ctx)[0], export.problems(ctx)
        if kind == 'door':
            bpy.ops.mesh.primitive_cube_add(size=0.1)
            helper = ctx.object
            helper.parent = slot.fitted_root
            bpy.ops.apocars.fit_collision(index=i)
            assert fitted.helper(helper)
    assert not export.problems(ctx)[0], export.problems(ctx)
    # Verify a non-trivial group transform in car space with the whole car moved.
    from mathutils import Matrix, Quaternion, Vector
    group = s.slots[indexes[0]].fitted_root
    s.root.location = (7, -2, 4)
    s.root.rotation_euler.z = 0.4
    ctx.view_layer.update()
    local = Matrix.LocRotScale(Vector((0.625, -0.3, 0.1)),
                              Quaternion((0, 0, 1), math.pi/3), Vector((1, 2, 3)))
    group.matrix_world = s.root.matrix_world @ local
    ctx.view_layer.update()
    pose = export.fitted_pose(s.root, group)
    assert (Vector(pose['fitted_pos']) - Vector((-0.625, 0.1, 0.3))).length < 1e-5
    assert (Vector(pose['fitted_scale']) - Vector((1, 3, 2))).length < 1e-5
    assert (Vector(pose['fitted_rot']) - Vector((0, -0.5, 0, math.sqrt(0.75)))).length < 1e-5
    saved_spec = export.spec(ctx, 'my_car.glb')
    blend = str(Path(folder) / 'preset.blend')
    bpy.ops.wm.save_as_mainfile(filepath=blend)
    bpy.ops.wm.open_mainfile(filepath=blend)
    ctx = bpy.context
    s = ctx.scene.apocars
    assert export.spec(ctx, 'my_car.glb') == saved_spec
    glb, lua = export.write(ctx, folder)
    text = Path(lua).read_text()
    assert len(list(Path(folder).glob('*.lua'))) == 1
    assert text.count('fitted_pos = ') == text.count('fitted_rot = ') == text.count('fitted_scale = ') == 3
    assert text.count('sleep_cushion = ') == 1
    assert text.count('fitted_node = ') == 3 and 'kind = "part"' not in text
    data, _ = glbpack._read(glb)
    nodes = data['nodes']
    by_name = {n['name']: n for n in nodes}
    for i in indexes:
        x = s.slots[i]
        assert f'donor = "{x.donor}"' in text
        assert f'fitted_node = "{x.fitted_root.name}"' in text
        assert x.fitted_root.name in [nodes[k]['name'] for k in by_name[x.obj.name]['children']]
        for obj in fitted.nodes(x):
            if obj.type == 'MESH':
                assert 'mesh' in by_name[obj.name]
                assert f'kind = "collision_source", node = "{obj.name}"' in text
        old = set(fitted.nodes(x))
        bpy.ops.apocars.fit_model(index=i, clear=True)
        assert not x.sleep_cushion
        assert not old.intersection(export.objects_to_export(ctx))
    assert export.spec(ctx, 'my_car.glb') == baseline
    print('Fitted model export tests passed')


apocars.register()
try:
    with tempfile.TemporaryDirectory() as folder:
        test(folder)
finally:
    apocars.unregister()
