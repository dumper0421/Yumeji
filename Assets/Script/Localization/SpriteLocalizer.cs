using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 글자가 그려져 있는 UI 그림(예: 설정 화면의 키 안내)을 현재 언어용 그림으로 바꿔 끼운다.
///
/// 번역 그림은 Assets/Resources/Localization/Sprites/ 에 "원본스프라이트이름_언어코드" 로 둔다.
///   예) 원본 키안내.png  →  키안내_ja.png, 키안내_en.png
/// 해당 언어 그림이 없으면 원본을 그대로 쓴다. 씬이나 프리팹은 고치지 않아도 된다.
/// </summary>
public static class SpriteLocalizer
{
    public const string ResourcesFolder = "Localization/Sprites";

    private class Tracked
    {
        public Image image;
        public Sprite original;
        public Sprite applied;
    }

    // "원본이름" → (언어 코드 → 번역 그림)
    private static Dictionary<string, Dictionary<string, Sprite>> _variants;
    private static readonly Dictionary<int, Tracked> _tracked = new Dictionary<int, Tracked>();

    private static Dictionary<string, Dictionary<string, Sprite>> Variants
    {
        get
        {
            if (_variants != null) return _variants;

            _variants = new Dictionary<string, Dictionary<string, Sprite>>();
            foreach (var sprite in Resources.LoadAll<Sprite>(ResourcesFolder))
            {
                if (sprite == null) continue;

                // "키안내_ja" → ("키안내", "ja")
                int us = sprite.name.LastIndexOf('_');
                if (us <= 0 || us == sprite.name.Length - 1) continue;

                string baseName = sprite.name.Substring(0, us);
                string lang = LocalizationManager.Normalize(sprite.name.Substring(us + 1));

                if (!_variants.TryGetValue(baseName, out var byLang))
                    _variants[baseName] = byLang = new Dictionary<string, Sprite>();
                byLang[lang] = sprite;
            }
            return _variants;
        }
    }

    /// <summary>씬에 있는 모든 UI 그림을 훑어, 번역 그림이 있는 것을 현재 언어용으로 바꾼다.</summary>
    public static void ScanLoadedScenes()
    {
        if (Variants.Count == 0) return;

        foreach (var image in Resources.FindObjectsOfTypeAll<Image>())
        {
            if (image == null || !image.gameObject.scene.IsValid()) continue; // 프리팹 에셋은 건드리지 않는다

            int id = image.GetInstanceID();
            if (_tracked.TryGetValue(id, out var t))
            {
                // 게임 코드가 그림을 바꿨으면 그것을 새 원본으로 본다
                if (image.sprite != t.applied) t.original = image.sprite;
            }
            else
            {
                if (image.sprite == null || !Variants.ContainsKey(image.sprite.name)) continue;
                t = new Tracked { image = image, original = image.sprite };
                _tracked[id] = t;
            }

            Apply(t);
        }
    }

    private static void Apply(Tracked t)
    {
        Sprite target = t.original;

        if (t.original != null && !LocalizationManager.IsSourceLanguage
            && Variants.TryGetValue(t.original.name, out var byLang)
            && byLang.TryGetValue(LocalizationManager.CurrentLanguage, out var localized)
            && localized != null)
        {
            target = localized;
        }

        t.applied = target;
        if (t.image.sprite != target) t.image.sprite = target;
    }

    private static void Refresh()
    {
        List<int> dead = null;
        foreach (var kv in _tracked)
            if (kv.Value.image == null) (dead ??= new List<int>()).Add(kv.Key);
        if (dead != null)
            foreach (int id in dead) _tracked.Remove(id);

        ScanLoadedScenes();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        _variants = null;
        _tracked.Clear();

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        // LocalizationManager는 SubsystemRegistration 단계에서 이벤트를 비우므로 매번 다시 건다
        LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
        LocalizationManager.OnLanguageChanged += OnLanguageChanged;
    }

    // 첫 씬은 sceneLoaded보다 먼저 떠 있을 수 있으므로 한 번 더 훑는다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ScanFirstScene() => ScanLoadedScenes();

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Refresh();
    private static void OnLanguageChanged(string _) => Refresh();
}
