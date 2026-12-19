"""blender -b --factory-startup --python-exit-code 1 -P tests/placement_blender.py"""
import sys
import tempfile
from pathlib import Path
from unittest.mock import patch
import bpy
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "blender"))
import apocars
from apocars import export, placement, glbpack


def test(folder):
    ctx = bpy.context
    s = ctx.scene.apocars
    s.body = bpy.data.objects["Cube"]
    bpy.ops.apocars.setup()
    for i, x in enumerate(s.slots):
        if x.kind in ("engine", "radiator", "wheel", "steeringwheel", "switchpanel"):
            bpy.ops.apocars.slot_add(index=i)
    wheels = [x.obj for x in s.slots if x.kind == "wheel"]
    assert len(wheels) == 4
    s.root.location = (3, 5, 2)
    s.root.rotation_euler.z = 0.6
    s.root.scale = (2, 2, 2)
    ctx.view_layer.update()
    poses = [o.location.copy() for o in wheels]
    for o in wheels:
        o.location = (0, 0, 0)
    ctx.view_layer.update()
    assert any("overlap" in e for e in export.problems(ctx)[0])
    for o, p in zip(wheels, poses):
        o.location = p
    ctx.view_layer.update()
    assert not any("overlap" in e for e in export.problems(ctx)[0])
    glb, lua = map(Path, export.write(ctx, folder))
    before = glb.read_bytes(), lua.read_bytes()
    orig = glbpack._read
    def changed(path):
        doc, buf = orig(path)
        n = next(n for n in doc['nodes'] if n['name'] == wheels[0].name)
        n['translation'] = [0, 0, 0]
        return doc, buf
    with patch.object(glbpack, "_read", changed):
        try:
            export.write(ctx, folder)
            raise AssertionError("incorrect GLB was accepted")
        except placement.PlacementError as exc:
            assert wheels[0].name in str(exc)
    assert before == (glb.read_bytes(), lua.read_bytes())
    assert tuple(s.root.location) == (3, 5, 2)
    print("Placement tests passed")


apocars.register()
try:
    with tempfile.TemporaryDirectory() as folder:
        test(folder)
finally:
    apocars.unregister()
