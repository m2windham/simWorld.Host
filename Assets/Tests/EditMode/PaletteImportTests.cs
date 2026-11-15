using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// What <c>PaletteModelPostprocessor</c> promises about imported models: one drawn mesh per prefab,
    /// collision hulls never drawn, every renderer on the shared palette material, and a palette atlas
    /// (and material) set up so swatches stay crisp and the 13,000 instances stay instanced.
    /// </summary>
    public sealed class PaletteImportTests
    {
        private const string PaletteMaterialPath = "Assets/Art/Palette/M_Palette.mat";
        private const string PaletteTexturePath = "Assets/Art/Palette/Palette.png";
        private static readonly string[] CollisionPrefixes = { "UCX_", "UBX_", "USP_", "UCP_" };

        private static bool IsCollisionHull(string name) => CollisionPrefixes.Any(name.StartsWith);

        private static GameObject[] Models()
        {
            GameObject[] models = Resources.LoadAll<GameObject>("Models");
            Assert.IsNotEmpty(models, "Assets/Resources/Models must contain at least one model.");
            return models;
        }

        private static Material PaletteMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterialPath);
            Assert.IsNotNull(material, $"Missing {PaletteMaterialPath}.");
            return material;
        }

        [Test]
        public void Every_model_has_exactly_one_drawn_mesh_and_it_is_not_a_collision_hull()
        {
            var bad = new List<string>();
            foreach (GameObject model in Models())
            {
                MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length != 1)
                    bad.Add($"{model.name}: {renderers.Length} MeshRenderers");
                else if (IsCollisionHull(renderers[0].gameObject.name))
                    bad.Add($"{model.name}: its only renderer is on hull '{renderers[0].gameObject.name}'");
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        [Test]
        public void Collision_hull_children_keep_their_mesh_but_are_never_drawn()
        {
            var bad = new List<string>();
            foreach (GameObject model in Models())
            {
                foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
                {
                    if (!IsCollisionHull(child.name)) continue;
                    if (child.GetComponent<MeshFilter>() == null)
                        bad.Add($"{model.name}/{child.name}: no MeshFilter, so no collider can be built");
                    if (child.GetComponent<MeshRenderer>() != null)
                        bad.Add($"{model.name}/{child.name}: still has a MeshRenderer");
                }
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>
        /// The shared palette material, unless the model was delivered with an albedo map or vertex colours;
        /// then its own instanced SimWorld/FidelityLit material (FidelityImportTests covers those paths).
        /// </summary>
        [Test]
        public void Every_renderer_uses_the_shared_palette_material_unless_it_ships_maps_or_colours()
        {
            Material palette = PaletteMaterial();
            var bad = new List<string>();
            foreach (GameObject model in Models())
            {
                string path = AssetDatabase.GetAssetPath(model);
                bool textured = SimWorldHost.EditorTools.PaletteModelPostprocessor.MapPathFor(
                    path, SimWorldHost.EditorTools.PaletteModelPostprocessor.AlbedoSuffix) != null;
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    bool coloured = renderer.GetComponent<MeshFilter>().sharedMesh.colors32.Length > 0;
                    bool ok = textured || coloured
                        ? renderer.sharedMaterials.All(m => m != null && m.shader.name == "SimWorld/FidelityLit" && m.enableInstancing)
                        : renderer.sharedMaterials.All(m => m == palette);
                    if (!ok) bad.Add($"{model.name}/{renderer.name}");
                }
            }
            Assert.IsEmpty(bad, "Renderers on the wrong material:\n" + string.Join("\n", bad));
        }

        [Test]
        public void The_palette_material_is_URP_Lit_sampling_the_Palette_texture()
        {
            Material palette = PaletteMaterial();
            Assert.AreEqual("Universal Render Pipeline/Lit", palette.shader.name);
            Texture baseMap = palette.GetTexture("_BaseMap");
            Assert.IsNotNull(baseMap, "M_Palette has no _BaseMap texture.");
            Assert.AreEqual("Palette", baseMap.name);
        }

        [Test]
        public void The_palette_texture_is_point_filtered_unmipped_and_clamped()
        {
            // Mipmaps or bilinear filtering would bleed neighbouring swatches together at ViewSize 60.
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PaletteTexturePath);
            Assert.IsNotNull(texture, $"Missing {PaletteTexturePath}.");
            Assert.AreEqual(FilterMode.Point, texture.filterMode);
            Assert.AreEqual(1, texture.mipmapCount);
            Assert.AreEqual(TextureWrapMode.Clamp, texture.wrapMode);
        }

        [Test]
        public void The_palette_material_has_GPU_instancing_enabled()
        {
            // MapRenderer draws it with Graphics.RenderMeshInstanced; without this it would not instance.
            Assert.IsTrue(PaletteMaterial().enableInstancing);
        }
    }
}
