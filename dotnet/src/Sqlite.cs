// SQLite through winsqlite3.dll, the copy that ships inside Windows 10/11: no extra DLL next to the exe.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PileCompile
{
    public sealed class Db : IDisposable
    {
        const string L = "winsqlite3.dll";
        [DllImport(L)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(L)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(L)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(L, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr stmt, IntPtr tail);
        [DllImport(L)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(L)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(L)] static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(L)] static extern IntPtr sqlite3_column_name16(IntPtr stmt, int i);
        [DllImport(L)] static extern int sqlite3_column_type(IntPtr stmt, int i);
        [DllImport(L)] static extern long sqlite3_column_int64(IntPtr stmt, int i);
        [DllImport(L)] static extern double sqlite3_column_double(IntPtr stmt, int i);
        [DllImport(L)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int i);
        [DllImport(L)] static extern int sqlite3_bind_int64(IntPtr stmt, int i, long v);
        [DllImport(L)] static extern int sqlite3_bind_double(IntPtr stmt, int i, double v);
        [DllImport(L)] static extern int sqlite3_bind_null(IntPtr stmt, int i);
        [DllImport(L, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr stmt, int i, string v, int bytes, IntPtr destructor);
        [DllImport(L)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(L)] static extern int sqlite3_changes(IntPtr db);

        static readonly IntPtr TRANSIENT = new IntPtr(-1);
        IntPtr h;
        public readonly string Path;

        public Db(string path, bool readOnly = false, bool create = false)
        {
            Path = path;
            // utf-8 path; READWRITE=2, READONLY=1, CREATE=4 (only Workplace.Create asks for it: a missing DB is never made silently)
            if (sqlite3_open_v2(System.Text.Encoding.UTF8.GetBytes(path + "\0"), out h, readOnly ? 1 : create ? 6 : 2, IntPtr.Zero) != 0)
                throw new Exception("پایگاه داده باز نشد: " + path);
            sqlite3_busy_timeout(h, 5000);
            Exec("PRAGMA foreign_keys=ON");
        }

        string Err() { return Marshal.PtrToStringUni(sqlite3_errmsg16(h)); }

        IntPtr Prep(string sql, object[] args)
        {
            IntPtr st;
            if (sqlite3_prepare16_v2(h, sql, -1, out st, IntPtr.Zero) != 0) throw new Exception(Err() + "\n" + sql);
            for (int i = 0; i < args.Length; i++)
            {
                object a = args[i];
                if (a == null) sqlite3_bind_null(st, i + 1);
                else if (a is bool) sqlite3_bind_int64(st, i + 1, (bool)a ? 1 : 0);
                else if (a is int || a is long) sqlite3_bind_int64(st, i + 1, Convert.ToInt64(a));
                else if (a is double || a is float || a is decimal) sqlite3_bind_double(st, i + 1, Convert.ToDouble(a));
                else sqlite3_bind_text16(st, i + 1, a.ToString(), -1, TRANSIENT);
            }
            return st;
        }

        /// <summary>Rows as name -> long / double / string / null.</summary>
        public List<Dictionary<string, object>> Query(string sql, params object[] args)
        {
            var rows = new List<Dictionary<string, object>>();
            IntPtr st = Prep(sql, args);
            try
            {
                int n = sqlite3_column_count(st), rc;
                var names = new string[n];
                for (int i = 0; i < n; i++) names[i] = Marshal.PtrToStringUni(sqlite3_column_name16(st, i));
                while ((rc = sqlite3_step(st)) == 100)
                {
                    var r = new Dictionary<string, object>(n);
                    for (int i = 0; i < n; i++)
                    {
                        switch (sqlite3_column_type(st, i))
                        {
                            case 1: r[names[i]] = sqlite3_column_int64(st, i); break;
                            case 2: r[names[i]] = sqlite3_column_double(st, i); break;
                            case 5: r[names[i]] = null; break;
                            default: r[names[i]] = Marshal.PtrToStringUni(sqlite3_column_text16(st, i)); break;
                        }
                    }
                    rows.Add(r);
                }
                if (rc != 101) throw new Exception(Err());
            }
            finally { sqlite3_finalize(st); }
            return rows;
        }

        public object Scalar(string sql, params object[] args)
        {
            var r = Query(sql, args);
            return r.Count == 0 ? null : new List<object>(r[0].Values)[0];
        }

        public long Exec(string sql, params object[] args)
        {
            IntPtr st = Prep(sql, args);
            try
            {
                int rc;
                while ((rc = sqlite3_step(st)) == 100) { }
                if (rc != 101) throw new Exception(Err());
            }
            finally { sqlite3_finalize(st); }
            return sqlite3_changes(h);
        }

        /// <summary>INSERT and return the new row id.</summary>
        public long Insert(string sql, params object[] args) { Exec(sql, args); return Convert.ToInt64(Scalar("SELECT last_insert_rowid()")); }

        public void Dispose() { if (h != IntPtr.Zero) { sqlite3_close_v2(h); h = IntPtr.Zero; } }
    }
}
