"""Optional fitted models. Only the vehicle owns the preset and the exported geometry."""
import math
import bpy
from bpy.props import BoolProperty, IntProperty
from mathutils import Matrix, Vector

from . import game
from .ops import ROLE, S, game_dir, parent_keep


HINGED = {"door", "hood", "trunk"}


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


def models(slot):
    return [slot, *slot.variants]


def model_at(slot, variant):
    return slot if variant < 0 else slot.variants[variant]


def any_bumper(slot):
    return slot.kind == "bumper" and getattr(slot, "any_bumper", False)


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
    reserved.update(t for box in s.boxes for t in (box.obj, box.sit, box.exit, box.exit_box, box.third_view))
    reserved.update(x.obj for x in s.solids)
    from . import meshparts
    for slot in s.slots:
        if slot.kind == "gearlever":
            continue
        if slot.variants and (slot.fixed or slot.part_mesh or not slot.fitted_root):
            errors.append(f"{slot.kind}: alternate models need a removable fitted base model")
        pid = game.part_id(slot.kind)
        claimed = set()
        for model in models(slot):
            root = model.fitted_root
            if not root and not slot.part_mesh:
                if model != slot:
                    errors.append(f"{slot.kind}: remove the empty variant or fit its mesh again")
                continue
            label = root.name if root else slot.part_mesh.name
            if not slot.fixed and not any_bumper(model):
                primary = meshparts.template_of(slot) if slot.part_mesh else model.donor
                for name in [primary, *(d.donor for d in model.donors)]:
                    if name not in game.data()["parts_by_id"].get(pid, ()) and index.get(name, {}).get("id") != pid:
                        errors.append(f"{label}: choose a matching vanilla {slot.kind} with Test or Vanilla part")
                    elif name.casefold() in claimed:
                        errors.append(f"{label}: duplicate vanilla part '{name}' on this point")
                    claimed.add(name.casefold())
            if not root:
                continue
            group = set(nodes(model, children))
            if not slot.obj or root.parent != slot.obj or not group.issubset(exported):
                errors.append(f"{root.name}: keep the fitted group under its attachment point")
            if root.type != 'EMPTY' or group & (reserved | used):
                errors.append(f"{root.name}: a fitted model must be separate from the body, controls and other presets")
            used.update(group)
            if slot.kind == 'exhaust':
                from .helpers import markers, OUTLETS, MARK
                numbers = [o[MARK] for o in markers(model)]
                outlets = min(OUTLETS.get(n, 6) for n in [model.donor, *(d.donor for d in model.donors)])
                if len(numbers) != len(set(numbers)) or any(not 1 <= n <= outlets for n in numbers):
                    errors.append(f"{root.name}: remove duplicate or extra smoke markers for this donor")
            if slot.kind == "seat" and model.sleep_cushion and (model.sleep_cushion not in group or model.sleep_cushion.type != 'MESH'):
                errors.append(f"{root.name}: choose a sleep cushion belonging to this seat")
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
    for model in models(slot):
        unbind(model, s)
    slot.variants.clear()
    slot.fixed = False
    slot.open_angle = 0
    slot.any_bumper = True


def unbind(slot, s):
    root = slot.fitted_root
    if root:
        # Keep the whole assembly editable, outside the vehicle export. In
        # particular, former helpers must never become visible body geometry.
        if root.get(ROLE) == 'fitted' and root not in (s.root, s.body):
            for o in nodes(slot):
                if o.name in bpy.context.view_layer.objects:
                    o.hide_set(False)
            world = root.matrix_world.copy()
            root.parent = None
            root.matrix_world = world
            del root[ROLE]
        slot.fitted_root = None
    slot.donor = ""
    slot.donors.clear()
    slot.follow_light = False
    slot.sleep_cushion = None


class APOCARS_OT_fit_model(bpy.types.Operator):
    bl_idname = "apocars.fit_model"
    bl_label = "Fit selected model"
    bl_description = ("Group selected meshes and their children at this point, keeping their position. "
                      "Include collider_ helpers. The model appears only with the chosen vanilla item")
    bl_options = {'REGISTER', 'UNDO'}
    index: IntProperty()
    clear: BoolProperty(default=False, options={'SKIP_SAVE'})
    add_variant: BoolProperty(default=False, options={'SKIP_SAVE'})
    variant: IntProperty(default=-1, options={'SKIP_SAVE'})

    @classmethod
    def description(cls, context, props):
        if props.clear:
            return "Keep the model in the scene outside the vehicle export"
        return cls.bl_description

    def execute(self, context):
        s = S(context)
        slot = s.slots[self.index]
        if self.clear:
            if self.variant >= 0:
                unbind(slot.variants[self.variant], s)
                slot.variants.remove(self.variant)
                if not slot.variants:
                    for obj in nodes(slot):
                        if obj.name in context.view_layer.objects:
                            obj.hide_set(False)
            elif slot.variants:
                self.report({'WARNING'}, "Unbind the alternate models before the base model")
                return {'CANCELLED'}
            else:
                release(slot, s)
            return {'FINISHED'}
        if self.add_variant != bool(slot.fitted_root) or slot.fixed:
            return {'CANCELLED'}
        if slot.kind == "gearlever" or slot.part_mesh or not slot.obj or context.mode != 'OBJECT':
            return {'CANCELLED'}
        selected = set(context.selected_objects) - {slot.obj}
        group = selected.union(*(set(o.children_recursive) for o in selected))
        protected = {s.root, s.body}
        protected.update(t for x in s.slots for t in (x.obj, x.column, x.stock_mesh, x.lifted_mesh))
        protected.update(t for x in s.slots for model in models(x) for t in nodes(model))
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
        model = slot.variants.add() if self.add_variant else slot
        if self.add_variant:
            model.kind = slot.kind
        model.fitted_root = root
        model.donor = slot.preview or model.donor
        return {'FINISHED'}


class APOCARS_OT_fit_donor(bpy.types.Operator):
    bl_idname = "apocars.fit_donor"
    bl_label = "Edit vanilla parts"
    bl_description = "Choose which vanilla items share this model"
    bl_options = {'UNDO'}
    index: IntProperty(options={'SKIP_SAVE'})
    variant: IntProperty(default=-1, options={'SKIP_SAVE'})
    remove: IntProperty(default=-1, options={'SKIP_SAVE'})

    def execute(self, context):
        slot = S(context).slots[self.index]
        model = model_at(slot, self.variant)
        if self.remove < 0:
            row = model.donors.add()
            row.kind = slot.kind
        else:
            model.donors.remove(self.remove)
        return {'FINISHED'}


class APOCARS_OT_fit_solo(bpy.types.Operator):
    bl_idname = "apocars.fit_solo"
    bl_label = "Show only this model"
    bl_description = "Isolate this model on this point in the viewport. All models still export"
    bl_options = {'UNDO'}
    index: IntProperty(options={'SKIP_SAVE'})
    variant: IntProperty(default=-1, options={'SKIP_SAVE'})
    show_all: BoolProperty(options={'SKIP_SAVE'})

    def execute(self, context):
        slot = S(context).slots[self.index]
        for number, model in enumerate(models(slot), -1):
            for obj in nodes(model):
                if obj.name in context.view_layer.objects:
                    obj.hide_set(not self.show_all and number != self.variant)
        return {'FINISHED'}


class APOCARS_OT_fit_box(bpy.types.Operator):
    bl_idname = "apocars.fit_box"
    bl_label = "Add box"
    bl_description = "Add a wire box around this fitted model. Press Tab to shape it in Edit Mode"
    bl_options = {'REGISTER', 'UNDO'}
    index: IntProperty(options={'SKIP_SAVE'})
    variant: IntProperty(default=-1, options={'SKIP_SAVE'})
    remove: bpy.props.StringProperty(options={'SKIP_SAVE'})

    def execute(self, context):
        from .ops import box_mesh, focus_box, unique
        if context.mode != 'OBJECT':
            self.report({'WARNING'}, "Finish the current edit with Tab first")
            return {'CANCELLED'}
        slot = S(context).slots[self.index]
        model = model_at(slot, self.variant)
        root = model.fitted_root
        if not root:
            return {'CANCELLED'}
        if self.remove:
            o = bpy.data.objects.get(self.remove)
            if not o or o.parent != root or not o.get("suka_box") or not helper(o) or o.children:
                return {'CANCELLED'}
            from .ops import remove_tree
            remove_tree(o)
            return {'FINISHED'}
        context.view_layer.update()
        inv = root.matrix_world.inverted_safe()
        points = []
        for obj in nodes(model):
            if obj.type != 'MESH' or helper(obj) or not obj.data.vertices:
                continue
            local = inv @ obj.matrix_world
            points.extend(local @ Vector(c) for c in obj.bound_box)
        if not points:
            self.report({'WARNING'}, "This group has no visible mesh to fit")
            return {'CANCELLED'}
        lo = Vector(min(p[i] for p in points) for i in range(3))
        hi = Vector(max(p[i] for p in points) for i in range(3))
        o = box_mesh(context, unique("collider_box_" + slot.kind), (lo + hi) / 2, (hi - lo) / 2, root)
        del o[ROLE]  # stays part of the fitted group through unbind and re-fit
        focus_box(context, o)
        return {'FINISHED'}


class APOCARS_OT_fit_collision(bpy.types.Operator):
    bl_idname = "apocars.fit_collision"
    bl_label = "Toggle collision helpers"
    bl_description = "Mark or unmark selected meshes in this group as collider_ helpers"
    bl_options = {'REGISTER', 'UNDO'}
    index: IntProperty()
    variant: IntProperty(default=-1, options={'SKIP_SAVE'})

    def execute(self, context):
        group = set(nodes(model_at(S(context).slots[self.index], self.variant)))
        for o in context.selected_objects:
            if o in group and o.type == 'MESH':
                if helper(o):
                    if o.get("suka_box"):
                        self.report({'WARNING'}, "Use the trash button to remove a generated collision box")
                        continue
                    o.name = o.name[9:] or "Mesh"
                    o.display_type = o.get("_apo_display", 'TEXTURED')
                    o.show_in_front = bool(o.get("_apo_front", False))
                else:
                    o["_apo_display"], o["_apo_front"] = o.display_type, o.show_in_front
                    o.name = "collider_" + o.name
                    o.display_type, o.show_in_front = 'WIRE', False
        return {'FINISHED'}


def wheel_radius(root, slot, depsgraph, model=None):
    """Measure evaluated geometry in metres perpendicular to the marker axle.
    Cancel translation and rotation only, so authored scales are preserved.
    """
    hub = slot.obj.matrix_world
    for_root = root.matrix_world.inverted()
    pos, rot, _ = (for_root @ hub).decompose()
    axes = rot.inverted().to_matrix().to_4x4() @ Matrix.Translation(-pos) @ for_root
    ymin = zmin = math.inf
    ymax = zmax = -math.inf
    for obj in nodes(model or slot):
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
        targets = [x for x in s.slots if x.kind == 'wheel' and x.obj and not x.fitted_root and not x.part_mesh]
        if source.kind != 'wheel' or not source.fitted_root or not source.obj or not targets:
            self.report({'WARNING'}, "Fit one wheel and leave at least one other wheel point unbound")
            return {'CANCELLED'}
        context.view_layer.update()
        inv = s.root.matrix_world.inverted()
        def right(x):
            return (inv @ x.obj.matrix_world).translation.x < 0
        # Copy objects, retaining Blender mesh data links and their per-piece transforms.
        for dst in targets:
            turn = Matrix.Rotation(math.pi, 4, 'Z') if right(source) != right(dst) else Matrix.Identity(4)
            for i, model in enumerate(models(source)):
                local = source.obj.matrix_world.inverted_safe() @ model.fitted_root.matrix_world
                clones = {o: o.copy() for o in nodes(model)}
                for old, new in clones.items():
                    context.collection.objects.link(new)
                    if old != model.fitted_root:
                        new.parent = clones[old.parent]
                        new.matrix_parent_inverse = old.matrix_parent_inverse.copy()
                        new.matrix_basis = old.matrix_basis.copy()
                top = clones[model.fitted_root]
                top.name = 'Fit_' + dst.obj.name
                top.parent = dst.obj
                top.matrix_parent_inverse = Matrix.Identity(4)
                top.matrix_basis = turn @ local
                copy = dst.variants.add() if i else dst
                if i:
                    copy.kind = 'wheel'
                copy.fitted_root, copy.donor = top, model.donor
                copy.wheel_size, copy.wheel_flip = model.wheel_size, model.wheel_flip
                for donor in model.donors:
                    row = copy.donors.add()
                    row.kind, row.donor = 'wheel', donor.donor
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
    if not slot.fitted_root and slot.variants:
        col.label(text="Base group missing", icon='ERROR')
        for i, model in enumerate(slot.variants):
            draw_model(col.box(), slot, model, index, i, children)
        return
    if not slot.fitted_root and (not slot.obj or slot.kind not in game.data()["kinds"] or slot.kind == "suspension"):
        return
    if not slot.fitted_root:
        col.operator("apocars.fit_model", text="Fit selected model", icon='MOD_BUILD').index = index
        return
    for i, model in enumerate(models(slot), -1):
        draw_model(col.box(), slot, model, index, i, children)
    if not slot.fixed:
        op = col.operator("apocars.fit_model", text="Add variant from selection", icon='ADD')
        op.index, op.add_variant = index, True
        if slot.variants:
            op = col.operator("apocars.fit_solo", text="Show all variants", icon='HIDE_OFF')
            op.index, op.show_all = index, True


def draw_donors(b, model, index, variant=-1):
    for number, row in enumerate(model.donors):
        r = b.row(align=True)
        r.prop(row, "donor", icon='VIEWZOOM')
        op = r.operator("apocars.fit_donor", text="", icon='X')
        op.index, op.variant, op.remove = index, variant, number
    op = b.operator("apocars.fit_donor", text="Add vanilla part", icon='ADD')
    op.index, op.variant = index, variant


def draw_model(b, slot, model, index, variant, children):
    r = b.row(align=True)
    if model.fitted_root:
        r.operator("apocars.select", text=model.fitted_root.name, icon='OUTLINER_OB_EMPTY').name = model.fitted_root.name
    else:
        r.label(text="Missing model", icon='ERROR')
    if slot.variants:
        op = r.operator("apocars.fit_solo", text="", icon='HIDE_OFF')
        op.index, op.variant = index, variant
    if not slot.variants or variant >= 0:
        op = r.operator("apocars.fit_model", text="Unbind model")
        op.index, op.clear, op.variant = index, True, variant
    if not model.fitted_root:
        return
    if slot.kind in HINGED and variant < 0:
        if not slot.variants or slot.fixed:
            b.prop(slot, "fixed")
        if slot.fixed:
            b.prop(slot, "open_angle")
            b.label(text="Place the point at the hinge axis")
    if slot.kind == "bumper" and variant < 0:
        b.prop(slot, "any_bumper")
        if slot.any_bumper and slot.variants:
            b.label(text="Exact variants take priority", icon='INFO')
    if not slot.fixed and not any_bumper(model):
        b.prop(model, "donor", text="Vanilla part", icon='VIEWZOOM')
        draw_donors(b, model, index, variant)
    if slot.kind == "seat":
        b.prop(model, "sleep_cushion")
        b.label(text="Requires a donor with a sleep trigger", icon='INFO')
    if slot.kind == 'exhaust':
        from .helpers import draw_smoke
        draw_smoke(b, model, index, variant)
    if slot.kind == "headlight":
        b.prop(model, "follow_light")
        if model.follow_light:
            b.label(text="Off uses Base Color")
            b.label(text="On uses Emission Color, strength 1+")
    if slot.preview and not slot.fixed and not any_bumper(model) and not slot.variants:
        if slot.preview != model.donor and not any(slot.preview == d.donor for d in model.donors):
            b.label(text="Testing a different part", icon='INFO')
    op = b.operator("apocars.fit_box", text="Add box", icon='MESH_CUBE')
    op.index, op.variant = index, variant
    for o in nodes(model, children):
        if not o.get("suka_box") or not helper(o):
            continue
        row = b.row(align=True)
        row.operator("apocars.select", text=o.name, icon='MESH_CUBE').name = o.name
        row.operator("apocars.edit_box", text="Edit", icon='EDITMODE_HLT').name = o.name
        op = row.operator("apocars.fit_box", text="", icon='TRASH')
        op.index, op.variant, op.remove = index, variant, o.name
    if slot.fixed:
        b.label(text="Permanent hinges use box bounds", icon='INFO')
    if slot.kind == 'wheel':
        b.prop(model, 'wheel_size')
        b.prop(model, 'wheel_flip')
        if variant < 0:
            b.operator("apocars.link_wheels").index = index
        b.label(text="Rolling contact uses the wheel controller")
        return
    op = b.operator("apocars.convex", icon='MESH_ICOSPHERE')
    op.index, op.variant = index, variant
    op = b.operator("apocars.fit_collision", text="Toggle selected colliders")
    op.index, op.variant = index, variant
    count = sum(o.type == 'MESH' and helper(o) for o in nodes(model, children))
    b.label(text=f"{count} collision helpers" if count else ("Uses automatic collision" if slot.fixed else "Uses vanilla collision"))


classes = (APOCARS_OT_fit_box, APOCARS_OT_link_wheels, APOCARS_OT_fit_model, APOCARS_OT_fit_collision,
           APOCARS_OT_fit_donor, APOCARS_OT_fit_solo)


def register():
    for cls in classes:
        bpy.utils.register_class(cls)


def unregister():
    for cls in reversed(classes):
        bpy.utils.unregister_class(cls)
