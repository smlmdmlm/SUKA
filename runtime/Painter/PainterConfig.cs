using BepInEx;
using BepInEx.Bootstrap;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace CarRecolorizator
{
    // Embedded CarRecolorizator 1.1.2. The shared SUKA host owns the only
    // BepInEx plugin, config and persistent Unity runner.
    internal static class Plugin
    {
        internal static ManualLogSource Log;

        internal static ConfigEntry<bool> UniqueRestore;
        internal static ConfigEntry<KeyCode> Hotkey, GarageKey;
        internal static ConfigEntry<bool> GarageOn, CreativeOn;
        internal static ConfigEntry<bool> CostOn, ShowPartList, SkinsOn, WebOn, ExactAim, OpacityOn, Experimental, ModelsOn, Scanner, ApplyButton, DecorOn, FreezeView;
        internal static ConfigEntry<int> CostAmount;
        internal static ConfigEntry<string> MoneyVar, ModelFlip, ThemeName, FontName;
        internal static ConfigEntry<int> FontSize, WinW, WinH, WindowOpacity;
        internal static ConfigEntry<bool> SeatCollisions, PartCollisions;
        internal static ConfigEntry<int> SeatLayer;

        internal const string StandaloneGuid = "local.apocalypter.carrecolorizator";
        internal static Recolorizator Instance { get; private set; }

        internal static string ContentRoot(string folder)
        {
            string beside = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
            string legacy = Path.Combine(Paths.PluginPath, "CarRecolorizator");
            return !Directory.Exists(Path.Combine(beside, folder)) && Directory.Exists(Path.Combine(legacy, folder))
                ? legacy : beside;
        }

        internal static void Start(GameObject host, ConfigFile Config, ManualLogSource logger)
        {
            Log = logger;
            if (Instance != null) return;
            if (Chainloader.PluginInfos.TryGetValue(StandaloneGuid, out var standalone) && standalone.Instance != null)
            {
                Log.LogWarning("Standalone CarRecolorizator is running. Skipping the bundled painter to avoid two paint writers. Remove the old DLL and restart to use SUKA's painter.");
                return;
            }
            Bind(Config);
            Theme.Load();
            Instance = host.AddComponent<Recolorizator>();
            Apocars.Library.BeingEdited = Instance.IsEditing;
            Apocars.Library.OnReplaced = Instance.Replaced;
            Log.LogInfo($"Integrated CarRecolorizator painter ready. {Hotkey.Value} opens it. Manual GLB editor enabled = {ModelsOn.Value}");
        }

        internal static void Bind(ConfigFile Config)
        {
            GarageOn = Config.Bind("VirtualGarage", "Enabled", true,
                "Show the virtual garage. Existing survival slots are preserved with the save while disabled.");
            CreativeOn = Config.Bind("VirtualGarage", "AllowPresetSpawning", false,
                "Enable a separate bank of reusable, shareable vehicle presets. Allows unlimited copies.");
            GarageKey = Config.Bind("VirtualGarage", "Hotkey", KeyCode.F8, "Open the garage directly, or None for button only.");
            UniqueRestore = Config.Bind("Painter", "RestoreUniqueModel", true,
                "Legacy paint without any saved ID only. Match a single vehicle present at save load. Never applies to fresh spawns.");
            Hotkey = Config.Bind("Painter", "Hotkey", KeyCode.PageUp,
                "The key that opens and closes the recolor window. Aim the crosshair at a part of a car first. Change it if another mod uses the same key.");

            CostOn = Config.Bind("Painter.Cost", "Enabled", false,
                "Painting costs in-game money. You preview colours and skins for free and pay for each part you want to keep; unpaid changes are undone when you close the window. Off: painting is free.");
            CostAmount = Config.Bind("Painter.Cost", "PricePerPart", 100,
                new ConfigDescription("Money taken for each part you keep painted (colour, texture or skin) while Cost > Enabled is on.", new AcceptableValueRange<int>(0, 100000)));
            MoneyVar = Config.Bind("Painter.Cost", "MoneyVariable", "",
                "Advanced. Name of the game's money variable (a PlayMaker global variable). Leave empty to find it automatically; only fill it in if the window says the money variable was not found.");

            ShowPartList = Config.Bind("Painter.Interface", "ShowPartList", false,
                "Also list every material of the car in the window, so you can pick a part by name instead of aiming at it. Off: only the part you aim at is shown.");

            ThemeName = Config.Bind("Painter.Interface", "Theme", Theme.DefaultName,
                new ConfigDescription("Colours of the window: Black (dark mode, the default), White, Mint, Crimson or Sky blue. Also changeable in the window under Appearance.",
                    new AcceptableValueList<string>(Theme.Names)));
            FontName = Config.Bind("Painter.Interface", "Font", "",
                "Name of an installed font for the window (for example Verdana). Empty: the game's own font. Also changeable in the window under Appearance.");
            FontSize = Config.Bind("Painter.Interface", "FontSize", 0,
                new ConfigDescription("Text size of the window. 0: as it is (the default). Also changeable in the window under Appearance.", new AcceptableValueRange<int>(0, 40)));
            WindowOpacity = Config.Bind("Painter.Interface", "WindowOpacity", 75,
                new ConfigDescription("Window background opacity in percent. Text and controls stay readable.", new AcceptableValueRange<int>(0, 100)));
            WinW = Config.Bind("Painter.Interface", "WindowWidth", 550,
                new ConfigDescription("Width of the window in pixels. Drag the bottom right corner of the window to change it.", new AcceptableValueRange<int>(380, 4000)));
            WinH = Config.Bind("Painter.Interface", "WindowHeight", 550,
                new ConfigDescription("Height of the window in pixels. Drag the bottom right corner of the window to change it.", new AcceptableValueRange<int>(300, 4000)));
            FreezeView = Config.Bind("Painter.Interface", "FreezeCamera", true,
                "Keep the camera still while the window is open, so moving the mouse over the window doesn't turn the view. Also a tick box in the window.");

            ApplyButton = Config.Bind("Painter.Interface", "ApplyButton", true,
                "Changes are only a preview until you press Apply changes; Cancel changes (or closing the window) undoes them. Off: changes are kept at once. "
                + "With Cost > Enabled on, paying takes the place of Apply.");

            SkinsOn = Config.Bind("Painter.Features", "Skins", true,
                "Skins section in the window: texture skins from the carskins folder or from a web link. Turn off to save memory; skins already on cars stop showing.");
            WebOn = Config.Bind("Painter.Features", "WebLinks", true,
                "Allow skins from a web link (an image address you copied). Images are downloaded once and kept in the webcache folder next to the dll. Turn off to never use the internet.");
            OpacityOn = Config.Bind("Painter.Features", "TextureOpacity", true,
                "Texture slider: shows less of the car's texture so the colour comes through. It keeps a copy of the texture in memory for each part that uses it (about 20 MB for a large one). Turn off to save memory; the slider is then only 0 (flat colour) or full.");
            ExactAim = Config.Bind("Painter.Features", "ExactAiming", true,
                "Find the part you look at triangle by triangle, which is exact but can stutter for a moment when the window opens on a detailed car. Off: a quicker guess from each part's bounding box.");

            ModelsOn = Config.Bind("Painter", "EnableGlbEditor", false,
                "Enable manual GLB replacements and decoration editing in the paint window. Off hides stored manual models without deleting them. Paint and mod-authored parts work in either mode.");
            PartCollisions = Config.Bind("Painter.Features", "PartCollisions", true,
                "Use only collider_ meshes packed in manual GLB parts. Wheels and shift joints keep their own physics.");
            SeatCollisions = Config.Bind("Painter.Features", "SeatCollisions", true,
                "Add solid boxes to custom seats. Keeps game interaction triggers in place.");
            SeatLayer = Config.Bind("Painter.Features", "SeatCollisionLayer", 0,
                new ConfigDescription("Layer for custom seat boxes. 0 = Default, -1 = same as the seat.", new AcceptableValueRange<int>(-1, 31)));
            DecorOn = Config.Bind("Painter.Features", "CarDecoration", true,
                "Car decoration section in the window: add .glb models (air fresheners, floor mats...) to the car, fixed to it and movable. "
                + "Models come from the carmodels/decorations folder. Requires EnableGlbEditor. Turn off to hide decorations without deleting them.");
            ModelFlip = Config.Bind("Painter.Features", "ModelDefaultTurn", "",
                "Letters X, Y and/or Z (e.g. Y): every newly picked model starts turned half a circle about those axes, so models made the other way round "
                + "fit without turning them in Blender. Each model can still be turned freely in the window.");

            Scanner = Config.Bind("Painter.Experimental", "PartScanner", false,
                "Writes what is known about the part you aim at (mesh, materials, scripts, neighbours) to the BepInEx log each time the window opens. For finding out how a part is built.");
            Experimental = Config.Bind("Painter.Experimental", "ShaderProperties", false,
                "Shows every colour and number setting of the material's shader (gloss, metal, normal strength, emission colour, tiling...) in the window. Many only look right with certain shaders, and some do nothing. Use at your own risk.");
        }
    }
}
