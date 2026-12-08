using System.Collections.Generic;

using NUnit.Framework;

using UnityEditor;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The house kit's art as the editor imports it: every piece <see cref="HouseKit"/> names is in
    /// <c>Resources/Kits/House</c>, draws one mesh on the shared palette material (the import hook treats the folder
    /// like <c>Resources/Models</c>), and stands the right way up after the exporter's own turn and scale.
    /// </summary>
    public sealed class HouseKitArtTests
    {
        private const string PaletteMaterialPath = "Assets/Art/Palette/M_Palette.mat";

        [Test]
        public void Every_kit_piece_loads_one_mesh_on_the_palette_material()
        {
            var palette = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterialPath);
            var bad = new List<string>();
            foreach (string piece in HouseKit.Pieces)
            {
                var prefab = Resources.Load<GameObject>(HouseKit.Folder + "/" + piece);
                if (prefab == null) { bad.Add($"{piece}: missing"); continue; }
                MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length != 1) { bad.Add($"{piece}: {renderers.Length} renderers"); continue; }
                if (renderers[0].sharedMaterial != palette) bad.Add($"{piece}: not on M_Palette");
                if (renderers[0].GetComponent<MeshFilter>().sharedMesh.uv.Length == 0) bad.Add($"{piece}: no palette UVs");
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>The authoring frame survives import: a slope piece lies on y about 0 and runs z 0..1 up the
        /// slope; a chimney stands 1.6 tall on y 0; a window stands on the ground against its wall's face.</summary>
        [TestCase(HouseKit.SlateSlope, 0f, 0.045f, 0f, 1.05f)]
        [TestCase(HouseKit.Chimney, 0f, 1.6f, -0.25f, 0.25f)]
        [TestCase(HouseKit.WindowShutter, 0.4f, 0.84f, -0.04f, 0.07f)]
        public void A_piece_keeps_its_kit_frame_after_import(string piece, float minY, float maxY, float minZ, float maxZ)
        {
            var prefab = Resources.Load<GameObject>(HouseKit.Folder + "/" + piece);
            Assert.IsNotNull(prefab, piece);
            MeshRenderer r = prefab.GetComponentInChildren<MeshRenderer>(true);
            Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 m = r.transform.localToWorldMatrix;
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            foreach (Vector3 v in mesh.vertices)
            {
                Vector3 w = m.MultiplyPoint3x4(v);
                lo = Vector3.Min(lo, w);
                hi = Vector3.Max(hi, w);
            }
            Assert.AreEqual(minY, lo.y, 0.02f, $"{piece} bottom");
            Assert.AreEqual(maxY, hi.y, 0.02f, $"{piece} top");
            Assert.AreEqual(minZ, lo.z, 0.02f, $"{piece} back");
            Assert.AreEqual(maxZ, hi.z, 0.02f, $"{piece} front");
            Assert.AreEqual(-hi.x, lo.x, 0.02f, $"{piece} is symmetric in x, so a mirrored placement never shows");
        }
    }
}
