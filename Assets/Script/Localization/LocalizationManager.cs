using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 게임 전체의 현재 언어를 관리한다.
/// - 언어 코드는 번역 시트 헤더의 괄호 안 코드와 같다. (예: "일본어 (ja)" → "ja")
/// - 한국어(ko)가 원문이며, 번역이 비어 있으면 항상 한국어 원문으로 표시된다.
/// - 선택한 언어는 PlayerPrefs에 저장된다.
/// </summary>
public static class LocalizationManager
{
    /// <summary>원문 언어. JSON 대사 파일은 이 언어로 작성된다.</summary>
    public const string SourceLanguage = "ko";

    private const string PrefKey = "Language";

    /// <summary>설정 화면 등에서 고를 수 있는 언어 목록 (순서 = 표시 순서).</summary>
    public static readonly string[] SupportedLanguages = { "ko", "ja", "en" };

    private static readonly Dictionary<string, string> NativeNames = new Dictionary<string, string>
    {
        { "ko", "한국어" },
        { "ja", "日本語" },
        { "en", "English" },
        { "zh", "中文" },
    };

    private static string _current;

    /// <summary>언어가 바뀔 때 발생. (새 언어 코드)</summary>
    public static event Action<string> OnLanguageChanged;

    /// <summary>현재 언어 코드. 처음 접근 시 PlayerPrefs에서 읽는다.</summary>
    public static string CurrentLanguage
    {
        get
        {
            if (_current == null)
                _current = Normalize(PlayerPrefs.GetString(PrefKey, SourceLanguage));
            return _current;
        }
    }

    /// <summary>현재 언어가 원문(한국어)인지.</summary>
    public static bool IsSourceLanguage => CurrentLanguage == SourceLanguage;

    /// <summary>언어를 바꾸고 저장한다. 이미 표시 중인 대사는 다음 줄부터 새 언어로 나온다.</summary>
    public static void SetLanguage(string languageCode)
    {
        string code = Normalize(languageCode);
        if (code == CurrentLanguage) return;

        _current = code;
        PlayerPrefs.SetString(PrefKey, code);
        PlayerPrefs.Save();
        OnLanguageChanged?.Invoke(code);
    }

    /// <summary>SupportedLanguages 순서대로 다음 언어로 넘긴다. (설정 버튼 하나로 순환시킬 때)</summary>
    public static void CycleLanguage()
    {
        int idx = Array.IndexOf(SupportedLanguages, CurrentLanguage);
        SetLanguage(SupportedLanguages[(idx + 1 + SupportedLanguages.Length) % SupportedLanguages.Length]);
    }

    /// <summary>언어 코드를 그 언어 고유 이름으로. (예: "ja" → "日本語")</summary>
    public static string GetNativeName(string languageCode)
    {
        string code = Normalize(languageCode);
        return NativeNames.TryGetValue(code, out var name) ? name : code;
    }

    /// <summary>"JA", " ja ", "ja_JP" 같은 입력을 "ja" / "ja-jp" 형태로 맞춘다.</summary>
    public static string Normalize(string languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode)) return SourceLanguage;
        return languageCode.Trim().ToLowerInvariant().Replace('_', '-');
    }

    /// <summary>
    /// 번역 사전에서 현재 언어 문구를 찾는다. 없거나 비어 있으면 원문을 그대로 돌려준다.
    /// </summary>
    public static string Resolve(Dictionary<string, string> translations, string source)
    {
        if (translations == null || IsSourceLanguage) return source;
        return translations.TryGetValue(CurrentLanguage, out var t) && !string.IsNullOrEmpty(t) ? t : source;
    }

    /// <summary>현재 언어 번역문이 있는지 (원문 언어면 false)</summary>
    public static bool HasTranslation(Dictionary<string, string> translations)
        => translations != null && !IsSourceLanguage
           && translations.TryGetValue(CurrentLanguage, out var t) && !string.IsNullOrEmpty(t);

    // 도메인 리로드를 끈 에디터 설정에서도 플레이마다 새로 읽도록 초기화
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _current = null;
        OnLanguageChanged = null;
    }
}
