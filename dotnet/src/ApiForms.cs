// فرم خام: blank form templates embedded under web/forms/ (PDFs = daily, 2 copies on one A4; کلی.xlsx = one A4 page per sheet).
// form_open writes a fresh copy to App.Work\forms\ and opens it in the Windows default app, where the user prints.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace PileCompile
{
    public static partial class Api
    {
        const string FormPrefix = "web/forms/";

        static string[] FormNames()
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceNames()
                .Where(n => n.StartsWith(FormPrefix)).Select(n => n.Substring(FormPrefix.Length)).OrderBy(n => n).ToArray();
        }

        static object FormList(Dictionary<string, object> a)
        {
            var names = FormNames();
            return new Dictionary<string, object> {
                { "pdf", names.Where(n => n.EndsWith(".pdf")).ToArray() },
                { "xlsx", names.Where(n => n.EndsWith(".xlsx")).ToArray() },
            };
        }

        static object FormOpen(Dictionary<string, object> a)
        {
            var name = S(a, "name");
            if (!FormNames().Contains(name)) throw new ArgumentException("فرم پیدا نشد: " + name);  // only embedded names, never a path
            var dir = Path.Combine(App.Work, "forms");
            Directory.CreateDirectory(dir);
            string path = null;
            for (int i = 1; path == null; i++)  // the last copy may still be open in a viewer (locked): write "name (2).pdf" etc. instead
            {
                var p = Path.Combine(dir, i == 1 ? name : Path.GetFileNameWithoutExtension(name) + " (" + i + ")" + Path.GetExtension(name));
                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(FormPrefix + name))
                    using (var f = File.Create(p)) s.CopyTo(f);
                    path = p;
                }
                catch (IOException) { if (i >= 20) throw new ArgumentException("فایل فرم ذخیره نشد؛ فرم‌های باز را ببندید و دوباره بزنید"); }
            }
            if (!(a.ContainsKey("open") && Equals(a["open"], false))) Process.Start(path);  // open:false = write only (tests)
            return path;
        }
    }
}
