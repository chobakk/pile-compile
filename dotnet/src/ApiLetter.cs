// نامه‌ها: every letter kept in the DB (schema 0011). Word output = letter 99.docx (embedded as web/letter.docx) with its header
// (شماره / تاریخ / پیوست) and body paragraphs replaced, so fonts, letterhead and margins stay the office's own. The original .docx of
// an imported letter and its signed scan (PDF) ride in receipt with owner 'letter'.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security;
using System.Text;
using RX = System.Text.RegularExpressions.Regex;

namespace PileCompile
{
    using Row = Dictionary<string, object>;

    public static partial class Api
    {
        // the two people who sign (user, 2026-12-08): key -> signature lines under the closing
        static readonly Dictionary<string, string[]> Signers = new Dictionary<string, string[]> {
            { "karvan", new[] { "احمدرضا کاروان" } },
            { "mahmoudian", new[] { "سرپرست کارگاه شمع سازی", "عنایت اله محمودیان مهر" } } };
        static readonly string[] LetterCols = { "number", "letter_date", "attachment", "recipient_title", "recipient_name", "subject", "greeting", "body", "closing", "signer", "notes" };

        static string LetterNo(object number, object iso)
        {
            if (number == null) return null;
            var y = iso == null ? null : Jalali.FromIso(iso);
            return Convert.ToInt64(number).ToString("000") + "/" + (y == null ? "??" : y.Substring(2, 2)) + "/ PSH-M";
        }

        static int JYear(string iso) { return int.Parse(Jalali.FromIso(iso ?? DateTime.Today.ToString("yyyy-MM-dd")).Substring(0, 4)); }

        static object LetterList(Dictionary<string, object> a)
        {
            var files = Db.Query("SELECT owner_id, COUNT(*) AS n FROM receipt WHERE owner='letter' GROUP BY owner_id").ToDictionary(r => Convert.ToInt64(r["owner_id"]), r => r["n"]);
            var rows = Db.Query("SELECT id, number, year, letter_date, attachment, recipient_title, recipient_name, subject, signer, source, notes FROM letter ORDER BY letter_date DESC, number DESC, id DESC");
            foreach (var r in rows)
            {
                r["no"] = LetterNo(r["number"], r["letter_date"]);
                r["date"] = Jalali.FromIso(r["letter_date"]);
                r["attach"] = Convert.ToInt64(r["attachment"]) != 0 ? "دارد" : "ندارد";
                r["sign"] = (string)r["signer"] == "karvan" ? "احمدرضا کاروان" : (string)r["signer"] == "mahmoudian" ? "عنایت اله محمودیان مهر" : null;
                object n; r["files"] = files.TryGetValue(Convert.ToInt64(r["id"]), out n) ? n : 0L;
            }
            return rows;
        }

        /// <summary>A letter, or (no id) a new one: next number of this Shamsi year, today, recipient/greeting/closing/signer of the last letter.</summary>
        static object LetterGet(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            if (id != null)
            {
                var r = Db.Query("SELECT * FROM letter WHERE id=?", id)[0];
                r["date"] = Jalali.FromIso(r["letter_date"]); r["no"] = LetterNo(r["number"], r["letter_date"]);
                r["attachment"] = Convert.ToInt64(r["attachment"]) != 0;
                return r;
            }
            var today = DateTime.Today.ToString("yyyy-MM-dd");
            var last = Db.Query("SELECT * FROM letter WHERE source='app' ORDER BY id DESC LIMIT 1").FirstOrDefault()
                    ?? Db.Query("SELECT * FROM letter ORDER BY letter_date DESC, id DESC LIMIT 1").FirstOrDefault();
            return new Row { { "id", null }, { "number", NextLetterNo(today) }, { "date", Jalali.FromIso(today) }, { "attachment", false },
                { "recipient_title", last == null ? null : last["recipient_title"] }, { "recipient_name", last == null ? null : last["recipient_name"] },
                { "subject", null }, { "greeting", "باسلام و احترام :" }, { "body", null }, { "closing", "با سپاس" },
                { "signer", last == null || last["signer"] == null ? "karvan" : last["signer"] }, { "notes", null } };
        }

        static long NextLetterNo(string iso)
        {
            var n = Db.Scalar("SELECT MAX(number) FROM letter WHERE year=?", JYear(iso));
            return n == null || n is DBNull ? 1 : Convert.ToInt64(n) + 1;
        }

        static object LetterSave(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            var date = Jalali.ToIso(S(a, "date"));
            if (date == null) throw new ArgumentException("تاریخ نامه را بنویسید");
            if (T(S(a, "subject")) == null) throw new ArgumentException("موضوع نامه را بنویسید");
            var signer = S(a, "signer");
            if (!Signers.ContainsKey(signer ?? "")) throw new ArgumentException("امضاکننده را انتخاب کنید");
            var ns = T(Jalali.En(S(a, "number")));
            long number = ns == null ? NextLetterNo(date) : long.Parse(ns);
            var att = new[] { "True", "true", "1" }.Contains(S(a, "attachment"));
            var vals = new object[] { number, JYear(date), date, att, T(S(a, "recipient_title")), T(S(a, "recipient_name")), T(S(a, "subject")), T(S(a, "greeting")),
                                      (S(a, "body") ?? "").Replace("\r", "").Trim(), T(S(a, "closing")), signer, T(S(a, "notes")) };
            var now = Entry.Now;
            if (id == null)
            {
                var dup = Db.Scalar("SELECT id FROM letter WHERE year=? AND number=?", JYear(date), number);
                if (dup != null) throw new ArgumentException("نامه شماره " + number + " امسال قبلاً ثبت شده؛ شماره را خالی بگذارید تا شماره بعدی بگیرد");
                id = Db.Insert("INSERT INTO letter(number, year, letter_date, attachment, recipient_title, recipient_name, subject, greeting, body, closing, signer, notes, source, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                               vals.Concat(new object[] { "app", now, now }).ToArray());
            }
            else
                Db.Exec("UPDATE letter SET number=?, year=?, letter_date=?, attachment=?, recipient_title=?, recipient_name=?, subject=?, greeting=?, body=?, closing=?, signer=?, notes=?, updated_at=? WHERE id=?",
                        vals.Concat(new object[] { now, id }).ToArray());
            AddAudit(N(a, "id") == null ? "create" : "update", "letters", "Letter", id, null, null, null, "نامه " + LetterNo(number, date) + " – " + T(S(a, "subject")));
            return id;
        }

        /// <summary>The letter as .docx in the work folder (or «path»), opened in Word unless a path was given.</summary>
        static object LetterDocx(Dictionary<string, object> a)
        {
            var r = (Row)LetterGet(a);
            var path = S(a, "path");
            if (path == null)
            {
                var dir = Path.Combine(App.Work, "letters"); Directory.CreateDirectory(dir);
                var name = "نامه " + Convert.ToInt64(r["number"]).ToString("000") + " - " + (string)r["subject"];
                name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                path = Path.Combine(dir, (name.Length > 80 ? name.Substring(0, 80) : name) + ".docx");
            }
            try
            {
                using (var t = Assembly.GetExecutingAssembly().GetManifestResourceStream("web/letter.docx"))
                using (var fs = File.Create(path))
                {
                    t.CopyTo(fs); fs.Position = 0;
                    using (var z = new ZipArchive(fs, ZipArchiveMode.Update)) BuildLetter(z, r);
                }
            }
            catch (IOException e) { throw new ArgumentException("ذخیره نشد (فایل در ورد باز است؟): " + e.Message); }
            if (S(a, "path") == null) System.Diagnostics.Process.Start(path);
            return path;
        }

        static string ZRead(ZipArchive z, string n) { using (var s = new StreamReader(z.GetEntry(n).Open(), Encoding.UTF8)) return s.ReadToEnd(); }
        static void ZWrite(ZipArchive z, string n, string x) { z.GetEntry(n).Delete(); using (var s = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false))) s.Write(x); }

        static void BuildLetter(ZipArchive z, Row r)
        {
            var d = ((string)r["date"]).Split('/');  // yyyy/MM/dd
            // header of 99: runs «099» «05» … «30» «08» «1405» … «دارد»; each must appear once
            var h = ZRead(z, "word/header1.xml");
            var subs = new[] { new[] { "099", Convert.ToInt64(r["number"]).ToString("000") }, new[] { "05", d[0].Substring(2) }, new[] { "30", d[2] }, new[] { "08", d[1] },
                               new[] { "1405", d[0] }, new[] { "دارد", (bool)r["attachment"] ? "دارد" : "ندارد" } }
                .Select(p => {  // positions found in the untouched header, then replaced back to front so a new value never matches a later search
                    int i = h.IndexOf(">" + p[0] + "<", StringComparison.Ordinal);
                    if (i < 0 || h.IndexOf(">" + p[0] + "<", i + 1, StringComparison.Ordinal) >= 0) throw new InvalidOperationException("letter template header: " + p[0]);
                    return new { i, p };
                }).OrderByDescending(s => s.i).ToList();
            foreach (var s in subs) h = h.Substring(0, s.i + 1) + s.p[1] + h.Substring(s.i + 1 + s.p[0].Length);
            ZWrite(z, "word/header1.xml", h);

            // body of 99: P1 title, P2 name, P3 subject, P5 greeting, P7 first body paragraph, P11 closing, P12 signature (P0/P4/P6/P10 empty)
            var x = ZRead(z, "word/document.xml");
            var ps = RX.Matches(x, @"<w:p[ >].*?</w:p>", System.Text.RegularExpressions.RegexOptions.Singleline).Cast<System.Text.RegularExpressions.Match>().ToList();
            Func<int, string, bool, string> para = (i, text, sign) => {
                var p = ps[i].Value;
                var ppr = RX.Match(p, @"<w:pPr>.*?</w:pPr>", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
                if (sign) ppr = RX.Replace(ppr, @"<w:jc w:val=""\w+""/>", @"<w:ind w:left=""5600"" w:right=""0""/><w:jc w:val=""center""/>");
                var run = RX.Matches(p, @"<w:r[ >].*?</w:r>", System.Text.RegularExpressions.RegexOptions.Singleline).Cast<System.Text.RegularExpressions.Match>()
                            .First(m => RX.IsMatch(m.Value, @"<w:t[^>]*>[^<]*\S[^<]*</w:t>")).Value;
                var rpr = RX.Match(run, @"<w:rPr>.*?</w:rPr>", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
                return "<w:p>" + ppr + "<w:r>" + rpr + "<w:t xml:space=\"preserve\">" + SecurityElement.Escape(text ?? "") + "</w:t></w:r></w:p>";
            };
            var sb = new StringBuilder();
            sb.Append(para(1, (string)r["recipient_title"], false)).Append(para(2, (string)r["recipient_name"], false)).Append(para(3, "موضوع : " + r["subject"], false))
              .Append(ps[4].Value).Append(para(5, (string)r["greeting"], false)).Append(ps[6].Value);
            foreach (var line in ((string)r["body"] ?? "").Split('\n')) sb.Append(para(7, line.TrimEnd(), false));
            sb.Append(ps[10].Value).Append(para(11, (string)r["closing"] ?? "با سپاس", true));
            string[] sig; if (!Signers.TryGetValue((string)r["signer"] ?? "", out sig)) sig = ((string)r["signature"] ?? "").Split('\n');
            foreach (var s in sig) sb.Append(para(12, s, true));
            x = x.Substring(0, ps[1].Index) + sb + x.Substring(ps[12].Index + ps[12].Length);
            ZWrite(z, "word/document.xml", x);
        }

        // ------------------------------------------------------------------ import of the old letters
        static string DocText(string xml) { return WebUtility.HtmlDecode(string.Concat(RX.Matches(xml, @"<w:t[^>]*>([^<]*)</w:t>").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value))); }
        static string Squash(string s) { return RX.Replace(s ?? "", @"[\s ]+", " ").Trim(); }

        /// <summary>Old letters (.docx: header شماره/تاریخ/پیوست, then title, name, «موضوع :», greeting, body, «با سپاس/با احترام», signature)
        /// and signed scans (.pdf named by letter number). The .docx itself and the scan are attached. A file name already imported is skipped.</summary>
        static object LetterImport(Dictionary<string, object> a)
        {
            var paths = S(a, "paths") != null ? S(a, "paths").Split('|') : MainForm.OpenFiles("نامه (*.docx;*.pdf)|*.docx;*.pdf", true);
            if (paths == null) return null;
            var have = new HashSet<string>(Db.Query("SELECT file_name FROM receipt WHERE owner='letter'").Select(r => (string)r["file_name"]), StringComparer.OrdinalIgnoreCase);
            var added = new List<string>(); var scans = new List<string>(); var skipped = new List<string>(); var bad = new List<string>();
            foreach (var path in paths.Where(p => !Path.GetFileName(p).StartsWith("~$")).OrderBy(p => Path.GetExtension(p).ToLowerInvariant() == ".pdf"))  // letters before scans
            {
                var name = Path.GetFileName(path);
                try
                {
                    if (have.Contains(name) && Path.GetExtension(path).ToLowerInvariant() == ".docx") { skipped.Add(name); continue; }
                    if (Path.GetExtension(path).ToLowerInvariant() == ".pdf")
                    {
                        long n;
                        if (!long.TryParse(Jalali.En(Path.GetFileNameWithoutExtension(path)).Trim(), out n)) { bad.Add(name + " (نام فایل شماره نامه نیست)"); continue; }
                        var lid = Db.Scalar("SELECT id FROM letter WHERE number=? ORDER BY year DESC, id LIMIT 1", n);
                        if (lid == null) { bad.Add(name + " (نامه " + n + " در دیتابیس نیست)"); continue; }
                        var scanName = "اسکن " + name;
                        if (Db.Scalar("SELECT 1 FROM receipt WHERE owner='letter' AND owner_id=? AND file_name IN (?,?)", lid, name, scanName) != null) { skipped.Add(name); continue; }
                        var rid = Fin.AddReceipt("letter", Convert.ToInt64(lid), path);
                        Db.Exec("UPDATE receipt SET file_name=? WHERE id=?", scanName, rid);
                        scans.Add(name); continue;
                    }
                    string header, docXml;
                    using (var z = ZipFile.OpenRead(path))
                    {
                        header = string.Join(" ", z.Entries.Where(e => RX.IsMatch(e.FullName, @"^word/header\d*\.xml$")).Select(e => { using (var s = new StreamReader(e.Open(), Encoding.UTF8)) return DocText(s.ReadToEnd()); }));
                        using (var s = new StreamReader(z.GetEntry("word/document.xml").Open(), Encoding.UTF8)) docXml = s.ReadToEnd();
                    }
                    header = Jalali.En(header);
                    var mn = RX.Match(header, @"شماره\s*:\s*0*(\d+)");
                    var md = RX.Match(header, @"(\d{1,2})\s*/\s*(\d{1,2})\s*/\s*(1[34]\d\d)");
                    string date, note = null;
                    if (!md.Success) date = File.GetLastWriteTime(path).ToString("yyyy-MM-dd");
                    else
                    {
                        int jy = int.Parse(md.Groups[3].Value), jm = int.Parse(md.Groups[2].Value), jd = int.Parse(md.Groups[1].Value);
                        try { date = Jalali.ToIso(jy + "/" + jm + "/" + jd); }
                        catch (ArgumentException) { date = Jalali.ToIso(jy + "/" + jm + "/" + Jalali.MonthDays(jy, jm)); note = "تاریخ در فایل: " + jy + "/" + jm.ToString("00") + "/" + jd.ToString("00"); }  // e.g. 31 مهر
                    }
                    var ps = RX.Matches(docXml, @"<w:p[ >].*?</w:p>", System.Text.RegularExpressions.RegexOptions.Singleline).Cast<System.Text.RegularExpressions.Match>()
                               .Select(m => Squash(DocText(m.Value))).Where(t => t != "").ToList();
                    if (ps.Count < 3) { bad.Add(name + " (متن ندارد)"); continue; }
                    int s0 = ps.FindIndex(t => t.StartsWith("موضوع"));
                    var subject = s0 < 0 ? null : Squash(RX.Replace(ps[s0], @"^موضوع\s*:?\s*", ""));
                    int g = s0 < 0 ? 1 : s0 + 1;
                    var greeting = g < ps.Count && ps[g].Length < 30 && ps[g].Contains("سلام") ? ps[g] : null;
                    int b = greeting != null ? g + 1 : g;
                    int c = ps.FindLastIndex(t => RX.IsMatch(t, @"^با\s*(سپاس|احترام)$"));
                    if (c < b) c = ps.Count;
                    var signature = string.Join("\n", ps.Skip(c + 1));
                    var signer = signature.Contains("محمودیان") ? "mahmoudian" : signature.Contains("کاروان") ? "karvan" : null;
                    var att = header.Contains("ندارد") ? false : header.Contains("دارد");
                    var now = Entry.Now;
                    var id = Db.Insert("INSERT INTO letter(number, year, letter_date, attachment, recipient_title, recipient_name, subject, greeting, body, closing, signer, signature, notes, source, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                        mn.Success ? (object)long.Parse(mn.Groups[1].Value) : null, JYear(date), date, att, s0 >= 1 ? ps[0] : null, s0 >= 2 ? ps[1] : null, subject ?? ps[0], greeting,
                        string.Join("\n", ps.Skip(b).Take(c - b)), c < ps.Count ? ps[c] : null, signer, signature == "" ? null : signature, note, name, now, now);
                    Fin.AddReceipt("letter", id, path);
                    have.Add(name); added.Add(name);
                }
                catch (Exception ex) { bad.Add(name + " (" + ex.Message + ")"); }
            }
            if (added.Count + scans.Count > 0) AddAudit("create", "letters", "Letter", null, null, null, null, "ورود نامه‌ها: " + added.Count + " نامه، " + scans.Count + " اسکن");
            return new Row { { "added", added }, { "scans", scans }, { "skipped", skipped }, { "bad", bad } };
        }
    }
}
