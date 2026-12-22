#!/usr/bin/env python3
"""
Checks that every model under Assets/Resources/Models/ corresponds to a defName the core
actually ships, and reports which core ThingDefs still have no model.

Why this exists: VisualRegistry resolves a model by defName string, with no era-keyed or
category-keyed indirection (docs/host/rendering-method.md). So a model file is drawn if and only
if some ThingDef in SimWorld.Core carries exactly that defName. A model whose name matches no
def loads fine, passes a registry test, and is never drawn by anything — which is indistinguishable
from working until someone goes looking.

That is the gap this closes. `VisualRegistryTests` can only ask "does this file load"; it cannot
ask "will the simulation ever request this name", because the answer lives in the other
repository. This tool reads it from there.

The core is found via Packages/manifest.json's relative path for com.simworld.core, so it works
wherever the pair of repositories is checked out, and fails loudly rather than silently passing if
the core cannot be found.

Usage:
    python3 tools/check_defnames.py              # check models against the core
    python3 tools/check_defnames.py --unmodelled # also list core defs with no model yet
    python3 tools/check_defnames.py --core PATH  # point at the core explicitly

Exit status is 1 if any model resolves to nothing.
"""

import glob
import json
import os
import re
import sys

VARIANT_SUFFIX = re.compile(r"_[a-z]$")
MASS_SUFFIX = "Mass"


def find_core(explicit: "str | None") -> str:
    """Locate SimWorld.Core, preferring the path the Unity package manifest actually uses."""
    if explicit:
        return explicit

    manifest = os.path.join("Packages", "manifest.json")
    if os.path.isfile(manifest):
        with open(manifest, encoding="utf-8") as f:
            deps = json.load(f).get("dependencies", {})
        entry = deps.get("com.simworld.core", "")
        if entry.startswith("file:"):
            # The manifest path is relative to Packages/, not to the repository root.
            resolved = os.path.normpath(os.path.join("Packages", entry[len("file:") :]))
            if os.path.isdir(resolved):
                return resolved

    fallback = os.path.normpath(os.path.join("..", "simWorld", "src", "SimWorld.Core"))
    if os.path.isdir(fallback):
        return fallback

    raise SystemExit(
        "Could not find SimWorld.Core. Checked Packages/manifest.json's com.simworld.core "
        "path and ../simWorld/src/SimWorld.Core. Pass --core PATH."
    )


def core_thing_defnames(core: str) -> "set[str]":
    """Every ThingDef defName the core ships. These are the names a Thing can present to the registry."""
    pattern = os.path.join(core, "Data", "Core", "Defs", "ThingDefs_*", "**", "*.xml")
    files = glob.glob(pattern, recursive=True)
    if not files:
        raise SystemExit(f"No ThingDef XML found under {core}. Is that really SimWorld.Core?")
    names = set()
    for path in files:
        with open(path, encoding="utf-8") as f:
            names.update(
                m.group(1).strip() for m in re.finditer(r"<defName>([^<]+)</defName>", f.read())
            )
    return names


def model_families() -> "dict[str, list[str]]":
    """Model files grouped by the defName they will be asked for, stripping the _a.._d variant suffix."""
    families: dict[str, list[str]] = {}
    for path in sorted(glob.glob(os.path.join("Assets", "Resources", "Models", "*.fbx"))):
        stem = os.path.basename(path)[: -len(".fbx")]
        families.setdefault(VARIANT_SUFFIX.sub("", stem), []).append(os.path.basename(path))
    return families


def core_era_defnames(core: str) -> "set[str]":
    """Every EraDef defName the core ships: the suffixes an era look may carry (Assets/Scripts/EraLooks.cs)."""
    names = set()
    for path in glob.glob(os.path.join(core, "Data", "Core", "Defs", "EraDefs", "**", "*.xml"), recursive=True):
        with open(path, encoding="utf-8") as f:
            names.update(m.group(1).strip() for m in re.finditer(r"<defName>([^<]+)</defName>", f.read()))
    return names


# The ground looks the renderer draws for wild undergrowth (Assets/Scripts/GroundLooks.cs): the suffix of
# `WildPlant_<Ground>` for each kind of ground that carries its own growth. Copied from GroundLooks.Kinds.
GROUND_LOOK_DEFS = {"WildPlant"}
GROUND_KINDS = {"Rich", "Sand", "Gravel", "Marsh"}
# The young looks a sown crop draws while it grows (Assets/Scripts/CropStages.cs): `<Plant>_Sprout`, `<Plant>_Growing`.
CROP_STAGES = {"Sprout", "Growing"}


def is_drawn(family: str, defnames: "set[str]", eras: "set[str]" = frozenset(), materials: "set[str]" = frozenset()) -> bool:
    """Whether the renderer will ever ask for this family.

    Either a ThingDef carries the name, or the family is `<X>Mass` and `X` is a ThingDef: MapRenderer
    draws `XMass` in place of `X` on a cell whose four orthogonal neighbours are also `X`
    (MapRenderer.MassSuffix), so that family is reached through `X` although no def is named for it.
    Or it is an era look, `<X>_<Era>` with `X` a ThingDef and `Era` an EraDef: MapRenderer draws it in
    place of `X` while the town is in that era (EraLooks). Or it is a material look, `<X>_<StuffCategory>`
    with a StuffCategoryDef, or an era look of one (`Fence_Stony_Medieval`): drawn for a thing built of
    that stuff (FenceLinks.MaterialFamily). Or it is a ground look, `WildPlant_<Ground>`, drawn for undergrowth on
    that ground (GroundLooks). Or it is a young crop's look, `<Plant>_Sprout` or `<Plant>_Growing` (CropStages).
    """
    if family in defnames:
        return True
    if family.endswith(MASS_SUFFIX) and family[: -len(MASS_SUFFIX)] in defnames:
        return True
    base, _, last = family.rpartition("_")
    if not base:
        return False
    if last in eras:
        # An era look of a thing, or of a thing's material look (`Fence_Stony_Medieval`).
        return is_drawn(base, defnames, frozenset(), materials)
    # A ground look, `<X>_<Ground>`: wild undergrowth drawn for the ground under it (GroundLooks).
    if last in GROUND_KINDS and base in GROUND_LOOK_DEFS and base in defnames:
        return True
    # A young crop's look, `<Plant>_Sprout` or `<Plant>_Growing`: drawn while the plant is young (CropStages).
    if last in CROP_STAGES and base in defnames:
        return True
    # A material look, `<X>_<StuffCategory>`: drawn in place of `X` for a thing built of that stuff
    # (FenceLinks.MaterialFamily).
    return last in materials and base in defnames


def core_stuff_category_defnames(core: str) -> "set[str]":
    """Every StuffCategoryDef defName the core ships: the suffixes a material look may carry (FenceLinks)."""
    names = set()
    pattern = os.path.join(core, "Data", "Core", "Defs", "StuffCategoryDefs", "**", "*.xml")
    for path in glob.glob(pattern, recursive=True):
        with open(path, encoding="utf-8") as f:
            names.update(m.group(1).strip() for m in re.finditer(r"<defName>([^<]+)</defName>", f.read()))
    return names


def main(argv: "list[str]") -> int:
    show_unmodelled = "--unmodelled" in argv
    explicit = None
    if "--core" in argv:
        explicit = argv[argv.index("--core") + 1]

    core = find_core(explicit)
    defnames = core_thing_defnames(core)
    eras = core_era_defnames(core)
    materials = core_stuff_category_defnames(core)
    families = model_families()
    if not families:
        raise SystemExit(
            "No models found under Assets/Resources/Models/. Run from the repository root."
        )

    resolved = {k: v for k, v in families.items() if is_drawn(k, defnames, eras, materials)}
    orphaned = {k: v for k, v in families.items() if not is_drawn(k, defnames, eras, materials)}

    print(f"Core:   {core}  ({len(defnames)} ThingDefs)")
    print(f"Models: {len(families)} families, {sum(len(v) for v in families.values())} files")
    print()

    if orphaned:
        print("MODELS THAT RESOLVE TO NOTHING")
        print(
            "These load, pass a registry test, and are never drawn: no ThingDef carries the name."
        )
        print()
        for family, files in sorted(orphaned.items()):
            print(f"  {family:20s}  {len(files)} file(s): {', '.join(files)}")
        print()

    print(f"{len(resolved)} family/families resolve: {', '.join(sorted(resolved))}")

    if show_unmodelled:
        missing = sorted(d for d in defnames if d not in families)
        print()
        print(f"CORE DEFS WITH NO MODEL ({len(missing)}) — these fall back to the primitive cube:")
        for name in missing:
            print(f"  {name}")

    print()
    if orphaned:
        print(f"{len(orphaned)} family/families resolve to nothing. See docs/defname-contract.md.")
        return 1
    print("Every model corresponds to a defName the core ships.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
