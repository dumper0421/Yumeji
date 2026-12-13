using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// 대사 번역 시트의 스키마 정의 + 읽기/쓰기. (에디터 전용, UnityEngine 비의존)
///
///   1행: (비움)
///   2행: 제목              예) 시퀀스 2 · 장면 2 대사 번역
///   3행: 원본: .../Dialogues/Sequence2Scene2.json   ← 어떤 JSON의 번역인지 여기서 읽음
///   4~5행: 안내 문구
///   6행: 헤더  대화 ID | 문구 위치 | 화자 | 한국어 원문 | 일본어 (ja) | 영어 (en) | 번역 메모
///   7행~: 데이터
///
/// 헤더 행은 위치가 아니라 "대화 ID" 칸으로 찾고, 열도 헤더 이름으로 찾으므로
/// 열 순서를 바꾸거나 "중국어 (zh)" 같은 언어 열을 추가해도 된다.
/// </summary>
public class DialogueTranslationSheet
{
    public const string HeaderId = "대화 ID";
    public const string HeaderPath = "문구 위치";
    public const string HeaderSpeaker = "화자";
    public const string HeaderSource = "한국어 원문";
    public const string HeaderMemo = "번역 메모";
    public const string SourcePrefix = "원본:";
    public const string SheetName = "대사 번역";

    /// <summary>새 시트를 만들 때 기본으로 넣는 번역 언어</summary>
    public static readonly string[] DefaultLanguages = { "ja", "en" };

    private static readonly Dictionary<string, string> KoreanLanguageNames = new Dictionary<string, string>
    {
        { "ja", "일본어" }, { "en", "영어" }, { "zh", "중국어" }, { "zh-cn", "중국어 간체" }, { "zh-tw", "중국어 번체" },
        { "es", "스페인어" }, { "fr", "프랑스어" }, { "de", "독일어" }, { "ru", "러시아어" }, { "pt", "포르투갈어" },
    };

    private static readonly Regex LangCodeRegex = new Regex(@"\(\s*([A-Za-z]{2,3}(?:[-_][A-Za-z0-9]{2,4})?)\s*\)");
    private static readonly Regex JsonNameRegex = new Regex(@"([^/\\]+?)\.json\s*$", RegexOptions.IgnoreCase);

    public class Row
    {
        public int RowNumber;
        public string DialogueId, Path, Speaker, Source, Memo;
        /// <summary>Languages와 같은 순서</summary>
        public List<string> Translations = new List<string>();
    }

    public string SourceDialogue;
    public string Title;
    public readonly List<string> Languages = new List<string>();
    public readonly List<Row> Rows = new List<Row>();
    public readonly List<string> Warnings = new List<string>();

    // ------------------------------------------------------------------ 읽기

    /// <summary>
    /// 엑셀 시트를 스키마에 맞춰 해석한다. 헤더("대화 ID")가 없으면 false. (번역 시트가 아닌 엑셀)
    /// </summary>
    public static bool TryParse(XlsxReader.Sheet sheet, string fileName, out DialogueTranslationSheet result)
    {
        result = null;
        int headerIdx = sheet.Rows.FindIndex(r => r.Cells.Values.Any(v => Clean(v) == HeaderId));
        if (headerIdx < 0) return false;

        result = new DialogueTranslationSheet();
        var header = sheet.Rows[headerIdx];

        // 헤더 위쪽: 제목 / 원본 경로
        for (int i = 0; i < headerIdx; i++)
        {
            foreach (var v in sheet.Rows[i].Cells.Values)
            {
                string t = Clean(v);
                if (t.StartsWith(SourcePrefix))
                {
                    var m = JsonNameRegex.Match(t.Substring(SourcePrefix.Length));
                    if (m.Success) result.SourceDialogue = m.Groups[1].Value.Trim();
                    else if (t.Length > SourcePrefix.Length) result.SourceDialogue = t.Substring(SourcePrefix.Length).Trim();
                }
                else if (result.Title == null && t.EndsWith("번역")) result.Title = t;
            }
        }

        if (string.IsNullOrEmpty(result.SourceDialogue))
        {
            // "Sequence2Scene2_번역예시.xlsx" → "Sequence2Scene2"
            string baseName = Path.GetFileNameWithoutExtension(fileName ?? "");
            int us = baseName.IndexOf('_');
            result.SourceDialogue = us > 0 ? baseName.Substring(0, us) : baseName;
            result.Warnings.Add($"'{SourcePrefix}' 행이 없어 파일 이름으로 대상 JSON을 추정함: {result.SourceDialogue}");
        }

        // 헤더 → 열 번호
        int colId = -1, colPath = -1, colSpeaker = -1, colSource = -1, colMemo = -1;
        var langCols = new List<int>();
        foreach (var kv in header.Cells.OrderBy(k => k.Key))
        {
            string h = Clean(kv.Value);
            if (h.Length == 0) continue;

            if (h == HeaderId) colId = kv.Key;
            else if (h == HeaderPath) colPath = kv.Key;
            else if (h == HeaderSpeaker) colSpeaker = kv.Key;
            else if (h.Contains("메모")) colMemo = kv.Key;
            else
            {
                var m = LangCodeRegex.Match(h);
                string code = m.Success ? NormalizeLang(m.Groups[1].Value) : null;
                if (h == HeaderSource || code == "ko") colSource = kv.Key;
                else if (code != null)
                {
                    if (result.Languages.Contains(code)) { result.Warnings.Add($"언어 열 '{h}'가 중복됨 → 무시"); continue; }
                    result.Languages.Add(code);
                    langCols.Add(kv.Key);
                }
                else result.Warnings.Add($"알 수 없는 헤더 '{h}' → 무시 (언어 열이면 '일본어 (ja)'처럼 괄호에 코드를 넣으세요)");
            }
        }

        if (colPath < 0) result.Warnings.Add($"'{HeaderPath}' 열이 없음");
        if (colSource < 0) result.Warnings.Add($"'{HeaderSource}' 열이 없음");

        for (int i = headerIdx + 1; i < sheet.Rows.Count; i++)
        {
            var r = sheet.Rows[i];
            string id = Clean(r.Get(colId)), path = Clean(r.Get(colPath));
            if (id.Length == 0 && path.Length == 0) continue; // 빈 행

            var row = new Row
            {
                RowNumber = r.Number,
                DialogueId = id,
                Path = path,
                Speaker = Clean(r.Get(colSpeaker)),
                Source = Text(r.Get(colSource)),
                Memo = Text(r.Get(colMemo)),
            };
            foreach (int c in langCols) row.Translations.Add(Text(r.Get(c)));
            result.Rows.Add(row);
        }
        return true;
    }

    // ------------------------------------------------------------------ 쓰기

    /// <summary>스키마대로 xlsx 바이트를 만든다.</summary>
    public byte[] ToXlsx(string sourceJsonAssetPath)
    {
        var rows = new List<IList<string>>();
        int colCount = 4 + Languages.Count + 1;

        IList<string> Line(params string[] cells)
        {
            var l = new List<string>(cells);
            while (l.Count < colCount) l.Add(null);
            return l;
        }

        rows.Add(Line());                                                       // 1
        rows.Add(Line(Title ?? MakeTitle(SourceDialogue)));                     // 2
        rows.Add(Line($"{SourcePrefix} {sourceJsonAssetPath}"));                // 3
        rows.Add(Line($"{string.Join("·", Languages.Select(LanguageHeaderName).Select(n => n.Split(' ')[0]))} 칸에 번역을 입력하세요. 대화 ID·문구 위치·화자·한국어 원문은 유지하세요.")); // 4
        rows.Add(Line("문구 위치의 숫자는 0부터 시작합니다. 메모 칸은 선택 사항입니다."));      // 5
        const int headerRow = 6;

        var header = new List<string> { HeaderId, HeaderPath, HeaderSpeaker, HeaderSource };
        header.AddRange(Languages.Select(LanguageHeaderName));
        header.Add(HeaderMemo);
        rows.Add(header);

        foreach (var r in Rows)
        {
            var l = new List<string> { r.DialogueId, r.Path, r.Speaker, r.Source };
            for (int i = 0; i < Languages.Count; i++) l.Add(i < r.Translations.Count ? r.Translations[i] : null);
            l.Add(r.Memo);
            rows.Add(l);
        }

        var widths = new List<double> { 22, 20, 12, 45 };
        widths.AddRange(Languages.Select(_ => 45.0));
        widths.Add(30);

        return XlsxWriter.Build(rows, new XlsxWriter.Options
        {
            SheetName = SheetName,
            ColumnWidths = widths.ToArray(),
            FreezeRows = headerRow,
            FilterHeaderRow = headerRow,
            StyleOf = (r, c) =>
                r == 2 && c == 0 ? XlsxWriter.Style.Title :
                (r == 3 || r == 4 || r == 5) && c == 0 ? XlsxWriter.Style.Note :
                r == headerRow ? XlsxWriter.Style.Header :
                r > headerRow && c >= 3 ? XlsxWriter.Style.Wrap :
                XlsxWriter.Style.Normal,
        });
    }

    public static string LanguageHeaderName(string code)
        => KoreanLanguageNames.TryGetValue(code, out var n) ? $"{n} ({code})" : $"{code} ({code})";

    /// <summary>"Sequence2Scene2" → "시퀀스 2 · 장면 2 대사 번역"</summary>
    public static string MakeTitle(string dialogueName)
    {
        var m = Regex.Match(dialogueName ?? "", @"S[a-z]*quence(\d+)Scen[a-z]*?(\d+)(.*)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            string extra = m.Groups[3].Value.Trim('_', ' ');
            return $"시퀀스 {m.Groups[1].Value} · 장면 {m.Groups[2].Value}{(extra.Length > 0 ? " " + extra : "")} 대사 번역";
        }
        return $"{dialogueName} 대사 번역";
    }

    public static string NormalizeLang(string code) => code.Trim().ToLowerInvariant().Replace('_', '-');

    /// <summary>ID/경로/헤더용: 앞뒤 공백 제거</summary>
    private static string Clean(string s) => (s ?? "").Trim();

    /// <summary>본문용: 줄바꿈은 유지하고 앞뒤 공백만 제거</summary>
    private static string Text(string s) => (s ?? "").Replace("\r\n", "\n").Trim();
}
