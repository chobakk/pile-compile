// Routes of the «هزینه و درآمد» page, receipts and GitHub sync.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    public static partial class Api
    {
        static object FinMonth(Dictionary<string, object> a)
        {
            var ym = S(a, "month") != null ? Ym(a, "month") : Money.TodayYM();
            var mr = Money.MonthRange(ym[0], ym[1]);
            return new
            {
                month = Ymd(ym), expenses = J(Fin.Expenses(mr[0], mr[1]), "date"), incomes = J(Fin.Incomes(mr[0], mr[1]), "date"),
                summary = Fin.Summary(mr[0], mr[1]), categories = Fin.Categories(),
                ledgers = Fin.Ledgers.Select(kv => new object[] { kv.Value, kv.Key }).ToList()
            };
        }

        static object FinSave(Dictionary<string, object> a)
        {
            var id = N(a, "id");
            return S(a, "owner") == "income" ? Fin.SaveIncome(id, a) : Fin.SaveExpense(id, a);
        }

        static object FinDelete(Dictionary<string, object> a) { Fin.Delete(S(a, "owner"), N(a, "id").Value); return true; }

        static object FinImport(Dictionary<string, object> a)
        {
            var f = S(a, "path") != null ? new[] { S(a, "path") } : MainForm.OpenFiles("اکسل مالی (*.xlsx)|*.xlsx", false);  // path: tests (--api)
            return f == null ? null : Fin.ImportXlsx(f[0]);
        }

        static object ReceiptsRoute(Dictionary<string, object> a) { return J(Fin.Receipts(S(a, "owner"), N(a, "id").Value), "at"); }

        static object ReceiptAdd(Dictionary<string, object> a)
        {
            var f = MainForm.OpenFiles("رسید (تصویر یا PDF)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.pdf;*.tif;*.tiff|همه فایل‌ها|*.*", true);
            if (f == null) return 0;
            foreach (var p in f) Fin.AddReceipt(S(a, "owner"), N(a, "id").Value, p);
            return f.Length;
        }

        /// <summary>«اسکن»: one page from the scanner (Windows WIA, no scanner window) saved as JPEG and attached like an uploaded file.</summary>
        static object ReceiptScan(Dictionary<string, object> a)
        {
            var t = Type.GetTypeFromProgID("WIA.CommonDialog");
            if (t == null) throw new ArgumentException("سرویس اسکن ویندوز (WIA) روی این رایانه نیست");
            var dir = System.IO.Path.Combine(App.Work, "scans");
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "اسکن " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".jpg");
            object dlg = Activator.CreateInstance(t), img;
            const string Jpeg = "{B96B3CAE-0728-11D3-9D7B-0000F81EF32E}";
            try
            {
                // ShowAcquireImage(scanner, colour, smaller file, JPEG, ask only if several scanners, no driver window, no error on cancel)
                img = t.InvokeMember("ShowAcquireImage", System.Reflection.BindingFlags.InvokeMethod, null, dlg, new object[] { 1, 1, 65536, Jpeg, false, false, false });
            }
            catch (System.Reflection.TargetInvocationException e)
            {
                var m = e.InnerException != null ? e.InnerException.Message : e.Message;
                throw new ArgumentException("اسکن نشد: اسکنر روشن و وصل است و کاغذ داخلش است؟ (" + m.Trim() + ")");
            }
            if (img == null) return 0;  // cancelled
            img.GetType().InvokeMember("SaveFile", System.Reflection.BindingFlags.InvokeMethod, null, img, new object[] { path });
            Fin.AddReceipt(S(a, "owner"), N(a, "id").Value, path);
            return 1;
        }

        static object ReceiptOpen(Dictionary<string, object> a) { return Fin.OpenReceipt(N(a, "id").Value); }
        static object ReceiptDelete(Dictionary<string, object> a) { Fin.DeleteReceipt(N(a, "id").Value); return true; }

        // ---------------------------------------------------------------- sync
        static object SyncStatus(Dictionary<string, object> a) { return Sync.Status(); }
        static object SyncSetup(Dictionary<string, object> a) { Sync.Setup(S(a, "repo"), S(a, "token"), S(a, "mode")); return Sync.Status(); }
        static object SyncNow(Dictionary<string, object> a) { Sync.Kick(); return Sync.Status(); }
        static object SyncOff(Dictionary<string, object> a) { Sync.Forget(); return Sync.Status(); }
    }
}
