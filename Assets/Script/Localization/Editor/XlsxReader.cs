using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

/// <summary>
/// 외부 라이브러리 없이 .xlsx 첫 번째 시트를 읽는 최소 리더. (에디터 전용)
/// 공유 문자열, 인라인 문자열, 서식 있는 텍스트(run), 일본어 후리가나(rPh 제외)를 처리한다.
/// </summary>
public static class XlsxReader
{
    public class Row
    {
        /// <summary>엑셀 행 번호 (1부터)</summary>
        public int Number;
        /// <summary>열 인덱스(0 = A) → 값</summary>
        public readonly Dictionary<int, string> Cells = new Dictionary<int, string>();

        public string Get(int col) => col >= 0 && Cells.TryGetValue(col, out var v) ? v : null;
        public bool IsEmpty => Cells.Values.All(string.IsNullOrWhiteSpace);
    }

    public class Sheet
    {
        public string Name;
        public readonly List<Row> Rows = new List<Row>();
    }

    /// <summary>파일을 읽는다. 엑셀에서 열려 있어도 읽을 수 있도록 공유 모드로 연다.</summary>
    public static Sheet ReadFirstSheet(string path)
    {
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var ms = new MemoryStream();
            fs.CopyTo(ms);
            ms.Position = 0;
            return ReadFirstSheet(ms);
        }
    }

    public static Sheet ReadFirstSheet(Stream stream)
    {
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            var workbook = LoadXml(zip, "xl/workbook.xml") ?? throw new InvalidDataException("xl/workbook.xml 이 없습니다 (xlsx 파일이 아님)");
            var rels = LoadRelationships(zip, "xl/_rels/workbook.xml.rels");

            var firstSheet = workbook.Descendants().FirstOrDefault(e => e.Name.LocalName == "sheet")
                             ?? throw new InvalidDataException("시트가 없습니다");

            string relId = firstSheet.Attributes().FirstOrDefault(a => a.Name.LocalName == "id")?.Value;
            string sheetPath = relId != null && rels.TryGetValue(relId, out var target) ? ResolveTarget(target) : "xl/worksheets/sheet1.xml";

            string sharedPath = rels.Values.Where(t => t.EndsWith("sharedStrings.xml", StringComparison.OrdinalIgnoreCase))
                                    .Select(ResolveTarget).FirstOrDefault() ?? "xl/sharedStrings.xml";
            var shared = ReadSharedStrings(LoadXml(zip, sharedPath));

            var sheetXml = LoadXml(zip, sheetPath) ?? throw new InvalidDataException($"{sheetPath} 가 없습니다");
            var sheet = new Sheet { Name = firstSheet.Attribute("name")?.Value };

            int autoRow = 0;
            foreach (var rowEl in sheetXml.Descendants().Where(e => e.Name.LocalName == "row"))
            {
                var row = new Row { Number = int.TryParse(rowEl.Attribute("r")?.Value, out var rn) ? rn : autoRow + 1 };
                autoRow = row.Number;

                int autoCol = -1;
                foreach (var c in rowEl.Elements().Where(e => e.Name.LocalName == "c"))
                {
                    string r = c.Attribute("r")?.Value;
                    int col = r != null ? ColumnIndex(r) : autoCol + 1;
                    autoCol = col;

                    string value = CellValue(c, shared);
                    if (value != null) row.Cells[col] = value;
                }
                sheet.Rows.Add(row);
            }
            return sheet;
        }
    }

    private static string CellValue(XElement c, List<string> shared)
    {
        string type = c.Attribute("t")?.Value;
        var v = c.Elements().FirstOrDefault(e => e.Name.LocalName == "v");

        switch (type)
        {
            case "s":
                return v != null && int.TryParse(v.Value, out var idx) && idx >= 0 && idx < shared.Count ? shared[idx] : null;
            case "inlineStr":
                var isEl = c.Elements().FirstOrDefault(e => e.Name.LocalName == "is");
                return isEl != null ? RichText(isEl) : null;
            case "b":
                return v == null ? null : (v.Value == "1" ? "TRUE" : "FALSE");
            default: // n, str, e
                return v?.Value;
        }
    }

    private static List<string> ReadSharedStrings(XDocument doc)
    {
        var list = new List<string>();
        if (doc == null) return list;
        foreach (var si in doc.Root.Elements().Where(e => e.Name.LocalName == "si"))
            list.Add(RichText(si));
        return list;
    }

    /// <summary>&lt;si&gt;/&lt;is&gt; 안의 텍스트를 이어 붙인다. 후리가나(rPh) 안의 텍스트는 제외.</summary>
    private static string RichText(XElement el)
    {
        var sb = new StringBuilder();
        foreach (var t in el.Descendants().Where(e => e.Name.LocalName == "t"))
        {
            if (t.Ancestors().Any(a => a.Name.LocalName == "rPh")) continue;
            sb.Append(t.Value);
        }
        return sb.ToString().Replace("\r\n", "\n");
    }

    /// <summary>"AB12" → 27</summary>
    public static int ColumnIndex(string cellRef)
    {
        int col = 0;
        foreach (char ch in cellRef)
        {
            if (ch >= 'A' && ch <= 'Z') col = col * 26 + (ch - 'A' + 1);
            else if (ch >= 'a' && ch <= 'z') col = col * 26 + (ch - 'a' + 1);
            else break;
        }
        return col - 1;
    }

    private static string ResolveTarget(string target)
    {
        target = target.Replace('\\', '/');
        if (target.StartsWith("/")) return target.TrimStart('/');
        return "xl/" + target;
    }

    private static Dictionary<string, string> LoadRelationships(ZipArchive zip, string path)
    {
        var map = new Dictionary<string, string>();
        var doc = LoadXml(zip, path);
        if (doc == null) return map;
        foreach (var rel in doc.Root.Elements().Where(e => e.Name.LocalName == "Relationship"))
        {
            string id = rel.Attribute("Id")?.Value, target = rel.Attribute("Target")?.Value;
            if (id != null && target != null) map[id] = target;
        }
        return map;
    }

    private static XDocument LoadXml(ZipArchive zip, string path)
    {
        var entry = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, path, StringComparison.OrdinalIgnoreCase));
        if (entry == null) return null;
        using (var s = entry.Open())
            return XDocument.Load(s, LoadOptions.PreserveWhitespace);
    }
}
