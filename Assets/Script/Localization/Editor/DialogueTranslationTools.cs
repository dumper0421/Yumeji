using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 다국어 작업용 에디터 메뉴. (Tools/유메지 [다국어])
///  - 번역 시트 만들기·갱신: 대사 JSON → 번역 시트(.xlsx). 이미 있으면 기존 번역/메모를 유지한 채 행만 맞춘다.
///  - 번역 검사: 시트와 JSON을 비교해 빠진 문구, 바뀐 원문, 빈 번역을 콘솔에 보고.
///  - 언어: 에디터/플레이 중 표시 언어 전환 (PlayerPrefs 저장).
/// </summary>
public static class DialogueTranslationTools
{
    private const string Menu = "Tools/유메지 [다국어]/";
    private const string DialogueFolder = "Assets/Resources/Dialogues";
    private const string SheetFolder = "Assets/Resources/" + DialogueLocalization.ResourcesFolder;
    private const string ChangedMark = "⚠ 원문 변경됨";

    [Serializable]
    private class DialogueArrayWrapper { public Dialogue[] dialogues; }

    // ================================================================== 시트 만들기·갱신

    [MenuItem(Menu + "번역 시트 만들기·갱신 (선택한 대사 JSON)", false, 1)]
    [MenuItem("Assets/유메지 다국어/번역 시트 만들기·갱신", false, 2000)]
    private static void ExportSelected()
    {
        var names = SelectedDialogueNames();
        if (names.Count == 0)
        {
            EditorUtility.DisplayDialog("번역 시트", $"Project 창에서 {DialogueFolder} 안의 대사 JSON을 선택하세요.", "확인");
            return;
        }
        ExportMany(names);
    }

    [MenuItem(Menu + "번역 시트 만들기·갱신 (전체 대사 JSON)", false, 2)]
    private static void ExportAll()
    {
        var names = AllDialogueNames();
        if (!EditorUtility.DisplayDialog("번역 시트",
                $"대사 JSON {names.Count}개의 번역 시트를 만들거나 갱신합니다.\n" +
                $"저장 위치: {SheetFolder}\n\n이미 입력된 번역과 메모는 유지됩니다. (엑셀에서 열려 있는 파일은 닫아주세요)",
                "진행", "취소"))
            return;
        ExportMany(names);
    }

    private static void ExportMany(List<string> names)
    {
        var log = new StringBuilder();
        int ok = 0, fail = 0;
        try
        {
            AssetDatabase.StartAssetEditing();
            for (int i = 0; i < names.Count; i++)
            {
                EditorUtility.DisplayProgressBar("번역 시트", names[i], (float)i / names.Count);
                try
                {
                    log.AppendLine(ExportSheet(names[i], importNow: false));
                    ok++;
                }
                catch (Exception e)
                {
                    fail++;
                    log.AppendLine($"✗ {names[i]}: {e.Message}");
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorUtility.ClearProgressBar();
            AssetDatabase.Refresh();
        }

        string summary = $"[Localization] 번역 시트 {ok}개 완료{(fail > 0 ? $", {fail}개 실패" : "")}\n{log}";
        if (fail > 0) Debug.LogWarning(summary); else Debug.Log(summary);
    }

    /// <summary>
    /// 대사 JSON 하나의 번역 시트를 만들거나 갱신한다. 결과 한 줄 요약을 돌려준다.
    /// </summary>
    public static string ExportSheet(string dialogueName, bool importNow = true)
    {
        string jsonPath = $"{DialogueFolder}/{dialogueName}.json";
        var dialogues = LoadSourceDialogues(jsonPath);

        // 기존 시트 (파일명이 달라도 '원본:' 기준으로 찾음)
        string sheetPath = FindSheetPath(dialogueName);
        DialogueTranslationSheet old = null;
        if (sheetPath != null)
        {
            var oldSheet = XlsxReader.ReadFirstSheet(sheetPath);
            DialogueTranslationSheet.TryParse(oldSheet, Path.GetFileName(sheetPath), out old);
        }
        sheetPath ??= $"{SheetFolder}/{dialogueName}.xlsx";

        var sheet = new DialogueTranslationSheet { SourceDialogue = dialogueName, Title = old?.Title };
        if (old != null) sheet.Languages.AddRange(old.Languages);
        foreach (var lang in DialogueTranslationSheet.DefaultLanguages)
            if (!sheet.Languages.Contains(lang)) sheet.Languages.Add(lang);

        // 기존 행 조회: (대화 ID + 줄/선택지 번호) 우선, 없으면 한국어 원문으로
        var oldByKey = new Dictionary<string, DialogueTranslationSheet.Row>();
        var oldBySource = new Dictionary<string, DialogueTranslationSheet.Row>();
        if (old != null)
        {
            foreach (var r in old.Rows)
            {
                if (DialogueLocalization.TryParsePath(r.Path, out _, out bool isOpt, out int sub))
                    oldByKey[Key(r.DialogueId, isOpt, sub)] = r;
                if (!string.IsNullOrEmpty(r.Source) && !oldBySource.ContainsKey(r.Source))
                    oldBySource[r.Source] = r;
            }
        }
        var used = new HashSet<DialogueTranslationSheet.Row>();
        int changed = 0, added = 0;

        void AddRow(Dialogue d, int index, bool isOption, int sub, string text)
        {
            var row = new DialogueTranslationSheet.Row
            {
                DialogueId = d.id,
                Path = DialogueLocalization.MakePath(index, isOption, sub),
                Speaker = d.speaker,
                Source = text,
            };

            bool byKey = oldByKey.TryGetValue(Key(d.id, isOption, sub), out var prev);
            if (!byKey) oldBySource.TryGetValue(text, out prev);

            if (prev != null)
            {
                used.Add(prev);
                row.Memo = prev.Memo;
                foreach (var lang in sheet.Languages)
                {
                    int oi = old.Languages.IndexOf(lang);
                    row.Translations.Add(oi >= 0 && oi < prev.Translations.Count ? prev.Translations[oi] : "");
                }

                bool hasTranslation = row.Translations.Any(t => !string.IsNullOrEmpty(t));
                if (!DialogueLocalization.SameText(prev.Source, text) && hasTranslation
                    && (row.Memo == null || !row.Memo.Contains(ChangedMark)))
                {
                    row.Memo = $"{ChangedMark} (이전: {prev.Source})" + (string.IsNullOrEmpty(row.Memo) ? "" : "\n" + row.Memo);
                    changed++;
                }
            }
            else
            {
                foreach (var _ in sheet.Languages) row.Translations.Add("");
                added++;
            }
            sheet.Rows.Add(row);
        }

        for (int i = 0; i < dialogues.Length; i++)
        {
            var d = dialogues[i];
            if (d == null) continue;
            if (d.lines != null)
                for (int j = 0; j < d.lines.Length; j++)
                    if (!string.IsNullOrEmpty(d.lines[j]?.text)) AddRow(d, i, false, j, d.lines[j].text);
            if (d.options != null)
                for (int j = 0; j < d.options.Length; j++)
                    if (!string.IsNullOrEmpty(d.options[j]?.text)) AddRow(d, i, true, j, d.options[j].text);
        }

        int removed = old == null ? 0 : old.Rows.Count(r => !used.Contains(r) && r.Translations.Any(t => !string.IsNullOrEmpty(t)));

        Directory.CreateDirectory(Path.GetDirectoryName(sheetPath));
        try
        {
            File.WriteAllBytes(sheetPath, sheet.ToXlsx(jsonPath));
        }
        catch (IOException e)
        {
            throw new IOException($"'{sheetPath}' 저장 실패 — 엑셀에서 열려 있으면 닫고 다시 시도하세요. ({e.Message})");
        }
        if (importNow) AssetDatabase.ImportAsset(sheetPath);

        string state = old == null ? "새로 만듦" : "갱신";
        return $"✓ {dialogueName} → {sheetPath} ({state}, {sheet.Rows.Count}행"
               + (old != null ? $", 추가 {added}" : "")
               + (changed > 0 ? $", 원문 변경 {changed}" : "")
               + (removed > 0 ? $", JSON에서 사라져 삭제된 번역 {removed}" : "") + ")";
    }

    // ================================================================== 검사

    [MenuItem(Menu + "번역 검사 (전체)", false, 20)]
    public static void ValidateAll()
    {
        var sb = new StringBuilder();
        int problems = 0;

        var tables = AssetDatabase.FindAssets("t:DialogueLocalizationTable")
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(p => (path: p, table: AssetDatabase.LoadAssetAtPath<DialogueLocalizationTable>(p)))
            .Where(t => t.table != null)
            .OrderBy(t => t.table.sourceDialogue)
            .ToList();

        foreach (var (path, table) in tables)
        {
            if (!path.StartsWith(SheetFolder + "/"))
            {
                problems++;
                sb.AppendLine($"✗ {path}: {SheetFolder} 밖에 있어 게임에서 읽히지 않음");
            }

            string jsonPath = $"{DialogueFolder}/{table.sourceDialogue}.json";
            Dialogue[] dialogues;
            try { dialogues = LoadSourceDialogues(jsonPath); }
            catch (Exception e)
            {
                problems++;
                sb.AppendLine($"✗ {path}: 원본 JSON '{jsonPath}'을 읽을 수 없음 ({e.Message})");
                continue;
            }

            var result = DialogueLocalization.Apply(table, dialogues);
            string empty = string.Join(", ", result.emptyCount.Select(kv => $"{kv.Key} 빈칸 {kv.Value}"));
            bool bad = result.warnings.Count > 0 || result.missingRows.Count > 0;
            if (bad) problems++;

            sb.AppendLine($"{(bad ? "✗" : "✓")} {table.sourceDialogue} ({Path.GetFileName(path)}) — 적용 {result.applied}행, {empty}"
                          + (result.missingRows.Count > 0 ? $", 시트에 없는 문구 {result.missingRows.Count}" : ""));
            foreach (var w in result.warnings) sb.AppendLine("    - " + w);
            foreach (var m in result.missingRows) sb.AppendLine("    - 시트에 없음: " + m);
        }

        var covered = new HashSet<string>(tables.Select(t => t.table.sourceDialogue));
        var noSheet = AllDialogueNames().Where(n => !covered.Contains(n)).ToList();
        if (noSheet.Count > 0) sb.AppendLine($"· 번역 시트가 없는 대사 JSON {noSheet.Count}개: {string.Join(", ", noSheet)}");

        string head = $"[Localization] 번역 검사: 시트 {tables.Count}개, 문제 있는 시트 {problems}개" +
                      (problems > 0 ? " (시트에 없는 문구는 '번역 시트 만들기·갱신'으로 채울 수 있음)" : "");
        if (problems > 0) Debug.LogWarning(head + "\n" + sb); else Debug.Log(head + "\n" + sb);
    }

    // ================================================================== 언어 전환

    [MenuItem(Menu + "언어/한국어", false, 40)] private static void LangKo() => LocalizationManager.SetLanguage("ko");
    [MenuItem(Menu + "언어/日本語", false, 41)] private static void LangJa() => LocalizationManager.SetLanguage("ja");
    [MenuItem(Menu + "언어/English", false, 42)] private static void LangEn() => LocalizationManager.SetLanguage("en");

    [MenuItem(Menu + "언어/한국어", true)] private static bool LangKoCheck() => Check("ko", "한국어");
    [MenuItem(Menu + "언어/日本語", true)] private static bool LangJaCheck() => Check("ja", "日本語");
    [MenuItem(Menu + "언어/English", true)] private static bool LangEnCheck() => Check("en", "English");

    private static bool Check(string code, string label)
    {
        UnityEditor.Menu.SetChecked(Menu + "언어/" + label, LocalizationManager.CurrentLanguage == code);
        return true;
    }

    // ================================================================== 유틸

    private static string Key(string id, bool isOption, int sub) => $"{id}/{(isOption ? "o" : "l")}{sub}";

    private static Dialogue[] LoadSourceDialogues(string jsonPath)
    {
        if (!File.Exists(jsonPath)) throw new FileNotFoundException($"{jsonPath} 없음");
        var wrapper = JsonUtility.FromJson<DialogueArrayWrapper>("{\"dialogues\":" + File.ReadAllText(jsonPath) + "}");
        return wrapper?.dialogues ?? Array.Empty<Dialogue>();
    }

    private static string FindSheetPath(string dialogueName)
    {
        return AssetDatabase.FindAssets("t:DialogueLocalizationTable", new[] { SheetFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => AssetDatabase.LoadAssetAtPath<DialogueLocalizationTable>(p)?.sourceDialogue == dialogueName);
    }

    private static List<string> AllDialogueNames()
    {
        if (!Directory.Exists(DialogueFolder)) return new List<string>();
        return Directory.GetFiles(DialogueFolder, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(n => n)
            .ToList();
    }

    private static List<string> SelectedDialogueNames()
    {
        return Selection.objects
            .Select(AssetDatabase.GetAssetPath)
            .Where(p => p.StartsWith(DialogueFolder + "/") && p.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileNameWithoutExtension)
            .Distinct()
            .ToList();
    }
}
