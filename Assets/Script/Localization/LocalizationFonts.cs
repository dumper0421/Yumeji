using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 번역 문구용 폰트 선택 + TMP 동적 폰트 버그 우회. 설정은 LocalizationFontSettings 참고.
/// </summary>
public static class LocalizationFonts
{
    private static LocalizationFontSettings _settings;
    private static bool _loaded;

    private static LocalizationFontSettings Settings
    {
        get
        {
            if (!_loaded)
            {
                _settings = Resources.Load<LocalizationFontSettings>(LocalizationFontSettings.ResourcesPath);
                _loaded = true;
            }
            return _settings;
        }
    }

    /// <summary>
    /// 현재 언어로 번역된 문구를 그릴 폰트. 해당 언어 폰트가 없으면 원래 폰트.
    /// </summary>
    public static TMP_FontAsset ForTranslated(TMP_FontAsset original)
    {
        if (LocalizationManager.IsSourceLanguage) return original;
        var f = Settings != null ? Settings.Get(LocalizationManager.CurrentLanguage) : null;
        return f != null ? f : original;
    }

    /// <summary>
    /// 번역 여부에 맞는 폰트를 text에 적용한다. (baseFont = 원래 폰트)
    /// </summary>
    public static void Apply(TMP_Text text, TMP_FontAsset baseFont, bool translated)
    {
        if (text == null || baseFont == null) return;
        var target = translated ? ForTranslated(baseFont) : baseFont;
        if (text.font != target) text.font = target;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        _settings = null;
        _loaded = false;

        // TMP 3.0.7 동적 폰트 버그 우회: 첫 아틀라스가 가득 차 두 번째를 만들 때 내부 필드(m_AtlasTexture)가
        // 비어 있으면 NullReferenceException이 난다. atlasTexture 속성을 한 번 읽어 두면 채워진다.
        var all = new List<TMP_FontAsset>();
        if (TMP_Settings.fallbackFontAssets != null) all.AddRange(TMP_Settings.fallbackFontAssets);
        if (Settings != null) foreach (var e in Settings.fonts) if (e != null) all.Add(e.font);

        foreach (var fa in all)
            if (fa != null && fa.atlasPopulationMode == AtlasPopulationMode.Dynamic)
                _ = fa.atlasTexture;
    }
}
