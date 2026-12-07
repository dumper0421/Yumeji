using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 화면의 TMP 글자를 현재 언어로 바꿔 준다. (대사는 DialogueManager가 따로 처리)
///
/// 씬이나 프리팹을 하나하나 고치지 않아도 되도록 자동으로 동작한다.
///  - 씬이 로드되면 그 씬의 모든 TMP 글자를 훑어, 번역 시트(TextLocalization)에 있는 한국어 문구면 번역으로 바꾼다.
///  - 나중에 코드가 글자를 한국어로 바꾸거나(세이브 창 안내 등), 프리팹이 새로 생성되어도 다음 프레임에 번역한다.
///  - 언어를 바꾸면 지금까지 바꾼 글자를 모두 새 언어로 다시 바꾼다. 한국어로 돌아가면 원문으로 복원한다.
///
/// 코드에서 글자를 넣을 때 깜빡임 없이 바로 번역하려면 text.text = "..." 대신 SetText를 쓴다.
///     UITextLocalizer.SetText(nameText, data.ItemName);
/// </summary>
public static class UITextLocalizer
{
    private class Tracked
    {
        public TMP_Text text;
        /// <summary>한국어 원문</summary>
        public string source;
        /// <summary>마지막으로 화면에 넣은 글자 (이것과 다르면 게임 코드가 글자를 바꾼 것)</summary>
        public string applied;
        /// <summary>원래 폰트 (일본어는 폰트를 통째로 바꾸므로 되돌릴 때 필요)</summary>
        public TMP_FontAsset baseFont;

        // 한 줄 맞춤(Fit)을 적용하기 전의 글자 설정
        public bool fitted;
        public bool origAutoSizing, origWrapping;
        public float origSize, origMin, origMax;
    }

    /// <summary>이 글자 수 이하의 한 줄짜리 한국어 문구는 번역해도 한 줄에 들어가도록 글자 크기를 줄인다.</summary>
    private const int ShortLabelLength = 10;
    /// <summary>한 줄 맞춤에서 줄어들 수 있는 최소 크기 (원래 크기 대비)</summary>
    private const float MinFitScale = 0.55f;

    private static readonly Dictionary<int, Tracked> _tracked = new Dictionary<int, Tracked>();
    private static readonly HashSet<TMP_Text> _pending = new HashSet<TMP_Text>();
    private static readonly List<TMP_Text> _buffer = new List<TMP_Text>();
    private static Runner _runner;

    /// <summary>
    /// 한국어 원문을 넣고 바로 현재 언어로 표시한다. 번역 시트에 없는 문구면 그대로 표시한다.
    /// </summary>
    public static void SetText(TMP_Text text, string koreanSource)
    {
        if (text == null) return;

        string source = koreanSource ?? "";
        int id = text.GetInstanceID();

        if (!TextLocalization.HasEntry(source))
        {
            // 번역 대상이 아닌 문구(빈 문자열, 숫자 등): 폰트를 되돌리고 추적을 끝낸다
            if (_tracked.TryGetValue(id, out var old))
            {
                RestoreFont(old);
                _tracked.Remove(id);
            }
            if (text.text != source) text.text = source;
            return;
        }

        if (!_tracked.TryGetValue(id, out var t))
            _tracked[id] = t = new Tracked { text = text, baseFont = text.font };

        t.source = source;
        Render(t);
    }

    /// <summary>씬에 있는 모든 TMP 글자를 훑어 번역한다. (꺼져 있는 오브젝트 포함)</summary>
    public static void ScanLoadedScenes()
    {
        foreach (var text in Resources.FindObjectsOfTypeAll<TMP_Text>())
        {
            if (text == null) continue;
            if (!text.gameObject.scene.IsValid()) continue; // 프리팹 에셋은 건드리지 않는다
            Inspect(text);
        }
    }

    /// <summary>
    /// 글자 하나를 확인한다. 게임 코드가 글자를 바꿨다면 새 글자를 원문으로 보고 다시 번역한다.
    /// </summary>
    private static void Inspect(TMP_Text text)
    {
        if (text == null) return;

        string current = text.text ?? "";
        int id = text.GetInstanceID();

        if (_tracked.TryGetValue(id, out var t))
        {
            if (current == t.applied) return; // 우리가 넣은 글자 그대로

            if (!TextLocalization.HasEntry(current))
            {
                RestoreFont(t);
                _tracked.Remove(id);
                return;
            }
            t.source = current;
            Render(t);
            return;
        }

        if (!TextLocalization.HasEntry(current)) return;

        t = new Tracked { text = text, source = current, baseFont = text.font };
        _tracked[id] = t;
        Render(t);
    }

    private static void Render(Tracked t)
    {
        string target = TextLocalization.Translate(t.source, out bool translated);
        t.applied = target;

        if (t.text.text != target) t.text.text = target;
        LocalizationFonts.Apply(t.text, t.baseFont, translated);
        SetFit(t, translated && IsShortLabel(t.source));
    }

    /// <summary>버튼·메뉴처럼 짧은 한 줄 문구인지. (긴 설명문은 원래대로 줄바꿈되게 둔다)</summary>
    private static bool IsShortLabel(string source)
    {
        if (string.IsNullOrEmpty(source) || source.IndexOf('\n') >= 0) return false;
        return TextLocalization.Normalize(source).Length <= ShortLabelLength;
    }

    /// <summary>
    /// 번역문은 한국어보다 길어지기 쉽다. 짧은 문구는 줄바꿈 대신 글자 크기를 줄여 한 줄에 맞춘다.
    /// ("つづきから"의 마지막 글자만 다음 줄로 넘어가는 것을 막는다) 번역을 풀면 원래 설정으로 되돌린다.
    /// </summary>
    private static void SetFit(Tracked t, bool fit)
    {
        TMP_Text text = t.text;

        if (!fit)
        {
            if (!t.fitted) return;

            text.enableAutoSizing = t.origAutoSizing;
            text.fontSizeMin = t.origMin;
            text.fontSizeMax = t.origMax;
            text.fontSize = t.origSize;
            text.enableWordWrapping = t.origWrapping;
            t.fitted = false;
            return;
        }

        if (!t.fitted)
        {
            t.origAutoSizing = text.enableAutoSizing;
            t.origWrapping = text.enableWordWrapping;
            t.origSize = text.fontSize;
            t.origMin = text.fontSizeMin;
            t.origMax = text.fontSizeMax;
            t.fitted = true;
        }

        // TMP의 자동 크기 조절은 칸 높이까지 따져서 폰트가 바뀌면 필요 이상으로 줄어든다.
        // 가로 폭만 보고, 넘치는 만큼만 직접 줄인다. (언어가 바뀔 때마다 다시 계산)
        float size = t.origAutoSizing ? t.origMax : t.origSize;
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.fontSize = size;

        float width = text.rectTransform.rect.width - text.margin.x - text.margin.z;
        if (width > 1f)
        {
            float preferred = text.GetPreferredValues(text.text, Mathf.Infinity, Mathf.Infinity).x;
            if (preferred > width)
                text.fontSize = Mathf.Max(size * MinFitScale, size * width / preferred);
        }
    }

    private static void RestoreFont(Tracked t)
    {
        if (t.text == null) return;
        if (t.baseFont != null && t.text.font != t.baseFont)
            t.text.font = t.baseFont;
        SetFit(t, false);
    }

    private static void OnLanguageChanged(string _)
    {
        Prune();

        // 한국어일 때는 글자 변화를 따라가지 않으므로, 그사이 게임 코드가 바꾼 글자는 ScanLoadedScenes의 Inspect가
        // 새 원문으로 받아들인다. 그대로인 글자는 여기서 새 언어로 다시 그린다.
        foreach (var kv in _tracked)
        {
            var t = kv.Value;
            if ((t.text.text ?? "") == t.applied) Render(t);
        }

        // 바뀐 글자 + 아직 한 번도 추적하지 않은 글자
        ScanLoadedScenes();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Prune();
        ScanLoadedScenes();
    }

    /// <summary>파괴된 글자를 추적 목록에서 뺀다.</summary>
    private static void Prune()
    {
        _buffer.Clear();
        List<int> dead = null;
        foreach (var kv in _tracked)
            if (kv.Value.text == null) (dead ??= new List<int>()).Add(kv.Key);
        if (dead != null)
            foreach (int id in dead) _tracked.Remove(id);
    }

    // TMP가 글자를 다시 그릴 때마다 호출된다. 그리는 도중에는 글자를 바꿀 수 없으므로(캔버스 재구성 중) 다음 LateUpdate로 미룬다.
    private static void OnTextChanged(Object obj)
    {
        // 한국어일 때는 바꿀 것이 없다. (언어를 바꾸는 순간 OnLanguageChanged가 전체를 다시 훑는다)
        if (LocalizationManager.IsSourceLanguage) return;
        if (obj is TMP_Text text && text != null)
            _pending.Add(text);
    }

    private static void FlushPending()
    {
        if (_pending.Count == 0) return;

        _buffer.Clear();
        _buffer.AddRange(_pending);
        _pending.Clear();

        foreach (var text in _buffer)
        {
            if (text == null || !text.gameObject.scene.IsValid()) continue;
            Inspect(text);
        }
        _buffer.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        _tracked.Clear();
        _pending.Clear();

        TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
        TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        // LocalizationManager는 SubsystemRegistration 단계에서 이벤트를 비우므로 매번 다시 건다
        LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
        LocalizationManager.OnLanguageChanged += OnLanguageChanged;

        if (_runner == null)
        {
            var go = new GameObject("[UITextLocalizer]") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            _runner = go.AddComponent<Runner>();
        }
    }

    // 첫 씬은 sceneLoaded보다 먼저 떠 있을 수 있으므로 한 번 더 훑는다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ScanFirstScene() => ScanLoadedScenes();

    /// <summary>미뤄 둔 글자 번역을 매 프레임 끝에 처리한다.</summary>
    private class Runner : MonoBehaviour
    {
        private void LateUpdate() => FlushPending();
    }
}
