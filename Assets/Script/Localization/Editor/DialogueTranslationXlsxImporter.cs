using System;
using System.IO;
using System.Linq;
using UnityEditor.AssetImporters;
using UnityEngine;

/// <summary>
/// .xlsx 번역 시트를 번역 테이블 에셋으로 자동 변환한다. 엑셀 파일을 저장하면 유니티가 알아서 다시 임포트한다.
///  - 대사 시트("대화 ID" 열이 있음) → DialogueLocalizationTable   (Assets/Resources/Localization/Dialogues/)
///  - 아이템·메뉴 시트("한국어 원문" 열만 있음) → TextLocalizationTable  (Assets/Resources/Localization/Items/, UI/)
/// 번역 시트 스키마가 아닌 엑셀은 빈 TextAsset으로 임포트된다. (다른 엑셀 파일에는 영향 없음)
/// </summary>
[ScriptedImporter(2, "xlsx")]
public class DialogueTranslationXlsxImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext ctx)
    {
        string fileName = Path.GetFileName(ctx.assetPath);

        // 엑셀이 열려 있을 때 생기는 잠금 파일(~$xxx.xlsx)은 건너뜀
        if (fileName.StartsWith("~$"))
        {
            SetPlaceholder(ctx);
            return;
        }

        XlsxReader.Sheet sheet;
        try
        {
            sheet = XlsxReader.ReadFirstSheet(ctx.assetPath);
        }
        catch (Exception e)
        {
            ctx.LogImportError($"[Localization] 엑셀 읽기 실패: {ctx.assetPath}\n{e.Message}");
            SetPlaceholder(ctx);
            return;
        }

        if (!DialogueTranslationSheet.TryParse(sheet, fileName, out var parsed))
        {
            // 대사 시트가 아니면 아이템·메뉴 시트인지 본다. 둘 다 아니면 일반 엑셀
            if (TextTranslationSheet.TryParse(sheet, out var textSheet))
                ImportTextTable(ctx, fileName, textSheet);
            else
                SetPlaceholder(ctx);
            return;
        }

        var table = ScriptableObject.CreateInstance<DialogueLocalizationTable>();
        table.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
        table.sourceDialogue = parsed.SourceDialogue;
        table.languages = parsed.Languages.ToList();
        table.entries = parsed.Rows.Select(r => new DialogueLocalizationTable.Entry
        {
            row = r.RowNumber,
            dialogueId = r.DialogueId,
            path = r.Path,
            speaker = r.Speaker,
            source = r.Source,
            translations = r.Translations.ToList(),
            memo = r.Memo,
        }).ToList();

        foreach (var w in parsed.Warnings)
            ctx.LogImportWarning($"[Localization] {fileName}: {w}");

        ctx.AddObjectToAsset("table", table);
        ctx.SetMainObject(table);
    }

    private static void ImportTextTable(AssetImportContext ctx, string fileName, TextTranslationSheet parsed)
    {
        var table = ScriptableObject.CreateInstance<TextLocalizationTable>();
        table.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
        table.languages = parsed.Languages.ToList();
        table.entries = parsed.Rows.Select(r => new TextLocalizationTable.Entry
        {
            row = r.RowNumber,
            key = r.Key,
            source = r.Source,
            translations = r.Translations.ToList(),
            memo = r.Memo,
        }).ToList();

        foreach (var w in parsed.Warnings)
            ctx.LogImportWarning($"[Localization] {fileName}: {w}");

        ctx.AddObjectToAsset("table", table);
        ctx.SetMainObject(table);
    }

    private static void SetPlaceholder(AssetImportContext ctx)
    {
        var text = new TextAsset("") { name = Path.GetFileNameWithoutExtension(ctx.assetPath) };
        ctx.AddObjectToAsset("text", text);
        ctx.SetMainObject(text);
    }
}
