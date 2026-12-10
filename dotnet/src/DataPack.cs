// Data package (1.7.0): company files ride inside the exe as the resource "data.pcdata", built by build.ps1 from dotnet\data-src\
// (gatepass\*.xlsx, fin\مالی.xlsx + fin\رسید\*, letters\*.docx|*.pdf). The exe is a PUBLIC release, so the package is a zip encrypted
// with AES-256-CBC, key = PBKDF2-SHA256(password, salt, 200000). Layout: "PCD1" + salt(16) + iv(16) + ciphertext.
// At startup, on a DB that never applied a package (app_setting data_pack empty), it asks for the password once, then runs the normal importers
// (gp_import, fin_import, letter_import): they skip what the DB already has, so applying it on any PC only adds the missing rows.
using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace PileCompile
{
    public static class DataPack
    {
        const string Res = "data.pcdata";

        static Stream Open() { return Assembly.GetExecutingAssembly().GetManifestResourceStream(Res); }

        /// <summary>Startup: apply a package this DB has not seen. pass = null asks in a small window; cancel = ask again next start.</summary>
        public static void ApplyIfNew(string pass)
        {
            string hash;
            using (var s = Open())
            {
                if (s == null) return;
                using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "");
            }
            // applied once on this DB (any release: each build re-encrypts with a new salt, so the hash always changes) = never ask again
            if (Api.Setting("data_pack") != null) return;
            var dir = Path.Combine(App.Work, "datapack", hash.Substring(0, 12));
            while (true)
            {
                if (pass == null) pass = Ask();
                if (pass == null) { Log.Write("data pack: postponed"); return; }
                try { Unpack(pass, dir); break; }
                catch (CryptographicException) { pass = null; }
                catch (InvalidDataException) { pass = null; }  // wrong key that happened to pass the padding check
                if (Environment.GetEnvironmentVariable("PILECOMPILE_DATA_PASS") != null) throw new ArgumentException("رمز بسته اطلاعات اشتباه است");
                Say("رمز اشتباه است", MessageBoxIcon.Warning);
            }
            Backup.Create("pre_import");
            var msg = new StringBuilder();
            Func<string, string> rel = d => Path.Combine(dir, d);
            Action<string, string, object> run = (title, route, args) =>
            {
                var r = Api.Call(route, Api.Json.Serialize(args));
                Log.Write("data pack " + route + ": " + r);
                msg.AppendLine(title + (r.StartsWith("{\"error\"") ? ": خطا - " + r : ": انجام شد"));
            };
            var gp = Files(rel("gatepass"), "*.xlsx");
            if (gp.Length > 0) run("گیت پاس", "gp_import", new { paths = gp[0] });
            var fin = Files(rel("fin"), "*.xlsx");
            if (fin.Length > 0) run("هزینه و درآمد + رسیدها", "fin_import", new { path = fin[0] });  // attaches fin\رسید\* by itself
            var letters = Files(rel("letters"), "*.docx").Concat(Files(rel("letters"), "*.pdf")).ToArray();
            if (letters.Length > 0) run("نامه‌ها", "letter_import", new { paths = string.Join("|", letters) });
            Ops.SetSetting("data_pack", hash);
            try { Directory.Delete(dir, true); } catch (Exception e) { Log.Write("data pack cleanup: " + e.Message); }  // our own temp copy only
            Say("اطلاعات همراه این نسخه وارد شد:\n" + msg, MessageBoxIcon.Information);
        }

        static string[] Files(string dir, string pattern)
        {
            return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern).Where(p => !Path.GetFileName(p).StartsWith("~$")).OrderBy(p => p).ToArray() : new string[0];
        }

        static void Unpack(string pass, string dir)
        {
            var zip = dir + ".zip";
            Directory.CreateDirectory(Path.GetDirectoryName(zip));
            using (var s = Open())
            {
                var head = new byte[36];
                if (s.Read(head, 0, 36) != 36 || Encoding.ASCII.GetString(head, 0, 4) != "PCD1") throw new InvalidDataException("bad package");
                using (var kdf = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(pass), head.Skip(4).Take(16).ToArray(), 200000, HashAlgorithmName.SHA256))
                using (var aes = Aes.Create())
                {
                    aes.Key = kdf.GetBytes(32); aes.IV = head.Skip(20).Take(16).ToArray();
                    using (var cs = new CryptoStream(s, aes.CreateDecryptor(), CryptoStreamMode.Read))
                    using (var f = File.Create(zip)) cs.CopyTo(f);
                }
            }
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);  // a half-finished earlier attempt
                ZipFile.ExtractToDirectory(zip, dir);
            }
            finally { File.Delete(zip); }
        }

        static string Ask()
        {
            var env = Environment.GetEnvironmentVariable("PILECOMPILE_DATA_PASS");  // tests
            if (env != null) return env;
            Splash.Close();
            var f = new Form { Text = "Pile Compile", ClientSize = new Size(420, 130), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
                               RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, MinimizeBox = false, MaximizeBox = false, Font = new Font("Segoe UI", 10) };
            var lbl = new Label { Text = "این نسخه اطلاعات همراه دارد (گیت پاس، مالی، نامه‌ها).\nرمز بسته اطلاعات:", Bounds = new Rectangle(16, 10, 388, 42) };
            var box = new TextBox { Bounds = new Rectangle(16, 56, 388, 26), UseSystemPasswordChar = true };
            var ok = new Button { Text = "ورود اطلاعات", Bounds = new Rectangle(16, 92, 120, 30), DialogResult = DialogResult.OK };
            var later = new Button { Text = "بعداً", Bounds = new Rectangle(144, 92, 90, 30), DialogResult = DialogResult.Cancel };
            f.Controls.AddRange(new Control[] { lbl, box, ok, later });
            f.AcceptButton = ok; f.CancelButton = later;
            return f.ShowDialog() == DialogResult.OK && box.Text.Length > 0 ? box.Text : null;
        }

        static void Say(string text, MessageBoxIcon icon)
        {
            if (Environment.GetEnvironmentVariable("PILECOMPILE_DATA_PASS") != null) { Log.Write("data pack: " + text); return; }
            Splash.Close();
            MessageBox.Show(text, "Pile Compile", MessageBoxButtons.OK, icon, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }
    }
}
