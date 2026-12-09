// Builds the shell's TMP font assets from the OFL faces in Assets/Art/Fonts (UI dusk round, 2026-12-06):
//   unity command run_script --file tools/unity/MakeUiFonts.cs --entry MakeUiFonts.Run
// Writes Assets/Art/Fonts/Resources/UiFonts/{SourceSans3,Marcellus,BarlowCondensed} SDF.asset (+ the Source Sans
// weights it points at), dynamic SDF atlases pre-filled with Latin-1 and the punctuation the core writes, so a
// glyph the core sends later is still drawn. UiStyle loads them by name. Re-running replaces them.
// Not compiled into the project: run_script compiles it in memory.
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

public static class MakeUiFonts
{
    private const string Out = "Assets/Art/Fonts/Resources/UiFonts/";

    public static string Run()
    {
        var log = new StringBuilder();
        TMP_FontAsset regular = Make("Assets/Art/Fonts/SourceSans3/SourceSans3-Regular.ttf", "SourceSans3 SDF", log);
        TMP_FontAsset bold = Make("Assets/Art/Fonts/SourceSans3/SourceSans3-Bold.ttf", "SourceSans3 Bold SDF", log);
        TMP_FontAsset italic = Make("Assets/Art/Fonts/SourceSans3/SourceSans3-It.ttf", "SourceSans3 Italic SDF", log);
        TMP_FontAsset marcellus = Make("Assets/Art/Fonts/Marcellus/Marcellus-Regular.ttf", "Marcellus SDF", log);
        TMP_FontAsset barlow = Make("Assets/Art/Fonts/BarlowCondensed/BarlowCondensed-SemiBold.ttf", "BarlowCondensed SDF", log);

        // Bold and italic from the real faces, not TMP's synthetic ones: <b> and FontStyles.Bold look here.
        TMP_FontWeightPair[] weights = regular.fontWeightTable; // the asset's own array, filled in place
        weights[7].regularTypeface = bold;
        weights[4].italicTypeface = italic;

        // A glyph a face lacks comes from the body face, then from TMP's own default.
        var fallback = new List<TMP_FontAsset>();
        if (TMP_Settings.defaultFontAsset != null) fallback.Add(TMP_Settings.defaultFontAsset);
        regular.fallbackFontAssetTable = fallback;
        foreach (TMP_FontAsset f in new[] { bold, italic, marcellus, barlow })
        {
            var chain = new List<TMP_FontAsset> { regular };
            chain.AddRange(fallback);
            f.fallbackFontAssetTable = chain;
            EditorUtility.SetDirty(f);
        }
        EditorUtility.SetDirty(regular);
        AssetDatabase.SaveAssets();
        log.Append(Tighten());
        log.Append(Freeze());
        return log.ToString();
    }

    // A dynamic atlas rewrites its asset whenever a glyph is added or its dynamic data is cleared (a play session, a
    // test run), which churned 26,000 lines of these files in git. Once pre-filled they are frozen to static atlases;
    // a glyph outside the pre-fill comes from TMP's own dynamic fallback (LiberationSans SDF - Fallback).
    //   unity command run_script --file tools/unity/MakeUiFonts.cs --entry MakeUiFonts.Freeze
    public static string Freeze()
    {
        var log = new StringBuilder();
        foreach (string name in new[] { "SourceSans3 SDF", "SourceSans3 Bold SDF", "SourceSans3 Italic SDF", "Marcellus SDF", "BarlowCondensed SDF" })
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Out + name + ".asset");
            if (asset == null) { log.AppendLine("missing " + name); continue; }
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            EditorUtility.SetDirty(asset);
            log.AppendLine($"{name}: static, {asset.characterTable.Count} glyphs");
        }
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    // Source Sans 3's own line box is 1.33 em (ascender 1.0, descender 0.33): a third taller per line than the
    // LiberationSans/Arial the panels were laid out for, which pushed fixed-height lists out of their room. The body
    // faces get a 1.18 em box (ascent 0.94, descent 0.24), Liberation's; the glyphs are untouched.
    //   unity command run_script --file tools/unity/MakeUiFonts.cs --entry MakeUiFonts.Tighten
    public static string Tighten()
    {
        var log = new StringBuilder();
        foreach (string name in new[] { "SourceSans3 SDF", "SourceSans3 Bold SDF", "SourceSans3 Italic SDF" })
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Out + name + ".asset");
            if (asset == null) { log.AppendLine("missing " + name); continue; }
            FaceInfo face = asset.faceInfo;
            float em = face.pointSize;
            face.ascentLine = em * 0.94f;
            face.descentLine = -em * 0.24f;
            face.lineHeight = em * 1.18f;
            asset.faceInfo = face;
            EditorUtility.SetDirty(asset);
            log.AppendLine($"{name}: line {face.lineHeight / em:0.00} em");
        }
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    private static TMP_FontAsset Make(string ttf, string name, StringBuilder log)
    {
        Font font = AssetDatabase.LoadAssetAtPath<Font>(ttf);
        if (font == null) { log.AppendLine("missing " + ttf); return null; }
        string path = Out + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.DeleteAsset(Out + "SourceSans3 Semibold SDF.asset"); // dropped: nothing draws semibold

        TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, 64, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        asset.name = name;
        AssetDatabase.CreateAsset(asset, path);
        asset.atlasTextures[0].name = name + " Atlas";
        asset.material.name = name + " Material";
        AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
        AssetDatabase.AddObjectToAsset(asset.material, asset);

        var chars = new StringBuilder();
        for (int c = 32; c < 127; c++) chars.Append((char)c);
        for (int c = 0xA0; c <= 0xFF; c++) chars.Append((char)c);
        chars.Append("·–—‘’“”…•°×−→←↑↓");
        asset.TryAddCharacters(chars.ToString(), out string missing);
        log.AppendLine($"{name}: {asset.characterTable.Count} glyphs, missing '{missing}'");
        EditorUtility.SetDirty(asset);
        return asset;
    }
}
