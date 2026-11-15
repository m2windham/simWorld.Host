using System.IO;
using UnityEditor;
using UnityEngine;

namespace SimWorldHost.EditorTools
{
    /// <summary>
    /// Every model under Resources/Models is given its material here, and its UCX_ collision children are
    /// never drawn. Three paths, chosen per model from what was delivered beside it:
    ///
    /// <para/><b>Palette</b> (every model before the fidelity lane): colour lives in each face's UVs into
    /// Assets/Art/Palette/Palette.png, so the FBX's own materials are irrelevant and are not imported; the
    /// renderer gets the one shared M_Palette. See simWorld.Model/orders/MANIFEST.md, "Style: two registers".
    ///
    /// <para/><b>Textured</b>: a <c>&lt;Model&gt;_albedo.png</c> beside the FBX (or <c>&lt;Family&gt;_albedo.png</c>,
    /// shared by every variant <c>&lt;Family&gt;_a</c>, <c>_b</c>…) gives the model its own SimWorld/FidelityLit
    /// material sampling it, plus <c>_normal</c>, <c>_ao</c> and <c>_mask</c> (URP's metallic/smoothness map: R
    /// metallic, A smoothness) when they are there too. The UVs are then ordinary texture UVs.
    ///
    /// <para/><b>Vertex colour</b>: a mesh that carries colours draws with them, on either path: RGB multiplies
    /// albedo (gradients, baked shading), A multiplies occlusion (baked AO). A palette model with colours gets
    /// its own copy of M_Palette on FidelityLit; one without keeps M_Palette itself, unchanged.
    ///
    /// <para/>Every material made here is a sub-asset of the model, instanced and SRP Batcher compatible
    /// (FidelityLit is URP Lit plus vertex colour). The convention is written down in CLAUDE.md §0.
    /// </summary>
    public sealed class PaletteModelPostprocessor : AssetPostprocessor
    {
        private const string ModelsRoot = "Assets/Resources/Models/";

        /// <summary>Import-test fixtures go through the same hook as real art; see FidelityImportTests.</summary>
        private const string FixturesRoot = "Assets/Tests/Fixtures/Models/";

        private const string PalettePng = "Assets/Art/Palette/Palette.png";
        private const string PaletteMaterial = "Assets/Art/Palette/M_Palette.mat";
        private const string FidelityShader = "Assets/Shaders/FidelityLit.shader";

        /// <summary>The texture maps a model may ship beside its FBX, by file-name suffix.</summary>
        public const string AlbedoSuffix = "_albedo", NormalSuffix = "_normal", AoSuffix = "_ao", MaskSuffix = "_mask";
        private static readonly string[] MapSuffixes = { AlbedoSuffix, NormalSuffix, AoSuffix, MaskSuffix };

        /// <summary>The keyword FidelityLit multiplies vertex colour in under.</summary>
        public const string VertexColorKeyword = "_VERTEX_COLOR";

        // The four standard collision-mesh prefixes: convex hull, box, sphere, capsule. The
        // pipeline's convex generator emits UCX_, its box generator (walls, doors) emits UBX_.
        private static readonly string[] CollisionPrefixes = { "UCX_", "UBX_", "USP_", "UCP_" };

        // Bump on every behavioural change: the importer only redoes existing results when this
        // changes, so a code-only fix otherwise leaves old prefabs in Library/ untouched.
        // 1: UBX_/USP_/UCP_ hulls stripped like UCX_ (902cf54).
        // 2: textured and vertex-colour paths (fidelity lane).
        // 3: vertex colour without UVs gets no base map instead of the palette atlas.
        public override uint GetVersion() => 3;

        /// <summary>Far LODs (MapRenderer.FarModelFolder) are art like any other model.</summary>
        private const string FarModelsRoot = "Assets/Resources/ModelsFar/";

        private static bool InRoot(string path) =>
            path.StartsWith(ModelsRoot) || path.StartsWith(FarModelsRoot) || path.StartsWith(FixturesRoot);

        private static bool IsCollisionHull(string name)
        {
            foreach (string prefix in CollisionPrefixes)
                if (name.StartsWith(prefix)) return true;
            return false;
        }

        /// <summary>
        /// The map with this suffix delivered for the model at <paramref name="modelPath"/>, or null: the model's
        /// own (<c>House_Paleo_a_albedo.png</c>) before its family's (<c>House_Paleo_albedo.png</c>).
        /// </summary>
        public static string MapPathFor(string modelPath, string suffix)
        {
            string dir = Path.GetDirectoryName(modelPath).Replace('\\', '/') + "/";
            string name = Path.GetFileNameWithoutExtension(modelPath);
            string own = dir + name + suffix + ".png";
            if (File.Exists(own)) return own;
            string family = VisualRegistry.BaseNameOf(name);
            string shared = dir + family + suffix + ".png";
            return family != name && File.Exists(shared) ? shared : null;
        }

        private void OnPreprocessModel()
        {
            if (!InRoot(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        private void OnPreprocessTexture()
        {
            var importer = (TextureImporter)assetImporter;
            if (assetPath == PalettePng)
            {
                // A swatch atlas: nearest sampling, no mipmaps (they would bleed neighbouring swatches
                // together at ViewSize 60), no compression, sRGB.
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.sRGBTexture = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                return;
            }

            if (!InRoot(assetPath)) return;
            // A model's own maps: mipmapped and trilinear, because the same texel lands on 1 px at ViewSize 60
            // and on 20 at ViewSize 6. Only albedo is colour; the rest are data.
            string name = Path.GetFileNameWithoutExtension(assetPath);
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            if (name.EndsWith(NormalSuffix)) importer.textureType = TextureImporterType.NormalMap;
            else importer.sRGBTexture = name.EndsWith(AlbedoSuffix);
        }

        /// <summary>A map arriving, changing or leaving re-imports the models it belongs to, which is what lets
        /// "adding art is adding a file" hold for textures too: the FBX itself never has to be touched.</summary>
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            ReimportOwners(imported);
            ReimportOwners(deleted);
            ReimportOwners(moved);
            ReimportOwners(movedFrom);
        }

        private static void ReimportOwners(string[] paths)
        {
            foreach (string path in paths)
            {
                if (!InRoot(path) || !path.EndsWith(".png")) continue;
                string name = Path.GetFileNameWithoutExtension(path);
                string owner = null;
                foreach (string suffix in MapSuffixes)
                    if (name.EndsWith(suffix)) owner = name.Substring(0, name.Length - suffix.Length);
                if (owner == null) continue;

                string dir = Path.GetDirectoryName(path).Replace('\\', '/');
                foreach (string model in Directory.GetFiles(dir, "*.fbx"))
                {
                    string modelName = Path.GetFileNameWithoutExtension(model);
                    if (modelName == owner || VisualRegistry.BaseNameOf(modelName) == owner)
                        AssetDatabase.ImportAsset(dir + "/" + Path.GetFileName(model));
                }
            }
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!InRoot(assetPath)) return;
            // Declared so the import result is reproducible (and reimports when the material changes);
            // without it the importer reports "generated inconsistent result" for every model.
            context.DependsOnSourceAsset(PaletteMaterial);
            Material palette = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterial);
            Material own = null;   // this model's FidelityLit material, made at most once

            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (IsCollisionHull(renderer.gameObject.name))
                {
                    // Collision hull: keep the MeshFilter for a collider, never render it.
                    Object.DestroyImmediate(renderer);
                    continue;
                }

                if (palette == null) continue;
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                bool vertexColour = filter != null && filter.sharedMesh != null && filter.sharedMesh.colors32.Length > 0;
                bool hasUv = filter != null && filter.sharedMesh != null && filter.sharedMesh.uv.Length > 0;
                Material material = palette;
                string albedo = MapPathFor(assetPath, AlbedoSuffix);
                if (albedo != null || vertexColour)
                {
                    if (own == null) own = BuildMaterial(palette, albedo, vertexColour, hasUv);
                    if (own != null) material = own;
                }

                var materials = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                renderer.sharedMaterials = materials;
            }
        }

        /// <summary>
        /// The model's own FidelityLit material, added to the import result as a sub-asset. Starts from
        /// M_Palette's settings (smoothness, specular, receive shadows) so a textured model and a palette
        /// model are lit alike; a textured one swaps the palette for its albedo. Null, and a logged error,
        /// when the shader or a delivered map could not be loaded, so the model falls back to M_Palette
        /// visibly rather than drawing magenta.
        /// </summary>
        private Material BuildMaterial(Material palette, string albedoPath, bool vertexColour, bool hasUv)
        {
            context.DependsOnSourceAsset(FidelityShader);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(FidelityShader);
            if (shader == null)
            {
                context.LogImportError($"{FidelityShader} did not load; {assetPath} keeps M_Palette.");
                return null;
            }

            var mat = new Material(palette)
            {
                name = Path.GetFileNameWithoutExtension(assetPath) + "_Fidelity",
                shader = shader,
                enableInstancing = true,
            };
            if (vertexColour) mat.EnableKeyword(VertexColorKeyword);
            if (vertexColour && !hasUv && albedoPath == null)
            {
                // No UVs: the vertex colour is the whole surface. Sampling the atlas would tint every face
                // with the swatch at (0,0); no base map is the shader's default white.
                mat.SetTexture("_BaseMap", null);
                mat.SetTexture("_MainTex", null);
                mat.SetColor("_BaseColor", Color.white);
            }

            if (albedoPath != null)
            {
                if (!Bind(mat, albedoPath, "_BaseMap", null)) return null;
                mat.SetTexture("_MainTex", mat.GetTexture("_BaseMap"));
                mat.SetColor("_BaseColor", Color.white);
                Bind(mat, MapPathFor(assetPath, NormalSuffix), "_BumpMap", "_NORMALMAP");
                Bind(mat, MapPathFor(assetPath, AoSuffix), "_OcclusionMap", "_OCCLUSIONMAP");
                string mask = MapPathFor(assetPath, MaskSuffix);
                // URP scales the mask's smoothness by _Smoothness, which M_Palette keeps at 0.08.
                if (mask != null && Bind(mat, mask, "_MetallicGlossMap", "_METALLICSPECGLOSSMAP")) mat.SetFloat("_Smoothness", 1f);
            }

            context.AddObjectToAsset("FidelityMaterial", mat);
            return mat;
        }

        /// <summary>Sets one map on the material (and its keyword). False when the file is there but did not
        /// load as a texture, which is an import error; a map that was simply not delivered is fine.</summary>
        private bool Bind(Material mat, string path, string property, string keyword)
        {
            if (path == null) return true;
            context.DependsOnArtifact(path);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
            {
                context.LogImportError($"{path} did not load as a texture; {assetPath} keeps M_Palette.");
                return false;
            }
            mat.SetTexture(property, texture);
            if (keyword != null) mat.EnableKeyword(keyword);
            return true;
        }
    }
}
