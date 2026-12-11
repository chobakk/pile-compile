# Test only: serves the phone pages on http://127.0.0.1:8791/ with a fake bridge "A" that answers A.q() from a database copy.
# Usage: python -I serve.py <pile.db>   (no phone or emulator needed). Edits are written to that file (A.x), the outbox lives in
# localStorage (A.get/A.put) and A.send() keeps the uploaded queue at /sent instead of GitHub.
import http.server, json, os, sqlite3, sys, urllib.parse

DB = sys.argv[1]
SENT = []
WEB = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "app", "assets", "web")
FAKE = """<script>
window.A = {
  have: () => 'pile-20261210-040554.db.gz',
  version: () => 'test',
  checker: () => '1.0',
  checkApp: () => setTimeout(() => onApp(location.hash === '#new' ? 'ready' : 'same', location.hash === '#new' ? '0.3.0' : 'test'), 300),
  installApp: () => console.log('installApp'),
  sync: () => setTimeout(() => onSync('same', A.have()), 300),
  x: (sql, args) => { const x = new XMLHttpRequest(); x.open('POST', '/x', false); x.send(JSON.stringify({ sql, args: JSON.parse(args) })); return x.responseText; },
  get: n => localStorage['f_' + n] || '',
  put: (n, t) => { localStorage['f_' + n] = t; return true; },
  send: (name, json) => { const x = new XMLHttpRequest(); x.open('POST', '/send?' + name, false); x.send(json); setTimeout(() => onSend('ok', name), 100); },
  q: (sql, args) => { const x = new XMLHttpRequest(); x.open('POST', '/q', false); x.send(JSON.stringify({ sql, args: JSON.parse(args) })); return x.responseText; },
};
</script>"""

class H(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *a, **k): super().__init__(*a, directory=WEB, **k)
    def do_GET(self):
        if self.path == "/sent": return self._send(json.dumps(SENT, ensure_ascii=False).encode("utf-8"), "application/json")
        if urllib.parse.urlparse(self.path).path in ("/", "/index.html"):
            html = open(os.path.join(WEB, "index.html"), encoding="utf-8").read().replace('<script src="app.js">', FAKE + '<script src="app.js">')
            self._send(html.encode("utf-8"), "text/html; charset=utf-8")
        else: super().do_GET()
    def do_POST(self):
        body = self.rfile.read(int(self.headers["Content-Length"]))
        if self.path.startswith("/send?"):
            SENT.append({"name": self.path[6:], "file": json.loads(body)}); return self._send(b"ok", "text/plain")
        req = json.loads(body)
        if self.path == "/x":
            try:
                c = sqlite3.connect(DB); c.execute(req["sql"], req["args"]); c.commit(); c.close(); out = ""
            except Exception as e: out = str(e)
            return self._send(out.encode("utf-8"), "text/plain; charset=utf-8")
        try:
            c = sqlite3.connect("file:" + DB + "?mode=ro", uri=True); c.row_factory = sqlite3.Row
            out = json.dumps([dict(r) for r in c.execute(req["sql"], req["args"])], ensure_ascii=False)
        except Exception as e: out = json.dumps({"error": str(e)})
        self._send(out.encode("utf-8"), "application/json")
    def _send(self, b, t):
        self.send_response(200); self.send_header("Content-Type", t); self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)

http.server.ThreadingHTTPServer(("127.0.0.1", 8791), H).serve_forever()
