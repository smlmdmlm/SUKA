"""Optional fitted models. Only the vehicle owns the preset and the exported geometry."""
import math
import bpy
from bpy.props import BoolProperty, IntProperty
from mathutils import Matrix

from . import game
from .ops import ROLE, S, game_dir, parent_keep


def donors(slot, context=None):
    pid = game.part_id(slot.kind)
    names = game.data()["parts_by_id"].get(pid, [])
    if context is None:
        return names
    # Prefer the installed game's names and include newer donors from its dump.
    index = game.index(game_dir(context))
    local = [name for name, info in index.items() if info.get("id") == pid]
    return local + [name for name in names if name not in local]


def search(self, context, text):
    return [n for n in donors(self, context) if text.casefold() in n.casefold()]


def nodes(slot, children=None):
    root = slot.fitted_root
    if not root:
        return []
    if children is None:
        return [root, *root.children_recursive]
    group = [root]
    for obj in group:
        group.extend(children.get(obj, ()))
    return group


def helper(o):
    return o.name.lower().startswith("collider_")


def validate(context, s, exported, children=None):
    index = game.index(game_dir(context))
    errors = []
    used = set()
    reserved = {s.body, s.root}
    reserved.update(t for slot in s.slots for t in (slot.obj, slot.column, slot.stock_mesh, slot.lifted_mesh))
    reserved.update(t for box in s.boxes for t in (box.obj, box.sit, box.exit))
    reserved.update(x.obj for x in s.solids)
    for slot in s.slots:
        root = slot.fitted_root
        if not root or slot.kind == "gearlever":
            continue
        group = set(nodes(slot, children))
        if not slot.obj or root.parent != slot.obj or not group.issubset(exported):
            errors.append(f"{root.name}: keep the fitted group under its attachment point")
        if root.type != 'EMPTY' or group & (reserved | used):
            errors.append(f"{root.name}: a fitted model must be separate from the body, controls and other presets")
        used.update(group)
        if slot.kind == 'exhaust':
            from .helpers import markers, OUTLETS, MARK
            numbers = [o[MARK] for o in markers(slot)]
            if len(numbers) != len(set(numbers)) or any(not 1 <= n <= OUTLETS.get(slot.donor, 6) for n in numbers):
                errors.append(f"{root.name}: remove duplicate or extra smoke markers for this donor")
        if slot.kind == "seat" and slot.sleep_cushion and (slot.sleep_cushion not in group or slot.sleep_cushion.type != 'MESH'):
            errors.append(f"{root.name}: choose a sleep cushion belonging to this seat")
        pid = game.part_id(slot.kind)
        if (slot.donor not in game.data()["parts_by_id"].get(pid, ()) and
                index.get(slot.donor, {}).get("id") != pid):
            errors.append(f"{root.name}: choose a matching vanilla {slot.kind} with Test or Vanilla part")
        if not any(o.type == "MESH" and not helper(o) and len(o.data.polygons) for o in group):
            errors.append(f"{root.name}: missing visible mesh")
        for o in group:
            if o.type not in ('MESH', 'EMPTY'):
                errors.append(f"{o.name}: use only meshes and empties in a fitted group")
            if o.type == 'MESH' and helper(o) and min(o.dimensions) < 0.00001:
                errors.append(f"{o.name}: collision helpers must have volume")
    for o in exported - used:
        if o.get(ROLE) == 'fitted':
            errors.append(f"{o.name}: unassigned fitted group. Move outside the car or remove it")
    return errors


def release(slot, s):
    root = slot.fitted_root
    if root:
        # Keep the whole assembly editable, outside the vehicle export. In
        # particular, former helpers must never become visible body geometry.
        if root.get(ROLE) == 'fitted' and root not in (s.root, s.body):
            world = root.matrix_world.copy()
            root.parent = None
            root.matrix_world = world
            del root[ROLE]
        slot.fitted_root = None
    slot.donor = ""
    slot.follow_light = False
    slot.sleep_cushion = None


class APOCARS_OT_fit_model(bpy.types.Operator):
    bl_idname = "apocars.fit_model"
    bl_label = "Fit selected model"
    bl_description = ("Group selected meshes and their children at this point, keeping their position. "
                      "Include collider_ helpers. The model appears only with the chosen vanilla item")
    bl_options = {'REGISTER', 'UNDO'}
    index: IntProperty()
    clear: BoolProperty(default=False)

    @classmethod
    def description(cls, context, props):
        if props.clear:
            return "Keep the model in the scene outside the vehicle export"
        return cls.bl_description

    def execute(self, context):
        s = S(context)
        slot = s.slots[self.index]
        if self.clear:
            release(slot, s)
            return {'FINISHED'}
        if slot.kind == "gearlever" or slot.fitted_root or not slot.obj or context.mode != 'OBJECT':
            return {'CANCELLED'}
        selected = set(context.selected_objects) - {slot.obj}
        group = selected.union(*(set(o.children_recursive) for o in selected))
        protected = {s.root, s.body}
        protected.update(t for x in s.slots for t in (x.obj, x.column, x.stock_mesh, x.lifted_mesh))
        protected.update(t for x in s.slots for t in nodes(x))
        protected.update(x.obj for x in s.solids)
        if (group & protected or any(o.get(ROLE) or o.type not in {'MESH', 'EMPTY'} for o in group)
                or not any(o.type == 'MESH' and not helper(o) for o in group)):
            self.report({'ERROR'}, "Select separate model meshes and optional helpers, without car objects or previews")
            return {'CANCELLED'}
        root = bpy.data.objects.new("Fit_" + slot.obj.name, None)
        context.collection.objects.link(root)
        root[ROLE] = "fitted"
        root.empty_display_size = 0.12
        root.parent = slot.obj
        root.matrix_parent_inverse = Matrix.Identity(4)
        context.view_layer.update()
        for o in selected:
            if o.parent not in group:
                parent_keep(o, root)
        slot.fitted_root = root
        slot.donor = slot.preview or slot.donor
        return {'FINISHED'}


class APOCARS_OT_fit_collision(bpy.types.Operator):
    bl_idname = "apocars.fit_collision"
    bl_label = "Toggle collision helpers"
    bl_description = "Mark or unmark selected meshes in this group as collider_ helpers"
    bl_options = {'REGISTER', 'UNDO'}
    index: IntProperty()

    def execute(self, context):
        group = set(nodes(S(context).slots[self.index]))
        for o in context.selected_objects:
            if o in group and o.type == 'MESH':
                if helper(o):
                    o.name = o.name[9:] or "Mesh"
                    o.display_type = o.get("_apo_display", 'TEXTURED')
                    o.show_in_front = bool(o.get("_apo_front", False))
                else:
                    o["_apo_display"], o["_apo_front"] = o.display_type, o.show_in_front
                    o.name = "collider_" + o.name
                    o.display_type, o.show_in_front = 'WIRE', True
        return {'FINISHED'}


def wheel_radius(root, slot, depsgraph):
    """Measure evaluated geometry in metres perpendicular to the marker axle.
    Cancel translation and rotation only, so authored scales are preserved.
    """
    hub = slot.obj.matrix_world
    for_root = root.matrix_world.inverted()
    pos, rot, _ = (for_root @ hub).decompose()
    axes = rot.inverted().to_matrix().to_4x4() @ Matrix.Translation(-pos) @ for_root
    ymin = zmin = math.inf
    ymax = zmax = -math.inf
    for obj in nodes(slot):
        if obj.type != 'MESH' or helper(obj):
            continue
        ev = obj.evaluated_get(depsgraph)
        transform = axes @ ev.matrix_world
        for v in ev.data.vertices:
            p = transform @ v.co
            ymin, ymax = min(ymin, p.y), max(ymax, p.y)
            zmin, zmax = min(zmin, p.z), max(zmax, p.z)
    radius = 0.5 * max(ymax - ymin, zmax - zmin)
    if not 0.01 <= radius <= 10:
        from .placement import PlacementError
        raise PlacementError(f"{slot.obj.name} has an invalid tire radius. Centre the mesh on the wheel point")
    return radius


class APOCARS_OT_link_wheels(bpy.types.Operator):
    bl_idname = "apocars.link_wheels"
    bl_label = "Link to empty wheel points"
    bl_description = "Copy the donor and link this wheel mesh to every unbound wheel, turning opposite rims outwards"
    bl_options = {'REGISTER', 'UNDO'}
    index: IntProperty()

    def execute(self, context):
        s = S(context)
        source = s.slots[self.index]
        targets = [x for x in s.slots if x.kind == 'wheel' and x.obj and not x.fitted_root]
        if source.kind != 'wheel' or not source.fitted_root or not source.obj or not targets:
            self.report({'WARNING'}, "Fit one wheel and leave at least one other wheel point unbound")
            return {'CANCELLED'}
        context.view_layer.update()
        inv = s.root.matrix_world.inverted()
        def right(x):
            return (inv @ x.obj.matrix_world).translation.x < 0
        # Copy objects, retaining Blender mesh data links and their per-piece transforms.
        local = source.obj.matrix_world.inverted_safe() @ source.fitted_root.matrix_world
        for dst in targets:
            clones = {o: o.copy() for o in nodes(source)}
            for old, new in clones.items():
                context.collection.objects.link(new)
                if old != source.fitted_root:
                    new.parent = clones[old.parent]
                    new.matrix_parent_inverse = old.matrix_parent_inverse.copy()
                    new.matrix_basis = old.matrix_basis.copy()
            top = clones[source.fitted_root]
            top.name = 'Fit_' + dst.obj.name
            top.parent = dst.obj
            top.matrix_parent_inverse = Matrix.Identity(4)
            turn = Matrix.Rotation(math.pi, 4, 'Z') if right(source) != right(dst) else Matrix.Identity(4)
            top.matrix_basis = turn @ local
            dst.fitted_root, dst.donor = top, source.donor
            dst.wheel_size, dst.wheel_flip = source.wheel_size, source.wheel_flip
        context.view_layer.update()
        self.report({'INFO'}, f"Linked {len(targets)} wheel points")
        return {'FINISHED'}


def draw(col, slot, index, children=None):
    if slot.kind == 'gearlever':
        if slot.obj:
            col.label(text="Stock gear lever only", icon='INFO')
        if slot.fitted_root:
            op = col.operator("apocars.fit_model", text="Unbind stored model")
            op.index, op.clear = index, True
        return
    if not slot.fitted_root and (not slot.obj or slot.kind not in game.data()["kinds"] or slot.kind == "suspension"):
        return
    if not slot.fitted_root:
        col.operator("apocars.fit_model", text="Fit selected model", icon='MOD_BUILD').index = index
        return
    b = col.box()
    r = b.row(align=True)
    r.operator("apocars.select", text=slot.fitted_root.name, icon='OUTLINER_OB_EMPTY').name = slot.fitted_root.name
    op = r.operator("apocars.fit_model", text="Unbind model")
    op.index, op.clear = index, True
    b.prop(slot, "donor", text="Vanilla part", icon='VIEWZOOM')
    if slot.kind == "seat":
        b.prop(slot, "sleep_cushion")
        b.label(text="Requires a donor with a sleep trigger", icon='INFO')
    if slot.kind == 'exhaust':
        from .helpers import draw_smoke
        draw_smoke(b, slot, index)
    if slot.kind == "headlight":
        b.prop(slot, "follow_light")
        if slot.follow_light:
            b.label(text="Off uses Base Color")
            b.label(text="On uses Emission Color, strength 1+")
    if slot.preview and slot.preview != slot.donor:
        b.label(text="Testing a different part", icon='INFO')
    if slot.kind == 'wheel':
        b.prop(slot, 'wheel_size')
        b.prop(slot, 'wheel_flip')
        b.operator("apocars.link_wheels").index = index
        b.label(text="Rolling contact uses the wheel controller")
        return
    b.operator("apocars.convex", icon='MESH_ICOSPHERE').index = index
    b.operator("apocars.fit_collision", text="Toggle selected colliders").index = index
    count = sum(o.type == 'MESH' and helper(o) for o in nodes(slot, children))
    b.label(text=f"{count} collision helpers" if count else "Uses vanilla collision")


def register():
    bpy.utils.register_class(APOCARS_OT_link_wheels)
    bpy.utils.register_class(APOCARS_OT_fit_model)
    bpy.utils.register_class(APOCARS_OT_fit_collision)


def unregister():
    bpy.utils.unregister_class(APOCARS_OT_fit_collision)
    bpy.utils.unregister_class(APOCARS_OT_fit_model)
    bpy.utils.unregister_class(APOCARS_OT_link_wheels)
