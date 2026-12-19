"""Repackage exported vehicle folders. Never execute old Lua or load old DLLs."""
from pathlib import Path
import json
import re
import struct
from urllib.parse import unquote
import zipfile

import bpy
from bpy.props import CollectionProperty, IntProperty, StringProperty, BoolProperty
from . import build


def assets(folders):
    ids = set()
    cars = {}
    for folder in folders:
        root = Path(folder)
        if not root.is_dir():
            raise ValueError(f"Folder not found: {root}")
        before = len(cars)
        # Accept the plugin folder, its apocars subfolder or a vehicle folder.
        data = root / 'apocars' if (root / 'apocars').is_dir() else root
        if data.is_symlink():
            raise ValueError(f"Select the actual data folder: {data}")
        vehicles, sidecars = [], {}
        for lua in sorted(data.rglob('*.lua')):
            if lua.parent.name == 'lib' or lua.is_symlink():
                continue
            text = lua.read_text(encoding="utf-8-sig")
            kind = re.search(r"""\bkind\s*=\s*["'](vehicle|part)["']""", text)
            if not kind:
                continue
            if kind[1] == "vehicle":
                vehicles.append((lua, text))
            else:
                owner = re.search(r"""\bfor_car\s*=\s*["']([^"']+)["']""", text)
                if owner:
                    sidecars.setdefault((lua.parent, owner[1].casefold()), []).append((lua, text))
        for lua, text in vehicles:
            car = lua.stem
            files = {}

            def include(name):
                parts = name.split('/')
                if any(p in ('', '.', '..') or ':' in p or '\\' in p for p in parts):
                    raise ValueError(f"Unsafe asset path: {name}")
                path = lua.parent / name
                if path.resolve() != lua.parent.resolve() / name or not path.is_file():
                    raise ValueError(f"Missing or linked asset: {path}")
                files[name] = path
                return path

            assets = [(lua, text)] + sidecars.get((lua.parent, car.casefold()), [])
            for definition, spec in assets:
                stem = definition.stem
                if not re.fullmatch('[a-zA-Z0-9_-]+', stem) or stem.lower() == 'lib':
                    raise ValueError(f"Invalid asset filename: {definition.name}")
                if stem.casefold() in ids:
                    raise ValueError(f"Duplicate asset ID: {stem}")
                ids.add(stem.casefold())
                include(definition.name)
                model = re.search(r"""\bmodel\s*=\s*["']([^"']+)["']""", spec)
                name = model[1] if model else stem + '.glb'
                if not name.lower().endswith('.glb'):
                    raise ValueError(f"Expected a GLB for {stem}")
                glb = include(name)
                with glb.open('rb') as f:
                    magic, version, length, size, kind = struct.unpack('<4sIII4s', f.read(20))
                    if (magic, version, kind) != (b'glTF', 2, b'JSON') or size > length-20 or length != glb.stat().st_size:
                        raise ValueError(f"Invalid GLB: {glb.name}")
                    doc = json.loads(f.read(size))
                for image in doc.get('images', []):
                    uri = image.get('uri', '')
                    if uri and not uri.startswith('data:'):
                        if not uri.lower().endswith(('.png','.jpg','.jpeg','.webp','.bmp','.tga','.dds','.ktx2')):
                            raise ValueError(f"Unsupported texture: {uri}")
                        include(name[:-len(glb.name)] + unquote(uri))
            if (lua.parent / 'Vehicle.txt').exists():
                include('Vehicle.txt')
            cars[car.lower()] = (car, files)
        if len(cars) == before:
            raise ValueError(f"No exported vehicle Lua found under {data}")
    if not cars:
        raise ValueError("Add at least one mod folder")
    return list(cars.values())


def package(folders, output, separate):
    cars = assets(folders)
    output = Path(output)
    if not output.is_dir():
        raise ValueError("Choose an existing output folder")
    plans = [(output / (car + '-SUKA.zip'), [(car, files)]) for car, files in cars] if separate else [
        (output / 'SUKA-Cars.zip', cars)]
    for path, _ in plans:
        if path.exists():
            raise ValueError(f"{path.name} already exists. Choose another output folder")
    created = []
    try:
        for path, group in plans:
            with zipfile.ZipFile(path, 'x', zipfile.ZIP_DEFLATED) as z:
                created.append(path)
                for name in build.SHARED:
                    z.write(build.RUNTIME / name, 'Apocars/' + name)
                for car, files in group:
                    for rel, src in files.items():
                        z.write(src, f'Apocars/apocars/{car}/{rel}')
    except Exception:
        for path in created:
            path.unlink(missing_ok=True)
        raise
    return len(cars), len(created)


class APOCARS_PG_folder(bpy.types.PropertyGroup):
    path: StringProperty(subtype='DIR_PATH', name='Mod folder')


class APOCARS_OT_folder(bpy.types.Operator):
    bl_idname = 'apocars.folder'
    bl_label = 'Add mod folder'
    index: IntProperty(default=-1)

    def execute(self, context):
        rows = context.window_manager.apo_folders
        if self.index < 0:
            rows.add()
        else:
            rows.remove(self.index)
        return {'FINISHED'}


class APOCARS_OT_repack(bpy.types.Operator):
    bl_idname = 'apocars.repack'
    bl_label = 'Package old cars'
    bl_description = 'Read old mod folders and create new shared-runtime ZIPs without modifying the originals'

    def execute(self, context):
        wm = context.window_manager
        try:
            if not wm.apo_output or any(not row.path for row in wm.apo_folders):
                raise ValueError("Choose each mod folder and the output folder")
            n, count = package([bpy.path.abspath(row.path) for row in wm.apo_folders],
                               bpy.path.abspath(wm.apo_output), wm.apo_separate)
        except (OSError, ValueError, struct.error, TypeError, AttributeError) as exc:
            self.report({'ERROR'}, str(exc))
            return {'CANCELLED'}
        self.report({'INFO'}, f"Packaged {n} car(s) in {count} ZIP(s)")
        return {'FINISHED'}


class APOCARS_PT_repack(bpy.types.Panel):
    bl_label = 'Repackage old mods'
    bl_parent_id = 'APOCARS_PT_main'
    bl_space_type = 'VIEW_3D'
    bl_region_type = 'UI'
    bl_category = 'SUKA'
    bl_options = {'DEFAULT_CLOSED'}
    bl_order = 7

    def draw(self, context):
        wm = context.window_manager
        col = self.layout
        for i, folder in enumerate(wm.apo_folders):
            row = col.row(align=True)
            row.prop(folder, 'path', text='')
            row.operator('apocars.folder', text='', icon='X').index = i
        col.operator('apocars.folder', icon='ADD')
        col.prop(wm, 'apo_output')
        col.prop(wm, 'apo_separate')
        col.operator('apocars.repack', icon='PACKAGE')


classes = (APOCARS_PG_folder, APOCARS_OT_folder, APOCARS_OT_repack, APOCARS_PT_repack)


def register():
    for c in classes:
        bpy.utils.register_class(c)
    wm = bpy.types.WindowManager
    wm.apo_folders = CollectionProperty(type=APOCARS_PG_folder)
    wm.apo_output = StringProperty(subtype='DIR_PATH', name='Output')
    wm.apo_separate = BoolProperty(default=True, name='One ZIP per car')


def unregister():
    wm = bpy.types.WindowManager
    del wm.apo_folders, wm.apo_output, wm.apo_separate
    for c in reversed(classes):
        bpy.utils.unregister_class(c)
