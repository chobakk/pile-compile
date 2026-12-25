// «ویرایش از گوشی»: edits that go back to the main PC (attendance, production, people, money, prices, contractors, letters,
// goods forms, gate passes). The pages (assets/web: edit.js + app.js) work on their own copy in files/edit/: an edit is written
// there at once and queued in outbox.json; send() uploads the queue to release «phone-edits», the main PC applies it
// (pile-compile dotnet\src\Phone.cs). The copy is fetched on open, on every return and every 2 minutes (app.js).
package com.pilecompile.viewer;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Insets;
import android.net.Uri;
import android.os.Build;
import android.print.PrintAttributes;
import android.print.PrintManager;
import android.view.WindowInsets;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import androidx.core.content.FileProvider;
import android.database.Cursor;
import android.database.sqlite.SQLiteDatabase;
import android.os.Bundle;
import android.webkit.JavascriptInterface;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.File;
import java.io.InputStream;

public class EditActivity extends Activity {
    WebView web;
    SQLiteDatabase db;
    File dir, dbFile;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        dir = new File(getFilesDir(), "edit");
        dir.mkdirs();
        dbFile = new File(dir, "pile.db");
        openDb();
        web = new WebView(this);
        web.setBackgroundColor(0xFF141413);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        web.setWebViewClient(new WebViewClient());
        // receipt photos (1.2.0): <input type=file> opens the gallery/camera picker
        web.setWebChromeClient(new WebChromeClient() {
            @Override public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> cb, FileChooserParams p) {
                if (pick != null) pick.onReceiveValue(null);
                pick = cb;
                try { startActivityForResult(p.createIntent(), 7); } catch (Exception e) { pick = null; return false; }
                return true;
            }
        });
        web.addJavascriptInterface(new Bridge(), "A");
        FrameLayout box = new FrameLayout(this);  // a WebView ignores its own padding
        box.setBackgroundColor(0xFF1E1E1C);  // same as the page's header and tab bar
        box.addView(web);
        // Android 15+ draws apps under the status bar, the navigation buttons and the keyboard: keep the page between them
        if (Build.VERSION.SDK_INT >= 35) box.setOnApplyWindowInsetsListener((v, in) -> {
            Insets i = in.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
            v.setPadding(i.left, i.top, i.right, i.bottom);
            return WindowInsets.CONSUMED;
        });
        setContentView(box);
        web.loadUrl("file:///android_asset/web/index.html");
    }

    ValueCallback<Uri[]> pick;
    @Override protected void onActivityResult(int req, int res, Intent data) {
        super.onActivityResult(req, res, data);
        if (req == 7 && pick != null) { pick.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(res, data)); pick = null; }
    }

    WebView printView;  // kept until printing is done
    synchronized void openDb() {
        if (db != null) { db.close(); db = null; }
        if (dbFile.exists()) db = SQLiteDatabase.openDatabase(dbFile.getPath(), null, SQLiteDatabase.OPEN_READWRITE);
    }

    @Override protected void onDestroy() { synchronized (this) { if (db != null) { db.close(); db = null; } } super.onDestroy(); }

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

    static String token() throws Exception {
        if (BuildConfig.VIEWER_TOKEN.isEmpty()) throw new Exception("کلید گیت‌هاب در این نسخه برنامه نیست");
        return BuildConfig.VIEWER_TOKEN;
    }

    class Bridge {
        @JavascriptInterface public String version() { return BuildConfig.VERSION_NAME; }

        /** Excel (CSV) of active people (1.2.0): Android's share sheet (WhatsApp, Excel, Drive...) */
        @JavascriptInterface public void share(String name, String text, String mime) {
            try {
                File d = new File(getCacheDir(), "share"); d.mkdirs();
                File f = new File(d, name.replaceAll("[\\/:*?\"<>|]", "_"));
                try (java.io.OutputStream o = new java.io.FileOutputStream(f)) { o.write(text.getBytes("UTF-8")); }
                Uri u = FileProvider.getUriForFile(EditActivity.this, getPackageName() + ".files", f);
                Intent i = new Intent(Intent.ACTION_SEND).setType(mime).putExtra(Intent.EXTRA_STREAM, u).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                runOnUiThread(() -> startActivity(Intent.createChooser(i, name)));
            } catch (Exception e) { js("alertMsg", "فایل ساخته نشد: " + e.getMessage()); }
        }

        /** «فرم خام» (1.2.15): a blank PDF from assets/web/forms, to a PDF app to view or print */
        @JavascriptInterface public void asset(String path) {
            if (!path.matches("forms/(daily|kolli)/[^/]+\\.pdf")) return;  // only the shipped forms
            try {
                File d = new File(getCacheDir(), "share"); d.mkdirs();
                File f = new File(d, path.substring(path.lastIndexOf('/') + 1));
                try (InputStream in = getAssets().open("web/" + path); java.io.OutputStream o = new java.io.FileOutputStream(f)) { o.write(Fetch.readAll(in)); }
                Uri u = FileProvider.getUriForFile(EditActivity.this, getPackageName() + ".files", f);
                Intent i = new Intent(Intent.ACTION_VIEW).setDataAndType(u, "application/pdf").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                runOnUiThread(() -> startActivity(Intent.createChooser(i, f.getName())));
            } catch (Exception e) { js("alertMsg", "فرم باز نشد: " + e.getMessage()); }
        }

        /** PDF / print (1.2.0): Android's print screen, where «ذخیره به‌صورت PDF» or a printer is chosen; A4 landscape */
        @JavascriptInterface public void print(String title, String html) { print3(title, html, true); }
        /** 1.2.15: portrait too (daily form, statements) */
        @JavascriptInterface public void print3(String title, String html, boolean landscape) {
            runOnUiThread(() -> {
                printView = new WebView(EditActivity.this);
                printView.setWebViewClient(new WebViewClient() {
                    @Override public void onPageFinished(WebView v, String url) {
                        PrintManager pm = (PrintManager) getSystemService(PRINT_SERVICE);
                        pm.print(title, v.createPrintDocumentAdapter(title), new PrintAttributes.Builder().setMediaSize(landscape ? PrintAttributes.MediaSize.ISO_A4.asLandscape() : PrintAttributes.MediaSize.ISO_A4.asPortrait()).build());
                    }
                });
                printView.loadDataWithBaseURL("file:///android_asset/web/", html, "text/html", "UTF-8", null);  // logo.jpg, vazir.ttf
            });
        }

        /** name of the copy on the phone (pile-yyyyMMdd-HHmmss.db.gz, UTC), or "" when there is none yet */
        @JavascriptInterface public String have() { return getSharedPreferences("edit", 0).getString("name", ""); }

        /** async: answer comes back as window.onSync(status, text): ok / same / err */
        @JavascriptInterface public void sync() {
            new Thread(() -> {
                try {
                    File nf = new File(dir, "pile.new");
                    String name = Fetch.latest(token(), Fetch.TAG, have(), nf);
                    if (name == null) { js("onSync", "same", have()); return; }
                    synchronized (EditActivity.this) {
                        if (db != null) { db.close(); db = null; }
                        if (!nf.renameTo(dbFile)) { dbFile.delete(); if (!nf.renameTo(dbFile)) throw new Exception("rename failed"); }
                        openDb();
                    }
                    getSharedPreferences("edit", 0).edit().putString("name", name).apply();
                    js("onSync", "ok", name);
                } catch (Exception e) { js("onSync", "err", String.valueOf(e.getMessage())); }
            }).start();
        }

        /** write on the phone's copy (an edit, or a queued edit again after a new copy came); "" or the error */
        @JavascriptInterface public String x(String sql, String args) {
            synchronized (EditActivity.this) {
                if (db == null) return "هنوز اطلاعاتی دریافت نشده";
                try {
                    JSONArray a = new JSONArray(args == null || args.isEmpty() ? "[]" : args);
                    Object[] p = new Object[a.length()];
                    for (int i = 0; i < p.length; i++) p[i] = a.isNull(i) ? null : a.get(i);
                    db.execSQL(sql, p);
                    return "";
                } catch (Exception e) { return String.valueOf(e.getMessage()); }
            }
        }

        /** small text files next to the data (outbox.json): survive a new copy, an app update and a restart */
        @JavascriptInterface public String get(String name) {
            File f = new File(dir, name.replaceAll("[^a-z.]", ""));
            try (InputStream in = new java.io.FileInputStream(f)) { return new String(Fetch.readAll(in), "UTF-8"); } catch (Exception e) { return ""; }
        }
        @JavascriptInterface public boolean put(String name, String text) {
            File f = new File(dir, name.replaceAll("[^a-z.]", "")), tmp = new File(f.getPath() + ".tmp");
            try (java.io.OutputStream o = new java.io.FileOutputStream(tmp)) { o.write(text.getBytes("UTF-8")); } catch (Exception e) { return false; }
            return tmp.renameTo(f);
        }

        /** async upload of queued edits: window.onSend(status, text): ok / err */
        @JavascriptInterface public void send(String name, String json) {
            new Thread(() -> {
                try { Fetch.upload(token(), name, json); js("onSend", "ok", name); }
                catch (Exception e) { js("onSend", "err", String.valueOf(e.getMessage())); }
            }).start();
        }

        /** read-only query; args is a JSON array of strings; answer is a JSON array of row objects, or {"error":...} */
        @JavascriptInterface public String q(String sql, String args) {
            synchronized (EditActivity.this) {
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
