"""Package an already compiled shared runtime. Used by both build entry points."""
from pathlib import Path
import hashlib
import re
import shutil
import sys
import zipfile

ROOT = Path(__file__).resolve().parents[1]
ADDON = ROOT / "blender/apocars"
DIST = ROOT / "dist"


def package(dll):
    plugin = ROOT / "runtime"
    version = re.search(r'const string Version = "([^"]+)"', (plugin / "Plugin.cs").read_text()).group(1)
    extension = re.search(r'^version = "([^"]+)"', (ADDON / "blender_manifest.toml").read_text(), re.M).group(1)
    files = [Path(dll), plugin / "lib/MoonSharp.Interpreter.dll", plugin / "lib/MoonSharp.LICENSE.txt",
             plugin / "README.txt", ROOT / "icon.png", ROOT / "LICENSE"]
    if files[0].name != "Apocars.dll" or files[0].read_bytes()[:2] != b"MZ":
        raise SystemExit("Expected the compiled shared Apocars.dll")
    runtime = ADDON / "runtime"
    runtime.mkdir(exist_ok=True)
    DIST.mkdir(exist_ok=True)
    archives = []
    for f in files:
        shutil.copy2(f, runtime / f.name)
    with zipfile.ZipFile(DIST / f"SUKA-{version}.zip", "w", zipfile.ZIP_DEFLATED) as z:
        for f in files:
            z.write(f, "Apocars/" + f.name)
        archives.append(Path(z.filename))
    with zipfile.ZipFile(DIST / f"Blender-addon-SUKA-{extension}.zip", "w", zipfile.ZIP_DEFLATED) as z:
        for f in sorted(ADDON.rglob("*")):
            rel = f.relative_to(ADDON)
            if f.is_symlink() or not f.is_file() or {"__pycache__", "site", "runtime"}.intersection(rel.parts):
                continue
            if f.suffix == ".py" or rel.as_posix() in ("blender_manifest.toml", "data/game.json", "data/spawn_like.json"):
                z.write(f, "apocars/" + rel.as_posix())
        for f in files:
            z.write(f, "apocars/runtime/" + f.name)
        archives.append(Path(z.filename))
    # Optional example assets have their own ZIPs, never bundled into the plugin.
    for car in sorted((ROOT / "vehicles").glob("*")):
        if car.is_symlink() or not car.is_dir() or not (car / (car.name + ".lua")).is_file():
            continue
        with zipfile.ZipFile(DIST / f"{car.name}-SUKA-{version}.zip", "w", zipfile.ZIP_DEFLATED) as z:
            for f in files:
                z.write(f, "Apocars/" + f.name)
            for f in sorted(car.rglob("*")):
                rel = f.relative_to(car)
                if f.is_symlink() or not f.is_file():
                    continue
                if rel.as_posix() in (car.name + ".glb", car.name + ".lua", "Vehicle.txt") or (
                    rel.parts[0] == "textures" and f.suffix.lower() in (".png", ".jpg", ".jpeg", ".webp", ".ktx2")):
                    z.write(f, "Apocars/apocars/" + car.name + "/" + f.relative_to(car).as_posix())
            archives.append(Path(z.filename))

    with (DIST / "SHA256SUMS.txt").open("w", encoding="ascii") as sums:
        for path in archives:
            print(path)
            sums.write(f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.name}\n")
    return files


if __name__ == "__main__":
    package(sys.argv[1])
