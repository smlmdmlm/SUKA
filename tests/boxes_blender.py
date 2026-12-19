"""Editable body, sidecar and fitted boxes in a saved project and real GLBs."""
from pathlib import Path
import struct
from types import SimpleNamespace
import sys
import tempfile
import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'blender'))
import apocars
from apocars import export, game, glbpack, ops, shapes, ui


class Layout:
    """Record the operators emitted by panel draw calls in background Blender."""
    def __init__(self):
        self.buttons = []

    def __getattr__(self, name):
        return lambda *args, **kwargs: self

    def operator(self, op, **kwargs):
        self.buttons.append(op)
        return SimpleNamespace()

    def prop(self, settings, name, **kwargs):
        assert hasattr(settings, name), name


def controls(ctx):
    layout = Layout()
    ui.APOCARS_PT_attach.draw(SimpleNamespace(layout=layout), ctx)
    return layout.buttons


def taper(o):
    assert o.type == 'MESH' and len(o.data.vertices) == 8
    assert bpy.ops.apocars.edit_box(name=o.name) == {'FINISHED'}
    assert bpy.context.mode == 'EDIT_MESH' and bpy.context.object == o
    bm = bmesh.from_edit_mesh(o.data)
    for vertex in bm.verts:
        if vertex.co.z > 0:
            vertex.co.x *= 0.6
    bmesh.update_edit_mesh(o.data)
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.update()
    assert len({round(v.co.x, 5) for v in o.data.vertices}) == 4


def check_glb(path, names):
    doc, data = glbpack._read(str(path))
    for name in names:
        node = next(n for n in doc['nodes'] if n['name'] == name)
        prim = doc['meshes'][node['mesh']]['primitives'][0]
        acc = doc['accessors'][prim['attributes']['POSITION']]
        view = doc['bufferViews'][acc['bufferView']]
        off = view.get('byteOffset', 0) + acc.get('byteOffset', 0)
        xs = {round(struct.unpack_from('<f', data, off + i * view.get('byteStride', 12))[0], 5)
              for i in range(acc['count'])}
        assert len(xs) == 4, (name, xs)


def run(folder):
    ctx = bpy.context
    s = ctx.scene.apocars
    s.asset_id = 'box_test'
    s.body = bpy.data.objects['Cube']
    bpy.ops.apocars.setup()
    for i, x in enumerate(s.slots):
        if x.kind in ('engine', 'radiator', 'exhaust', 'wheel', 'fuelcap', 'switchpanel', 'bumper'):
            bpy.ops.apocars.slot_add(index=i)
    for i, x in enumerate(s.boxes):
        if x.kind in ('driver', 'ignition', 'com') and not x.obj:
            bpy.ops.apocars.box_add(index=i)
    assert all(not getattr(s, 'open_' + kind) for kind, _ in game.KINDS)
    s.open_bumper = True
    s.root.location = (3, 5, 1)
    s.root.rotation_euler.z = 0.44
    ctx.view_layer.update()
    bpy.ops.apocars.solid_add()
    sol = s.solids[0]
    assert ctx.object == sol.obj and not shapes.use_mesh(sol)
    body = sol.obj.name
    taper(sol.obj)
    assert shapes.use_mesh(sol) and not sol.obj.children
    sol.show = False
    assert sol.obj.hide_get()
    old = ops.new_empty(ctx, 'Legacy', 'box', Vector((0.2, 0.1, 0.5)), 'CUBE', scale=Vector((2, 0.7, 0.4)))
    old.rotation_euler.y = 0.35
    s.solids.add().obj = old
    ctx.view_layer.update()
    before = old.matrix_world.copy()
    assert bpy.ops.apocars.edit_box(name='Legacy') == {'FINISHED'}
    bpy.ops.object.mode_set(mode='OBJECT')
    assert s.solids[1].obj.type == 'MESH' and not shapes.use_mesh(s.solids[1])
    assert all(abs(a-b) < 1e-5 for x,y in zip(before, ctx.object.matrix_world) for a,b in zip(x,y))
    idx = next(i for i, x in enumerate(s.slots) if x.kind == 'bumper')
    slot = s.slots[idx]
    names = [body]
    for n in (-1, 0):
        bpy.ops.mesh.primitive_cube_add(size=0.5, location=(3, 5, 1))
        assert bpy.ops.apocars.fit_model(index=idx, add_variant=n >= 0) == {'FINISHED'}
        model = slot if n < 0 else slot.variants[n]
        if n == 0:
            model.donor = 'bumper_2'
        assert bpy.ops.apocars.fit_box(index=idx, variant=n) == {'FINISHED'}
        assert ctx.object.parent == model.fitted_root and ctx.object.name.startswith('collider_')
        names.append(ctx.object.name)
        taper(ctx.object)
    bpy.ops.apocars.fit_box(index=idx)
    assert bpy.ops.apocars.fit_box(index=idx, remove=ctx.object.name) == {'FINISHED'}
    assert controls(ctx).count("apocars.fit_box") == 4
    slot.point_open = False
    assert "apocars.fit_box" not in controls(ctx)
    s.open_bumper = False
    assert "apocars.slot_delete" not in controls(ctx)
    s.open_bumper = True
    bpy.ops.mesh.primitive_cube_add(size=0.45, location=(2, 4, 1))
    bpy.ops.apocars.mesh_to_part(kind='door')
    i = next(i for i, x in enumerate(s.slots) if x.part_mesh)
    part = s.slots[i]
    part.part_id = 'box_door'
    assert bpy.ops.apocars.part_box(index=i, which='solid') == {'FINISHED'}
    assert ctx.object.parent == part.part_mesh
    side = ctx.object.name
    taper(ctx.object)
    assert "apocars.collider_box" in controls(ctx)
    part.part_open = False
    assert "apocars.collider_box" not in controls(ctx)
    part.show_colliders = False
    for name in names + [side]:
        assert not bpy.data.objects[name].show_in_front
        bpy.data.objects[name].show_in_front = True
    project = str(folder / 'boxes.blend')
    bpy.ops.wm.save_as_mainfile(filepath=project)
    bpy.ops.wm.open_mainfile(filepath=project)
    s = ctx.scene.apocars
    assert all(not bpy.data.objects[name].show_in_front for name in names + [side])
    assert s.open_bumper and not s.slots[idx].point_open and not s.slots[i].part_open
    assert not export.problems(ctx)[0], export.problems(ctx)
    glb, lua = export.write(ctx, str(folder))
    check_glb(glb, names)
    check_glb(folder / 'box_door.glb', [side])
    for file, name in [(Path(lua), body), (folder / 'box_door.lua', side)]:
        row = next(line for line in file.read_text().splitlines() if name in line and 'solid' in line)
        assert 'mesh = true' in row and 'hidden = true' in row, row
    assert 'mesh = true' not in next(row for row in Path(lua).read_text().splitlines() if 'Legacy' in row)
    assert bpy.data.objects[body].hide_get() and bpy.data.objects[side].hide_get()


apocars.register()
with tempfile.TemporaryDirectory() as tmp:
    run(Path(tmp))
apocars.unregister()
print('Editable collision boxes, old box conversion, variants, saved folds and GLB vertices passed')
