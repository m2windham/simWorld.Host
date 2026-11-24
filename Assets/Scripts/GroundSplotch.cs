using System.Globalization;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// Hands FidelityTerrain its splotch texture (<c>Assets/Art/Terrain/Resources/Terrain/GroundSplotch.png</c>,
    /// from <c>tools/art2d/terrain.py</c>) as a shader global, so neither <c>MapRenderer.cs</c> nor its material
    /// changes. The ground is drawn as before unless the strength is above zero.
    ///
    /// <para/><b>Off by default, until someone has looked at it in the game.</b> Turn it on for a run with
    /// <c>-ground-splotch</c> (strength 1, as the contact sheet <c>docs/2d-assets/terrain_sheet.png</c> shows) or
    /// <c>-ground-splotch 0.6</c>; in the Editor, set <see cref="EditorStrength"/>. After a screenshot review at
    /// ViewSize 6/12/30/60 and a frame cost (two texture reads per ground pixel), make the chosen value the default.
    /// </summary>
    public static class GroundSplotch
    {
        public const string Arg = "-ground-splotch";

        /// <summary>The strength with no command-line switch: the Editor's play mode and a player run alike.</summary>
        public const float EditorStrength = 0f;

        public static readonly int TextureId = Shader.PropertyToID("_SimGroundSplotch");
        public static readonly int StrengthId = Shader.PropertyToID("_SimGroundSplotchStrength");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            Apply(StrengthFrom(System.Environment.GetCommandLineArgs()));
        }

        /// <summary>Sets the globals. With no texture the strength stays 0, so a missing file is the old ground.</summary>
        public static void Apply(float strength)
        {
            Texture2D tex = Resources.Load<Texture2D>("Terrain/GroundSplotch");
            Shader.SetGlobalTexture(TextureId, tex != null ? tex : Texture2D.grayTexture);
            Shader.SetGlobalFloat(StrengthId, tex != null ? Mathf.Max(0f, strength) : 0f);
        }

        /// <summary><c>-ground-splotch</c> alone is 1; followed by a number, that number; absent, <see cref="EditorStrength"/>.</summary>
        public static float StrengthFrom(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] != Arg) continue;
                if (i + 1 < args.Length && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                    return value;
                return 1f;
            }
            return EditorStrength;
        }
    }
}
