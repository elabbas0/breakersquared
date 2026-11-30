"""Run one of the vehicle scripts inside a stand-alone Blender instead of with the `bpy` pip module.

    blender -b --python-exit-code 1 -P common/blender_run.py -- <script.py> [the script's own arguments ...]

The scripts read their arguments from sys.argv as `python script.py args` gives them; Blender puts its own command
line there. This hands the script what follows `--` and runs it as the main program, so no script needs to know.
Packages a script needs beyond Blender's own (pillow for the dial textures) go into Blender's bundled Python:
    <blender>/5.0/python/bin/python -m pip install pillow
"""
import os
import runpy
import sys

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if not argv:
    sys.exit("usage: blender -b -P blender_run.py -- <script.py> [args ...]")
script = os.path.abspath(argv[0])
sys.argv = [script] + argv[1:]
sys.path.insert(0, os.path.dirname(script))
runpy.run_path(script, run_name="__main__")
