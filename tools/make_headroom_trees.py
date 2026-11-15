"""
Headroom probe input (docs/NOW.md, "Fidelity lane", step 4): copies of Plant_TreePoplar_a..d with every
face subdivided, so the same trees in the same places cost (cuts + 1)^2 times the triangles. Written to
an output folder, never over the shipped models; the measurement copies them in temporarily.

    H:/tools/Blender/blender.exe --background --factory-startup --python tools/make_headroom_trees.py -- <outDir> <cuts>

Run from the repository root. Round-trips through Blender's FBX importer and exporter with the
defaults on both sides, so placement matches the shipped files (checked on a capture, not assumed).
"""

import sys
from pathlib import Path

import bpy

SRC = Path.cwd() / "Assets" / "Resources" / "Models"
HULL_PREFIXES = ("UCX_", "UBX_", "USP_", "UCP_")


def main() -> None:
    out, cuts = (
        Path(sys.argv[sys.argv.index("--") + 1]),
        int(sys.argv[sys.argv.index("--") + 2]),
    )
    out.mkdir(parents=True, exist_ok=True)
    for variant in "abcd":
        name = f"Plant_TreePoplar_{variant}"
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(SRC / f"{name}.fbx"))
        for obj in bpy.context.scene.objects:
            if obj.type != "MESH" or obj.name.startswith(HULL_PREFIXES):
                continue
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.mode_set(mode="EDIT")
            bpy.ops.mesh.select_all(action="SELECT")
            bpy.ops.mesh.subdivide(number_cuts=cuts)
            bpy.ops.object.mode_set(mode="OBJECT")
        bpy.ops.export_scene.fbx(filepath=str(out / f"{name}.fbx"))


main()
