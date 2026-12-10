// Usage report (1.9.0): every start, in the background, this PC writes pcs/<id>.json into the usage repository on GitHub
// (PC name, Windows user, version, first/last start, number of starts). No company data. The developer menu reads them back.
// The id and first-start time live in App.Work\usage.id, NOT in app_setting (that table is synced between PCs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PileCompile
{
    public static class Usage
    {
        public const string Repo = "chobakk/pile-compile-usage";  // also holds the phone viewer's data release (Viewer.cs)
        // fine-grained token (Contents read/write on Repo only). NOT packed into the exe: releases are public, and anyone could pull the
        // token out and download the database copy kept in Repo (Viewer.cs). Read from usage.key in the work folder (%LOCALAPPDATA%\PileCompile),
        // copied there by hand on the main PC and the developer PC only. No file = usage report and phone upload off.
        static readonly string Token = ReadKey();
        public static bool On { get { return Token != ""; } }
        static string ReadKey()
        {
            try { var f = Path.Combine(App.Work, "usage.key"); return File.Exists(f) ? File.ReadAllText(f).Trim() : ""; }
            catch (Exception e) { Log.Write("usage key: " + e.Message); return ""; }
        }
        // developer menu login: admin + SHA-256 of the password (the password itself never goes into the public code)
        const string AdminUser = "admin", AdminHash = "CA2546B21B4750D60E949FE75B9D2387391BA2866E774A5CEFCE4E39AFC8D873";

        static string IdFile { get { return Path.Combine(App.Work, "usage.id"); } }

        /// <summary>Startup, real app only: report in the background; never slows or stops the app.</summary>
        public static void Start()
        {
            if (Token == "") return;
            string id, first; int starts;
            try
            {
                var p = File.Exists(IdFile) ? File.ReadAllText(IdFile).Split('\n') : new string[0];
                id = p.Length > 0 && p[0].Trim() != "" ? p[0].Trim() : Guid.NewGuid().ToString("N").Substring(0, 12);
                first = p.Length > 1 ? p[1].Trim() : DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                starts = (p.Length > 2 ? int.Parse(p[2]) : 0) + 1;
                File.WriteAllText(IdFile, id + "\n" + first + "\n" + starts);
            }
            catch (Exception e) { Log.Write("usage id: " + e.Message); return; }
            var info = new Row {
                { "id", id }, { "pc", Environment.MachineName }, { "user", Environment.UserName }, { "version", App.Version },
                { "os", Environment.OSVersion.VersionString }, { "first", first }, { "last", DateTime.Now.ToString("yyyy-MM-dd HH:mm") }, { "starts", starts } };
            new Thread(() =>
            {
                try
                {
                    var path = "https://api.github.com/repos/" + Repo + "/contents/pcs/" + id + ".json";
                    int code; var old = Http("GET", path, null, out code);
                    var sha = code == 200 ? ((Dictionary<string, object>)Api.Json.DeserializeObject(old))["sha"] as string : null;
                    var body = new Row { { "message", "usage " + info["pc"] }, { "content", Convert.ToBase64String(Encoding.UTF8.GetBytes(Api.Json.Serialize(info))) } };
                    if (sha != null) body["sha"] = sha;
                    Http("PUT", path, Api.Json.Serialize(body), out code);
                    if (code >= 300) Log.Write("usage report: HTTP " + code);
                }
                catch (Exception e) { Log.Write("usage report: " + e.Message); }
            }) { IsBackground = true }.Start();
        }

        public static bool Login(string user, string pass)
        {
            using (var sha = SHA256.Create())
                return user == AdminUser && BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(pass ?? ""))).Replace("-", "") == AdminHash;
        }

        /// <summary>Developer menu: every PC that reported, newest first.</summary>
        public static List<Row> List()
        {
            if (Token == "") throw new InvalidOperationException("گزارش استفاده خاموش است (کلید GitHub تنظیم نشده)");
            int code; var dir = Http("GET", "https://api.github.com/repos/" + Repo + "/contents/pcs", null, out code);
            if (code == 404) return new List<Row>();
            if (code != 200) throw new InvalidOperationException("GitHub: HTTP " + code);
            var rows = new List<Row>();
            foreach (Dictionary<string, object> f in (System.Collections.IEnumerable)Api.Json.DeserializeObject(dir))
            {
                var raw = Http("GET", (string)f["url"], null, out code, "application/vnd.github.raw");
                if (code == 200) rows.Add((Row)Api.Json.DeserializeObject(raw));
            }
            return rows.OrderByDescending(r => r.ContainsKey("last") ? (string)r["last"] : "").ToList();
        }

        public static string Http(string method, string url, string body, out int code, string accept = null)
        {
            return Http(method, url, body == null ? null : Encoding.UTF8.GetBytes(body), "application/json", out code, accept);
        }

        public static string Http(string method, string url, byte[] body, string contentType, out int code, string accept = null)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method; req.UserAgent = "PileCompile/" + App.Version; req.Accept = accept ?? "application/vnd.github+json";
            req.Headers["Authorization"] = "Bearer " + Token; req.Timeout = req.ReadWriteTimeout = 120000;
            if (body != null)
            {
                req.ContentType = contentType;
                using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            }
            HttpWebResponse res;
            try { res = (HttpWebResponse)req.GetResponse(); }
            catch (WebException e) { if (e.Response == null) throw; res = (HttpWebResponse)e.Response; }
            using (res) using (var rd = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) { code = (int)res.StatusCode; return rd.ReadToEnd(); }
        }
    }
}
