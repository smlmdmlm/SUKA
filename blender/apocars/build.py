"""One shared plugin path and one isolated directory per vehicle."""
import os
from pathlib import Path
import re
import shutil
import tempfile
import zipfile

import bpy
from . import export, game
from .ops import S

RUNTIME = Path(__file__).resolve().parent / "runtime"
SHARED = ("Apocars.dll", "MoonSharp.Interpreter.dll", "MoonSharp.LICENSE.txt", "icon.png", "README.txt", "LICENSE")


class BuildError(Exception):
    pass


def safe_name(name):
    n = re.sub(r"[^A-Za-z0-9_]", "", (name or "").replace(" ", "_"))
    return n or "MySUKA"


def asset_dir(game_folder, asset_id):
    return os.path.join(game.bepinex(game_folder), "plugins", "Apocars", "apocars", asset_id)


def publish(context, stage, target):
    """Prepare complete files before notifying SUKA. Publish the primary Lua last."""
    from . import meshparts
    s = S(context)
    target.mkdir(parents=True, exist_ok=True)
    pending = []
    try:
        for src in sorted(stage.rglob("*")):
            if not src.is_file():
                continue
            dest = target / src.relative_to(stage)
            if dest.resolve() != target.resolve() / src.relative_to(stage):
                raise BuildError(f"Linked export destination: {dest}")
            dest.parent.mkdir(parents=True, exist_ok=True)
            with tempfile.NamedTemporaryFile(dir=dest.parent, delete=False, suffix=".part") as tmp:
                pending.append((Path(tmp.name), dest))
                with src.open("rb") as stream:
                    shutil.copyfileobj(stream, tmp)

        def order(pair):
            dest = pair[1]
            return (dest.stem == s.asset_id, {".glb": 1, ".lua": 2}.get(dest.suffix, 0))

        for temp, dest in sorted(pending, key=order):
            os.replace(temp, dest)
    finally:
        for temp, dest in pending:
            temp.unlink(missing_ok=True)
    if s.mode == "VEHICLE":
        meshparts.drop_stale(str(target), s.asset_id, {p.stem for p in stage.glob("*.lua")})


def hot_export(context, folder):
    # A slow mesh or texture export must not expose a half-written batch to
    # the runtime. In particular leave the last good export on Blender errors.
    target = Path(folder)
    with tempfile.TemporaryDirectory(prefix="suka_hot_export_") as tmp:
        glb, lua = export.write(context, tmp)
        publish(context, Path(tmp), target)
        return str(target / Path(glb).name), str(target / Path(lua).name)


def build(context, game_folder):
    s = S(context)
    if not re.fullmatch(r"[a-zA-Z0-9_]+", s.asset_id) or s.asset_id.lower() == "lib":
        raise BuildError("Invalid vehicle ID")
    for name in SHARED:
        if not (RUNTIME / name).is_file():
            raise BuildError(f"Missing runtime/{name}. Install the complete Blender ZIP built by build.sh")
    plugins = Path(game.bepinex(game_folder)) / "plugins"
    folder = plugins / "Apocars"
    where = Path(bpy.data.filepath).parent if bpy.data.filepath else plugins
    zpath = where / (safe_name(s.mod_name) + ".zip")
    folder.mkdir(parents=True, exist_ok=True)
    # Package only this export. The player may have other vehicles or personal files installed.
    try:
        with tempfile.TemporaryDirectory(prefix="apocars_package_") as tmp:
            stage = Path(tmp) / "Apocars"
            car = stage / "apocars" / s.asset_id
            export.write(context, str(car))
            credits = bpy.data.texts.get("Apocars-Credits.txt")
            if credits:
                (car / "Vehicle.txt").write_text(credits.as_string(), encoding="utf-8")
            for name in SHARED:
                shutil.copy2(RUNTIME / name, stage / name)
            with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED) as z:
                for f in sorted(stage.rglob("*")):
                    if f.is_file():
                        z.write(f, f.relative_to(tmp).as_posix())
            # Install locally as well. Never truncate a loaded or different runtime.
            different = False
            for name in SHARED:
                dest = folder / name
                if not dest.exists():
                    shutil.copy2(stage / name, dest)
                elif name.endswith(".dll") and dest.read_bytes() != (stage / name).read_bytes():
                    different = True
            target = Path(asset_dir(game_folder, s.asset_id))
            publish(context, car, target)
            s.last_export = str(target / (s.asset_id + ".lua"))
            if different:
                return f"{zpath}. Local DLLs differ. Close the game and keep the newer shared runtime."
    except OSError as exc:
        raise BuildError(str(exc)) from exc
    return f"{target} (and {zpath})"
