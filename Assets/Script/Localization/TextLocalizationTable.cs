using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 대사가 아닌 문구(아이템 이름·설명, 메뉴 글자) 번역 시트(.xlsx) 한 장을 임포트한 결과.
/// Assets/Resources/Localization/Items/ 또는 Assets/Resources/Localization/UI/ 아래에 .xlsx 파일을 두면
/// DialogueTranslationXlsxImporter가 자동으로 이 에셋으로 변환한다. (직접 만들 필요 없음)
///
/// 시트 스키마 (헤더 행 기준):
///   (키 열들...) | 한국어 원문 | 일본어 (ja) | 영어 (en) | ... | 번역 메모
///   - "대화 ID" 열이 없고 "한국어 원문" 열이 있으면 이 형식으로 읽는다.
///   - 한국어 원문이 곧 조회 키다. 게임 안의 한국어 문구와 글자가 같아야 번역이 붙는다. (공백·줄바꿈 차이는 무시)
///   - 나머지 열(에셋 파일명, ItemId, 항목 등)은 사람이 알아보기 위한 것으로 게임에서는 쓰지 않는다.
/// </summary>
public class TextLocalizationTable : ScriptableObject
{
    [Tooltip("시트에 들어 있는 번역 언어 코드 (ko 제외). entries[].translations와 같은 순서")]
    public List<string> languages = new List<string>();

    public List<Entry> entries = new List<Entry>();

    [Serializable]
    public class Entry
    {
        [Tooltip("엑셀 행 번호 (경고 메시지용)")]
        public int row;
        [Tooltip("키 열들을 이어 붙인 값 (예: 11SscriptPage.asset | 11 | ItemName). 표시용")]
        public string key;
        [Tooltip("한국어 원문 = 조회 키")]
        public string source;
        [Tooltip("languages와 같은 순서의 번역문")]
        public List<string> translations = new List<string>();
        public string memo;
    }
}
