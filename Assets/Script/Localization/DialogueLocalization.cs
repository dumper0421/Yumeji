using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// 번역 테이블(DialogueLocalizationTable)을 로드한 대사(Dialogue[])에 붙인다.
///
/// 원문 JSON의 text는 절대 바꾸지 않는다.
///  - 컨트롤러들이 선택지 한국어 문구로 분기(switch)하고, 화자명을 초상화 키로 쓰기 때문.
///  - 번역은 DialogueLine/DialogueOption의 번역 사전에만 들어가고, 화면 표시(DisplayText)에만 쓰인다.
/// </summary>
public static class DialogueLocalization
{
    /// <summary>번역 시트(.xlsx)를 두는 Resources 하위 폴더.</summary>
    public const string ResourcesFolder = "Localization/Dialogues";

    private static readonly Regex PathRegex =
        new Regex(@"^\s*\[(\d+)\]\s*\.\s*(lines|options)\s*\[(\d+)\]\s*\.\s*text\s*$", RegexOptions.IgnoreCase);

    public class Result
    {
        public DialogueLocalizationTable table;
        public int applied;
        public readonly List<string> warnings = new List<string>();
        /// <summary>시트에 행이 없는 JSON 문구 (경로)</summary>
        public readonly List<string> missingRows = new List<string>();
        /// <summary>언어별 번역이 비어 있는 행 수</summary>
        public readonly Dictionary<string, int> emptyCount = new Dictionary<string, int>();
    }

    /// <summary>문구 위치 문자열 파싱. "[6].lines[1].text" → (6, false, 1)</summary>
    public static bool TryParsePath(string path, out int dialogueIndex, out bool isOption, out int subIndex)
    {
        dialogueIndex = subIndex = -1;
        isOption = false;
        if (string.IsNullOrEmpty(path)) return false;

        var m = PathRegex.Match(path);
        if (!m.Success) return false;

        dialogueIndex = int.Parse(m.Groups[1].Value);
        isOption = m.Groups[2].Value.ToLowerInvariant() == "options";
        subIndex = int.Parse(m.Groups[3].Value);
        return true;
    }

    public static string MakePath(int dialogueIndex, bool isOption, int subIndex)
        => $"[{dialogueIndex}].{(isOption ? "options" : "lines")}[{subIndex}].text";

    /// <summary>
    /// Resources/Localization/Dialogues 에서 sourceDialogue가 일치하는 테이블을 찾는다. (파일명은 상관없음)
    /// </summary>
    public static DialogueLocalizationTable FindTable(string dialogueName)
    {
        if (string.IsNullOrEmpty(dialogueName)) return null;

        // 보통은 시트 파일 이름이 JSON 이름과 같다. 이때는 그 파일 하나만 읽는다. (시트가 수십 장이라 전부 읽지 않도록)
        var direct = Resources.Load<DialogueLocalizationTable>(ResourcesFolder + "/" + dialogueName);
        if (direct != null && direct.sourceDialogue == dialogueName) return direct;

        DialogueLocalizationTable found = null;
        foreach (var t in Resources.LoadAll<DialogueLocalizationTable>(ResourcesFolder))
        {
            if (t == null || t.sourceDialogue != dialogueName) continue;
            if (found == null) found = t;
            else Debug.LogWarning($"[Localization] '{dialogueName}' 번역 시트가 여러 개입니다: {found.name}, {t.name} → {found.name} 사용");
        }
        return found;
    }

    /// <summary>
    /// 대사 배열에 번역을 붙인다. 테이블이 없으면 아무것도 하지 않는다(한국어로 표시).
    /// </summary>
    public static Result Apply(string dialogueName, Dialogue[] dialogues, bool logWarnings = true)
    {
        var table = FindTable(dialogueName);
        var result = Apply(table, dialogues);

        if (logWarnings && table != null && result.warnings.Count > 0 && Debug.isDebugBuild)
        {
            Debug.LogWarning(
                $"[Localization] {dialogueName} 번역 시트 '{table.name}' 경고 {result.warnings.Count}건\n- "
                + string.Join("\n- ", result.warnings));
        }
        return result;
    }

    public static Result Apply(DialogueLocalizationTable table, Dialogue[] dialogues)
    {
        var result = new Result { table = table };
        if (table == null || dialogues == null) return result;

        // DialogueLoader와 같은 규칙(같은 id면 뒤의 것이 이김)으로 id 조회
        var byId = new Dictionary<string, Dialogue>();
        foreach (var d in dialogues)
            if (d != null && d.id != null) byId[d.id] = d;

        foreach (var lang in table.languages) result.emptyCount[lang] = 0;

        var covered = new HashSet<string>();

        foreach (var e in table.entries)
        {
            string where = $"{e.row}행 ({e.dialogueId} {e.path})";

            if (!TryParsePath(e.path, out int dIdx, out bool isOption, out int sub))
            {
                result.warnings.Add($"{where}: 문구 위치 형식이 잘못됨 (예: [0].lines[0].text)");
                continue;
            }

            // 대화 ID 우선. ID가 비어 있을 때만 인덱스로 찾는다 (JSON 순서가 바뀌어도 안전하도록)
            Dialogue dlg = null;
            if (!string.IsNullOrEmpty(e.dialogueId))
            {
                if (!byId.TryGetValue(e.dialogueId, out dlg))
                {
                    result.warnings.Add($"{where}: JSON에 대화 ID '{e.dialogueId}'가 없음");
                    continue;
                }
            }
            else if (dIdx < dialogues.Length)
            {
                dlg = dialogues[dIdx];
            }

            if (dlg == null)
            {
                result.warnings.Add($"{where}: 대화를 찾을 수 없음");
                continue;
            }

            string sourceText;
            Dictionary<string, string> target;
            if (isOption)
            {
                if (dlg.options == null || sub >= dlg.options.Length)
                {
                    result.warnings.Add($"{where}: '{dlg.id}'에 options[{sub}]가 없음");
                    continue;
                }
                var opt = dlg.options[sub];
                sourceText = opt.text;
                target = opt.translations ??= new Dictionary<string, string>();
            }
            else
            {
                if (dlg.lines == null || sub >= dlg.lines.Length)
                {
                    result.warnings.Add($"{where}: '{dlg.id}'에 lines[{sub}]가 없음");
                    continue;
                }
                var line = dlg.lines[sub];
                sourceText = line.text;
                target = line.translations ??= new Dictionary<string, string>();
            }

            covered.Add(dlg.id + (isOption ? "/o" : "/l") + sub);

            if (!SameText(e.source, sourceText))
                result.warnings.Add($"{where}: 한국어 원문이 JSON과 다름 → 번역 확인 필요\n    시트: {e.source}\n    JSON: {sourceText}");

            for (int i = 0; i < table.languages.Count; i++)
            {
                string tr = e.GetTranslation(i);
                if (string.IsNullOrEmpty(tr))
                {
                    result.emptyCount[table.languages[i]]++;
                    continue;
                }
                target[table.languages[i]] = tr;
            }
            result.applied++;
        }

        // 시트에 빠진 JSON 문구
        for (int i = 0; i < dialogues.Length; i++)
        {
            var d = dialogues[i];
            if (d == null) continue;
            if (d.lines != null)
                for (int j = 0; j < d.lines.Length; j++)
                    if (!string.IsNullOrEmpty(d.lines[j].text) && !covered.Contains(d.id + "/l" + j))
                        result.missingRows.Add($"{d.id} {MakePath(i, false, j)}");
            if (d.options != null)
                for (int j = 0; j < d.options.Length; j++)
                    if (!string.IsNullOrEmpty(d.options[j].text) && !covered.Contains(d.id + "/o" + j))
                        result.missingRows.Add($"{d.id} {MakePath(i, true, j)}");
        }

        return result;
    }

    /// <summary>공백/줄바꿈 차이는 무시하고 비교 (엑셀에서 생기는 \r\n, 앞뒤 공백 등)</summary>
    public static bool SameText(string a, string b)
        => NormalizeForCompare(a) == NormalizeForCompare(b);

    private static string NormalizeForCompare(string s)
        => string.IsNullOrEmpty(s) ? "" : Regex.Replace(s, @"\s+", " ").Trim();
}
