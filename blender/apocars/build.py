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
            target.mkdir(parents=True, exist_ok=True)
            for f in sorted(car.rglob("*"), key=lambda p: {".glb": 1, ".lua": 2}.get(p.suffix, 0)):
                if f.is_file():
                    dest = target / f.relative_to(car)
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    temp = dest.with_name(dest.name + ".part")
                    shutil.copy2(f, temp)
                    os.replace(temp, dest)
            s.last_export = str(target / (s.asset_id + ".lua"))
            if different:
                return f"{zpath}. Local DLLs differ. Close the game and keep the newer shared runtime."
    except OSError as exc:
        raise BuildError(str(exc)) from exc
    return f"{target} (and {zpath})"
