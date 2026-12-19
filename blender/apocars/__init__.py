# Apocars: make Apocalypter vehicles in Blender for the Apocars injector (BepInEx), or build them into
# packages sharing the same plugin. The steps are in the 3D view's sidebar (N), tab SUKA.
from . import build, repack, colliders, decor, export, fitted, helpers, library, meshparts, ops, props, ui   # noqa: F401  (build is used by export)

modules = (props, ops, fitted, helpers, decor, colliders, meshparts, export, library, ui, repack)


def register():
    for m in modules:
        m.register()


def unregister():
    for m in reversed(modules):
        m.unregister()
