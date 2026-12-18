"""Offline source checks. Pass --dist after building to verify the release archives too."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct
import zipfile

from package import ROOT, ADDON, DIST


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def verify_car(car):
    lua = (car / (car.name + ".lua")).read_text(encoding="utf-8")
    require(f'id = "{car.name}"' in lua and f'model = "{car.name}.glb"' in lua, f"Bad asset ID in {car}")
    glb = (car / (car.name + ".glb")).read_bytes()
    magic, version, length, size, kind = struct.unpack_from("<4sIII4s", glb)
    require((magic, version, length, kind) == (b"glTF", 2, len(glb), b"JSON"), f"Invalid GLB in {car}")
    doc = json.loads(glb[20:20+size])
    nodes = {n.get("name") for n in doc["nodes"]}
    refs = set(re.findall(r'(?:node|exit|view|column) = "([^"]+)"', lua))
    require(refs <= nodes, f"Missing nodes in {car}: {refs-nodes}")
    paths = {i["uri"] for i in doc.get("images", []) if "uri" in i and not i["uri"].startswith("data:")}
    for path in paths:
        require(path.startswith("textures/") and ".." not in path and (car / path).is_file(),
                f"Invalid texture {path} in {car}")
    paths.update((car.name+".lua", car.name+".glb", "Vehicle.txt"))
    require((car / "Vehicle.txt").is_file(), f"Missing credits for {car.name}")
    return paths


def verify_zip(path, expected):
    with zipfile.ZipFile(path) as z:
        names = z.namelist()
        require(z.testzip() is None and len(set(names)) == len(names), f"Invalid ZIP {path}")
        require(set(names) == set(expected), f"Unexpected or missing entries in {path}: {set(names)^set(expected)}")
        for key, source in expected.items():
            require(z.read(key) == source.read_bytes(), f"Outdated {key} in {path}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dist", action="store_true")
    args = parser.parse_args()
    runtime = ROOT / "runtime"
    version = re.search(r'const string Version = "([^"]+)"', (runtime / "Plugin.cs").read_text())[1]
    extension = re.search(r'^version = "([^"]+)"', (ADDON / "blender_manifest.toml").read_text(), re.M)[1]
    require(f"<Version>{version}</Version>" in (runtime / "Apocars.csproj").read_text(), "Mismatched runtime versions")
    for path in (ADDON / "data").glob("*.json"):
        json.loads(path.read_bytes())
    for name in ("MoonSharp.Interpreter.dll", "MoonSharp.LICENSE.txt"):
        require((runtime / "lib" / name).stat().st_size > 0, "Missing " + name)
    cars = {car: verify_car(car) for car in (ROOT / "vehicles").glob("*") if car.is_dir()}
    print(f"SUKA {version}, Blender add-on {extension}, {len(cars)} examples verified")
    if not args.dist:
        return
    shared = {p.name: p for p in (ADDON / "runtime/Apocars.dll", runtime / "lib/MoonSharp.Interpreter.dll",
              runtime / "lib/MoonSharp.LICENSE.txt", runtime / "README.txt", ROOT / "LICENSE", ROOT / "icon.png")}
    base = {"Apocars/" + k: v for k,v in shared.items()}
    files = {f"SUKA-{version}.zip": base}
    addon = {"apocars/runtime/" + k: v for k,v in shared.items()}
    for pattern in ("*.py", "tools/*.py", "data/*.json", "blender_manifest.toml"):
        for p in ADDON.glob(pattern):
            addon["apocars/"+p.relative_to(ADDON).as_posix()] = p
    files[f"Blender-addon-SUKA-{extension}.zip"] = addon
    for car, paths in cars.items():
        assets = {f"Apocars/apocars/{car.name}/{p}": car / p for p in paths}
        files[f"{car.name}-SUKA-{version}.zip"] = {**base, **assets}
    sums = {}
    for name, entries in files.items():
        path = DIST / name
        verify_zip(path, entries)
        sums[name] = hashlib.sha256(path.read_bytes()).hexdigest()
    lines = (DIST / "SHA256SUMS.txt").read_text().splitlines()
    require(sums == {s[66:]: s[:64] for s in lines} and len(sums)==len(lines), "Invalid SHA256SUMS.txt")
    print("Release contents, bundled dependencies and checksums passed")


if __name__ == "__main__":
    main()
