"""Check the attachment points in car space and in the finished glTF hierarchy."""
from mathutils import Matrix, Vector, Quaternion


class PlacementError(ValueError):
    pass


def check_wheels(root, wheels, errors, warnings):
    if not root or len(wheels) < 2:
        return
    inv = root.matrix_world.inverted_safe()
    points = []
    for slot in wheels:
        o = slot.obj
        # The runtime uses the mesh bounds centre for mesh markers.
        center = (sum((Vector(c) for c in o.bound_box), Vector()) / 8
                  if o.type == 'MESH' else Vector())
        p = inv @ o.matrix_world @ center
        for name, other in points:
            if (other - p).length < 0.001:
                errors.extend(["Wheel points overlap. Move the markers:",
                               name, o.name])
                return
        points.append((o.name, p))
    if len(points) >= 4:
        xs = [p.x for _, p in points]
        ys = [p.y for _, p in points]
        if max(ys) - min(ys) < 0.3:
            warnings.append("Check wheel spacing along Y (front is -Y)")
        if min(xs) >= 0 or max(xs) < 0:
            warnings.append("All wheels on one side. Check root X")


def expected_points(s):
    inv = s.root.matrix_world.inverted()
    objects = [x.obj for x in s.slots] + [o for b in s.boxes for o in (b.obj, b.sit, b.third_view, b.exit_box, b.exit)]
    # Blender to glTF Y-up, before Unity's X reflection.
    result = {}
    for o in objects:
        if o and o.type == 'EMPTY':
            x, y, z = (inv @ o.matrix_world).translation
            result[o.name] = Vector((x, z, -y))
    return result


def verify(doc, expected):
    nodes = doc.get('nodes', [])
    found = {}

    def visit(i, parent):
        node = nodes[i]
        if 'matrix' in node:
            a = node['matrix']
            m = Matrix([a[j:j+4] for j in range(0, 16, 4)]).transposed()
        else:
            x, y, z, w = node.get('rotation', (0, 0, 0, 1))
            m = Matrix.LocRotScale(Vector(node.get('translation', (0, 0, 0))),
                                   Quaternion((w, x, y, z)), Vector(node.get('scale', (1, 1, 1))))
        world = parent @ m
        name = node.get('name')
        if name in expected:
            if name in found:
                raise PlacementError(f"Duplicate marker in GLB: {name}")
            found[name] = world.translation
        for child in node.get('children', []):
            visit(child, world)

    for i in doc['scenes'][doc.get('scene', 0)].get('nodes', []):
        visit(i, Matrix.Identity(4))
    for name, pos in expected.items():
        if name not in found:
            raise PlacementError(f"{name} missing from GLB. Check the car hierarchy and collection visibility")
        if (found[name] - pos).length > 0.001:
            raise PlacementError(f"{name} moved during GLB export. Check root transforms, animation and scene units")
