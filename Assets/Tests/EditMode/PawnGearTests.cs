using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// What a pawn holds and wears (<see cref="PawnGear"/>): the sidecars read as the Model lane wrote them, the
    /// grip landing in the hand, a shell on its socket, and which gear is drawn at all.
    /// </summary>
    public sealed class PawnGearTests
    {
        private const string Musket = "{ \"model\": \"Gun_Musket_a\", \"space\": \"model\", \"socket\": \"hand_r\", "
            + "\"grip\": [0.24115, 0.03, 0.06321], \"forward\": [-0.93969, 0.0, -0.34202], \"up\": [0.34202, 0.0, -0.93969] }";

        private const string Helmet = "{ \"model\": \"Apparel_SimpleHelmet_a\", \"space\": \"model\", \"socket\": \"head\", "
            + "\"offset\": [0.0, -0.085, 0.0] }";

        private const string Body = "{ \"model\": \"Human_c\", \"space\": \"model\", \"sockets\": {\n"
            + "  \"hand_r\": { \"position\": [-0.224, 0.304, -0.085], \"rotation\": [0.0, 0.0, 0.0, 1.0], \"scale\": [1.0, 1.0, 1.0] },\n"
            + "  \"torso\": { \"position\": [0.0, 0.5, -0.01], \"rotation\": [0.0, 0.0, 0.0, 1.0], \"scale\": [1.12, 0.95, 1.12] } } }";

        [Test]
        public void TheSidecarsReadAsWritten()
        {
            PawnGear.Attach musket = PawnGear.ParseAttach(Musket);
            Assert.IsTrue(musket.Held);
            Assert.AreEqual("hand_r", musket.Socket);
            AssertNear(new Vector3(0.24115f, 0.03f, 0.06321f), musket.Grip.GetColumn(3));
            AssertNear(new Vector3(-0.93969f, 0f, -0.34202f), musket.Grip.MultiplyVector(Vector3.forward));
            AssertNear(new Vector3(0.34202f, 0f, -0.93969f), musket.Grip.MultiplyVector(Vector3.up));

            PawnGear.Attach helmet = PawnGear.ParseAttach(Helmet);
            Assert.IsFalse(helmet.Held);
            Assert.AreEqual("head", helmet.Socket);
            AssertNear(new Vector3(0f, -0.085f, 0f), helmet.Offset);

            Dictionary<string, Matrix4x4> sockets = PawnGear.ParseSockets(Body);
            CollectionAssert.AreEquivalent(new[] { "hand_r", "torso" }, sockets.Keys);
            AssertNear(new Vector3(-0.224f, 0.304f, -0.085f), sockets["hand_r"].GetColumn(3));
            AssertNear(new Vector3(1.12f, 0.95f, 1.12f), sockets["torso"].lossyScale);

            Assert.IsNull(PawnGear.ParseAttach("{ \"model\": \"X\" }"), "No socket, nothing to place.");
        }

        [TestCase("Gun_Musket")]
        [TestCase("MeleeWeapon_LongSword")]
        [TestCase("MeleeWeapon_Knife")]
        public void TheGripLandsInTheHandAndTheWeaponPointsAhead(string weapon)
        {
            PawnGear.Attach musket = PawnGear.ParseAttach(Musket);
            Matrix4x4 hand = PawnGear.ParseSockets(Body)["hand_r"];
            Matrix4x4 body = Matrix4x4.TRS(new Vector3(12.5f, 0f, 7.5f), Quaternion.Euler(0f, 90f, 0f), Vector3.one * 1.1f);
            Matrix4x4 local = PawnGear.WeaponLocal(hand, PawnGear.PoseFor(weapon), PawnGear.ScaleFor(weapon), musket.Grip);

            Vector3 grip = musket.Grip.GetColumn(3);
            AssertNear(body.MultiplyPoint3x4(hand.GetColumn(3)), (body * local).MultiplyPoint3x4(grip));

            // Ahead of the body (its front is -Z), never behind it, and never pointing up.
            Vector3 forward = local.MultiplyVector(musket.Grip.MultiplyVector(Vector3.forward)).normalized;
            Assert.Less(forward.z, -0.5f, $"{weapon} points {forward}");
            Assert.LessOrEqual(forward.y, 1e-4f);
            Vector3 top = local.MultiplyVector(musket.Grip.MultiplyVector(Vector3.up)).normalized;
            Assert.Greater(top.y, 0.5f, $"{weapon}'s top is {top}");
        }

        [Test]
        public void ASmallWeaponIsEnlargedAboutTheGrip()
        {
            Assert.AreEqual(1.4f, PawnGear.ScaleFor("MeleeWeapon_Knife"));
            Assert.AreEqual(1f, PawnGear.ScaleFor("Gun_Musket"));
            Assert.AreEqual(1f, PawnGear.ScaleFor(null));
        }

        [Test]
        public void AShellSitsOnItsSocketAtItsOffsetScaledToTheBuild()
        {
            Matrix4x4 torso = PawnGear.ParseSockets(Body)["torso"];
            Matrix4x4 local = PawnGear.ShellLocal(torso, new Vector3(0f, -0.2f, 0f));
            AssertNear(new Vector3(0f, 0.5f - 0.2f * 0.95f, -0.01f), local.GetColumn(3));
            AssertNear(new Vector3(1.12f, 0.95f, 1.12f), local.lossyScale);
        }

        [Test]
        public void GearWithArtAndASidecarIsDrawnAndTheRestIsNot()
        {
            VisualRegistry.EnsureLoaded();
            GameObject musket = PawnGear.WeaponModel("Gun_Musket");
            Assert.IsNotNull(musket, "The musket has art and a grip.");
            Assert.AreEqual("Gun_Musket_a", musket.name, "A held weapon is its _a model.");
            Assert.IsNull(PawnGear.WeaponModel(null));
            Assert.IsNull(PawnGear.WeaponModel("Gun_NoSuchThing"));

            GameObject plate = PawnGear.ShellModel("Apparel_PlateArmor", 7);
            Assert.IsNotNull(plate);
            StringAssert.StartsWith("Apparel_PlateArmor_", plate.name);
            Assert.AreEqual(VisualRegistry.Resolve("Apparel_PlateArmor", 7).name, plate.name, "The variant is the pawn's, by its id.");
            Assert.IsNull(PawnGear.ShellModel("Apparel_Shirt", 7), "An outfit is a tint on the body, not a shell.");
            Assert.IsNull(PawnGear.ShellModel("Gun_Musket", 7), "A weapon is not worn.");
            Assert.IsNull(PawnGear.WeaponModel("Apparel_PlateArmor"), "Armour is not held.");

            foreach (string body in new[] { "Human_a", "Human_b", "Human_c", "Human_d" })
            {
                IReadOnlyDictionary<string, Matrix4x4> sockets = PawnGear.SocketsFor(body);
                Assert.IsNotNull(sockets, body);
                foreach (string socket in new[] { "hand_r", "hand_l", "back", "head", "torso" })
                {
                    Assert.IsTrue(sockets.ContainsKey(socket), $"{body} has no {socket}");
                }
            }
            Assert.IsNull(PawnGear.SocketsFor("Muffalo_a"), "A body with no sockets wears nothing.");
        }

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.Less((expected - actual).magnitude, 1e-4f, $"expected {expected}, got {actual}");
        }
    }
}
