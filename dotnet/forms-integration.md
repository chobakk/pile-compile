# فرم خام – integration (3 edits to existing files)

New files already in place (untracked): `src/ApiForms.cs`, `src/web/forms/daily/*.pdf` (6), `src/web/forms/kolli/*.pdf` (4),
`forms-src/کلی.xlsx` (source of the kolli PDFs; NOT embedded, so the app never opens a whole workbook).
The same change, built and tested, is on branch `refs/heads/feat/raw-forms` (worktree `E:\claude\pile-compile-forms`),
commits 6aecdbc dc72733 2116ff8 5b0d9f9 (2116ff8 coloured the workbook, 5b0d9f9 undoes that); cherry-picking all four is
an alternative to the edits below.

## Resource names (build.ps1, unchanged)
`build.ps1` embeds every file under `src/web` recursively with `rel = path below src, '\' -> '/'`,
so `src/web/forms/daily/خاموت.pdf` becomes resource `web/forms/daily/خاموت.pdf`. Persian names and spaces
(`سبد بافی.pdf`) build and load fine with csc (tested). `ApiForms.cs` lists resources under `web/forms/daily/` and `web/forms/kolli/`.

## 1. `src/Api.cs` – route dictionary (e.g. after the `sync_*` line)
```csharp
            { "form_list", FormList }, { "form_open", FormOpen },
```

## 2. `src/web/app.js` – NAV, group 'تولید و نیرو' (after `['hammer-wrench', 'piecework'],`)
```js
['printer', 'forms'],
```

## 3. `src/web/app.js` – PAGES entry (e.g. after `gpclass: {...},`)
```js
  forms: {
    title: 'فرم خام', sub: 'فرم‌های خالی برای چاپ؛ در برنامه پیش‌فرض ویندوز باز می‌شود و از همان‌جا چاپ کنید',
    async build(pg) {
      const f = await api('form_list');
      const list = (names, hint) => {
        const c = card();
        if (!names.length) c.append($(`<div class="empty">${icon('folder-open')}<b>فرمی نیست</b></div>`));
        names.forEach(n => {
          const r = $(`<div class="bar"><b>${esc(n.replace(/^.*\//, '').replace(/\.pdf$/, ''))}</b><span class="muted">${esc(hint)}</span><span class="grow"></span>
            <button class="primary">${icon('printer')} باز کردن و چاپ</button></div>`);
          r.querySelector('button').onclick = () => api('form_open', { name: n });
          c.append(r);
        });
        return c;
      };
      pg.append(tabs([['روزانه', list(f.daily, 'دو نسخه کنار هم روی یک برگ A4 افقی')],
        ['کلی', list(f.kolli, 'یک صفحه A4 عمودی')]]));
    }
  },
```

## Routes
- `form_list {}` → `{ daily: ["daily/برش.pdf", …], kolli: ["kolli/برش.pdf", …] }`
- `form_open { name, open? }` → writes the resource to `App.Work\forms\daily|kolli\<file>` and opens it with `Process.Start`
  (`open:false` = write only, for tests). Names not embedded are refused («فرم پیدا نشد»), so no path traversal.
  If the last copy is still open in a viewer (locked), it writes `<file> (2).pdf`, `(3)`… and opens that (tested with a locked file).

## Test (branch build, DB copy, PILECOMPILE_HOME = scratch folder; calls.json UTF-8 no BOM, backslashes doubled)
`[["form_list",{}],["form_open",{"name":"daily/برش.pdf","open":false}],["form_open",{"name":"kolli/برش.pdf","open":false}],["form_open",{"name":"kolli/..\\x.pdf"}],["form_open",{"name":"کلی.xlsx","open":false}]]`
Result: 6 daily + 4 kolli; both برش files written to separate folders, byte-identical to the embedded ones; the last two refused.

## Git
`.gitignore` has `*.xlsx`: add the source workbook with `git add -f "dotnet/forms-src/کلی.xlsx"`.
Scripts (branch only): `scripts/forms_twoup.py` (daily 2-up + logo), `scripts/forms_fit_xlsx.py` (A4 fit of the workbook).
To re-make the kolli PDFs: open `forms-src/کلی.xlsx` in Excel and export each sheet as PDF into `src/web/forms/kolli/`.
`scripts/forms_style_xlsx.py` (colours) is no longer used: the user preferred the plain look.

## How each form prints
- روزانه (6 PDFs): 1 landscape A4, both copies side by side (scale 0.70–0.80; برش had 1 page, so it is shown twice),
  all with the company logo in the top-right header cell.
- کلی (4 PDFs: برش, خاموت, فول جوش, مونتاژ): each 1 A4 portrait page, plain original look.
