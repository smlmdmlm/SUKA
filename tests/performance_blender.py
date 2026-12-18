"""Run from Blender with factory startup to check traversal and background helpers."""
from pathlib import Path
import os
import sys
import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "blender"))
import apocars
from apocars import colliders, export, fitted, library, ops, ui

apocars.register()
ctx = bpy.context
s = ctx.scene.apocars
s.body = bpy.data.objects['Cube']
bpy.ops.apocars.setup()
for items in (s.boxes, s.slots):
    grouped = ui.rows_by_kind(items)
    for kind, group in grouped.items():
        assert group == [(i, o) for i, o in enumerate(items) if o.kind == kind]
idx = next(i for i, slot in enumerate(s.slots) if slot.kind == 'door')
bpy.ops.apocars.slot_add(index=idx)
slot = s.slots[idx]
bpy.ops.mesh.primitive_cube_add()
obj = ctx.object
obj.modifiers.new("smooth", "SUBSURF").levels = 3
ctx.view_layer.update()
v, f = colliders.mesh_data(obj)
ev = obj.evaluated_get(ctx.evaluated_depsgraph_get())
ev.data.calc_loop_triangles()
assert np.array_equal(v, [x.co[:] for x in ev.data.vertices])
assert np.array_equal(f, [t.vertices[:] for t in ev.data.loop_triangles])
assert v.dtype == np.float64 and f.dtype == np.int32
assert bpy.ops.apocars.fit_model(index=idx) == {'FINISHED'}
assert set(fitted.nodes(slot)) == set(fitted.nodes(slot, ops.child_index()))
assert obj in export.objects_to_export(ctx)
obj[ops.ROLE] = 'preview'
assert obj not in export.objects_to_export(ctx)
del obj[ops.ROLE]
obj.parent = None
assert obj not in export.objects_to_export(ctx)
obj.parent = slot.fitted_root
assert obj in export.objects_to_export(ctx)

task = library.BackgroundTask([sys.executable, "-c", "print('x'*2000000); print('completed')"], os.environ)
assert task.process.wait(timeout=15) == 0
tail = task.output()
assert len(tail) <= 8192 and tail.strip().endswith("completed") and task.log.closed
apocars.unregister()
print("Hierarchy, mesh extraction and background task tests passed")
