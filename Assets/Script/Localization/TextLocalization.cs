using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 대사가 아닌 문구(메뉴 글자, 아이템 이름·설명)의 번역 조회.
///
/// 한국어 원문을 키로 쓴다. 게임 로직은 한국어 문구를 그대로 쓰고(아이템 이름으로 소지 여부를 확인하는 등),
/// 화면에 표시할 때만 번역으로 바꾼다. 화면 적용은 UITextLocalizer가 맡는다.
///
/// 번역 시트 위치 (Resources 기준, 먼저 읽은 폴더의 번역이 우선):
///   Localization/UI     메뉴 글자
///   Localization/Items  아이템 이름·설명
/// </summary>
public static class TextLocalization
{
    public static readonly string[] ResourcesFolders = { "Localization/UI", "Localization/Items" };

    // 정규화한 한국어 원문 → (언어 코드 → 번역문)
    private static Dictionary<string, Dictionary<string, string>> _map;

    private static Dictionary<string, Dictionary<string, string>> Map
    {
        get
        {
            if (_map == null) Load();
            return _map;
        }
    }

    private static void Load()
    {
        _map = new Dictionary<string, Dictionary<string, string>>();

        foreach (string folder in ResourcesFolders)
        {
            foreach (var table in Resources.LoadAll<TextLocalizationTable>(folder))
            {
                if (table == null) continue;

                foreach (var e in table.entries)
                {
                    string key = Normalize(e.source);
                    if (key.Length == 0) continue;

                    if (!_map.TryGetValue(key, out var byLang))
                        _map[key] = byLang = new Dictionary<string, string>();

                    for (int i = 0; i < table.languages.Count && i < e.translations.Count; i++)
                    {
                        string tr = e.translations[i];
                        // 같은 원문이 여러 번 나오면 먼저 읽은 번역을 쓴다
                        if (!string.IsNullOrEmpty(tr) && !byLang.ContainsKey(table.languages[i]))
                            byLang[table.languages[i]] = tr;
                    }
                }
            }
        }
    }

    /// <summary>번역 시트에 이 한국어 문구가 있는지. (번역이 비어 있어도 true)</summary>
    public static bool HasEntry(string source)
    {
        if (string.IsNullOrEmpty(source)) return false;
        return Map.ContainsKey(Normalize(source));
    }

    /// <summary>현재 언어로 번역한 문구. 번역이 없으면 원문 그대로.</summary>
    public static string Translate(string source) => Translate(source, out _);

    /// <param name="translated">번역문으로 바뀌었는지 (폰트 교체 판단용)</param>
    public static string Translate(string source, out bool translated)
    {
        translated = false;
        if (string.IsNullOrEmpty(source) || LocalizationManager.IsSourceLanguage) return source;

        if (Map.TryGetValue(Normalize(source), out var byLang)
            && byLang.TryGetValue(LocalizationManager.CurrentLanguage, out var tr)
            && !string.IsNullOrEmpty(tr))
        {
            translated = true;
            return tr;
        }
        return source;
    }

    /// <summary>
    /// 조회 키용 정규화: 앞뒤 공백을 떼고, 연속된 공백·줄바꿈을 공백 하나로 줄인다.
    /// (타이틀의 "설    정"이나 코드에서 줄바꿈을 넣은 문구도 시트와 맞도록)
    /// </summary>
    public static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";

        // 대부분의 문구는 그대로이므로, 바꿀 것이 없으면 새 문자열을 만들지 않는다
        bool needs = char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[s.Length - 1]);
        for (int i = 1; !needs && i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c) && (c != ' ' || s[i - 1] == ' ')) needs = true;
        }
        if (!needs) return s;

        var sb = new StringBuilder(s.Length);
        bool pendingSpace = false;
        foreach (char c in s)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = sb.Length > 0;
                continue;
            }
            if (pendingSpace) sb.Append(' ');
            pendingSpace = false;
            sb.Append(c);
        }
        return sb.ToString();
    }

    // 도메인 리로드를 끈 에디터 설정에서도 플레이마다 새로 읽도록 초기화
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _map = null;
    }
}
