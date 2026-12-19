# The vanilla library: the game's car parts as .glb files the "test" button shows (BepInEx/Apocars-library), made from
# the game's own files by tools/library.py (UnityPy, installed into the add-on's own folder the first time) and the
# Apocars vanilla dump (SUKA Tools.DumpVanilla, in a loaded game).
import os
import subprocess
import sys
import tempfile

import bpy

from . import game
from .ops import S, game_dir

HERE = os.path.dirname(os.path.abspath(__file__))


class BackgroundTask:
    """Blender polls the task from a timer. A pipe can fill up and stop the
    child before the timer sees it exit, so spool logs and read just the tail.
    """
    def __init__(self, cmd, env):
        self.log = tempfile.TemporaryFile()
        try:
            self.process = subprocess.Popen(cmd, env=env, stdout=self.log, stderr=subprocess.STDOUT)
        except Exception:
            self.log.close()
            raise

    def poll(self):
        return self.process.poll()

    @property
    def returncode(self):
        return self.process.returncode

    def output(self):
        with self.log as log:
            log.seek(max(0, log.seek(0, os.SEEK_END) - 8192))
            return log.read().decode("utf-8", errors="replace")


def site_dir():
    try:
        d = bpy.utils.extension_path_user(__package__, path="site", create=True)
    except (ValueError, AttributeError, TypeError):
        d = os.path.join(bpy.utils.user_resource("DATAFILES"), "apocars", "site")
        os.makedirs(d, exist_ok=True)
    return d


# ------------------------------------------------------------------ the game's meshes a library hasn't got yet

FETCH = {"proc": None}


def fetch_mounts(context):
    """In the background, the meshes of attachment points a library built by an older add-on hasn't got (the ceiling
    light's, the tow hitch's...): only those, from the game's files (a minute or so). They go on the points when done.
    False when there's no library to add to (build the vanilla library instead)."""
    if FETCH["proc"] is not None:
        return True
    g = game_dir(context)
    data = os.path.join(g, "Apocalypter_Data", "data.unity3d")
    lib = game.library_dir(g)
    site = site_dir()
    if not (os.path.isfile(data) and os.path.isfile(os.path.join(lib, "mounts.json")) and os.path.isdir(os.path.join(site, "UnityPy"))):
        return False
    env = dict(os.environ, PYTHONPATH=site + os.pathsep + os.environ.get("PYTHONPATH", ""))
    FETCH["proc"] = BackgroundTask([sys.executable, os.path.join(HERE, "tools", "library.py"), data, lib, "--mounts-only"],
                                     env=env)
    context.window_manager.apocars_status = "Getting the game's meshes for the new attachment points..."
    bpy.app.timers.register(_fetch_poll, first_interval=1.0)
    return True


def _fetch_poll():
    proc = FETCH["proc"]
    if proc is None:
        return None
    if proc.poll() is None:
        return 1.0
    out = proc.output()
    FETCH["proc"] = None
    wm = bpy.context.window_manager
    last = (out.strip().splitlines() or ["?"])[-1][:200]
    if proc.returncode != 0:
        wm.apocars_status = "Couldn't get the game's meshes: " + last
        return None
    game.forget()
    n = 0
    try:
        from .ops import refresh_mounts
        win = wm.windows[0] if wm.windows else None
        if win is not None:
            with bpy.context.temp_override(window=win):
                n = refresh_mounts(bpy.context)
        else:
            n = refresh_mounts(bpy.context)
    except Exception as e:
        wm.apocars_status = f"Got the game's meshes ({last}), but couldn't put them on the points: {e}"
        return None
    wm.apocars_status = f"Game meshes: {last}; on {n} point(s)"
    for w in wm.windows:
        for a in w.screen.areas:
            a.tag_redraw()
    return None


class APOCARS_OT_build_library(bpy.types.Operator):
    bl_idname = "apocars.build_library"
    bl_label = "Build vanilla library"
    bl_description = ("Read the game's car parts out of its files for the Test buttons (a minute or two). Needs the vanilla dump: "
                      "in a loaded game, switch on SUKA Tools > DumpVanilla first")
    _proc = None
    _timer = None
    _step = ""

    def execute(self, context):
        g = game_dir(context)
        data = os.path.join(g, "Apocalypter_Data", "data.unity3d")
        dump = game.dump_dir(g)
        if not os.path.isfile(data):
            self.report({"ERROR"}, "No Apocalypter_Data/data.unity3d in the game folder")
            return {"CANCELLED"}
        if not os.path.isdir(os.path.join(dump, "parts")):
            self.report({"ERROR"}, "No vanilla dump yet: in a loaded game, switch on SUKA Tools > DumpVanilla, then build again")
            return {"CANCELLED"}
        site = site_dir()
        env = dict(os.environ, PYTHONPATH=site + os.pathsep + os.environ.get("PYTHONPATH", ""))
        need = not os.path.isdir(os.path.join(site, "UnityPy"))
        cmds = []
        if need:
            cmds.append([sys.executable, "-m", "pip", "install", "--upgrade", "--target", site, "UnityPy"])
        cmds.append([sys.executable, os.path.join(HERE, "tools", "library.py"), data, dump, game.library_dir(g)])
        self._cmds, self._env = cmds, env
        self._start_next()
        context.window_manager.modal_handler_add(self)
        self._timer = context.window_manager.event_timer_add(0.5, window=context.window)
        context.window_manager.apocars_status = "Building the vanilla library..."
        return {"RUNNING_MODAL"}

    def _start_next(self):
        cmd = self._cmds.pop(0)
        self._step = "installing UnityPy" if "pip" in cmd else "reading the game's files"
        self._proc = BackgroundTask(cmd, self._env)

    def modal(self, context, event):
        if event.type != "TIMER":
            return {"PASS_THROUGH"}
        wm = context.window_manager
        if self._proc.poll() is None:
            wm.apocars_status = f"Vanilla library: {self._step}..."
            return {"PASS_THROUGH"}
        out = self._proc.output()
        if self._proc.returncode != 0:
            wm.event_timer_remove(self._timer)
            wm.apocars_status = f"Vanilla library failed ({self._step}): " + (out.strip().splitlines() or ["?"])[-1][:200]
            self.report({"ERROR"}, wm.apocars_status)
            return {"CANCELLED"}
        if self._cmds:
            self._start_next()
            return {"PASS_THROUGH"}
        wm.event_timer_remove(self._timer)
        game.forget()
        last = (out.strip().splitlines() or ["done"])[-1]
        wm.apocars_status = "Vanilla library: " + last[:200]
        self.report({"INFO"}, wm.apocars_status)
        return {"FINISHED"}


def register():
    bpy.utils.register_class(APOCARS_OT_build_library)
    bpy.types.WindowManager.apocars_status = bpy.props.StringProperty()


def unregister():
    del bpy.types.WindowManager.apocars_status
    bpy.utils.unregister_class(APOCARS_OT_build_library)
