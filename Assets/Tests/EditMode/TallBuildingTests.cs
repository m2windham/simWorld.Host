using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Public buildings and dense homes on the street: each roofed the way real towns of its age roofed such a building
    /// (<see cref="BuildingRoofs"/>), and standing as many floors high as its plan says (<see cref="Storeys"/>): walls
    /// stacked floor on floor with no gap, the roof lifted onto them, the kit's pieces on the roof that is drawn.
    /// Pure placement, so no art or map is needed.
    /// </summary>
    public sealed class TallBuildingTests
    {
        // MapRenderer's cutaway numbers (CutawayDepth, CutawayHalfWidth), which it passes to Storeys.Cut.
        private const float Depth = 3f;
        private const float HalfWidth = 2f;

        private static int Style(string dwelling) => RoofBlocks.StyleFor(dwelling);

        private static RoofBlocks.Block Block(int minX, int minZ, int maxX, int maxZ, int sizeX = 30)
        {
            var cells = new int[sizeX * sizeX];
            for (int i = 0; i < cells.Length; i++) cells[i] = -1;
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    cells[z * sizeX + x] = 0;
            return RoofBlocks.Find(sizeX, sizeX, cells, new[] { false })[0];
        }

        private static BuildingKit.Site Site(string family, string era, int storeys = 1) =>
            new BuildingKit.Site(1, family, era, storeys, BuildingKit.Facing.North, 10, 20, 11, 9, true, true,
                new[] { new Vector2Int(15, 20) });

        // ---- roofs: by age and family ----

        [Test]
        public void Only_the_humble_buildings_of_the_first_ages_are_thatched()
        {
            foreach (string family in new[] { "Forge", "Workshop", "Care", "Market", "Money", "Learning", "Hall", "Faith" })
            {
                foreach (string era in new[] { "SticksAndStones", "Agrarian" })
                    Assert.AreEqual(HouseKit.Covering.Thatch, HouseKit.CoveringFor(BuildingRoofs.ForPublic(family, era), false), $"{family} {era}");
                foreach (string era in new[] { "Classical", "Medieval", "Industrial", "Information", "Exotic" })
                    Assert.AreNotEqual(HouseKit.Covering.Thatch, HouseKit.CoveringFor(BuildingRoofs.ForPublic(family, era), false), $"{family} {era}");
            }
            foreach (string family in new[] { "Forge", "Workshop", "Learning", "Hall" })
                Assert.AreEqual(0, BuildingRoofs.ForPublic(family, "Bronze"), $"a Bronze Age {family} is thatched");
            Assert.AreEqual(0, BuildingRoofs.ForPublic("Hall", null), "an era the host does not know keeps the plain roof");
        }

        [Test]
        public void A_temple_and_every_classical_building_is_tiled_the_middle_ages_slated_and_the_modern_town_flat()
        {
            Assert.AreEqual(HouseKit.Covering.Tile, HouseKit.CoveringFor(BuildingRoofs.ForPublic("Faith", "Bronze"), false), "the Bronze Age temple");
            foreach (string family in new[] { "Care", "Market", "Learning", "Hall" })
                Assert.AreEqual(HouseKit.Covering.Tile, HouseKit.CoveringFor(BuildingRoofs.ForPublic(family, "Classical"), false), family);
            foreach (string family in new[] { "Forge", "Care", "Money", "Learning", "Hall", "Faith", "Workshop" })
            {
                Assert.AreEqual(HouseKit.Covering.Slate, HouseKit.CoveringFor(BuildingRoofs.ForPublic(family, "Medieval"), false), family);
                Assert.AreEqual(HouseKit.Covering.Slate, HouseKit.CoveringFor(BuildingRoofs.ForPublic(family, "Industrial"), false), family);
                int flat = BuildingRoofs.ForPublic(family, "Information");
                Assert.AreEqual(RoofBlocks.RoofShape.Flat, RoofBlocks.Styles[flat].Shape, family);
            }
            Assert.Greater(RoofBlocks.Styles[BuildingRoofs.ForPublic("Faith", "Medieval")].Pitch,
                RoofBlocks.Styles[BuildingRoofs.ForPublic("Faith", "Classical")].Pitch, "a church's roof is steeper than a temple's");
        }

        [Test]
        public void A_dense_home_wears_its_ages_house_roof_and_an_apartment_block_is_flat()
        {
            Assert.AreEqual(Style("House_Chalco"), BuildingRoofs.ForDwelling("Home_RowBronze", "Bronze"));
            Assert.AreEqual(Style("House_Medieval"), BuildingRoofs.ForDwelling("Home_ShopHouse", "Medieval"));
            Assert.AreEqual(Style("House_Industrial"), BuildingRoofs.ForDwelling("Home_Terrace", "Industrial"));
            Assert.AreEqual(Style("House_Industrial"), BuildingRoofs.ForDwelling("Home_TenementMid", "Industrial"));
            Assert.AreEqual(RoofBlocks.RoofShape.Flat, RoofBlocks.Styles[BuildingRoofs.ForDwelling("Home_ApartmentDoor", "Information")].Shape);
            foreach (string house in new[] { "House_Paleo", "House_Classical", "House_Industrial", "House_Information" })
                Assert.AreEqual(Style(house), BuildingRoofs.ForDwelling(house, "Medieval"), $"{house} keeps its own roof");
            Assert.AreEqual(0, BuildingRoofs.ForDwelling("House_Neo", "Agrarian"), "a longhouse keeps its earth roof");
        }

        [Test]
        public void A_public_roof_has_no_house_chimney_and_a_stone_gable()
        {
            RoofBlocks.Block b = Block(4, 5, 10, 9);
            int style = BuildingRoofs.ForPublic("Hall", "Medieval");
            var church = new[] { new RoofBlocks.Plot(4, 5, 7, 5, false, style, 1, isPublic: true) };
            var placed = new List<HouseKit.Placed>();
            HouseKit.PlaceRoof(b, RoofBlocks.FormOf(b, false, church), style, false, placed, isPublic: true);
            Assert.AreEqual(0, placed.Count(p => p.Key == HouseKit.Chimney), "the building kit's stacks, not a cottage chimney");
            Assert.AreEqual(2, placed.Count(p => p.Key == HouseKit.GableStone));
            Assert.AreEqual(0, placed.Count(p => p.Key == HouseKit.GableDaub));
            Assert.Greater(placed.Count(p => p.Key == HouseKit.SlateSlope), 0);

            var house = new List<HouseKit.Placed>();
            HouseKit.PlaceRoof(b, RoofBlocks.FormOf(b, false, church), style, false, house);
            Assert.AreEqual(1, house.Count(p => p.Key == HouseKit.Chimney), "a medieval house keeps its chimney");

            var walls = new List<HouseKit.Placed>();
            HouseKit.PlaceWalls(church[0], walls);
            Assert.IsEmpty(walls, "no cottage windows on a public building");
        }

        [Test]
        public void The_kit_reads_the_roof_the_map_draws_over_a_public_building()
        {
            foreach ((string family, string era, int storeys) in new[] { ("Hall", "Medieval", 2), ("Faith", "Bronze", 1), ("Hall", "Information", 3) })
            {
                BuildingKit.Site s = Site(family, era, storeys);
                RoofBlocks.Block b = Block(s.MinX, s.MinZ, s.MinX + s.SizeX - 1, s.MinZ + s.SizeZ - 1);
                RoofBlocks.Form drawn = RoofBlocks.FormOf(b, false, new[] { BuildingRoofs.PlotOf(s) });
                BuildingKit.Roof roof = BuildingKit.RoofOver(s, Storeys.EaveFor(storeys));
                Assert.AreEqual(drawn.Eave, Storeys.EaveFor(storeys), 1e-4f, $"{family} {era}");
                Assert.AreEqual(drawn.Eave + drawn.Rise, roof.Top, 1e-4f, $"{family} {era}: the ridge the kit sets pieces on");
                var p = new Vector3(s.MinX + 2.5f, 0f, s.MinZ + 1.5f);
                Assert.AreEqual(RoofBlocks.TopAt(b, drawn, p.x, p.z), roof.TopAt(p), 1e-4f, $"{family} {era}");
            }
        }

        // ---- storeys: walls and roofs raised ----

        [Test]
        public void The_eaves_rise_one_step_a_floor_and_plans_are_held_to_sane_heights()
        {
            Assert.AreEqual(RoofBlocks.EaveHeight, Storeys.EaveFor(1), 1e-6f);
            Assert.AreEqual(RoofBlocks.EaveHeight + 3f * Storeys.Step, Storeys.EaveFor(4), 1e-5f);
            Assert.AreEqual(1, Storeys.Clamp(0));
            Assert.AreEqual(Storeys.Most, Storeys.Clamp(99));
            Assert.AreEqual(1, new RoofBlocks.Plot(0, 0, 3, 3, false, 0, storeys: 0).Storeys);
        }

        [Test]
        public void A_roof_over_a_tall_plot_sits_on_its_top_floor_with_the_same_pitch()
        {
            RoofBlocks.Block b = Block(4, 5, 10, 9);
            int style = Style("House_Industrial");
            var low = new[] { new RoofBlocks.Plot(4, 5, 7, 5, false, style) };
            var tenement = new[] { new RoofBlocks.Plot(4, 5, 7, 5, false, style, storeys: 4) };
            RoofBlocks.Form a = RoofBlocks.FormOf(b, false, low), f = RoofBlocks.FormOf(b, false, tenement);
            Assert.AreEqual(Storeys.EaveFor(4), f.Eave, 1e-5f);
            Assert.AreEqual(a.Rise, f.Rise, 1e-6f);
            Assert.AreEqual(RoofBlocks.TopAt(b, a, 7.5f, 7.5f) + 3f * Storeys.Step, RoofBlocks.TopAt(b, f, 7.5f, 7.5f), 1e-4f);
            Assert.AreEqual(RoofBlocks.EarthEaveHeight, RoofBlocks.FormOf(b, true, tenement).Eave, 1e-6f, "an earth roof stays on the ground");

            RoofBlocks.Block plain = Block(20, 20, 24, 23);
            Assert.AreEqual(RoofBlocks.EaveHeight, RoofBlocks.FormOf(plain, false, tenement).Eave, 1e-6f, "no plot over it, one floor");
        }

        [Test]
        public void Wall_floors_stack_with_no_gap_and_end_as_far_under_the_eaves_as_a_cottage_wall()
        {
            foreach (float top in new[] { 0.888f, 1.03f, 1.0f })
            {
                Matrix4x4 ground = Matrix4x4.TRS(new Vector3(7.5f, 0f, 3.5f), new Quaternion(0f, 0.70710678f, 0f, 0.70710678f), Vector3.one);
                var floors = new List<Matrix4x4>();
                Storeys.AddFloors(ground, top, 4, floors);
                Assert.AreEqual(3, floors.Count);
                float below = top;
                for (int k = 0; k < floors.Count; k++)
                {
                    Vector3 foot = floors[k].MultiplyPoint3x4(Vector3.zero);
                    Vector3 head = floors[k].MultiplyPoint3x4(new Vector3(0f, top, 0f));
                    Assert.AreEqual(below, foot.y, 1e-4f, $"floor {k + 1} of a {top} wall starts where the one below ends");
                    Assert.AreEqual(7.5f, foot.x, 1e-4f);
                    Assert.AreEqual(3.5f, foot.z, 1e-4f);
                    Assert.AreEqual(Storeys.Step, head.y - foot.y, 1e-4f, "one step a floor");
                    below = head.y;
                }
                Assert.AreEqual(Storeys.WallTop(top, 4), below, 1e-4f);
                Assert.AreEqual(RoofBlocks.EaveHeight - top, Storeys.EaveFor(4) - below, 1e-4f, "the same gap under the eaves");
            }
            var none = new List<Matrix4x4>();
            Storeys.AddFloors(Matrix4x4.identity, 1f, 1, none);
            Assert.IsEmpty(none, "a one-floor wall is the ground floor alone");
        }

        [Test]
        public void A_cell_has_the_floors_of_the_tallest_plot_over_it()
        {
            var plots = new[]
            {
                new RoofBlocks.Plot(0, 0, 5, 4, false, 0),
                new RoofBlocks.Plot(4, 0, 5, 4, false, 0, storeys: 4),
                new RoofBlocks.Plot(8, 0, 5, 4, false, 0, storeys: 2),
            };
            Assert.AreEqual(1, Storeys.At(plots, 1, 1));
            Assert.AreEqual(4, Storeys.At(plots, 4, 2), "a shared wall stands to the taller side");
            Assert.AreEqual(4, Storeys.At(plots, 8, 2));
            Assert.AreEqual(2, Storeys.At(plots, 9, 3));
            Assert.AreEqual(1, Storeys.At(plots, 20, 20));
            Assert.AreEqual(1, Storeys.At(null, 4, 2));

            string key = Storeys.KeyOf(plots);
            Assert.AreEqual(key, Storeys.KeyOf(plots.Concat(new[] { new RoofBlocks.Plot(30, 30, 3, 3, false, 5) }).ToArray()),
                "a one-floor plot draws no wall again");
            Assert.AreNotEqual(key, Storeys.KeyOf(new[] { plots[0], plots[1], new RoofBlocks.Plot(8, 0, 5, 4, false, 0, storeys: 3) }));
            Assert.AreEqual("", Storeys.KeyOf(new[] { plots[0] }));
        }

        [Test]
        public void Only_built_walls_stack_and_a_door_keeps_its_own_height()
        {
            Assert.IsTrue(Storeys.IsWall("Wall"));
            Assert.IsTrue(Storeys.IsWall("WallGranite"));
            Assert.IsFalse(Storeys.IsWall("Frame_Wall"));
            Assert.IsFalse(Storeys.IsWall("Blueprint_Wall"));
            Assert.IsFalse(Storeys.IsWall(null));
            Assert.IsTrue(Storeys.IsDoor("Door"));
            Assert.IsFalse(Storeys.IsWall("Door"));
        }

        [Test]
        public void The_cutaway_lowers_the_ground_floor_and_takes_away_the_floors_above_reaching_further_back()
        {
            var focus = new Vector2Int(10, 10);
            Matrix4x4 squash = Matrix4x4.Scale(new Vector3(1f, 0.15f, 1f));
            Matrix4x4 near = Matrix4x4.Translate(new Vector3(9.5f, 0f, 9.5f)); // one cell toward the camera
            Matrix4x4 cut = Storeys.Cut(near, focus, squash, Depth, HalfWidth);
            Assert.AreEqual((squash * near).GetColumn(1), cut.GetColumn(1), "the ground floor is lowered to a stub, as before");

            Matrix4x4 up = Storeys.Floor(near, 1f, 2);
            Assert.Less(Storeys.Cut(up, focus, squash, Depth, HalfWidth).MultiplyPoint3x4(Vector3.zero).y, -10f, "an upper floor in front goes");

            Matrix4x4 behind = Storeys.Floor(Matrix4x4.Translate(new Vector3(11.5f, 0f, 11.5f)), 1f, 2);
            Assert.AreEqual(behind.GetColumn(3), Storeys.Cut(behind, focus, squash, Depth, HalfWidth).GetColumn(3), "behind the cell it stays");

            // Five cells in front along the view: past the ground rule's reach, inside a fourth floor's.
            Matrix4x4 far = Matrix4x4.Translate(new Vector3(10.5f - 3.6f, 0f, 10.5f - 3.6f));
            Assert.AreEqual(far.GetColumn(1), Storeys.Cut(far, focus, squash, Depth, HalfWidth).GetColumn(1), "the ground floor there stands");
            Matrix4x4 farUp = Storeys.Floor(far, 1f, 3);
            Assert.Less(Storeys.Cut(farUp, focus, squash, Depth, HalfWidth).MultiplyPoint3x4(Vector3.zero).y, -10f,
                "a tall wall further back would still hide the cell");
        }

        [Test]
        public void A_tenement_has_windows_on_every_floor_and_none_on_its_party_walls()
        {
            int style = Style("House_Industrial");
            var one = new RoofBlocks.Plot(4, 5, 6, 5, false, style);
            var tall = new RoofBlocks.Plot(4, 5, 6, 5, false, style, storeys: 4);
            var ground = new List<HouseKit.Placed>();
            var all = new List<HouseKit.Placed>();
            HouseKit.PlaceWalls(one, ground);
            HouseKit.PlaceWalls(tall, all);
            Assert.AreEqual(4 * ground.Count, all.Count);
            foreach (HouseKit.Placed w in all)
            {
                float y = w.Matrix.GetColumn(3).y;
                Assert.AreEqual(Mathf.RoundToInt(y / Storeys.Step) * Storeys.Step, y, 1e-4f, "on a floor");
            }

            // A row of three: the middle one shares both sides, the ends one each.
            var row = new[]
            {
                new RoofBlocks.Plot(0, 0, 5, 6, false, style, storeys: 4),
                new RoofBlocks.Plot(4, 0, 5, 6, false, style, storeys: 4),
                new RoofBlocks.Plot(8, 0, 5, 6, false, style, storeys: 4),
            };
            Assert.IsFalse(HouseKit.SharesSide(row[0], row, true));
            Assert.IsTrue(HouseKit.SharesSide(row[0], row, false));
            Assert.IsTrue(HouseKit.SharesSide(row[1], row, true));
            Assert.IsTrue(HouseKit.SharesSide(row[1], row, false));
            Assert.IsTrue(HouseKit.SharesSide(row[2], row, true));
            Assert.IsFalse(HouseKit.SharesSide(row[2], row, false));
            var apart = new[] { row[0], new RoofBlocks.Plot(7, 0, 5, 6, false, style) };
            Assert.IsFalse(HouseKit.SharesSide(row[0], apart, false), "a gap of a cell is no party wall");

            var middle = new List<HouseKit.Placed>();
            HouseKit.PlaceWalls(row[1], middle, true, true);
            foreach (HouseKit.Placed w in middle)
            {
                Vector3 at = w.Matrix.GetColumn(3);
                Assert.Greater(at.x, 4.5f, "none on the low party wall");
                Assert.Less(at.x, 8.5f, "none on the high party wall");
            }
            Assert.Greater(middle.Count, 0, "the back still has its windows");
        }

        [Test]
        public void String_courses_sit_on_the_floor_lines_of_a_raised_public_building()
        {
            BuildingKit.Site s = Site("Hall", "Industrial", 2);
            var pieces = new List<BuildingKit.Piece>();
            BuildingKit.Place(s, Storeys.EaveFor(2), pieces);
            List<BuildingKit.Piece> bands = pieces.Where(p => p.Key == BuildingKit.StoreyBand).ToList();
            Assert.AreEqual(4, bands.Count, "one floor line round four walls");
            foreach (BuildingKit.Piece b in bands) Assert.AreEqual(Storeys.Step, b.Matrix.GetColumn(3).y, 1e-4f);
            BuildingKit.Piece clock = pieces.Single(p => p.Key == BuildingKit.ClockTower);
            Assert.AreEqual(BuildingKit.RoofOver(s, Storeys.EaveFor(2)).Top - BuildingKit.ClockTowerSink, clock.Matrix.GetColumn(3).y, 1e-4f,
                "the clock tower stands on the raised ridge");
        }
    }
}
