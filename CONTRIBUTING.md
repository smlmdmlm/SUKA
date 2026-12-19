# Building and testing SUKA

Use a local copy of Apocalypter with BepInEx 5, Python 3.9+ and the .NET 8 SDK. The compiler reads the game's own Mono references. Keep game assemblies, dumps, logs, saves and Blender working files outside Git.

## Build

On Linux, close the game and run the installer. Supply a second path to stage files outside the game.

```bash
bash build.sh "/path/to/Apocalypter"
bash build.sh "/path/to/Apocalypter" "/tmp/apocars-stage"
```

For a package-only build on Linux or Windows, run the Python entry point. Replace the sample path with your installation.

```sh
python scripts/make_release.py "/path/to/Apocalypter"
python scripts/check.py --dist
```

Both entry points compile with the SDK's Roslyn compiler and stage the runtime in the local Blender extension. The two release ZIPs and SHA256SUMS.txt go into dist/. Only upload the files listed in the current manifest plus the manifest itself.

## Test

The public workflow needs no proprietary game files. It checks project metadata, Python syntax and the isolated C# brake, wheel, attachment matching, file watching, permanent hinge and save tests.

```sh
python scripts/check.py
dotnet run --project tests/Tuning.csproj -c Release
dotnet run --project tests/FixedDoor.csproj -c Release
dotnet run --project tests/FittedBindingTests.csproj -c Release
```

After building, check the embedded painter's config defaults and paint file round trip against the local game libraries. The test uses a disposable data folder.

```sh
dotnet run --project tests/Painter/Painter.csproj -- blender/apocars/runtime/Apocars.dll "/path/to/Apocalypter"
```

Run the full Blender suite with Blender on PATH.

```bash
for test in tests/*_blender.py; do
    blender -b --factory-startup --python-exit-code 1 -P "$test" || exit 1
done
blender -b --factory-startup --command extension validate "$PWD/dist/Blender-addon-SUKA-0.11.11.zip"
```

See [the save test](SAVE_TEST.md) for private-save regression checks. Run those locally. Before tagging a release, load a disposable save with a stock car and a fitted vehicle, confirm attachment persistence, remove a test car, reload and verify all surviving vehicles. Check [fitted parts](FITTED_MODELS.md) on both donor types. Keep prefab IDs, plugin GUID and the shared folder layout stable across updates.

## Release

Update the runtime version in Plugin.cs and Apocars.csproj, the extension manifest and documentation. Build from a clean checkout and verify the archive contents. Tag the tested commit, copy the relevant changelog section into the GitHub release and attach the ZIPs and checksums from dist/. GitHub's automatic source archive is for developers. Players install the compiled plugin and install cars separately.
