// فرم خام: blank form PDFs embedded under web/forms/daily (روزانه: 2 copies on one A4) and web/forms/kolli (کلی: one sheet of
// dotnet/forms-src/کلی.xlsx per PDF, one A4 page each). Every form is its own file: open one, print one.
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
                { "daily", names.Where(n => n.StartsWith("daily/")).ToArray() },
                { "kolli", names.Where(n => n.StartsWith("kolli/")).ToArray() },
            };
        }

        static object FormOpen(Dictionary<string, object> a)
        {
            var name = S(a, "name");
            if (!FormNames().Contains(name)) throw new ArgumentException("فرم پیدا نشد: " + name);  // only embedded names, never a path
            var target = Path.Combine(App.Work, "forms", name.Replace('/', '\\'));  // forms\daily\برش.pdf and forms\kolli\برش.pdf stay apart
            var dir = Path.GetDirectoryName(target);
            Directory.CreateDirectory(dir);
            string path = null;
            for (int i = 1; path == null; i++)  // the last copy may still be open in a viewer (locked): write "name (2).pdf" etc. instead
            {
                var p = i == 1 ? target : Path.Combine(dir, Path.GetFileNameWithoutExtension(target) + " (" + i + ")" + Path.GetExtension(target));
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
