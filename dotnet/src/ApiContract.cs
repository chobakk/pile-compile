// «قرارداد کارگاه» (menu «اطلاعات کارگاه», 1.9.31): the workplace's contract PDFs ride in receipt with owner 'contract' (owner_id 0),
// so they sync like any receipt. The page reads each PDF's text itself (pdf.js; Persian OCR with tesseract.js for scanned pages)
// and keeps it in app_setting "contract_text:<receipt id>" (written directly, not through SetSetting: no text copy in the audit log).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PileCompile
{
    public static partial class Api
    {
        static string TextKey(long id) { return "contract_text:" + id; }

        static object ContractList(Dictionary<string, object> a)
        {
            var rows = Db.Query("SELECT id, file_name AS name, size_bytes AS size, created_at AS at FROM receipt WHERE owner='contract' ORDER BY id");
            foreach (var r in rows) r["indexed"] = Db.Scalar("SELECT 1 FROM app_setting WHERE key=?", TextKey(Convert.ToInt64(r["id"]))) != null;
            return rows;
        }

        static object ContractAdd(Dictionary<string, object> a)
        {
            var files = MainForm.OpenFiles("PDF (*.pdf)|*.pdf", true);
            if (files == null) return ContractList(a);
            foreach (var f in files)
            {
                var fi = new FileInfo(f);
                if (fi.Length > Fin.MaxReceipt) throw new ArgumentException("فایل «" + fi.Name + "» بزرگ‌تر از ۳۰۰ مگابایت است");
                var bytes = File.ReadAllBytes(f);
                if (bytes.Length < 5 || System.Text.Encoding.ASCII.GetString(bytes, 0, 5) != "%PDF-") throw new ArgumentException("«" + fi.Name + "» فایل PDF نیست");
                var id = Db.Insert("INSERT INTO receipt(owner, owner_id, file_name, data, size_bytes, created_at) VALUES('contract', 0, ?, ?, ?, ?)",
                                   fi.Name, Convert.ToBase64String(bytes), (long)bytes.Length, Entry.Now);
                AddAudit("create", "workplace", "Contract", id, null, null, null, "قرارداد " + fi.Name);
            }
            return ContractList(a);
        }

        static object ContractDelete(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            var n = Db.Scalar("SELECT file_name FROM receipt WHERE id=? AND owner='contract'", id);
            if (n == null) throw new ArgumentException("قرارداد پیدا نشد");
            Db.Exec("DELETE FROM receipt WHERE id=?", id);
            Db.Exec("DELETE FROM app_setting WHERE key=?", TextKey(id));
            AddAudit("delete", "workplace", "Contract", id, null, null, null, "حذف قرارداد " + n);
            return ContractList(a);
        }

        /// <summary>The pages' text read earlier, or null: the page reads it then and sends it back with contract_text_save.</summary>
        static object ContractText(Dictionary<string, object> a) { return Setting(TextKey(N(a, "id").Value)); }

        static object ContractTextSave(Dictionary<string, object> a)
        {
            var id = N(a, "id").Value;
            if (Db.Scalar("SELECT 1 FROM receipt WHERE id=? AND owner='contract'", id) == null) throw new ArgumentException("قرارداد پیدا نشد");
            var pages = Arr(a["pages"]).Select(p => p == null ? "" : p.ToString()).ToArray();
            Db.Exec("INSERT INTO app_setting(key, value) VALUES(?, ?) ON CONFLICT(key) DO UPDATE SET value=excluded.value", TextKey(id), Json.Serialize(pages));
            return pages.Length;
        }

        /// <summary>doc/&lt;id&gt;.pdf for the page's PDF view (App.Serve).</summary>
        public static byte[] ContractPdf(long id)
        {
            var d = Db.Scalar("SELECT data FROM receipt WHERE id=? AND owner='contract'", id) as string;
            return d == null ? null : Convert.FromBase64String(d);
        }
    }
}
