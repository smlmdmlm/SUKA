"""Run after build.sh, with Blender factory startup and --python-exit-code 1."""
from pathlib import Path
import tempfile
import sys
import zipfile
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'blender'))
import apocars
from apocars import build, export, fitted, glbpack


def test(folder):
    ctx = bpy.context
    s = ctx.scene.apocars
    s.body = bpy.data.objects['Cube']
    bpy.ops.apocars.setup()
    for i, x in enumerate(s.slots):
        if x.kind in ('engine','radiator','wheel','gearlever','fuelcap','switchpanel','exhaust'):
            bpy.ops.apocars.slot_add(index=i)
    for i, b in enumerate(s.boxes):
        if b.kind in ('driver', 'ignition', 'com') and not b.obj:
            bpy.ops.apocars.box_add(index=i)
    bpy.ops.apocars.solid_add()
    s.asset_id = 'heavy'
    s.mod_name = 'Hauler'
    s.root.location = (2,1,-1)
    s.root.rotation_euler.z = 0.41
    wheels = [(i, x) for i,x in enumerate(s.slots) if x.kind == 'wheel' and x.obj]
    assert len(wheels) == 4
    idx, first = wheels[0]
    ctx.view_layer.update()
    assert 'brake_torque' not in export.spec(ctx,'heavy.glb')
    s.brake_torque = 5500
    bpy.ops.mesh.primitive_cube_add(size=1)
    tire=ctx.object
    tire.matrix_world=first.obj.matrix_world
    tire.scale=(0.22,0.82,0.82)
    ctx.view_layer.update()
    assert bpy.ops.apocars.fit_model(index=idx) == {'FINISHED'}
    first.donor='wheel_2'
    assert bpy.ops.apocars.link_wheels(index=idx) == {'FINISHED'}
    for _, w in wheels:
        assert w.donor=='wheel_2'
        mesh=next(o for o in fitted.nodes(w) if o.type=='MESH')
        assert mesh.data == tire.data
        assert (mesh.matrix_world.translation - w.obj.matrix_world.translation).length < .0001
        assert abs(fitted.wheel_radius(s.root,w,ctx.evaluated_depsgraph_get())-.41)<.00001
        facing = (s.root.matrix_world.inverted() @ mesh.matrix_world).to_3x3() @ Vector((1,0,0))
        assert facing.x*w.obj.location.x>0
    # Ensure an old stored shifter assembly cannot escape onto the fixed body.
    gi,gear=next((i,x) for i,x in enumerate(s.slots) if x.kind=='gearlever')
    assert bpy.ops.apocars.fit_model(index=gi)=={'CANCELLED'}
    group=bpy.data.objects.new('Fit_old_lever',None)
    ctx.collection.objects.link(group)
    group.parent=gear.obj
    group['apocars']='fitted'
    bpy.ops.mesh.primitive_cube_add(size=.1)
    ctx.object.name='LegacyLever'
    ctx.object.parent=group
    gear.fitted_root=group
    gear.donor='gearlever_1'
    assert not export.problems(ctx)[0],export.problems(ctx)
    spec=export.spec(ctx,'heavy.glb')
    assert 'kind = "gearlever"' in spec and 'donor = "gearlever_1"' not in spec
    assert spec.count('wheel_radius = 0.41')==4 and 'brake_torque = 5500' in spec
    wheels[1][1].wheel_size=False
    wheels[1][1].wheel_flip=True
    spec=export.spec(ctx,'heavy.glb')
    assert spec.count('wheel_radius = 0.41')==3 and spec.count('wheel_flip = true')==1
    s.game_dir=folder
    plugins=Path(folder)/'BepInEx/plugins'
    other=plugins/'Apocars/apocars/other/other.lua'
    other.parent.mkdir(parents=True)
    other.write_text('leave me alone')
    build.build(ctx,folder)
    assert other.read_text()=='leave me alone'
    assert (plugins/'Apocars/Apocars.dll').read_bytes()==(build.RUNTIME/'Apocars.dll').read_bytes()
    car=Path(build.asset_dir(folder,s.asset_id))
    doc,_=glbpack._read(str(car/'heavy.glb'))
    assert not any('LegacyLever' in n['name'] or 'Fit_old_lever' in n['name'] for n in doc['nodes'])
    nodes={n['name']:n for n in doc['nodes']}
    assert len({doc['nodes'][nodes[w.fitted_root.name]['children'][0]]['mesh'] for _,w in wheels})==1
    with zipfile.ZipFile(plugins/'Hauler.zip') as z:
        assert z.testzip() is None
        assert 'Apocars/apocars/heavy/heavy.lua' in z.namelist()
        assert {k for k in z.namelist() if k.endswith('.dll')}=={'Apocars/Apocars.dll','Apocars/MoonSharp.Interpreter.dll'}
        assert not any('other' in k or 'standalone' in k for k in z.namelist())
    print('Shared wheel, stock lever, brake export and package tests passed')


apocars.register()
with tempfile.TemporaryDirectory() as folder:
    test(folder)
