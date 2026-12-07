using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 언어별 표시 폰트 설정. Resources/Localization/LocalizationFontSettings.asset
/// (Tools/유메지 [다국어]/일본어 대체 폰트 설정 메뉴가 자동으로 만든다)
///
/// 번역된 문구를 표시할 때 해당 언어 폰트로 바꿔 그린다.
///  - KoPub 바탕은 한국어 한자용 대체 폰트(ZhengQingKe, 중국어 서체)가 걸려 있어서,
///    대체 폰트만으로는 일본어가 중국어 서체와 섞여 나온다 → 번역 줄은 폰트 자체를 교체.
///  - 번역이 없는 줄(한국어 원문으로 표시)은 원래 폰트 그대로.
/// </summary>
public class LocalizationFontSettings : ScriptableObject
{
    public const string ResourcesPath = "Localization/LocalizationFontSettings";

    [Serializable]
    public class Entry
    {
        [Tooltip("언어 코드 (예: ja)")]
        public string language;
        [Tooltip("이 언어 번역문을 그릴 TMP 폰트 에셋")]
        public TMP_FontAsset font;
    }

    public List<Entry> fonts = new List<Entry>();

    public TMP_FontAsset Get(string language)
    {
        string code = LocalizationManager.Normalize(language);
        foreach (var e in fonts)
            if (e != null && e.font != null && LocalizationManager.Normalize(e.language) == code)
                return e.font;
        return null;
    }
}
