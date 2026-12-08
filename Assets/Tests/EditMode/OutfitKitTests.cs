using System.Collections.Generic;

using NUnit.Framework;

using UnityEditor;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The outfit kit (simWorld.Model <c>recipes/kit_outfit.py</c>): the parka and the robe worn as shells over the
    /// body, like the armour already is, each coloured in its own garment's tint, or a raider's band colour.
    /// </summary>
    public sealed class OutfitKitTests
    {
        private const string PaletteVertexColourMaterial = "Assets/Art/Palette/M_PaletteVertexColour.mat";

        private static readonly string[] Garments = { "Apparel_Parka", "Apparel_TribalRobe" };

        private static IEnumerable<string> Variants()
        {
            foreach (string g in Garments)
                foreach (char v in "abcd")
                    yield return g + "_" + v;
        }

        /// <summary>Each variant imports as one mesh with palette UVs and baked cloth shading, on the shared
        /// vertex-colour material (FidelityLit): the one shader that carries <c>_TunicTint</c>. On plain M_Palette
        /// a raider's coat would stay the player's blue.</summary>
        [Test]
        public void Every_outfit_variant_loads_on_the_material_that_takes_the_faction_tint()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(PaletteVertexColourMaterial);
            Assert.IsNotNull(material, PaletteVertexColourMaterial);
            var bad = new List<string>();
            foreach (string name in Variants())
            {
                var prefab = Resources.Load<GameObject>("Models/" + name);
                if (prefab == null) { bad.Add($"{name}: missing"); continue; }
                MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length != 1) { bad.Add($"{name}: {renderers.Length} renderers"); continue; }
                Mesh mesh = renderers[0].GetComponent<MeshFilter>().sharedMesh;
                if (renderers[0].sharedMaterial != material) bad.Add($"{name}: on {renderers[0].sharedMaterial?.name}");
                if (mesh.uv.Length == 0) bad.Add($"{name}: no palette UVs");
                if (mesh.colors32.Length == 0) bad.Add($"{name}: no vertex colours");
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        [Test]
        public void Every_outfit_variant_is_a_shell_on_the_torso()
        {
            VisualRegistry.EnsureLoaded();
            var bad = new List<string>();
            foreach (string name in Variants())
            {
                PawnGear.Attach a = PawnGear.AttachFor(name);
                if (a == null) { bad.Add($"{name}: no sidecar"); continue; }
                if (a.Held) bad.Add($"{name}: held, not worn");
                if (a.Socket != "torso") bad.Add($"{name}: socket {a.Socket}");
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
            foreach (string g in Garments)
                for (int id = 0; id < 8; id++)
                {
                    GameObject shell = PawnGear.ShellModel(g, id);
                    Assert.IsNotNull(shell, $"{g} on pawn {id}");
                    StringAssert.StartsWith(g + "_", shell.name);
                }
        }

        /// <summary>A worn shell takes its own garment's tint. The player's parka is the parka's colour even over a
        /// mail shirt, where the body's own tint is the mail's; a raider's parka is the raider's band colour.</summary>
        [Test]
        public void A_shell_takes_its_own_garments_tint()
        {
            Assert.IsTrue(DefColors.TryPalette("wattle", out Color wattle));
            Assert.IsTrue(DefColors.TryPalette("hide", out Color hide));
            Assert.AreEqual(new Vector4(wattle.r, wattle.g, wattle.b, 1f),
                PawnMarks.ShellTint(PawnMarks.PlayerFaction, "Apparel_Parka"));
            Assert.AreEqual(new Vector4(hide.r, hide.g, hide.b, 1f),
                PawnMarks.ShellTint(PawnMarks.PlayerFaction, "Apparel_TribalRobe"));

            string[] parkaOverMail = { "Apparel_ChainShirt", "Apparel_Parka" };
            Assert.AreNotEqual(PawnMarks.TunicTint(PawnMarks.PlayerFaction, parkaOverMail),
                PawnMarks.ShellTint(PawnMarks.PlayerFaction, "Apparel_Parka"),
                "The body under the parka is the mail's colour; the parka is its own.");

            const string raiders = "TribalCivilization";
            Vector4 band = PawnMarks.TunicTint(raiders, new[] { "Apparel_Parka" });
            Assert.AreEqual(1f, band.w, "A raider is always tinted.");
            Assert.AreEqual(band, PawnMarks.ShellTint(raiders, "Apparel_Parka"));
            Assert.AreEqual(band, PawnMarks.ShellTint(raiders, "Apparel_TribalRobe"), "One band, one colour.");
            Assert.AreEqual(Vector4.zero, PawnMarks.ShellTint(PawnMarks.PlayerFaction, "Apparel_Shirt"));
        }
    }
}
