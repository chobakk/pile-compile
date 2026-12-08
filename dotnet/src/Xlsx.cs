// Minimal .xlsx writer (and reader, for import): zip + SpreadsheetML by hand, no Excel needed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using System.Xml;

namespace PileCompile
{
    public static class Xlsx
    {
        // style ids: 0 plain, 1 title (bold 14), 2 header (white on #1F2937), 3 #,##0, 4 #,##0.##, 5 text (@), 6 bold, 7 bold #,##0
        public const int Plain = 0, Title = 1, Header = 2, Int = 3, Dec = 4, Text = 5, Bold = 6, BoldInt = 7;
        public class Cell { public object V; public int S; public Cell(object v, int s = 0) { V = v; S = s; } }

        const string Styles = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
<numFmts count=""1""><numFmt numFmtId=""164"" formatCode=""#,##0.##""/></numFmts>
<fonts count=""4""><font><sz val=""11""/><name val=""Vazirmatn""/></font><font><b/><sz val=""14""/><name val=""Vazirmatn""/></font>
<font><b/><sz val=""11""/><color rgb=""FFFFFFFF""/><name val=""Vazirmatn""/></font><font><b/><sz val=""11""/><name val=""Vazirmatn""/></font></fonts>
<fills count=""3""><fill><patternFill patternType=""none""/></fill><fill><patternFill patternType=""gray125""/></fill>
<fill><patternFill patternType=""solid""><fgColor rgb=""FF1F2937""/></patternFill></fill></fills>
<borders count=""1""><border/></borders><cellStyleXfs count=""1""><xf/></cellStyleXfs>
<cellXfs count=""8""><xf/><xf fontId=""1"" applyFont=""1""/>
<xf fontId=""2"" fillId=""2"" applyFont=""1"" applyFill=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
<xf numFmtId=""3"" applyNumberFormat=""1""/><xf numFmtId=""164"" applyNumberFormat=""1""/><xf numFmtId=""49"" applyNumberFormat=""1""/>
<xf fontId=""3"" applyFont=""1""/><xf fontId=""3"" numFmtId=""3"" applyFont=""1"" applyNumberFormat=""1""/></cellXfs></styleSheet>";

        static string Col(int i) { var s = ""; for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s; return s; }

        public static void Write(string path, string sheet, List<List<Cell>> rows, double[] widths, string freeze)
        {
            var x = new StringBuilder();
            x.Append(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">");
            x.Append(@"<sheetViews><sheetView rightToLeft=""1"" workbookViewId=""0"">");
            if (freeze != null)
            {
                int c = freeze[0] - 'A', r = int.Parse(freeze.Substring(1)) - 1;
                x.Append("<pane " + (c > 0 ? "xSplit=\"" + c + "\" " : "") + "ySplit=\"" + r + "\" topLeftCell=\"" + freeze + "\" activePane=\"bottomLeft\" state=\"frozen\"/>");
            }
            x.Append("</sheetView></sheetViews>");
            if (widths != null)
            {
                x.Append("<cols>");
                for (int i = 0; i < widths.Length; i++) x.Append("<col min=\"" + (i + 1) + "\" max=\"" + (i + 1) + "\" width=\"" + widths[i].ToString(CultureInfo.InvariantCulture) + "\" customWidth=\"1\"/>");
                x.Append("</cols>");
            }
            x.Append("<sheetData>");
            for (int r = 0; r < rows.Count; r++)
            {
                x.Append("<row r=\"" + (r + 1) + "\">");
                for (int c = 0; c < rows[r].Count; c++)
                {
                    var cell = rows[r][c];
                    if (cell == null || (cell.V == null && cell.S == 0)) continue;
                    string a = Col(c) + (r + 1), s = cell.S != 0 ? " s=\"" + cell.S + "\"" : "";
                    var v = cell.V;
                    if (v == null) x.Append("<c r=\"" + a + "\"" + s + "/>");
                    else if (v is string) x.Append("<c r=\"" + a + "\"" + s + " t=\"inlineStr\"><is><t xml:space=\"preserve\">" + SecurityElement.Escape((string)v) + "</t></is></c>");
                    else x.Append("<c r=\"" + a + "\"" + s + "><v>" + Convert.ToDouble(v).ToString("R", CultureInfo.InvariantCulture) + "</v></c>");
                }
                x.Append("</row>");
            }
            x.Append("</sheetData></worksheet>");
            var name = SecurityElement.Escape(new string(sheet.Where(ch => "[]:*?/\\".IndexOf(ch) < 0).ToArray()).Substring(0, Math.Min(31, sheet.Length)));
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                Put(z, "[Content_Types].xml", @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types""><Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/><Default Extension=""xml"" ContentType=""application/xml""/><Override PartName=""/xl/workbook.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml""/><Override PartName=""/xl/worksheets/sheet1.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/><Override PartName=""/xl/styles.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml""/></Types>");
                Put(z, "_rels/.rels", @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships""><Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""xl/workbook.xml""/></Relationships>");
                Put(z, "xl/workbook.xml", @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><workbook xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"" xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships""><sheets><sheet name=""" + name + @""" sheetId=""1"" r:id=""rId1""/></sheets></workbook>");
                Put(z, "xl/_rels/workbook.xml.rels", @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships""><Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet1.xml""/><Relationship Id=""rId2"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"" Target=""styles.xml""/></Relationships>");
                Put(z, "xl/styles.xml", Styles);
                Put(z, "xl/worksheets/sheet1.xml", x.ToString());
            }
            if (File.Exists(path)) File.Delete(path);  // throws if Excel has it open: caller shows "file open?"
            File.Move(tmp, path);
        }

        static void Put(ZipArchive z, string name, string text)
        {
            using (var w = new StreamWriter(z.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false))) w.Write(text);
        }

        /// <summary>utils/excel.export_table: title, date line, header, rows, totals, widths, freeze A4. kinds per column (nid = text).</summary>
        public static void ExportTable(string path, string title, List<string> headers, List<string> kinds, List<bool> totals, List<List<object>> data, string filters)
        {
            var rows = new List<List<Cell>> { new List<Cell> { new Cell(title, Title) } };
            int y, m, d;
            Jalali.FromDate(DateTime.Now, out y, out m, out d);
            rows.Add(new List<Cell> { new Cell(filters ?? string.Format("تاریخ خروجی: {0:0000}/{1:00}/{2:00} {3:HH:mm}", y, m, d, DateTime.Now)) });
            rows.Add(headers.Select(h => new Cell(h, Header)).ToList());
            foreach (var r in data)
                rows.Add(r.Select((v, i) =>
                {
                    if (v == null) return new Cell(null);
                    if (kinds[i] == "nid") return new Cell(v.ToString(), Text);
                    if (v is string) return new Cell(v);
                    if (v is bool) return new Cell((bool)v ? "✔" : "✖");
                    double dv = Convert.ToDouble(v);
                    return new Cell(dv, dv % 1 != 0 ? Dec : Int);
                }).ToList());
            if (totals.Any(x => x) && data.Count > 0)
                rows.Add(headers.Select((h, i) => i == 0 ? new Cell("جمع", Bold) : totals[i]
                    ? new Cell(data.Where(r => r[i] != null && !(r[i] is string) && !(r[i] is bool)).Sum(r => Convert.ToDouble(r[i])), BoldInt) : new Cell(null)).ToList());
            var widths = headers.Select((h, i) => Math.Min(Math.Max(Math.Max(h.Length, data.Take(500).Select(r => r[i] == null ? 0 : r[i].ToString().Length).DefaultIfEmpty(0).Max()) + 3, 8), 45) * 1.0).ToArray();
            Write(path, title, rows, widths, "A4");
        }

        /// <summary>A copy of a template workbook with some cells replaced, everything else (styles, merges, signatures, print setup) kept.
        /// cells: sheet part (e.g. xl/worksheets/sheet1.xml) -> cell ref -> string / number / null (empty). Formulas recalculate when Excel opens it.</summary>
        public static void Fill(Stream template, string path, Dictionary<string, Dictionary<string, object>> cells, Func<string, string> edit = null)  // edit: last change to each sheet's xml (e.g. hide rows)
        {
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            {
                template.CopyTo(fs);
                fs.Position = 0;
                using (var z = new ZipArchive(fs, ZipArchiveMode.Update))
                {
                foreach (var sheet in cells)
                {
                    var xml = Part(z, sheet.Key);
                    foreach (var c in sheet.Value)
                    {
                        var re = new System.Text.RegularExpressions.Regex("<c r=\"" + c.Key + "\"( s=\"\\d+\")?[^>]*?(/>|>.*?</c>)");
                        var m = re.Match(xml);
                        if (!m.Success) throw new InvalidOperationException("template has no cell " + c.Key);
                        string head = "<c r=\"" + c.Key + "\"" + m.Groups[1].Value, v = c.Value == null ? head + "/>"
                            : c.Value is string ? head + " t=\"inlineStr\"><is><t xml:space=\"preserve\">" + SecurityElement.Escape((string)c.Value) + "</t></is></c>"
                            : head + "><v>" + Convert.ToDouble(c.Value).ToString("R", CultureInfo.InvariantCulture) + "</v></c>";
                        xml = xml.Substring(0, m.Index) + v + xml.Substring(m.Index + m.Length);
                    }
                    xml = System.Text.RegularExpressions.Regex.Replace(xml, "(<f>[^<]*</f>)<v>[^<]*</v>", "$1");  // stale cached results out
                    Replace(z, sheet.Key, edit == null ? xml : edit(xml));
                }
                Replace(z, "xl/workbook.xml", System.Text.RegularExpressions.Regex.Replace(Part(z, "xl/workbook.xml"), "<calcPr ", "<calcPr fullCalcOnLoad=\"1\" "));
                }
            }
            if (File.Exists(path)) File.Delete(path);  // throws if Excel has it open: caller shows "file open?"
            File.Move(tmp, path);
        }
        static string Part(ZipArchive z, string name) { using (var r = new StreamReader(z.GetEntry(name).Open(), Encoding.UTF8)) return r.ReadToEnd(); }
        static void Replace(ZipArchive z, string name, string text) { z.GetEntry(name).Delete(); Put(z, name, text); }

        // ------------------------------------------------------------------ reader (import)
        /// <summary>All sheets: name -> rows of cell values (string / double / null), like openpyxl values_only (dates come back as the serial number).</summary>
        public static List<KeyValuePair<string, List<List<object>>>> Read(string path)
        {
            var result = new List<KeyValuePair<string, List<List<object>>>>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                var shared = new List<string>();
                var sst = z.GetEntry("xl/sharedStrings.xml");
                if (sst != null)
                {
                    var doc = Load(sst);
                    var ns = Ns(doc);
                    foreach (XmlNode si in doc.SelectNodes("//x:si", ns))
                        shared.Add(string.Concat(si.SelectNodes(".//x:t", ns).Cast<XmlNode>().Where(t => t.ParentNode.LocalName != "rPh").Select(t => t.InnerText)));
                }
                var dateStyles = DateStyles(z);
                var wb = Load(z.GetEntry("xl/workbook.xml"));
                var rels = Load(z.GetEntry("xl/_rels/workbook.xml.rels"));
                var wns = Ns(wb);
                foreach (XmlElement sh in wb.SelectNodes("//x:sheets/x:sheet", wns))
                {
                    var rid = sh.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                    var target = rels.DocumentElement.ChildNodes.Cast<XmlElement>().First(e => e.GetAttribute("Id") == rid).GetAttribute("Target");
                    target = target.StartsWith("/") ? target.Substring(1) : "xl/" + target;
                    var entry = z.GetEntry(target);
                    if (entry == null) continue;
                    result.Add(new KeyValuePair<string, List<List<object>>>(sh.GetAttribute("name"), Sheet(entry, shared, dateStyles)));
                }
            }
            return result;
        }

        static XmlDocument Load(ZipArchiveEntry e) { var d = new XmlDocument(); using (var s = e.Open()) d.Load(s); return d; }
        static XmlNamespaceManager Ns(XmlDocument d) { var n = new XmlNamespaceManager(d.NameTable); n.AddNamespace("x", d.DocumentElement.NamespaceURI); return n; }

        /// <summary>Style indexes whose number format is a date: those cells become DateTime, as openpyxl gives them.</summary>
        static HashSet<int> DateStyles(ZipArchive z)
        {
            var set = new HashSet<int>();
            var e = z.GetEntry("xl/styles.xml");
            if (e == null) return set;
            var d = Load(e); var ns = Ns(d);
            var custom = new Dictionary<int, string>();
            foreach (XmlElement f in d.SelectNodes("//x:numFmts/x:numFmt", ns)) custom[int.Parse(f.GetAttribute("numFmtId"))] = f.GetAttribute("formatCode");
            int i = 0;
            foreach (XmlElement xf in d.SelectNodes("//x:cellXfs/x:xf", ns))
            {
                int id = int.Parse(xf.GetAttribute("numFmtId") == "" ? "0" : xf.GetAttribute("numFmtId"));
                string code;
                bool isDate = (id >= 14 && id <= 22) || (id >= 45 && id <= 47) || (custom.TryGetValue(id, out code) && IsDateCode(code));
                if (isDate) set.Add(i);
                i++;
            }
            return set;
        }
        static bool IsDateCode(string c)
        {
            c = System.Text.RegularExpressions.Regex.Replace(c, "\"[^\"]*\"|\\[[^\\]]*\\]|\\\\.", "");
            return c.IndexOfAny("dmyhs".ToCharArray()) >= 0 && c.IndexOf('#') < 0 && c.IndexOf('0') < 0 || c.Contains("yy") || c.Contains("dd");
        }

        static List<List<object>> Sheet(ZipArchiveEntry e, List<string> shared, HashSet<int> dates)
        {
            var rows = new List<List<object>>();
            using (var s = e.Open())
            using (var r = XmlReader.Create(s))
            {
                List<object> row = null;
                int rowNo = 0;
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element) continue;
                    if (r.LocalName == "row")
                    {
                        int n = int.Parse(r.GetAttribute("r") ?? (rowNo + 1).ToString());
                        while (rows.Count < n - 1) rows.Add(new List<object>());
                        row = new List<object>(); rows.Add(row); rowNo = n;
                        if (r.IsEmptyElement) row = null;
                    }
                    else if (r.LocalName == "c" && row != null)
                    {
                        string a = r.GetAttribute("r"), t = r.GetAttribute("t"), st = r.GetAttribute("s");
                        int col = row.Count;
                        if (a != null) { col = 0; foreach (char ch in a) { if (ch >= 'A' && ch <= 'Z') col = col * 26 + (ch - 'A' + 1); else break; } col--; }
                        object v = null;
                        if (!r.IsEmptyElement)
                        {
                            var sub = r.ReadSubtree();
                            string val = null, inl = null;
                            while (sub.Read())
                            {
                                if (sub.NodeType == XmlNodeType.Element && sub.LocalName == "v") val = sub.ReadElementContentAsString();
                                if (sub.NodeType == XmlNodeType.Element && sub.LocalName == "t") inl = (inl ?? "") + sub.ReadElementContentAsString();
                            }
                            if (t == "s" && val != null) v = shared[int.Parse(val)];
                            else if (t == "inlineStr") v = inl;
                            else if (t == "str" || t == "e") v = val;  // openpyxl gives the error text, e.g. #N/A
                            else if (t == "b") v = val == "1";
                            else if (val != null)
                            {
                                double dv = double.Parse(val, CultureInfo.InvariantCulture);
                                bool whole = val.IndexOfAny(".eE".ToCharArray()) < 0;  // openpyxl: int unless the text has . or E
                                v = st != null && dates.Contains(int.Parse(st)) ? (object)DateTime.FromOADate(dv) : whole ? (object)long.Parse(val, CultureInfo.InvariantCulture) : dv;
                            }
                        }
                        while (row.Count < col) row.Add(null);
                        if (row.Count == col) row.Add(v); else row[col] = v;
                    }
                }
            }
            return rows;
        }
    }
}
