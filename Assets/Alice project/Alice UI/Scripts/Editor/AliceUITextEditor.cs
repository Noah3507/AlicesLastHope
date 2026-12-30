using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace AliceUISystem.EditorTools
{
    /// <summary>글꼴 칸에 TTF·OTF 를 넣으면 화면에 쓰는 글꼴 에셋을 자동으로 만들어 줌 (Fonts 폴더의 "… (자동).asset")</summary>
    [CustomEditor(typeof(AliceUIText))]
    public class AliceUITextEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var t = (AliceUIText)target; EditorGUI.BeginChangeCheck(); DrawDefaultInspector();
            if (EditorGUI.EndChangeCheck()) EditorApplication.delayCall += () => { if (t) Sync(t); };
        }

        /// <summary>글꼴 칸과 만들어 둔 글꼴 에셋을 맞춤</summary>
        public static void Sync(AliceUIText t)
        {
            var src = new[] { t.fontBody, t.fontTitle, t.fontLogo }; bool dirty = false; if (t.madeFonts == null || t.madeFonts.Length != 3) t.madeFonts = new TMP_FontAsset[3];
            for (int i = 0; i < 3; i++)
            {
                TMP_FontAsset want = null; var b = t.baseFonts[i]; if (src[i]) want = b && b.sourceFontFile == src[i] ? b : Make(t, src[i], t.baseFonts[i == 2 ? 1 : i]);
                if (t.madeFonts[i] != want) { t.madeFonts[i] = want; dirty = true; }
            }
            if (dirty) { EditorUtility.SetDirty(t); AssetDatabase.SaveAssets(); } t.RaiseChanged(); SceneView.RepaintAll();
        }

        static TMP_FontAsset Make(AliceUIText t, Font f, TMP_FontAsset fallback)
        {
            string dir = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(t)) + "/Fonts"; if (!AssetDatabase.IsValidFolder(dir)) dir = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(t));
            string p = dir + "/" + f.name + " (자동).asset"; var old = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(p); if (old && old.sourceFontFile == f) return old; if (old) p = AssetDatabase.GenerateUniqueAssetPath(p);
            var ti = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(f)) as TrueTypeFontImporter; if (ti && !ti.includeFontData) { ti.includeFontData = true; ti.SaveAndReimport(); }
            var a = TMP_FontAsset.CreateFontAsset(f, 72, 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true); if (!a) { Debug.LogError("[AliceUI] 이 글꼴은 쓸 수 없어요: " + f.name, f); return null; }
            a.name = f.name + " (자동)"; AssetDatabase.CreateAsset(a, p); a.material.name = a.name + " Material"; a.atlasTexture.name = a.name + " Atlas"; AssetDatabase.AddObjectToAsset(a.material, a); AssetDatabase.AddObjectToAsset(a.atlasTexture, a);
            if (fallback) { a.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback }; var m = a.material; var s = fallback.material; m.EnableKeyword("UNDERLAY_ON"); foreach (var k in new[] { "_UnderlayOffsetX", "_UnderlayOffsetY", "_UnderlayDilate", "_UnderlaySoftness" }) m.SetFloat(k, s.GetFloat(k)); m.SetColor("_UnderlayColor", s.GetColor("_UnderlayColor")); }      // 새 글꼴에 없는 글자는 원래 글꼴로 나옴
            EditorUtility.SetDirty(a); return a;
        }
    }
}
