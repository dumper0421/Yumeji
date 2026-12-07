using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// 대사가 아닌 문구(아이템, 메뉴 글자) 번역 시트 읽기. (에디터 전용, UnityEngine 비의존)
///
///   헤더: (키 열들...) | 한국어 원문 | 일본어 (ja) | 영어 (en) | 번역 메모
///   예) 에셋 파일명 | ItemId | 항목 | 한국어 원문 | 일본어 (ja) | 영어 (en) | 번역 메모
///   예) 위치 | 한국어 원문 | 일본어 (ja) | 영어 (en) | 번역 메모
///
/// "대화 ID" 열이 있으면 대사 시트(DialogueTranslationSheet)이므로 여기서는 읽지 않는다.
/// 헤더 행은 "한국어 원문" 칸으로 찾고 열도 헤더 이름으로 찾으므로, 열 순서를 바꾸거나 언어 열을 추가해도 된다.
/// </summary>
public class TextTranslationSheet
{
    private static readonly Regex LangCodeRegex = new Regex(@"\(\s*([A-Za-z]{2,3}(?:[-_][A-Za-z0-9]{2,4})?)\s*\)");

    public class Row
    {
        public int RowNumber;
        public string Key, Source, Memo;
        /// <summary>Languages와 같은 순서</summary>
        public List<string> Translations = new List<string>();
    }

    public readonly List<string> Languages = new List<string>();
    public readonly List<Row> Rows = new List<Row>();
    public readonly List<string> Warnings = new List<string>();

    public static bool TryParse(XlsxReader.Sheet sheet, out TextTranslationSheet result)
    {
        result = null;

        int headerIdx = sheet.Rows.FindIndex(r => r.Cells.Values.Any(v => Clean(v) == DialogueTranslationSheet.HeaderSource));
        if (headerIdx < 0) return false;

        var header = sheet.Rows[headerIdx];
        if (header.Cells.Values.Any(v => Clean(v) == DialogueTranslationSheet.HeaderId)) return false; // 대사 시트

        result = new TextTranslationSheet();

        int colSource = -1, colMemo = -1;
        var langCols = new List<int>();
        var keyCols = new List<int>();

        foreach (var kv in header.Cells.OrderBy(k => k.Key))
        {
            string h = Clean(kv.Value);
            if (h.Length == 0) continue;

            if (h == DialogueTranslationSheet.HeaderSource) { colSource = kv.Key; continue; }
            if (h.Contains("메모")) { colMemo = kv.Key; continue; }

            var m = LangCodeRegex.Match(h);
            if (m.Success)
            {
                string code = DialogueTranslationSheet.NormalizeLang(m.Groups[1].Value);
                if (code == "ko") { colSource = kv.Key; continue; }
                if (result.Languages.Contains(code)) { result.Warnings.Add($"언어 열 '{h}'가 중복됨 → 무시"); continue; }
                result.Languages.Add(code);
                langCols.Add(kv.Key);
                continue;
            }

            keyCols.Add(kv.Key); // 에셋 파일명, ItemId, 항목, 위치 등
        }

        var seen = new Dictionary<string, int>();

        for (int i = headerIdx + 1; i < sheet.Rows.Count; i++)
        {
            var r = sheet.Rows[i];
            string source = Text(r.Get(colSource));
            if (source.Length == 0) continue; // 빈 행

            var row = new Row
            {
                RowNumber = r.Number,
                Key = string.Join(" | ", keyCols.Select(c => Clean(r.Get(c))).Where(s => s.Length > 0)),
                Source = source,
                Memo = Text(r.Get(colMemo)),
            };
            foreach (int c in langCols) row.Translations.Add(Text(r.Get(c)));
            result.Rows.Add(row);

            // 같은 원문에 다른 번역이 달려 있으면 먼저 나온 것만 쓰이므로 알려 준다
            string norm = Regex.Replace(source, @"\s+", " ");
            if (seen.TryGetValue(norm, out int firstIdx))
            {
                var first = result.Rows[firstIdx];
                if (!first.Translations.SequenceEqual(row.Translations))
                    result.Warnings.Add($"{row.RowNumber}행: 한국어 원문이 {first.RowNumber}행과 같은데 번역이 다름 → {first.RowNumber}행 번역만 쓰임 ({source})");
            }
            else seen[norm] = result.Rows.Count - 1;
        }
        return true;
    }

    private static string Clean(string s) => (s ?? "").Trim();
    private static string Text(string s) => (s ?? "").Replace("\r\n", "\n").Trim();
}
