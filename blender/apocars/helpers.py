"""Non-destructive fitted-part tools for the SUKA sidebar."""
import bpy
import bmesh
from bpy.props import IntProperty, BoolProperty
from mathutils import Matrix

from . import conv, fitted
from .ops import S

OUTLETS = {'exhaust_single': 1, 'exhaust_motorcycle': 1, 'exhaust_duo': 2,
           'exhaust_quad': 4, 'exhaust_v6': 6}
MARK = '_apocars_smoke'
AUTO = '_apocars_hull'


def markers(slot):
    return [o for o in fitted.nodes(slot) if o.type == 'EMPTY' and MARK in o]


def offsets(slot):
    inv = slot.fitted_root.matrix_world.inverted_safe()
    return {'smoke_' + str(o[MARK]): conv.unity_pos(inv @ o.matrix_world.translation)
            for o in markers(slot)}


class APOCARS_OT_smoke(bpy.types.Operator):
    bl_idname = 'apocars.smoke'
    bl_label = 'Place smoke at 3D cursor'
    bl_description = 'Place a movable exhaust outlet at the 3D cursor. The game controls particle direction'
    bl_options = {'UNDO'}
    index: IntProperty()
    variant: IntProperty(default=-1, options={'SKIP_SAVE'})
    number: IntProperty(min=1, max=6)
    remove: BoolProperty(default=False)

    def execute(self, context):
        slot = fitted.model_at(S(context).slots[self.index], self.variant)
        if slot.kind != 'exhaust' or not slot.fitted_root or context.mode != 'OBJECT':
            return {'CANCELLED'}
        obj = next((o for o in markers(slot) if o[MARK] == self.number), None)
        if self.remove:
            if obj:
                if obj.children:
                    self.report({'ERROR'}, "Move children outside the smoke marker first")
                    return {'CANCELLED'}
                bpy.data.objects.remove(obj, do_unlink=True)
            return {'FINISHED'}
        if not obj:
            obj = bpy.data.objects.new(f'Smoke_{self.number}', None)
            slot.fitted_root.users_collection[0].objects.link(obj)
            obj.parent = slot.fitted_root
            obj[MARK] = self.number
            obj.empty_display_type = 'SPHERE'
            obj.empty_display_size = 0.035
            obj.show_in_front = True
        obj.matrix_world = Matrix.Translation(context.scene.cursor.location)
        for o in context.selected_objects:
            o.select_set(False)
        obj.select_set(True)
        context.view_layer.objects.active = obj
        context.view_layer.update()
        return {'FINISHED'}


def draw_smoke(layout, slot, index, variant=-1):
    count = OUTLETS.get(slot.donor, 1)
    active = {o[MARK]: o for o in markers(slot)}
    layout.label(text='Smoke outlets • place at 3D cursor')
    for num in sorted(set(range(1, count+1)) | set(active)):
        row = layout.row(align=True)
        if num in active:
            row.operator('apocars.select', text=active[num].name).name = active[num].name
        op = row.operator('apocars.smoke', text='' if num in active else f'Place outlet {num}', icon='PIVOT_CURSOR')
        op.index, op.number, op.variant = index, num, variant
        if num in active:
            op = row.operator('apocars.smoke', text='', icon='X')
            op.index, op.number, op.remove, op.variant = index, num, True, variant


def hull_mesh(obj, depsgraph):
    import numpy as np
    evaluated = obj.evaluated_get(depsgraph)
    vertices = evaluated.data.vertices
    points = np.empty(len(vertices)*3, dtype=np.float32)
    vertices.foreach_get('co', points)
    points = np.unique(points.reshape(-1, 3), axis=0)
    if len(points) < 4 or not np.isfinite(points).all() or np.linalg.matrix_rank((points-points[0]).astype(float)) < 3:
        raise ValueError(f"{obj.name} needs volume. Add thickness to flat geometry")
    # Keep dense hulls below 255 triangles. Preserve axis extrema and sample
    # the remaining support points uniformly over a sphere.
    def simplify(points):
        i = np.arange(120)
        z = (i + .5)/60 - 1
        r = np.sqrt(1-z*z)
        a = i * 2.39996323
        directions = np.vstack([np.eye(3), -np.eye(3), np.column_stack([r*np.cos(a),r*np.sin(a),z])])
        return points[sorted({int(np.argmax(np.einsum('ij,j->i', points, d))) for d in directions})]

    def hull(coords):
        bm = bmesh.new()
        try:
            verts = [bm.verts.new(p) for p in coords]
            bmesh.ops.convex_hull(bm, input=verts, use_existing_faces=False)
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
            bmesh.ops.triangulate(bm, faces=list(bm.faces))
            if len(bm.faces) > 252:
                return None
            if len(bm.faces) < 4 or not all(e.is_manifold for e in bm.edges) or bm.calc_volume() < 1e-12:
                raise ValueError(f"{obj.name} has no closed convex volume")
            mesh = bpy.data.meshes.new('Convex_' + obj.name)
            bm.to_mesh(mesh)
            mesh.update()
            return mesh
        finally:
            bm.free()
    mesh = hull(points)
    return mesh if mesh is not None else hull(simplify(points))


class APOCARS_OT_convex(bpy.types.Operator):
    bl_idname = 'apocars.convex'
    bl_label = 'Create convex collision from object'
    bl_description = 'Build or refresh a wireframe convex helper for each selected fitted mesh, including modifiers'
    bl_options = {'UNDO'}
    index: IntProperty()
    variant: IntProperty(default=-1, options={'SKIP_SAVE'})

    def execute(self, context):
        slot = fitted.model_at(S(context).slots[self.index], self.variant)
        if context.mode != 'OBJECT' or not slot.fitted_root or slot.kind in ('wheel', 'gearlever'):
            return {'CANCELLED'}
        group = set(fitted.nodes(slot))
        sources = [o for o in context.selected_objects if o in group and o.type == 'MESH' and not fitted.helper(o)]
        if not sources:
            self.report({'ERROR'}, "Select a visible mesh in this fitted part")
            return {'CANCELLED'}
        meshes = []
        try:
            deps = context.evaluated_depsgraph_get()
            for src in sources:
                meshes.append(hull_mesh(src, deps))
        except (ValueError, RuntimeError) as exc:
            for mesh in meshes:
                bpy.data.meshes.remove(mesh)
            self.report({'ERROR'}, str(exc))
            return {'CANCELLED'}
        for src, mesh in zip(sources, meshes):
            obj = next((c for c in src.children if c.type == 'MESH' and c.get(AUTO) and fitted.helper(c)), None)
            if obj:
                old = obj.data
                obj.data = mesh
                if not old.users:
                    bpy.data.meshes.remove(old)
            else:
                obj = bpy.data.objects.new('collider_' + src.name, mesh)
                src.users_collection[0].objects.link(obj)
                obj.parent = src
                obj[AUTO] = True
            obj.matrix_parent_inverse = Matrix.Identity(4)
            obj.matrix_basis = Matrix.Identity(4)
            obj.display_type, obj.show_in_front = 'WIRE', False
        self.report({'INFO'}, f"Built {len(meshes)} convex helper(s)")
        return {'FINISHED'}


def register():
    bpy.utils.register_class(APOCARS_OT_smoke)
    bpy.utils.register_class(APOCARS_OT_convex)


def unregister():
    bpy.utils.unregister_class(APOCARS_OT_convex)
    bpy.utils.unregister_class(APOCARS_OT_smoke)
