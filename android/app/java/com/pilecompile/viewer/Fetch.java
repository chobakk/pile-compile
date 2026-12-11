// GitHub download of the newest viewer copy. Plain Java (no Android classes) so test\FetchTest.java can run it on the PC.
package com.pilecompile.viewer;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import java.util.zip.GZIPInputStream;

public class Fetch {
    public static final String REPO = "chobakk/pile-compile-usage", TAG = "viewer-data";

    static byte[] readAll(InputStream in) throws Exception {
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        byte[] buf = new byte[65536];
        for (int n; (n = in.read(buf)) > 0; ) o.write(buf, 0, n);
        in.close();
        return o.toByteArray();
    }

    static HttpURLConnection open(String url, String token, String accept) throws Exception {
        HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
        c.setConnectTimeout(15000); c.setReadTimeout(120000);
        c.setInstanceFollowRedirects(false);  // the asset redirects to a signed storage URL that must not get the token
        c.setRequestProperty("User-Agent", "pile-viewer");
        if (token != null) c.setRequestProperty("Authorization", "token " + token);
        if (accept != null) c.setRequestProperty("Accept", accept);
        return c;
    }

    /** Downloads the newest asset into `to` (unzipped) and returns its name; null when `have` is already the newest. */
    public static String latest(String token, String tag, String have, File to) throws Exception {
        HttpURLConnection c = open("https://api.github.com/repos/" + REPO + "/releases/tags/" + tag, token, "application/vnd.github+json");
        int code = c.getResponseCode();
        if (code == 404) throw new Exception("هنوز رایانه اصلی اطلاعاتی نفرستاده است");
        if (code >= 300) throw new Exception("GitHub: HTTP " + code);
        String json = new String(readAll(c.getInputStream()), "UTF-8");
        // newest asset by name (pile-yyyyMMdd-HHmmss.db.gz sorts by time); the main PC keeps only one, but take care of two
        Matcher m = Pattern.compile("\"url\"\\s*:\\s*\"(https://api\\.github\\.com/repos/[^\"]+/releases/assets/\\d+)\"[^{}]*?\"name\"\\s*:\\s*\"(pile-[0-9-]+\\.db\\.gz)\"").matcher(json);
        String url = null, name = null;
        while (m.find()) if (name == null || m.group(2).compareTo(name) > 0) { url = m.group(1); name = m.group(2); }
        if (name == null) throw new Exception("هنوز رایانه اصلی اطلاعاتی نفرستاده است");
        if (name.equals(have) && to.getParentFile() != null && new File(to.getParentFile(), "pile.db").exists()) return null;

        c = open(url, token, "application/octet-stream");
        code = c.getResponseCode();
        if (code == 301 || code == 302 || code == 307) { String loc = c.getHeaderField("Location"); c = open(loc, null, null); code = c.getResponseCode(); }
        if (code >= 300) throw new Exception("download: HTTP " + code);
        try (InputStream in = new GZIPInputStream(c.getInputStream()); OutputStream o = new FileOutputStream(to)) {
            byte[] buf = new byte[65536];
            for (int n; (n = in.read(buf)) > 0; ) o.write(buf, 0, n);
        }
        return name;
    }

    public static final String EDITS_TAG = "phone-edits";

    /** Phone edits: uploads `json` as asset `name` of release «phone-edits» (made if missing). The main PC applies and deletes
     *  it (dotnet\src\Phone.cs). Plain JSON, not gzip: a queue of edits is a few KB. */
    public static void upload(String token, String name, String json) throws Exception {
        String api = "https://api.github.com/repos/" + REPO + "/releases";
        HttpURLConnection c = open(api + "/tags/" + EDITS_TAG, token, "application/vnd.github+json");
        int code = c.getResponseCode();
        if (code == 404) {
            c = open(api, token, "application/vnd.github+json");
            c.setRequestMethod("POST"); c.setDoOutput(true);
            c.setRequestProperty("Content-Type", "application/json");
            try (OutputStream o = c.getOutputStream()) {
                o.write(("{\"tag_name\":\"" + EDITS_TAG + "\",\"name\":\"Phone edits\",\"prerelease\":true,"
                       + "\"body\":\"Edits from the phone app, waiting for the main PC. Do not edit.\"}").getBytes("UTF-8"));
            }
            code = c.getResponseCode();
        }
        if (code >= 300) throw new Exception("GitHub: HTTP " + code);
        String rel = new String(readAll(c.getInputStream()), "UTF-8");
        Matcher m = Pattern.compile("\"id\"\\s*:\\s*(\\d+)").matcher(rel);
        if (!m.find()) throw new Exception("GitHub: no release id");
        c = open("https://uploads.github.com/repos/" + REPO + "/releases/" + m.group(1) + "/assets?name=" + name, token, "application/vnd.github+json");
        c.setRequestMethod("POST"); c.setDoOutput(true);
        c.setRequestProperty("Content-Type", "application/json");
        byte[] b = json.getBytes("UTF-8");
        c.setFixedLengthStreamingMode(b.length);
        try (OutputStream o = c.getOutputStream()) { o.write(b); }
        code = c.getResponseCode();
        if (code >= 300) throw new Exception("ارسال نشد: HTTP " + code);
    }

    public static final String APP_TAG = "viewer-app", CHECKER = "1.0";  // CHECKER: shown in About; bump when this updater changes

    /** Phone app update: build.ps1 -Publish puts PileViewer-<code>-<version>.apk on release «viewer-app» of the private repo.
     *  Downloads it to `to` when its code is above `haveCode` and returns its version name; null = this phone is up to date. */
    public static String appUpdate(String token, int haveCode, File to) throws Exception {
        HttpURLConnection c = open("https://api.github.com/repos/" + REPO + "/releases/tags/" + APP_TAG, token, "application/vnd.github+json");
        int code = c.getResponseCode();
        if (code == 404) return null;  // nothing published yet
        if (code >= 300) throw new Exception("GitHub: HTTP " + code);
        String json = new String(readAll(c.getInputStream()), "UTF-8");
        Matcher m = Pattern.compile("\"url\"\\s*:\\s*\"(https://api\\.github\\.com/repos/[^\"]+/releases/assets/\\d+)\"[^{}]*?\"name\"\\s*:\\s*\"PileViewer-(\\d+)-([0-9.]+)\\.apk\"").matcher(json);
        String url = null, ver = null; int best = haveCode;
        while (m.find()) { int n = Integer.parseInt(m.group(2)); if (n > best) { best = n; url = m.group(1); ver = m.group(3); } }
        if (url == null) return null;

        c = open(url, token, "application/octet-stream");
        code = c.getResponseCode();
        if (code == 301 || code == 302 || code == 307) { String loc = c.getHeaderField("Location"); c = open(loc, null, null); code = c.getResponseCode(); }
        if (code >= 300) throw new Exception("download: HTTP " + code);
        File part = new File(to.getPath() + ".part");
        try (InputStream in = c.getInputStream(); OutputStream o = new FileOutputStream(part)) {
            byte[] buf = new byte[65536];
            for (int n; (n = in.read(buf)) > 0; ) o.write(buf, 0, n);
        }
        if (part.length() < 10000) { part.delete(); throw new Exception("فایل دریافت‌شده ناقص است"); }
        to.delete();
        if (!part.renameTo(to)) throw new Exception("rename failed");
        return ver;
    }
}
