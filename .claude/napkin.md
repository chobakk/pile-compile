# Napkin: recurring gotchas (curated runbook, not a log)

- Persian PDFs through pdf.js: text items are often one glyph each, in visual (left-to-right) order, with presentation forms.
  Rebuild lines right to left, keep digit/Latin runs left to right, then NFKC (see `cLines` in dotnet/src/web/contract.js).
- Editing JS with Persian text: the file tools may turn `‌`-style escapes into the raw invisible characters.
  Write regex escapes with a script (python `chr`/raw strings) and grep the result.
- App resources: everything under dotnet/src/web is embedded and served by App.Serve; a new file type needs an entry in App.Types.
- Real contract scans come in sideways (landscape page, portrait text). Tesseract needs the right turn: `cOcrPage` tries the
  last good turn, then 0/90/270/180, and keeps the most confident (wrong turns score ~25-45, right ones 60-85).
- Persian OCR: on a real scanned contract, tessdata_best fas (float, shipped since 1.9.33) ~1.5% CER vs best_int ~1.9%, fast ~1.5%; higher DPI (300 vs 173) did not help. Most remaining errors were the Persian comma read as » or "," (fixed by cPunct). Hazm lexicon hit-rate is useless as a metric (even a sideways read scores 84%): measure CER on a hand-typed page.
