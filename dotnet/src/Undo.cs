// Undo/redo. TEMP triggers (this connection only, never in the DB file, so never backed up or synced) write the SQL that
// reverses each row change into temp.undo_log; Api.Call tags the rows one call wrote as one step. Replaying a step backwards
// undoes it, and the triggers record that replay as the step that redoes it.
// shortcut: history resets when sync brings in remote changes or renumbers ids; keep it per-step if sync gets busy.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PileCompile
{
    public static class Undo
    {
        static Db db;
        static long step;
        static readonly List<long> undo = new List<long>(), redo = new List<long>();

        static bool Tracked(string t) { return t != "alembic_version" && t != "backup_history" && t != "audit_log" && t != "phone_op" && t != "phone_seen" && !t.StartsWith("sync_"); }

        /// <summary>Triggers on the current connection; a new connection (startup, restore, sync join) starts a fresh history.</summary>
        static void Ensure()
        {
            if (db == Api.Db) return;
            db = Api.Db; undo.Clear(); redo.Clear();
            db.Exec("CREATE TEMP TABLE IF NOT EXISTS undo_log (seq INTEGER PRIMARY KEY, step INTEGER, sql TEXT NOT NULL)");
            db.Exec("DELETE FROM temp.undo_log");
            foreach (var t in db.Query("SELECT name FROM main.sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'").Select(r => (string)r["name"]).Where(Tracked))
            {
                var cols = db.Query("PRAGMA main.table_info(\"" + t + "\")").Select(c => "\"" + c["name"] + "\"").ToList();
                string q = "\"" + t + "\"", log = " BEGIN INSERT INTO undo_log(sql) VALUES(";  // trigger bodies must not name the schema
                db.Exec("CREATE TEMP TRIGGER IF NOT EXISTS \"undo_i_" + t + "\" AFTER INSERT ON main." + q + log
                        + "'DELETE FROM " + q + " WHERE rowid='||NEW.rowid); END");
                db.Exec("CREATE TEMP TRIGGER IF NOT EXISTS \"undo_u_" + t + "\" AFTER UPDATE ON main." + q + log
                        + "'UPDATE " + q + " SET '||" + string.Join("||','||", cols.Select(c => "'" + c + "='||quote(OLD." + c + ")"))
                        + "||' WHERE rowid='||NEW.rowid); END");
                db.Exec("CREATE TEMP TRIGGER IF NOT EXISTS \"undo_d_" + t + "\" AFTER DELETE ON main." + q + log
                        + "'INSERT INTO " + q + "(rowid," + string.Join(",", cols) + ") VALUES('||OLD.rowid||','||"
                        + string.Join("||','||", cols.Select(c => "quote(OLD." + c + ")")) + "||')'); END");
            }
        }

        static long Max() { return Money.L(db.Scalar("SELECT ifnull(max(seq), 0) FROM temp.undo_log")); }

        /// <summary>Before a route: where its rows will start.</summary>
        public static long Mark()
        {
            try { Ensure(); return Max(); }
            catch (Exception e) { Log.Write("undo: " + e); db = null; return -1; }  // undo broken must never block saving
        }

        /// <summary>After a route: its rows become one undo step, and a new change drops the redo history.</summary>
        public static void Close(long before)
        {
            if (before < 0) return;
            if (db != Api.Db) { Ensure(); return; }  // restore or sync join swapped the DB
            if (Max() == before) return;
            db.Exec("UPDATE temp.undo_log SET step = ? WHERE seq > ?", ++step, before);
            undo.Add(step);
            foreach (var s in redo) db.Exec("DELETE FROM temp.undo_log WHERE step = ?", s);
            redo.Clear();
        }

        public static void Forget() { if (db == null) return; undo.Clear(); redo.Clear(); db.Exec("DELETE FROM temp.undo_log"); }

        static object Replay(List<long> from, List<long> to)
        {
            Ensure();
            bool did = from.Count > 0;
            if (did)
            {
                long s = from[from.Count - 1], before = Max();
                var sql = db.Query("SELECT sql FROM temp.undo_log WHERE step = ? ORDER BY seq DESC", s).Select(r => (string)r["sql"]).ToList();
                db.Exec("PRAGMA foreign_keys=OFF");
                db.Exec("BEGIN");
                try
                {
                    foreach (var x in sql) db.Exec(x);
                    db.Exec("DELETE FROM temp.undo_log WHERE step = ?", s);
                    db.Exec("COMMIT");
                }
                catch { db.Exec("ROLLBACK"); throw; }
                finally { db.Exec("PRAGMA foreign_keys=ON"); }
                from.RemoveAt(from.Count - 1);
                db.Exec("UPDATE temp.undo_log SET step = ? WHERE seq > ?", ++step, before);
                to.Add(step);
            }
            return new { ok = did, undo = undo.Count, redo = redo.Count };
        }

        public static object UndoRoute(Dictionary<string, object> a) { return Replay(undo, redo); }
        public static object RedoRoute(Dictionary<string, object> a) { return Replay(redo, undo); }
    }
}
