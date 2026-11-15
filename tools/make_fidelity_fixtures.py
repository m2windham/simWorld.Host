"""
Builds the import-test fixtures under Assets/Tests/Fixtures/Models/ for PaletteModelPostprocessor's
fidelity paths (textured material, vertex colour, the untouched palette path). Recorded so the
committed binaries can be rebuilt; they are test inputs, not art.

    H:/tools/Blender/blender.exe --background --factory-startup --python tools/make_fidelity_fixtures.py

Run from the repository root.
"""

from pathlib import Path

import bpy

OUT = Path.cwd() / "Assets" / "Tests" / "Fixtures" / "Models"


def reset() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def cube(name: str) -> bpy.types.Object:
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, 0.0, 0.5))
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name
    return obj


def export(name: str) -> None:
    bpy.ops.export_scene.fbx(
        filepath=str(OUT / f"{name}.fbx"),
        use_selection=False,
        apply_scale_options="FBX_SCALE_UNITS",
        colors_type="SRGB",
        axis_forward="-Z",
        axis_up="Y",
    )


def png(name: str, size: int, pixel) -> None:
    img = bpy.data.images.new(name, size, size, alpha=True)
    px = []
    for y in range(size):
        for x in range(size):
            px.extend(pixel(x, y))
    img.pixels = px
    img.filepath_raw = str(OUT / f"{name}.png")
    img.file_format = "PNG"
    img.save()


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)

    # The palette path: no colours, no textures beside it. Must import exactly as before.
    reset()
    cube("FixturePlain")
    export("FixturePlain")

    # Vertex colour: a dark-to-white gradient by height, as a baked AO ramp would be.
    reset()
    obj = cube("FixtureVertexColour")
    mesh = obj.data
    attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for loop in mesh.loops:
        z = mesh.vertices[loop.vertex_index].co.z  # -0.5 .. 0.5 in the mesh's own space
        v = 0.25 + 0.75 * (z + 0.5)
        attr.data[loop.index].color = (v, v, v, 1.0)
    export("FixtureVertexColour")

    # Vertex colour and no UVs at all, as the SDF and mesh-library generators deliver: the colour is
    # the whole surface, so it must not be multiplied by whatever palette swatch sits at UV (0,0).
    reset()
    obj = cube("FixtureVertexColourNoUv")
    mesh = obj.data
    while mesh.uv_layers:
        mesh.uv_layers.remove(mesh.uv_layers[0])
    attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    for loop in mesh.loops:
        attr.data[loop.index].color = (0.3, 0.6, 0.2, 1.0)
    export("FixtureVertexColourNoUv")

    # Textured, own maps: albedo checker, flat normal map, AO.
    reset()
    cube("FixtureTextured_a")
    export("FixtureTextured_a")
    png(
        "FixtureTextured_a_albedo",
        8,
        lambda x, y: (0.8, 0.2, 0.2, 1.0) if (x + y) % 2 else (1.0, 1.0, 1.0, 1.0),
    )
    png("FixtureTextured_a_normal", 8, lambda x, y: (0.5, 0.5, 1.0, 1.0))
    png("FixtureTextured_a_ao", 8, lambda x, y: (0.6, 0.6, 0.6, 1.0))

    # A family sharing one albedo: FixtureFamily_a and _b both take FixtureFamily_albedo.png.
    for variant in ("a", "b"):
        reset()
        cube(f"FixtureFamily_{variant}")
        export(f"FixtureFamily_{variant}")
    png("FixtureFamily_albedo", 8, lambda x, y: (0.2, 0.5, 0.2, 1.0))


main()
