"""One physical mount, three imported models, arbitrary donor groups and a fallback."""
from pathlib import Path
import tempfile
import sys
import bpy

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'blender'))
import apocars
from apocars import export, fitted, glbpack


def test(folder):
    ctx = bpy.context
    s = ctx.scene.apocars
    s.asset_id = 'variants'
    s.body = bpy.data.objects['Cube']
    bpy.ops.apocars.setup()
    for i, x in enumerate(s.slots):
        if x.kind in ('engine', 'radiator', 'wheel', 'fuelcap', 'switchpanel', 'exhaust', 'bumper'):
            bpy.ops.apocars.slot_add(index=i)
    for i, b in enumerate(s.boxes):
        if b.kind in ('driver', 'ignition', 'com') and not b.obj:
            bpy.ops.apocars.box_add(index=i)
    bpy.ops.apocars.solid_add()
    i, slot = next((i, x) for i, x in enumerate(s.slots) if x.kind == 'bumper')

    # Round-trip real binary glTFs through Blender's stock importer.
    for number in range(3):
        path = str(folder / f'bumper_{number+1}.glb')
        bpy.ops.mesh.primitive_cube_add(size=0.25 + 0.1 * number)
        ctx.object.name = 'Shell' + str(number)
        bpy.ops.export_scene.gltf(filepath=path, use_selection=True, export_format='GLB')
        bpy.ops.object.delete()
        bpy.ops.import_scene.gltf(filepath=path)
        mesh = ctx.object
        mesh.location = slot.obj.matrix_world.translation
        ctx.view_layer.update()
        assert bpy.ops.apocars.fit_model(index=i, add_variant=number > 0) == {'FINISHED'}
        model = fitted.models(slot)[number]
        model.donor = f'bumper_{number+1}'
        assert model.fitted_root.parent == slot.obj
        if number == 0:
            slot.any_bumper = False
        assert bpy.ops.apocars.fit_donor(index=i, variant=number-1) == {'FINISHED'}
        model.donors[0].donor = f'bumper_{number+4}'
        assert slot.donor == 'bumper_1'
    assert len(slot.variants) == 2
    assert not export.problems(ctx)[0], export.problems(ctx)
    assert bpy.ops.apocars.fit_donor(index=i, variant=1) == {'FINISHED'}
    slot.variants[1].donors[1].donor = 'bumper_4'
    assert any("duplicate vanilla part" in x for x in export.problems(ctx)[0])
    slot.variants[1].donors[1].donor = 'wheel_2'
    assert export.problems(ctx)[0]
    assert bpy.ops.apocars.fit_donor(index=i, variant=1, remove=1) == {'FINISHED'}

    spec = export.spec(ctx, 'variants.glb')
    assert spec.count('fitted_node = ') == 3 and spec.count('any_bumper = false') == 3
    for number in range(1, 4):
        assert f'donor = "bumper_{number}", donors = {{ "bumper_{number+3}" }}' in spec
    assert bpy.ops.apocars.fit_solo(index=i, variant=0) == {'FINISHED'}
    assert slot.fitted_root.hide_get() and not slot.variants[0].fitted_root.hide_get()
    assert not export.problems(ctx)[0], export.problems(ctx)
    blend = str(folder / 'variants.blend')
    bpy.ops.wm.save_as_mainfile(filepath=blend)
    bpy.ops.wm.open_mainfile(filepath=blend)
    ctx = bpy.context
    slot = ctx.scene.apocars.slots[i]
    assert export.spec(ctx, 'variants.glb') == spec
    glb, lua = export.write(ctx, str(folder))
    assert slot.fitted_root.hide_get()
    assert Path(lua).read_text() == spec
    doc, _ = glbpack._read(glb)
    nodes = doc['nodes']
    marker = next(n for n in nodes if n['name'] == slot.obj.name)
    children = {nodes[k]['name'] for k in marker['children']}
    assert all(m.fitted_root.name in children for m in fitted.models(slot))
    assert spec.count('kind = "collision_source"') == 3
    slot.any_bumper = True
    fallback = export.spec(ctx, 'variants.glb')
    assert 'any_bumper = true' in fallback and 'donor = "bumper_1"' not in fallback
    assert 'donor = "bumper_2"' in fallback and 'donor = "bumper_3"' in fallback
    assert bpy.ops.apocars.fit_solo(index=i, show_all=True) == {'FINISHED'}
    assert not slot.fitted_root.hide_get()
    removed = slot.variants[1].fitted_root
    assert bpy.ops.apocars.fit_model(index=i, variant=1, clear=True) == {'FINISHED'}
    assert removed.parent is None and len(slot.variants) == 1
    assert slot.variants[0].donor == 'bumper_2'
    first, second = slot.fitted_root, slot.variants[0].fitted_root
    assert bpy.ops.apocars.slot_delete(index=i) == {'FINISHED'}
    assert first.parent is None and second.parent is None
    assert not slot.variants and not slot.donors


apocars.register()
with tempfile.TemporaryDirectory() as tmp:
    test(Path(tmp))
apocars.unregister()
print("Three imported GLBs, donor groups, duplicate validation, fallback, isolation and save/reopen passed")
