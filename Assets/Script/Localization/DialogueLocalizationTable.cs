using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 대사 번역 시트(.xlsx) 한 장을 임포트한 결과.
/// Assets/Resources/Localization/Dialogues/ 아래에 .xlsx 파일을 두면
/// DialogueTranslationXlsxImporter가 자동으로 이 에셋으로 변환한다. (직접 만들 필요 없음)
///
/// 시트 스키마 (헤더 행 기준):
///   대화 ID | 문구 위치 | 화자 | 한국어 원문 | 일본어 (ja) | 영어 (en) | ... | 번역 메모
///   - 문구 위치: "[대화 인덱스].lines[줄].text" 또는 "[대화 인덱스].options[선택지].text" (0부터)
///   - 언어 칸은 헤더 괄호 안 코드로 구분되므로 "중국어 (zh)" 처럼 칸을 추가하면 언어가 늘어난다.
/// </summary>
public class DialogueLocalizationTable : ScriptableObject
{
    [Tooltip("번역 대상 대사 JSON 이름 (Resources/Dialogues/ 기준, 확장자 제외). 예: Sequence2Scene2")]
    public string sourceDialogue;

    [Tooltip("시트에 들어 있는 번역 언어 코드 (ko 제외). entries[].translations와 같은 순서")]
    public List<string> languages = new List<string>();

    public List<Entry> entries = new List<Entry>();

    [Serializable]
    public class Entry
    {
        [Tooltip("엑셀 행 번호 (경고 메시지용)")]
        public int row;
        public string dialogueId;
        public string path;
        public string speaker;
        [Tooltip("한국어 원문 (JSON과 다르면 번역이 오래된 것으로 경고)")]
        public string source;
        [Tooltip("languages와 같은 순서의 번역문")]
        public List<string> translations = new List<string>();
        public string memo;

        public string GetTranslation(int languageIndex)
            => languageIndex >= 0 && languageIndex < translations.Count ? translations[languageIndex] : null;
    }

    public int IndexOfLanguage(string languageCode)
        => languages.IndexOf(LocalizationManager.Normalize(languageCode));
}
