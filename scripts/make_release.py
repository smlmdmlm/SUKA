"""Build the runtime with the installed SDK compiler and the game's own Mono references."""
import argparse
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from package import ROOT, package


def compiler():
    if not shutil.which("dotnet"):
        raise SystemExit("Install the .NET SDK and put dotnet on PATH")
    for line in reversed(subprocess.check_output(["dotnet", "--list-sdks"], text=True).splitlines()):
        match = re.fullmatch(r"(\S+) \[(.+)\]", line.strip())
        if match:
            path = Path(match[2]) / match[1] / "Roslyn/bincore/csc.dll"
            if path.is_file():
                return path
    raise SystemExit("No Roslyn compiler found. Install the .NET SDK")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, help="Apocalypter install with BepInEx 5")
    parser.add_argument("--install", type=Path, help="Also copy runtime files to this plugin folder")
    args = parser.parse_args()
    managed = args.game.resolve() / "Apocalypter_Data/Managed"
    core = args.game.resolve() / "BepInEx/core"
    src = ROOT / "runtime"
    refs = [core / "BepInEx.dll", core / "0Harmony.dll", src / "lib/MoonSharp.Interpreter.dll"]
    refs.extend(managed / (name + ".dll") for name in (
        "mscorlib", "System", "System.Core", "PlayMaker", "Assembly-CSharp", "Assembly-CSharp-firstpass",
        "UnityEngine.CoreModule", "NWH.VehiclePhysics2"))
    for ref in refs:
        if not ref.is_file() or not ref.stat().st_size:
            raise SystemExit(f"Missing dependency: {ref}")
    for pattern in ("netstandard.dll", "NWH*.dll", "UnityEngine*.dll", "Unity.TextMeshPro.dll"):
        refs.extend(sorted(managed.glob(pattern)))
    with tempfile.TemporaryDirectory(dir=ROOT, prefix=".apocars-build.") as tmp:
        dll = Path(tmp) / "Apocars.dll"
        command = ["dotnet", str(compiler()), "/nologo", "/noconfig", "/nostdlib+", "/target:library",
                   "/optimize+", "/deterministic+", "/langversion:latest", f"/out:{dll}"]
        command.extend(f"/reference:{file}" for file in dict.fromkeys(refs))
        # Keep the existing assembly identity for saves. Also show the actual
        # plugin version in the DLL's Details tab when comparing mod packages.
        metadata = Path(tmp) / "FileVersion.cs"
        metadata.write_text(
            "[assembly: System.Reflection.AssemblyFileVersion(Apocars.Plugin.Version)]\n"
            "[assembly: System.Reflection.AssemblyInformationalVersion(Apocars.Plugin.Version)]\n",
            encoding="utf-8")
        command.append(str(metadata))
        command.extend(str(file) for file in sorted(src.glob("*.cs")))
        command.extend(str(file) for file in sorted((src / "Painter").glob("*.cs")))
        subprocess.run(command, check=True)
        files = package(dll)
        if args.install:
            args.install.mkdir(exist_ok=True, parents=True)
            for file in files:
                shutil.copy2(file, args.install / file.name)
            print("Installed", args.install / dll.name)


if __name__ == "__main__":
    main()
