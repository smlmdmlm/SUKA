"""Run in Blender with factory startup after build.sh."""
import bpy
import sys
import tempfile
import zipfile
import shutil
from pathlib import Path
from mathutils import Vector

base = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(base/'blender'))
import apocars
from apocars import helpers, fitted, export, repack, build, glbpack

apocars.register()
ctx = bpy.context
s = ctx.scene.apocars
s.body = bpy.data.objects['Cube']
bpy.ops.apocars.setup()
for i, x in enumerate(s.slots):
    if x.kind in ('engine','radiator','exhaust','wheel','fuelcap','switchpanel','door','seat'):
        bpy.ops.apocars.slot_add(index=i)
for i, x in enumerate(s.boxes):
    if x.kind in ('driver','ignition','com') and not x.obj:
        bpy.ops.apocars.box_add(index=i)
bpy.ops.apocars.solid_add()
idx = next(i for i, x in enumerate(s.slots) if x.kind == 'exhaust')
slot = s.slots[idx]
bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=4, radius=.2, location=(.2,1.3,-.25))
obj = ctx.object
obj.scale = (.5,2,1)
obj.rotation_euler.z = .3
obj.modifiers.new('test','SUBSURF').levels = 1
ctx.view_layer.update()
assert bpy.ops.apocars.fit_model(index=idx) == {'FINISHED'}
slot.donor = 'exhaust_duo'
for _ in range(2):
    assert bpy.ops.apocars.convex(index=idx) == {'FINISHED'}
    ctx.view_layer.update()
    assert len(obj.children) == 1
    h = obj.children[0]
    assert fitted.helper(h) and h.display_type == 'WIRE' and 4 <= len(h.data.polygons) <= 252
    assert (h.matrix_world.translation - obj.matrix_world.translation).length < 1e-5
assert not helpers.offsets(slot)
s.root.location = (9,5,8)
s.root.rotation_euler.z = .5
slot.fitted_root.scale = (.7,.8,.9)
ctx.view_layer.update()
for n in (1,2):
    ctx.scene.cursor.location = slot.fitted_root.matrix_world @ Vector((n,2,3))
    assert bpy.ops.apocars.smoke(index=idx, number=n) == {'FINISHED'}
    assert (Vector(helpers.offsets(slot)['smoke_'+str(n)])-Vector((-n,3,-2))).length < .00001
slot.donor = 'exhaust_single'
assert any('smoke' in msg for msg in export.problems(ctx)[0])
assert bpy.ops.apocars.smoke(index=idx, number=2, remove=True) == {'FINISHED'}
assert not export.problems(ctx)[0], export.problems(ctx)
with tempfile.TemporaryDirectory() as tmp:
    path = Path(tmp)
    glb,lua = export.write(ctx, str(path/'Old'/'apocars'))
    assert 'smoke_1 =' in Path(lua).read_text() and 'smoke_2 =' not in Path(lua).read_text()
    doc,_ = glbpack._read(glb)
    assert h.name in {n['name'] for n in doc['nodes']}
    (path/'Old'/'Old.dll').write_bytes(b'old')
    (path/'Old'/'apocars.standalone').touch()
    (path/'Old'/'apocars'/'extra.dll').touch()
    (path/'Old'/'apocars'/'secret.txt').touch()
    # Generate independent packs with external textures in the temporary directory.
    cars = [path/'Old']
    for name in ('fixture_a', 'fixture_b'):
        car = path / name
        s.asset_id = name
        asset, _ = export.write(ctx, str(car))
        meta, binary = glbpack._read(asset)
        (car/'textures').mkdir(exist_ok=True)
        shutil.copyfile(base/'icon.png', car/'textures/test.png')
        meta['images'] = [{'uri': 'textures/test.png'}]
        glbpack._write(asset, meta, binary)
        cars.append(car)
    assert repack.package(cars,path,False) == (3,1)
    assert repack.package(cars,path,True) == (3,3)
    with zipfile.ZipFile(path/'SUKA-Cars.zip') as z:
        assert not z.testzip()
        assert z.read('Apocars/Apocars.dll') == (build.RUNTIME/'Apocars.dll').read_bytes()
        assert len([n for n in z.namelist() if n.endswith('.lua')]) == 3
        assert not any(n.endswith(('Old.dll','extra.dll','.standalone','secret.txt')) for n in z.namelist())
        for car in cars[1:]:
            for f in (car/'textures').iterdir():
                assert z.read(f'Apocars/apocars/{car.name}/textures/{f.name}') == f.read_bytes()
    for inputs, issue in [(cars,'exists'),(cars+cars,'Duplicate')]:
        try:
            repack.package(inputs,path,False)
            assert False
        except ValueError as ex:
            assert issue in str(ex)
    assert (path/'Old'/'Old.dll').read_bytes() == b'old'
    Path(glb).unlink()
    try:
        repack.assets([cars[0]])
        assert False
    except ValueError as exc:
        assert 'Missing' in str(exc)
    bpy.ops.apocars.folder()
    assert len(ctx.window_manager.apo_folders) == 1
    bpy.ops.apocars.folder(index=0)
apocars.unregister()
print('Smoke, convex and migration tests passed')
