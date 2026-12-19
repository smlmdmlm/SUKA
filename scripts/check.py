"""Offline source checks. Pass --dist after building to verify the release archives too."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import zipfile

from package import ROOT, ADDON, DIST


def require(condition, message):
    if not condition:
        raise SystemExit(message)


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
    stock = json.loads((ADDON / "data/game.json").read_bytes())["parts_by_id"]["bumper"]
    rules = (runtime / "AttachmentRules.cs").read_text()
    catalogue = rules.split("StockBumpers =", 1)[1].split("};", 1)[0]
    require(set(stock) == set(re.findall(r'"([^"]+)"', catalogue)), "Stock bumper lists differ")
    for name in ("MoonSharp.Interpreter.dll", "MoonSharp.LICENSE.txt"):
        require((runtime / "lib" / name).stat().st_size > 0, "Missing " + name)
    print(f"SUKA {version}, Blender add-on {extension} verified")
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
