using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// 다국어용 대체 폰트(Fallback) 설정. (Tools/유메지 [다국어]/일본어 대체 폰트 설정)
///
/// 기존 한국어 폰트 에셋(KoPub 바탕, 네오둥근모 등)은 정해진 글자만 구운 정적 아틀라스라 일본어 가나·한자가 없다.
/// → Noto Serif JP(OFL)로 "동적" TMP 폰트 에셋을 만들고
///    1) LocalizationFontSettings에 ja 폰트로 등록: 일본어 번역 줄은 대사창 폰트 자체를 이 폰트로 교체해서 그린다.
///       (KoPub의 한자용 대체 폰트가 중국어 서체라, 대체 폰트만 쓰면 일본어가 중국어 서체와 섞이기 때문)
///    2) TMP Settings 전역 대체 폰트에도 등록: 다른 텍스트에 일본어가 들어가도 □로 깨지지 않도록.
///    동적 아틀라스라 필요한 글자만 실행 중에 그려 넣는다. (빌드 시 아틀라스 데이터는 비움)
///    ※ 에디터 플레이 중 추가된 글자는 에셋에 저장되므로, 커밋 전 폰트 에셋 인스펙터 우측 상단 ⋮ > Reset 으로 비우기 권장.
///
/// 여러 번 실행해도 안전하다. (이미 있으면 등록만 확인)
/// </summary>
public static class LocalizationFontSetup
{
    public const string JapaneseFontPath = "Assets/Font/NotoSerifJP-Medium.otf";
    public const string JapaneseFontAssetPath = "Assets/Font/TextMeshPro/NotoSerifJP-Medium SDF.asset";

    [MenuItem("Tools/유메지 [다국어]/일본어 대체 폰트 설정", false, 60)]
    public static void SetupJapaneseFallback()
    {
        var asset = CreateOrLoadDynamicFontAsset(JapaneseFontPath, JapaneseFontAssetPath);
        if (asset == null) return;

        RegisterGlobalFallback(asset);
        RegisterLanguageFont("ja", asset);
        Debug.Log($"[Localization] 일본어 폰트 설정 완료: {JapaneseFontAssetPath}\n" +
                  $" - 일본어 번역 줄은 이 폰트로 표시 ({FontSettingsPath})\n" +
                  " - TMP Settings 전역 대체 폰트에도 등록 (다른 텍스트에서 일본어 글자가 □로 깨지지 않도록)");
    }

    public const string FontSettingsPath = "Assets/Resources/" + LocalizationFontSettings.ResourcesPath + ".asset";

    /// <summary>언어 → 폰트 매핑 등록 (Resources/Localization/LocalizationFontSettings.asset)</summary>
    public static void RegisterLanguageFont(string language, TMP_FontAsset font)
    {
        var settings = AssetDatabase.LoadAssetAtPath<LocalizationFontSettings>(FontSettingsPath);
        if (settings == null)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FontSettingsPath));
            settings = ScriptableObject.CreateInstance<LocalizationFontSettings>();
            AssetDatabase.CreateAsset(settings, FontSettingsPath);
        }

        var entry = settings.fonts.Find(e => e != null && LocalizationManager.Normalize(e.language) == language);
        if (entry == null) settings.fonts.Add(entry = new LocalizationFontSettings.Entry { language = language });
        entry.font = font;

        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
    }

    public static TMP_FontAsset CreateOrLoadDynamicFontAsset(string fontPath, string assetPath)
    {
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (existing != null) return existing;

        var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
        if (font == null)
        {
            Debug.LogError($"[Localization] 폰트 파일이 없습니다: {fontPath}");
            return null;
        }

        // 샘플링 64pt / 패딩 6 / 2048 아틀라스 (한 장에 약 600자), 다중 아틀라스 허용 (한자가 많아지면 텍스처가 자동으로 늘어남)
        // 대사창 글자 크기가 34라 64pt 샘플링이면 충분히 선명하다.
        var fa = TMP_FontAsset.CreateFontAsset(font, 64, 6, GlyphRenderMode.SDFAA, 2048, 2048,
            AtlasPopulationMode.Dynamic, enableMultiAtlasSupport: true);
        fa.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);

        AssetDatabase.CreateAsset(fa, assetPath);

        fa.atlasTextures[0].name = fa.name + " Atlas";
        AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);

        fa.material.name = fa.name + " Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);

        // 에디터에서 테스트하며 쌓인 동적 글자는 빌드 전에 비운다 (빌드 용량/깃 변경 최소화)
        var so = new SerializedObject(fa);
        var clear = so.FindProperty("m_ClearDynamicDataOnBuild");
        if (clear != null)
        {
            clear.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(assetPath);
        return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
    }

    public static void RegisterGlobalFallback(TMP_FontAsset asset)
    {
        var settings = TMP_Settings.instance;
        if (settings == null)
        {
            Debug.LogError("[Localization] TMP Settings를 찾을 수 없습니다. (Window > TextMeshPro > Import TMP Essential Resources)");
            return;
        }

        var so = new SerializedObject(settings);
        var list = so.FindProperty("m_fallbackFontAssets");
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).objectReferenceValue == asset) return; // 이미 등록됨

        list.InsertArrayElementAtIndex(list.arraySize);
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = asset;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
    }
}
