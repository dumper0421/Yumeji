using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

/// <summary>
/// 시트 1장짜리 .xlsx를 만드는 최소 라이터. (에디터 전용)
/// 모든 값은 문자열(inlineStr)로 쓴다.
/// </summary>
public static class XlsxWriter
{
    /// <summary>셀 서식 번호 (styles.xml cellXfs 순서)</summary>
    public enum Style { Normal = 0, Header = 1, Wrap = 2, Title = 3, Note = 4 }

    public class Options
    {
        public string SheetName = "Sheet1";
        /// <summary>열 너비 (문자 수 단위)</summary>
        public double[] ColumnWidths;
        /// <summary>이 행(1부터)까지 고정. 0이면 고정 안 함</summary>
        public int FreezeRows;
        /// <summary>자동 필터를 걸 헤더 행(1부터). 0이면 안 걸음</summary>
        public int FilterHeaderRow;
        /// <summary>(행 1부터, 열 0부터) → 서식</summary>
        public Func<int, int, Style> StyleOf = (r, c) => Style.Normal;
    }

    static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>rows[행][열] 을 xlsx 바이트로 만든다. (행 0 = 엑셀 1행)</summary>
    public static byte[] Build(IList<IList<string>> rows, Options opt)
    {
        int colCount = rows.Count == 0 ? 1 : Math.Max(1, rows.Max(r => r?.Count ?? 0));

        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                Put(zip, "[Content_Types].xml", new XDocument(new XElement(Ct + "Types",
                    new XElement(Ct + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(Ct + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                    new XElement(Ct + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                    new XElement(Ct + "Override", new XAttribute("PartName", "/xl/worksheets/sheet1.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")),
                    new XElement(Ct + "Override", new XAttribute("PartName", "/xl/styles.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")))));

                Put(zip, "_rels/.rels", new XDocument(new XElement(PkgRel + "Relationships",
                    new XElement(PkgRel + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"), new XAttribute("Target", "xl/workbook.xml")))));

                Put(zip, "xl/_rels/workbook.xml.rels", new XDocument(new XElement(PkgRel + "Relationships",
                    new XElement(PkgRel + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"), new XAttribute("Target", "worksheets/sheet1.xml")),
                    new XElement(PkgRel + "Relationship", new XAttribute("Id", "rId2"), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"), new XAttribute("Target", "styles.xml")))));

                var workbook = new XElement(Main + "workbook", new XAttribute(XNamespace.Xmlns + "r", Rel),
                    new XElement(Main + "sheets",
                        new XElement(Main + "sheet", new XAttribute("name", opt.SheetName), new XAttribute("sheetId", 1), new XAttribute(Rel + "id", "rId1"))));
                if (opt.FilterHeaderRow > 0 && rows.Count >= opt.FilterHeaderRow)
                {
                    workbook.Add(new XElement(Main + "definedNames",
                        new XElement(Main + "definedName", new XAttribute("name", "_xlnm._FilterDatabase"), new XAttribute("localSheetId", 0), new XAttribute("hidden", 1),
                            $"'{opt.SheetName.Replace("'", "''")}'!$A${opt.FilterHeaderRow}:${ColumnName(colCount - 1)}${Math.Max(rows.Count, opt.FilterHeaderRow)}")));
                }
                Put(zip, "xl/workbook.xml", new XDocument(workbook));

                Put(zip, "xl/styles.xml", new XDocument(BuildStyles()));
                Put(zip, "xl/worksheets/sheet1.xml", new XDocument(BuildSheet(rows, colCount, opt)));
            }
            return ms.ToArray();
        }
    }

    private static XElement BuildSheet(IList<IList<string>> rows, int colCount, Options opt)
    {
        var ws = new XElement(Main + "worksheet", new XAttribute(XNamespace.Xmlns + "r", Rel));

        var view = new XElement(Main + "sheetView", new XAttribute("workbookViewId", 0));
        if (opt.FreezeRows > 0)
        {
            view.Add(new XElement(Main + "pane",
                new XAttribute("ySplit", opt.FreezeRows),
                new XAttribute("topLeftCell", "A" + (opt.FreezeRows + 1)),
                new XAttribute("activePane", "bottomLeft"),
                new XAttribute("state", "frozen")));
        }
        ws.Add(new XElement(Main + "sheetViews", view));
        ws.Add(new XElement(Main + "sheetFormatPr", new XAttribute("defaultRowHeight", 16.5)));

        if (opt.ColumnWidths != null && opt.ColumnWidths.Length > 0)
        {
            var cols = new XElement(Main + "cols");
            for (int i = 0; i < opt.ColumnWidths.Length; i++)
                cols.Add(new XElement(Main + "col", new XAttribute("min", i + 1), new XAttribute("max", i + 1),
                    new XAttribute("width", opt.ColumnWidths[i]), new XAttribute("customWidth", 1)));
            ws.Add(cols);
        }

        var data = new XElement(Main + "sheetData");
        for (int r = 0; r < rows.Count; r++)
        {
            var src = rows[r];
            var rowEl = new XElement(Main + "row", new XAttribute("r", r + 1));
            if (src != null)
            {
                for (int c = 0; c < src.Count; c++)
                {
                    string value = src[c];
                    var style = opt.StyleOf(r + 1, c);
                    if (string.IsNullOrEmpty(value) && style == Style.Normal) continue;

                    var cell = new XElement(Main + "c", new XAttribute("r", ColumnName(c) + (r + 1)));
                    if (style != Style.Normal) cell.Add(new XAttribute("s", (int)style));
                    if (!string.IsNullOrEmpty(value))
                    {
                        cell.Add(new XAttribute("t", "inlineStr"),
                            new XElement(Main + "is",
                                new XElement(Main + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), CleanXml(value))));
                    }
                    rowEl.Add(cell);
                }
            }
            data.Add(rowEl);
        }
        ws.Add(data);

        if (opt.FilterHeaderRow > 0 && rows.Count >= opt.FilterHeaderRow)
            ws.Add(new XElement(Main + "autoFilter",
                new XAttribute("ref", $"A{opt.FilterHeaderRow}:{ColumnName(colCount - 1)}{Math.Max(rows.Count, opt.FilterHeaderRow)}")));

        return ws;
    }

    private static XElement BuildStyles()
    {
        XElement Font(bool bold, double size, string color = null)
        {
            var f = new XElement(Main + "font");
            if (bold) f.Add(new XElement(Main + "b"));
            f.Add(new XElement(Main + "sz", new XAttribute("val", size)));
            if (color != null) f.Add(new XElement(Main + "color", new XAttribute("rgb", color)));
            f.Add(new XElement(Main + "name", new XAttribute("val", "맑은 고딕")));
            return f;
        }

        XElement Xf(int font, int fill, bool wrap)
        {
            var xf = new XElement(Main + "xf", new XAttribute("numFmtId", 0), new XAttribute("fontId", font),
                new XAttribute("fillId", fill), new XAttribute("borderId", 0), new XAttribute("xfId", 0));
            if (font != 0) xf.Add(new XAttribute("applyFont", 1));
            if (fill != 0) xf.Add(new XAttribute("applyFill", 1));
            xf.Add(new XAttribute("applyAlignment", 1),
                new XElement(Main + "alignment", new XAttribute("vertical", "top"), new XAttribute("wrapText", wrap ? 1 : 0)));
            return xf;
        }

        return new XElement(Main + "styleSheet",
            new XElement(Main + "fonts", new XAttribute("count", 4),
                Font(false, 11), Font(true, 11, "FFFFFFFF"), Font(true, 14), Font(false, 10, "FF666666")),
            new XElement(Main + "fills", new XAttribute("count", 3),
                new XElement(Main + "fill", new XElement(Main + "patternFill", new XAttribute("patternType", "none"))),
                new XElement(Main + "fill", new XElement(Main + "patternFill", new XAttribute("patternType", "gray125"))),
                new XElement(Main + "fill", new XElement(Main + "patternFill", new XAttribute("patternType", "solid"),
                    new XElement(Main + "fgColor", new XAttribute("rgb", "FF4472C4")), new XElement(Main + "bgColor", new XAttribute("indexed", 64))))),
            new XElement(Main + "borders", new XAttribute("count", 1),
                new XElement(Main + "border", new XElement(Main + "left"), new XElement(Main + "right"), new XElement(Main + "top"), new XElement(Main + "bottom"), new XElement(Main + "diagonal"))),
            new XElement(Main + "cellStyleXfs", new XAttribute("count", 1),
                new XElement(Main + "xf", new XAttribute("numFmtId", 0), new XAttribute("fontId", 0), new XAttribute("fillId", 0), new XAttribute("borderId", 0))),
            new XElement(Main + "cellXfs", new XAttribute("count", 5),
                Xf(0, 0, false),   // Normal
                Xf(1, 2, true),    // Header
                Xf(0, 0, true),    // Wrap
                Xf(2, 0, false),   // Title
                Xf(3, 0, false)),  // Note
            new XElement(Main + "cellStyles", new XAttribute("count", 1),
                new XElement(Main + "cellStyle", new XAttribute("name", "Normal"), new XAttribute("xfId", 0), new XAttribute("builtinId", 0))));
    }

    /// <summary>0 → "A", 26 → "AA"</summary>
    public static string ColumnName(int index)
    {
        var sb = new StringBuilder();
        index++;
        while (index > 0)
        {
            int m = (index - 1) % 26;
            sb.Insert(0, (char)('A' + m));
            index = (index - 1) / 26;
        }
        return sb.ToString();
    }

    /// <summary>XML에 넣을 수 없는 제어 문자 제거</summary>
    private static string CleanXml(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
            if (ch == '\t' || ch == '\n' || ch == '\r' || ch >= 0x20) sb.Append(ch);
        return sb.ToString();
    }

    private static void Put(ZipArchive zip, string path, XDocument doc)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using (var s = entry.Open())
        using (var w = new StreamWriter(s, new UTF8Encoding(false)))
        {
            w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n");
            w.Write(doc.Root.ToString(SaveOptions.DisableFormatting));
        }
    }
}
