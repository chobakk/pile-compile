// Pile Compile viewer for Android: read-only. Downloads the newest database copy that the main PC uploads
// (release «viewer-data» of the private usage repo, see dotnet\src\Viewer.cs) and shows it in one WebView (assets/web).
package com.pilecompile.viewer;

import android.app.Activity;
import android.database.Cursor;
import android.database.sqlite.SQLiteDatabase;
import android.os.Bundle;
import android.webkit.JavascriptInterface;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.File;
import java.io.InputStream;

public class Main extends Activity {
    WebView web;
    SQLiteDatabase db;
    File dbFile;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        dbFile = new File(getFilesDir(), "pile.db");
        openDb();
        web = new WebView(this);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        web.setWebViewClient(new WebViewClient());
        web.addJavascriptInterface(new Bridge(), "A");
        setContentView(web);
        web.loadUrl("file:///android_asset/web/index.html");
    }

    synchronized void openDb() {
        if (db != null) { db.close(); db = null; }
        if (dbFile.exists()) db = SQLiteDatabase.openDatabase(dbFile.getPath(), null, SQLiteDatabase.OPEN_READONLY);
    }

    // Background: no timers (no data use). Back in front: fetch the newest copy (app.js sync() skips if one is running).
    @Override protected void onPause() { super.onPause(); web.pauseTimers(); }

    boolean resumed;
    @Override protected void onResume() {
        super.onResume(); web.resumeTimers();
        if (resumed) js("sync"); else resumed = true;  // the first resume is the start, which app.js already syncs
    }

    @Override public void onBackPressed() {
        web.evaluateJavascript("window.goBack ? goBack() : false", v -> { if (!"true".equals(v)) finish(); });
    }

    void js(String fn, String... args) {
        StringBuilder sb = new StringBuilder("window.").append(fn).append(" && ").append(fn).append("(");
        for (int i = 0; i < args.length; i++) sb.append(i > 0 ? "," : "").append(JSONObject.quote(args[i]));
        final String code = sb.append(")").toString();
        runOnUiThread(() -> web.evaluateJavascript(code, null));
    }

    String token() throws Exception {
        try (InputStream in = getAssets().open("k")) { return new String(Fetch.readAll(in), "UTF-8").trim(); }
    }

    class Bridge {
        @JavascriptInterface public String version() { try { return getPackageManager().getPackageInfo(getPackageName(), 0).versionName; } catch (Exception e) { return "?"; } }

        @JavascriptInterface public String checker() { return Fetch.CHECKER; }

        /** async «check for update» of this app: window.onApp(status, text): same / ready (new version, downloaded) / err */
        @JavascriptInterface public void checkApp() {
            new Thread(() -> {
                try {
                    int have = getPackageManager().getPackageInfo(getPackageName(), 0).versionCode;
                    String v = Fetch.appUpdate(token(), have, Apk.file(Main.this));
                    js("onApp", v == null ? "same" : "ready", v == null ? version() : v);
                } catch (Exception e) { js("onApp", "err", String.valueOf(e.getMessage())); }
            }).start();
        }

        /** opens Android's installer on the downloaded copy; the phone asks once to allow installs from this app */
        @JavascriptInterface public void installApp() {
            runOnUiThread(() -> startActivity(new android.content.Intent(android.content.Intent.ACTION_VIEW)
                .setDataAndType(Apk.URI, "application/vnd.android.package-archive")
                .addFlags(android.content.Intent.FLAG_GRANT_READ_URI_PERMISSION | android.content.Intent.FLAG_ACTIVITY_NEW_TASK)));
        }

        /** name of the copy on the phone (pile-yyyyMMdd-HHmmss.db.gz, UTC), or "" when there is none yet */
        @JavascriptInterface public String have() { return getSharedPreferences("v", 0).getString("name", ""); }

        /** async: answer comes back as window.onSync(status, text): ok / same / err */
        @JavascriptInterface public void sync() {
            new Thread(() -> {
                try {
                    String name = Fetch.latest(token(), Fetch.TAG, have(), new File(getFilesDir(), "pile.new"));
                    if (name == null) { js("onSync", "same", have()); return; }
                    synchronized (Main.this) {
                        if (db != null) { db.close(); db = null; }
                        File nf = new File(getFilesDir(), "pile.new");
                        if (!nf.renameTo(dbFile)) { dbFile.delete(); if (!nf.renameTo(dbFile)) throw new Exception("rename failed"); }
                        openDb();
                    }
                    getSharedPreferences("v", 0).edit().putString("name", name).apply();
                    js("onSync", "ok", name);
                } catch (Exception e) { js("onSync", "err", String.valueOf(e.getMessage())); }
            }).start();
        }

        /** read-only query; args is a JSON array of strings; answer is a JSON array of row objects, or {"error":...} */
        @JavascriptInterface public String q(String sql, String args) {
            synchronized (Main.this) {
                if (db == null) return "[]";
                try {
                    JSONArray a = new JSONArray(args == null || args.isEmpty() ? "[]" : args);
                    String[] p = new String[a.length()];
                    for (int i = 0; i < p.length; i++) p[i] = a.isNull(i) ? null : a.getString(i);
                    JSONArray out = new JSONArray();
                    try (Cursor c = db.rawQuery(sql, p)) {
                        while (c.moveToNext()) {
                            JSONObject o = new JSONObject();
                            for (int i = 0; i < c.getColumnCount(); i++) {
                                switch (c.getType(i)) {
                                    case Cursor.FIELD_TYPE_NULL: o.put(c.getColumnName(i), JSONObject.NULL); break;
                                    case Cursor.FIELD_TYPE_INTEGER: o.put(c.getColumnName(i), c.getLong(i)); break;
                                    case Cursor.FIELD_TYPE_FLOAT: o.put(c.getColumnName(i), c.getDouble(i)); break;
                                    default: o.put(c.getColumnName(i), c.getString(i));
                                }
                            }
                            out.put(o);
                        }
                    }
                    return out.toString();
                } catch (Exception e) { return "{\"error\":" + JSONObject.quote(String.valueOf(e.getMessage())) + "}"; }
            }
        }
    }
}
