using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The public buildings' kit (<see cref="BuildingKit"/>) dresses a finished public building by its family and the
    /// age of its plan. These pin where a piece lands without any art or map: on the right wall's outer face, facing out,
    /// never mirrored, never in a doorway or on a corner, the way the building faces; and only what real buildings of
    /// that age showed the street.
    /// </summary>
    public sealed class BuildingKitTests
    {
        private const float Wall = RoofBlocks.EaveHeight;

        /// <summary>A site like the core's plans: <paramref name="width"/> along the front, <paramref name="depth"/> deep,
        /// laid at (10, 20), with doors at front columns <paramref name="doors"/> (none: the map showed none).</summary>
        private static BuildingKit.Site Site(string family, string era, int width, int depth, BuildingKit.Facing facing,
            int storeys = 1, bool complete = true, bool roofed = true, int[] doors = null)
        {
            bool turned = facing == BuildingKit.Facing.East || facing == BuildingKit.Facing.West;
            var probe = new BuildingKit.Site(1, family, era, storeys, facing, 10, 20, turned ? depth : width, turned ? width : depth, complete, roofed);
            List<Vector2Int> cells = (doors ?? new int[0]).Select(i => probe.CellAt(i, 0)).ToList();
            return new BuildingKit.Site(1, family, era, storeys, facing, 10, 20, probe.SizeX, probe.SizeZ, complete, roofed, cells);
        }

        private static List<BuildingKit.Piece> Place(BuildingKit.Site s, float wallTop = Wall)
        {
            var into = new List<BuildingKit.Piece>();
            BuildingKit.Place(s, wallTop, into);
            return into;
        }

        private static int Count(List<BuildingKit.Piece> pieces, string key) => pieces.Count(p => p.Key == key);

        private static Vector3 At(BuildingKit.Piece p) => p.Matrix.GetColumn(3);

        private static IEnumerable<BuildingKit.Facing> Facings =>
            new[] { BuildingKit.Facing.North, BuildingKit.Facing.East, BuildingKit.Facing.South, BuildingKit.Facing.West };

        [Test]
        public void The_plan_cell_mapping_is_the_cores_own()
        {
            // PublicBuilding.CellAt: North (0,0) at the low corner; South turned half round; East's front on the west edge.
            var n = new BuildingKit.Site(1, "Forge", "Bronze", 1, BuildingKit.Facing.North, 10, 20, 5, 4, true, true);
            Assert.AreEqual(new Vector2Int(10, 20), n.CellAt(0, 0));
            Assert.AreEqual(new Vector2Int(14, 23), n.CellAt(4, 3));
            var s = new BuildingKit.Site(1, "Forge", "Bronze", 1, BuildingKit.Facing.South, 10, 20, 5, 4, true, true);
            Assert.AreEqual(new Vector2Int(14, 23), s.CellAt(0, 0));
            var e = new BuildingKit.Site(1, "Forge", "Bronze", 1, BuildingKit.Facing.East, 10, 20, 4, 5, true, true);
            Assert.AreEqual(new Vector2Int(10, 24), e.CellAt(0, 0), "East: the front on the west edge, i running south");
            Assert.AreEqual(new Vector2Int(13, 20), e.CellAt(4, 3));
            var w = new BuildingKit.Site(1, "Forge", "Bronze", 1, BuildingKit.Facing.West, 10, 20, 4, 5, true, true);
            Assert.AreEqual(new Vector2Int(13, 20), w.CellAt(0, 0), "West: the front on the east edge");
            Assert.AreEqual(5, e.Width);
            Assert.AreEqual(4, e.Depth);
        }

        /// <summary>The core's plans as their layouts draw them (<c>Data/Core/Defs/BuildingPlanDefs</c>, 2026-12-31): name,
        /// family, era, width along the front, depth, storeys, and the front columns that are doors. A copy, so this
        /// test pins the kit against the buildings that exist; a new plan is covered by the family and era rules.</summary>
        private static readonly (string plan, string family, string era, int width, int depth, int storeys, int[] doors)[] Plans =
        {
            ("Plan_HealingHouse", "Care", "Classical", 6, 6, 1, new[] { 2 }),
            ("Plan_Hospital", "Care", "Medieval", 13, 6, 1, new[] { 6 }),
            ("Plan_GeneralHospital", "Care", "Industrial", 17, 7, 1, new[] { 8 }),
            ("Plan_Shrine", "Faith", "Agrarian", 5, 4, 1, new[] { 2 }),
            ("Plan_Temple", "Faith", "Bronze", 7, 9, 1, new[] { 3 }),
            ("Plan_GreatTemple", "Faith", "Medieval", 9, 15, 3, new[] { 3, 4, 5 }),
            ("Plan_SmithsWorkshop", "Forge", "Bronze", 5, 4, 1, new[] { 2 }),
            ("Plan_GuildWorkshop", "Forge", "Medieval", 7, 5, 1, new[] { 3 }),
            ("Plan_Ironworks", "Forge", "Industrial", 11, 7, 2, new[] { 5 }),
            ("Plan_ChiefsHall", "Hall", "Bronze", 11, 7, 1, new[] { 5 }),
            ("Plan_ForumHall", "Hall", "Classical", 13, 9, 2, new[] { 4, 8 }),
            ("Plan_Guildhall", "Hall", "Medieval", 11, 9, 2, new[] { 5 }),
            ("Plan_TownHall", "Hall", "Industrial", 13, 11, 2, new[] { 6 }),
            ("Plan_CivicCentre", "Hall", "Information", 13, 11, 3, new[] { 5, 7 }),
            ("Plan_ScribesSchool", "Learning", "Bronze", 6, 6, 1, new[] { 2 }),
            ("Plan_Library", "Learning", "Classical", 9, 7, 1, new[] { 4 }),
            ("Plan_GrammarSchool", "Learning", "Medieval", 11, 7, 1, new[] { 5 }),
            ("Plan_Schoolhouse", "Learning", "Industrial", 13, 8, 1, new[] { 6 }),
            ("Plan_School", "Learning", "Information", 17, 9, 2, new[] { 8 }),
            ("Plan_MarketPlace", "Market", "Bronze", 13, 10, 1, new[] { 5, 6, 7 }),
            ("Plan_MarketHall", "Market", "Classical", 15, 10, 1, new[] { 5, 9 }),
            ("Plan_CountingHouse", "Money", "Medieval", 9, 8, 1, new[] { 4 }),
            ("Plan_Bank", "Money", "Industrial", 13, 10, 2, new[] { 6 }),
            ("Plan_CraftWorkshop", "Workshop", "Bronze", 7, 5, 1, new[] { 3 }),
            ("Plan_GuildCraftWorkshop", "Workshop", "Medieval", 9, 7, 2, new[] { 4 }),
            ("Plan_Factory", "Workshop", "Industrial", 13, 8, 2, new[] { 6 }),
        };

        [Test]
        public void Every_plan_but_the_shrine_is_dressed_and_every_piece_is_a_proper_turn()
        {
            foreach (var plan in Plans)
            {
                foreach (BuildingKit.Facing f in Facings)
                {
                    bool open = plan.plan == "Plan_MarketPlace"; // painted no-roof by the core
                    List<BuildingKit.Piece> pieces = Place(Site(plan.family, plan.era, plan.width, plan.depth, f, plan.storeys, roofed: !open, doors: plan.doors));
                    foreach (BuildingKit.Piece p in pieces)
                    {
                        Assert.Greater(p.Matrix.determinant, 0f, $"{plan.plan} {f}: {p.Key} is mirrored");
                        CollectionAssert.Contains(BuildingKit.Pieces, p.Key, "a placed piece the layer would never load");
                    }
                    if (plan.plan == "Plan_Shrine") Assert.IsEmpty(pieces, "a village shrine is bare");
                    else Assert.IsNotEmpty(pieces, $"{plan.plan} {f}");
                }
            }
        }

        [Test]
        public void Nothing_is_laid_on_a_building_still_going_up_and_nothing_on_its_roof_without_one()
        {
            Assert.IsEmpty(Place(Site("Hall", "Industrial", 13, 11, BuildingKit.Facing.North, complete: false, doors: new[] { 6 })));
            List<BuildingKit.Piece> open = Place(Site("Forge", "Medieval", 7, 5, BuildingKit.Facing.North, roofed: false, doors: new[] { 3 }));
            Assert.IsNotEmpty(open, "the walls are dressed");
            Assert.IsFalse(open.Any(p => p.OnRoof), "no roof, no chimney");
        }

        [Test]
        public void Wall_pieces_sit_on_the_outer_face_of_the_wall_they_dress_facing_out()
        {
            foreach (BuildingKit.Facing f in Facings)
            {
                BuildingKit.Site s = Site("Money", "Medieval", 9, 8, f, doors: new[] { 4 });
                Vector3 outward = BuildingKit.Outward(f);
                foreach (BuildingKit.Piece p in Place(s))
                {
                    if (p.OnRoof) continue;
                    Vector3 z = p.Matrix.MultiplyVector(Vector3.forward).normalized;
                    Vector3 at = At(p);
                    Assert.AreEqual(0f, at.y, 1e-4f, $"{p.Key} stands on the ground");
                    // On the face: its offset from the building's centre along its own normal is half the span plus the face.
                    Vector3 mid = new Vector3(s.MinX + s.SizeX * 0.5f, 0f, s.MinZ + s.SizeZ * 0.5f);
                    float half = Mathf.Abs(z.x) > 0.5f ? s.SizeX * 0.5f : s.SizeZ * 0.5f;
                    Assert.AreEqual(half - 0.5f + HouseKit.WallFace, Vector3.Dot(at - mid, z), 1e-3f, $"{f} {p.Key} off its wall's face");
                    if (p.Key == BuildingKit.HeavyDoor) Assert.AreEqual(1f, Vector3.Dot(z, outward), 1e-4f, "the door is on the front");
                    if (p.Key == BuildingKit.BarredWindow) Assert.AreEqual(0f, Vector3.Dot(z, outward), 1e-4f, "windows down the sides");
                }
            }
        }

        [Test]
        public void No_window_or_sign_stands_in_a_doorway_or_on_a_corner()
        {
            foreach (BuildingKit.Facing f in Facings)
            {
                BuildingKit.Site s = Site("Learning", "Classical", 9, 7, f, doors: new[] { 4 });
                var corners = new[] { s.CellAt(0, 0), s.CellAt(s.Width - 1, 0), s.CellAt(0, s.Depth - 1), s.CellAt(s.Width - 1, s.Depth - 1) };
                foreach (BuildingKit.Piece p in Place(s))
                {
                    if (p.OnRoof) continue;
                    Vector3 z = p.Matrix.MultiplyVector(Vector3.forward).normalized;
                    Vector3 inCell = At(p) - z * HouseKit.WallFace;
                    var cell = new Vector2Int(Mathf.FloorToInt(inCell.x), Mathf.FloorToInt(inCell.z));
                    CollectionAssert.DoesNotContain(corners, cell, $"{f}: {p.Key} on a corner");
                    Assert.AreNotEqual(s.CellAt(4, 0), cell, $"{f}: {p.Key} in the doorway");
                }
            }
        }

        [Test]
        public void The_sign_hangs_beside_the_door_the_map_shows_and_beside_the_fronts_middle_when_it_shows_none()
        {
            BuildingKit.Site s = Site("Care", "Classical", 6, 6, BuildingKit.Facing.North, doors: new[] { 2 });
            Vector3 sign = At(Place(s).Single(p => p.Key == BuildingKit.SignHealer));
            Assert.AreEqual(s.CellAt(1, 0).x + 0.5f, sign.x, 1e-4f, "left of the door as you face it");
            Vector3 porch = At(Place(s).Single(p => p.Key == BuildingKit.Porch));
            Assert.AreEqual(s.CellAt(2, 0).x + 0.5f, porch.x, 1e-4f, "the porch over the door");

            BuildingKit.Site unknown = Site("Care", "Classical", 7, 6, BuildingKit.Facing.North);
            Vector3 p2 = At(Place(unknown).Single(p => p.Key == BuildingKit.Porch));
            Assert.AreEqual(unknown.CellAt(3, 0).x + 0.5f, p2.x, 1e-4f, "no door known: the front's middle");
        }

        [Test]
        public void A_forge_burns_stone_then_brick_and_works_in_the_open_until_the_works()
        {
            List<BuildingKit.Piece> bronze = Place(Site("Forge", "Bronze", 5, 4, BuildingKit.Facing.North, doors: new[] { 2 }));
            Assert.AreEqual(1, Count(bronze, BuildingKit.ForgeStackStone));
            Assert.AreEqual(1, Count(bronze, BuildingKit.ForgeFront));
            Assert.AreEqual(1, Count(bronze, BuildingKit.SignAnvil));
            Vector3 sign = At(bronze.Single(p => p.Key == BuildingKit.SignAnvil));
            Vector3 forge = At(bronze.Single(p => p.Key == BuildingKit.ForgeFront));
            Assert.AreNotEqual(sign.x, forge.x, "the sign and the forge on either side of the door");

            List<BuildingKit.Piece> works = Place(Site("Forge", "Industrial", 11, 7, BuildingKit.Facing.South, 2, doors: new[] { 5 }));
            Assert.AreEqual(1, Count(works, BuildingKit.ForgeStackBrick));
            Assert.AreEqual(1, Count(works, BuildingKit.WorksStack));
            Assert.AreEqual(0, Count(works, BuildingKit.ForgeStackStone));
            Assert.AreEqual(0, Count(works, BuildingKit.ForgeFront), "an ironworks has no forge on the street");
        }

        [Test]
        public void A_stack_rises_from_under_the_eaves_and_its_flue_clears_the_roof_where_it_stands()
        {
            foreach (BuildingKit.Facing f in Facings)
            {
                BuildingKit.Site s = Site("Forge", "Medieval", 7, 5, f, doors: new[] { 3 });
                BuildingKit.Roof roof = BuildingKit.RoofOver(s, Wall);
                BuildingKit.Piece stack = Place(s).Single(p => p.Key == BuildingKit.ForgeStackStone);
                Vector3 foot = At(stack);
                Vector3 flue = stack.Matrix.MultiplyPoint3x4(new Vector3(0f, BuildingKit.StackModelHeight, 0f));
                Assert.Less(foot.y, Wall, "rises out of the roof, not standing on it");
                Assert.AreEqual(roof.TopAt(foot) + BuildingKit.StackClearance, flue.y, 1e-3f, $"{f}");
                Assert.IsTrue(s.Contains(Mathf.FloorToInt(foot.x), Mathf.FloorToInt(foot.z)), "over the building");
            }
        }

        [Test]
        public void Markets_have_stalls_then_an_arcade_and_money_an_iron_door_then_a_portico()
        {
            List<BuildingKit.Piece> place = Place(Site("Market", "Bronze", 13, 10, BuildingKit.Facing.North, roofed: false, doors: new[] { 5, 6, 7 }));
            Assert.Greater(Count(place, BuildingKit.StallAwning), 0);
            Assert.AreEqual(0, Count(place, BuildingKit.ArcadeBay));
            List<BuildingKit.Piece> hall = Place(Site("Market", "Classical", 15, 10, BuildingKit.Facing.North, doors: new[] { 5, 9 }));
            Assert.AreEqual(13 - 2, Count(hall, BuildingKit.ArcadeBay), "a bay on every front cell but the corners and the two doors");

            List<BuildingKit.Piece> counting = Place(Site("Money", "Medieval", 9, 8, BuildingKit.Facing.North, doors: new[] { 4 }));
            Assert.AreEqual(1, Count(counting, BuildingKit.HeavyDoor));
            Assert.Greater(Count(counting, BuildingKit.BarredWindow), 0);
            Assert.AreEqual(0, Count(counting, BuildingKit.ColumnFront), "no portico before the Industrial bank");
            Assert.Greater(Count(Place(Site("Money", "Industrial", 13, 10, BuildingKit.Facing.North, 2, doors: new[] { 6 })), BuildingKit.ColumnFront), 0);
        }

        [Test]
        public void A_portico_is_centred_on_the_doors_and_every_door_stands_between_two_columns()
        {
            foreach (BuildingKit.Facing f in Facings)
            {
                BuildingKit.Site s = Site("Hall", "Industrial", 13, 11, f, 2, doors: new[] { 6 });
                Vector3 right = BuildingKit.Right(f);
                Vector3 door = BuildingKit.Centre(s, 6, 0);
                List<float> columns = Place(s).Where(p => p.Key == BuildingKit.ColumnFront)
                    .Select(p => Vector3.Dot(At(p) - door, right)).OrderBy(v => v).ToList();
                Assert.AreEqual(6, columns.Count, "two cells each side of the door: six columns");
                Assert.AreEqual(-columns[0], columns[columns.Count - 1], 1e-3f, "centred on the door");
                Assert.IsFalse(columns.Any(c => Mathf.Abs(c) < 0.49f), "no column in the doorway");
                foreach (float c in columns) Assert.AreEqual(0.5f, Mathf.Abs(c % 1f), 1e-3f, "columns on the lines between cells");
            }
        }

        [Test]
        public void Halls_have_steps_the_forum_and_town_hall_a_portico_and_a_clock_from_the_industrial_age()
        {
            List<BuildingKit.Piece> chief = Place(Site("Hall", "Bronze", 11, 7, BuildingKit.Facing.North, doors: new[] { 5 }));
            Assert.AreEqual(1, Count(chief, BuildingKit.Steps));
            Assert.AreEqual(0, Count(chief, BuildingKit.ColumnFront));
            Assert.AreEqual(0, Count(chief, BuildingKit.ClockTower));

            List<BuildingKit.Piece> forum = Place(Site("Hall", "Classical", 13, 9, BuildingKit.Facing.North, 2, doors: new[] { 4, 8 }));
            Assert.AreEqual(2, Count(forum, BuildingKit.Steps), "steps up to each door");
            Assert.Greater(Count(forum, BuildingKit.ColumnFront), 0);
            Assert.AreEqual(0, Count(forum, BuildingKit.ClockTower));

            Assert.AreEqual(0, Count(Place(Site("Hall", "Medieval", 11, 9, BuildingKit.Facing.North, 2, doors: new[] { 5 })), BuildingKit.ColumnFront),
                "a guildhall is timber and stone, no portico");
            foreach (string era in new[] { "Industrial", "Information" })
            {
                BuildingKit.Site s = Site("Hall", era, 13, 11, BuildingKit.Facing.North, 2, doors: new[] { 6 });
                BuildingKit.Piece clock = Place(s).Single(p => p.Key == BuildingKit.ClockTower);
                BuildingKit.Roof roof = BuildingKit.RoofOver(s, Wall);
                Assert.AreEqual(roof.Top - BuildingKit.ClockTowerSink, At(clock).y, 1e-4f, "sunk into the ridge");
                Assert.AreEqual(roof.V, roof.AlongX ? At(clock).z : At(clock).x, 1e-4f, "on the ridge line");
                Assert.AreEqual(BuildingKit.Centre(s, 6, 0).x, At(clock).x, 1e-4f, "over the entrance");
            }
        }

        [Test]
        public void A_clock_tower_over_a_ridge_running_front_to_back_stands_a_cell_in_from_the_front()
        {
            // 9 wide, 13 deep, facing North: the ridge runs along z, the front at minZ.
            BuildingKit.Site s = Site("Hall", "Industrial", 9, 13, BuildingKit.Facing.North, 2, doors: new[] { 4 });
            Vector3 clock = At(Place(s).Single(p => p.Key == BuildingKit.ClockTower));
            Assert.AreEqual(s.MinZ + 1f, clock.z, 1e-4f);
            Assert.AreEqual(s.MinX + 4.5f, clock.x, 1e-4f);
        }

        [Test]
        public void Schools_ring_a_bell_on_the_ridge_in_the_grammar_school_and_the_schoolhouse_only()
        {
            foreach ((string era, int bells) in new[] { ("Bronze", 0), ("Classical", 0), ("Medieval", 1), ("Industrial", 1), ("Information", 0) })
            {
                BuildingKit.Site s = Site("Learning", era, 11, 7, BuildingKit.Facing.West, doors: new[] { 5 });
                List<BuildingKit.Piece> pieces = Place(s);
                Assert.AreEqual(bells, Count(pieces, BuildingKit.BellCote), era);
                if (bells == 0) continue;
                BuildingKit.Roof roof = BuildingKit.RoofOver(s, Wall);
                Vector3 bell = At(pieces.Single(p => p.Key == BuildingKit.BellCote));
                Assert.AreEqual(roof.Top, bell.y, 1e-4f);
                Assert.AreEqual(roof.Mid, roof.U(bell), 1e-4f, "the middle of the ridge");
                Vector3 along = pieces.Single(p => p.Key == BuildingKit.BellCote).Matrix.MultiplyVector(Vector3.right);
                Assert.AreEqual(1f, Mathf.Abs(Vector3.Dot(along.normalized, roof.Along)), 1e-4f, "its opening faces along the ridge");
            }
            Assert.AreEqual(0, Count(Place(Site("Learning", "Bronze", 6, 6, BuildingKit.Facing.North, doors: new[] { 2 })), BuildingKit.TallWindow));
            Assert.Greater(Count(Place(Site("Learning", "Classical", 9, 7, BuildingKit.Facing.North, doors: new[] { 4 })), BuildingKit.TallWindow), 0);
        }

        [Test]
        public void Temples_carry_finials_and_the_great_church_a_corner_tower_whose_deck_clears_the_ridge()
        {
            Assert.AreEqual(0, Place(Site("Faith", "Agrarian", 5, 4, BuildingKit.Facing.North, doors: new[] { 2 })).Count, "a shrine, bare");
            Assert.AreEqual(2, Count(Place(Site("Faith", "Bronze", 7, 9, BuildingKit.Facing.North, doors: new[] { 3 })), BuildingKit.Finial));

            foreach (BuildingKit.Facing f in Facings)
            {
                BuildingKit.Site s = Site("Faith", "Medieval", 9, 15, f, 3, doors: new[] { 3, 4, 5 });
                List<BuildingKit.Piece> pieces = Place(s);
                BuildingKit.Piece tower = pieces.Single(p => p.Key == BuildingKit.TowerStone);
                BuildingKit.Piece spire = pieces.Single(p => p.Key == BuildingKit.Spire);
                Vector3 deck = tower.Matrix.MultiplyPoint3x4(new Vector3(0f, BuildingKit.TowerDeck, 0f));
                Assert.AreEqual(BuildingKit.RoofOver(s, Wall).Top + BuildingKit.TowerOverRidge, deck.y, 1e-3f, $"{f}");
                Assert.AreEqual(deck, At(spire), "the spire stands on the deck");
                Assert.AreEqual(BuildingKit.Centre(s, 0, 0), At(tower), "at the front corner, clear of the doors");
                Assert.AreEqual(0, Count(pieces, BuildingKit.Finial));
            }
        }

        [Test]
        public void Storey_bands_only_where_the_walls_reach()
        {
            BuildingKit.Site s = Site("Hall", "Medieval", 11, 9, BuildingKit.Facing.North, 3, doors: new[] { 5 });
            Assert.AreEqual(0, Count(Place(s), BuildingKit.StoreyBand), "walls drawn one storey high carry no band");
            List<BuildingKit.Piece> tall = Place(s, 3f * RoofBlocks.EaveHeight);
            Assert.AreEqual(2 * 4, Count(tall, BuildingKit.StoreyBand), "two floor lines round four walls");
            foreach (BuildingKit.Piece band in tall.Where(p => p.Key == BuildingKit.StoreyBand))
            {
                float y = At(band).y;
                Assert.IsTrue(Mathf.Approximately(y, RoofBlocks.EaveHeight) || Mathf.Approximately(y, 2f * RoofBlocks.EaveHeight), $"{y}");
                float length = band.Matrix.MultiplyVector(Vector3.right).magnitude;
                Vector3 z = band.Matrix.MultiplyVector(Vector3.forward);
                float face = Mathf.Abs(z.x) > 0.5f ? s.SizeZ : s.SizeX;
                Assert.AreEqual(face - 1f + 2f * HouseKit.WallFace, length, 1e-3f, "corner to corner");
            }
        }

        [Test]
        public void Facing_reads_the_cores_words_only()
        {
            Assert.IsTrue(BuildingKit.TryFacing("East", out BuildingKit.Facing f));
            Assert.AreEqual(BuildingKit.Facing.East, f);
            Assert.IsFalse(BuildingKit.TryFacing("", out _), "anything that is not a public building");
            Assert.IsFalse(BuildingKit.TryFacing("north", out _));
        }

        [Test]
        public void Every_piece_the_model_repository_builds_is_listed_once()
        {
            Assert.AreEqual(29, BuildingKit.Pieces.Length);
            Assert.AreEqual(BuildingKit.Pieces.Length, BuildingKit.Pieces.Distinct().Count());
            foreach (string piece in BuildingKit.Pieces) StringAssert.StartsWith("Kit_Bldg_", piece);
        }
    }
}
