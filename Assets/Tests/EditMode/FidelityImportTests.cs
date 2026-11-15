using NUnit.Framework;
using SimWorldHost.EditorTools;
using UnityEditor;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The fidelity paths of <c>PaletteModelPostprocessor</c>, on the fixtures in
    /// <c>Assets/Tests/Fixtures/Models/</c> (built by <c>tools/make_fidelity_fixtures.py</c>): a model with
    /// nothing beside it keeps M_Palette exactly; a <c>_albedo.png</c> beside it (its own, or its family's)
    /// gives it its own instanced FidelityLit material with the delivered maps bound; a mesh with vertex
    /// colours and no maps draws them with one of two shared materials. Every model under Resources/Models is covered by <see cref="PaletteImportTests"/>.
    /// </summary>
    public sealed class FidelityImportTests
    {
        private const string Fixtures = "Assets/Tests/Fixtures/Models/";
        private const string FidelityShaderName = "SimWorld/FidelityLit";

        private static Material MaterialOf(string model)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(Fixtures + model + ".fbx");
            Assert.IsNotNull(go, $"Fixture {model}.fbx did not import.");
            MeshRenderer renderer = go.GetComponentInChildren<MeshRenderer>();
            Assert.IsNotNull(renderer, $"{model} has no MeshRenderer.");
            return renderer.sharedMaterial;
        }

        private static Material Palette() => AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Palette/M_Palette.mat");

        [Test]
        public void A_model_with_no_maps_and_no_colours_keeps_the_shared_palette_material()
        {
            Assert.AreSame(Palette(), MaterialOf("FixturePlain"));
        }

        [Test]
        public void Vertex_colours_without_maps_share_one_FidelityLit_copy_of_the_palette()
        {
            Material mat = MaterialOf("FixtureVertexColour");
            Assert.AreSame(AssetDatabase.LoadAssetAtPath<Material>(PaletteModelPostprocessor.PaletteVertexColourMaterial), mat,
                "One shared material, not one per model: each distinct material is its own SetPass.");
            Assert.AreEqual(FidelityShaderName, mat.shader.name);
            Assert.IsTrue(mat.IsKeywordEnabled(PaletteModelPostprocessor.VertexColorKeyword));
            Assert.AreSame(Palette().GetTexture("_BaseMap"), mat.GetTexture("_BaseMap"), "Colour still comes from the palette atlas.");
            Assert.AreEqual(Palette().GetFloat("_Smoothness"), mat.GetFloat("_Smoothness"), "Lit like every palette model.");
        }

        [Test]
        public void Vertex_colours_without_UVs_are_the_whole_colour_with_no_atlas_under_them()
        {
            Material mat = MaterialOf("FixtureVertexColourNoUv");
            Assert.AreSame(AssetDatabase.LoadAssetAtPath<Material>(PaletteModelPostprocessor.VertexColourMaterial), mat);
            Assert.AreEqual(FidelityShaderName, mat.shader.name);
            Assert.IsTrue(mat.IsKeywordEnabled(PaletteModelPostprocessor.VertexColorKeyword));
            Assert.IsNull(mat.GetTexture("_BaseMap"), "No UVs to read the palette atlas with.");
            Assert.AreEqual(Color.white, mat.GetColor("_BaseColor"));
        }

        [Test]
        public void A_model_with_its_own_albedo_draws_it_with_the_maps_delivered_beside_it()
        {
            Material mat = MaterialOf("FixtureTextured_a");
            Assert.AreEqual(FidelityShaderName, mat.shader.name);
            Assert.AreEqual("FixtureTextured_a_albedo", mat.GetTexture("_BaseMap").name);
            Assert.AreEqual("FixtureTextured_a_normal", mat.GetTexture("_BumpMap").name);
            Assert.AreEqual("FixtureTextured_a_ao", mat.GetTexture("_OcclusionMap").name);
            Assert.IsTrue(mat.IsKeywordEnabled("_NORMALMAP"));
            Assert.IsTrue(mat.IsKeywordEnabled("_OCCLUSIONMAP"));
            Assert.IsFalse(mat.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), "No _mask.png was delivered.");
            Assert.IsFalse(mat.IsKeywordEnabled(PaletteModelPostprocessor.VertexColorKeyword), "The fixture has no vertex colours.");
            Assert.AreEqual(Color.white, mat.GetColor("_BaseColor"));
        }

        [TestCase("FixtureFamily_a")]
        [TestCase("FixtureFamily_b")]
        public void Every_variant_of_a_family_takes_the_family_albedo(string model)
        {
            Assert.AreEqual("FixtureFamily_albedo", MaterialOf(model).GetTexture("_BaseMap").name);
        }

        [TestCase("FixtureTextured_a")]
        [TestCase("FixtureFamily_a")]
        public void A_textured_models_material_is_GPU_instanced_and_a_sub_asset_of_its_model(string model)
        {
            Material mat = MaterialOf(model);
            Assert.IsTrue(mat.enableInstancing, "MapRenderer draws with RenderMeshInstanced.");
            Assert.AreEqual(Fixtures + model + ".fbx", AssetDatabase.GetAssetPath(mat));
        }

        /// <summary>
        /// The two shared vertex-colour materials are committed assets built from M_Palette, so a change to
        /// M_Palette would leave them behind. This fails until <c>WriteSharedMaterials</c> is run again.
        /// </summary>
        [TestCase(PaletteModelPostprocessor.PaletteVertexColourMaterial, true)]
        [TestCase(PaletteModelPostprocessor.VertexColourMaterial, false)]
        public void The_shared_vertex_colour_materials_match_M_Palette(string path, bool hasUv)
        {
            var committed = AssetDatabase.LoadAssetAtPath<Material>(path);
            Assert.IsNotNull(committed, $"{path} is missing: run PaletteModelPostprocessor.WriteSharedMaterials().");
            Assert.IsTrue(committed.enableInstancing, "MapRenderer draws with RenderMeshInstanced.");
            Material fresh = PaletteModelPostprocessor.NewVertexColourMaterial(Palette(), Shader.Find(FidelityShaderName), hasUv);
            try
            {
                Assert.AreSame(fresh.shader, committed.shader);
                CollectionAssert.AreEquivalent(fresh.shaderKeywords, committed.shaderKeywords);
                Shader shader = fresh.shader;
                const string stale = " differs from M_Palette's: run PaletteModelPostprocessor.WriteSharedMaterials().";
                for (int i = 0; i < shader.GetPropertyCount(); i++)
                {
                    string name = shader.GetPropertyName(i);
                    switch (shader.GetPropertyType(i))
                    {
                        case UnityEngine.Rendering.ShaderPropertyType.Texture:
                            Assert.AreSame(fresh.GetTexture(name), committed.GetTexture(name), name + stale);
                            break;
                        case UnityEngine.Rendering.ShaderPropertyType.Color:
                        case UnityEngine.Rendering.ShaderPropertyType.Vector:
                            Assert.AreEqual(fresh.GetVector(name), committed.GetVector(name), name + stale);
                            break;
                        default:
                            Assert.AreEqual(fresh.GetFloat(name), committed.GetFloat(name), 1e-6f, name + stale);
                            break;
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(fresh);
            }
        }

        [TestCase("FixtureTextured_a", PaletteModelPostprocessor.AlbedoSuffix, Fixtures + "FixtureTextured_a_albedo.png")]
        [TestCase("FixtureFamily_b", PaletteModelPostprocessor.AlbedoSuffix, Fixtures + "FixtureFamily_albedo.png")]
        [TestCase("FixtureFamily_b", PaletteModelPostprocessor.NormalSuffix, null)]
        [TestCase("FixturePlain", PaletteModelPostprocessor.AlbedoSuffix, null)]
        public void MapPathFor_prefers_the_models_own_map_then_its_familys(string model, string suffix, string expected)
        {
            Assert.AreEqual(expected, PaletteModelPostprocessor.MapPathFor(Fixtures + model + ".fbx", suffix));
        }

        [Test]
        public void Delivered_maps_are_mipmapped_and_only_albedo_is_sRGB()
        {
            var albedo = (TextureImporter)AssetImporter.GetAtPath(Fixtures + "FixtureTextured_a_albedo.png");
            var normal = (TextureImporter)AssetImporter.GetAtPath(Fixtures + "FixtureTextured_a_normal.png");
            var ao = (TextureImporter)AssetImporter.GetAtPath(Fixtures + "FixtureTextured_a_ao.png");
            Assert.IsTrue(albedo.mipmapEnabled);
            Assert.IsTrue(albedo.sRGBTexture);
            Assert.AreEqual(FilterMode.Trilinear, albedo.filterMode);
            Assert.AreEqual(TextureImporterType.NormalMap, normal.textureType);
            Assert.IsFalse(ao.sRGBTexture);
        }

        [Test]
        public void FidelityLit_compiles_and_carries_URP_Lits_passes()
        {
            var shader = Shader.Find(FidelityShaderName);
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader.isSupported);
            Assert.AreEqual(0, ShaderUtil.GetShaderMessageCount(shader), "Shader compile messages.");
            // ForwardLit plus URP Lit's shadow, depth, depth-normals (SSAO), meta and motion passes, written out
            // in the file: a player build dropped every UsePass pass, and without DepthOnly nothing drew.
            var modes = new System.Collections.Generic.List<string>();
            for (int i = 0; i < shader.passCount; i++)
                modes.Add(shader.FindPassTagValue(i, new UnityEngine.Rendering.ShaderTagId("LightMode")).name.ToUpperInvariant());  // Unity reports built-in modes upper-case
            CollectionAssert.IsSupersetOf(modes, new[] { "UNIVERSALFORWARD", "SHADOWCASTER", "DEPTHONLY", "DEPTHNORMALS" });
            StringAssert.DoesNotMatch(@"(?m)^\s*UsePass", System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(shader)));
        }
    }
}
