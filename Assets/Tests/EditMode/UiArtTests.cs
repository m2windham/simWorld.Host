using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The 2D art arrives imported the way the code expects (sprites, slice borders, 200 ppu frames), every
    /// handle the panels will ask for has an icon, and <see cref="UiStyle.DecoratePanel"/> now draws with the
    /// tint sprites while keeping the colour the panel code sets. This assembly does not reference
    /// UnityEngine.UI, so the panel's <c>Image</c> is read by reflection.
    /// </summary>
    public sealed class UiArtTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [TestCase("Panel")]
        [TestCase("PanelInset")]
        [TestCase("Button_Normal")]
        [TestCase("Button_Hover")]
        [TestCase("Button_Pressed")]
        [TestCase("Button_Disabled")]
        [TestCase("Tab_Active")]
        [TestCase("Tab_Inactive")]
        [TestCase("Tooltip")]
        [TestCase("LetterCard")]
        [TestCase("HeaderBar")]
        [TestCase("Divider")]
        public void A_frame_is_a_200_ppu_sprite_with_slice_borders(string name)
        {
            Sprite sprite = UiArt.Frame(name);
            Assert.IsNotNull(sprite, $"UI/Frames/{name} should import as a sprite.");
            Assert.AreEqual(200f, sprite.pixelsPerUnit, "Frames are authored at 2x and drawn at reference size.");
            Assert.Greater(sprite.border.x + sprite.border.z, 0f, "slices.json should have given it left/right borders.");
        }

        [Test]
        public void The_tint_sprites_are_white_in_the_middle_so_image_colour_still_means_the_colour()
        {
            foreach (Sprite sprite in new[] { UiArt.TintTrim, UiArt.TintFill })
            {
                Assert.IsNotNull(sprite);
                Assert.AreEqual(new Vector4(8, 8, 8, 8), sprite.border);
            }
        }

        [Test]
        public void Every_alert_class_in_the_core_has_an_icon()
        {
            string[] alerts = typeof(SimWorld.Alerts.Alert).Assembly.GetTypes()
                .Where(t => !t.IsAbstract && typeof(SimWorld.Alerts.Alert).IsAssignableFrom(t))
                .Select(t => t.Name).ToArray();
            Assert.IsNotEmpty(alerts);
            foreach (string alert in alerts)
                Assert.IsNotNull(UiArt.Icon(UiArt.Alerts, alert), $"Icons/Alerts/{alert}.png is missing.");
        }

        [TestCase(UiArt.Eras, "SticksAndStones,Agrarian,Bronze,Classical,Medieval,Industrial,Information,Exotic")]
        [TestCase(UiArt.Letters, "ThreatBig,ThreatSmall,NegativeEvent,NeutralEvent,PositiveEvent,Death,EraReached,AcceptQuest,EndlessAgeOpened")]
        [TestCase(UiArt.Needs, "Food,Rest,Joy,Mood,Beauty,Comfort,Outdoors,RoomSize")]
        [TestCase(UiArt.Speed, "Pause,Speed1,Speed2,Speed3")]
        [TestCase(UiArt.Things, "WoodLog,BlocksSandstone,BlocksGranite,Steel,MealSimple,RawBerries,MedicineHerbal,Nutrition")]
        public void The_icon_sets_cover_their_handles(string folder, string handles)
        {
            foreach (string handle in handles.Split(','))
            {
                Sprite icon = UiArt.Icon(folder, handle);
                Assert.IsNotNull(icon, $"Icons/{folder}/{handle}.png is missing.");
                Assert.AreEqual(64f, icon.rect.width);
            }
        }

        [Test]
        public void A_missing_icon_is_null_not_an_error()
        {
            Assert.IsNull(UiArt.Icon(UiArt.Things, "NoSuchThing"));
            Assert.IsNull(UiArt.Icon(UiArt.Things, null));
        }

        [Test]
        public void A_decorated_panel_draws_both_images_sliced_in_the_colours_it_was_given()
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            _created.Add(go);
            RectTransform inner = UiStyle.DecoratePanel(go, UiStyle.Thatch, fitContent: false);

            // The theme's frame and page sprites (UiSprites, made in code), not the old tint art.
            AssertImage(go.GetComponent("Image"), (Sprite)go.GetComponent("Image").GetType().GetProperty("sprite").GetValue(go.GetComponent("Image")), UiStyle.Trim);
            AssertImage(inner.GetComponent("Image"), (Sprite)inner.GetComponent("Image").GetType().GetProperty("sprite").GetValue(inner.GetComponent("Image")), UiStyle.Thatch);
            Assert.IsNotNull(go.GetComponent("Image").GetType().GetProperty("sprite").GetValue(go.GetComponent("Image")), "The frame has a sprite.");
        }

        [TestCase(new string[0], GroundSplotch.EditorStrength)]
        [TestCase(new[] { "game.exe", "-ground-splotch" }, 1f)]
        [TestCase(new[] { "game.exe", "-ground-splotch", "0.6" }, 0.6f)]
        [TestCase(new[] { "game.exe", "-ground-splotch", "-verify" }, 1f)]
        public void The_ground_splotch_strength_comes_from_the_command_line(string[] args, float expected)
        {
            Assert.AreEqual(expected, GroundSplotch.StrengthFrom(args), 1e-6f);
        }

        [Test]
        public void The_ground_splotch_texture_imports_as_tiling_linear_data()
        {
            var tex = Resources.Load<Texture2D>("Terrain/GroundSplotch");
            Assert.IsNotNull(tex);
            Assert.AreEqual(TextureWrapMode.Repeat, tex.wrapMode);
            Assert.Greater(tex.mipmapCount, 1);
        }

        private static void AssertImage(Component image, Sprite sprite, Color colour)
        {
            Assert.IsNotNull(image);
            System.Type type = image.GetType();
            Assert.AreEqual(sprite, type.GetProperty("sprite").GetValue(image));
            Assert.AreEqual("Sliced", type.GetProperty("type").GetValue(image).ToString());
            Assert.AreEqual(colour, (Color)type.GetProperty("color").GetValue(image));
        }
    }
}
