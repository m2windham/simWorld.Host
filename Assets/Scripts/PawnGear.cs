using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// The gear a pawn wears and holds (graphics plan G2/G4), placed by the Model lane's sidecars beside the FBX
    /// in <c>Resources/Models</c> (<c>docs/era-gear-2026-11-24.md</c> in simWorld.Model):
    /// <list type="bullet">
    /// <item><c>&lt;Body&gt;.sockets.json</c>: where a body variant's hands, back, head and torso are, in its model
    /// space (front -Z, up +Y).</item>
    /// <item><c>&lt;Gear&gt;.attach.json</c>: for a held weapon, the socket, the grip and which way it points and
    /// which way is its top; for a worn shell, the socket and where the shell's origin goes in it.</item>
    /// </list>
    /// A weapon is <c>body * Socket(hand_r) * Pose * Grip^-1 * model</c>; a shell is
    /// <c>body * Socket * Translate(offset) * model</c>. Everything after <c>body</c> is fixed per pawn and gear, so
    /// <see cref="WeaponLocal"/> and <see cref="ShellLocal"/> are worked out once, when the gear changes, and a
    /// frame only multiplies by the body. Sidecars are read once each and kept, missing ones included.
    /// </summary>
    public static class PawnGear
    {
        public const string HandR = "hand_r";

        /// <summary>
        /// Points the weapon ahead of the pawn with its top up: <see cref="WeaponLocal"/> puts the grip at the
        /// origin, the weapon's forward on +Z and its top on +Y; the body faces -Z.
        /// </summary>
        public static readonly Quaternion Ahead = Quaternion.Euler(0f, 180f, 0f);

        /// <summary>How a weapon of <paramref name="weaponDefName"/> is held (plan G2): a blade angled down ahead
        /// of the body, anything else (a bow upright, a spear or a gun level) pointed straight ahead.</summary>
        public static Quaternion PoseFor(string weaponDefName)
        {
            switch (weaponDefName)
            {
                case "MeleeWeapon_Knife":
                case "MeleeWeapon_LongSword":
                case "MeleeWeapon_Club":
                    return Ahead * Quaternion.Euler(40f, 0f, 0f);
                default:
                    return Ahead;
            }
        }

        /// <summary>How much a weapon is enlarged in the hand so it reads at play zoom (plan G2's 1.3 to 1.6 for
        /// small weapons); 1 for the rest.</summary>
        public static float ScaleFor(string weaponDefName)
        {
            switch (weaponDefName)
            {
                case "MeleeWeapon_Knife":
                case "MeleeWeapon_Club":
                case "Gun_Revolver":
                    return 1.4f;
                default:
                    return 1f;
            }
        }

        /// <summary>A sidecar: a held weapon's grip frame, or a worn shell's offset, and the socket it goes on.</summary>
        public sealed class Attach
        {
            public Attach(string socket, bool held, Matrix4x4 grip, Vector3 offset)
            {
                Socket = socket;
                Held = held;
                Grip = grip;
                Offset = offset;
            }

            public string Socket { get; }

            /// <summary>True for a held weapon (it has a grip), false for a worn shell.</summary>
            public bool Held { get; }

            /// <summary>The grip's frame in the weapon's model space: at the grip, +Z its forward, +Y its top.</summary>
            public Matrix4x4 Grip { get; }

            /// <summary>A shell's origin in its socket's frame, before the socket's scale.</summary>
            public Vector3 Offset { get; }
        }

        [Serializable]
        private sealed class AttachJson
        {
            public string socket;
            public float[] grip;
            public float[] forward;
            public float[] up;
            public float[] offset;
        }

        /// <summary>Reads an <c>attach.json</c>; null when it names no socket or has neither a grip nor an offset.</summary>
        public static Attach ParseAttach(string json)
        {
            AttachJson a = JsonUtility.FromJson<AttachJson>(json);
            if (a == null || string.IsNullOrEmpty(a.socket)) return null;
            if (Is3(a.grip) && Is3(a.forward) && Is3(a.up))
            {
                Matrix4x4 grip = Matrix4x4.TRS(V(a.grip), Quaternion.LookRotation(V(a.forward), V(a.up)), Vector3.one);
                return new Attach(a.socket, true, grip, Vector3.zero);
            }
            return Is3(a.offset) ? new Attach(a.socket, false, Matrix4x4.identity, V(a.offset)) : null;
        }

        private static readonly Regex SocketPattern = new Regex(
            "\"(\\w+)\"\\s*:\\s*\\{\\s*\"position\"\\s*:\\s*\\[([^\\]]*)\\]\\s*,\\s*\"rotation\"\\s*:\\s*\\[([^\\]]*)\\]\\s*,\\s*\"scale\"\\s*:\\s*\\[([^\\]]*)\\]",
            RegexOptions.CultureInvariant);

        /// <summary>
        /// Reads a <c>sockets.json</c> into one TRS per socket name. <see cref="JsonUtility"/> reads no
        /// dictionaries, and the file is one fixed shape (position, rotation, scale per socket), so it is matched
        /// directly; a socket that does not parse is left out.
        /// </summary>
        public static Dictionary<string, Matrix4x4> ParseSockets(string json)
        {
            var sockets = new Dictionary<string, Matrix4x4>();
            foreach (Match m in SocketPattern.Matches(json))
            {
                float[] p = Numbers(m.Groups[2].Value), r = Numbers(m.Groups[3].Value), s = Numbers(m.Groups[4].Value);
                if (p == null || p.Length != 3 || r == null || r.Length != 4 || s == null || s.Length != 3) continue;
                sockets[m.Groups[1].Value] = Matrix4x4.TRS(V(p), new Quaternion(r[0], r[1], r[2], r[3]), V(s));
            }
            return sockets;
        }

        /// <summary>
        /// A weapon's place relative to the body, less the model's own matrix: <c>Socket * Pose(scale) * Grip^-1</c>.
        /// The grip lands on the socket, the weapon's forward along <paramref name="pose"/>'s +Z and its top along +Y.
        /// </summary>
        public static Matrix4x4 WeaponLocal(Matrix4x4 socket, Quaternion pose, float scale, Matrix4x4 grip) =>
            socket * Matrix4x4.TRS(Vector3.zero, pose, Vector3.one * scale) * grip.inverse;

        /// <summary>A shell's place relative to the body, less the model's own matrix: <c>Socket * Translate(offset)</c>.</summary>
        public static Matrix4x4 ShellLocal(Matrix4x4 socket, Vector3 offset) => socket * Matrix4x4.Translate(offset);

        private static readonly Dictionary<string, Attach> Attaches = new Dictionary<string, Attach>();
        private static readonly Dictionary<string, Dictionary<string, Matrix4x4>> Sockets =
            new Dictionary<string, Dictionary<string, Matrix4x4>>();

        /// <summary>
        /// Where an outfit's worn shell lives, apart from its defName's model in <c>Resources/Models</c>. A parka
        /// lying in a stockpile is folded and one on a back is not, so the two are separate models: the folded one
        /// is the item (<see cref="VisualRegistry"/>), the worn one is <c>Worn/&lt;defName&gt;_Worn_&lt;v&gt;</c> with
        /// its sidecar beside it. A garment with no worn shell here falls back to its item model, as armour does.
        /// </summary>
        public const string WornFolder = "Worn";

        /// <summary>The suffix that marks a worn shell's family: <c>Apparel_Parka</c> is worn as <c>Apparel_Parka_Worn</c>.</summary>
        public const string WornSuffix = "_Worn";

        private static Dictionary<string, GameObject[]> _wornByDefName;

        /// <summary>The worn shell of <paramref name="apparelDefName"/> for pawn <paramref name="thingId"/>, picked among
        /// its variants exactly as <see cref="VisualRegistry.Resolve"/> picks, or null when it has none.</summary>
        public static GameObject WornModel(string apparelDefName, int thingId)
        {
            if (string.IsNullOrEmpty(apparelDefName)) return null;
            if (_wornByDefName == null)
            {
                var grouped = new Dictionary<string, List<GameObject>>();
                foreach (GameObject go in Resources.LoadAll<GameObject>(WornFolder))
                {
                    string family = VisualRegistry.BaseNameOf(go.name);
                    if (!family.EndsWith(WornSuffix, StringComparison.Ordinal)) continue;
                    string def = family.Substring(0, family.Length - WornSuffix.Length);
                    if (!grouped.TryGetValue(def, out List<GameObject> list)) grouped[def] = list = new List<GameObject>();
                    list.Add(go);
                }

                _wornByDefName = new Dictionary<string, GameObject[]>(grouped.Count);
                foreach (KeyValuePair<string, List<GameObject>> kv in grouped)
                {
                    kv.Value.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                    _wornByDefName[kv.Key] = kv.Value.ToArray();
                }
            }

            if (!_wornByDefName.TryGetValue(apparelDefName, out GameObject[] variants) || variants.Length == 0) return null;
            if (variants.Length == 1) return variants[0];
            uint mixed = unchecked((uint)thingId * 2654435761u);
            return variants[(int)((mixed >> 16) % (uint)variants.Length)];
        }

        /// <summary>The sidecar of model <paramref name="modelName"/> (<c>Models/&lt;name&gt;.attach</c>, or for a worn
        /// shell <c>Worn/&lt;name&gt;.attach</c>), or null.</summary>
        public static Attach AttachFor(string modelName)
        {
            if (string.IsNullOrEmpty(modelName)) return null;
            if (Attaches.TryGetValue(modelName, out Attach a)) return a;
            TextAsset text = Resources.Load<TextAsset>("Models/" + modelName + ".attach")
                ?? Resources.Load<TextAsset>(WornFolder + "/" + modelName + ".attach");
            a = text != null ? ParseAttach(text.text) : null;
            Attaches[modelName] = a;
            return a;
        }

        /// <summary>The sockets of body model <paramref name="bodyModel"/> (<c>Models/&lt;name&gt;.sockets</c>), or
        /// null for a body with none (an animal), which then wears and holds nothing.</summary>
        public static IReadOnlyDictionary<string, Matrix4x4> SocketsFor(string bodyModel)
        {
            if (string.IsNullOrEmpty(bodyModel)) return null;
            if (Sockets.TryGetValue(bodyModel, out Dictionary<string, Matrix4x4> s)) return s;
            TextAsset text = Resources.Load<TextAsset>("Models/" + bodyModel + ".sockets");
            s = text != null ? ParseSockets(text.text) : null;
            if (s != null && s.Count == 0) s = null;
            Sockets[bodyModel] = s;
            return s;
        }

        /// <summary>
        /// The model a held weapon of <paramref name="weaponDefName"/> is drawn with: its <c>_a</c> variant (the one
        /// <see cref="VisualRegistry.Resolve"/> gives id 0), when it has art and a grip. Null for no weapon, a
        /// weapon with no art, or one with no grip sidecar.
        /// </summary>
        public static GameObject WeaponModel(string weaponDefName)
        {
            GameObject prefab = VisualRegistry.Resolve(weaponDefName, 0);
            if (prefab == null) return null;
            Attach a = AttachFor(prefab.name);
            return a != null && a.Held ? prefab : null;
        }

        /// <summary>The shell an apparel of <paramref name="apparelDefName"/> is worn as on pawn
        /// <paramref name="thingId"/> (its variant by the id, as any variant is picked): its worn model
        /// (<see cref="WornFolder"/>) when it has one, else its item model when that carries a worn sidecar (armour).
        /// Null when it has no shell (no art, or an item model with no sidecar, such as a folded garment).</summary>
        public static GameObject ShellModel(string apparelDefName, int thingId)
        {
            GameObject worn = WornModel(apparelDefName, thingId);
            if (worn != null)
            {
                Attach w = AttachFor(worn.name);
                if (w != null && !w.Held) return worn;
            }

            GameObject prefab = VisualRegistry.Resolve(apparelDefName, thingId);
            if (prefab == null) return null;
            Attach a = AttachFor(prefab.name);
            return a != null && !a.Held ? prefab : null;
        }

        private static bool Is3(float[] v) => v != null && v.Length == 3;

        private static Vector3 V(float[] v) => new Vector3(v[0], v[1], v[2]);

        private static float[] Numbers(string list)
        {
            string[] parts = list.Split(',');
            var values = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
            }
            return values;
        }
    }
}
