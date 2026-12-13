// SettingManager.cs
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SettingManager : Singleton<SettingManager>
{
    public KeyboardOnlySlider MasterSlider;
    public KeyboardOnlySlider BgmSlider;
    public KeyboardOnlySlider SfxSlider;
    public GameObject BackGround;

    private KeyboardOnlySlider[] sliders;
    private int selectedIndex = 0;

    // 언어 줄: 음량 줄 아래에 런타임으로 만든다 (프리팹과 이 프리팹을 쓰는 씬들을 고치지 않기 위해)
    private TMP_Text _languageLabel;
    private TMP_Text _languageValue;
    private Color _languageNormalColor = Color.white;

    /// <summary>언어 줄을 넣으면서 줄이는 줄 간격 비율 (원래 80 → 66)</summary>
    private const float RowSpacingScale = 0.825f;
    /// <summary>첫 줄을 위로 올리는 정도</summary>
    private const float RowTopShift = 24f;

    /// <summary>위아래로 고를 수 있는 줄 수 (음량 3줄 + 언어 1줄)</summary>
    private int RowCount => sliders.Length + (_languageValue != null ? 1 : 0);
    private bool IsLanguageRowSelected => _languageValue != null && selectedIndex == sliders.Length;
    private Color normal = Color.white;
    private Color highlighted = Color.yellow;

    // DontDestroyOnLoad 전에 false로 설정해야 Awake에서 적용됩니다.
    protected override void Awake()
    {
        IsDontDestroyOnLoad = false;
        base.Awake();
    }

    protected override void Init()
    {
        sliders = new[] { MasterSlider, BgmSlider, SfxSlider };

        // 저장된 설정 로드 및 오디오 매니저에 적용

        // 슬라이더 이벤트 연결
        MasterSlider.onValueChanged.AddListener(v => SoundManager.Instance.SetMasterVolume(v));
        MasterSlider.onValueChanged.AddListener(v => PlayerPrefs.SetFloat("Master", v));
        BgmSlider.onValueChanged.AddListener(v => SoundManager.Instance.SetBGMVolume(v));
        BgmSlider.onValueChanged.AddListener(v => PlayerPrefs.SetFloat("BGM", v));
        SfxSlider.onValueChanged.AddListener(v => SoundManager.Instance.SetSFXVolume(v));
        SfxSlider.onValueChanged.AddListener(v => PlayerPrefs.SetFloat("SFX", v));

        if (BackGround == null)
            BackGround = transform.GetChild(0).gameObject;

        BuildLanguageRow();
        LocalizationManager.OnLanguageChanged += OnLanguageChanged;

        UpdateHighlight();
    }

    protected override void OnDestroy()
    {
        LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
        base.OnDestroy();
    }

    /// <summary>
    /// 마지막 음량 줄(효과음)의 글자를 복제해 그 아래에 "언어" 줄을 만든다.
    /// 왼쪽은 "언어" 글자, 오른쪽(슬라이더 자리)은 현재 언어 이름.
    /// </summary>
    private void BuildLanguageRow()
    {
        if (SfxSlider == null) return;

        Transform content = SfxSlider.transform.parent;

        // 음량 글자들: 슬라이더와 같은 부모 아래의 TMP 글자. 위에서 아래 순으로 정렬
        var labels = new List<TMP_Text>();
        foreach (Transform child in content)
        {
            var label = child.GetComponent<TMP_Text>();
            if (label != null) labels.Add(label);
        }
        if (labels.Count < 2) return;

        labels.Sort((a, b) => b.rectTransform.anchoredPosition.y.CompareTo(a.rectTransform.anchoredPosition.y));
        TMP_Text last = labels[labels.Count - 1];
        float step = last.rectTransform.anchoredPosition.y - labels[labels.Count - 2].rectTransform.anchoredPosition.y; // 줄 간격 (음수)

        _languageLabel = Instantiate(last.gameObject, content).GetComponent<TMP_Text>();
        _languageLabel.gameObject.name = "Language";
        _languageLabel.rectTransform.anchoredPosition = last.rectTransform.anchoredPosition + new Vector2(0f, step);
        UITextLocalizer.SetText(_languageLabel, "언어");

        _languageValue = Instantiate(last.gameObject, content).GetComponent<TMP_Text>();
        _languageValue.gameObject.name = "Language Value";

        var sliderRect = (RectTransform)SfxSlider.transform;
        RectTransform valueRect = _languageValue.rectTransform;
        valueRect.anchorMin = sliderRect.anchorMin;
        valueRect.anchorMax = sliderRect.anchorMax;
        valueRect.pivot = sliderRect.pivot;
        valueRect.anchoredPosition = sliderRect.anchoredPosition + new Vector2(0f, step);
        valueRect.sizeDelta = new Vector2(sliderRect.sizeDelta.x, last.rectTransform.sizeDelta.y);
        _languageValue.alignment = TextAlignmentOptions.Center;
        _languageNormalColor = _languageValue.color;

        // 원래 3줄 자리(아래는 키 안내 그림)에 4줄이 들어가도록 줄 간격을 줄이고 전체를 조금 위로 올린다
        labels.Add(_languageLabel);
        var controls = new List<RectTransform>
        {
            (RectTransform)MasterSlider.transform,
            (RectTransform)BgmSlider.transform,
            (RectTransform)SfxSlider.transform,
            valueRect,
        };
        float labelTop = labels[0].rectTransform.anchoredPosition.y;
        float controlTop = controls[0].anchoredPosition.y;
        for (int i = 0; i < labels.Count && i < controls.Count; i++)
        {
            float offset = RowTopShift + i * step * RowSpacingScale;

            RectTransform labelRect = labels[i].rectTransform;
            labelRect.anchoredPosition = new Vector2(labelRect.anchoredPosition.x, labelTop + offset);
            controls[i].anchoredPosition = new Vector2(controls[i].anchoredPosition.x, controlTop + offset);
        }

        RefreshLanguageValue();
    }

    private void RefreshLanguageValue()
    {
        if (_languageValue == null) return;
        // 언어 이름은 그 언어로 적는다 (한국어 / 日本語 / English)
        _languageValue.text = $"<   {LocalizationManager.GetNativeName(LocalizationManager.CurrentLanguage)}   >";
    }

    private void OnLanguageChanged(string _) => RefreshLanguageValue();

    /// <summary>언어를 앞(-1)이나 뒤(+1)로 넘긴다. 선택한 언어는 저장된다.</summary>
    public void StepLanguage(int direction)
    {
        string[] langs = LocalizationManager.SupportedLanguages;
        int idx = System.Array.IndexOf(langs, LocalizationManager.CurrentLanguage);
        if (idx < 0) idx = 0;
        LocalizationManager.SetLanguage(langs[(idx + direction + langs.Length) % langs.Length]);
    }

    public void Start()
    {
        LoadSettings();
    }

    private void LoadSettings()
    {
        float master = PlayerPrefs.GetFloat("Master", MasterSlider.value);
        float bgm = PlayerPrefs.GetFloat("BGM", BgmSlider.value);
        float sfx = PlayerPrefs.GetFloat("SFX", SfxSlider.value);

        MasterSlider.value = master;
        BgmSlider.value = bgm;
        SfxSlider.value = sfx;

        SoundManager.Instance.SetMasterVolume(master, save: false);
        SoundManager.Instance.SetBGMVolume(bgm, save: false);
        SoundManager.Instance.SetSFXVolume(sfx, save: false);
    }

    private void Update()
    {

        if (!BackGround.gameObject.activeSelf) return;

        if (Input.GetKeyDown(KeyCode.UpArrow))
        {
            selectedIndex = (selectedIndex + RowCount - 1) % RowCount;
            UpdateHighlight();
        }
        else if (Input.GetKeyDown(KeyCode.DownArrow))
        {
            selectedIndex = (selectedIndex + 1) % RowCount;
            UpdateHighlight();
        }

        // 언어 줄: 좌우 키를 한 번 누를 때마다 다음 언어로
        if (IsLanguageRowSelected)
        {
            if (Input.GetKeyDown(KeyCode.RightArrow)) StepLanguage(+1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow)) StepLanguage(-1);
        }

        float dir = 0;
        if (Input.GetKey(KeyCode.RightArrow)) 
            dir = +1;
        else if (Input.GetKey(KeyCode.LeftArrow)) 
            dir = -1;

        if (dir != 0 && !IsLanguageRowSelected)
        {
            var s = sliders[selectedIndex];
            s.value = Mathf.Clamp01(s.value + dir * 0.002f);
            // 슬라이더 onValueChanged가 호출되어 SoundManager와 PlayerPrefs에 자동 저장/적용됨
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            transform.GetChild(0).gameObject.SetActive(false);
        }
    }

    private void UpdateHighlight()
    {
        for (int i = 0; i < sliders.Length; i++)
        {
            var col = sliders[i].colors;
            col.normalColor = i == selectedIndex ? highlighted : normal;
            sliders[i].colors = col;
        }

        if (_languageValue != null)
            _languageValue.color = IsLanguageRowSelected ? highlighted : _languageNormalColor;
    }
}
