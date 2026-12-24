'use strict';
// One page at a time; every page = one api() call. Dates arrive as Jalali text ('1405/02/01'), money in whole rials.

const MDI = { 'form-select': 0xf1401, 'format-list-checks': 0xf0756, 'chevron-right': 0xf0142, 'chevron-left': 0xf0141, image: 0xf02e9, 'view-dashboard-variant': 0xf0843, 'chart-timeline-variant': 0xf0e93, pillar: 0xf0702, 'calendar-check': 0xf00ef,
  'file-document-outline': 0xf09ee, 'hammer-wrench': 0xf1323, 'account-hard-hat': 0xf05b5, domain: 0xf01d7, 'cash-multiple': 0xf0116,
  'cash-check': 0xf14ee, 'cash-fast': 0xf185c, 'tag-multiple': 0xf04fb, 'database-import': 0xf095d, 'database': 0xf01bc, 'shield-check': 0xf0565,
  'backup-restore': 0xf006f, 'office-building': 0xf0991, history: 0xf02da, cog: 0xf0493, magnify: 0xf0349, 'weather-night': 0xf0594,
  'white-balance-sunny': 0xf05a8, 'folder-open': 0xf0770, 'table-off': 0xf13ca, 'account-search': 0xf0016, 'tag-off': 0xf1220, 'cash-remove': 0xf1262, 'clipboard-text-off': 0xf1620, 'account-plus': 0xf0014, 'printer': 0xf042a, 'file-pdf-box': 0xf0226, 'check-circle': 0xf05e0, undo: 0xf054c, redo: 0xf044e, 'check-all': 0xf012d, 'calendar-month': 0xf0e17, basket: 0xf0076, alert: 0xf0026, 'content-save': 0xf0193, paperclip: 0xf03e2, sync: 0xf04e6, github: 0xf02a4, eye: 0xf0208, 'scale-balance': 0xf05d1, upload: 0xf0552, download: 0xf01da, refresh: 0xf0450, delete: 0xf01b4, pencil: 0xf03eb, plus: 0xf0415, 'account-off': 0xf0012, 'folder-account': 0xf024c, 'account-group': 0xf0849, update: 0xf06b0, information: 0xf02fc, printer: 0xf042a, 'microsoft-excel': 0xf138f, 'close-circle': 0xf0159, 'account-check': 0xf0008, 'account-multiple-check': 0xf08c5, 'check-decagram': 0xf0791, 'clipboard-edit': 0xf14e5, 'text-box-search': 0xf0eae, email: 0xf01ee, 'microsoft-word': 0xf138e, truck: 0xf053d, 'card-account-details': 0xf05d2, 'arrow-expand-horizontal': 0xf084e, 'eye-off': 0xf0209, palette: 0xf03d8, 'content-copy': 0xf018f };
const icon = n => `<i class="mdi">${String.fromCodePoint(MDI[n] || 0xf0349)}</i>`;

const FA = '۰۱۲۳۴۵۶۷۸۹';
const fa = v => String(v ?? '').replace(/\d/g, d => FA[d]);
const en = s => String(s ?? '').replace(/[۰-۹]/g, d => FA.indexOf(d)).replace(/[٠-٩]/g, d => '٠١٢٣٤٥٦٧٨٩'.indexOf(d));
const num = v => v == null || v === '' ? '' : fa(Number(v).toLocaleString('en-US', { maximumFractionDigits: Number.isInteger(+v) ? 0 : 1 }).replace(/,/g, '٬'));
const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
// validators.name_key: Arabic letters, ZWNJ and spaces ignored when searching
const key = s => en(s).replace(/[يى]/g, 'ی').replace(/ك/g, 'ک').replace(/[ةۀ]/g, 'ه').replace(/[أإآ]/g, 'ا').replace(/[‌‏‎ ]/g, '').toLowerCase();

async function api(name, args) {
  const r = await fetch('/api/' + name, { method: 'POST', body: JSON.stringify(args || {}) });
  const j = await r.json();
  if (j.error) { toast(j.error); throw new Error(j.error); }
  return j.data;
}

function toast(text, ms = 2600) {
  const t = document.getElementById('toast');
  t.textContent = text; t.style.display = 'block';
  clearTimeout(toast.t); toast.t = setTimeout(() => t.style.display = 'none', ms);
}

const $ = (html) => { const d = document.createElement('div'); d.innerHTML = html.trim(); return d.firstChild; };

// RTL keyboard: ← goes to the next field once the caret is at the end of the text (or all of it is selected), → back from the start
function arrowStep(e, inp) {
  if ((e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') || e.shiftKey || e.ctrlKey || e.altKey) return 0;
  if (inp.tagName === 'SELECT') return e.key === 'ArrowLeft' ? 1 : -1;
  const a = inp.selectionStart, b = inp.selectionEnd, n = inp.value.length, all = a === 0 && b === n;
  if (e.key === 'ArrowLeft') return (a === n && b === n) || all ? 1 : 0;
  return (a === 0 && b === 0) || all ? -1 : 0;
}
// a Shamsi date one day later / earlier (1405/08/31 + 1 = 1405/09/01); bad text starts from today
function dayStep(text, d) {
  const m = en(text).trim().match(/^(\d{4})\/(\d{1,2})\/(\d{1,2})$/);
  let [y, mo, da] = (m ? m.slice(1) : BOOT.todayJ.split('/')).map(Number);
  if (m) {
    da += d;
    if (da < 1) { if (--mo < 1) { mo = 12; y--; } da = jDays(y, mo); }
    else if (da > jDays(y, mo)) { da = 1; if (++mo > 12) { mo = 1; y++; } }
  }
  return `${y}/${pad2(mo)}/${pad2(da)}`;
}

// ---- table: search + sort + count + totals + edit + empty state (kinds as the Python Col: text | date | datetime | num | money | nid | bool)
// col: {key, title, kind, total, edit}; row: _color (bad|warn|accent|muted), _tip; onEdit(row, key, text) -> new row (or throws)
// add: { fields: { colKey: { type: 'date'|'select'|'num'|'money'|'text', options: () => [[text, value]], value, keep } }, save: async vals => {} }
//   = a ready entry row under the data with a «+» at its end (Enter moves to the next field and saves from the last one); kept fields stay filled for the next row
// plus: «+» at the end of the header row = the page's own «new …» action (with add, it jumps to the entry row)
function table(cols, { empty = ['table-off', 'داده‌ای نیست', ''], search = true, onPick, onOpen, onEdit, title, add, plus } = {}) {
  const el = $(`<div class="tbl">
    <div class="bar">${search ? `<input class="search" placeholder="جستجو…">` : ''}<span class="muted count"></span><span class="grow"></span>
      <button class="xl">${icon('microsoft-excel')} خروجی اکسل</button></div>
    <div class="scroll"></div></div>`);
  const box = el.querySelector('.scroll'), count = el.querySelector('.count'), q = el.querySelector('.search');
  let rows = [], shown = [], sortKey = null, asc = true, sel = null;
  const addVals = {};
  const pk = !cols.some(c => c.key === 'pick');  // every table opens with a select box (tables with their own «pick» tick keep theirs)
  const picked = () => shown.filter(r => r._pk);
  const center = k => k && k !== 'text';
  const cell = (c, v) => {
    if (v == null || v === '') return '';
    if (c.kind === 'num' || c.kind === 'money') return num(v);
    if (c.kind === 'bool') return v ? '✔' : '✖';
    return esc(fa(v));
  };
  const cellOf = (c, v) => c.kind === 'tick' ? (v === null ? '' : v ? '☑' : '☐') : cell(c, v);  // null: no box on this row  // tick: a checkbox the user flips (click, Enter or Space)
  function draw() {
    const fk = add && document.activeElement && document.activeElement.closest && document.activeElement.closest('tr.addrow [data-add]');
    const keepFocus = fk && box.contains(fk) ? fk.dataset.add : null;  // a reload after «+» redraws the table: stay in the entry row
    const needle = q ? key(q.value) : '';
    shown = needle ? rows.filter(r => cols.some(c => key(r[c.key]).includes(needle))) : rows.slice();
    if (sortKey) shown.sort((a, b) => { const x = a[sortKey] ?? '', y = b[sortKey] ?? ''; return (x < y ? -1 : x > y ? 1 : 0) * (asc ? 1 : -1); });
    const np = picked().length, sum = np ? picked() : shown;  // ticked rows: the totals row adds only them
    count.textContent = fa(shown.length) + ' ردیف' + (np ? ` · ${fa(np)} انتخاب‌شده` : '');
    if (!rows.length && !add && !plus) { box.innerHTML = `<div class="empty">${icon(empty[0])}<b>${esc(empty[1])}</b><br>${esc(empty[2])}</div>`; return; }
    const tail = add || plus ? '<td></td>' : '', lead = pk ? '<td></td>' : '';
    const tot = cols.some(c => c.total) ? `<tfoot><tr>${lead}${cols.map((c, i) => `<td class="${center(c.kind) ? 'c' : ''}">${c.total ? num(sum.reduce((s, r) => s + (+r[c.key] || 0), 0)) : i === 0 ? 'جمع' : ''}</td>`).join('')}${tail}</tr></tfoot>` : '';
    const addInput = (k, f) => {
      const v = addVals[k] ?? f.value ?? '';
      if (f.type === 'select') {  // type-to-find: part of the name or national ID, ↑↓ to choose, ← or Enter to take it
        const id = addVals[k] ?? f.value, lab = id == null ? '' : (f.options().find(o => String(o[1]) === String(id)) || [''])[0];
        return `<input data-add="${k}" data-pick value="${esc(lab)}" placeholder="بخشی از نام یا کد ملی…" autocomplete="off">`;
      }
      if (f.list) return `<input data-add="${k}" value="${esc(fa(v))}" list="dl-${k}"><datalist id="dl-${k}">${f.list().map(o => `<option value="${esc(o)}">`).join('')}</datalist>`;
      return `<input data-add="${k}" value="${esc(fa(v))}" ${f.type === 'date' ? 'data-date placeholder="۱۴۰۵/۰۹/۰۱"' : ''} ${f.type === 'num' || f.type === 'money' ? 'class="numin"' : ''}>`;
    };
    const addRow = add ? `<tr class="addrow">${lead}${cols.map(c => `<td>${add.fields[c.key] ? addInput(c.key, add.fields[c.key]) : ''}</td>`).join('')}<td class="addcell"><button type="button" class="primary plus" title="افزودن این ردیف (+، یا Enter در خانه آخر)">${icon('plus')}</button></td></tr>` : '';
    // shortcut: plain DOM rows (fine for the ~3000-row audit log); switch to windowed rendering if a page passes ~20k rows
    box.innerHTML = `<table><thead><tr>${pk ? `<th data-k="_pk" class="c pk" title="انتخاب همه">${shown.length && np === shown.length ? '☑' : '☐'}</th>` : ''}${cols.map(c => `<th data-k="${c.key}" class="${center(c.kind) ? 'c' : ''}">${esc(c.title)}${sortKey === c.key ? `<span class="arrow"> ${asc ? '▲' : '▼'}</span>` : ''}</th>`).join('')}${add || plus ? `<th class="plusth"><button type="button" class="primary plus" title="افزودن">${icon('plus')}</button></th>` : ''}</tr></thead>
      <tbody>${shown.map((r, i) => `<tr data-i="${i}" class="${r._color || ''}${r === sel ? ' sel' : ''}"${r._tip ? ` title="${esc(r._tip)}"` : ''}>${pk ? `<td class="c pk">${r._pk ? '☑' : '☐'}</td>` : ''}${cols.map(c =>
        `<td data-k="${c.key}" class="${center(c.kind) ? 'c' : ''}${c.edit && onEdit && r._editable !== false && (typeof c.edit !== 'function' || c.edit(r)) ? (c.kind === 'tick' ? ' ed tick' : ' ed') : ''}${c.kind === 'bool' && r._color !== 'muted' ? (r[c.key] ? ' yes' : ' no') : ''}">${cellOf(c, r[c.key])}</td>`).join('')}${tail}</tr>`).join('')}${addRow}</tbody>${tot}</table>`;
    onDraw && onDraw();
    mark();
    const kf = keepFocus && box.querySelector(`tr.addrow [data-add="${keepFocus}"]`); if (kf) { kf.focus(); kf.select && kf.select(); }
  }
  let onDraw = null;
  box.addEventListener('click', e => {
    if (e.target.closest('.plusth .plus')) {
      if (plus) return plus();
      const f = box.querySelector('tr.addrow [data-add]:not([data-date])'); if (f) { f.scrollIntoView({ block: 'nearest' }); f.focus(); }
      return;
    }
    if (e.target.closest('th.pk')) { const all = picked().length < shown.length; shown.forEach(r => r._pk = all); return draw(); }
    const th = e.target.closest('th');
    if (th) { const k = th.dataset.k; if (!k) return; asc = sortKey === k ? !asc : true; sortKey = k; return draw(); }
    const tr = e.target.closest('tr[data-i]');
    if (tr && e.target.closest('td.pk')) { const r = shown[tr.dataset.i]; r._pk = !r._pk; return draw(); }
    if (tr) {
      sel = shown[tr.dataset.i]; box.querySelectorAll('tr.sel').forEach(x => x.classList.remove('sel')); tr.classList.add('sel'); onPick && onPick(sel);
      const td = e.target.closest('td.ed');
      if (td && !e.target.closest('input')) { cur = { i: +tr.dataset.i, k: td.dataset.k }; mark(); box.focus({ preventScroll: true }); }
      if (td && (cols.find(c => c.key === td.dataset.k) || {}).kind === 'tick') edit(td, null);  // one click flips a tick
    }
  });
  box.addEventListener('dblclick', e => {
    const tr = e.target.closest('tr[data-i]'), td = e.target.closest('td.ed');
    if (!tr || e.target.closest('input, td.pk')) return;
    if (td && (cols.find(c => c.key === td.dataset.k) || {}).kind === 'tick') return;  // the clicks already flipped it
    if (!td) return onOpen && onOpen(shown[tr.dataset.i]);
    edit(td, null);
  });
  // ---- keyboard on the cells: one current cell (cur); RTL so ← = next column. Typing starts editing, arrows / Tab save and move.
  //      Enter saves and keeps editing in the next cell of the row (Shift+Enter: the one before); after the row's last cell, the next row's first,
  //      after the table's last cell, the entry row if there is one
  const edKeys = cols.filter(c => c.edit && onEdit).map(c => c.key);
  let cur = null;  // {i: row index in shown, k: column key}
  box.tabIndex = 0;
  function mark() {
    box.querySelectorAll('td.cur').forEach(x => x.classList.remove('cur'));
    const td = cur && box.querySelector(`tr[data-i="${cur.i}"] td[data-k="${cur.k}"]`);
    if (td) { td.classList.add('cur'); td.scrollIntoView({ block: 'nearest', inline: 'nearest' }); }
  }
  const okRow = i => shown[i] && shown[i]._editable !== false;
  const step = (di, dk) => {
    if (!cur || !edKeys.length) return;
    let i = cur.i, c = edKeys.indexOf(cur.k) + dk;
    if (c >= edKeys.length) { c = 0; i++; } else if (c < 0) { c = edKeys.length - 1; i--; }
    i += di;
    const dir = di || dk || 1;
    while (i >= 0 && i < shown.length && !okRow(i)) i += dir;  // skip read-only rows
    if (i < 0 || i >= shown.length) return;
    cur = { i, k: edKeys[c] }; mark();
  };
  const plusKey = () => {  // «+»: go to the entry row, or open the page's own «+»
    const f = box.querySelector('tr.addrow [data-add]');
    if (f) { f.scrollIntoView({ block: 'nearest' }); f.focus(); f.select && f.select(); } else if (plus) plus();
  };
  function edit(td, first) {
    const i = +td.closest('tr[data-i]').dataset.i, r = shown[i], k = td.dataset.k, kind = (cols.find(c => c.key === k) || {}).kind;
    cur = { i, k };
    if (kind === 'tick') {  // flip at once, no text box
      (async () => { try { Object.assign(r, await onEdit(r, k, r[k] ? '' : '1')); } catch { } draw(); box.focus({ preventScroll: true }); })();
      return;
    }
    const inp = $(`<input class="cell" value="${esc(first != null ? first : r[k] == null ? '' : fa(r[k]))}">`);
    td.innerHTML = ''; td.append(inp); inp.focus();
    if (first != null) inp.setSelectionRange(inp.value.length, inp.value.length); else inp.select();
    let done = false;
    const finish = async (save, di = 0, dk = 0, then) => {
      if (done) return; done = true;
      if (save && en(inp.value).trim() !== String(r[k] ?? '')) {
        try { Object.assign(r, await onEdit(r, k, en(inp.value).trim())); } catch { }
      }
      draw(); step(di, dk); box.focus({ preventScroll: true }); then && then();
    };
    inp.addEventListener('keydown', ev => {
      ev.stopPropagation();
      const m = arrowStep(ev, inp);
      if (ev.key === 'Enter') { ev.preventDefault(); const at = cur, dk = ev.shiftKey ? -1 : 1; finish(true, 0, dk, () => editOn(at, dk)); }
      else if (ev.key === 'Escape') { ev.preventDefault(); finish(false); }
      else if (ev.key === 'Tab') { ev.preventDefault(); finish(true, 0, ev.shiftKey ? -1 : 1); }
      else if (ev.key === 'ArrowUp' || ev.key === 'ArrowDown') { ev.preventDefault(); finish(true, ev.key === 'ArrowDown' ? 1 : -1, 0); }
      else if (m) { ev.preventDefault(); finish(true, 0, m); }
      else if (ev.key === '+' && k !== 'notes') { ev.preventDefault(); finish(true, 0, 0, plusKey); }
    });
    inp.addEventListener('blur', () => finish(true));
  }
  const editOn = (at, dk) => {  // after Enter: open the cell step() moved to; at the very end, the entry row
    if (cur === at) { const f = dk > 0 && box.querySelector('tr.addrow [data-add]'); if (f) { f.scrollIntoView({ block: 'nearest' }); f.focus(); f.select && f.select(); } return; }
    const td = box.querySelector(`tr[data-i="${cur.i}"] td[data-k="${cur.k}"]`);
    if (td && (cols.find(c => c.key === cur.k) || {}).kind !== 'tick') edit(td, null);  // a tick stays selected: Space / Enter flips it
  };
  box.addEventListener('keydown', e => {
    if (e.target !== box) return;
    const k = e.key, td = () => cur && box.querySelector(`tr[data-i="${cur.i}"] td[data-k="${cur.k}"]`);
    if (k === '+') { e.preventDefault(); return plusKey(); }
    if (!edKeys.length) return;
    if (!cur && /^Arrow/.test(k)) { const i = shown.findIndex((r, j) => okRow(j)); if (i >= 0) { cur = { i, k: edKeys[0] }; mark(); } e.preventDefault(); return; }
    if (!cur) return;
    if (k === 'ArrowLeft' || k === 'ArrowRight') { e.preventDefault(); step(0, k === 'ArrowLeft' ? 1 : -1); }
    else if (k === 'ArrowUp' || k === 'ArrowDown') { e.preventDefault(); step(k === 'ArrowDown' ? 1 : -1, 0); }
    else if (k === 'Tab') { e.preventDefault(); step(0, e.shiftKey ? -1 : 1); }
    else if (k === 'Enter' || k === 'F2') { e.preventDefault(); td() && edit(td(), null); }
    else if (k === 'Delete' || k === 'Backspace') { e.preventDefault(); td() && edit(td(), ''); }
    else if (k.length === 1 && !e.ctrlKey && !e.altKey && !e.metaKey) { e.preventDefault(); td() && edit(td(), k); }
  });
  if (add) {
    const keep = (e) => { const i = e.target.closest('[data-add]'); if (i && i.dataset.pick == null) addVals[i.dataset.add] = i.value; };
    // person / ledger list under a [data-pick] input
    const pop = $(`<div class="pickpop"></div>`);
    let pickInp = null, hits = [], hl = 0;
    const closePop = () => { pop.remove(); pickInp = null; };
    onDraw = closePop;
    const paint = () => pop.querySelectorAll('div').forEach((d, j) => d.classList.toggle('on', j === hl));
    const showPop = inp => {
      const q = key(inp.value);
      hits = add.fields[inp.dataset.add].options().filter(([t]) => !q || key(t).includes(q)).slice(0, 8); hl = 0;
      if (!hits.length) return closePop();
      pickInp = inp;
      pop.innerHTML = hits.map(([t], j) => `<div data-j="${j}">${esc(t)}</div>`).join(''); paint();
      const r = inp.getBoundingClientRect();
      Object.assign(pop.style, { top: r.bottom + 2 + 'px', right: innerWidth - r.right + 'px', minWidth: r.width + 'px' });
      document.body.append(pop);
    };
    const accept = () => { const i = pickInp, [t, v] = hits[hl]; i.value = t; addVals[i.dataset.add] = v; closePop(); return i; };
    const fields = () => [...box.querySelectorAll('tr.addrow [data-add]')];
    const go = (i, m) => { const all = fields(), n = all[all.indexOf(i) + m]; if (n) { n.focus(); n.select && n.select(); return true; } };
    pop.addEventListener('mousedown', e => { const d = e.target.closest('[data-j]'); if (d) { e.preventDefault(); hl = +d.dataset.j; go(accept(), 1); } });
    box.addEventListener('input', e => { const i = e.target.closest('[data-pick]'); if (i) { delete addVals[i.dataset.add]; showPop(i); } });
    box.addEventListener('focusout', e => { if (e.target === pickInp) setTimeout(() => pickInp === e.target && closePop(), 150); });
    box.addEventListener('input', keep); box.addEventListener('change', keep);
    const save = async () => {
      const v = {};
      for (const [k, f] of Object.entries(add.fields)) { const raw = en(addVals[k] ?? f.value ?? '').trim(); v[k] = f.type === 'money' ? raw.replace(/\D/g, '') : raw; }
      try { await add.save(v); } catch { return; }
      for (const [k, f] of Object.entries(add.fields)) if (!f.keep) delete addVals[k];
      draw();
      const first = Object.entries(add.fields).find(([, f]) => !f.keep);
      const fi = first && box.querySelector(`[data-add="${first[0]}"]`); if (fi) { fi.focus(); fi.select && fi.select(); }
    };
    box.addEventListener('click', e => { if (e.target.closest('.addcell .plus')) save(); });
    box.addEventListener('keydown', e => {
      const i = e.target.closest('[data-add]'); if (!i) return;
      const f = add.fields[i.dataset.add], k = e.key;
      if (pickInp === i) {  // the list is open: it takes ↑ ↓ and ← / Enter / Tab accept
        if (k === 'ArrowDown' || k === 'ArrowUp') { e.preventDefault(); hl = (hl + (k === 'ArrowDown' ? 1 : hits.length - 1)) % hits.length; return paint(); }
        if (k === 'Enter' || k === 'ArrowLeft' || k === 'Tab') { e.preventDefault(); return go(accept(), e.shiftKey ? -1 : 1); }
        if (k === 'Escape') { e.preventDefault(); return closePop(); }
      }
      const m = arrowStep(e, i);
      if (k === 'Enter') { e.preventDefault(); keep(e); if (!go(i, e.shiftKey ? -1 : 1) && !e.shiftKey) save(); }  // Enter: next field; on the last one, save
      else if (k === '+' && i.dataset.add !== 'notes') { e.preventDefault(); keep(e); save(); }  // «+» saves from any cell but notes
      else if (f.type === 'date' && (k === 'ArrowUp' || k === 'ArrowDown')) { e.preventDefault(); i.value = fa(dayStep(i.value, k === 'ArrowUp' ? 1 : -1)); keep(e); }
      else if (m && go(i, m)) e.preventDefault();
    });
    box.addEventListener('input', e => { const i = e.target.closest('input[data-add].numin'); if (i && add.fields[i.dataset.add].type === 'money') { const d = en(i.value).replace(/\D/g, ''); i.value = d ? num(d) : ''; addVals[i.dataset.add] = i.value; } });
  }
  if (q) q.addEventListener('input', draw);
  el.querySelector('.xl').onclick = () => exportXlsx(title || document.getElementById('title').textContent, cols, picked().length ? picked() : shown);  // ticked rows only, when any
  el.set = r => { rows = r || []; sel = null; draw(); };
  el.current = () => sel;
  el.rows = () => shown; el.cols = cols; el.picked = picked;
  return el;
}

// Excel export: the page sends what is on screen; the exe asks where to save and writes the .xlsx
async function exportXlsx(title, cols, rows) {
  const r = await api('export_xlsx', { title, headers: cols.map(c => c.title), kinds: cols.map(c => c.kind || 'text'), totals: cols.map(c => !!c.total),
    rows: rows.map(x => cols.map(c => x[c.key] ?? null)) });
  if (r) toast('فایل اکسل ذخیره شد ✓');
}

// tabs: [[title, element], ...]
function tabs(list) {
  const el = $(`<div class="tabs"><div class="tabbar"></div><div class="tabbody"></div></div>`);
  const bar = el.firstChild, body = el.lastChild;
  list.forEach(([t, node], i) => {
    const b = $(`<button class="tab">${esc(t)}</button>`);
    b.onclick = () => { bar.querySelectorAll('.tab').forEach(x => x.classList.remove('on')); b.classList.add('on'); body.innerHTML = ''; body.append(node); };
    bar.append(b);
    if (!i) b.click();
  });
  el.setTab = (i, t) => bar.children[i].textContent = t;  // not .title: that is the hover tooltip
  el.index = () => [...bar.children].findIndex(b => b.classList.contains('on'));
  return el;
}

// plain stat card: title, value, hint
const stat = (title, hint) => { const e = $(`<div class="stat"><small>${esc(title)}</small><b>–</b><span>${esc(hint || '')}</span></div>`); e.set = v => e.querySelector('b').textContent = num(v); return e; };

// month picker: "1405/9" values; onChange(value)
function monthPicker(value, onChange) {
  const [y, m] = (value || BOOT.month).split('/').map(Number);
  const e = $(`<span class="mp"><select class="m">${Array.from({ length: 12 }, (_, i) => `<option value="${i + 1}">${MONTHS[i]}</option>`).join('')}</select>
    <select class="y">${Array.from({ length: 8 }, (_, i) => 1402 + i).map(v => `<option value="${v}">${fa(v)}</option>`).join('')}</select></span>`);
  e.querySelector('.m').value = m; e.querySelector('.y').value = y;
  e.value = () => `${e.querySelector('.y').value}/${e.querySelector('.m').value}`;
  e.setValue = v => { const [a, b] = v.split('/'); e.querySelector('.y').value = a; e.querySelector('.m').value = +b; };
  e.addEventListener('change', () => onChange && onChange(e.value()));
  return e;
}
const MONTHS = ['فروردین', 'اردیبهشت', 'خرداد', 'تیر', 'مرداد', 'شهریور', 'مهر', 'آبان', 'آذر', 'دی', 'بهمن', 'اسفند'];
const monthName = v => { const [y, m] = v.split('/'); return `${MONTHS[m - 1]} ${fa(y)}`; };

// modal form: fields [{key, label, type: text|date|money|select|textarea|check, options, value, hint}]; onSave(values) may throw to stay open
function dialog(title, fields, onSave, { ok = 'ذخیره', note, wide } = {}) {
  const bg = $(`<div class="modal"><form class="dlg${wide ? ' wide' : ''}"><h3>${esc(title)}</h3><div class="form"></div>${note ? `<p class="muted">${esc(note)}</p>` : ''}
    <div class="bar"><span class="grow"></span><button type="button" class="cancel">انصراف</button><button class="primary">${esc(ok)}</button></div></form></div>`);
  const form = bg.querySelector('.form');
  for (const f of fields) {
    const v = f.value == null ? '' : f.value;
    let inp;
    if (f.type === 'select') inp = `<select name="${f.key}">${select(f.options, f.none)}</select>`;
    else if (f.type === 'textarea') inp = `<textarea name="${f.key}" rows="3">${esc(v)}</textarea>`;
    else if (f.type === 'check') inp = `<label><input type="checkbox" name="${f.key}" ${v ? 'checked' : ''}> ${esc(f.text || '')}</label>`;
    else if (f.type === 'html') inp = f.html;
    else inp = `<input name="${f.key}" value="${esc(f.type === 'money' || f.type === 'date' ? fa(v) : v)}" ${f.type === 'date' ? 'placeholder="۱۴۰۵/۰۹/۰۱" data-date' : ''}${f.list ? ` list="dlg-${f.key}"><datalist id="dlg-${f.key}">${f.list.map(o => `<option value="${esc(o)}">`).join('')}</datalist` : ''}>`;
    form.append($(`<label class="row"><span>${esc(f.label || '')}</span>${inp}</label>`));
    if (f.type === 'select' && f.value != null) form.querySelector(`[name="${f.key}"]`).value = f.value;
    if (f.hint) form.append($(`<small class="muted">${esc(f.hint)}</small>`));
  }
  form.querySelectorAll('input[name]').forEach(i => { if (fields.find(f => f.key === i.name && f.type === 'money')) i.addEventListener('input', () => { const d = en(i.value).replace(/\D/g, ''); i.value = d ? num(d) : ''; }); });
  const close = () => bg.remove();
  bg.querySelector('.cancel').onclick = close;
  bg.addEventListener('keydown', e => e.key === 'Escape' && close());
  bg.querySelector('form').onsubmit = async e => {
    e.preventDefault();
    const vals = {};
    for (const f of fields) {
      const i = form.querySelector(`[name="${f.key}"]`);
      if (!i) continue;
      vals[f.key] = f.type === 'check' ? i.checked : f.type === 'money' ? en(i.value).replace(/\D/g, '') : en(i.value).trim();
    }
    try { await onSave(vals); close(); } catch { }
  };
  document.body.append(bg);
  const first = form.querySelector('input,select,textarea'); first && first.focus();
  return bg;
}

const confirmBox = (text) => new Promise(res => { const d = dialog('تأیید', [{ type: 'html', html: `<p>${esc(text)}</p>` }], () => res(true), { ok: 'بله' }); d.querySelector('.cancel').addEventListener('click', () => res(false)); });

const card = (title) => $(`<div class="card fill">${title ? `<h3>${esc(title)}</h3>` : ''}</div>`);
const select = (items, none) => `${none != null ? `<option value="">${esc(none)}</option>` : ''}${items.map(([t, v]) => `<option value="${v}">${esc(t)}</option>`).join('')}`;


// ---- step 3 helpers: column titles like the Excel sheets, attendance marks, print to PDF
const shortTitle = w => {
  const p = w.code.split('_');
  if (w.group === 'basket' || w.group === 'concrete') return fa(`پارت${p[1][1]} ${p[2]}`);
  return { tip: 'نوک', mid: 'میانی', hammer: 'چکش‌خور' }[p[p.length - 1]] || w.title.replace('برش ', '').replace('مونتاژ باکس ', '').replace('فول جوش باکس ', '');
};
const WD = ['شنبه', 'یکشنبه', 'دوشنبه', 'سه‌شنبه', 'چهارشنبه', 'پنجشنبه', 'جمعه'];
// attendance has two states (1.9.5): a «present» row, or none = absent. Days after today are not marked yet.
const MARK = { present: '۱', absent: '۰' };
const markOf = (r, iso) => r.marks[iso] || (iso <= new Date().toLocaleDateString('sv') ? 'absent' : '');
const GROUP_TITLES = { basket: 'سبدبافی (عدد)', concrete: 'بتن‌ریزی (عدد شمع)', concrete_op: 'عملیات', consumption: 'مصرف مصالح', rebar_cut: 'برش میلگرد (بندل)', stirrup: 'خاموت', box_weld: 'فول جوش باکس', box_assembly: 'مونتاژ باکس' };

// the exe asks where to save, then prints #print (A4) to that file; after toPrinter(btn) the same pages go to the print window,
// after toViewer(btn) they are shown on screen (نمایش) and nothing is printed or saved. The flag is cleared when the click is over,
// so a click that stops early (no row picked) does not turn the next PDF into a print or a view.
let PRINT_NEXT = false, VIEW_NEXT = false;
const toPrinter = async btn => { PRINT_NEXT = true; try { await btn.onclick(); } finally { PRINT_NEXT = false; } };
const toViewer = async btn => { VIEW_NEXT = true; try { await btn.onclick(); } finally { VIEW_NEXT = false; } };
const viewBtn = (pdfBtn, label = 'نمایش') => { const b = $(`<button>${icon('eye')} ${label}</button>`); b.onclick = () => toViewer(pdfBtn); return b; };
// #print shown over the app: each page a white A4 sheet; بستن, Esc or a click beside the sheets closes it
function showPrint(p, name, W, H) {
  p.querySelectorAll('.pg').forEach(g => { const s = document.createElement('div'); s.className = 'sheet'; g.replaceWith(s); s.append(g); });
  const bar = $(`<div class="vbar"><b>${esc(name)}</b><button class="primary">${icon('close-circle')} بستن</button></div>`);
  p.prepend(bar); p.style.setProperty('--w', W + 'px'); p.style.setProperty('--h', H + 'px'); p.classList.add('view'); p.scrollTop = 0;
  const key = e => e.key === 'Escape' && close();
  const close = () => { p.classList.remove('view'); p.style.cssText = ''; p.innerHTML = ''; p.onclick = null; removeEventListener('keydown', key, true); };
  bar.querySelector('button').onclick = close;
  p.onclick = e => e.target === p && close();
  addEventListener('keydown', key, true);
}
async function printPdf(name, landscape, html, openAfter) {
  const p = document.getElementById('print');
  p.innerHTML = `<style>@page { size: A4 ${landscape ? 'landscape' : 'portrait'}; margin: 8mm; }</style>` + html;
  // one sheet per .pg: lay the print out off-screen at the printed width, then shrink any page taller than a sheet
  // (8mm @page margin + 0.3in PDF margin each side; 0.97 leaves room for rounding)
  const mm = 96 / 25.4, W = ((landscape ? 297 : 210) - 16 - 15.3) * mm, H = ((landscape ? 210 : 297) - 16 - 15.3) * mm;
  p.style.cssText = `display:block;position:absolute;left:-30000px;top:0;width:${W}px`;
  p.querySelectorAll('.pg').forEach(g => { const h = g.scrollHeight, w = g.scrollWidth, z = Math.min(H / h, W / w) * .97; if (z < 1) g.style.zoom = z.toFixed(3); });
  p.style.cssText = '';
  if (VIEW_NEXT) { VIEW_NEXT = false; showPrint(p, name, W, H); return null; }
  if (PRINT_NEXT) { PRINT_NEXT = false; addEventListener('afterprint', () => p.innerHTML = '', { once: true }); window.print(); return null; }
  try { const path = await api('print_pdf', { name, landscape: !!landscape, open: !!openAfter }); if (path && !openAfter) toast('فایل PDF ذخیره شد ✓'); return path; }
  finally { p.innerHTML = ''; }
}

// item inputs grouped like the Qt group boxes; values {item id: qty}
const itemGroups = (items, values) => {
  const g = {};
  for (const w of items) (g[w.group] = g[w.group] || []).push(w);
  return `<div class="groups">${Object.entries(g).map(([k, ws]) => `<fieldset><legend>${esc(GROUP_TITLES[k] || k)}</legend>${ws.map(w =>
    `<label><span>${esc(w.title)}${w.unit ? ` (${esc(w.unit)})` : ''}</span><input data-w="${w.id}" value="${values[w.id] ? fa(values[w.id]) : ''}"></label>`).join('')}</fieldset>`).join('')}</div>`;
};
const readItems = dlg => Object.fromEntries([...dlg.querySelectorAll('[data-w]')].map(i => [i.dataset.w, Number(en(i.value).replace(/[,٬]/g, '')) || 0]));

async function reportDialog(id, cid, dateJ, kind, done) {
  const f = await api('report_form', { id });
  const rep = f.report || { lines: {}, contractor_id: cid, dateJ };
  const c = f.contractors.find(x => x.id == rep.contractor_id) || f.contractors.find(x => x.kind === kind);
  if (!c) return toast('پیمانکار این بخش تعریف نشده');
  const dlg = dialog('گزارش روزانه پیمانکار', [
    { key: 'date', label: 'تاریخ', type: 'date', value: rep.dateJ },
    { key: 'contractor_id', label: 'پیمانکار', type: 'select', options: f.contractors.map(x => [`${x.name} – ${x.label}`, x.id]), value: c.id },
    { key: 'headcount', label: 'تعداد نفرات', value: fa(rep.headcount || 0) },
    ...(c.kind === 'basket' ? [{ key: 'transport', label: 'سرویس ایاب‌وذهاب', value: fa(rep.transport || 0) }] : []),
    { type: 'html', html: itemGroups(f.items[c.kind], rep.lines) },
    { key: 'problems', label: 'مشکلات', type: 'textarea', value: rep.problems || '' }, { key: 'notes', label: 'توضیحات', type: 'textarea', value: rep.notes || '' }],
    async v => {
      await api('report_save', { id, date: v.date, contractor_id: c.id, headcount: Number(v.headcount) || 0, transport: c.kind === 'basket' ? Number(v.transport) || 0 : null,
        lines: readItems(dlg), problems: v.problems, notes: v.notes });
      toast('گزارش ذخیره شد ✓'); done && done();
    });
  dlg.querySelector('.dlg').style.minWidth = '860px';
  const sel = dlg.querySelector('[name=contractor_id]');
  sel.disabled = !!id;
  sel.onchange = () => { const k = f.contractors.find(x => x.id == sel.value).kind; dlg.remove(); reportDialog(null, +sel.value, en(dlg.querySelector('[name=date]').value), k, done); };
  const h = dlg.querySelector('[name=headcount]'), tr = dlg.querySelector('[name=transport]');
  if (tr) h.addEventListener('input', () => tr.value = fa(Math.ceil((Number(en(h.value)) || 0) / 5)));
  if (!id) {  // new report: تعداد نفر = people of this contractor present that day in حضور غیاب, until typed by hand (1.9.10)
    let typed = false;
    h.addEventListener('input', () => typed = true);
    const dt = dlg.querySelector('[name=date]');
    const fromAtt = async () => {
      if (typed) return;
      const n = await api('present_count', { date: en(dt.value), contractor_id: c.id });
      if (typed || !n) return;
      h.value = fa(n);
      if (tr) tr.value = fa(Math.ceil(n / 5));
    };
    dt.addEventListener('change', fromAtt);
    fromAtt();
  }
}

async function pieceDialog(empId, dateJ, done) {
  const emps = await api('employees', { workshop: 'محمودیان' });
  const f0 = await api('piece_form', { date: dateJ, employee_id: empId });
  const dlg = dialog('تولید پرسنل', [
    { key: 'date', label: 'تاریخ', type: 'date', value: dateJ },
    { key: 'employee_id', label: 'پرسنل', type: 'select', none: '', options: emps.map(e => [`${e.name} – ${fa(e.national_id)}`, e.id]), value: empId },
    { type: 'html', html: `<div class="items">${itemGroups(f0.items, f0.values)}</div>` }, { key: 'notes', label: 'توضیحات', type: 'textarea' }],
    async v => { await api('piece_save', { date: v.date, employee_id: v.employee_id, q: readItems(dlg), notes: v.notes }); toast('ذخیره شد ✓'); done && done(); });
  dlg.querySelector('.dlg').style.minWidth = '860px';
  const reload = async () => {
    let f; try { f = await api('piece_form', { date: en(dlg.querySelector('[name=date]').value), employee_id: dlg.querySelector('[name=employee_id]').value || null }); } catch { return; }
    dlg.querySelector('.items').innerHTML = itemGroups(f.items, f.values);
  };
  dlg.querySelector('[name=date]').addEventListener('change', reload); dlg.querySelector('[name=employee_id]').addEventListener('change', reload);
}

// «نفر روز و تولید کلی»: one A4 landscape sheet, same look as «آمار روزانه کلی» (blue header, zebra rows, shaded total column)
function mandaysHtml(d) {
  const B = 'border:1px solid #555;padding:5px 4px;text-align:center;vertical-align:middle;', head = '#2F5597';
  const th = (v, x = '') => `<th style="${B}background:${head};color:#fff;font-weight:bold;${x}">${v}</th>`;
  const v = x => x == null ? '' : num(x);
  return `<div class="pg"><table dir="rtl" style="border-collapse:collapse;width:100%;font-size:10pt;color:#000">
    <tr><td colspan="${d.months.length + 3}" style="border:none;padding:0 0 8px"><div style="display:flex;align-items:center;justify-content:space-between">
      <img src="logo.jpg" style="height:50px"><div style="font-size:18pt;font-weight:bold">نفر روز و تولید کلی</div><div style="font-size:9pt;text-align:left">${esc(fa(BOOT.todayJ))}</div></div></td></tr>
    <tr>${th('ردیف', 'width:4%')}${th('شرح', 'width:24%')}${d.months.map(m => th(esc(m))).join('')}${th('جمع کل', 'width:9%')}</tr>
    ${d.rows.map((r, i) => { const sec = r.n == null, z = sec ? '#D9E1F2' : i % 2 ? '#F7F7F7' : '#fff', b = sec ? 'font-weight:bold;' : '';
      return `<tr><td style="${B}background:${z};${b}">${fa(r.n ?? '')}</td><td style="${B}background:${z};${b}text-align:right;padding-right:8px;white-space:nowrap">${esc(r.title)}</td>${d.months.map((m, j) => `<td style="${B}background:${z};${b}">${v(r['m' + j])}</td>`).join('')}<td style="${B}background:${sec ? '#B4C6E7' : '#D9E1F2'};font-weight:bold">${v(r.total)}</td></tr>`; }).join('')}
  </table></div>`;
}

// «آمار روزانه کلی»: the month grid on 2 A4 landscape sheets (people split in half), coloured marks, Fridays shaded
function attendanceHtml(title, d, total) {
  const B = 'border:1px solid #555;padding:4px 2px;text-align:center;vertical-align:middle;';
  const head = '#2F5597', fri = '#E3E3E3', COL = { present: ['#E2EFDA', '#1E6B1E'], absent: ['#F8D7DA', '#B00020'] };
  const half = Math.ceil(d.rows.length / 2), parts = [d.rows.slice(0, half), d.rows.slice(half)].filter(p => p.length);
  const perDay = x => d.rows.filter(r => r.marks[x.iso] === 'present').length;
  const all = d.rows.reduce((s, r) => s + total(r), 0);
  const th = (v, extra = '') => `<th style="${B}background:${head};color:#fff;font-weight:bold;${extra}">${v}</th>`;
  let n = 0;
  return parts.map((rows, pi) => `<div class="pg"><table dir="rtl" style="border-collapse:collapse;width:100%;font-size:9pt;color:#000">
    <tr><td colspan="${d.days.length + 4}" style="${B}background:#fff;border:none;padding:0 0 6px">
      <div style="display:flex;align-items:center;justify-content:space-between">
        <img src="logo.jpg" style="height:46px">
        <div style="font-size:16pt;font-weight:bold">${esc(title)}</div>
        <div style="font-size:9pt;text-align:left">صفحه ${fa(pi + 1)} از ${fa(parts.length)}<br>${fa(d.rows.length)} نفر · ${fa(all)} نفر-روز</div></div></td></tr>
    <tr>${th('ردیف', 'width:3%')}${th('نام و نام خانوادگی', 'width:15%')}${th('کد ملی', 'width:8%')}${d.days.map((x, i) => th(`${fa(i + 1)}<br><span style="font-weight:normal;font-size:7pt">${WD[x.wd][0]}</span>`, x.wd === 6 ? 'background:#7F7F7F' : '')).join('')}${th('جمع', 'width:3.5%')}</tr>
    ${rows.map((r, i) => { n++; const z = i % 2 ? '#F7F7F7' : '#fff';
      return `<tr><td style="${B}background:${z}">${fa(n)}</td><td style="${B}background:${z};text-align:right;padding-right:6px;white-space:nowrap">${esc(r.name)}</td><td style="${B}background:${z}">${fa(r.national_id)}</td>${d.days.map(x => {
        const s = markOf(r, x.iso), c = COL[s]; return `<td style="${B}background:${c ? c[0] : x.wd === 6 ? fri : z};color:${c ? c[1] : '#000'};font-weight:bold">${s ? MARK[s] : ''}</td>`; }).join('')}<td style="${B}background:#D9E1F2;font-weight:bold">${fa(total(r))}</td></tr>`; }).join('')}
    ${pi === parts.length - 1 ? `<tr><td colspan="3" style="${B}background:#D9E1F2;font-weight:bold">جمع حاضرین روز</td>${d.days.map(x => `<td style="${B}background:#D9E1F2;font-weight:bold">${fa(perDay(x))}</td>`).join('')}<td style="${B}background:${head};color:#fff;font-weight:bold">${fa(all)}</td></tr>` : ''}
    <tr><td colspan="${d.days.length + 4}" style="border:none;padding-top:6px;font-size:8pt;text-align:right">
      ${Object.entries(COL).map(([k, c]) => `<span style="display:inline-block;margin-left:14px"><b style="background:${c[0]};color:${c[1]};border:1px solid #555;padding:0 6px">${MARK[k]}</b> ${{ present: 'حاضر', absent: 'غایب' }[k]}</span>`).join('')}
      <span style="display:inline-block"><b style="background:${fri};border:1px solid #555;padding:0 8px">&nbsp;</b> جمعه</span></td></tr></table></div>`).join('');
}

// «آمار روزانه پیمانکاری»: page 1 محمودیان, page 2 the other contractors; ردیف continues across pages
// a plain A4 table for print/PDF: blue header, totals row for columns with total
function gridHtml(title, cols, rows) {
  const v = (c, x) => x == null || x === '' ? '' : c.kind === 'money' ? num(x) : ['num', 'nid', 'date'].includes(c.kind) ? fa(x) : esc(String(x));
  const B = 'border:1px solid #555;padding:3px 5px;text-align:center;vertical-align:middle';
  const foot = cols.some(c => c.total) ? `<tr>${cols.map((c, i) => `<td style="${B};font-weight:bold;background:#F2F2F2">${c.total ? v(c, rows.reduce((s, r) => s + (+r[c.key] || 0), 0)) : i === 0 ? 'جمع' : ''}</td>`).join('')}</tr>` : '';
  return `<div class="pg" dir="rtl" style="font-family:Vazirmatn;font-size:8.5pt;color:#000"><div style="font-size:14pt;font-weight:bold;color:#2F5597;margin-bottom:6px">${esc(title)}</div>
    <table style="border-collapse:collapse;width:100%"><tr>${cols.map(c => `<th style="${B};background:#D9E1F2">${esc(c.title)}</th>`).join('')}</tr>
    ${rows.map(r => `<tr>${cols.map(c => `<td style="${B}">${v(c, r[c.key])}</td>`).join('')}</tr>`).join('')}${foot}</table></div>`;
}

// صورت وضعیت as its two Excel sheets: WPA (صورت مجلس احجام کار) and the monthly site sheet
function statementHtml(s) {
  const lines = s.lines.filter(l => l.description), B = 'border:1px solid #000;padding:5px;text-align:center;vertical-align:middle';
  const n = x => x == null || x === '' ? '' : num(x), w = l => l.weight == null || l.weight === '' ? 1 : +l.weight;
  const tot = l => (+l.quantity || 0) * w(l) * (+l.unit_price || 0), m = (s.month || '').split(/[-/]/);
  const monthTxt = m.length === 2 ? `${MONTHS[+m[1] - 1]} ماه ${fa(m[0])}` : esc(s.period || '');
  const info = [['شماره قرارداد :', s.contract_no], ['موضوع قرارداد :', s.subject], ['شرکت / پیمانکاری :', s.contractor], ['شماره صورت وضعیت :', fa(s.number ?? '')], ['دوره :', s.period]];
  const wpa = `<div class="pg" dir="rtl" style="font-family:Vazirmatn;font-size:10pt;color:#000">
    <div style="text-align:center;font-weight:bold;font-size:13pt">پروژه شمع کوبی و سویل مخازن ناحیه شمال شرقی پالایشگاه آبادان</div>
    <div style="text-align:center;font-weight:bold;font-size:12pt;margin:4px 0 10px">صورت مجلس احجام کار (قرار داد عملیات اجرائی ساخت شمع) ${esc(s.contractor || '')}</div>
    <table style="border-collapse:collapse;width:100%;margin-bottom:10px">${info.map(([k, x], i) => `<tr><td style="padding:3px 6px;width:24%;font-weight:bold">${k}</td><td style="padding:3px 6px">${esc(x == null ? '' : String(x))}</td>${i === 4 ? '<td style="padding:3px 6px">موقت : □ &nbsp;&nbsp; قطعی : □</td>' : '<td></td>'}</tr>`).join('')}</table>
    <table style="border-collapse:collapse;width:100%"><tr>${['ردیف', 'شرح', 'واحد', 'مقدار', 'ضریب وزنی', 'بهای واحد (ریال)', 'بهای کل (ریال)', 'توضیحات'].map(h => `<th style="${B};background:#D9E1F2">${h}</th>`).join('')}</tr>
    ${lines.map((l, i) => `<tr><td style="${B}">${fa(i + 1)}</td><td style="${B};text-align:right">${esc(l.description)}</td><td style="${B}">${esc(l.unit || '')}</td><td style="${B}">${n(l.quantity)}</td><td style="${B}">${fa(w(l))}</td><td style="${B}">${n(l.unit_price)}</td><td style="${B}">${n(tot(l))}</td><td style="${B}">${esc(l.notes || '')}</td></tr>`).join('')}
    <tr><td colspan="6" style="${B};font-weight:bold;text-align:right">جمع کل :</td><td style="${B};font-weight:bold">${n(lines.reduce((a, l) => a + tot(l), 0))}</td><td style="${B}"></td></tr></table>
    <div style="margin:40px 0 0 0;text-align:left;line-height:2.4">پیمانکار:<br>مهر، امضا و تاریخ:</div></div>`;
  const rows = []; for (let i = 0; i < 10; i++) rows.push(lines[i] || {});
  const mon = `<div class="pg" dir="rtl" style="font-family:Vazirmatn;font-size:10pt;color:#000">
    <table style="border-collapse:collapse;width:100%;margin-bottom:8px"><tr><td style="font-weight:bold;font-size:14pt">صورت وضعیت کارگاهی پیمانکاران</td><td style="text-align:left">تاریخ: <b>${fa(s.sheet_date || '')}</b></td></tr>
      <tr><td>نام پیمانکاری: آقای ${esc(s.contractor || '')}</td><td style="text-align:left">کارکرد : <b>${monthTxt}</b></td></tr></table>
    <table style="border-collapse:collapse;width:100%"><tr>${['ردیف', 'شرح عملیات', 'واحد', 'مقدار انجام شده', 'مقدار تایید شده', 'توضیحات'].map(h => `<th style="${B};background:#D9E1F2">${h}</th>`).join('')}</tr>
    ${rows.map((l, i) => `<tr style="height:26px"><td style="${B}">${fa(i + 1)}</td><td style="${B};text-align:right">${esc(l.description || '')}</td><td style="${B}">${esc(l.unit || '')}</td><td style="${B}">${n(l.quantity)}</td><td style="${B}">${n(l.approved)}</td><td style="${B}">${esc(l.notes || '')}</td></tr>`).join('')}</table>
    <table style="border-collapse:collapse;width:100%;margin-top:14px"><tr>${['نماینده پیمانکاری', 'سرپرست اجرا', 'سرپرست کنترل کیفیت', 'سرپرست دفتر فنی', 'سرپرست کارگاه'].map(h => `<td style="${B};height:90px;vertical-align:top;font-weight:bold">${h}</td>`).join('')}</tr></table></div>`;
  return wpa + mon;
}

// a letter on A4: number/date/attachment top left, then recipient, subject, body, and the signer on the left
function letterHtml(f) {
  const sign = f.signer === 'mahmoudian' ? ['سرپرست کارگاه شمع سازی', 'عنایت اله محمودیان مهر'] : ['احمدرضا کاروان'];
  const body = (f.body || '').split('\n').filter(x => x.trim()).map(p => `<p style="margin:0 0 8px;text-indent:2em;text-align:justify">${esc(p)}</p>`).join('');
  return `<div class="pg" dir="rtl" style="font-family:Vazirmatn;font-size:12pt;color:#000;line-height:2">
    <table style="width:100%;border-collapse:collapse"><tr><td style="border:none;text-align:right"><img src="logo.jpg" style="height:70px"></td>
      <td style="border:none;text-align:left;font-size:11pt;line-height:1.9">شماره: ${esc(fa(f.no || ''))}<br>تاریخ: ${esc(fa(f.date || ''))}<br>پیوست: ${f.attachment ? 'دارد' : 'ندارد'}</td></tr></table>
    <div style="margin-top:24px;font-weight:bold">${esc(f.recipient_title || '')}<br>${esc(f.recipient_name || '')}</div>
    <div style="margin:12px 0"><b>موضوع:</b> ${esc(f.subject || '')}</div>
    <div style="margin-bottom:8px">${esc(f.greeting || '')}</div>${body}
    <div style="margin-top:16px">${esc(f.closing || '')}</div>
    <div style="margin-top:30px;text-align:center;width:40%;margin-right:auto;font-weight:bold">${sign.map(esc).join('<br>')}</div></div>`;
}

function dailyFormHtml(d) {
  const day = d.date, has = r => r.marks[day] === 'present' && (!d.opt_in.includes(r.contractor_id) || r.lunch.includes(day));
  const here = d.rows.filter(r => r.marks[day]);
  const pages = [here.filter(r => r.contractor_id === d.main).sort((a, b) => a.id - b.id),
    here.filter(r => r.contractor_id !== d.main).sort((a, b) => ((a.contractor_id || 0) - (b.contractor_id || 0)) || a.id - b.id)].filter(p => p.length);
  const td = 'style="border:1px solid #000;padding:7px;text-align:center;vertical-align:middle;font-weight:bold"';
  const green = 'style="border:1px solid #000;padding:7px;text-align:center;vertical-align:middle;font-weight:bold;background:#A9D08E"';
  const cols = [['ردیف', 4], ['نام و نام خانوادگی', 20], ['شماره ملی', 13], ['سمت', 11], ['از ساعت', 6], ['الی ساعت', 6], ['تعداد حضور', 7], ['تعداد ناهار', 8], ['توضیحات', 25]];
  // header counts are for the whole day, both pages (the Excel form: H2 =SUM(H4:H70), J2 =SUM(I4:J70))
  const present = here.filter(r => r.marks[day] === 'present').length, lunches = here.filter(has).length;
  let n = 0;
  return pages.map(page => {
    const body = page.map(r => { n++; const cells = [fa(n), esc(r.name), fa(r.national_id), esc(r.job), '', '', r.marks[day] === 'present' ? fa(1) : '', has(r) ? fa(1) : '', ''];
      return `<tr>${cells.map((v, i) => `<td ${td} width="${cols[i][1]}%">${v}</td>`).join('')}</tr>`; }).join('');
    return `<div class="pg"><table dir="rtl" style="border-collapse:collapse;font-size:9pt;width:100%;color:#000;font-family:Vazirmatn">
      <tr><td ${td} colspan="2"><img src="logo.jpg" width="170"></td><td ${td}>آمار روزانه پیمانکاری<br>محمودیان</td>
      <td ${td} colspan="2">تعداد شام</td><td ${td} colspan="2">تعداد حضور &nbsp; ${fa(present)}</td><td ${td}>تعداد ناهار &nbsp; ${fa(lunches)}</td><td ${td}>تاریخ : &nbsp; ${fa(d.dateJ)}</td></tr>
      <tr>${cols.map(([h, w]) => `<td ${green} width="${w}%">${h}</td>`).join('')}</tr>${body}
      <tr>${[['پیمانکار', 2], ['واحد اجرایی', 2], ['مدیریت کارگاه', 5]].map(([x, c]) => `<td ${td} colspan="${c}" height="110" valign="top">${x}<br><br>امضا :</td>`).join('')}</tr></table></div>`;
  }).join('<br>');
}

// «گزارش روزانه گروه اجرایی ساخت شمع» (A4 landscape), same blue look as «آمار روزانه کلی» / «نفر روز و تولید کلی»
function dayHtml(r, x) {
  const n = v => v == null ? '' : num(v);
  const head = '#2F5597', light = '#D9E1F2', zebra = '#F7F7F7', today = '#DDEBF7', B = 'border:1px solid #555;padding:4px 5px;vertical-align:middle;';
  const cell = (v, o = {}) => `<td style="${B}text-align:${o.align || 'center'};background:${o.bg || '#fff'};${o.color ? `color:${o.color};` : ''}${o.bold ? 'font-weight:bold;' : ''}${o.size ? `font-size:${o.size};` : ''}">${v}</td>`;
  const bar = (t, span) => `<tr><td colspan="${span}" style="${B}background:${head};color:#fff;font-weight:bold;text-align:right;font-size:12pt">${t}</td></tr>`;
  const block = (title, heads, rows) => `<table style="border-collapse:collapse;width:100%">${bar(title, heads.length)}
    <tr>${heads.map(h => cell(h, { bg: light, bold: 1 })).join('')}</tr>${rows.map((row, i) => `<tr>${row.map(([v, o]) => cell(v, { bg: i % 2 ? zebra : '#fff', ...o })).join('')}</tr>`).join('')}</table>`;
  const mach = r.machines.map(m => [[esc(m.name), { align: 'right' }], [n(m.active), { bold: 1, color: head }], [n(m.ready), {}], [esc(m.unit), {}]]);
  const staff = r.staff.map(s => [[esc(s.role), { align: 'right' }], [n(s.total), {}], [n(s.present), { bold: 1, color: head }]]);
  staff.push([['جمع کل', { bold: 1, bg: light, align: 'right' }], [n(r.staff_total), { bold: 1, bg: light }], [n(r.staff_present), { bold: 1, bg: light }]]);
  const work = r.work.map((w, i) => [[fa(i + 1), {}], [esc(w.label), { align: 'right' }], [n(w.before), {}], [n(w.today), { bold: 1, bg: today, color: head }], [n(w.total), { bold: 1 }], [w.unit, {}]]);
  const sign = v => v == null ? '#000' : v < 0 ? '#B00020' : '#1E6B1E';
  const st = (t, v, c) => `<td style="${B}width:20%;text-align:center;background:#fff;padding:8px 4px"><div style="color:#555;font-size:9pt">${t}</div><div style="font-size:22pt;font-weight:bold;color:${c || head}">${n(v)}</div></td>`;
  const logo = x.logo_right ? `<img src="${x.logo_right}" style="height:58px">` : '';
  return `<div style="font-family:Vazirmatn;font-size:8.5pt;color:#000" dir="rtl">
    <div style="display:flex;align-items:center;justify-content:space-between;border-bottom:3px solid ${head};padding-bottom:6px;margin-bottom:8px">
      ${logo}<div style="font-size:18pt;font-weight:bold;color:${head}">گزارش روزانه گروه اجرایی ساخت شمع (کاروان)</div>
      <div style="background:${head};color:#fff;font-size:13pt;padding:6px 14px;border-radius:4px">تاریخ: <b>${fa(r.dayJ)}</b></div></div>
    <table style="border:0;border-collapse:collapse;width:100%"><tr><td style="width:47%;vertical-align:top;border:0;padding:0 0 0 4px">${block('کارهای اجرایی', ['ردیف', 'شرح', 'تا دیروز', 'امروز', 'مجموع', 'واحد'], work)}</td>
      <td style="width:22%;vertical-align:top;border:0;padding:0 4px">${block('نیروی انسانی', ['شرح نفرات', 'تعداد کلی', 'حضور'], staff)}</td>
      <td style="width:31%;vertical-align:top;border:0;padding:0 4px 0 0">${block('ماشین آلات', ['نام دستگاه', 'فعال', 'آماده به کار', 'واحد'], mach)}</td></tr></table>
    <table style="border-collapse:collapse;width:100%;margin-top:8px">${bar('آمار کلی تولید شمع', 5)}<tr>
      ${st('تولید شمع تا دیروز', r.pours_before)}${st('تولید شمع امروز', r.pours_today)}${st('مجموع', r.pours_total)}
      ${st(`اختلاف امروز برنامه (${fa(r.plan.plan_daily_target)} در روز)`, r.dev_today, sign(r.dev_today))}${st(`اختلاف کلی برنامه (از ${fa(r.baseJ)})`, r.dev_all, sign(r.dev_all))}</tr></table>
    <table style="border-collapse:collapse;width:100%;margin-top:8px"><tr><td style="${B}text-align:right;vertical-align:top;background:#fff"><b style="color:${head}">موانع و مشکلات :</b><br>${esc(r.problems || '—').replace(/\n/g, '<br>')}</td>
      <td style="${B}width:22%;height:110px;vertical-align:top;text-align:center;background:${light}"><b>امضاء سرپرست اجرائی (کاروان)</b></td><td style="${B}width:22%;vertical-align:top;text-align:center;background:${light}"><b>امضاء سرپرست اجرائی کارفرما</b></td></tr></table></div>`;
}

// ---- pages (same menu as the Python app). build(page) fills #page; only the current page may paint (late replies ignored).
let BOOT, current = 0;
const live = (t) => t === current;

const TEXT_FIELDS = [['national_id', 'کد ملی *'], ['first_name', 'نام *'], ['last_name', 'نام خانوادگی *'], ['father_name', 'نام پدر'], ['personnel_no', 'شماره پرسنلی'],
  ['job_title', 'سمت'], ['mobile', 'موبایل'], ['gender', 'جنسیت'], ['birth_place', 'محل تولد'], ['education', 'تحصیلات'], ['field_of_study', 'رشته'],
  ['marital_status', 'وضعیت تأهل'], ['cert', 'شماره شناسنامه'], ['father_place', 'محل تولد پدر'], ['mother_place', 'محل تولد مادر'], ['referrer', 'معرف'], ['card_no', 'شماره کارت'], ['iban', 'شبا'], ['insurance_no', 'شماره بیمه'], ['postal_code', 'کد پستی']];
const DATE_FIELDS = [['birth_date', 'تاریخ تولد'], ['hire_date', 'تاریخ استخدام'], ['termination_date', 'تاریخ ترک کار']];

// EmployeeDialog: new or edit; onDone after a save
async function employeeDialog(id, onDone, contractorId) {
  const d = await api('employee_get', { id });
  const e = d.employee || {};
  const fields = [...TEXT_FIELDS.map(([k, l]) => ({ key: k, label: l, value: e[k] ?? '' })), ...DATE_FIELDS.map(([k, l]) => ({ key: k, label: l, type: 'date', value: e[k] ?? '' })),
    { key: 'contractor_id', label: 'پیمانکار / کارگاه', type: 'select', options: d.contractors.map(c => [c.name, c.id]), none: '—', value: e.contractor_id ?? contractorId ?? null },
    { key: 'children', label: 'تعداد فرزند', value: e.children ?? 0 },
    { key: 'address', label: 'آدرس', type: 'textarea', value: e.address ?? '' }, { key: 'notes', label: 'توضیحات', type: 'textarea', value: e.notes ?? '' }];
  dialog(id ? 'ویرایش پرسنل' : 'پرسنل جدید', fields, async v => { const nid = await api('employee_save', { ...v, id }); toast('ذخیره شد ✓'); onDone && onDone(nid); }, { wide: true });
}

// PersonFile: everything about one national ID
async function personFile(id) {
  const h = await api('person', { id });
  const last = h.payroll[0] || {};
  const bg = $(`<div class="modal"><div class="dlg big"><div class="bar"><div class="grow"><h3>${esc(h.name)}</h3><span class="muted">${esc(fa(h.info))}</span></div><button class="cancel">بستن</button></div></div></div>`);
  const box = bg.firstChild;
  const ks = $(`<div class="stats"></div>`);
  const k = [stat('روز حضور (کل)', 'روز'), stat('مساعده (کل)', 'ریال'), stat('خالص آخرین ماه', fa(last.month || 'ریال'))];
  k[0].set(h.attendance.reduce((s, m) => s + m.present, 0)); k[1].set(h.advances.reduce((s, a) => s + a.amount, 0)); k[2].set(last.net_pay || 0);
  ks.append(...k);
  const mk = (title, cols, rows) => { const tb = table(cols, { title: `${title} - ${h.name}`, empty: ['folder-open', 'سابقه‌ای نیست', ''] }); tb.set(rows); return [`${title} (${fa(rows.length)})`, tb]; };
  const tabsEl = tabs([
    mk('حضور ماهانه', [{ key: 'month', title: 'ماه' }, { key: 'present', title: 'حاضر', kind: 'num', total: 1 }, { key: 'absent', title: 'غایب', kind: 'num', total: 1 }], h.attendance),
    mk('کارکرد و حقوق', [{ key: 'month', title: 'ماه' }, { key: 'attendance_days', title: 'روز حضور', kind: 'num', total: 1 }, { key: 'final_hours', title: 'ساعت نهایی', kind: 'num', total: 1 },
      { key: 'final_pay', title: 'حقوق نهایی', kind: 'money', total: 1 }, { key: 'advance', title: 'مساعده', kind: 'money', total: 1 }, { key: 'debt', title: 'بدهی ماه قبل', kind: 'money', total: 1 },
      { key: 'net_pay', title: 'خالص', kind: 'money', total: 1 }], h.payroll),
    mk('مساعده', [{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'amount', title: 'مبلغ', kind: 'money', total: 1 }, { key: 'account', title: 'حساب' }, { key: 'receipt', title: 'رسید' }, { key: 'notes', title: 'توضیحات' }], h.advances),
    mk('تولید', [{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'group', title: 'گروه' }, { key: 'item', title: 'کار' }, { key: 'quantity', title: 'تعداد', kind: 'num', total: 1 }, { key: 'notes', title: 'توضیحات' }], h.piecework)]);
  box.append(ks, tabsEl);
  const close = () => bg.remove();
  bg.querySelector('.cancel').onclick = close;
  bg.addEventListener('keydown', e => e.key === 'Escape' && close());
  document.body.append(bg);
}

// ExitForm (خروج موقت کالا): header + item rows; keyboard like every entry table. Forms are never deleted.
async function exitForm(id, onDone) {
  const [f, assets] = await Promise.all([api('exit_get', { id }), api('asset_list', {})]);
  const people = [...new Set((await api('exit_list', {})).map(r => r.person))];
  const items = f.items.map(i => ({ ...i }));
  const bg = $(`<div class="modal"><div class="dlg big"><div class="bar"><h3 class="grow">${id ? 'ویرایش' : 'فرم جدید'} خروج موقت کالا</h3>
    <button class="cancel">انصراف</button><button class="pdf">${icon('file-pdf-box')} ذخیره و PDF</button><button class="primary ok">${icon('content-save')} ذخیره</button></div>
    <div class="exhead">
      <label>تاریخ <input name="date" value="${esc(fa(f.date))}" data-date size="11"></label>
      <label>نام نماینده <input name="person" value="${esc(f.person || '')}" list="ex-people"><datalist id="ex-people">${people.map(p => `<option value="${esc(p)}">`).join('')}</datalist></label>
      <label>شرکت / پیمانکاری <input name="company" value="${esc(f.company || '')}"></label>
      <label>گیت <input name="gate" value="${esc(fa(f.gate || ''))}" size="10"></label>
      <label>جهت <input name="purpose" value="${esc(f.purpose || '')}"></label>
      <label class="wide">توضیحات <input name="notes" value="${esc(f.notes || '')}"></label>
    </div></div></div>`);
  const box = bg.firstChild, head = n => box.querySelector(`[name="${n}"]`);
  const cols = [{ key: 'description', title: 'شرح کالا', edit: 1 }, { key: 'serial', title: 'شماره سریال / اموال', edit: 1 }, { key: 'quantity', title: 'تعداد', kind: 'num', edit: 1, total: 1 },
    { key: 'unit', title: 'واحد', edit: 1 }, { key: 'reason', title: 'علت خروج', edit: 1 }, { key: 'out_date', title: 'تاریخ خروج', kind: 'date', edit: 1 },
    { key: 'back_date', title: 'تاریخ عودت', kind: 'date', edit: 1 }, { key: 'notes', title: 'توضیحات', edit: 1 }];
  const codes = [...new Set(assets.flatMap(a => [a.code, a.serial]).filter(Boolean))];
  const tb = table(cols, { search: false, title: 'خروج موقت کالا', empty: ['clipboard-text-off', 'ردیفی نیست', ''],
    onEdit: async (r, k, v) => ({ [k]: v }),
    add: { fields: { description: { type: 'text', list: () => [...new Set(assets.map(a => a.name))] }, serial: { type: 'text', list: () => codes }, quantity: { type: 'num', value: '1' },
        unit: { type: 'text', value: 'دستگاه', keep: 1, list: () => ['دستگاه', 'عدد', 'شاخه', 'حلقه', 'کیلو', 'متر'] }, reason: { type: 'text', value: 'تعمیر و عودت', keep: 1 },
        out_date: { type: 'date', value: fa(f.date), keep: 1 }, back_date: { type: 'date' }, notes: { type: 'text' } },
      save: async v => {
        if (!v.description && !v.serial) { toast('شرح کالا را بنویسید'); throw 0; }
        items.push({ ...v }); tb.set(items);
      } } });
  tb.set(items);
  box.append(tb);
  const close = () => bg.remove();
  const save = async () => {
    const pending = box.querySelector('tr.addrow [data-add="description"]');
    if (pending && pending.value.trim()) { toast('ردیف آخر را با Enter یا + ثبت کنید'); pending.focus(); throw 0; }
    const v = Object.fromEntries(['date', 'person', 'company', 'gate', 'purpose', 'notes'].map(n => [n, en(head(n).value).trim()]));
    const nid = await api('exit_save', { ...v, id, items });
    toast('ذخیره شد ✓'); onDone && onDone(); return nid;
  };
  box.querySelector('.cancel').onclick = close;
  box.querySelector('.ok').onclick = async () => { try { await save(); close(); } catch { } };
  box.querySelector('.pdf').onclick = async () => { try { const nid = await save(); close(); await exitPdf(nid); } catch { } };
  bg.addEventListener('keydown', e => e.key === 'Escape' && !e.target.closest('input.cell') && close());
  document.body.append(bg);
  (id ? box.querySelector('tr.addrow [data-add]') : head('date')).focus();
}

// StatementForm (صورت وضعیت): header (number, month, C10 period, date) + rows; «ساخت شمع» rows take their count from production for the month
async function statementForm(id, onDone) {
  const f = await api('st_get', { id });
  const lines = f.lines.map(l => ({ ...l }));
  const calc = l => (+l.quantity || 0) * (l.weight == null || l.weight === '' ? 1 : +l.weight) * (+l.unit_price || 0);
  lines.forEach(l => l.total = calc(l));
  const mo = (f.month || '').replace('-', '/');
  const bg = $(`<div class="modal"><div class="dlg big"><div class="bar"><h3 class="grow">${id ? 'ویرایش' : 'جدید:'} صورت وضعیت</h3>
    <button class="cancel">انصراف</button><button class="fill">${icon('pillar')} مقادیر از تولید</button><button class="xls">${icon('microsoft-excel')} ذخیره و اکسل</button><button class="primary ok">${icon('content-save')} ذخیره</button></div>
    <div class="exhead">
      <label>شماره صورت وضعیت <input name="number" value="${esc(fa(f.number ?? ''))}" size="5"></label>
      <label>ماه کارکرد <input name="month" value="${esc(fa(mo))}" size="8" placeholder="۱۴۰۵/۰۸"></label>
      <label>دوره (C10) <input name="period" value="${esc(f.period || '')}"></label>
      <label>تاریخ <input name="sheet_date" value="${esc(fa(f.sheet_date || ''))}" size="11" readonly title="همیشه روز آخر ماه کارکرد"></label>
      <label>پیمانکار <input name="contractor" value="${esc(f.contractor || '')}"></label>
      <label>شماره قرارداد <input name="contract_no" value="${esc(f.contract_no || '')}"></label>
      <label class="wide">موضوع قرارداد <input name="subject" value="${esc(f.subject || '')}"></label>
      <label class="wide">توضیحات <input name="notes" value="${esc(f.notes || '')}"></label>
    </div></div></div>`);
  const box = bg.firstChild, head = n => box.querySelector(`[name="${n}"]`);
  const cols = [{ key: 'description', title: 'شرح', edit: 1 }, { key: 'unit', title: 'واحد', edit: 1 }, { key: 'quantity', title: 'مقدار', kind: 'num', edit: 1 },
    { key: 'weight', title: 'ضریب وزنی', kind: 'num', edit: 1 }, { key: 'unit_price', title: 'بهای واحد (ریال)', kind: 'money', edit: 1 },
    { key: 'total', title: 'بهای کل (ریال)', kind: 'money', total: 1 }, { key: 'approved', title: 'مقدار تایید شده', kind: 'num', edit: 1 }, { key: 'notes', title: 'توضیحات', edit: 1 }];
  const numKeys = ['quantity', 'weight', 'unit_price', 'approved'];
  const tb = table(cols, { search: false, title: 'صورت وضعیت', empty: ['clipboard-text-off', 'ردیفی نیست', ''],
    onEdit: async (r, k, v) => {
      const val = numKeys.includes(k) ? (v === '' ? null : Number(v.replace(/[,٬]/g, ''))) : v;
      if (numKeys.includes(k) && val != null && isNaN(val)) { toast('عدد بنویسید'); throw 0; }
      const n = { ...r, [k]: val }; return { [k]: val, total: calc(n) };
    },
    add: { fields: { description: { type: 'text' }, unit: { type: 'text', value: 'عدد', keep: 1 }, quantity: { type: 'num' }, weight: { type: 'num', value: '1', keep: 1 },
        unit_price: { type: 'money' }, approved: { type: 'num' }, notes: { type: 'text' } },
      save: async v => {
        if (!v.description) { toast('شرح را بنویسید'); throw 0; }
        const l = { ...v }; numKeys.forEach(k => l[k] = l[k] === '' || l[k] == null ? null : Number(String(l[k]).replace(/[,٬]/g, '')));
        l.total = calc(l); lines.push(l); tb.set(lines);
      } } });
  tb.set(lines);
  box.append(tb);
  // month typed by hand → C10 and the date follow (until the user changes them), counts refreshed
  head('month').addEventListener('change', async () => {
    const m = en(head('month').value).trim().match(/^(1[34]\d\d)\/(\d{1,2})$/);
    if (!m) return toast('ماه را مثل ۱۴۰۵/۰۸ بنویسید');
    const y = +m[1], mm = +m[2];
    head('period').value = MONTHS[mm - 1] + y;
    head('sheet_date').value = fa(`${y}/${pad2(mm)}/${pad2(jDays(y, mm))}`);
    await fill();
  });
  const fill = async () => {
    const c = await api('st_fill', { month: en(head('month').value) });
    let n = 0;
    lines.forEach(l => { if (l.item_code) { l.quantity = c[l.item_code] || 0; l.total = calc(l); n++; } });
    tb.set(lines); toast(fa(`${n} ردیف از تولید به‌روز شد`));
  };
  box.querySelector('.fill').onclick = fill;
  const close = () => bg.remove();
  const save = async () => {
    const pending = box.querySelector('tr.addrow [data-add="description"]');
    if (pending && pending.value.trim()) { toast('ردیف آخر را با Enter یا + ثبت کنید'); pending.focus(); throw 0; }
    const v = Object.fromEntries(['number', 'month', 'period', 'sheet_date', 'contractor', 'contract_no', 'subject', 'notes'].map(n => [n, en(head(n).value).trim()]));
    const nid = await api('st_save', { ...v, id, lines });
    toast('ذخیره شد ✓'); onDone && onDone(); return nid;
  };
  box.querySelector('.cancel').onclick = close;
  box.querySelector('.ok').onclick = async () => { try { await save(); close(); } catch { } };
  box.querySelector('.xls').onclick = async () => { try { const nid = await save(); close(); if (await api('st_xlsx', { id: nid })) toast('فایل اکسل ذخیره شد ✓'); } catch { } };
  bg.addEventListener('keydown', e => e.key === 'Escape' && !e.target.closest('input.cell') && close());
  document.body.append(bg);
  head('number').focus();
}

// ---- گیت پاس: the columns of لیست اصلی / مهمان (person columns from پرسنل unless typed over), and the printed sheet
const GP_PERSON = [['first_name', 'نام'], ['last_name', 'نام خانوادگی'], ['national_id', 'کد ملی', 'nid'], ['id_no', 'شماره شناسنامه', 'nid'], ['father', 'نام پدر'],
  ['b_day', 'روز'], ['b_month', 'ماه'], ['b_year', 'سال'], ['birth_place', 'محل تولد'], ['issue_place', 'محل صدور'], ['father_place', 'محل تولد پدر'], ['mother_place', 'محل تولد مادر']];
const GP_PASS = [['yellow', 'پاس زرد', 'tick'], ['white', 'پاس سفید', 'tick'], ['unit', 'واحد / بخش درخواست کننده'], ['start_date', 'تاریخ', 'date'], ['days', 'مدت (روز)', 'num'],
  ['expiry', 'تاریخ انقضا', 'date', 1], ['left', 'روز مانده', 'num', 1], ['role', 'سمت'], ['face_place', 'محل زدن فیس'], ['coding', 'کدینگ'], ['tracking', 'کد رهگیری'],
  ['v_text', 'طب کار و کلاس ایمنی', 'text', 1], ['notes', 'یادداشت']];
const gpCols = (person = true) => [...(person ? GP_PERSON : GP_PERSON.slice(0, 3)), ...GP_PASS].map(([key, title, kind, ro]) =>
  ({ key, title, kind: kind === 'date' ? 'text' : kind, edit: ro ? 0 : 1 }));
const gpColor = r => ({ ...r, _color: r.left == null ? 'muted' : r.left < 0 ? 'bad' : r.left <= 7 ? 'warn' : null,
  _tip: r.left == null ? '' : r.left < 0 ? `${fa(-r.left)} روز است که تمام شده` : `${fa(r.left)} روز مانده` });
const GP_KINDS = { new: 'جدید', renew: 'تمدید', guest: 'مهمان' };

// the printed «گیت پاس» / «مهمان» sheet: same columns, two header rows, seven signatures and the eight notes (A4 landscape)
function gpPrint(req) {  // the original Excel form «گیت پاس» (web/gatepass.xlsx), opened in Excel to print
  return api('gp_xlsx', { id: req.id });
}

let GP_PICK = null;  // people handed to the گیت پاس page: { kind, rows }
let GP_HOLD = null;  // the درخواست page's unsaved people while the user picks more in لیست اصلی

// لیست اصلی (staff) and مهمان (guest): every column editable, expiry colours, import, order for the chosen row
function gpListPage(pg, t, kind) {
  const bar = $(`<div class="bar"><label><input type="checkbox" id="gs"> فقط تمام‌شده و ۷ روز مانده</label><span class="grow"></span></div>`);
  const imp = $(`<button>${icon('database-import')} ورود از اکسل گیت پاس</button>`), del = $(`<button class="danger">${icon('delete')} حذف</button>`),
    move = $(`<button>${icon('account-group')} ${kind === 'guest' ? 'انتقال به لیست اصلی' : 'انتقال به مهمان'}</button>`),
    order = $(`<button class="primary">${icon('printer')} ${kind === 'guest' ? 'گیت پاس مهمان' : 'سفارش گیت پاس'}</button>`);
  bar.append(imp, move, del, order);
  const k = { all: stat('نفرات', 'نفر'), bad: stat('تمام شده', 'نفر'), soon: stat('۷ روز یا کمتر', 'نفر') };
  const ks = $(`<div class="stats"></div>`); ks.append(...Object.values(k));
  let emps = [], rows = [];
  const fields = kind === 'staff'
    ? { first_name: { type: 'text', list: () => emps.map(e => `${e.name} – ${e.national_id}`) }, start_date: { type: 'date', value: BOOT.todayJ, keep: 1 }, days: { type: 'num', value: '30', keep: 1 }, face_place: { type: 'text', value: 'گیت 18', keep: 1 } }
    : Object.fromEntries([...GP_PERSON.map(([key]) => [key, { type: 'text' }]), ['unit', { type: 'text', value: 'احداث-پ محمودیان', keep: 1 }], ['role', { type: 'text' }],
        ['start_date', { type: 'date', value: BOOT.todayJ, keep: 1 }], ['days', { type: 'num', value: '10', keep: 1 }], ['face_place', { type: 'text', value: 'گیت C - 18', keep: 1 }]]);
  // لیست اصلی is for watching days left: five read-only columns, soonest first; new people and renewals go through «سفارش گیت پاس»
  // both lists: every column editable (user 2026-12-09: لیست اصلی too), soonest expiry first on لیست اصلی
  const tb = table([{ key: 'pick', title: 'انتخاب', kind: 'tick', edit: 1 }, ...gpCols(true)], { title: kind === 'staff' ? 'لیست اصلی گیت پاس' : 'مهمان',
    empty: ['card-account-details', 'نفری ثبت نشده', kind === 'guest' ? 'در ردیف آخر بنویسید یا از اکسل وارد کنید' : 'در ردیف آخر نام را بنویسید یا از اکسل وارد کنید'],
    onEdit: (r, key, v) => key === 'pick' ? { pick: !!v } : api('gp_save', { id: r.id, key, text: v }).then(gpColor),
    add: { fields, save: async v => {
      await api('gp_save', kind === 'staff' ? { kind, person: v.first_name, start_date: v.start_date, days: v.days, face_place: v.face_place, white: '1' } : { kind, ...v, white: '1' });
      toast('ثبت شد ✓'); load();
    } } });
  const c = card(); c.append(tb); pg.append(bar, ks, c);
  async function load() {
    [rows, emps] = await Promise.all([api('gp_list', { kind }), kind === 'staff' ? api('employees', { active: 1 }) : []]);
    if (!live(t)) return;
    const only = bar.querySelector('#gs').checked;
    tb.set(rows.filter(r => !only || (r.left != null && r.left <= 7)).sort((a, b) => kind === 'staff' ? (a.left ?? 1e9) - (b.left ?? 1e9) : 0).map(gpColor));
    k.all.set(rows.length); k.bad.set(rows.filter(r => r.left != null && r.left < 0).length); k.soon.set(rows.filter(r => r.left != null && r.left >= 0 && r.left <= 7).length);
  }
  bar.querySelector('#gs').onchange = load;
  imp.onclick = async () => {
    const x = await api('gp_import', {}); if (!x) return;
    toast(fa(`${x.staff} نفر لیست اصلی · ${x.guests} مهمان · ${x.medical} طب کار · ${x.klass} کلاس ایمنی` + (x.skipped ? ` · ${x.skipped} تکراری` : '')), 6000); load();
  };
  const chosen = () => { const p = tb.rows().filter(x => x.pick), r = tb.current(); return p.length ? p : r ? [r] : []; };  // ticked rows, else the selected one
  del.onclick = async () => { const rs = chosen(); if (!rs.length) return toast('ردیف‌ها را تیک بزنید');
    if (!await confirmBox(`${rs.length > 1 ? fa(rs.length) + ' نفر' : rs[0].name} از ${kind === 'guest' ? 'مهمان‌ها' : 'لیست اصلی'} حذف شود؟`)) return;
    try { for (const r of rs) await api('gp_delete', { table: 'gp_pass', id: r.id }); } finally { load(); } };
  move.onclick = async () => { const rs = chosen(); if (!rs.length) return toast('ردیف‌ها را تیک بزنید');
    const to = kind === 'guest' ? 'staff' : 'guest';
    if (!await confirmBox(`${rs.length > 1 ? fa(rs.length) + ' نفر' : rs[0].name} به ${to === 'guest' ? 'مهمان' : 'لیست اصلی'} برود؟`)) return;
    try { for (const r of rs) await api('gp_move', { id: r.id, to }); toast(fa(`${rs.length} نفر منتقل شد`)); } finally { load(); } };
  order.onclick = () => { GP_PICK = { kind: kind === 'guest' ? 'guest' : 'renew', rows: chosen() }; go('gporder'); };
  load();
}

// طب کار / کلاس ایمنی: name, national ID, date (+ company), all editable
function gpDocPage(pg, t, table_) {
  const bar = $(`<div class="bar"><span class="grow"></span></div>`), del = $(`<button class="danger">${icon('delete')} حذف</button>`), imp = $(`<button>${icon('database-import')} ورود از اکسل گیت پاس</button>`);
  bar.append(imp, del);
  const cols = [{ key: 'name', title: 'نام و نام خانوادگی', edit: 1 }, { key: 'national_id', title: 'کد ملی', kind: 'nid', edit: 1 },
    { key: 'date', title: table_ === 'class' ? 'تاریخ کلاس' : 'تاریخ انقضا', edit: 1 }, ...(table_ === 'medical' ? [{ key: 'company', title: 'شرکت', edit: 1 }] : []), { key: 'notes', title: 'توضیحات', edit: 1 }];
  const tb = table(cols, { title: table_ === 'class' ? 'کلاس ایمنی' : 'طب کار', empty: ['table-off', 'ردیفی نیست', 'در ردیف آخر بنویسید یا از اکسل وارد کنید'],
    onEdit: (r, key, v) => api('gp_doc_save', { table: table_, id: r.id, key, text: v }),
    add: { fields: Object.fromEntries(cols.map(c => [c.key, { type: c.key === 'date' ? 'date' : 'text' }])), save: async v => { await api('gp_doc_save', { table: table_, ...v }); toast('ثبت شد ✓'); load(); } } });
  const c = card(); c.append(tb); pg.append(bar, c);
  async function load() { const rows = await api('gp_doc_list', { table: table_ }); if (live(t)) tb.set(rows); }
  del.onclick = async () => { const r = tb.current(); if (!r) return toast('یک ردیف را انتخاب کنید');
    if (await confirmBox(`ردیف ${r.name || r.national_id} حذف شود؟`)) { await api('gp_delete', { table: table_ === 'class' ? 'gp_class' : 'gp_medical', id: r.id }); load(); } };
  imp.onclick = async () => { const x = await api('gp_import', {}); if (x) { toast(fa(`${x.medical} طب کار · ${x.klass} کلاس ایمنی · ${x.staff} لیست اصلی · ${x.guests} مهمان`), 6000); load(); } };
  load();
}

// the printed form: the Excel «خروج موقت کالا» sheet cell for cell (13 columns A–M right to left, same widths, row heights, merges and borders)
async function exitPdf(id) {
  const f = await api('exit_get', { id });
  const W = [9, 8.4, 13.8, 9, 8.4, 11.2, 9, 10, 9, 8.4, 10.9, 13.2, 14.5], H = r => ({ 1: 14, 2: 14, 3: 14, 4: 37, 5: 21, 6: 34, 7: 34, 8: 20, 9: 30, 20: 23, 21: 32, 22: 43 })[r] || (r >= 10 && r <= 19 ? 44 : 20);
  const K = '2px solid #000', T = '1px solid #000';
  const c = (v, span, o = {}) => `<td colspan="${span}"${o.rows ? ` rowspan="${o.rows}"` : ''} style="border:${o.b || T};text-align:${o.al || 'center'};vertical-align:${o.va || 'middle'};font-size:${o.sz || 12}pt;${o.bold ? 'font-weight:bold;' : ''}padding:2px 4px">${v}</td>`;
  const tr = (r, cells) => `<tr style="height:${H(r)}pt">${cells}</tr>`;
  const items = [...f.items]; while (items.length < 10) items.push({});
  const sign = ['مدیرکارگاه پیمانکار', 'مدیر اجرایی کنسرسیوم', 'مدیر انتظامات بنیاد تعاون ناجا', 'نماینده پیمانکار', 'مسؤل کنترل کالا', 'نماینده کنسرسیوم :<br>مدیر ساختمان و نصب/مدیر سایت'];
  const free = 'border:none';
  const html = `<div class="pg"><table dir="rtl" style="border-collapse:collapse;width:100%;table-layout:fixed;color:#000;border:${K}">
    <colgroup>${W.map(w => `<col style="width:${(w / 135.2 * 100).toFixed(2)}%">`).join('')}</colgroup>
    ${tr(1, c('<img src="logo.jpg" style="max-height:70pt;max-width:95%">', 4, { rows: 4, b: K }) + c('خروج موقت کالا', 5, { rows: 4, b: K, sz: 20 }) + c('تاریخ :', 2, { rows: 4, b: K, sz: 16 }) + c(esc(fa(f.date)), 2, { rows: 4, b: K, sz: 16 }))}
    ${tr(2, '')}${tr(3, '')}${tr(4, '')}
    ${tr(5, `<td colspan="13" style="${free}"></td>`)}
    ${tr(6, c('احتراماً اقلام مشروحه ذیل توسط آقای', 3, { al: 'right', b: 'none' }) + c(`<b>${esc(f.person)}</b>`, 2, { b: 'none' }) + c('نماینده شرکت/پیمانکاری', 2, { b: 'none' })
      + c(`<b>${esc(f.company || '')}</b>`, 1, { b: 'none' }) + c('به طور موقت ازگیت', 2, { b: 'none' }) + c(`<b>${esc(fa(f.gate || ''))}</b>`, 1, { b: 'none' }) + c(esc(f.purpose || ''), 2, { al: 'right', b: 'none' }))}
    ${tr(7, c('خارج و پس از تعمیر به این شرکت عودت خواهد شد.', 13, { al: 'right', b: 'none' }))}
    ${tr(8, `<td colspan="13" style="${free}"></td>`)}
    ${tr(9, [['ردیف', 1], ['شرح کالا', 4], ['شماره سریال / اموال', 2], ['تعداد', 1], ['واحد', 1], ['علت خروج', 2], ['تاریخ خروج', 1], ['تاریخ عودت', 1]].map(([h, n]) => c(h, n, { b: K, sz: 14 })).join(''))}
    ${items.map((r, i) => tr(10 + i, c(fa(i + 1), 1, { sz: 11 }) + c(esc(r.description || ''), 4, { sz: 14 }) + c(esc(fa(r.serial || '')), 2, { sz: 14 }) + c(r.quantity != null ? fa(r.quantity) : '', 1, { sz: 14 })
      + c(esc(r.unit || ''), 1, { sz: 14 }) + c(esc(r.reason || ''), 2, { sz: 14 }) + c(esc(fa(r.out_date || '')), 1, { sz: 12 }) + c(esc(fa(r.back_date || '')), 1, { sz: 12 }))).join('')}
    ${tr(20, c('نظریه نماینده ی حراست ملی مهندسی :', 7, { rows: 3, b: K, al: 'right', va: 'top', sz: 14 }) + c('نظریه مدیر انتظامات کنسرسیوم :', 6, { rows: 3, b: K, al: 'right', va: 'top', sz: 14 }))}
    ${tr(21, '')}${tr(22, '')}
    ${tr(23, sign.map((x, i) => c(x, i === 5 ? 3 : 2, { rows: 3, b: K, bold: 1 })).join(''))}${tr(24, '')}${tr(25, '')}
    ${tr(26, sign.map((x, i) => c('', i === 5 ? 3 : 2, { rows: 7, b: K })).join(''))}${[27, 28, 29, 30, 31, 32].map(r => tr(r, '')).join('')}
  </table></div>`;
  await printPdf(`خروج موقت ${f.date} ${f.items.map(i => i.description).filter(Boolean).slice(0, 2).join(' و ')}`.replace(/\//g, '-'), false, html);
}

/** Every period of one price (t price) or one person's base pay (t wage): from, to, amount and notes are typed in place; one period can be deleted. */
function rateHistory(t, title, onChange) {
  const el = card(title), del = $(`<button class="danger">${icon('delete')} حذف این بازه</button>`), bar = $(`<div class="bar"><span class="muted grow">تاریخ‌ها و مبلغ گذشته را هم می‌شود عوض کرد؛ بازه کناری خودش جابه‌جا می‌شود</span></div>`);
  let id = null;
  const tb = table([{ key: 'from', title: 'از', kind: 'date', edit: 1 }, { key: 'to', title: 'تا', kind: 'date', edit: 1 }, { key: 'price', title: 'مبلغ (ریال)', kind: 'money', edit: 1 }, { key: 'notes', title: 'توضیحات', edit: 1 }],
    { search: false, empty: ['history', 'یک ردیف را انتخاب کنید', ''], onEdit: async (r, k, v) => {
      const n = { ...r, [k]: v };
      await api('rate_edit', { t, id: r.id, value: n.price, start: n.from, end: n.to, notes: n.notes }); toast('ذخیره شد ✓'); setTimeout(() => { el.show(id); onChange(); }, 0); return { [k]: v };
    } });
  del.onclick = async () => { const r = tb.current(); if (!r) return toast('یک بازه را انتخاب کنید');
    if (!await confirmBox(`مبلغ ${num(r.price)} ریال از ${fa(r.from)} حذف شود؟ بازه کناری جای آن را می‌گیرد.`)) return;
    await api('rate_edit', { t, id: r.id, del: 'True' }); toast('حذف شد'); el.show(id); onChange(); };
  bar.append(del); el.append(bar, tb); tb.set([]);
  el.show = async x => { id = x; const h = x == null ? [] : await api('price_history', { id: x, t }); if (x === id) tb.set(h); };
  return el;
}

// قیمت‌ها › حقوق پایه: daily and hourly base pay of each active محمودیان person; typing either one saves a new wage from the chosen date
function basePay(t) {
  const w = $(`<div class="col"></div>`);
  const first = BOOT.todayJ.replace(/\/\d+$/, '/01');
  const bar = $(`<div class="bar"><span>مزد جدید از تاریخ:</span><input size="11" data-date></div>`), on = bar.querySelector('input');
  on.value = fa(first);
  const note = $(`<p class="muted note">پرسنل محمودیان · برای تغییر، روی مزد روزانه یا ساعتی دوبار کلیک کنید و عدد را به ریال بنویسید ·
    مزد ساعتی = مزد روزانه ÷ ۱۰ (هر روز کاری ۱۰ ساعت)، پس با تغییر یکی، دیگری خودش حساب می‌شود · مزد جدید از تاریخ بالا به بعد حساب می‌شود و همان مزدی است که «کارکرد و حقوق» با آن حقوق را حساب می‌کند</p>`);
  const tb = table([{ key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام' }, { key: 'job', title: 'سمت' },
    { key: 'daily', title: 'مزد روزانه (ریال)', kind: 'money', edit: 1 }, { key: 'hourly', title: 'مزد ساعتی (ریال)', kind: 'money', edit: 1 },
    { key: 'since', title: 'از تاریخ', kind: 'date' }],
    { empty: ['account-hard-hat', 'پرسنل فعالی برای محمودیان نیست', ''], title: 'حقوق پایه محمودیان', onPick: r => hist.show(r.id),
      onEdit: async (r, k, v) => {
        if (!v) { toast('مبلغ را بنویسید'); throw new Error(); }
        const x = await api('wage_set', { employee_id: r.id, key: k, value: v, start: en(on.value) });
        toast('مزد ' + r.name + ' ذخیره شد ✓'); hist.show(r.id); return x;
      } });
  const load = () => api('wages').then(rows => { if (live(t)) tb.set(rows); });
  const hist = rateHistory('wage', 'سابقه مزد نفر انتخاب‌شده (روزانه)', load);
  const c = card(); c.append(tb); c.style.flex = '3'; hist.style.flex = '2'; w.append(bar, note, c, hist);
  load();
  return w;
}

// PriceDialog: a price for a period, past or future
async function priceDialog(id, rows, onDone) {
  const now = r => r && r.price != null ? `${num(r.price)} ریال ${r.basis}` : 'ثبت نشده';
  const cur = rows.find(r => r.id === id) || rows[0];
  const d = dialog('تغییر قیمت', [{ key: 'id', label: 'کار', type: 'select', options: rows.map(r => [`${r.group} – ${r.item}`, r.id]), value: cur.id },
    { key: 'now', label: 'قیمت فعلی', type: 'html', html: `<b class="now muted">${esc(fa(now(cur)))}</b>` },
    { key: 'price', label: 'قیمت جدید (ریال)', type: 'money', value: cur.price != null ? num(cur.price) : '' }, { key: 'start', label: 'از تاریخ', type: 'date', value: BOOT.todayJ },
    { key: 'end', label: 'تا تاریخ', type: 'date', value: '', hint: 'خالی = تا تغییر بعدی' }, { key: 'group', type: 'check', text: 'همه کارهای همین گروه (مثلاً هر سه نوع مونتاژ)' },
    { key: 'notes', label: 'توضیحات' }],
    async v => { await api('price_set', { ...v, group: v.group ? 'True' : 'False' }); toast('قیمت ثبت شد ✓'); onDone(); },
    { ok: 'ثبت قیمت', note: 'می‌شود قیمت گذشته را هم عوض کرد: همه تولید آن بازه با قیمت جدید حساب می‌شود و بیرون از بازه دست نمی‌خورد. «تا تاریخ» خالی یعنی تا تغییر قیمت بعدی.' });
  const sel = d.querySelector('[name="id"]'), pr = d.querySelector('[name="price"]');
  sel.onchange = () => { const r = rows.find(x => x.id == sel.value); d.querySelector('.now').textContent = fa(now(r)); if (r && r.price != null) pr.value = num(r.price); };
}

const SEV = { bad: 'مهم', warn: 'هشدار', info: 'اطلاع' };
const POUR_LABELS = { pour_p1_12: 'پارت ۱ – ۱۲ متری', pour_p1_15: 'پارت ۱ – ۱۵ متری', pour_p2_12: 'پارت ۲ – ۱۲ متری', pour_p2_15: 'پارت ۲ – ۱۵ متری' };
const CHART = ['#E8920C', '#2F6FB0', '#2F8A3E', '#A855F7', '#C2413A', '#0EA5A4'];

// رسیدها of one row (expense / income / advance): add files, open, delete. onDone(count) after any change.
async function receiptsDialog(owner, id, title, onDone) {
  const d = dialog('رسیدها – ' + title, [{ type: 'html', html: '<div class="rlist"></div>' }], () => {}, { ok: 'بستن', wide: 1 });
  d.querySelector('.cancel').style.display = 'none';
  const box = d.querySelector('.rlist'), bar = $(`<div class="bar"><span class="muted grow">تصویر یا PDF رسید؛ همراه اطلاعات ذخیره و با رایانه‌های دیگر همگام می‌شود</span></div>`);
  const addB = $(`<button type="button" class="primary">${icon('paperclip')} افزودن رسید</button>`), scanB = $(`<button type="button" class="primary">${icon('printer')} اسکن</button>`);
  bar.append(scanB, addB); box.before(bar);
  // «اسکن»: paper in the scanner, one click, the page lands here as a receipt
  scanB.onclick = async () => {
    scanB.disabled = true; const old = scanB.innerHTML; scanB.innerHTML = `${icon('printer')} در حال اسکن…`;
    try { if (await api('receipt_scan', { owner, id })) { toast('اسکن شد و ذخیره شد ✓'); load(); } } finally { scanB.disabled = false; scanB.innerHTML = old; }
  };
  const load = async () => {
    const rows = await api('receipts', { owner, id });
    box.innerHTML = rows.length ? `<table><thead><tr><th>فایل</th><th class="c">حجم</th><th class="c">تاریخ</th><th></th></tr></thead><tbody>${rows.map(r =>
      `<tr><td>${esc(r.name)}</td><td class="c">${fa(Math.max(1, Math.round(r.size / 1024)))} KB</td><td class="c">${esc(fa(r.at))}</td>
       <td><button type="button" data-o="${r.id}">${icon('eye')} مشاهده</button> <button type="button" class="danger" data-x="${r.id}">${icon('delete')}</button></td></tr>`).join('')}</tbody></table>`
      : `<div class="empty">${icon('paperclip')}<b>رسیدی ثبت نشده</b></div>`;
    onDone && onDone(rows.length);
  };
  addB.onclick = async () => { const n = await api('receipt_add', { owner, id }); if (n) { toast(fa(n) + ' رسید اضافه شد ✓'); load(); } };
  box.addEventListener('click', async e => {
    const o = e.target.closest('[data-o]'), x = e.target.closest('[data-x]');
    if (o) api('receipt_open', { id: o.dataset.o });
    if (x && await confirmBox('این رسید حذف شود؟')) { await api('receipt_delete', { id: x.dataset.x }); load(); }
  });
  load();
}

// LetterForm (نامه): header (number goes up by itself, date, پیوست) + recipient, subject, greeting, body, closing, one of the two signers → Word in letter 99's layout
const SIGNERS = [['احمدرضا کاروان', 'karvan'], ['سرپرست کارگاه شمع سازی – عنایت اله محمودیان مهر', 'mahmoudian']];
async function letterForm(id, onDone) {
  const [f, all] = await Promise.all([api('letter_get', { id }), api('letter_list', {})]);
  const opts = k => [...new Set(all.map(r => r[k]).filter(Boolean))].map(v => `<option value="${esc(v)}">`).join('');
  const bg = $(`<div class="modal"><div class="dlg big"><div class="bar"><h3 class="grow">${id ? 'ویرایش نامه' : 'نامه جدید'}</h3>
    <button class="cancel">انصراف</button>${id ? `<button class="files">${icon('paperclip')} فایل‌ها و اسکن</button>` : ''}<button class="word">${icon('microsoft-word')} ذخیره و ورد (چاپ)</button><button class="primary ok">${icon('content-save')} ذخیره</button></div>
    <div class="exhead">
      <label>شماره <input name="number" value="${esc(fa(f.number ?? ''))}" size="5" title="خالی = شماره بعدی"></label>
      <label>تاریخ <input name="date" value="${esc(fa(f.date))}" data-date size="11"></label>
      <label>پیوست <select name="attachment">${select([['ندارد', ''], ['دارد', '1']])}</select></label>
      <label>امضا <select name="signer">${select(SIGNERS)}</select></label>
      <label class="wide">عنوان گیرنده <input name="recipient_title" value="${esc(f.recipient_title || '')}" list="lt-t"><datalist id="lt-t">${opts('recipient_title')}</datalist></label>
      <label class="wide">نام گیرنده <input name="recipient_name" value="${esc(f.recipient_name || '')}" list="lt-n"><datalist id="lt-n">${opts('recipient_name')}</datalist></label>
      <label class="wide">موضوع <input name="subject" value="${esc(f.subject || '')}"></label>
      <label>احوال‌پرسی <input name="greeting" value="${esc(f.greeting || '')}" list="lt-g"><datalist id="lt-g"><option value="باسلام و احترام :"><option value="باسلام:"></datalist></label>
      <label>پایان <input name="closing" value="${esc(f.closing || 'با سپاس')}" list="lt-c" size="10"><datalist id="lt-c"><option value="با سپاس"><option value="با احترام"></datalist></label>
      <label class="wide">متن نامه (هر خط = یک بند)<textarea name="body" rows="12" style="width:100%;font:inherit;line-height:1.9">${esc(f.body || '')}</textarea></label>
      <label class="wide">یادداشت (چاپ نمی‌شود) <input name="notes" value="${esc(f.notes || '')}"></label>
    </div></div></div>`);
  const box = bg.firstChild, head = n => box.querySelector(`[name="${n}"]`);
  head('attachment').value = f.attachment ? '1' : ''; head('signer').value = f.signer || 'karvan';
  const close = () => bg.remove();
  const save = async () => {
    const v = Object.fromEntries(['number', 'date', 'attachment', 'signer', 'recipient_title', 'recipient_name', 'subject', 'greeting', 'closing', 'body', 'notes']
      .map(n => [n, n === 'body' ? head(n).value : en(head(n).value).trim()]));
    v.number = en(v.number);
    const nid = await api('letter_save', { ...v, id });
    toast('ذخیره شد ✓'); onDone && onDone(); return nid;
  };
  box.querySelector('.cancel').onclick = close;
  box.querySelector('.ok').onclick = async () => { try { await save(); close(); } catch { } };
  box.querySelector('.word').onclick = async () => { try { const nid = await save(); close(); await api('letter_docx', { id: nid }); } catch { } };
  if (id) box.querySelector('.files').onclick = () => receiptsDialog('letter', id, `نامه ${fa(f.no || '')}`, onDone);
  bg.addEventListener('keydown', e => e.key === 'Escape' && close());
  document.body.append(bg);
  head(id ? 'subject' : 'recipient_title').focus();
}

// InbForm (ورود کالا به سایت): J1 number «PM/1405/n» (goes up by itself), J2 date, item rows; printed on form 20.xlsx, one A4
async function inbForm(id, onDone) {
  const f = await api('inb_get', { id });
  const items = f.items.map(i => ({ ...i }));
  const bg = $(`<div class="modal"><div class="dlg big"><div class="bar"><h3 class="grow">${id ? 'ویرایش' : 'فرم جدید'} ورود کالا به سایت</h3>
    <button class="cancel">انصراف</button><button class="xls">${icon('microsoft-excel')} ذخیره و اکسل (چاپ)</button><button class="primary ok">${icon('content-save')} ذخیره</button></div>
    <div class="exhead">
      <label>شماره <input name="number" value="${esc(fa(f.number ?? ''))}" size="5"></label>
      <label>کد فرم (J1) <input name="code" value="${esc(f.code || '')}" size="14" dir="ltr"></label>
      <label>تاریخ (J2) <input name="date" value="${esc(fa(f.date))}" data-date size="11"></label>
      <label class="wide">یادداشت (چاپ نمی‌شود) <input name="notes" value="${esc(f.notes || '')}"></label>
    </div></div></div>`);
  const box = bg.firstChild, head = n => box.querySelector(`[name="${n}"]`);
  // number typed → code follows (PM/<year of date>/nn)
  head('number').addEventListener('change', () => { const n = +en(head('number').value); if (n) head('code').value = `PM/${en(head('date').value).slice(0, 4)}/${String(n).padStart(2, '0')}`; });
  const cols = [{ key: 'description', title: 'شرح اقلام', edit: 1 }, { key: 'quantity', title: 'تعداد/مقدار', kind: 'num', edit: 1 }, { key: 'unit', title: 'واحد', edit: 1 },
    { key: 'registry', title: 'شماره اموال', edit: 1 }, { key: 'serial', title: 'شماره سریال', edit: 1 }, { key: 'notes', title: 'توضیحات', edit: 1 }];
  const tb = table(cols, { search: false, title: 'ورود کالا', empty: ['clipboard-text-off', 'ردیفی نیست', 'تا ۲۴ ردیف'],
    onEdit: async (r, k, v) => ({ [k]: v }),
    add: { fields: { description: { type: 'text' }, quantity: { type: 'num' }, unit: { type: 'text', keep: 1, list: () => ['تن', 'کیلوگرم', 'عدد', 'شاخه', 'دستگاه', 'متر', 'حلقه'] },
        registry: { type: 'text' }, serial: { type: 'text' }, notes: { type: 'text' } },
      save: async v => {
        if (!v.description) { toast('شرح کالا را بنویسید'); throw 0; }
        if (items.length >= 24) { toast('فرم ۲۴ ردیف دارد'); throw 0; }
        items.push({ ...v }); tb.set(items);
      } } });
  tb.set(items);
  box.append(tb);
  const close = () => bg.remove();
  const save = async () => {
    const pending = box.querySelector('tr.addrow [data-add="description"]');
    if (pending && pending.value.trim()) { toast('ردیف آخر را با Enter یا + ثبت کنید'); pending.focus(); throw 0; }
    const v = Object.fromEntries(['number', 'code', 'date', 'notes'].map(n => [n, en(head(n).value).trim()]));
    const nid = await api('inb_save', { ...v, id, items });
    toast('ذخیره شد ✓'); onDone && onDone(); return nid;
  };
  box.querySelector('.cancel').onclick = close;
  box.querySelector('.ok').onclick = async () => { try { await save(); close(); } catch { } };
  box.querySelector('.xls').onclick = async () => { try { const nid = await save(); close(); await api('inb_xlsx', { id: nid }); } catch { } };
  bg.addEventListener('keydown', e => e.key === 'Escape' && !e.target.closest('input.cell') && close());
  document.body.append(bg);
  (id ? box.querySelector('tr.addrow [data-add]') : head('date')).focus();
}

function tmList(pg, t, hand) {  // لیست بیمه (hand false: who was present) and پرداخت بیمه (hand: people typed or from Excel)
  const [y, m] = BOOT.todayJ.split('/').map(Number), py = m === 1 ? y - 1 : y, pm = m === 1 ? 12 : m - 1;
  const cons = BOOT.contractors || [];
  const bar = $(`<div class="bar">${hand ? `<span>نفر:</span><input id="tw" list="tw-list" size="28" placeholder="نام، کد ملی یا کد بیمه و Enter"><datalist id="tw-list"></datalist>`
    : `<span>پیمانکار:</span><select id="tc">${select(cons.map(c => [c.name, c.id]))}</select>`}
    <span>ماه:</span><input id="tm" size="8" value="${fa(`${py}/${String(pm).padStart(2, '0')}`)}"><span class="muted" id="ts"></span><span class="grow"></span></div>`);
  const save = $(`<button class="primary">${icon('shield-check')} ثبت در بیمه</button>`), xl = $(`<button>${icon('microsoft-excel')} از اکسل</button>`),
    rm = $(`<button class="danger">${icon('delete')} حذف ردیف</button>`);
  if (hand) bar.append(xl, rm); bar.append(save);
  let people = [], sel = null;  // hand: [{national_id, name}] typed or from Excel
  const tb = table([{ key: 'pick', title: 'بیمه شود', kind: 'tick', edit: 1 }, { key: 'name', title: 'نام و نام خانوادگی' }, { key: 'national_id', title: 'کد ملی', kind: 'nid' },
    { key: 'per', title: 'کد در بیمه', kind: 'nid' }, { key: 'job_name', title: 'شغل' }, { key: 'married', title: 'متأهل', kind: 'tick', edit: 1 },
    { key: 'present', title: 'روز حاضر', kind: 'num' }, { key: 'days', title: 'روز بیمه', kind: 'num', edit: 1, total: 1 },
    { key: 'tot', title: 'جمع دستمزد و مزایا', kind: 'money', total: 1 }, { key: 'bimk', title: 'سهم بیمه شده ۷٪', kind: 'money', total: 1 }],
    { title: hand ? 'پرداخت بیمه' : 'لیست بیمه', search: false, onPick: r => sel = r,
      empty: hand ? ['content-paste', 'لیست خالی است', 'یک ستون کد ملی یا کد بیمه را از اکسل کپی کنید و همین‌جا Ctrl+V بزنید'] : ['account-off', 'کسی در این ماه حاضر نبوده', 'پیمانکار یا ماه را عوض کنید'],
      onEdit: async (r, k, v) => calc({ ...r, [k]: k === 'days' ? Math.min(31, Math.max(0, +v || 0)) : !!v }) });
  const res = card(), c = card(); c.append(tb); pg.append(bar, res, c); res.style.display = 'none';
  const v = id => en(bar.querySelector(id).value), ts = bar.querySelector('#ts');
  let d = null;
  const calc = r => {  // same rule as TmCalc in ApiInsurance.cs: days × wage + days × مزایا (married / single), worker's share 7%
    const [w, a, b] = d.rates, tot = r.days * w + Math.floor((r.days * (r.married ? a : b) + 15) / 30);
    return { ...r, per: r.per_id ?? (r.known ? 'جدید' : 'ناشناس'), _color: r.per_id ? '' : r.known ? 'warn' : 'bad', tot: r.pick ? tot : null, bimk: r.pick ? Math.floor(tot * 7 / 100) : null };
  };
  async function load() {
    ts.textContent = 'در حال خواندن دیتابیس بیمه…';
    try { d = await api('tm_load', hand ? { month: v('#tm'), people } : { contractor_id: v('#tc'), month: v('#tm') }); } catch { ts.textContent = ''; return; }
    if (!live(t)) return;
    if (!d.available) {  // not in the usual place: let the user point at the .mdb (remembered on this PC)
      ts.innerHTML = `دیتابیس بیمه پیدا نشد <button class="pickdb">${icon('folder-open')} انتخاب فایل دیتابیس بیمه</button>`;
      ts.querySelector('.pickdb').onclick = async () => { if (await api('tm_pick_mdb', {})) load(); else toast('فایل دیتابیس بیمه انتخاب نشد'); };
      tb.set([]); return;
    }
    if (d.bad_per && d.bad_per.length) toast(fa(`این کدهای بیمه در بانک افراد بیمه نیستند: ${d.bad_per.join('، ')}`), 6000);
    ts.textContent = fa(d.month_id ? `شماره لیست در بیمه: ${d.month_id}` + (d.existing ? ` · ${d.existing} ردیف از قبل دارد` : ' · هنوز ردیفی ندارد') : 'این ماه در بیمه نیست: با ثبت ساخته می‌شود');
    tb.set(d.rows.map(calc));
  }
  save.onclick = async () => {  // every press ends in a message: done, an error, or why nothing was written
    if (!d || !d.available) return toast('دیتابیس بیمه پیدا نشد: «انتخاب فایل دیتابیس بیمه» را بزنید', 5000);
    const picked = tb.rows().filter(r => r.pick);
    if (picked.some(r => !r.known)) return toast('ردیف‌های قرمز نه در پرسنل هستند نه در بیمه: اول در پرسنل ثبتشان کنید یا حذفشان کنید');
    if (!picked.length) return toast('کسی تیک نخورده');
    const fresh = picked.filter(r => !r.per_id).length, noJob = picked.filter(r => !r.job_code).length;
    if (!await confirmBox(fa(`${picked.length} نفر در لیست بیمه ${v('#tm')} ثبت شود؟`) + (fresh ? fa(`\n${fresh} نفر جدید به بانک افراد بیمه اضافه می‌شود.`) : '')
      + (noJob ? fa(`\n${noJob} نفر کد شغل ندارد.`) : '') + (d.existing ? fa(`\n${d.existing} ردیف فعلی این ماه در بیمه پاک و دوباره نوشته می‌شود.`) : '')
      + '\n\nقبل از ثبت، برنامه بیمه را ببندید. از دیتابیس بیمه پشتیبان گرفته می‌شود.')) return;
    const label = save.innerHTML; save.disabled = true; save.textContent = 'در حال ثبت در بیمه…';
    // the step list the user watches (user 2026-12-18): the server says which step failed as "[step] message"
    const STEPS = [['check', 'بررسی لیست'], ['backup', 'پشتیبان از دیتابیس بیمه'], ['write', 'نوشتن در بیمه'], ['people', 'افراد جدید در بانک بیمه'],
      ['month', 'لیست ماه'], ['rows', 'ردیف‌های کارکرد'], ['totals', 'جمع‌های ماه'], ['verify', 'بازخوانی و کنترل']];
    const mark = (k, st, txt) => { const li = res.querySelector(`[data-k="${k}"]`); li.className = st; li.querySelector('i').textContent = { run: '…', ok: '✓', bad: '✗' }[st]; if (txt) li.querySelector('small').textContent = fa(txt); };
    res.style.display = '';
    res.innerHTML = `<h3>ثبت در بیمه</h3><ul class="tmsteps">${STEPS.map(([k, t]) => `<li data-k="${k}" class="run"><i>…</i> ${esc(t)} <small class="muted"></small></li>`).join('')}</ul><div class="tmres"></div>`;
    let x, err; try { x = await api('tm_write', { ...(hand ? {} : { contractor_id: v('#tc') }), month: v('#tm'), replace: !!d.existing, rows: picked.map(r => ({ national_id: r.national_id, days: r.days, married: !!r.married })), ...(hand ? { people } : {}) }); }
    catch (e) { err = String((e && e.message) || e); }
    finally { save.disabled = false; save.innerHTML = label; }
    const sleep = ms => new Promise(r => setTimeout(r, ms));
    if (!x) {
      const k = ((err || '').match(/\[(\w+)\] /) || [])[1] || 'check', at = STEPS.findIndex(s => s[0] === k);
      for (const [j, [sk]] of STEPS.entries()) if (j < at) { mark(sk, 'ok'); await sleep(150); }
      mark(k, 'bad', (err || 'جوابی نیامد').replace(/^خطا: /, '').replace(/\[\w+\] /, ''));
      STEPS.slice(at + 1).forEach(([sk]) => { const li = res.querySelector(`[data-k="${sk}"]`); li.className = 'skip'; li.querySelector('i').textContent = '○'; });
      if (k !== 'check' && k !== 'backup' && k !== 'verify') res.querySelector('.tmres').textContent = 'چیزی در بیمه نوشته نشد (همه با هم یا هیچ‌کدام).';
      return toast('ثبت در بیمه انجام نشد', 6000);
    }
    const got = Object.fromEntries(x.steps);
    for (const [k] of STEPS) { mark(k, 'ok', got[k] || ''); await sleep(250); }
    res.querySelector('.tmres').innerHTML = `<h3>${esc(fa(`ثبت شد ✓ · لیست ${x.month_id}${x.month_made ? ' (ماه تازه ساخته شد)' : ''}`))}</h3><div>${esc(fa(`${x.people} نفر · ${x.added} نفر جدید · ${x.days} روز`))}<br>
      ${['جمع دستمزد', num(x.wage), 'جمع مزایا', num(x.maz), 'جمع کل', num(x.total), 'سهم بیمه شده ۷٪', num(x.bimk), 'سهم کارفرما ۲۰٪', num(x.bimf), 'بیمه بیکاری ۳٪', num(x.bimb)]
        .reduce((s, e, i) => s + (i % 2 ? `<b>${e}</b> · ` : `${esc(e)}: `), '')}<br><span class="muted">پشتیبان: ${esc(x.backup)}</span></div>`;
    toast('در بیمه ثبت شد ✓'); load();
  };
  bar.addEventListener('change', e => e.target.matches('#tc,#tm') && load());
  if (hand) {
    const tw = bar.querySelector('#tw');
    api('employees', { active: 1 }).then(es => { bar.querySelector('#tw-list').innerHTML = es.map(r => `<option value="${esc(`${r.name} – ${r.national_id}`)}">`).join(''); });
    const key = x => x.per_id != null ? `p${x.per_id}` : x.national_id;
    const add = list => { const have = new Set(people.map(key)); list.forEach(x => have.has(key(x)) || (have.add(key(x)), people.push(x))); load(); };
    // 8-10 digits = کد ملی, up to 7 digits = کد بیمه (Per_ID); user 2026-12-17: paste either into an empty list
    const ids = text => (en(text).match(/\d+/g) || []).filter(n => n.length <= 10).map(n => n.length >= 8 ? { national_id: n.padStart(10, '0'), name: null } : { per_id: +n, name: null });
    document.addEventListener('paste', e => {  // a column copied from Excel, pasted anywhere on this page (not into another box)
      if (!live(t) || (e.target.matches('input,textarea,select') && e.target !== tw)) return;
      const got = ids(e.clipboardData.getData('text')); if (!got.length || (e.target === tw && got.length < 2)) return;
      e.preventDefault(); toast(fa(`${got.length} نفر اضافه شد`)); add(got);
    });
    tw.addEventListener('keydown', e => {
      if (e.key !== 'Enter') return;
      const got = ids(tw.value);
      if (!got.length) return toast('کد ملی پیدا نشد: از فهرست انتخاب کنید یا کد ملی را بنویسید');
      if (got.length === 1) got[0].name = tw.value.split('–')[0].trim() || null;
      add(got); tw.value = '';
    });
    xl.onclick = async () => { const r = await api('tm_xlsx', {}); if (r) { toast(fa(`${r.length} نفر از اکسل`)); add(r); } };
    rm.onclick = () => { if (!sel) return toast('یک ردیف را انتخاب کنید'); people = people.filter(x => x.per_id != null ? x.per_id !== sel.per_id : x.national_id !== sel.national_id); sel = null; load(); };
  }
  load();
}

// لیست هفتگی: the company's weekly sheet (two header rows: محل تولد and شهر محل تحصیل span three columns each), landscape
function weeklyHtml(d) {
  const B = 'border:1px solid #555;padding:2px 3px;text-align:center;vertical-align:middle', H = B + ';background:#D9E1F2;font-weight:bold';
  const cols = d.cols, top = [];
  cols.forEach((c, i) => { if (!c.group) top.push(`<th rowspan="2" style="${H}">${esc(c.title)}</th>`); else if (!i || cols[i - 1].group !== c.group) top.push(`<th colspan="${cols.filter(x => x.group === c.group).length}" style="${H}">${esc(c.group)}</th>`); });
  return `<div class="pg" dir="rtl" style="font-family:Vazirmatn;font-size:7.5pt;color:#000">
    <div style="display:flex;justify-content:space-between;align-items:baseline;margin-bottom:6px"><b style="font-size:13pt">${esc(d.title)}</b><span>تاریخ: ${fa(d.date)}</span></div>
    <table style="border-collapse:collapse;width:100%"><tr>${top.join('')}</tr><tr>${cols.filter(c => c.group).map(c => `<th style="${H}">${esc(c.title)}</th>`).join('')}</tr>
    ${d.rows.map(r => `<tr>${cols.map(c => `<td style="${B}">${esc(fa(r[c.key] ?? ''))}</td>`).join('')}</tr>`).join('')}</table></div>`;
}

const PAGES = {
  dashboard: {
    title: 'داشبورد', sub: 'نمای کلی تولید و نیروی انسانی؛ همه اعداد از دیتابیس محاسبه می‌شوند',
    build(pg, t) {
      const QUICK = [['گزارش روزانه', 'clipboard-edit', 'production'], ['حضور و غیاب', 'calendar-check', 'attendance'], ['مساعده', 'cash-fast', 'advances'],
        ['هزینه و درآمد', 'scale-balance', 'finance'], ['ورود از اکسل', 'database-import', 'importer'], ['پشتیبان‌گیری', 'backup-restore', 'backup']];
      const hero = $(`<div class="card hero"><div class="grow"><h3>${esc(fa(BOOT.today))}</h3><span class="muted facts"></span></div></div>`);
      // shortcuts: the user's own list (localStorage 'quick', page ids), else QUICK; «ویرایش میانبرها» ticks pages on or off
      const navIcon = Object.fromEntries(NAV.filter(n => typeof n !== 'string').map(n => [n[1], n[0]]));
      const quickName = Object.fromEntries(QUICK.map(([txt, , id]) => [id, txt]));
      const qbox = $(`<div class="quick"></div>`); hero.append(qbox);
      const drawQuick = () => {
        let ids; try { ids = JSON.parse(localStorage.getItem('quick')); } catch { }
        if (!Array.isArray(ids)) ids = QUICK.map(q => q[2]);
        qbox.innerHTML = '';
        ids.filter(id => PAGES[id] && finShown(id)).forEach((id, i) => { const b = $(`<button class="${i ? '' : 'primary'}">${icon(navIcon[id] || 'file-document-outline')} ${esc(quickName[id] || PAGES[id].title)}</button>`); b.onclick = () => go(id); qbox.append(b); });
        const ed = $(`<button class="ghost" title="افزودن یا حذف میانبر">${icon('pencil')} ویرایش میانبرها</button>`);
        ed.onclick = () => dialog('میانبرهای داشبورد', NAV.filter(n => typeof n !== 'string' && n[1] !== 'dashboard' && finShown(n[1])).map(n => ({ key: n[1], type: 'check', text: PAGES[n[1]].title, value: ids.includes(n[1]) })),
          v => { localStorage.setItem('quick', JSON.stringify([...ids.filter(id => v[id]), ...Object.keys(v).filter(id => v[id] && !ids.includes(id))])); drawQuick(); },
          { note: 'تیک بزنید کدام صفحه‌ها بالای داشبورد دکمه داشته باشند', wide: true });
        qbox.append(ed);
      };
      drawQuick();
      const bar = $(`<div class="bar"><span>بازه:</span><select>${select([['از ابتدای سال', 'year'], ['این ماه', 'month'], ['ماه قبل', 'last_month'], ['امروز', 'today'], ['همه زمان‌ها', 'all']])}</select>
        <span class="muted rng"></span><span class="grow"></span><button>${icon('refresh')} بروزرسانی</button></div>`);
      const K = [['شمع بتن‌ریزی‌شده', 'عدد – در بازه'], ['متراژ بتن‌ریزی', 'متر طول شمع – در بازه'], ['سبد بافته‌شده', 'عدد – در بازه (جدا از شمع)'], ['پرسنل فعال', 'کل – امروز'],
        ['پارت ۱', 'شمع بتن‌ریزی – در بازه'], ['پارت ۲', 'شمع بتن‌ریزی – در بازه'], ['نفر-روز حضور', 'از حضور و غیاب – در بازه'], ['نفر-روز پیمانکاران', 'از گزارش روزانه – در بازه']].map(([a, b]) => stat(a, b));
      const ks = $(`<div class="stats four"></div>`); ks.append(...K);
      const chart = card('بتن‌ریزی ماهانه به تفکیک پارت و طول'), pie = card('نیروی فعال به تفکیک پیمانکار');
      const trend = card('روند حضور – ۳۰ روز آخر بازه'), top = card('پرکارترین‌های تولید پرسنل (روز کار)'), piles = card('شمع و سبد – از ابتدا تا آخرین روز ثبت‌شده');
      const row = (a, b, fa_, fb) => { const r = $(`<div class="split"></div>`); a.style.flex = fa_; b.style.flex = fb; r.append(a, b); return r; };
      const side = $(`<div class="col" style="gap:12px"></div>`); side.append(pie);
      const scroll = $(`<div class="col scrollpage"></div>`);
      const money = card('هزینه و درآمد – ۶ ماه اخیر'), meals = card('آمار روزانه غذا – در بازه');
      scroll.append(hero, bar, ks, meals, row(chart, side, 3, 2), money, row(trend, top, 3, 2), piles);
      pg.append(scroll);
      const sel = bar.querySelector('select');
      const body = (c, html) => { c.querySelectorAll('.body').forEach(x => x.remove()); c.append($(`<div class="body">${html}</div>`)); };
      const cardVals = d => { const P = d.pours, sum = o => Object.values(o).reduce((s, v) => s + (+v || 0), 0);
        const part = p => Object.entries(P).filter(([c]) => c.startsWith(p)).reduce((s, [, q]) => s + q, 0);
        return [sum(P), Object.entries(P).reduce((s, [c, q]) => s + q * (c.endsWith('_15') ? 15 : 12), 0), sum(d.baskets), d.active_employees,
          part('pour_p1'), part('pour_p2'), d.present_person_days, sum(d.headcount_days)]; };
      // under every card: the same number for yesterday only (پرسنل فعال: who was present yesterday)
      const yday = (k, v, label) => { let e = k.querySelector('.yd'); if (!e) k.append(e = $(`<em class="yd"></em>`)); e.textContent = 'دیروز: ' + num(v) + (label || ''); };
      const mil = v => v ? num(Math.round(v / 1e6)) : fa(0);  // money bars are labelled in million rials
      const load = async () => {
        const [d, y, all] = await Promise.all([api('dashboard', { preset: sel.value }), api('dashboard', { preset: 'yesterday' }), api('dashboard', { preset: 'all' })]);
        if (!live(t)) return;
        const yv = cardVals(y); yv[3] = y.present_person_days; K.forEach((k, i) => yday(k, yv[i], i === 3 ? ' نفر حاضر' : ''));
        bar.querySelector('.rng').textContent = fa(d.range);
        const P = d.pours, B = d.baskets, sum = o => Object.values(o).reduce((s, v) => s + (+v || 0), 0), total = sum(P);
        hero.querySelector('.facts').textContent = fa(`${d.active_employees} پرسنل فعال  ·  امروز ${d.today_present} نفر حاضر  ·  `) + num(total) + ' شمع بتن‌ریزی‌شده در بازه';
        const vals = [total, Object.entries(P).reduce((s, [c, q]) => s + q * (c.endsWith('_15') ? 15 : 12), 0), sum(B), d.active_employees,
          Object.entries(P).filter(([c]) => c.startsWith('pour_p1')).reduce((s, [, q]) => s + q, 0), Object.entries(P).filter(([c]) => c.startsWith('pour_p2')).reduce((s, [, q]) => s + q, 0),
          d.present_person_days, sum(d.headcount_days)];
        K.forEach((k, i) => k.set(vals[i]));
        // stacked monthly bars
        const months = d.monthly_pours, max = Math.max(1, ...months.map(([, , m]) => sum(m)));
        body(chart, months.length ? `<div class="bars">${months.map(([y, m, v]) => `<div class="bcol" title="${esc(fa(`${MONTHS[m - 1]} ${y}: ${sum(v)}`))}"><b class="v">${num(sum(v))}</b><div class="stack" style="height:${sum(v) / max * 88}%">${Object.keys(POUR_LABELS).map((c, i) => v[c] ? `<i style="flex:${v[c]};background:${CHART[i]}" title="${esc(POUR_LABELS[c] + ': ' + fa(v[c]))}">${v[c] / max > .07 ? num(v[c]) : ''}</i>` : '').join('')}</div><small>${esc(MONTHS[m - 1])} ${fa(y % 100)}</small></div>`).join('')}</div>
          <div class="legend">${Object.values(POUR_LABELS).map((l, i) => `<span><i style="background:${CHART[i]}"></i>${esc(l)}</span>`).join('')}</div>` : `<div class="empty">${icon('table-off')}<b>در این بازه بتن‌ریزی ثبت نشده</b></div>`);
        const M = d.money, mm = M.months, last = mm[mm.length - 1], mmax = Math.max(1, ...mm.map(x => Math.max(x[2], x[3])));
        body(money, `<div class="bars">${mm.map(([y, m, e, i]) => `<div class="bcol" title="${esc(fa(`${MONTHS[m - 1]} ${y}`) + ' · هزینه ' + num(e) + ' · درآمد ' + num(i))}"><div class="pair">${[[e, 0], [i, 1]].map(([v, c]) => `<div class="pb"><b class="v">${mil(v)}</b><div class="stack" style="height:${v / mmax * 88}%;background:${CHART[c]}"></div></div>`).join('')}</div><small>${esc(MONTHS[m - 1])} ${fa(y % 100)}</small></div>`).join('')}</div>
          <div class="legend"><span><i style="background:${CHART[0]}"></i>هزینه</span><span><i style="background:${CHART[1]}"></i>درآمد</span><span class="muted">اعداد: میلیون ریال</span></div>`);
        const wf = Object.entries(d.workforce), wmax = Math.max(1, ...wf.map(([, n]) => n));
        body(pie, wf.map(([n, v], i) => `<div class="hbar"><span>${esc(n)}</span><b>${fa(v)}</b><div><i style="width:${v / wmax * 100}%;background:${CHART[i % CHART.length]}"></i></div></div>`).join('') || '<span class="muted">—</span>');
        const pts = d.present_per_day, pmax = Math.max(5, ...pts.map(p => p[1])) * 1.15;  // one bar per day: head count on top, day of month below
        body(trend, pts.length ? `<div class="muted" style="font-size:12px">${esc(fa(`${pts[0][0]}  ←  ${pts[pts.length - 1][0]}   ·   بیشترین: ${Math.max(...pts.map(p => p[1]))} نفر`))}</div>
          <div class="bars days">${pts.map(([dt, n]) => `<div class="bcol" title="${esc(fa(`${dt}: ${n} نفر`))}"><b class="v">${fa(n)}</b><div class="stack" style="height:${n / pmax * 100}%;background:var(--accent)"></div><small>${fa(String(dt).slice(-2))}</small></div>`).join('')}</div>` : '');
        const tmax = Math.max(1, ...d.top_piecework.map(r => r.n));
        body(top, d.top_piecework.map(r => `<div class="hbar"><span>${esc(r.name)} <small class="muted">${esc(r.job || '')}</small></span><b>${fa(r.n)} روز</b><div><i style="width:${r.n / tmax * 100}%"></i></div></div>`).join('') || '<span class="muted">در این بازه تولید پرسنل ثبت نشده</span>');
        body(meals, d.meals.length ? `<div style="max-height:320px;overflow:auto"><table class="ptab"><thead><tr><th>تاریخ</th><th class="c">تعداد حضور</th><th class="c">تعداد ناهار</th></tr></thead>
          <tbody>${d.meals.map(r => `<tr><td>${esc(fa(r.date))}</td><td class="c">${num(r.present)}</td><td class="c">${num(r.lunch)}</td></tr>`).join('')}</tbody>
          <tfoot><tr><td><b>جمع</b></td>${['present', 'lunch'].map(k => `<td class="c"><b>${num(d.meals.reduce((s, r) => s + r[k], 0))}</b></td>`).join('')}</tr></tfoot></table></div>` : '<span class="muted">در این بازه حضور و غیابی ثبت نشده</span>');
        const L = Object.entries(POUR_LABELS);
        // all-time piles and baskets per part and length (not the chosen range), up to the last daily report
        const AP = all.pours, AB = all.baskets, len = k => k.endsWith('_15') ? 15 : 12;
        const prow = L.map(([k, l]) => { const p = AP[k] || 0, b = AB[k.replace('pour', 'basket')] || 0; return [l, b, p, b - p, p * len(k), b * len(k)]; });
        const ptot = [1, 2, 3, 4, 5].map(i => prow.reduce((s, r) => s + r[i], 0));
        const cellN = v => `<td class="c">${num(v)}</td>`;
        body(piles, `<div class="muted" style="font-size:12px">آخرین گزارش روزانه: ${esc(fa(all.last_day || '—'))} · سبد آماده = سبد بافته‌شده − شمع بتن‌ریزی‌شده (سبدی که هنوز بتن‌ریزی نشده)</div>
          <table class="ptab"><thead><tr><th>پارت و طول</th><th class="c">سبد بافته‌شده (خوشرو)</th><th class="c">شمع بتن‌ریزی‌شده (دورقی)</th><th class="c">سبد آماده</th><th class="c">متراژ شمع (متر)</th><th class="c">متراژ سبد (متر)</th></tr></thead>
          <tbody>${prow.map(([l, ...v]) => `<tr><td>${esc(l)}</td>${v.map(cellN).join('')}</tr>`).join('')}</tbody>
          <tfoot><tr><td><b>جمع</b></td>${ptot.map(v => `<td class="c"><b>${num(v)}</b></td>`).join('')}</tr></tfoot></table>`);
      };
      sel.onchange = load; bar.querySelector('button').onclick = load; load();
    } },
  checks: {
    title: 'بررسی داده‌ها', sub: 'کل اطلاعات بررسی می‌شود: هر جدول و هر تاریخ، ارتباط‌های شکسته و سلامت فایل؛ ستون توضیح می‌گوید مشکل کجاست · نفر تکراری را می‌شود ادغام کرد',
    build(pg, t) {
      const k = { bad: stat('مهم', 'مورد'), warn: stat('هشدار', 'مورد'), info: stat('اطلاع', 'مورد') };
      const ks = $(`<div class="stats"></div>`); ks.append(...Object.values(k));
      const bar = $(`<div class="bar"><span class="muted grow">برای «نفر تکراری»: ردیف را انتخاب کنید و «ادغام» بزنید. کد ملی اول نگه داشته می‌شود (کد معتبر)، سوابق دومی به آن منتقل و دومی غیرفعال می‌شود؛ چیزی حذف نمی‌شود و قبلش پشتیبان گرفته می‌شود.</span></div>`);
      const again = $(`<button>${icon('refresh')} بررسی دوباره</button>`), merge = $(`<button class="primary">${icon('account-multiple-check')} ادغام</button>`);
      bar.append(again, merge);
      const tb = table([{ key: 'sev_t', title: 'اهمیت' }, { key: 'kind', title: 'نوع' }, { key: 'name', title: 'نام / بخش' }, { key: 'national_id', title: 'کد ملی', kind: 'nid' },
        { key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'detail', title: 'توضیح' }], { title: 'بررسی داده‌ها', empty: ['check-decagram', 'مشکلی پیدا نشد', 'داده‌ها مرتب‌اند ✓'] });
      const c = card(); c.append(tb); pg.append(ks, bar, c);
      const load = async () => {
        const rows = await api('checks');
        if (!live(t)) return;
        tb.set(rows.map(r => ({ ...r, sev_t: SEV[r.sev], _color: r.sev !== 'info' ? r.sev : null })));
        for (const s in k) k[s].set(rows.filter(r => r.sev === s).length);
      };
      again.onclick = load;
      merge.onclick = async () => {
        const r = tb.current();
        if (!r || r.kind !== 'نفر تکراری') return toast('یک ردیف «نفر تکراری» را انتخاب کنید');
        const nids = r.national_id.split(' / ');
        if (!await confirmBox(fa(`«${r.name}» با کد ملی ${nids[0]} نگه داشته شود و ${nids.slice(1).join(' و ')} در آن ادغام شود؟\n\nقبل از ادغام پشتیبان گرفته می‌شود.`))) return;
        const moved = await api('merge', { ids: r.ids });
        load(); toast(`ادغام شد ✓  ${fa(moved)} سابقه منتقل شد`);
      };
      load();
    } },
  backup: {
    title: 'پشتیبان‌گیری و انتقال', sub: 'کار روی یک کامپیوتر ← فایل انتقال ← بازیابی روی کامپیوتر دیگر (و برعکس)',
    build(pg, t) {
      const a = card('۱. گرفتن فایل انتقال'), b = card('۲. بازیابی از فایل انتقال'), c = card('وضعیت این کامپیوتر');
      a.append($(`<span class="muted">کل اطلاعات (یک فایل ‎.pcbackup‎، همه ماه‌ها) را روی فلش یا هر پوشه‌ای ذخیره کنید و روی کامپیوتر دیگر بازیابی کنید.</span>`));
      b.append($(`<span class="muted">فایل بررسی می‌شود؛ اگر اطلاعات این کامپیوتر جدیدتر باشد هشدار می‌گیرید. قبل از بازیابی همیشه یک نسخه ایمنی از اطلاعات فعلی گرفته می‌شود.</span>`));
      const make = $(`<button class="primary">${icon('content-save')} ذخیره فایل انتقال…</button>`), rest = $(`<button class="danger">${icon('backup-restore')} بازیابی از فایل…</button>`);
      const state = $(`<div class="muted" style="line-height:1.9"></div>`), folder = $(`<button>${icon('folder-open')} باز کردن پوشه پشتیبان‌ها</button>`);
      a.append(make); b.append(rest); c.append(state, folder);
      const row = $(`<div class="three" style="grid-template-columns:1fr 1fr 1fr;flex:none"></div>`); row.append(a, b, c);
      const tb = table([{ key: 'name', title: 'فایل' }, { key: 'at', title: 'زمان', kind: 'datetime' }, { key: 'kind', title: 'نوع' }, { key: 'size', title: 'حجم (KB)', kind: 'num' }],
        { title: 'فهرست پشتیبان‌ها', empty: ['history', 'هنوز پشتیبانی نیست', ''] });
      const rb = $(`<button>${icon('backup-restore')} بازیابی همین</button>`); tb.querySelector('.bar').append(rb);
      const list = card('پشتیبان‌های موجود در پوشه برنامه'); list.append(tb);
      const mc = card('۳. ورود فقط یک ماه از فایل انتقال');
      mc.append($(`<span class="muted">همه اطلاعات یک ماه (حضور، کارکرد، کنترات، مساعده، حقوق، هزینه، نامه‌ها و…) از فایل انتقال کامپیوتر دیگر جای همان ماه این کامپیوتر می‌نشیند؛ بقیه ماه‌ها دست نمی‌خورند. پرسنل جدید خودکار اضافه می‌شوند.</span>`));
      const mb = $(`<div class="bar"><span>ماه:</span><input id="mm" size="8" placeholder="۱۴۰۵/۰۹"><button>${icon('calendar-month')} انتخاب فایل و ورود…</button></div>`);
      mc.append(mb);
      pg.append(row, mc, list);
      mb.querySelector('button').onclick = async () => {
        const month = en(mb.querySelector('#mm').value.trim());
        if (!/^\d{4}\/\d{1,2}$/.test(month)) return toast('ماه را مثل ۱۴۰۵/۰۹ بنویسید');
        const i = await api('month_import', { month });
        if (!i || !await confirmBox(fa(i.text))) return;
        toast('در حال ورود…', 60000);
        const r = await api('month_import', { month, path: i.path, go: true });
        toast(`ورود انجام شد ✓  ${fa(r.rows)} ردیف` + (r.skipped ? `، ${fa(r.skipped)} ردیف تکراری وارد نشد` : ''), 6000); load();
      };
      const load = async () => {
        const d = await api('backups');
        if (!live(t)) return;
        state.innerHTML = `کامپیوتر: <b>${esc(d.computer)}</b><br>دیتابیس: ${esc(d.db)}<br>آخرین تغییر اطلاعات: <b>${esc(fa(d.last))}</b>`;
        tb.set(d.rows);
      };
      const restore = async path => {
        const i = await api('backup_info', { path });
        if (!i || !await confirmBox(fa(i.text))) return;
        toast('در حال بازیابی…', 60000);
        const safety = await api('backup_restore', { path: i.path });
        toast(`بازیابی انجام شد ✓  نسخه ایمنی اطلاعات قبلی: ${safety}`, 6000);
        BOOT = await api('boot'); load();
      };
      make.onclick = async () => { const n = await api('backup_make'); if (n) { load(); toast(`فایل انتقال ذخیره شد ✓  ${n}`, 4000); } };
      rest.onclick = () => restore(null);
      rb.onclick = () => tb.current() ? restore(tb.current().path) : toast('یک پشتیبان را انتخاب کنید');
      folder.onclick = () => api('open_folder', { which: 'backups' });
      load();
    } },
  cleanup: {
    title: 'حذف اطلاعات یک بازه', sub: 'بازه را بدهید، تیک بزنید چه چیزهایی کامل پاک شود، بعد دوباره وارد کنید',
    build(pg, t) {
      const bar = $(`<div class="bar"><span>از:</span><input id="cf" size="11" data-date placeholder="۱۴۰۵/۰۸/۰۱"><span>تا:</span><input id="ct" size="11" data-date placeholder="۱۴۰۵/۰۹/۳۰">
        <button class="show">${icon('magnify')} نمایش</button><span class="grow"></span></div>`);
      const c = card('چه چیزهایی پاک شود؟'), box = $(`<div style="line-height:2.2"></div>`);
      const all = $(`<button>همه را تیک بزن</button>`), go = $(`<button class="danger">${icon('delete')} حذف موارد تیک‌خورده</button>`);
      const bb = $(`<div class="bar"></div>`); bb.append(all, go);
      c.append($(`<span class="muted">فقط اطلاعات داخل همین بازه حذف می‌شود. پرسنل، پیمانکاران و قیمت‌ها دست نمی‌خورند. قبل از حذف پشتیبان گرفته می‌شود (در «پشتیبان‌گیری» قابل بازیابی است).</span>`), box, bb);
      pg.append(bar, c);
      const range = () => ({ from: bar.querySelector('#cf').value, to: bar.querySelector('#ct').value });
      const load = async () => {
        const rows = await api('period_delete', range());
        if (!live(t) || !rows) return;
        box.innerHTML = rows.map(r => `<label style="display:block"><input type="checkbox" value="${esc(r.key)}" ${r.count ? '' : 'disabled'}> ${esc(r.title)} — <b>${fa(r.count)}</b> ردیف</label>`).join('');
      };
      bar.querySelector('.show').onclick = load;
      all.onclick = () => box.querySelectorAll('input:not(:disabled)').forEach(x => x.checked = true);
      go.onclick = async () => {
        const picked = [...box.querySelectorAll('input:checked')];
        if (!picked.length) return toast('اول «نمایش» بزنید و چیزی را تیک بزنید');
        const r = range(), names = picked.map(x => x.parentNode.textContent.trim()).join('\n');
        if (!await confirmBox(fa(`از ${r.from} تا ${r.to} این‌ها کامل پاک شود؟

${names}

قبلش پشتیبان گرفته می‌شود.`))) return;
        toast('در حال حذف…', 60000);
        const n = await api('period_delete', { ...r, go: true, keys: picked.map(x => x.value) });
        toast(`حذف شد ✓  ${fa(n)} ردیف`, 5000); load();
      };
    } },
  workplace: {
    title: 'اطلاعات کارگاه', sub: 'نام، شرکت، نشانی، سرپرست و تلفن این کارگاه، و قرارداد کارگاه (PDF قابل جستجو)',
    async build(pg, t) {
      const rows = await api('workplace');
      if (!live(t)) return;
      const c = card('مشخصات کارگاه');
      rows.forEach(r => c.append($(`<label class="row">${esc(r.label)} <input name="${esc(r.key)}" value="${esc(r.value)}" style="width:360px"></label>`)));
      const save = $(`<button class="primary">${icon('content-save')} ذخیره</button>`), bb = $(`<div class="bar"></div>`);
      bb.append(save); c.append(bb);
      pg.append(tabs([['مشخصات کارگاه', c], ['قرارداد کارگاه', contractsTab()]]));
      save.onclick = async () => {
        await api('workplace_save', Object.fromEntries([...c.querySelectorAll('input')].map(i => [i.name, i.value])));
        toast('اطلاعات کارگاه ذخیره شد ✓');
      };
    } },
  settings: {
    title: 'درباره', sub: 'نسخه برنامه، محل اطلاعات، همگام‌سازی و به‌روزرسانی',
    async build(pg, t) {
      const d = await api('settings');
      if (!live(t)) return;
      const a = card('محل اطلاعات (قابل حمل)');
      a.append($(`<div class="muted" style="line-height:1.9;user-select:text">فایل دیتابیس: ${esc(d.db)}<br>پوشه پشتیبان‌ها: ${esc(d.backups)}<br>پوشه گزارش خطا: ${esc(d.logs)}<br>پوشه خروجی اکسل: ${esc(d.exports)}<br><br>پوشه برنامه فقط PileCompile.exe و pile-compile.db دارد؛ برای انتقال همین دو فایل را کپی کنید.</div>`));
      const fb = $(`<div class="bar"></div>`);
      [['پوشه برنامه', 'folder-open', 'app'], ['گزارش خطاها', 'text-box-search', 'logs'], ['خروجی‌ها', 'microsoft-excel', 'exports']].forEach(([x, ic, w]) => { const b = $(`<button>${icon(ic)} ${x}</button>`); b.onclick = () => api('open_folder', { which: w }); fb.append(b); });
      a.append(fb);
      const b = card('به‌روزرسانی از گیت‌هاب');
      b.append($(`<label class="row">مخزن (Releases) <input name="repo" dir="ltr" placeholder="owner/repo  مثلاً  ali/pile-compile" value="${esc(d.repo)}" style="width:280px"></label>`),
        $(`<span class="muted">هنگام باز شدن برنامه، آخرین Release این مخزن بررسی می‌شود؛ اگر نسخه جدیدتر باشد، دانلود و جایگزین می‌شود. اطلاعات (pile-compile.db) دست نمی‌خورد و قبلش پشتیبان گرفته می‌شود.</span>`));
      const save = $(`<button class="primary">${icon('content-save')} ذخیره</button>`), chk = $(`<button>${icon('update')} بررسی الان</button>`);
      const hb = $(`<div class="bar"></div>`); hb.append(save, chk); b.append(hb);
      const sy = card('همگام‌سازی بین رایانه‌ها (از طریق GitHub)');
      const syBody = $(`<div></div>`); sy.append(syBody);
      const drawSync = st => {
        if (st.configured) {
          syBody.innerHTML = `<div class="muted" style="line-height:1.9">مخزن: <b dir="ltr">${esc(st.repo)}</b> · این رایانه: شماره ${fa(st.pc)} (${esc(st.machine)})<br>
            تغییرات ارسال‌نشده: ${fa(st.pending)} · آخرین همگام‌سازی موفق: ${esc(fa(st.last_ok || '—'))}${st.running ? ' · در حال همگام‌سازی…' : ''}
            ${st.error ? `<br><span style="color:var(--bad,#C2413A)">${esc(st.error)}</span>` : ''}<br>هر دقیقه خودکار انجام می‌شود؛ هر تغییر در یک رایانه چند دقیقه بعد در بقیه دیده می‌شود.</div>`;
          const now = $(`<button class="primary">${icon('sync')} همگام‌سازی الان</button>`), off = $(`<button class="danger">قطع همگام‌سازی این رایانه</button>`);
          const bb = $(`<div class="bar"></div>`); bb.append(now, off); syBody.append(bb);
          now.onclick = async () => { drawSync(await api('sync_now')); setTimeout(async () => drawSync(await api('sync_status')), 4000); };
          off.onclick = async () => { if (await confirmBox('همگام‌سازی این رایانه قطع شود؟ اطلاعات این رایانه دست نمی‌خورد.')) drawSync(await api('sync_off')); };
          return;
        }
        syBody.innerHTML = `<label class="row">مخزن خصوصی <input name="srepo" dir="ltr" placeholder="owner/pile-compile-data" style="width:280px"></label>
          <label class="row">توکن GitHub <input name="stok" dir="ltr" type="password" placeholder="github_pat_…" style="width:280px"></label>
          <span class="muted" style="line-height:1.9">همه رایانه‌ها یک مخزن <b>خصوصی</b> مشترک و یک توکن (Fine-grained، دسترسی Contents: Read and write روی همان مخزن) می‌خواهند.
          روی رایانه‌ای که اطلاعات اصلی را دارد «شروع با اطلاعات این رایانه» و روی بقیه «اتصال و دریافت اطلاعات» را بزنید
          (اطلاعات فعلی آن رایانه‌ها قبلش پشتیبان گرفته و با اطلاعات مشترک جایگزین می‌شود). توکن فقط روی همین رایانه و رمزشده نگه داشته می‌شود.</span>`;
        const mk = $(`<button class="primary">${icon('github')} شروع با اطلاعات این رایانه</button>`), jn = $(`<button>${icon('download')} اتصال و دریافت اطلاعات</button>`);
        const bb = $(`<div class="bar"></div>`); bb.append(mk, jn); syBody.append(bb);
        const go2 = async mode => {
          const repo = syBody.querySelector('[name=srepo]').value, token = syBody.querySelector('[name=stok]').value;
          if (mode === 'join' && !await confirmBox('اطلاعات این رایانه (بعد از پشتیبان‌گیری) با اطلاعات مشترک جایگزین شود؟')) return;
          toast('در حال اتصال به GitHub…', 20000);
          try { drawSync(await api('sync_setup', { repo, token, mode })); toast(mode === 'join' ? 'اطلاعات مشترک دریافت شد ✓' : 'همگام‌سازی شروع شد ✓'); } catch { }
        };
        mk.onclick = () => go2('create'); jn.onclick = () => go2('join');
      };
      drawSync(await api('sync_status'));
      const wrap = $(`<div class="col scrollpage"></div>`); wrap.append(a, sy, b, $(`<span class="muted">${esc(fa(`PILE COMPILE نسخه ${d.version}  ·  تک‌کاربره، آفلاین`))}</span>`)); pg.append(wrap);
      save.onclick = async () => { await api('settings_save', { repo: b.querySelector('input').value }); toast('ذخیره شد ✓'); };
      chk.onclick = () => manualUpdate();
    } },
  search: {
    title: 'جستجوی نفر', sub: 'نام یا کد ملی و بازه تاریخ را بدهید: همه کارهای آن نفر روز به روز',
    async build(pg, t) {
      const people = await api('employees', {});
      if (!live(t)) return;
      const label = p => `${p.name} – ${p.national_id}`;
      const m1 = fa(BOOT.todayJ.replace(/\d+$/, '01'));
      const bar = $(`<div class="bar"><span>نام:</span><input id="who" list="who-list" size="34" placeholder="نام یا کد ملی را بنویسید…"><datalist id="who-list">${people.map(p => `<option value="${esc(label(p))}">`).join('')}</datalist>
        <span>از:</span><input id="from" size="11" value="${m1}" data-date><span>تا:</span><input id="to" size="11" value="${fa(BOOT.todayJ)}" data-date>
        <button class="primary go">${icon('account-search')} نمایش</button><span class="grow"></span></div>`);
      const head = $(`<div class="muted" style="padding:0 4px 8px"></div>`);
      const k = { present: stat('حاضر', 'روز'), absent: stat('غایب', 'روز'), entries: stat('ثبت تولید', 'ردیف') };
      const ks = $(`<div class="stats"></div>`); ks.append(...Object.values(k));
      const daysTb = table([{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'status', title: 'حضور' }, { key: 'jobs', title: 'کارهای انجام‌شده (تعداد)' },
        { key: 'job_count', title: 'تعداد کار', kind: 'num', total: 1 }, { key: 'notes', title: 'توضیحات' }], { title: 'کارهای روزانه', empty: ['account-search', 'نفری انتخاب نشده یا در این بازه سابقه‌ای نیست', ''] });
      const sumTb = table([{ key: 'group', title: 'گروه' }, { key: 'item', title: 'کار' }, { key: 'unit', title: 'واحد' },
        { key: 'quantity', title: 'جمع تعداد', kind: 'num', total: 1 }, { key: 'days', title: 'تعداد روز', kind: 'num', total: 1 }], { title: 'جمع کارها', empty: ['hammer-wrench', 'تولیدی ثبت نشده', ''] });
      const tabsEl = tabs([['روز به روز', daysTb], ['جمع هر کار', sumTb]]);
      const c = card(); c.append(head, tabsEl); pg.append(bar, ks, c);
      const who = bar.querySelector('#who'), from = bar.querySelector('#from'), to = bar.querySelector('#to');
      const find = () => {  // exact pick from the list, else the only person whose name or national ID contains the text
        const q = en(who.value).trim().replace(/ي/g, 'ی').replace(/ك/g, 'ک');
        if (!q) return null;
        const exact = people.find(p => label(p) === who.value);
        if (exact) return exact;
        const hits = people.filter(p => p.name.replace(/ي/g, 'ی').replace(/ك/g, 'ک').includes(q) || String(p.national_id).includes(q));
        return hits.length === 1 ? hits[0] : hits.length ? hits : null;
      };
      const show = async () => {
        const p = find();
        if (!p) return toast('نفری با این نام پیدا نشد');
        if (Array.isArray(p)) return toast(`${fa(p.length)} نفر پیدا شد؛ از فهرست یکی را انتخاب کنید`);
        who.value = label(p);
        const d = await api('person_jobs', { id: p.id, from: en(from.value) || null, to: en(to.value) || null });
        if (!live(t)) return;
        head.textContent = fa(`${d.name} · ${d.info} · از ${d.from || 'ابتدا'} تا ${d.to || 'امروز'}`);
        for (const s in d.counts) k[s].set(d.counts[s]);
        k.entries.set(d.entries);
        daysTb.set(d.days.map(r => ({ ...r, _color: r.status === 'غایب' ? 'bad' : null })));
        sumTb.set(d.totals);
        tabsEl.setTab(0, `روز به روز (${fa(d.days.length)})`); tabsEl.setTab(1, `جمع هر کار (${fa(d.totals.length)})`);
      };
      bar.querySelector('.go').onclick = show;
      bar.addEventListener('keydown', e => e.key === 'Enter' && show());
      who.addEventListener('change', () => people.some(p => label(p) === who.value) && show());
      who.focus();
    } },
  exits: {
    title: 'خروج موقت', sub: 'کالاهایی که برای تعمیر یا تست از گیت بیرون می‌روند؛ هر فرم برای جستجوی بعدی در دیتابیس می‌ماند · دوبار کلیک = ویرایش',
    build(pg, t) {
      const bar = $(`<div class="bar"><span>از:</span><input id="xf" size="11" data-date placeholder="همه"><span>تا:</span><input id="xt" size="11" data-date placeholder="همه">
        <label><input type="checkbox" id="xo"> فقط کالاهای بیرون</label><span class="grow"></span></div>`);
      const imp = $(`<button>${icon('database-import')} ورود از اکسل</button>`), pdf = $(`<button>${icon('file-pdf-box')} PDF</button>`),
        back = $(`<button>${icon('check-all')} عودت شد</button>`), edit = $(`<button>${icon('pencil')} ویرایش</button>`), add = $(`<button class="primary">${icon('plus')} فرم جدید</button>`);
      const prt = $(`<button>${icon('printer')} چاپ</button>`);
      bar.append(imp, viewBtn(pdf), pdf, prt, back, edit, add);
      prt.onclick = () => toPrinter(pdf);
      const k = { all: stat('فرم‌ها', 'فرم'), out: stat('کالای بیرون', 'ردیف'), open: stat('فرم باز', 'فرم') };
      const ks = $(`<div class="stats"></div>`); ks.append(...Object.values(k));
      const tb = table([{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'person', title: 'نماینده' }, { key: 'items', title: 'کالاها' }, { key: 'serials', title: 'سریال / اموال' },
        { key: 'status', title: 'وضعیت' }, { key: 'back', title: 'تاریخ عودت' }, { key: 'company', title: 'شرکت' }, { key: 'notes', title: 'توضیحات' }],
        { title: 'خروج موقت', empty: ['clipboard-text-off', 'فرمی نیست', '«فرم جدید» بزنید یا فرم‌های قدیمی را از اکسل وارد کنید'],
          onOpen: r => exitForm(r.id, load), plus: () => exitForm(null, load) });
      const c = card(); c.append(tb); pg.append(bar, ks, c);
      const val = id => en(bar.querySelector(id).value) || null;
      async function load() {
        const rows = await api('exit_list', { from: val('#xf'), to: val('#xt'), open: bar.querySelector('#xo').checked ? '1' : null });
        if (!live(t)) return;
        tb.set(rows.map(r => ({ ...r, _color: r.status === 'بیرون' ? 'warn' : r.status === 'عودت شد' ? null : r.status ? 'accent' : null })));
        k.all.set(rows.length); k.out.set(rows.reduce((s, r) => s + r.out, 0)); k.open.set(rows.filter(r => r.out > 0).length);
      }
      const pick = () => { const r = tb.current(); if (!r) toast('یک فرم را انتخاب کنید'); return r; };
      bar.addEventListener('change', e => e.target.matches('#xf,#xt,#xo') && load());
      add.onclick = () => exitForm(null, load);
      edit.onclick = () => { const r = pick(); r && exitForm(r.id, load); };
      pdf.onclick = () => { const r = pick(); return r && exitPdf(r.id); };
      back.onclick = async () => {
        const r = pick(); if (!r) return;
        if (!r.out) return toast('همه کالاهای این فرم عودت شده‌اند');
        const d = dialog('عودت کالا', [{ key: 'date', label: 'تاریخ عودت', type: 'date', value: BOOT.todayJ }], async v => { await api('exit_back', { id: r.id, date: v.date }); toast('ثبت شد ✓'); load(); },
          { ok: 'ثبت عودت', note: `${fa(r.out)} ردیف از «${r.items}» که هنوز بیرون است این تاریخ عودت را می‌گیرد. برای یک ردیف تنها، فرم را ویرایش کنید.` });
      };
      imp.onclick = async () => {
        const x = await api('exit_import', {}); if (!x) return;
        toast(fa(`${x.added.length} فرم وارد شد` + (x.skipped.length ? ` · ${x.skipped.length} تکراری کنار گذاشته شد` : '') + (x.bad.length ? ` · خطا: ${x.bad.join('، ')}` : '')), 6000);
        load();
      };
      load();
    } },
  letters: {
    title: 'نامه‌ها', sub: 'هر نامه در دیتابیس می‌ماند؛ شماره خودکار بالا می‌رود · خروجی ورد با قالب نامه ۹۹ (همان فونت و سربرگ) · فایل اصلی و اسکن امضاشده در «فایل‌ها» · دوبار کلیک = ویرایش',
    build(pg, t) {
      const bar = $(`<div class="bar"><span class="grow"></span></div>`);
      const imp = $(`<button>${icon('database-import')} ورود نامه‌ها و اسکن‌ها</button>`), files = $(`<button>${icon('paperclip')} فایل‌ها و اسکن</button>`),
        word = $(`<button>${icon('microsoft-word')} ورد (چاپ)</button>`), edit = $(`<button>${icon('pencil')} ویرایش</button>`), add = $(`<button class="primary">${icon('plus')} نامه جدید</button>`);
      const pdfL = $(`<button>${icon('file-pdf-box')} PDF</button>`), prtL = $(`<button>${icon('printer')} چاپ</button>`);
      bar.append(imp, files, viewBtn(pdfL), pdfL, prtL, word, edit, add);
      const k = { all: stat('نامه‌ها', 'نامه'), att: stat('با پیوست', 'نامه'), scan: stat('با فایل', 'نامه') };
      const ks = $(`<div class="stats"></div>`); ks.append(...Object.values(k));
      const tb = table([{ key: 'no', title: 'شماره' }, { key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'recipient_name', title: 'گیرنده' }, { key: 'subject', title: 'موضوع' },
        { key: 'attach', title: 'پیوست' }, { key: 'sign', title: 'امضا' }, { key: 'files', title: 'فایل', kind: 'num' }, { key: 'recipient_title', title: 'عنوان گیرنده' }, { key: 'notes', title: 'یادداشت' }],
        { title: 'نامه‌ها', empty: ['email', 'نامه‌ای نیست', '«نامه جدید» بزنید یا نامه‌های قدیمی (docx و اسکن pdf) را وارد کنید'],
          onOpen: r => letterForm(r.id, load), plus: () => letterForm(null, load) });
      const c = card(); c.append(tb); pg.append(bar, ks, c);
      async function load() {
        const rows = await api('letter_list', {});
        if (!live(t)) return;
        tb.set(rows);
        k.all.set(rows.length); k.att.set(rows.filter(r => r.attach === 'دارد').length); k.scan.set(rows.filter(r => r.files > 0).length);
      }
      const pick = () => { const r = tb.current(); if (!r) toast('یک نامه را انتخاب کنید'); return r; };
      add.onclick = () => letterForm(null, load);
      edit.onclick = () => { const r = pick(); r && letterForm(r.id, load); };
      word.onclick = () => { const r = pick(); r && api('letter_docx', { id: r.id }); };
      pdfL.onclick = async () => { const r = pick(); if (!r) return; const f = await api('letter_get', { id: r.id }); await printPdf(`نامه ${en(f.no || '').replace(/\//g, '-')} ${f.subject || ''}`.trim(), false, letterHtml(f)); };
      prtL.onclick = () => toPrinter(pdfL);
      files.onclick = () => { const r = pick(); r && receiptsDialog('letter', r.id, `نامه ${fa(r.no || '')} – ${r.subject || ''}`, load); };
      imp.onclick = async () => {
        const x = await api('letter_import', {}); if (!x) return;
        toast(fa(`${x.added.length} نامه و ${x.scans.length} اسکن وارد شد` + (x.skipped.length ? ` · ${x.skipped.length} تکراری` : '') + (x.bad.length ? ` · خطا: ${x.bad.join('، ')}` : '')), 8000);
        load();
      };
      load();
    } },
  inbound: {
    title: 'ورود کالا به سایت', sub: 'فرم ورود ماشین آلات، اموال و کالای مصرفی؛ شماره (J1) خودکار بالا می‌رود · چاپ روی همان فرم اکسل در یک صفحه A4 · دوبار کلیک = ویرایش',
    build(pg, t) {
      const bar = $(`<div class="bar"><span class="grow"></span></div>`);
      const imp = $(`<button>${icon('database-import')} ورود از اکسل</button>`), xls = $(`<button>${icon('microsoft-excel')} اکسل (چاپ)</button>`),
        edit = $(`<button>${icon('pencil')} ویرایش</button>`), add = $(`<button class="primary">${icon('plus')} فرم جدید</button>`);
      bar.append(imp, xls, edit, add);
      const tb = table([{ key: 'code', title: 'شماره فرم' }, { key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'items', title: 'اقلام' }, { key: 'serials', title: 'اموال / سریال' },
        { key: 'count', title: 'ردیف', kind: 'num' }, { key: 'notes', title: 'یادداشت' }],
        { title: 'ورود کالا', empty: ['truck', 'فرمی نیست', '«فرم جدید» بزنید یا فرم‌های قدیمی را از اکسل وارد کنید'],
          onOpen: r => inbForm(r.id, load), plus: () => inbForm(null, load) });
      const c = card(); c.append(tb); pg.append(bar, c);
      async function load() { const rows = await api('inb_list', {}); if (live(t)) tb.set(rows); }
      const pick = () => { const r = tb.current(); if (!r) toast('یک فرم را انتخاب کنید'); return r; };
      add.onclick = () => inbForm(null, load);
      edit.onclick = () => { const r = pick(); r && inbForm(r.id, load); };
      xls.onclick = () => { const r = pick(); r && api('inb_xlsx', { id: r.id }); };
      imp.onclick = async () => {
        const x = await api('inb_import', {}); if (!x) return;
        toast(fa(`${x.added.length} فرم وارد شد` + (x.skipped.length ? ` · ${x.skipped.length} تکراری` : '') + (x.bad.length ? ` · خطا: ${x.bad.join('، ')}` : '')), 6000);
        load();
      };
      load();
    } },
  repmandays: {
    title: 'نفر روز و تولید کلی', sub: 'بتن‌ریزی هر پارت و طول و نفر روز هر پیمانکار در هر ماه · اردیبهشت تا مهر از گزارش.xlsx، از آبان به بعد از داده‌های برنامه · خروجی اکسل از دکمه جدول',
    async build(pg, t) {
      const d = await api('rep_mandays', {});
      if (!live(t)) return;
      const tb = table([{ key: 'n', title: 'ردیف', kind: 'num' }, { key: 'title', title: 'شرح' },
        ...d.months.map((m, j) => ({ key: 'm' + j, title: m, kind: 'num' })), { key: 'total', title: 'جمع کل', kind: 'num' }], { title: 'نفر روز و تولید کلی', search: false });
      const prn = $(`<button>${icon('printer')} چاپ</button>`), pdf = $(`<button class="primary">${icon('file-pdf-box')} PDF</button>`);
      const bar = $(`<div class="bar"><span class="grow"></span></div>`); bar.append(viewBtn(pdf), prn, pdf);
      const c = card(); c.append(tb); pg.append(bar, c);
      tb.set(d.rows);
      pdf.onclick = () => printPdf('نفر روز و تولید کلی', true, mandaysHtml(d));
      prn.onclick = () => toPrinter(pdf);
    } },
  insurance: {
    title: 'بیمه پیمانکاران', sub: 'پیمانکار و بازه را انتخاب کنید: هر کس از آن پیمانکار در این بازه در حضور و غیاب حاضر بوده با مشخصاتش می‌آید · چاپ برای پیمانکار تا خودش انتخاب کند چه کسی بیمه شود',
    build(pg, t) {
      const [y, m] = BOOT.todayJ.split('/').map(Number), py = m === 1 ? y - 1 : y, pm = m === 1 ? 12 : m - 1;
      const last = pm <= 6 ? 31 : pm <= 11 ? 30 : 30;  // shortcut: اسفند taken as 30 days; type the end date by hand in a non-leap year
      const p2 = n => String(n).padStart(2, '0');
      const cons = BOOT.contractors || [];
      const bar = $(`<div class="bar"><span>پیمانکار:</span><select id="ic">${select(cons.map(c => [c.name, c.id]))}</select>
        <span>از:</span><input id="if" size="11" data-date value="${fa(`${py}/${p2(pm)}/01`)}"><span>تا:</span><input id="it" size="11" data-date value="${fa(`${py}/${p2(pm)}/${last}`)}">
        <span>نوع فعالیت:</span><input id="ia" size="12"><span>لیست بیمه:</span><input id="im" size="10" value="${MONTHS[pm - 1]} ماه"><span class="grow"></span></div>`);
      const prn = $(`<button>${icon('printer')} چاپ</button>`), pdf = $(`<button class="primary">${icon('file-pdf-box')} PDF</button>`);
      bar.append(viewBtn(pdf), prn, pdf);
      const tb = table([{ key: 'name', title: 'نام و نام خانوادگی' }, { key: 'id_no', title: 'شماره شناسنامه', kind: 'nid' }, { key: 'national_id', title: 'کد ملی', kind: 'nid' },
        { key: 'father', title: 'نام پدر' }, { key: 'insurance_no', title: 'شماره بیمه', kind: 'nid' }, { key: 'job', title: 'شغل' }, { key: 'start', title: 'شروع به کار', kind: 'date' },
        { key: 'end', title: 'تسویه حساب', kind: 'date' }, { key: 'days', title: 'روزهای کارکرد', kind: 'num', total: 1 }],
        { title: 'بیمه پیمانکاران', empty: ['account-off', 'کسی در این بازه حاضر نبوده', 'پیمانکار یا بازه را عوض کنید'] });
      const c = card(); c.append(tb); pg.append(bar, c);
      const v = id => bar.querySelector(id).value;
      let rows = [];
      async function load() {
        rows = await api('ins_list', { contractor_id: v('#ic'), from: en(v('#if')), to: en(v('#it')) });
        if (live(t)) tb.set(rows);
      }
      const html = () => {
        const td = 'border:1px solid #000;padding:4px 3px;text-align:center;vertical-align:middle', th = td + ';background:#eee;font-weight:bold';
        const con = cons.find(x => String(x.id) === v('#ic'));
        const head = ['ردیف', 'نام و نام خانوادگی', 'شماره شناسنامه', 'کد ملی', 'نام پدر', 'شماره بیمه', 'شغل', 'تاریخ شروع<br>به کار', 'تاریخ تسویه<br>حساب', 'روزهای<br>کارکرد', 'تایید<br>کارکرد', 'تایید روز<br>بیمه', 'محل امضا'];
        return `<div class="pg" style="font-size:9.5pt"><table style="width:100%;border-collapse:collapse">
          <tr><td colspan="13" style="${td};font-weight:bold;font-size:14pt">لیست بیمه پیمانکاران</td></tr>
          <tr><td colspan="4" style="${td};font-weight:bold">کارگاه : ساخت شمع احداث</td><td colspan="3" style="${td};font-weight:bold">نام پیمانکار : ${esc(con ? con.name : '')}</td>
            <td colspan="3" style="${td};font-weight:bold">نوع فعالیت : ${esc(v('#ia'))}</td><td colspan="3" style="${td};font-weight:bold">لیست بیمه : ${esc(fa(v('#im')))}</td></tr>
          <tr>${head.map(h => `<td style="${th}">${h}</td>`).join('')}</tr>
          ${rows.map((r, i) => `<tr style="height:6mm">${[fa(i + 1), esc(r.name), fa(r.id_no || ''), fa(r.national_id || ''), esc(r.father || ''), fa(r.insurance_no || ''), esc(r.job || ''),
              fa(r.start || ''), fa(r.end || ''), fa(r.days), '', '', ''].map(x => `<td style="${td};padding:1px 3px;line-height:1.15">${x}</td>`).join('')}</tr>`).join('')}
          <tr style="height:30mm"><td colspan="3" style="${td};vertical-align:top;font-weight:bold">پیمانکار<br><br>تاریخ / امضاء :</td><td colspan="3" style="${td};vertical-align:top;font-weight:bold">سرپرست امور اداری<br><br>تاریخ / امضاء :</td>
            <td colspan="7" style="${td};vertical-align:top;font-weight:bold">سرپرست کارگاه<br><br>تاریخ / امضاء :</td></tr></table></div>`;
      };
      const out = () => { if (!rows.length) return toast('کسی در لیست نیست'); const con = cons.find(x => String(x.id) === v('#ic')); return printPdf(`بیمه ${con ? con.name : ''} ${en(v('#im'))}`, true, html()); };
      pdf.onclick = out;
      prn.onclick = () => toPrinter(pdf);
      bar.addEventListener('change', e => e.target.matches('#ic,#if,#it') && load());
      api('contractors').then(cs => { const f = cs.find(x => String(x.id) === v('#ic')); bar.querySelector('#ia').value = f ? f.label || '' : '';
        bar.querySelector('#ic').addEventListener('change', () => { const g = cs.find(x => String(x.id) === v('#ic')); bar.querySelector('#ia').value = g ? g.label || '' : ''; }); });
      load();
    } },
  tamin: {
    title: 'لیست بیمه', sub: 'فقط روی کامپیوتر برنامه بیمه · ماه و پیمانکار: حاضرین آن ماه می‌آیند، کسانی که بیمه می‌شوند را تیک بزنید · «ثبت در بیمه» نفرات جدید، ماه و ردیف‌ها را مستقیم در برنامه بیمه می‌نویسد (قبلش از دیتابیس بیمه پشتیبان گرفته می‌شود)',
    build(pg, t) { tmList(pg, t, false); } },
  tampay: {
    title: 'پرداخت بیمه', sub: 'فقط روی کامپیوتر برنامه بیمه · ماه را بنویسید و کسانی را که بیمه‌شان پرداخت می‌شود اضافه کنید (کد ملی‌ها را از اکسل کپی و در کادر «نفر» paste کنید، یا نام یا کد ملی و Enter، یا «از اکسل») · «ثبت در بیمه» مستقیم در برنامه بیمه می‌نویسد · قرمز = نه در پرسنل است نه در بیمه',
    build(pg, t) { tmList(pg, t, true); } },
  tampeople: {
    title: 'افراد بیمه', sub: 'همه افراد در برنامه بیمه (Bim_Spec) · روی هر خانه دوبار کلیک کنید و درست کنید، مستقیم در بیمه ذخیره می‌شود · جنسیت: ۱ مرد، ۲ زن · نفرات جدید از «لیست بیمه» اضافه می‌شوند',
    async build(pg, t) {
      const tb = table([{ key: 'Per_ID', title: 'کد در بیمه', kind: 'nid' }, ...[['Per_FName', 'نام'], ['Per_LName', 'نام خانوادگی'], ['Per_DName', 'نام پدر'], ['Per_NatCod', 'کد ملی', 'nid'],
          ['Per_Bim', 'شماره بیمه', 'nid'], ['Per_IdNo', 'شماره شناسنامه', 'nid'], ['Per_IdPl1', 'محل صدور'], ['Per_BDate', 'تاریخ تولد', 'date'], ['Per_Sex', 'جنسیت', 'nid'],
          ['Per_Job', 'کد شغل', 'nid'], ['Per_JobName', 'شغل']].map(([key, title, kind]) => ({ key, title, kind, edit: 1 }))],
        { title: 'افراد بیمه', onEdit: (r, key, value) => api('tm_person_set', { per_id: r.Per_ID, key, value }) });
      const c = card(); c.append(tb); pg.append(c);
      const rows = await api('tm_people');
      if (live(t)) tb.set(rows);
    } },
  tammonths: {
    title: 'لیست‌های ماهانه بیمه', sub: 'همه لیست‌های ماهانه در برنامه بیمه با جمع‌ها · دوبار کلیک روی یک ماه: ردیف‌هایش پایین می‌آید · «تهیه دیسکت» فایل‌های DSKKAR00 و DSKWOR00 ماه انتخاب‌شده را می‌سازد · «حذف لیست» ماه انتخاب‌شده را با ردیف‌هایش پاک می‌کند (قبلش پشتیبان)',
    async build(pg, t) {
      const del = $(`<button class="danger">${icon('delete')} حذف لیست</button>`), bar = $(`<div class="bar"><span class="grow"></span></div>`),
        disk = $(`<button class="primary">${icon('content-save')} تهیه دیسکت</button>`); bar.prepend(disk); bar.append(del);
      disk.onclick = async () => {  // the two .DBF files for the Tamin website, as the بیمه program makes them (user 2026-12-18)
        if (!pick) return toast('اول یک ماه را انتخاب کنید');
        try { const x = await api('tm_disk', { id: pick.ID }); if (x) toast(fa(`دیسکت لیست ${pick.ID} ساخته شد ✓\n${x.dir}\n${x.files.join('، ')}`), 8000); }
        catch (e) { toast('تهیه دیسکت انجام نشد:\n' + ((e && e.message) || e), 8000); }
      };
      let pick = null;
      const tb = table([{ key: 'ID', title: 'شماره لیست', kind: 'nid' }, { key: 'month', title: 'ماه' }, { key: 'Mon_Bimeh', title: 'نفر', kind: 'num' }, { key: 'Mon_Tdd', title: 'روز', kind: 'num' },
        { key: 'Mon_TMah', title: 'جمع دستمزد', kind: 'money' }, { key: 'Mon_TMaz', title: 'جمع مزایا', kind: 'money' }, { key: 'Mon_TTotl', title: 'جمع کل', kind: 'money' },
        { key: 'Mon_BimK', title: 'سهم بیمه شده ۷٪', kind: 'money' }, { key: 'Mon_BimF', title: 'سهم کارفرما ۲۰٪', kind: 'money' }, { key: 'Mon_BimB', title: 'بیکاری ۳٪', kind: 'money' }],
        { title: 'لیست‌های ماهانه بیمه', search: false, onPick: r => pick = r, onOpen: async r => { pick = r; rt.set(await api('tm_month_rows', { id: r.ID })); c2.querySelector('h3').textContent = fa(`ردیف‌های لیست ${r.ID} · ${r.month}`); } });
      const rt = table([{ key: 'Wor_Radif', title: 'ردیف', kind: 'num' }, { key: 'Per_ID', title: 'کد در بیمه', kind: 'nid' }, { key: 'Per_FName', title: 'نام' }, { key: 'Per_LName', title: 'نام خانوادگی' },
        { key: 'Per_NatCod', title: 'کد ملی', kind: 'nid' }, { key: 'Per_Bim', title: 'شماره بیمه', kind: 'nid' }, { key: 'wor_JobName', title: 'شغل' }, { key: 'Wor_Days', title: 'روز', kind: 'num', total: 1 },
        { key: 'Wor_TotW', title: 'دستمزد', kind: 'money', total: 1 }, { key: 'Wor_RMaz', title: 'مزایا', kind: 'money', total: 1 }, { key: 'Wor_TotH', title: 'جمع', kind: 'money', total: 1 },
        { key: 'Wor_BimK', title: 'سهم ۷٪', kind: 'money', total: 1 }], { title: 'ردیف‌های لیست', empty: ['table-off', 'یک ماه را بالا دوبار کلیک کنید', ''] });
      const c1 = card(), c2 = card('ردیف‌های لیست'); c1.append(tb); c2.append(rt); pg.append(bar, c1, c2);
      async function load() { const ms = await api('tm_months'); if (live(t)) tb.set(ms.map(m => ({ ...m, month: fa(`۱۴${m.Mon_YY}/${m.Mon_MM}`) }))); }
      del.onclick = async () => {
        if (!pick) return toast('اول یک ماه را انتخاب کنید');
        if (!await confirmBox(fa(`لیست ${pick.ID} (${pick.month}) با ${pick.Mon_Bimeh || 0} ردیف از برنامه بیمه حذف شود؟\n\nقبل از حذف پشتیبان گرفته می‌شود.`))) return;
        await api('tm_month_delete', { id: pick.ID }); toast('حذف شد'); pick = null; rt.set([]); load();
      };
      load();
    } },
  gatepass: {
    title: 'لیست اصلی گیت پاس', sub: 'چند روز از گیت پاس هر نفر مانده و کی پاس جدیدش را چاپ کنیم (۷ روز قبل از تمام شدن) · قرمز = تمام شده، نارنجی = وقت چاپ · تمدید و نفر جدید با «سفارش گیت پاس»',
    build(pg, t) { gpListPage(pg, t, 'staff'); } },
  gpguests: {
    title: 'مهمان', sub: 'بانک اطلاعات مهمان‌ها با همان ستون‌های گیت پاس · ردیف آخر = مهمان جدید · «گیت پاس مهمان» فرم چاپی را با مهمان انتخاب‌شده باز می‌کند',
    build(pg, t) { gpListPage(pg, t, 'guest'); } },
  gporder: {
    title: 'گیت پاس (درخواست)', sub: 'نفرات را اضافه کنید (بخشی از نام و ←)، تاریخ و مدت را بنویسید، «ذخیره و چاپ»: لیست اصلی به‌روز می‌شود و فرم با همان ساختار اکسل چاپ می‌شود',
    async build(pg, t) {
      const bar = $(`<div class="bar"><span>نوع:</span><select id="gk">${select(Object.entries(GP_KINDS).map(([k, v]) => [v, k]))}</select>
        <span>تاریخ درخواست:</span><input id="gd" size="11" data-date value="${esc(BOOT.todayJ)}"><span>نفر:</span><input id="gw" list="gw-list" size="30" placeholder="بخشی از نام یا کد ملی"><datalist id="gw-list"></datalist><span class="grow"></span></div>`);
      const pick = $(`<button>${icon('check-all')} انتخاب از لیست اصلی</button>`);
      pick.onclick = () => { GP_HOLD = { kind: kind(), rows }; go('gatepass'); };
      const soon = $(`<button>${icon('account-group')} رو به انقضا (۷ روز)</button>`), rm = $(`<button class="danger">${icon('delete')} حذف ردیف</button>`),
        pr = $(`<button class="primary">${icon('printer')} ذخیره و چاپ</button>`);
      bar.append(pick, soon, rm, pr);
      let staff = [], guests = [], emps = [], rows = [];
      const tb = table(gpCols(true).filter(c => !['notes', 'coding'].includes(c.key)).map(c => ({ ...c, edit: ['yellow', 'white', 'start_date', 'days', 'face_place', 'tracking'].includes(c.key) ? 1 : 0 })),
        { search: false, title: 'گیت پاس', empty: ['card-account-details', 'هنوز نفری اضافه نشده', 'نام را بالا بنویسید یا «رو به انقضا» بزنید'],
          onEdit: async (r, k, v) => k === 'yellow' || k === 'white' ? { [k]: !!v } : { [k]: v } });
      const hist = table([{ key: 'date', title: 'تاریخ' }, { key: 'kind_t', title: 'نوع' }, { key: 'people', title: 'نفرات' }],
        { title: 'درخواست‌های قبلی', empty: ['history', 'درخواستی چاپ نشده', ''], onOpen: async r => gpPrint(await api('gp_request', { id: r.id })) });
      const c1 = card('نفرات این درخواست'), c2 = card('درخواست‌های قبلی (دوبار کلیک = چاپ دوباره)');
      c1.append(tb); c2.append(hist); pg.append(bar, c1, c2);
      const kind = () => bar.querySelector('#gk').value, day = () => en(bar.querySelector('#gd').value);
      const draw = () => tb.set(rows.map(gpColor));
      const add = r => { if (rows.some(x => x.id === r.id)) return toast('این نفر در فهرست هست'); rows.push({ ...r, start_date: day(), days: r.days || 30 }); draw(); };
      async function load() {
        [staff, guests, emps] = await Promise.all([api('gp_list', { kind: 'staff' }), api('gp_list', { kind: 'guest' }), api('employees', { active: 1 })]);
        if (!live(t)) return;
        const have = new Set(staff.map(r => r.national_id));
        bar.querySelector('#gw-list').innerHTML = [...staff.map(r => `${r.name} – ${r.national_id}`), ...guests.map(r => `${r.name} – ${r.national_id} (مهمان)`),
          ...emps.filter(e => !have.has(e.national_id)).map(e => `${e.name} – ${e.national_id}`)].map(l => `<option value="${esc(fa(l))}">`).join('');
        hist.set((await api('gp_requests', {})).map(r => ({ ...r, kind_t: GP_KINDS[r.kind] || r.kind })));
      }
      const who = bar.querySelector('#gw');
      who.addEventListener('change', async () => {
        const v = en(who.value).trim(), nid = (v.match(/(\d{8,})/) || [])[1]; if (!nid) return;
        const guest = v.includes('(مهمان)') || kind() === 'guest';
        let r = (guest ? guests : staff).find(x => x.national_id === nid) || staff.find(x => x.national_id === nid) || guests.find(x => x.national_id === nid);
        if (!r) {  // in پرسنل but not yet in لیست اصلی: add the row there first
          try { await api('gp_save', { kind: 'staff', person: v }); } catch { return; }
          await load(); r = staff.find(x => x.national_id === nid);
        }
        if (r) add(r); who.value = ''; who.focus();
      });
      soon.onclick = () => { const n = rows.length; staff.filter(r => r.left != null && r.left <= 7).forEach(r => rows.some(x => x.id === r.id) || rows.push({ ...r, start_date: day() })); draw(); toast(fa(`${rows.length - n} نفر اضافه شد`)); };
      rm.onclick = () => { const r = tb.current(); if (!r) return toast('یک ردیف را انتخاب کنید'); rows = rows.filter(x => x.id !== r.id); draw(); };
      pr.onclick = async () => {
        if (!rows.length) return toast('حداقل یک نفر اضافه کنید');
        const req = await api('gp_order', { kind: kind(), date: day(), rows: rows.map(r => ({ id: r.id, start_date: r.start_date, days: r.days, face_place: r.face_place, tracking: r.tracking, yellow: !!r.yellow, white: !!r.white })) });
        await gpPrint(req); toast('ذخیره شد ✓'); rows = []; draw(); load();
      };
      // opened from مهمان / لیست اصلی with people chosen there
      const h = GP_HOLD; GP_HOLD = null;
      if (h) { rows = h.rows; bar.querySelector('#gk').value = h.kind; draw(); }
      if (GP_PICK) { const p = GP_PICK; GP_PICK = null; if (!h) bar.querySelector('#gk').value = p.kind; await load(); p.rows.forEach(r => add({ ...r, pick: undefined })); } else load();
      who.focus();
    } },
  gpmedical: { title: 'طب کار', sub: 'تاریخ انقضای طب کار هر نفر؛ لیست اصلی و فرم گیت پاس جدیدترین تاریخ را با کد ملی برمی‌دارند', build(pg, t) { gpDocPage(pg, t, 'medical'); } },
  gpclass: { title: 'کلاس ایمنی', sub: 'تاریخ کلاس ایمنی هر نفر؛ لیست اصلی و فرم گیت پاس جدیدترین تاریخ را با کد ملی برمی‌دارند', build(pg, t) { gpDocPage(pg, t, 'class'); } },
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
  payments: {
    title: 'پرداخت‌ها', sub: 'هر پولی که به پرسنل یا پیمانکار داده می‌شود · ردیف آخر: بخشی از نام را بنویسید، ← کد ملی و کارت را خودش پر می‌کند · خانه‌ها با کلیک ویرایش · دوبار کلیک = رسیدها',
    build(pg, t) {
      const bar = $(`<div class="bar"><span>از:</span><input id="pf" size="11" data-date placeholder="همه"><span>تا:</span><input id="pt" size="11" data-date placeholder="همه">
        <select id="pk">${select([['پرسنل', 'personnel'], ['پیمانکار', 'contractor'], ['سایر', 'other']], 'همه')}</select><span class="grow"></span></div>`);
      const rec = $(`<button>${icon('paperclip')} رسیدها</button>`), del = $(`<button class="danger">${icon('delete')} حذف</button>`);
      bar.append(rec, del);
      const k = { all: stat('جمع پرداخت', 'ریال'), per: stat('به پرسنل', 'ریال'), con: stat('به پیمانکار و سایر', 'ریال') };
      const ks = $(`<div class="stats"></div>`); ks.append(...Object.values(k));
      let people = [];
      const METHODS = ['کارت به کارت', 'نقد', 'چک', 'حواله / پایا', 'ساتنا'];
      const tb = table([{ key: 'date', title: 'تاریخ', kind: 'date', edit: 1 }, { key: 'kind', title: 'نوع' }, { key: 'payee', title: 'گیرنده', edit: 1 },
        { key: 'national_id', title: 'کد ملی', kind: 'nid', edit: 1 }, { key: 'amount', title: 'مبلغ (ریال)', kind: 'money', total: 1, edit: 1 },
        { key: 'method', title: 'روش', edit: 1 }, { key: 'account', title: 'شماره کارت / حساب', kind: 'nid', edit: 1 }, { key: 'ref_no', title: 'شماره پیگیری / رسید', kind: 'nid', edit: 1 },
        { key: 'purpose', title: 'بابت', edit: 1 }, { key: 'notes', title: 'توضیحات', edit: 1 }, { key: 'receipts', title: 'فایل رسید', kind: 'num' }],
        { title: 'پرداخت‌ها', empty: ['cash-remove', 'پرداختی ثبت نشده', 'در ردیف آخر بنویسید'],
          onEdit: (r, key, v) => api('pay_save', { id: r.id, key: key === 'date' ? 'paid_on' : key, text: v }).then(x => { setTimeout(load, 0); return x; }),
          onOpen: r => receiptsDialog('payment', r.id, `${r.payee} – ${num(r.amount)} ریال`, () => load()),
          add: { fields: { date: { type: 'date', value: BOOT.todayJ, keep: 1 }, payee: { type: 'text', list: () => people.map(p => p.label) },
              national_id: { type: 'text' }, amount: { type: 'money' }, method: { type: 'text', value: 'کارت به کارت', keep: 1, list: () => METHODS },
              account: { type: 'text' }, ref_no: { type: 'text' }, purpose: { type: 'text', list: () => ['حقوق', 'کارکرد', 'مساعده', 'صورت وضعیت', 'علی‌الحساب', 'تسویه'] }, notes: { type: 'text' } },
            save: async v => {
              if (!v.payee) { toast('گیرنده را بنویسید'); throw 0; }
              if (!v.amount) { toast('مبلغ را بنویسید'); throw 0; }
              await api('pay_save', { ...v, paid_on: v.date }); toast('ثبت شد ✓'); load();
            } } });
      const c = card(); c.append(tb); pg.append(bar, ks, c);
      // picking a person fills national ID and card in the entry row
      const fillWho = e => {
        const i = e.target.closest('[data-add="payee"]'); if (!i) return;
        const p = people.find(x => x.label === i.value.trim()); if (!p) return;
        const row = i.closest('tr'), set = (n, v) => { const f = row.querySelector(`[data-add="${n}"]`); if (f && !f.value && v) f.value = fa(v); };
        set('national_id', p.national_id); set('account', p.account);
      };
      c.addEventListener('change', fillWho); c.addEventListener('focusout', fillWho);
      const val = id => en(bar.querySelector(id).value) || null;
      async function load() {
        const [rows, ppl] = await Promise.all([api('pay_list', { from: val('#pf'), to: val('#pt'), kind: bar.querySelector('#pk').value || null }), api('pay_people', {})]);
        if (!live(t)) return;
        people = ppl;
        tb.set(rows);
        const sum = f => rows.filter(f).reduce((s, r) => s + r.amount, 0);
        k.all.set(sum(() => true)); k.per.set(sum(r => r.payee_kind === 'personnel')); k.con.set(sum(r => r.payee_kind !== 'personnel'));
      }
      const pick = () => { const r = tb.current(); if (!r) toast('یک ردیف را انتخاب کنید'); return r; };
      bar.addEventListener('change', e => e.target.matches('#pf,#pt,#pk') && load());
      rec.onclick = () => { const r = pick(); r && receiptsDialog('payment', r.id, `${r.payee} – ${num(r.amount)} ریال`, () => load()); };
      del.onclick = async () => { const r = pick(); if (r && await confirmBox(`پرداخت ${num(r.amount)} ریال به ${r.payee} (${fa(r.date)}) و رسیدهایش حذف شود؟`)) { await api('pay_delete', { id: r.id }); toast('حذف شد'); load(); } };
      load();
    } },
  statements: {
    title: 'صدور صورت وضعیت', sub: 'هر ماه یک صورت وضعیت؛ «جدید» ردیف‌های آخری را برمی‌دارد، شماره و ماه را یکی جلو می‌برد و تعداد شمع را از تولید تا آخر ماه می‌گیرد · دوبار کلیک = ویرایش',
    build(pg, t) {
      const bar = $(`<div class="bar"><span class="grow"></span></div>`);
      const imp = $(`<button>${icon('database-import')} ورود از اکسل</button>`), xls = $(`<button>${icon('microsoft-excel')} اکسل</button>`),
        edit = $(`<button>${icon('pencil')} ویرایش</button>`), add = $(`<button class="primary">${icon('plus')} صورت وضعیت جدید</button>`);
      const delS = $(`<button class="danger">${icon('delete')} حذف</button>`), pdfS = $(`<button>${icon('file-pdf-box')} PDF</button>`), prtS = $(`<button>${icon('printer')} چاپ</button>`);
      bar.append(delS, imp, viewBtn(pdfS), pdfS, prtS, xls, edit, add);
      const tb = table([{ key: 'number', title: 'شماره', kind: 'num' }, { key: 'period', title: 'دوره' }, { key: 'sheet_date', title: 'تاریخ' }, { key: 'contractor', title: 'پیمانکار' },
        { key: 'items', title: 'ردیف‌ها' }, { key: 'total', title: 'جمع کل (ریال)', kind: 'money' }, { key: 'notes', title: 'توضیحات' }],
        { title: 'صورت وضعیت', empty: ['file-document-outline', 'صورت وضعیتی نیست', '«صورت وضعیت جدید» بزنید یا فایل‌های قبلی را از اکسل وارد کنید'],
          onOpen: r => statementForm(r.id, load), plus: () => statementForm(null, load) });
      const c = card(); c.append(tb); pg.append(bar, c);
      async function load() { const rows = await api('st_list', {}); if (live(t)) tb.set(rows); }
      const pick = () => { const r = tb.current(); if (!r) toast('یک صورت وضعیت را انتخاب کنید'); return r; };
      add.onclick = () => statementForm(null, load);
      edit.onclick = () => { const r = pick(); r && statementForm(r.id, load); };
      xls.onclick = async () => { const r = pick(); if (r && await api('st_xlsx', { id: r.id })) toast('فایل اکسل ذخیره شد ✓'); };
      pdfS.onclick = async () => { const r = pick(); if (!r) return; const s = await api('st_get', { id: r.id }); await printPdf(`صورت وضعیت ${s.number} ${s.period || ''}`, false, statementHtml(s)); };
      prtS.onclick = () => toPrinter(pdfS);
      delS.onclick = async () => { const r = pick(); if (r && await confirmBox(`صورت وضعیت شماره ${fa(r.number)} (${r.period || ''}) و همه ردیف‌هایش حذف شود؟`)) { await api('st_delete', { id: r.id }); toast('حذف شد'); load(); } };
      imp.onclick = async () => {
        const x = await api('st_import', {}); if (!x) return;
        toast(fa(`${x.added.length} صورت وضعیت وارد شد` + (x.skipped.length ? ` · ${x.skipped.length} تکراری کنار گذاشته شد` : '') + (x.bad.length ? ` · خطا: ${x.bad.join('، ')}` : '')), 6000);
        load();
      };
      load();
    } },
  taxfile: {
    title: 'فایل مالیاتی', sub: 'هزینه‌های دفتر «هزینه مالیاتی» در یک ماه، با ستون‌های برگه مالیاتی اکسل مالی · «خروجی اکسل» فایل را می‌سازد · ثبت و ویرایش در «هزینه و درآمد»',
    async build(pg, t) {
      const mp = monthPicker(BOOT.month, () => load());
      const bar = $(`<div class="bar"><span>ماه:</span></div>`); bar.append(mp);
      const tb = table([{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'category', title: 'نوع هزینه' }, { key: 'title', title: 'بابت' },
        { key: 'person', title: 'نام و نام خانوادگی' }, { key: 'account', title: 'شماره حساب / کارت / شبا' }, { key: 'qty', title: 'تعداد', kind: 'num' }, { key: 'unit', title: 'واحد' },
        { key: 'unit_price', title: 'مبلغ واحد', kind: 'money' }, { key: 'amount', title: 'مبلغ پرداختی ریال', kind: 'money', total: 1 }, { key: 'receipt_ref', title: 'رسید' }, { key: 'notes', title: 'توضیحات' }],
        { title: 'فایل مالیاتی', empty: ['cash-remove', 'هزینه مالیاتی در این ماه نیست', 'در «هزینه و درآمد» با دفتر «هزینه مالیاتی» ثبت کنید'] });
      const c = card(); c.append(tb); pg.append(bar, c);
      async function load() { const d = await api('fin_month', { month: mp.value() }); if (live(t)) tb.set(d.expenses.filter(r => r.ledger === 'tax').reverse()); }  // oldest first, as in the sheet
      load();
    } },
  assets: {
    title: 'فهرست اموال', sub: 'هر خانه را کلیک کنید و بنویسید (ذخیره خودکار) · ردیف آخر = کالای جدید · «وضعیت» از فرم‌های خروج موقت باز می‌آید',
    build(pg, t) {
      const bar = $(`<div class="bar"><span class="grow"></span></div>`), imp = $(`<button>${icon('database-import')} ورود از اکسل اموال</button>`);
      bar.append(imp);
      const tb = table([{ key: 'code', title: 'کد اموال', edit: 1 }, { key: 'name', title: 'نام کالا', edit: 1 }, { key: 'serial', title: 'شماره سریال', edit: 1 },
        { key: 'model', title: 'مدل دستگاه', edit: 1 }, { key: 'brand', title: 'نام شرکت', edit: 1 }, { key: 'notes', title: 'توضیحات', edit: 1 }, { key: 'state', title: 'وضعیت' }],
        { title: 'فهرست اموال', empty: ['tag-off', 'کالایی ثبت نشده', '«ورود از اکسل اموال» بزنید یا در ردیف آخر بنویسید'],
          onEdit: (r, k, v) => api('asset_save', { id: r.id, key: k, text: v }),
          add: { fields: { code: { type: 'text' }, name: { type: 'text' }, serial: { type: 'text' }, model: { type: 'text' }, brand: { type: 'text' }, notes: { type: 'text' } },
            save: async v => { await api('asset_save', v); toast('ثبت شد ✓'); load(); } } });
      const c = card(); c.append(tb); pg.append(bar, c);
      async function load() {
        const [rows, open] = await Promise.all([api('asset_list', {}), api('exit_list', { open: '1' })]);
        if (!live(t)) return;
        // an asset is «بیرون» when its code or serial appears in an open exit form (forms list codes like 1009-1013-1047)
        const outBy = new Map();
        for (const f of open) for (const tok of key(f.serials).split(/[^0-9a-z]+/)) tok && !outBy.has(tok) && outBy.set(tok, f.date);
        tb.set(rows.map(r => { const d = outBy.get(key(r.code)) || outBy.get(key(r.serial)); return { ...r, state: d ? `بیرون از ${d}` : '', _color: d ? 'warn' : null }; }));
      }
      imp.onclick = async () => { const x = await api('asset_import', {}); if (x) { toast(fa(`${x.added} ردیف وارد شد` + (x.skipped ? ` · ${x.skipped} تکراری` : ''))); load(); } };
      load();
    } },
  weekly: {
    title: 'لیست هفتگی', sub: 'همه پرسنل فعال، به ترتیب بانک اطلاعات پرسنل · کسی را با «حذف از لیست» بردارید یا با نام یا کد ملی و Enter اضافه کنید (فقط از این لیست، در پرسنل چیزی عوض نمی‌شود) · اکسل، PDF و چاپ با ستون‌های برگه لیست هفتگی',
    build(pg, t) {
      const bar = $(`<div class="bar"><span>افزودن:</span><input id="wa" list="wa-list" size="30" placeholder="نام یا کد ملی و Enter"><datalist id="wa-list"></datalist><span class="grow"></span></div>`);
      const rm = $(`<button class="danger">${icon('account-off')} حذف از لیست</button>`), xl = $(`<button>${icon('microsoft-excel')} اکسل</button>`),
        pdf = $(`<button class="primary">${icon('file-pdf-box')} PDF</button>`), prn = $(`<button>${icon('printer')} چاپ</button>`);
      bar.append(rm, xl, viewBtn(pdf), prn, pdf);
      let d = null, tb = null;
      const c = card(); pg.append(bar, c);
      const wa = bar.querySelector('#wa');
      const load = async () => {
        const x = await api('weekly', {}); if (!live(t)) return; d = x;
        if (!tb) { tb = table(d.cols.map(c => ({ key: c.key, title: c.group ? `${c.group} (${c.title})` : c.title, kind: c.key === 'row' ? 'num' : ['national_id', 'mobile', 'cert', 'tracking'].includes(c.key) ? 'nid' : ['birth', 'hire'].includes(c.key) ? 'date' : undefined })),
          { title: 'لیست هفتگی', empty: ['account-group', 'کسی در لیست نیست', 'نام یا کد ملی را بالا بنویسید و Enter بزنید'] }); c.append(tb); }
        tb.set(d.rows);
        bar.querySelector('#wa-list').innerHTML = d.others.map(r => `<option value="${esc(`${r.name} – ${fa(r.national_id)}`)}">`).join('');
      };
      wa.addEventListener('keydown', async e => {
        if (e.key !== 'Enter') return;
        const q = en(wa.value).trim(), nid = (q.match(/\d{8,10}/) || [])[0], name = q.split('–')[0].trim();
        const hit = d.others.filter(r => nid ? r.national_id === nid.padStart(10, '0') : r.name === name || r.name.includes(name));
        if (hit.length !== 1) return toast(hit.length ? 'چند نفر پیدا شد: از فهرست انتخاب کنید' : 'این نفر در پرسنل نیست یا همین حالا در لیست است');
        await api('weekly_set', { id: hit[0].id, on: 'True' }); wa.value = ''; toast(`${hit[0].name} اضافه شد ✓`); load();
      });
      rm.onclick = async () => {
        const rs = tb.picked().length ? tb.picked() : tb.current() ? [tb.current()] : [];
        if (!rs.length) return toast('یک نفر را انتخاب کنید');
        if (!await confirmBox(`${rs.length > 1 ? fa(rs.length) + ' نفر' : `${rs[0].first_name} ${rs[0].last_name}`} از لیست هفتگی حذف شود؟`)) return;
        for (const r of rs) await api('weekly_set', { id: r.id, on: 'False' });
        toast('از لیست هفتگی حذف شد'); load();
      };
      xl.onclick = async () => { if (await api('weekly_xlsx', {})) toast('فایل اکسل ذخیره شد ✓'); };
      pdf.onclick = () => d && d.rows.length ? printPdf('لیست هفتگی', true, weeklyHtml(d)) : toast('کسی در لیست نیست');
      prn.onclick = () => toPrinter(pdf);
      load();
    } },
  employees: {
    title: 'پرسنل', sub: 'بانک اطلاعات پرسنل؛ کد ملی کلید هر نفر است',
    build(pg, t) {
      const bar = $(`<div class="bar"><span>پیمانکار:</span><select id="ec">${select(BOOT.contractors.map(c => [c.name, c.id]), 'همه پیمانکاران')}</select>
        <span>وضعیت:</span><select id="es">${select([['فعال', 1], ['غیرفعال / تسویه', 0]], 'همه')}</select><span class="grow"></span></div>`);
      const toggle = $(`<button class="danger">${icon('account-off')} غیرفعال‌سازی</button>`), file = $(`<button>${icon('folder-account')} پرونده</button>`);
      const edit = $(`<button>${icon('pencil')} ویرایش</button>`), add = $(`<button class="primary">${icon('plus')} پرسنل جدید</button>`);
      // اکسل / نمایش / PDF / چاپ: only active people (of the chosen contractor), whatever the وضعیت filter shows
      const xlA = $(`<button>${icon('microsoft-excel')} اکسل فعال‌ها</button>`), pdfA = $(`<button>${icon('file-pdf-box')} PDF</button>`), prtA = $(`<button>${icon('printer')} چاپ</button>`);
      bar.append(xlA, viewBtn(pdfA), pdfA, prtA, toggle, file, edit, add);
      bar.querySelector('#es').value = '1';
      const ACOLS = [{ key: 'row', title: 'ردیف', kind: 'num' }, { key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام و نام خانوادگی' },
        { key: 'father', title: 'نام پدر' }, { key: 'personnel_no', title: 'ش. پرسنلی', kind: 'nid' }, { key: 'job', title: 'سمت' },
        { key: 'contractor', title: 'کارگاه' }, { key: 'mobile', title: 'موبایل', kind: 'nid' }, { key: 'hire', title: 'استخدام', kind: 'date' }];
      const activeList = async () => {
        const ec = bar.querySelector('#ec'), rows = await api('employees', { contractor: ec.value || null, active: '1' });
        const con = ec.value ? ec.selectedOptions[0].textContent : '';
        return { title: `پرسنل فعال${con ? ' ' + con : ''}`, rows: rows.map((r, i) => ({ ...r, row: i + 1 })) };
      };
      xlA.onclick = async () => { const a = await activeList(); if (!a.rows.length) return toast('پرسنل فعالی نیست'); await exportXlsx(a.title, ACOLS, a.rows); };
      pdfA.onclick = async () => { const a = await activeList(); if (!a.rows.length) return toast('پرسنل فعالی نیست');
        return printPdf(a.title, true, gridHtml(`${a.title} – ${fa(BOOT.todayJ)}`, ACOLS, a.rows)); };
      prtA.onclick = () => toPrinter(pdfA);
      const tb = table([{ key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام و نام خانوادگی' },
        { key: 'father', title: 'نام پدر' }, { key: 'personnel_no', title: 'ش. پرسنلی', kind: 'nid' }, { key: 'job', title: 'سمت' },
        { key: 'contractor', title: 'کارگاه' }, { key: 'mobile', title: 'موبایل', kind: 'nid' }, { key: 'hire', title: 'استخدام', kind: 'date' },
        { key: 'active', title: 'فعال', kind: 'bool' }],
        { empty: ['account-search', 'پرسنلی پیدا نشد', 'از «ورود اطلاعات از اکسل» بانک اطلاعات پرسنل را وارد کنید یا «پرسنل جدید» بزنید'],
          plus: () => employeeDialog(null, load), onOpen: r => personFile(r.id), onPick: r => toggle.innerHTML = r.active ? `${icon('account-off')} غیرفعال‌سازی` : `${icon('account-check')} فعال‌سازی` });
      const c = card(); c.append(tb); pg.append(bar, c);
      const load = async () => {
        const rows = await api('employees', { contractor: bar.querySelector('#ec').value || null, active: bar.querySelector('#es').value || null });
        if (live(t)) tb.set(rows.map(r => ({ ...r, _color: r.active ? null : 'muted' })));
      };
      const pick = () => tb.current() || (toast('یک نفر را انتخاب کنید'), null);
      add.onclick = () => employeeDialog(null, load);
      edit.onclick = () => { const r = pick(); r && employeeDialog(r.id, load); };
      file.onclick = () => { const r = pick(); r && personFile(r.id); };
      toggle.onclick = () => {
        const r = pick(); if (!r) return;
        if (!r.active) return api('employee_active', { id: r.id, active: 'True' }).then(load);
        dialog('غیرفعال‌سازی', [{ key: 'reason', label: `دلیل غیرفعال‌سازی «${r.name}» (اختیاری)` }], async v => { await api('employee_active', { id: r.id, active: 'False', reason: v.reason }); load(); }, { ok: 'غیرفعال شود' });
      };
      bar.querySelectorAll('select').forEach(s => s.addEventListener('change', load)); load();
    } },
  contractors: {
    title: 'پیمانکاران', sub: 'محمودیان، خوشرو (سبدباف)، دورقی (بتن‌ریز) و …',
    async build(pg, t) {
      const bar = $(`<div class="bar"><span class="grow"></span></div>`), edit = $(`<button>${icon('pencil')} ویرایش</button>`), add = $(`<button class="primary">${icon('plus')} پیمانکار جدید</button>`);
      bar.append(edit, add);
      const open = r => dialog('پیمانکار', [{ key: 'name', label: 'نام *', value: r ? r.name : '' },
        { key: 'workshop_label', label: 'عنوان کارگاه', value: r ? r.label || '' : '', hint: 'همان مقدار ستون «کارگاه» در بانک اطلاعات پرسنل؛ مثلاً «سبد باف»' },
        { key: 'role', label: 'نقش / کار', value: r ? r.role || '' : '' }, { key: 'notes', label: 'توضیحات', type: 'textarea', value: r ? r.notes || '' : '' },
        { key: 'active', type: 'check', text: 'فعال', value: r ? r.active : true }],
        async v => { await api('contractor_save', { ...v, id: r ? r.id : null, active: v.active ? 'True' : 'False' }); toast('ذخیره شد ✓'); load(); });
      const tb = table([{ key: 'name', title: 'نام' }, { key: 'label', title: 'عنوان کارگاه' }, { key: 'role', title: 'نقش' },
        { key: 'people', title: 'پرسنل فعال', kind: 'num' }, { key: 'active', title: 'فعال', kind: 'bool' }, { key: 'notes', title: 'توضیحات' }], { onOpen: open, plus: () => open(null) });
      const c = card(); c.append(tb); pg.append(bar, c);
      add.onclick = () => open(null);
      edit.onclick = () => tb.current() ? open(tb.current()) : toast('یک پیمانکار را انتخاب کنید');
      const load = async () => { const rows = await api('contractors'); if (live(t)) { tb.set(rows); BOOT.contractors = rows.map(r => ({ id: r.id, name: r.name })); } };
      load();
    } },
  prices: {
    title: 'قیمت‌ها', sub: 'قیمت هر کار برای هر بازه؛ تولید هر روز با قیمت همان روز حساب می‌شود',
    build(pg, t) {
      const bar = $(`<div class="bar"><span>قیمت‌ها در تاریخ:</span><input id="on" size="11" placeholder="۱۴۰۵/۰۹/۱۷" data-date></div>`);
      const chg = $(`<button class="primary">${icon('pencil')} تغییر قیمت</button>`); bar.append($(`<span class="grow"></span>`), chg); let all = [];
      chg.onclick = () => all.length && priceDialog(tb.current() ? tb.current().id : null, all, load);
      const on = bar.querySelector('#on');
      const tb = table([{ key: 'group', title: 'گروه' }, { key: 'item', title: 'کار' }, { key: 'price', title: 'قیمت (ریال)', kind: 'money' },
        { key: 'basis', title: 'واحد قیمت' }, { key: 'since', title: 'از تاریخ', kind: 'date' }],
        { empty: ['tag-off', 'کاری برای قیمت‌گذاری نیست', ''], plus: () => chg.onclick(),
          onPick: r => c2.show(r.id) });
      const c1 = card(), c2 = rateHistory('price', 'سابقه قیمت کار انتخاب‌شده', () => load());
      c1.style.flex = '3'; c2.style.flex = '2';
      c1.append(tb);
      const sc = card('سرویس ایاب‌وذهاب (خوشرو)'); sc.style.flex = 'none';
      const sp = $(`<input style="width:160px">`), spSave = $(`<button class="primary">${icon('content-save')} ذخیره</button>`);
      const sr = $(`<label class="row">قیمت هر سرویس (ریال) </label>`); sr.append(sp, spSave);
      sc.append(sr, $(`<span class="muted">هر ۵ نفر حاضر در روز = ۱ سرویس؛ اضافه بر مضرب ۵ هم ۱ سرویس (۶ نفر = ۲ سرویس).</span>`));
      sp.oninput = () => { const v = en(sp.value).replace(/\D/g, ''); sp.value = v ? num(v) : ''; };
      spSave.onclick = async () => { await api('settings_save', { service_price: en(sp.value).replace(/\D/g, '') }); toast('ذخیره شد ✓'); };
      api('settings').then(d => { if (live(t)) sp.value = num(d.service_price); });
      const w1 = $(`<div class="col"></div>`); w1.append(bar, c1, c2, sc);
      pg.append(tabs([['قیمت کارها', w1], ['حقوق پایه محمودیان', basePay(t)]]));
      const load = async () => {
        on.classList.remove('bad');
        try { const d = await api('prices', { on: en(on.value) || null }); if (!live(t)) return; on.value = fa(d.on); all = d.rows; tb.set(d.rows.map(r => ({ ...r, _color: r.price == null ? 'muted' : null }))); }
        catch { on.classList.add('bad'); }
      };
      on.addEventListener('change', load); load();
    } },
  payroll: {
    title: 'کارکرد و حقوق', sub: 'همه پول‌ها اینجاست: حقوق پرسنل، کارکرد خوشرو و دورقی، مبلغ تولید پرسنل',
    async build(pg, t) {
      const d0 = await api('payroll');
      if (!live(t)) return;
      const mp = monthPicker(d0.month, () => load());
      const bar = $(`<div class="bar"><span>ماه:</span></div>`); bar.append(mp, $(`<span class="grow"></span>`));
      const pdfP = $(`<button>${icon('file-pdf-box')} PDF</button>`), prtP = $(`<button>${icon('printer')} چاپ</button>`); bar.append(viewBtn(pdfP), pdfP, prtP);
      const note = $(`<p class="muted note">فقط پرسنل محمودیان · ساعت نهایی = (روز حضور − روز کنتراتی) × ۱۰ − کسورات + اضافه‌کار · حقوق نهایی = ساعت نهایی × مزد روزانه ÷ ۱۰ + کنتراتی + پاداش ·
        خالص پرداختی = حقوق نهایی − مساعده‌های همان ماه − بدهی ماه قبل · خالص منفی، بدهی ماه بعد می‌شود · ماه‌های بعد از آخرین فایل «کارکرد» را برنامه حساب می‌کند؛
        روز کنتراتی، کسورات، اضافه‌کار و پاداش (ریال) را با دوبار کلیک در جدول تایپ کنید · در ماه‌هایی که از فایل آمده‌اند مزد روزانه، روز حضور و کنتراتی هم تایپ می‌شود و فقط حقوق همان نفر به اندازه همان تغییر عوض می‌شود</p>`);
      const imported = r => r.source === 'import';  // a month from a «کارکرد» file is not counted from حضور and تولید: its counts are typed
      const staff = table([{ key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام' }, { key: 'job', title: 'سمت' },
        { key: 'daily_wage', title: 'مزد روزانه', kind: 'money', edit: imported }, { key: 'attendance_days', title: 'روز حضور', kind: 'num', total: 1, edit: imported },
        { key: 'contract_days', title: 'روز کنتراتی', kind: 'num', total: 1, edit: 1 }, { key: 'wage_days', title: 'روز مزد', kind: 'num', total: 1 },
        { key: 'hourly_deduction_h', title: 'کسر ساعتی', kind: 'num', edit: 1 }, { key: 'incentive_ot_h', title: 'اضافه‌کار تشویقی', kind: 'num', edit: 1 },
        { key: 'hourly_ot_h', title: 'اضافه‌کار ساعتی', kind: 'num', edit: 1 }, { key: 'final_hours', title: 'ساعت نهایی', kind: 'num', total: 1 },
        { key: 'piecework_amount', title: 'کنتراتی', kind: 'money', total: 1, edit: imported }, { key: 'bonus', title: 'پاداش (ریال)', kind: 'money', total: 1, edit: 1 },
        { key: 'final_pay', title: 'حقوق نهایی', kind: 'money', total: 1 },
        { key: 'advance', title: 'مساعده ماه', kind: 'money', total: 1 }, { key: 'debt', title: 'بدهی ماه قبل', kind: 'money', total: 1 },
        { key: 'net_pay', title: 'خالص پرداختی', kind: 'money', total: 1 }],
        { empty: ['cash-multiple', 'حضور یا تولیدی برای این ماه ثبت نشده', ''], title: 'کارکرد و حقوق',
          onEdit: (r, k, v) => api('set_payroll_input', { employee_id: r.employee_id, month: mp.value(), key: k, value: v }) });
      const attWarn = $(`<p class="note" style="color: var(--warn)" hidden></p>`), dwWarn = $(`<p class="note" style="color: var(--warn)" hidden></p>`);
      const sw = $(`<div class="col"></div>`); sw.append(note, attWarn, dwWarn, staff);
      const contractor = () => {
        const w = $(`<div class="col"></div>`);
        w.sum = table([{ key: 'label', title: '' }], { search: false });
        w.det = table([{ key: 'item', title: 'کار' }, { key: 'quantity', title: 'تعداد', kind: 'num', total: 1 }, { key: 'meters', title: 'متراژ', kind: 'num', total: 1 },
          { key: 'unit_price', title: 'قیمت واحد', kind: 'money' }, { key: 'basis', title: 'مبنا' }, { key: 'piece_price', title: 'قیمت هر عدد', kind: 'money' },
          { key: 'amount', title: 'مبلغ (ریال)', kind: 'money', total: 1 }], { search: false, empty: ['cash-remove', 'در این ماه کاری ثبت نشده', ''] });
        w.head = $(`<p class="muted"></p>`);
        w.append(w.sum, w.head, w.det);
        return w;
      };
      const kb = contractor(), kc = contractor();
      const piece = table([{ key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام و نام خانوادگی' },
        { key: 'rebar_cut', title: 'برش', kind: 'money', total: 1 }, { key: 'stirrup', title: 'خاموت', kind: 'money', total: 1 },
        { key: 'box_weld', title: 'فول جوش', kind: 'money', total: 1 }, { key: 'box_assembly', title: 'مونتاژ', kind: 'money', total: 1 },
        { key: 'total', title: 'جمع کل (ریال)', kind: 'money', total: 1 }], { empty: ['hammer-wrench', 'تولیدی در این ماه ثبت نشده', ''], title: 'مبلغ تولید پرسنل' });
      const tb = tabs([['حقوق پرسنل', sw], ['کارکرد ' + d0.basket.name, kb], ['کارکرد ' + d0.concrete.name, kc], ['مبلغ تولید پرسنل', piece]]);
      const c = card(); c.append(tb); pg.append(bar, c);
      const fill = (w, x, name, ym) => {
        const cols = [{ key: 'label', title: '' }, ...x.summary.months.map((m, i) => ({ key: 'm' + i, title: MONTHS[m - 1], kind: 'num' })), { key: 'total', title: 'جمع کل', kind: 'num' }];
        const s2 = table(cols, { search: false, empty: ['clipboard-text-off', 'گزارشی در این سال نیست', ''], title: 'کارکرد ' + name });
        s2.set(x.summary.rows.map(r => ({ ...r, _color: r._accent ? 'accent' : null })));
        w.sum.replaceWith(s2); w.sum = s2;
        w.head.textContent = `ریز ${monthName(ym)}: کار × قیمت همان روز = مبلغ`;
        w.det.set(x.detail);
      };
      const show = (d) => {
        staff.set(d.staff);
        const short = d.staff.filter(r => r.att_short).map(r => r.name);
        attWarn.hidden = !short.length;
        attWarn.textContent = `حضور ناقص: روز کنتراتی این افراد از روز حضورشان بیشتر است؛ حضورشان را در «حضور و غیاب» کامل کنید: ${short.join('، ')}`;
        const dw = d.staff.filter(r => r.dw_no_att).map(r => `${r.name} (${fa(r.dw_no_att)} روز)`);
        dwWarn.hidden = !dw.length;
        dwWarn.textContent = `«روز مزد» بیشتر از حضور: این افراد در «تولید پرسنل» روز مزد خورده‌اند ولی آن روز در «حضور و غیاب» حاضر نیستند (مزدش حساب شده)؛ حضورشان را کامل کنید: ${dw.join('، ')}`;
        fill(kb, d.basket, d.basket.name, d.month); fill(kc, d.concrete, d.concrete.name, d.month);
        piece.set(d.piece);
      };
      const load = async () => { const d = await api('payroll', { month: mp.value() }); if (live(t)) show(d); };
      pdfP.onclick = () => printPdf(`کارکرد و حقوق ${monthName(mp.value())}`, true, gridHtml(`کارکرد و حقوق پرسنل – ${monthName(mp.value())}`, staff.cols, staff.rows()));
      prtP.onclick = () => toPrinter(pdfP);
      show(d0);
    } },
  payday: {
    title: 'روز پرداخت', sub: 'پرسنل محمودیان · پرداخت = جمع حقوق نهایی ماه‌ها − مساعده‌های همان ماه‌ها − بدهی قبلی · منفی یعنی بدهی به ما',
    async build(pg, t) {
      const d0 = await api('pay_day');
      if (!live(t)) return;
      const a = monthPicker(d0.from, () => load()), b = monthPicker(d0.to, () => load());
      const bar = $(`<div class="bar"><span>از ماه:</span></div>`); bar.append(a, $(`<span>تا ماه:</span>`), b);
      const k1 = stat('جمع پرداختی', 'ریال – به پرسنل'), k2 = stat('جمع بدهی به ما', 'ریال – پرداختی منفی'), k3 = stat('تعداد نفرات', 'نفر');
      const ks = $(`<div class="stats"></div>`); ks.append(k1, k2, k3);
      const pdfD = $(`<button>${icon('file-pdf-box')} PDF</button>`), prtD = $(`<button>${icon('printer')} چاپ</button>`); bar.append($(`<span class="grow"></span>`), viewBtn(pdfD), pdfD, prtD);
      let last = null;
      pdfD.onclick = () => last && printPdf(last.title, true, gridHtml(last.title, last.cols, last.rows));
      prtD.onclick = () => toPrinter(pdfD);
      const c = card(); pg.append(bar, ks, c);
      const load = async () => {
        const d = await api('pay_day', { from: a.value(), to: b.value() });
        if (!live(t)) return;
        const r = d.result;
        const cols = [{ key: 'name', title: 'نام و نام خانوادگی' }, { key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'daily_wage', title: 'مزد روزانه', kind: 'money' },
          ...r.months.map((m, i) => ({ key: 'm' + i, title: 'حقوق نهایی ' + MONTHS[m[1] - 1], kind: 'money', total: 1 })),
          { key: 'advance', title: 'مساعده', kind: 'money', total: 1 }, { key: 'debt', title: 'بدهی قبلی', kind: 'money', total: 1 },
          { key: 'pay', title: 'پرداخت (ریال)', kind: 'money', total: 1 }, { key: 'owed', title: 'بدهی به ما', kind: 'money', total: 1 },
          { key: 'card_no', title: 'شماره کارت', kind: 'nid' }, { key: 'iban', title: 'شماره شبا', kind: 'nid' }];
        const [f, to] = [d.from, d.to];
        const span = MONTHS[f.split('/')[1] - 1] + (f === to ? '' : ' تا ' + MONTHS[to.split('/')[1] - 1]);
        const tb = table(cols, { empty: ['cash-remove', 'حقوقی برای این ماه‌ها ثبت نشده', 'فایل «کارکرد» ماه را وارد کنید'], title: `پرداخت حقوق ${span} ${to.split('/')[0]}` });
        tb.set(r.rows); last = { title: `پرداخت حقوق ${span} ${fa(to.split('/')[0])}`, cols, rows: r.rows };
        c.innerHTML = ''; c.append(tb);
        k1.set(r.rows.reduce((s, x) => s + x.pay, 0)); k2.set(r.rows.reduce((s, x) => s + x.owed, 0)); k3.set(r.rows.length);
      };
      load();
    } },
  advances: {
    title: 'مساعده', sub: 'پیش‌پرداخت حقوق؛ از حقوق همان ماه کسر می‌شود · تاریخ، مبلغ، حساب، رسید و توضیحات هر ردیف را می‌شود ویرایش کرد',
    async build(pg, t) {
      let d = await api('advances');
      if (!live(t)) return;
      const mp = monthPicker(d.month, () => load());
      const bar = $(`<div class="bar"><span>ماه:</span></div>`); bar.append(mp, $(`<span class="grow"></span>`));
      const add = $(`<button class="primary">ثبت مساعده</button>`), refresh = $(`<button>${icon('refresh')} بروزرسانی</button>`); bar.append(refresh, add);
      const k = [stat('جمع مساعده ماه', 'ریال'), stat('تعداد نفرات', 'نفر که مساعده گرفته‌اند'), stat('تعداد پرداخت', 'پرداخت در این ماه'), stat('بدهی همه به ما', 'مساعده کسرنشده + بدهی منتقل‌شده')];
      const ks = $(`<div class="stats"></div>`); ks.append(...k);
      const month = table([{ key: 'date', title: 'تاریخ', kind: 'date', edit: 1 }, { key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام' },
        { key: 'job', title: 'سمت' }, { key: 'amount', title: 'مبلغ (ریال)', kind: 'money', total: 1, edit: 1 }, { key: 'status', title: 'وضعیت' },
        { key: 'account', title: 'حساب / کارت', edit: 1 }, { key: 'receipt', title: 'رسید', edit: 1 }, { key: 'receipts', title: 'فایل رسید', kind: 'num' }, { key: 'notes', title: 'توضیحات', edit: 1 }],
        { onEdit: (r, key, v) => api('adv_save', { id: r.id, key, text: v }).then(x => { setTimeout(load, 0); return x; }), onOpen: r => receiptsDialog('advance', r.id, `${r.name} – ${num(r.amount)} ریال`, load), empty: ['cash-remove', 'مساعده‌ای در این ماه ثبت نشده', 'از «ثبت مساعده» یا ورود فایل مالی.xlsx'], title: 'مساعده',
          add: { fields: { date: { type: 'date', value: BOOT.todayJ, keep: 1 }, name: { type: 'select', options: () => d.people.map(p => [`${p.name} – ${fa(p.national_id)}`, p.id]) },
            amount: { type: 'money' }, account: { type: 'text' }, notes: { type: 'text' } },
            save: async v => {
              if (!v.name) { toast('پرسنل را انتخاب کنید'); throw 0; }
              await api('save_advance', { date: v.date, employee_id: v.name, amount: v.amount, account: v.account, notes: v.notes });
              toast('مساعده ثبت شد ✓'); load();
            } } });
      const tick = $(`<button class="primary">کسر شد ✓</button>`), untick = $(`<button>کسر نشده</button>`);
      const rcpt = $(`<button>${icon('paperclip')} رسیدها</button>`);
      rcpt.onclick = () => { const r = month.current(); if (!r) return toast('یک مساعده را انتخاب کنید'); receiptsDialog('advance', r.id, `${r.name} – ${num(r.amount)} ریال`, load); };
      const mb = $(`<div class="bar"><span class="muted grow">«کسر از حقوق»: با حقوق همان ماه در برنامه کم می‌شود · «کسر شد ✓»: جای دیگر تسویه شده و دیگر هیچ‌جا کم نمی‌شود</span></div>`);
      const delA = $(`<button class="danger">${icon('delete')} حذف</button>`), who = $(`<button>${icon('account-group')} تغییر نفر</button>`);
      who.onclick = async () => {
        const r = month.current(); if (!r) return toast('یک مساعده را انتخاب کنید');
        const all = await api('employees', {});
        dialog(`${num(r.amount)} ریال (${fa(r.date)}) برای`, [{ key: 'e', label: 'پرسنل', type: 'select', options: all.map(p => [`${p.name} – ${fa(p.national_id)}`, p.id]), value: (all.find(p => p.national_id === r.national_id) || {}).id }],
          async v => { await api('adv_save', { id: r.id, key: 'employee_id', text: v.e }); toast('ذخیره شد ✓'); load(); });
      };
      mb.append(delA, who, rcpt, untick, tick);
      const mt = $(`<div class="col"></div>`); mt.append(mb, month);
      const owe = table([{ key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام' }, { key: 'job', title: 'سمت' },
        { key: 'owed', title: 'بدهی به ما (ریال)', kind: 'money', total: 1 }, { key: 'open_count', title: 'تعداد مساعده باز', kind: 'num', total: 1 },
        { key: 'open_amount', title: 'مساعده کسرنشده', kind: 'money', total: 1 }, { key: 'total', title: 'جمع همه مساعده‌ها', kind: 'money', total: 1 },
        { key: 'last', title: 'آخرین مساعده', kind: 'date' }], { empty: ['cash-check', 'مساعده‌ای ثبت نشده', ''], title: 'بدهی هر نفر' });
      const settle = $(`<button class="primary">همه مساعده‌های باز این نفر کسر شد ✓</button>`);
      const ob = $(`<div class="bar"><span class="muted grow">هر نفر یک ردیف · «بدهی به ما» = مساعده‌های کسرنشده + بدهی‌ای که از حقوق ماه‌های قبل منتقل شده</span></div>`); ob.append(settle);
      const ot = $(`<div class="col"></div>`); ot.append(ob, owe);
      const c = card(); c.append(tabs([['مساعده‌های ماه', mt], ['بدهی هر نفر', ot]])); pg.append(bar, ks, c);
      const show = () => {
        month.set(d.rows); owe.set(d.balances);
        k[0].set(d.rows.reduce((s, r) => s + r.amount, 0)); k[1].set(new Set(d.rows.map(r => r.national_id)).size); k[2].set(d.rows.length);
        k[3].set(d.balances.reduce((s, r) => s + r.owed, 0));
      };
      const load = async () => { const x = await api('advances', { month: mp.value() }); if (live(t)) { d = x; show(); } };
      const mark = async (on) => { const r = month.current(); if (!r) return toast('یک مساعده را انتخاب کنید'); await api('set_deducted', { ids: [r.id], deducted: on ? 'True' : 'False' }); toast('ثبت شد ✓'); load(); };
      tick.onclick = () => mark(true); untick.onclick = () => mark(false);
      refresh.onclick = async () => { await load(); toast('بروز شد ✓'); };
      delA.onclick = async () => {
        const r = month.current(); if (!r) return toast('یک مساعده را انتخاب کنید');
        if (!await confirmBox(`مساعده ${num(r.amount)} ریال ${r.name} (${fa(r.date)}) و رسیدهایش حذف شود؟`)) return;
        await api('adv_delete', { id: r.id }); toast('حذف شد'); load();
      };
      settle.onclick = async () => {
        const r = owe.current();
        if (!r) return toast('یک نفر را انتخاب کنید');
        if (!r.open_ids.length) return toast('این نفر مساعده باز ندارد' + (r.owed ? '؛ بدهی او از حقوق ماه‌های قبل است و با حقوق بعدی کسر می‌شود' : ''));
        if (!await confirmBox(`${fa(r.open_ids.length)} مساعده باز ${r.name} به مبلغ ${num(r.open_amount)} ریال «کسر شد» علامت بخورد؟`)) return;
        await api('set_deducted', { ids: r.open_ids, deducted: 'True' }); toast('کسر شد ✓'); load();
      };
      add.onclick = () => dialog('ثبت مساعده', [{ key: 'date', label: 'تاریخ', type: 'date', value: BOOT.todayJ },
        { key: 'employee_id', label: 'پرسنل', type: 'select', options: d.people.map(p => [`${p.name} – ${fa(p.national_id)}`, p.id]) },
        { key: 'amount', label: 'مبلغ (ریال)', type: 'money' }, { key: 'account', label: 'کارت / حساب / شبا' }, { key: 'notes', label: 'توضیحات' }],
        async v => { await api('save_advance', v); toast('مساعده ثبت شد ✓'); load(); });
      show();
    } },
  finance: {
    title: 'هزینه و درآمد', sub: 'هزینه‌های کارت و مالیاتی و ورودی‌ها؛ روی هر ردیف دوبار کلیک کنید تا ویرایش شود',
    async build(pg, t) {
      let d = await api('fin_month', { month: BOOT.month });
      if (!live(t)) return;
      const mp = monthPicker(d.month, () => load());
      const bar = $(`<div class="bar"><span>ماه:</span></div>`);
      const imp = $(`<button>${icon('database-import')} ورود از اکسل مالی</button>`), rc = $(`<button>${icon('paperclip')} رسیدها</button>`);
      const del = $(`<button class="danger">${icon('delete')} حذف</button>`);
      bar.append(mp, $(`<span class="grow"></span>`), imp, rc, del);
      const k = [stat('هزینه این ماه', 'ریال'), stat('درآمد این ماه', 'ریال'), stat('جمع همه هزینه‌ها', 'ریال'), stat('مانده', 'جمع درآمد − جمع هزینه')];
      const ks = $(`<div class="stats"></div>`); ks.append(...k);
      const expCols = [{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'ledger_title', title: 'دفتر' }, { key: 'category', title: 'نوع هزینه' },
        { key: 'title', title: 'بابت' }, { key: 'person', title: 'نام' }, { key: 'account', title: 'کارت / حساب' }, { key: 'amount', title: 'مبلغ (ریال)', kind: 'money', total: 1 },
        { key: 'receipts', title: 'رسید', kind: 'num' }, { key: 'notes', title: 'توضیحات' }];
      const exp = table(expCols, { title: 'هزینه‌ها', empty: ['cash-remove', 'هزینه‌ای در این ماه نیست', ''],
        onOpen: r => editExp(r),
        add: { fields: { date: { type: 'date', value: BOOT.todayJ, keep: 1 }, ledger_title: { type: 'select', options: () => d.ledgers, value: 'card', keep: 1 },
            category: { type: 'text', list: () => d.categories, keep: 1 }, title: { type: 'text' }, person: { type: 'text', keep: 1 }, account: { type: 'text', keep: 1 }, amount: { type: 'money' }, notes: { type: 'text' } },
          save: async v => { await api('fin_save', { owner: 'expense', ...v, ledger: v.ledger_title || 'card' }); toast('هزینه ثبت شد ✓'); load(); } } });
      const inc = table([{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'kind', title: 'نوع' }, { key: 'payer', title: 'از طرف' },
        { key: 'amount', title: 'مبلغ دریافتی (ریال)', kind: 'money', total: 1 }, { key: 'receipts', title: 'رسید', kind: 'num' }, { key: 'notes', title: 'توضیحات' }],
        { title: 'درآمد', empty: ['cash-remove', 'ورودی‌ای در این ماه نیست', ''], onOpen: r => editInc(r),
          add: { fields: { date: { type: 'date', value: BOOT.todayJ, keep: 1 }, kind: { type: 'text', value: 'ورود', keep: 1 }, payer: { type: 'text', keep: 1 }, amount: { type: 'money' }, notes: { type: 'text' } },
            save: async v => { await api('fin_save', { owner: 'income', ...v }); toast('درآمد ثبت شد ✓'); load(); } } });
      const sum = table([{ key: 'category', title: 'نوع هزینه' }, { key: 'month', title: 'این ماه (ریال)', kind: 'money', total: 1 },
        { key: 'total', title: 'از ابتدا (ریال)', kind: 'money', total: 1 }, { key: 'n', title: 'تعداد', kind: 'num', total: 1 }], { title: 'هزینه بر اساس نوع', search: false });
      const tb = tabs([['هزینه‌ها', exp], ['درآمد (ورودی)', inc], ['خلاصه بر اساس نوع هزینه', sum]]);
      const c = card(); c.append(tb); pg.append(bar, ks, c);
      const show = () => {
        exp.set(d.expenses); inc.set(d.incomes); sum.set(d.summary.by_category);
        k[0].set(d.expenses.reduce((a, r) => a + r.amount, 0)); k[1].set(d.incomes.reduce((a, r) => a + r.amount, 0));
        k[2].set(d.summary.expense_all); k[3].set(d.summary.income_all - d.summary.expense_all);
      };
      const load = async () => { const x = await api('fin_month', { month: mp.value() }); if (live(t)) { d = x; show(); } };
      const editExp = r => dialog('ویرایش هزینه', [{ key: 'date', label: 'تاریخ', type: 'date', value: r.date }, { key: 'ledger', label: 'دفتر', type: 'select', options: d.ledgers, value: r.ledger },
        { key: 'category', label: 'نوع هزینه', value: r.category, list: d.categories }, { key: 'title', label: 'بابت', value: r.title }, { key: 'person', label: 'نام', value: r.person },
        { key: 'account', label: 'کارت / حساب', value: r.account }, { key: 'qty', label: 'تعداد', value: r.qty }, { key: 'unit', label: 'واحد', value: r.unit },
        { key: 'unit_price', label: 'مبلغ واحد', type: 'money', value: r.unit_price }, { key: 'amount', label: 'مبلغ (ریال)', type: 'money', value: r.amount }, { key: 'notes', label: 'توضیحات', value: r.notes }],
        async v => { await api('fin_save', { owner: 'expense', id: r.id, ...v }); toast('ذخیره شد ✓'); load(); },
        { note: r.receipt_ref ? 'رسید در فایل اکسل: ' + r.receipt_ref : null });
      const editInc = r => dialog('ویرایش درآمد', [{ key: 'date', label: 'تاریخ', type: 'date', value: r.date }, { key: 'kind', label: 'نوع', value: r.kind },
        { key: 'payer', label: 'از طرف', value: r.payer }, { key: 'amount', label: 'مبلغ (ریال)', type: 'money', value: r.amount }, { key: 'notes', label: 'توضیحات', value: r.notes }],
        async v => { await api('fin_save', { owner: 'income', id: r.id, ...v }); toast('ذخیره شد ✓'); load(); });
      const pick = () => {
        const i = tb.index(), r = i === 0 ? exp.current() : i === 1 ? inc.current() : null;
        if (!r) toast(i === 2 ? 'در تب هزینه‌ها یا درآمد یک ردیف را انتخاب کنید' : 'یک ردیف را انتخاب کنید');
        return r && { owner: i === 0 ? 'expense' : 'income', r };
      };
      rc.onclick = () => { const p = pick(); p && receiptsDialog(p.owner, p.r.id, `${p.r.title || p.r.kind || ''} – ${num(p.r.amount)} ریال`, load); };
      del.onclick = async () => {
        const p = pick(); if (!p) return;
        if (!await confirmBox(`این ردیف (${num(p.r.amount)} ریال) و رسیدهایش حذف شود؟`)) return;
        await api('fin_delete', { owner: p.owner, id: p.r.id }); toast('حذف شد ✓'); load();
      };
      imp.onclick = async () => {
        const r = await api('fin_import'); if (!r) return;
        toast(`${fa(r.expenses)} هزینه و ${fa(r.incomes)} درآمد وارد شد` + (r.files ? ` · ${fa(r.files)} فایل رسید` : '') + (r.skipped ? ` · ${fa(r.skipped)} ردیف تکراری رد شد` : '') + (r.error_count ? ` · ${fa(r.error_count)} خطا` : ''), 6000);
        load();
      };
      show();
    } },
  production: {
    title: 'تولید پیمانکاری', sub: 'روی خانه کلیک کنید و عدد را بنویسید؛ Enter ذخیره می‌کند و به خانه بعدی همان ردیف می‌رود، جهت‌ها ذخیره و جابه‌جا می‌کنند · + گزارش جدید · مبلغ در «کارکرد و حقوق»',
    async build(pg, t) {
      const mp = monthPicker(BOOT.month, () => load());
      const bar = $(`<div class="bar"><span>ماه:</span></div>`), edit = $(`<button>${icon('pencil')} ویرایش</button>`), add = $(`<button class="primary">${icon('plus')} گزارش جدید</button>`);
      const fill = $(`<button title="روزهایی که تعداد نفر ندارند از حاضرین همان پیمانکار در حضور غیاب پر می‌شوند؛ عددهای دستی دست نمی‌خورند">${icon('calendar-check')} تعداد نفر از حضور غیاب</button>`);
      const del = $(`<button class="danger">${icon('delete')} حذف</button>`);
      bar.append(mp, $(`<span class="grow"></span>`), fill, del, edit, add);
      const c = card(); pg.append(bar, c);
      let d, tb = {}, tabsEl;
      const kindNow = () => tabsEl.index() === 0 ? 'basket' : 'concrete';
      const make = kind => {
        const cols = [{ key: 'date', title: 'تاریخ', kind: 'date' }, { key: 'headcount', title: 'تعداد نفر', kind: 'num', total: 1, edit: 1 }];
        if (kind === 'basket') cols.push({ key: 'transport', title: 'تعداد سرویس', kind: 'num', total: 1, edit: 1 });
        cols.push(...d[kind].items.map(w => ({ key: 'q_' + w.code, title: shortTitle(w), kind: 'num', total: 1, edit: 1 })), { key: 'notes', title: 'توضیحات', edit: 1 });
        return table(cols, { title: kind === 'basket' ? 'سبد بافی' : 'بتن ریزی', empty: ['clipboard-text-off', 'گزارشی در این ماه نیست', '«گزارش جدید» بزنید یا از اکسل وارد کنید'],
          onEdit: (r, k, v) => api('report_cell', { kind, contractor_id: d[kind].contractor_id, id: r.id, date: r.iso, key: k, text: v }),
          onOpen: r => reportDialog(r.id, r.contractor_id, r.date, kind, load), plus: () => reportDialog(null, d[kind].contractor_id, BOOT.todayJ, kind, load) });
      };
      const load = async () => {
        const x = await api('production_month', { month: mp.value() });
        if (!live(t)) return;
        d = x;
        if (!tabsEl) { tb.basket = make('basket'); tb.concrete = make('concrete'); tabsEl = tabs([['سبد بافی – خوشرو', tb.basket], ['بتن ریزی – دورقی', tb.concrete]]); c.append(tabsEl); }
        for (const k of ['basket', 'concrete']) tb[k].set(d[k].rows.map(r => ({ ...r, iso: r.date, date: r.dateJ })));
      };
      add.onclick = () => reportDialog(null, d[kindNow()].contractor_id, BOOT.todayJ, kindNow(), load);
      fill.onclick = async () => {
        const n = await api('production_fill_headcount', { month: mp.value() });
        toast(n ? `تعداد نفر ${fa(n)} روز از حضور غیاب پر شد ✓` : 'روز خالی‌ای با حضور ثبت‌شده نبود');
        load();
      };
      edit.onclick = () => { const r = tb[kindNow()].current(); if (!r) return toast('یک روز را انتخاب کنید'); reportDialog(r.id, r.contractor_id, r.date, kindNow(), load); };
      del.onclick = async () => {
        const r = tb[kindNow()].current(); if (!r || !r.id) return toast('روزی را که گزارش دارد انتخاب کنید');
        if (!await confirmBox(fa(`گزارش ${r.date} (${kindNow() === 'basket' ? 'سبد بافی' : 'بتن ریزی'}) با همه عددهایش حذف شود؟`))) return;
        await api('report_delete', { id: r.id }); toast('گزارش حذف شد ✓ (دکمه «برگرداندن» بالای صفحه برش می‌گرداند)'); load();
      };
      load();
    } },
  piecework: {
    title: 'تولید پرسنل', sub: 'ردیف آخر: بخشی از نام را بنویسید و ← بزنید، تاریخ (↑↓ روز بعد/قبل)، Enter یا ← خانه بعدی، + (یا Enter در خانه آخر) ثبت می‌کند · خانه‌های قبلی: کلیک و عدد · «تکی» = آن روز تنها کار کرده و پولش فقط مال خودش است · گروه (برش): یک ردیف از آن روز را انتخاب کنید، «گروه‌بندی» را بزنید و کسانی که با هم کار کرده‌اند را تیک بزنید؛ پول هر گروه فقط بین خودشان تقسیم می‌شود، بقیه با هم حساب می‌شوند · «روز مزد» = آن روز روزمزد هم حساب می‌شود؛ هم پول کارمزدی را می‌گیرد هم مزد روزانه آن روز را',
    async build(pg, t) {
      const mp = monthPicker(BOOT.month, () => load());
      const bar = $(`<div class="bar"><span>ماه:</span></div>`), form = $(`<button>${icon('form-select')} فرم کامل</button>`), add = $(`<button class="primary">${icon('plus')} ردیف جدید</button>`);
      const together = $(`<button>${icon('account-group')} گروه‌بندی</button>`);
      const mv = $(`<button>${icon('calendar-month')} تغییر تاریخ / نفر</button>`);
      mv.onclick = async () => {
        const sh = sheets[tabsEl.index()], r = tbs[tabsEl.index()].current();
        if (sh.title === 'کل') return toast('یکی از برگه‌های برش، خاموت، فول جوش یا مونتاژ را انتخاب کنید');
        if (!r) return toast('یک ردیف را انتخاب کنید');
        const all = await api('employees', { workshop: 'محمودیان' });
        dialog(`${sh.title} – ${r.name} – ${fa(r.date)}`, [{ key: 'to', label: 'تاریخ', type: 'date', value: r.date }, { key: 'to_employee', label: 'پرسنل', type: 'select', options: all.map(e => [`${e.name} – ${fa(e.national_id)}`, e.id]), value: r.employee_id }],
          async v => { await api('piece_move', { date: r.date, employee_id: r.employee_id, group: sh.group, ...v }); toast('منتقل شد ✓'); load(); });
      };
      const delRow = $(`<button class="danger">${icon('delete')} حذف ردیف</button>`), delDay = $(`<button class="danger">${icon('delete')} حذف روز</button>`);
      bar.append(mp, $(`<span class="grow"></span>`), together, mv, delRow, delDay, form, add);
      const c = card(); pg.append(bar, c);
      let sheets, tbs = [], tabsEl, lastDay = BOOT.todayJ, people = await api('employees', { active: 1, workshop: 'محمودیان' });
      const load = async () => {
        const x = await api('piece_month', { month: mp.value() });
        if (!live(t)) return;
        sheets = x;
        if (!tabsEl) {
          tbs = sheets.map(sh => sh.title === 'کل'
            ? table([{ key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'name', title: 'نام و نام خانوادگی' },
                ...[['برش', 'rebar_cut'], ['خاموت', 'stirrup'], ['فول جوش', 'box_weld'], ['مونتاژ', 'box_assembly']].map(([tt, g]) => ({ key: 'q_' + g, title: tt, kind: 'num', total: 1 }))],
                { title: 'کل', empty: ['hammer-wrench', 'تولیدی در این ماه ثبت نشده', '«ردیف جدید» بزنید'], plus: () => form.onclick() })
            : table([{ key: 'name', title: 'نام و نام خانوادگی' }, { key: 'national_id', title: 'کد ملی', kind: 'nid' }, { key: 'date', title: 'تاریخ', kind: 'date' },
                ...sh.items.map(w => ({ key: 'q_' + w.code, title: shortTitle(w), kind: 'num', total: 1, edit: 1 })), { key: 'notes', title: 'توضیحات', edit: 1 },
                ...(sh.group === 'rebar_cut' ? [{ key: 'mates', title: 'با هم کار کرد با' }] : []),
                { key: 'solo', title: 'تکی', kind: 'tick', edit: 1 }, { key: 'day_wage', title: 'روز مزد', kind: 'tick', edit: 1 }],
                { title: sh.title, empty: ['hammer-wrench', 'تولیدی در این ماه ثبت نشده', '«ردیف جدید» بزنید'],
                  // «تکی»: he worked alone that day: paid his own quantity only (برش: not pooled with that day's crew)
                  // «روز مزد»: that day is also paid as a day-wage day in کارکرد و حقوق; piece money stays. The two ticks are independent.
                  onEdit: (r, k, v) => k === 'solo' || k === 'day_wage' ? api('piece_flag', { date: r.date, employee_id: r.employee_id, group: sh.group, flag: k, on: v ? '1' : '' }).then(() => (load(), { [k]: !!v })) : api('piece_cell', { date: r.date, employee_id: r.employee_id, key: k, text: v, notes: r.notes,
                    q: Object.fromEntries(Object.entries(r).filter(([kk]) => kk.startsWith('q_'))) }),
                  onOpen: r => pieceDialog(r.employee_id, r.date, load),
                  add: { fields: { name: { type: 'select', options: () => people.map(e => [`${e.name} – ${fa(e.national_id)}`, e.id]) },
                      date: { type: 'date', value: lastDay, keep: 1 }, ...Object.fromEntries(sh.items.map(w => ['q_' + w.code, { type: 'num' }])), notes: { type: 'text' } },
                    save: async v => {
                      if (!v.name) { toast('پرسنل را انتخاب کنید'); throw 0; }
                      const q = Object.fromEntries(Object.entries(v).filter(([k, x]) => k.startsWith('q_') && x !== ''));
                      if (!Object.keys(q).length) { toast('حداقل یک عدد کار وارد کنید'); throw 0; }
                      for (const [k, x] of Object.entries(q)) await api('piece_cell', { date: v.date, employee_id: v.name, key: k, text: x });
                      if (v.notes) await api('piece_cell', { date: v.date, employee_id: v.name, key: 'notes', text: v.notes, q });
                      lastDay = v.date; toast('ثبت شد ✓'); load();
                    } } }));
          tabsEl = tabs(sheets.map((sh, i) => [sh.title, tbs[i]])); c.append(tabsEl);
        }
        // «با هم کار کرد با»: the others in his برش group that day, by name (the group number stays hidden)
        sheets.forEach(sh => sh.rows.forEach(r => { if (r.crew) r.mates = sh.rows.filter(o => o !== r && o.crew === r.crew && o.date === r.date).map(o => o.name).join('، '); }));
        sheets.forEach((sh, i) => tbs[i].set(sh.rows));
      };
      // «حذف ردیف»: the chosen person's numbers on this sheet that day; «حذف روز»: everyone's on this sheet that day
      const delPiece = async whole => {
        const sh = sheets[tabsEl.index()], r = tbs[tabsEl.index()].current();
        if (sh.title === 'کل') return toast('یکی از برگه‌های برش، خاموت، فول جوش یا مونتاژ را انتخاب کنید');
        if (!r) return toast('یک ردیف را انتخاب کنید');
        const n = whole ? new Set(sh.rows.filter(x => en(x.date) === en(r.date)).map(x => x.employee_id)).size : 1;
        if (!await confirmBox(fa(whole ? `همه ${sh.title} روز ${r.date} (${n} نفر) حذف شود؟` : `${sh.title} «${r.name}» در روز ${r.date} حذف شود؟`))) return;
        await api('piece_delete', { date: r.date, group: sh.group, employee_id: whole ? null : r.employee_id });
        toast('حذف شد ✓ (دکمه «برگرداندن» بالای صفحه برش می‌گرداند)'); load();
      };
      delRow.onclick = () => delPiece(false); delDay.onclick = () => delPiece(true);
      // «گروه‌بندی» (برش, 1.9.37): pick a day's row, tick who worked together; their bundles are shared only among them (no numbers on screen)
      together.onclick = async () => {
        const i = tabsEl.index(), sh = sheets[i], r = tbs[i].current();
        if (sh.group !== 'rebar_cut') return toast('برگه «برش» را باز کنید');
        if (!r) return toast('یک ردیف از روزی که می‌خواهید را انتخاب کنید');
        const day = en(r.date), ppl = sh.rows.filter(x => en(x.date) === day);
        dialog(`گروه‌بندی برش – ${fa(r.date)}`, [...ppl.map(x => ({ key: 'e' + x.employee_id, type: 'check', text: x.name + (x.mates ? ` (با ${x.mates})` : ''), value: x.employee_id === r.employee_id }))], async v => {
          const rs = ppl.filter(x => v['e' + x.employee_id]);
          if (!rs.length) { toast('حداقل یک نفر را تیک بزنید'); throw 0; }
          const n = rs.length > 1 ? Math.max(0, ...ppl.map(x => +x.crew || 0)) + 1 : '';
          for (const x of rs) await api('piece_flag', { date: x.date, employee_id: x.employee_id, group: sh.group, flag: 'crew', on: String(n) });
          toast(rs.length > 1 ? fa(`${rs.length} نفر با هم ثبت شدند ✓`) : 'از گروه جدا شد ✓'); load();
        }, { ok: 'گروه‌بندی', note: 'کسانی که آن روز با هم کار کرده‌اند را تیک بزنید؛ پول برش آن‌ها فقط بین خودشان تقسیم می‌شود. یک نفر را تنها تیک بزنید تا از گروهش جدا شود.' });
      };
      form.onclick = () => { const r = tbs[tabsEl.index()].current(); pieceDialog(r && r.employee_id, (r && r.date) || BOOT.todayJ, load); };
      add.onclick = async () => {
        const i = tabsEl.index();
        if (sheets[i].title === 'کل') return toast('یکی از برگه‌های برش، خاموت، فول جوش یا مونتاژ را انتخاب کنید');
        const emps = await api('employees', { active: 1, workshop: 'محمودیان' });
        const empOpts = () => emps.map(e => [`${e.name} – ${fa(e.national_id)}`, e.id]);
        const dlg = dialog('ردیف جدید', [{ key: 'date', label: 'تاریخ', type: 'date', value: lastDay },
          { key: 'employee_id', label: 'پرسنل', type: 'select', none: '', options: empOpts() }], async v => {
          if (!v.employee_id) { toast('پرسنل را انتخاب کنید'); throw 0; }
          lastDay = v.date;
          const rows = tbs[i].rows(), e = emps.find(x => String(x.id) === v.employee_id);
          if (!rows.some(r => String(r.employee_id) === v.employee_id && en(r.date) === en(v.date)))
            tbs[i].set([{ name: e.name, national_id: e.national_id, date: v.date, employee_id: e.id, notes: null }, ...sheets[i].rows]);
          toast('عددها را با دوبار کلیک در خانه‌های همین ردیف بنویسید');
        }, { ok: 'افزودن' });
        // «+» next to the person list: add a new person without leaving this dialog, then pick them
        const sel = dlg.querySelector('[name="employee_id"]'), pick = $(`<span class="pick"></span>`);
        const plus = $(`<button type="button" class="plus" title="افزودن نفر جدید">${icon('plus')}</button>`);
        sel.replaceWith(pick); pick.append(sel, plus);
        plus.onclick = () => employeeDialog(null, async id => {
          emps.splice(0, emps.length, ...await api('employees', { active: 1, workshop: 'محمودیان' }));
          sel.innerHTML = select(empOpts(), ''); sel.value = String(id);
        }, emps[0] && emps[0].contractor_id);
      };
      load();
    } },
  attendance: {
    title: 'حضور و غیاب', sub: 'کلیک: حاضر ⇄ غایب (روزی که حاضر نیست غایب است) · صفحه‌کلید: جهت‌ها جابه‌جا، ۱ حاضر، ۰ غایب، + نفر جدید · × کنار نام: حذف از لیست · کلیک روی شماره روز: پاک کردن کل آن روز',
    async build(pg, t) {
      const mp = monthPicker(BOOT.month, () => load());
      const bar = $(`<div class="bar"><span>ماه:</span></div>`), cs = $(`<select>${select(BOOT.contractors.map(x => [x.name, x.id]), 'همه')}</select>`);
      const pdf = $(`<button>${icon('file-pdf-box')} PDF</button>`), xl = $(`<button>${icon('microsoft-excel')} خروجی اکسل</button>`);
      bar.append(mp, $(`<span>پیمانکار:</span>`), cs, $(`<span class="legend muted"><b style="color:var(--good)">■</b> حاضر <b style="color:var(--bad)">■</b> غایب</span>`),
        $(`<span class="grow"></span>`), pdf, xl);
      const addP = $(`<button class="primary">${icon('account-plus')} افزودن نفر</button>`); pdf.before(addP);
      const prtA = $(`<button>${icon('printer')} چاپ</button>`); pdf.after(prtA); prtA.onclick = () => toPrinter(pdf); pdf.before(viewBtn(pdf));
      addP.onclick = () => employeeDialog(null, () => { load(); toast('نفر جدید به لیست اضافه شد ✓'); }, cs.value || null);
      const c = card(), box = $(`<div class="scroll"></div>`), sum = $(`<p class="muted"></p>`);
      c.append(box, sum); pg.append(bar, c);
      let d;
      const title = () => { const [y, m] = mp.value().split('/'); return `آمار روزانه کلی ${cs.value ? cs.selectedOptions[0].text : 'همه'} ${MONTHS[m - 1]} ${y}`; };
      const total = r => Object.values(r.marks).filter(v => v === 'present').length;
      const draw = () => {
        box.innerHTML = `<table class="grid"><thead><tr><th class="name">پرسنل</th><th>کد ملی</th>${d.days.map((x, i) => `<th class="dh" data-j="${i}" title="پاک کردن حضور همه در این روز">${fa(i + 1)}<br>${WD[x.wd][0]}</th>`).join('')}<th>جمع حضور</th><th class="plusth"><button type="button" class="primary plus" title="افزودن نفر">${icon('plus')}</button></th></tr></thead>
          <tbody>${d.rows.map((r, i) => `<tr data-i="${i}"><td class="name">${esc(r.name)}</td><td>${fa(r.national_id)}</td>${d.days.map((x, j) => {
            const s = markOf(r, x.iso); return `<td class="day ${s || (x.wd === 6 ? 'fri' : '')}" data-j="${j}">${s ? MARK[s] : ''}</td>`; }).join('')}<td class="tot">${fa(total(r))}</td><td><button type="button" class="rm" title="حذف از حضور و غیاب">${icon('close-circle')}</button></td></tr>`).join('')}</tbody></table>`;
        const p = d.rows.reduce((s, r) => s + total(r), 0);
        sum.textContent = fa(`${d.rows.length} نفر   ·   ${p} نفر-روز حضور در این ماه`);
        markA();
      };
      // keyboard: one current day cell; RTL so ← = next day
      let cur = null;
      box.tabIndex = 0;
      const cellAt = (i, j) => box.querySelector(`tr[data-i="${i}"] td[data-j="${j}"]`);
      function markA() {
        box.querySelectorAll('td.cur').forEach(x => x.classList.remove('cur'));
        const td = cur && cellAt(cur.i, cur.j);
        if (td) { td.classList.add('cur'); td.scrollIntoView({ block: 'nearest', inline: 'nearest' }); }
      }
      const setMark = async (i, j, nxt) => {
        const r = d.rows[i], x = d.days[j], td = cellAt(i, j);
        await api('set_attendance', { employee_id: r.id, date: x.iso, status: nxt });
        if (nxt) r.marks[x.iso] = nxt; else delete r.marks[x.iso];
        if (!td) return;
        const s = markOf(r, x.iso);
        td.className = `day ${s || (x.wd === 6 ? 'fri' : '')}${cur && cur.i === i && cur.j === j ? ' cur' : ''}`; td.textContent = s ? MARK[s] : '';
        td.parentNode.querySelector('.tot').textContent = fa(total(r));
      };
      // «×»: the person leaves this list: made inactive (پرسنل → فعال‌سازی brings them back) and this month's marks are cleared;
      // pay, production and other months are kept
      const removeRow = async i => {
        const r = d.rows[i], days = d.days.filter(x => r.marks[x.iso]);
        if (!await confirmBox(fa(`«${r.name}» از لیست حضور و غیاب حذف شود؟

غیرفعال می‌شود${days.length ? ` و ${days.length} روز ثبت‌شده‌ی همین ماه پاک می‌شود` : ''} (کارکرد همین ماه او هم کم می‌شود). تولید و ماه‌های دیگر دست نمی‌خورد. برای برگرداندن: پرسنل ← فعال‌سازی`))) return;
        for (const x of days) await api('set_attendance', { employee_id: r.id, date: x.iso, status: null });
        await api('employee_active', { id: r.id, active: 'False', reason: 'حذف از حضور و غیاب' });
        cur = null; toast(`${r.name} از لیست حذف شد ✓`); load();
      };
      const cycle = (i, j) => d.rows[i].marks[d.days[j].iso] ? null : 'present';  // toggle حاضر ⇄ غایب
      box.addEventListener('click', async e => {
        if (e.target.closest('.plusth .plus')) return addP.onclick();
        const rm = e.target.closest('button.rm');
        if (rm) return removeRow(+rm.closest('tr').dataset.i);
        const dh = e.target.closest('th.dh');
        if (dh) {  // the whole day: every «حاضر» of the shown contractor that day
          const x = d.days[+dh.dataset.j], n = d.rows.filter(r => r.marks[x.iso]).length;
          if (!n) return toast('در این روز حضوری ثبت نشده');
          if (!await confirmBox(fa(`حضور ${n} نفر در روز ${+dh.dataset.j + 1} پاک شود؟ (همه غایب می‌شوند)`))) return;
          await api('att_clear', { date: x.iso, contractor_id: cs.value || null }); toast('حضور آن روز پاک شد ✓ (دکمه «برگرداندن» بالای صفحه برش می‌گرداند)'); return load();
        }
        const td = e.target.closest('td.day'); if (!td) return;
        const i = +td.parentNode.dataset.i, j = +td.dataset.j;
        cur = { i, j }; markA(); box.focus({ preventScroll: true });
        await setMark(i, j, cycle(i, j));
      });
      const KEYS = { '1': 'present', '۱': 'present', '0': null, '۰': null };
      box.addEventListener('keydown', async e => {
        if (e.key === '+') { e.preventDefault(); return addP.onclick(); }
        if (!d || !d.rows.length) return;
        const mv = { ArrowLeft: [0, 1], ArrowRight: [0, -1], ArrowDown: [1, 0], ArrowUp: [-1, 0] }[e.key];
        if (mv) {
          e.preventDefault();
          cur = cur ? { i: Math.min(Math.max(cur.i + mv[0], 0), d.rows.length - 1), j: Math.min(Math.max(cur.j + mv[1], 0), d.days.length - 1) } : { i: 0, j: 0 };
          return markA();
        }
        if (!cur) return;
        const { i, j } = cur;
        if (e.key in KEYS || e.key === 'Delete' || e.key === 'Backspace') {  // Delete = ۰ (غایب)
          e.preventDefault();
          if (e.key in KEYS && j < d.days.length - 1) { cur = { i, j: j + 1 }; markA(); }  // move on first, so fast typing fills the next days
          await setMark(i, j, KEYS[e.key] || null);
        } else if (e.key === ' ') { e.preventDefault(); await setMark(i, j, cycle(i, j)); }
      });
      const load = async () => { const x = await api('attendance', { month: mp.value(), contractor_id: cs.value || null }); if (live(t)) { d = x; draw(); } };
      cs.onchange = load;
      xl.onclick = async () => { if (await api('attendance_xlsx', { month: mp.value(), contractor_id: cs.value || null, title: title() })) toast('فایل اکسل ذخیره شد ✓'); };
      pdf.onclick = () => printPdf(title(), true, attendanceHtml(title(), d, total));
      load();
    } },
  dailyform: {
    title: 'فرم آمار روزانه', sub: 'از حضور و غیاب همان روز پر می‌شود: صفحه ۱ محمودیان، صفحه ۲ سایر پیمانکاران',
    async build(pg, t) {
      const bar = $(`<div class="bar"><span>تاریخ:</span><input size="11" value="${fa(BOOT.todayJ)}" data-date><span class="grow"></span></div>`), day = bar.querySelector('input');
      const pdf = $(`<button class="primary">${icon('file-pdf-box')} PDF برای چاپ</button>`), prtD = $(`<button>${icon('printer')} چاپ</button>`); bar.append(viewBtn(pdf), pdf, prtD);
      prtD.onclick = () => toPrinter(pdf);
      const side = $(`<div class="card side"><h3>ناهار خوشرو (فقط درخواستی)</h3><div class="list"></div></div>`), paper = $(`<div class="paper"></div>`);
      const sp = $(`<div class="split"></div>`); sp.append(side, paper); pg.append(bar, sp);
      let d;
      const load = async () => {
        day.classList.remove('bad');
        try { d = await api('daily_form', { date: en(day.value) }); } catch { day.classList.add('bad'); return; }
        if (!live(t)) return;
        const any = d.rows.some(r => r.marks[d.date]);
        paper.innerHTML = any ? dailyFormHtml(d) : `<p style="color:#666">برای این روز حضور و غیابی ثبت نشده است.</p>`;
        const list = side.querySelector('.list'); list.innerHTML = '';
        for (const r of [...d.rows].sort((a, b) => a.id - b.id))
          if (d.opt_in.includes(r.contractor_id) && r.marks[d.date] === 'present') {
            const l = $(`<label><input type="checkbox" ${r.lunch.includes(d.date) ? 'checked' : ''}> ${esc(r.name)}</label>`);
            l.querySelector('input').onchange = async e => { try { await api('set_lunch', { employee_id: r.id, date: d.date, on: e.target.checked ? 'True' : 'False' }); } finally { load(); } };
            list.append(l);
          }
      };
      day.onchange = load;
      pdf.onclick = () => d && printPdf(`آمار روزانه ${en(d.dateJ).replace(/\//g, '-')}`, false, dailyFormHtml(d), true);
      load();
    } },
  project: {
    title: 'کنترل پروژه', sub: 'گزارش روزانه از روی ورودی‌های همان روز ساخته می‌شود · فقط موانع و تعداد ماشین‌ها را اینجا بنویسید',
    async build(pg, t) {
      const bar = $(`<div class="bar"><span>تاریخ:</span><button class="prev">${icon('chevron-right')} روز قبل</button><input size="11" value="${fa(BOOT.todayJ)}" data-date><button class="next">روز بعد ${icon('chevron-left')}</button><span class="grow"></span>
        <button class="vm">${icon('eye')} نمایش کل ماه</button><button class="pm">${icon('file-pdf-box')} PDF کل ماه</button><button class="ppm">${icon('printer')} چاپ کل ماه</button><button class="vd">${icon('eye')} نمایش این روز</button><button class="primary pd">${icon('file-pdf-box')} PDF این روز</button><button class="ppd">${icon('printer')} چاپ این روز</button></div>`);
      const day = bar.querySelector('input');
      const k = [stat('تولید شمع تا دیروز', 'بتن ریزی'), stat('تولید شمع امروز'), stat('مجموع'), stat('اختلاف امروز برنامه'), stat('اختلاف کلی برنامه')];
      const ks = $(`<div class="stats"></div>`); ks.append(...k);
      const work = table([{ key: 'label', title: 'کار های اجرایی' }, { key: 'before', title: 'تا دیروز', kind: 'num' }, { key: 'today', title: 'امروز', kind: 'num' },
        { key: 'total', title: 'مجموع', kind: 'num' }, { key: 'unit', title: 'واحد' }, { key: 'stock', title: 'کیج آماده بتن', kind: 'num' }], { search: false, title: 'کار های اجرایی' });
      const staff = table([{ key: 'role', title: 'نیروی انسانی' }, { key: 'total', title: 'تعداد کلی', kind: 'num', total: 1 }, { key: 'present', title: 'حضور', kind: 'num', total: 1 }], { search: false, title: 'نیروی انسانی' });
      const mach = table([{ key: 'name', title: 'ماشین آلات', edit: 1 }, { key: 'active', title: 'فعال', kind: 'num', edit: 1 }, { key: 'ready', title: 'آماده به کار', kind: 'num' }, { key: 'total', title: 'کل', kind: 'num', edit: r => r.kind === 'equipment' }, { key: 'unit', title: 'واحد', edit: 1 }],
        { search: false, title: 'ماشین آلات', onEdit: async (r, kk, v) => kk === 'active' ? api('save_day', { date: en(day.value), machine_id: r.id, text: v }) : (await api('machine_save', { id: r.id, key: kk, text: v }), setTimeout(load, 0), {}) });
      const three = $(`<div class="three"></div>`); [work, staff, mach].forEach(x => { const cc = card(); cc.append(x); three.append(cc); });
      const pc = $(`<div class="card"><div class="bar"><span>موانع و مشکلات:</span><textarea rows="2" class="grow" placeholder="موانع و مشکلات امروز…"></textarea><button class="primary">${icon('content-save')} ذخیره موانع</button></div></div>`);
      const probs = pc.querySelector('textarea');
      pg.append(bar, ks, three, pc);
      const load = async () => {
        day.classList.remove('bad');
        let r; try { r = await api('project_day', { date: en(day.value) }); } catch { day.classList.add('bad'); return; }
        if (!live(t)) return;
        plan.r = r; work.set(r.work); staff.set(r.staff); mach.set(r.machines); probs.value = r.problems || '';
        k[0].set(r.pours_before); k[1].set(r.pours_today); k[2].set(r.pours_total); k[3].set(r.dev_today); k[4].set(r.dev_all);
        k[1].querySelector('span').textContent = r.worked ? 'روز کاری' : 'تعطیل – در برنامه حساب نمی‌شود';
        k[3].querySelector('span').textContent = `برنامه روزانه ${fa(r.plan.plan_daily_target)} شمع`;
        k[4].querySelector('span').textContent = `از ${fa(r.baseJ)} با ${fa(r.plan.plan_baseline)}`;
      };
      const plan = $(`<button>${icon('pencil')} برنامه</button>`); bar.querySelector('.grow').after(plan);
      plan.onclick = () => plan.r && dialog('برنامه تولید', [{ key: 'plan_daily_target', label: 'برنامه روزانه (شمع)', value: fa(plan.r.plan.plan_daily_target) }, { key: 'plan_baseline', label: 'اختلاف اولیه', value: fa(plan.r.plan.plan_baseline), hint: 'منفی = عقب‌ماندگی در تاریخ شروع' },
        { key: 'date', label: 'شروع از تاریخ', type: 'date', value: plan.r.baseJ }], async v => { await api('plan_save', v); toast('ذخیره شد ✓'); load(); }, { note: 'روی همه گزارش‌های روزانه اثر دارد.' });
      const step = async n => { try { day.value = fa(await api('day_step', { date: en(day.value), n })); load(); } catch { } };
      bar.querySelector('.prev').onclick = () => step(-1); bar.querySelector('.next').onclick = () => step(1);
      day.onchange = load;
      pc.querySelector('button').onclick = async () => { await api('save_day', { date: en(day.value), problems: probs.value }); toast('ذخیره شد ✓'); };
      const pdfOut = async month => {
        const x = await api('project_days', { date: en(day.value), problems: probs.value, month: month ? 'True' : 'False' });
        const j = en(day.value).split('/');
        const name = month ? `گزارش روزانه عملکرد ${MONTHS[j[1] - 1]} ماه ${j[0]}` : `گزارش روزانه ${j[0]}-${j[1].padStart(2, '0')}-${j[2].padStart(2, '0')}`;
        if (await printPdf(name, true, x.days.map(r => `<div class="pg">${dayHtml(r, x)}</div>`).join(''))) toast(`PDF ذخیره شد (${fa(x.days.length)} صفحه) ✓`);
      };
      bar.querySelector('.pd').onclick = () => pdfOut(false); bar.querySelector('.pm').onclick = () => pdfOut(true);
      bar.querySelector('.ppd').onclick = () => toPrinter(bar.querySelector('.pd')); bar.querySelector('.ppm').onclick = () => toPrinter(bar.querySelector('.pm'));
      bar.querySelector('.vd').onclick = () => toViewer(bar.querySelector('.pd')); bar.querySelector('.vm').onclick = () => toViewer(bar.querySelector('.pm'));
      step(-1);  // opens on yesterday: the day's report is usually printed the next morning
    } },
  importer: {
    title: 'ورود اطلاعات از اکسل', sub: 'فایل‌های اکسل قدیمی را بخوانید، پیش‌نمایش را ببینید، بعد ثبت کنید',
    async build(pg, t) {
      const KINDS = ['attendance', 'payroll', 'piecework', 'basket_daily', 'concrete_daily'];
      const files = $(`<button>${icon('microsoft-excel')} انتخاب فایل‌ها</button>`), folder = $(`<button>${icon('folder-open')} انتخاب پوشه</button>`);
      const clear = $(`<button>${icon('close-circle')} پاک کردن لیست</button>`), save = $(`<button class="primary">${icon('database-import')} ثبت در دیتابیس</button>`);
      const bar = $(`<div class="bar"></div>`);
      bar.append(files, folder, $(`<span class="muted">نکته: اول «بانک اطلاعات پرسنلی» را ثبت کنید؛ بقیه فایل‌ها پرسنل را با کد ملی یا نام پیدا می‌کنند</span>`), $(`<span class="grow"></span>`), clear, save);
      const top = card('شیت‌های پیدا شده'), sheets = $(`<div class="scroll" style="max-height:260px"></div>`); top.append(sheets);
      const bottom = card('پیش‌نمایش ردیف‌ها');
      const pb = $(`<div class="bar">
        <label data-p="year">سال <input name="year" style="width:70px"></label>
        <label data-p="month">ماه <select name="month">${select(MONTHS.map((m, i) => [m, i + 1]), '—')}</select></label>
        <label data-p="contractor">پیمانکار <select name="contractor_id">${select(BOOT.contractors.map(c => [c.name, c.id]), '—')}</select></label>
        <label data-p="eff">مزد از تاریخ <input name="effective_from" placeholder="۱۴۰۵/۰۲/۰۱" style="width:110px" data-date></label>
        <label data-p="active"><input type="checkbox" name="active"> پرسنل فعال</label>
        <span class="grow"></span><button class="replan">${icon('refresh')} اعمال و بازخوانی</button></div>`);
      const probs = $(`<div class="problems"></div>`);
      // an «اصلاح» row overlaps the database: both sides side by side, the user ticks the one to keep (file by default)
      const rows = table([{ key: 'excel_row', title: 'ردیف اکسل', kind: 'num' }, { key: 'action', title: 'نتیجه' }, { key: 'label', title: 'شرح' },
        { key: 'use_db', title: 'نگه داشتن', kind: 'tick', edit: 1 }, { key: 'db', title: 'در دیتابیس' },
        { key: 'use_file', title: 'ورود', kind: 'tick', edit: 1 }, { key: 'detail', title: 'در فایل' }, { key: 'msgs', title: 'خطا / هشدار' }], { title: 'پیش‌نمایش ورود اطلاعات',
        empty: ['database-import', 'فایلی انتخاب نشده', 'فایل‌های اکسل قدیمی (بانک پرسنل، حضور و غیاب، آمار روزانه، کارکرد…) را انتخاب کنید'],
        onEdit: async (r, k) => {
          const db = k === 'use_db' ? !r.use_db : r.use_file;  // ticking one side unticks the other
          plans = await api('imp_keep', { i: cur, excel_row: r.excel_row, db: db ? 'True' : 'False' }); draw(false);
          return { use_db: db, use_file: !db };
        } });
      const allDb = $(`<button>${icon('database')} همه از دیتابیس</button>`), allFile = $(`<button>${icon('microsoft-excel')} همه از فایل</button>`);
      const keepAll = async db => { if (cur < 0) return; plans = await api('imp_keep', { i: cur, db: db ? 'True' : 'False' }); draw(); };
      allDb.onclick = () => keepAll(true); allFile.onclick = () => keepAll(false);
      const filter = $(`<select>${select([['جدید', 'create'], ['اصلاح', 'update'], ['بدون تغییر', 'unchanged'], ['خطا', 'error']], 'همه ردیف‌ها')}</select>`);
      rows.querySelector('.bar').insertBefore(filter, rows.querySelector('.count'));
      rows.querySelector('.bar').insertBefore(allFile, rows.querySelector('.xl')); rows.querySelector('.bar').insertBefore(allDb, allFile);
      bottom.append(pb, probs, rows);
      pg.append(bar, top, bottom);
      let plans = [], cur = -1;
      const f = n => pb.querySelector(`[name="${n}"]`);
      const draw = (again = true) => {  // again=false: only the sheet counts (a tick already redrew its own row)
        save.disabled = !plans.length;
        if (!plans.length) { sheets.innerHTML = `<div class="empty">${icon('table-off')}<b>هنوز فایلی خوانده نشده</b></div>`; rows.set([]); probs.innerHTML = ''; cur = -1; return; }
        sheets.innerHTML = `<table><thead><tr><th>ثبت؟</th><th>فایل</th><th>شیت</th><th>نوع</th><th>ماه/سال</th><th class="c">جدید</th><th class="c">اصلاح</th><th class="c">بدون تغییر</th><th class="c">خطا</th></tr></thead><tbody>${plans.map(p => {
          const cls = [p.problems.length ? 'bad' : '', p.i === cur ? 'sel' : ''].join(' ');
          return `<tr data-i="${p.i}" class="${cls}"><td class="c"><input type="checkbox" ${p.selected ? 'checked' : ''} ${p.problems.length ? 'disabled' : ''}></td>
            <td${p.seen ? ' style="color:var(--warn)" title="این فایل قبلاً وارد شده؛ ثبت دوباره فقط تغییرات را اعمال می‌کند"' : ''}>${esc(p.file)}</td><td>${esc(p.sheet)}</td><td>${esc(p.title)}</td><td>${esc(fa(p.when))}</td>
            <td class="c">${fa(p.create)}</td><td class="c">${fa(p.update)}</td><td class="c">${fa(p.unchanged)}</td><td class="c"${p.error ? ' style="color:var(--bad)"' : ''}>${fa(p.error)}</td></tr>`; }).join('')}</tbody></table>`;
        if (cur < 0 || cur >= plans.length) cur = 0;
        if (again) show();
      };
      const show = async () => {
        const p = plans[cur];
        sheets.querySelectorAll('tr[data-i]').forEach(tr => tr.classList.toggle('sel', +tr.dataset.i === cur));
        f('year').value = fa(p.year || 1405); f('month').value = p.month || ''; f('contractor_id').value = p.contractor_id || '';
        f('effective_from').value = fa(p.effective_from || ''); f('active').checked = !!p.active;
        const vis = { year: KINDS.includes(p.kind), month: ['attendance', 'payroll'].includes(p.kind), contractor: p.kind !== 'wages', eff: p.kind === 'wages', active: p.kind === 'employees' };
        pb.querySelectorAll('[data-p]').forEach(l => l.style.display = vis[l.dataset.p] ? '' : 'none');
        const msgs = p.problems.map(x => '⛔ ' + x);
        if (p.seen) msgs.push('⚠ این فایل قبلاً وارد شده؛ ردیف‌های تکراری «بدون تغییر» می‌مانند');
        probs.innerHTML = msgs.map(esc).join('<br>'); probs.style.color = `var(--${p.problems.length ? 'bad' : 'warn'})`;
        const r = await api('imp_rows', { i: cur, filter: filter.value || null });
        if (live(t)) rows.set(r);
      };
      sheets.addEventListener('click', async e => {
        const tr = e.target.closest('tr[data-i]');
        if (!tr) return;
        const i = +tr.dataset.i;
        if (e.target.type === 'checkbox') { plans[i].selected = e.target.checked; await api('imp_select', { i, on: e.target.checked ? 'True' : 'False' }); return; }
        if (i !== cur) { cur = i; show(); }
      });
      filter.onchange = () => cur >= 0 && show();
      const got = r => { if (!r) return; plans = r.plans; draw();
        const msg = [...(r.routed.length ? ['به صفحه خودشان رفتند ✓', ...r.routed] : []), ...(r.failed.length ? ['این فایل‌ها خوانده نشدند:', ...r.failed] : [])];
        if (msg.length) toast(fa(msg.join('\n')), 10000); };
      files.onclick = async () => got(await api('imp_files'));
      folder.onclick = async () => { toast('در حال خواندن فایل‌ها…', 60000); got(await api('imp_folder')); toast('خوانده شد ✓'); };
      clear.onclick = async () => { plans = await api('imp_list', { clear: 'True' }); draw(); };
      pb.querySelector('.replan').onclick = async () => {
        if (cur < 0) return;
        plans = await api('imp_replan', { i: cur, year: en(f('year').value) || 1405, month: f('month').value || null, contractor_id: f('contractor_id').value || null,
          effective_from: en(f('effective_from').value).trim() || null, active: f('active').checked ? 'True' : 'False' });
        draw();
      };
      save.onclick = async () => {
        const todo = plans.filter(p => p.selected && !p.problems.length);
        if (!todo.length) return toast('هیچ شیتی برای ثبت انتخاب نشده');
        const s = k => todo.reduce((a, p) => a + p[k], 0);
        if (!await confirmBox(`${fa(todo.length)} شیت ثبت شود؟\n\n${fa(s('create'))} ردیف جدید، ${fa(s('update'))} اصلاح (ردیف‌هایی که «دیتابیس» تیک خورده دست نمی‌خورند)\n${fa(s('error'))} ردیف خطادار ثبت نمی‌شوند.\n\nاول بانک پرسنل ثبت می‌شود و بقیه شیت‌ها دوباره با پرسنل جدید تطبیق داده می‌شوند (تعداد خطاها ممکن است کم شود).\nقبل از ثبت یک پشتیبان خودکار گرفته می‌شود.`)) return;
        const r = await api('imp_commit');
        toast(`ثبت شد ✓  ${fa(r.create)} جدید، ${fa(r.update)} اصلاح`, 4000);
        plans = r.plans; draw();
      };
      plans = await api('imp_list');
      if (live(t)) draw();
    } },
  audit: {
    title: 'تاریخچه تغییرات', sub: 'هر افزودن، ویرایش، ورود اطلاعات و بازیابی ثبت می‌شود',
    async build(pg, t) {
      const tb = table([{ key: 'at', title: 'زمان', kind: 'datetime' }, { key: 'action', title: 'عمل' }, { key: 'module', title: 'بخش' },
        { key: 'summary', title: 'شرح' }, { key: 'changes', title: 'تغییرات' }]);
      const clr = $(`<button class="danger">${icon('delete')} پاک کردن تاریخچه</button>`), bar = $(`<div class="bar"><span class="grow"></span></div>`); bar.append(clr);
      const c = card(); c.append(tb); pg.append(bar, c);
      const load = async () => { const rows = await api('audit'); if (live(t)) tb.set(rows); };
      clr.onclick = async () => {
        if (!await confirmBox('کل تاریخچه تغییرات پاک شود؟ قبلش پشتیبان گرفته می‌شود (در «پشتیبان‌گیری» قابل بازیابی است).')) return;
        toast(fa(`${await api('audit_clear')} ردیف پاک شد ✓`)); load();
      };
      load();
    } },
};

const NAV = [['view-dashboard-variant', 'dashboard'], ['chart-timeline-variant', 'project'], 'تولید و نیرو', ['calendar-check', 'attendance'], ['file-document-outline', 'dailyform'], ['hammer-wrench', 'piecework'], ['pillar', 'production'], ['printer', 'forms'], ['account-search', 'search'], ['account-hard-hat', 'employees'], ['clipboard-edit', 'weekly'], ['domain', 'contractors'], 'مالی', ['cash-fast', 'advances'], ['cash-check', 'payments'], ['scale-balance', 'finance'], ['cash-multiple', 'payroll'], ['cash-check', 'payday'], ['tag-multiple', 'prices'], 'صورت وضعیت', ['file-document-outline', 'statements'], ['microsoft-excel', 'taxfile'], 'اموال', ['clipboard-edit', 'exits'], ['tag-multiple', 'assets'], 'گیت پاس', ['card-account-details', 'gatepass'], ['printer', 'gporder'], ['account-group', 'gpguests'], ['file-document-outline', 'gpmedical'], ['shield-check', 'gpclass'], 'نامه و ورودی', ['email', 'letters'], ['truck', 'inbound'], 'بیمه', ['shield-check', 'insurance'], ['shield-check', 'tamin'], ['cash-check', 'tampay'], ['account-hard-hat', 'tampeople'], ['file-document-outline', 'tammonths'], 'گزارشات', ['chart-timeline-variant', 'repmandays'], 'داده و سیستم', ['database-import', 'importer'], ['shield-check', 'checks'], ['delete', 'cleanup'], ['backup-restore', 'backup'], ['history', 'audit'], ['office-building', 'workplace'], ['information', 'settings']];  // default order (the user's own, 1.8.2); each PC can still drag its own

function open(id, a) {
  if (!finShown(id)) { id = 'dashboard'; a = document.querySelector('#nav a[data-id="dashboard"]'); }
  const p = PAGES[id] || { title: id, sub: '', build: pg => pg.append($(`<div class="card fill"><div class="empty">${icon('folder-open')}<b>این صفحه در مرحله‌های بعد ساخته می‌شود</b></div></div>`)) };
  document.querySelectorAll('#nav a').forEach(x => x.classList.toggle('on', x === a));
  document.getElementById('title').textContent = p.title;
  document.getElementById('sub').textContent = p.sub;
  const pg = document.getElementById('page');
  pg.innerHTML = '';
  p.build(pg, ++current);
}

// the exe calls this after rows arrived from another PC: repaint the page unless the user is typing in it
// header light: green = synced, orange = changes waiting, red = error/offline; click = sync now (hidden until sync is set up)
async function syncLight() {
  const el = document.getElementById('sync');
  let st; try { st = await api('sync_status'); } catch { return; }
  el.hidden = !st.configured;
  if (!st.configured) return;
  const state = st.error ? 'bad' : st.running ? 'run' : st.pending ? 'wait' : 'ok';
  el.className = 'sync ' + state;
  el.innerHTML = `${icon('sync')}<span>${{ bad: 'همگام نیست', run: 'در حال همگام‌سازی…', wait: fa(st.pending) + ' تغییر در صف', ok: 'همگام' }[state]}</span>`;
  el.title = st.error ? st.error : 'آخرین همگام‌سازی: ' + fa(st.last_ok || '—') + ' · برای همگام‌سازی الان کلیک کنید';
}
setInterval(syncLight, 20000);

function reloadPage() {
  const a = document.querySelector('#nav a.on');
  if (a && !document.querySelector('.modal') && !document.activeElement.matches('input, select, textarea')) a.click();
}
window.onSync = n => { toast(fa(n) + ' تغییر از رایانه دیگر رسید'); syncLight(); reloadPage(); };
window.onPhone = n => { toast(fa(n) + ' تغییر از گوشی رسید'); reloadPage(); };

window.go = id => { const a = document.querySelector(`#nav a[data-id="${id}"]`); a ? a.click() : open(id, null); };

(async function start() {
  BOOT = await api('boot');
  const ver = document.getElementById('ver');
  ver.textContent = fa('v' + BOOT.version) + ' · آفلاین';
  ver.title = 'درباره برنامه'; ver.onclick = about;
  document.getElementById('today').textContent = fa(BOOT.today);
  const clock = () => document.getElementById('clock').textContent = fa(new Date().toTimeString().slice(0, 5));
  clock(); setInterval(clock, 15000);
  const sy = document.getElementById('sync');
  sy.onclick = async () => { await api('sync_now'); syncLight(); setTimeout(syncLight, 3000); setTimeout(syncLight, 10000); };
  syncLight();
  const th = document.getElementById('theme'); th.innerHTML = icon('palette'); th.onclick = () => themePicker(th);
  // undo/redo: the server replays the last change backwards, then the current page is drawn again
  [['undo', 'برگردانده شد ✓', 'چیزی برای برگرداندن نیست'], ['redo', 'دوباره انجام شد ✓', 'چیزی برای انجام دوباره نیست']].forEach(([id, ok, none]) => {
    const b = document.getElementById(id);
    b.innerHTML = icon(id);
    b.onclick = async () => {
      const r = await api(id);
      if (!r || !r.ok) return toast(none);
      toast(ok);
      const a = document.querySelector('#nav a.on');
      if (a && !document.querySelector('.modal')) a.click();
    };
  });
  drawNav();
  document.querySelector('#nav a[data-id="dashboard"]').click();
})();

// ---- themes: [name, background, panels, text, muted text, lines, accent, text on accent]; the other colours are mixed from these.
// The choice is kept per PC (localStorage 'theme') and applied before the first page is drawn.
const THEMES = [
  ['پیش‌فرض (بتنی)', '#F4F3F1', '#FFFFFF', '#1F1E1C', '#6E6A63', '#E2E0DB', '#E8920C', '#1A1203'],
  ['کاغذی', '#F5F1E8', '#FFFCF5', '#2B2620', '#776E60', '#E4DCCB', '#A0522D', '#FFFFFF'],
  ['آسمانی', '#EEF4FA', '#FFFFFF', '#14212E', '#5B6B7B', '#D5E1EC', '#2F7DD1', '#FFFFFF'],
  ['جنگلی', '#EEF5EF', '#FFFFFF', '#15241A', '#5A6E60', '#D4E4D8', '#2E8B57', '#FFFFFF'],
  ['یاسی', '#F3F0F9', '#FFFFFF', '#211A30', '#6A6280', '#E1DAF0', '#7C4DCC', '#FFFFFF'],
  ['صورتی', '#FBF0F4', '#FFFFFF', '#2E1820', '#80606C', '#F0D8E2', '#D0457A', '#FFFFFF'],
  ['فیروزه‌ای', '#ECF7F7', '#FFFFFF', '#0F2626', '#557070', '#D0E8E8', '#0E9F9A', '#FFFFFF'],
  ['مرجانی', '#FCF2EE', '#FFFFFF', '#2E1A14', '#80665C', '#F2DDD4', '#E0613F', '#FFFFFF'],
  ['لیمویی', '#F7F8EC', '#FFFFFF', '#23260F', '#6B6F50', '#E4E7C8', '#9AA316', '#1C1E05'],
  ['خاکستری', '#F1F2F4', '#FFFFFF', '#1C1F24', '#646A73', '#DCDFE4', '#4B5563', '#FFFFFF'],
  ['شنی', '#F6EFE3', '#FFFAF1', '#2C2418', '#7A6C57', '#E8DBC4', '#C08A2E', '#1E1404'],
  ['نعنایی', '#EDF8F3', '#FFFFFF', '#132A20', '#58726A', '#D2EBDF', '#20A070', '#FFFFFF'],
  ['قرمز آجری', '#F8F0EE', '#FFFFFF', '#2A1714', '#7A625D', '#EBD7D2', '#B33A2B', '#FFFFFF'],
  ['اقیانوسی', '#EAF1F7', '#FFFFFF', '#0E1D2C', '#566878', '#CFDDEA', '#1B5E91', '#FFFFFF'],
  ['کنتراست بالا', '#FFFFFF', '#FFFFFF', '#000000', '#333333', '#9A9A9A', '#0040C0', '#FFFFFF'],
  ['شب', '#17181B', '#202226', '#E8E6E3', '#9A9690', '#33363C', '#E8920C', '#1A1203'],
  ['ذغالی', '#121212', '#1C1C1C', '#ECECEC', '#9E9E9E', '#2E2E2E', '#F0B429', '#1A1203'],
  ['نیمه‌شب آبی', '#0F1724', '#172234', '#E3EAF4', '#8C9AB0', '#263449', '#4C9AFF', '#06121F'],
  ['جنگل شب', '#101A14', '#18251D', '#E2EEE6', '#8CA596', '#26382C', '#3FBF7F', '#06140C'],
  ['بنفش تیره', '#17121F', '#211A2C', '#ECE6F5', '#9F95B3', '#342A44', '#A57BFF', '#140A24'],
  ['قهوه‌ای', '#1C1511', '#271E18', '#F0E6DC', '#A8998B', '#3A2E25', '#D99A4E', '#1E1206'],
  ['فیروزه شب', '#0E1A1B', '#152627', '#DFF0F0', '#87A6A6', '#223A3B', '#2CC6BE', '#041616'],
  ['شرابی', '#1E1215', '#2A191D', '#F3E4E7', '#AD9298', '#40262C', '#E0607E', '#1E0610'],
  ['ماه', '#1B1E24', '#242830', '#E6E9EF', '#959CA8', '#363B45', '#8FB3E0', '#0B1626'],
  ['کهربا', '#191510', '#231D16', '#F2E8DA', '#A79A86', '#3A3125', '#FFB020', '#1E1404'],
  ['ترمینال', '#0B0F0B', '#121912', '#C8F5C8', '#7FA67F', '#1F2C1F', '#39D353', '#031203'],
  ['سرمه‌ای', '#141A2E', '#1C2440', '#E4E8F6', '#929BBA', '#2C3658', '#F2C14E', '#1E1604'],
  ['گرافیتی', '#1E1F22', '#2A2B2F', '#E9E9EA', '#9C9DA2', '#3B3C41', '#FF7A45', '#200A02'],
  ['صورتی شب', '#1C1219', '#281A24', '#F5E6F0', '#AE93A6', '#3E2838', '#FF6FB5', '#200615'],
  ['قطبی', '#1A2128', '#222B34', '#E6EEF5', '#97A6B4', '#33404D', '#7FD1E8', '#06181F'],
];
function applyTheme(i) {
  const t = THEMES[i] || THEMES[0], [, bg, panel, text, muted, border, accent, at] = t, r = document.documentElement.style;
  const mix = (a, p, b) => `color-mix(in srgb, ${a} ${p}%, ${b})`;
  const dark = parseInt(bg.slice(1, 3), 16) < 0x60;
  Object.entries({ bg, panel, card: panel, sidebar: panel, text, muted, border, accent, 'accent-text': at,
    card2: mix(panel, dark ? 92 : 96, text), sel: mix(accent, dark ? 22 : 14, panel), input: dark ? mix(panel, 90, text) : panel })
    .forEach(([k, v]) => r.setProperty('--' + k, v));
  document.documentElement.classList.toggle('darkui', dark);
}
applyTheme(+localStorage.getItem('theme') || 0);
function themePicker(btn) {
  const m = $(`<div class="ctx themes"></div>`);
  THEMES.forEach((t, i) => {
    const b = $(`<button type="button" title="${esc(t[0])}"><span class="sw" style="background:${t[1]};border-color:${t[5]}"><i style="background:${t[2]}"></i><i style="background:${t[6]}"></i></span>${esc(t[0])}</button>`);
    if ((+localStorage.getItem('theme') || 0) === i) b.classList.add('cur');
    b.onmouseenter = () => applyTheme(i);  // live preview while pointing
    b.onclick = () => { localStorage.setItem('theme', i); m.remove(); applyTheme(i); toast('پوسته: ' + t[0]); };
    m.append(b);
  });
  const close = e => { if (m.contains(e.target)) return; m.remove(); applyTheme(+localStorage.getItem('theme') || 0); document.removeEventListener('mousedown', close, true); };
  document.addEventListener('mousedown', close, true);
  document.body.append(m);
  const r = btn.getBoundingClientRect();
  m.style.top = (r.bottom + 6) + 'px'; m.style.left = Math.max(4, r.left) + 'px';
}

// ---- side menu: sections in NAV order, each with its own colour; the user drags sections up/down and pages within or
// between sections. The order is kept in localStorage 'navorder' as [[section title, [page ids]], ...]; right-click = default.
const NAV_CAT = ['var(--accent)', '#2F7DD1', '#2E9E5B', '#B7791F', '#8B5CF6', '#0E9F9A', '#D9467A', '#64748B'];
function navDefault() {
  const g = [['', []]];
  NAV.forEach(n => typeof n === 'string' ? g.push([n, []]) : g[g.length - 1][1].push(n[1]));
  return g;
}
function navOrder() {
  const def = navDefault(), icons = Object.fromEntries(NAV.filter(n => typeof n !== 'string').map(n => [n[1], n[0]]));
  let g; try { g = JSON.parse(localStorage.getItem('navorder')); } catch { }
  if (!Array.isArray(g)) return def;
  const titles = new Set(def.map(x => x[0])), seen = new Set();
  const claimed = new Set(def.filter(x => !g.some(y => y[0] === x[0])).flatMap(x => x[1]));  // a new section takes its pages from wherever they were saved
  g = g.filter(x => titles.has(x[0])).map(([t, ids]) => [t, ids.filter(id => icons[id] && !claimed.has(id) && !seen.has(id) && seen.add(id))]);
  def.forEach(([t, ids], k) => {  // sections and pages added in a later version go to their default place, right after the one before them there
    let s = g.find(x => x[0] === t); if (!s) { const at = k ? g.findIndex(x => x[0] === def[k - 1][0]) : -1; g.splice(at + 1, 0, s = [t, []]); }
    ids.forEach((id, i) => { if (seen.has(id)) return; seen.add(id); const at = i ? s[1].indexOf(ids[i - 1]) : -1; s[1].splice(at < 0 ? s[1].length : at + 1, 0, id); });
  });
  return g;
}
const FIN = new Set(navDefault().filter(x => x[0] === 'مالی' || x[0] === 'صورت وضعیت').flatMap(x => x[1]));
localStorage.removeItem('fin');  // 1.9.73: the switch lasts only until the app closes (user); drop the old saved one
const finOn = () => sessionStorage.getItem('fin') === '1';
const finShown = id => finOn() || !FIN.has(id);  // بیمه pages show on every PC; without the Tamin DB they say so (user, 2026-12-17)
function drawNav() {
  const nav = document.getElementById('nav'), on = document.querySelector('#nav a.on'), cur = on && on.dataset.id;
  const icons = Object.fromEntries(NAV.filter(n => typeof n !== 'string').map(n => [n[1], n[0]]));
  const colour = Object.fromEntries(navDefault().map((x, i) => [x[0], NAV_CAT[i % NAV_CAT.length]]));  // colour follows the section, not its place
  const g = navOrder();
  nav.innerHTML = '';
  g.forEach(([t, ids], gi) => {
    if (t && !ids.some(finShown)) return;  // a section with only hidden pages: no heading either
    if (t) { const h = $(`<h6 draggable="true" title="برای جابه‌جایی بکشید" style="--cat:${colour[t]}">${esc(t)}</h6>`); h.dataset.g = gi; nav.append(h); }
    else { const d = $(`<div class="navtop"></div>`); d.dataset.g = gi; nav.append(d); }
    ids.forEach((id, i) => {
      if (!finShown(id)) return;
      const a = $(`<a data-id="${esc(id)}" draggable="true" style="--cat:${colour[t]}">${icon(icons[id])}<span>${esc(PAGES[id] ? PAGES[id].title : id)}</span></a>`);
      a.dataset.g = gi; a.dataset.i = i;
      a.onclick = () => open(id, a);
      if (id === cur) a.classList.add('on');
      nav.append(a);
    });
  });
}
(() => {
  const nav = document.getElementById('nav'), save = g => { localStorage.setItem('navorder', JSON.stringify(g)); drawNav(); };
  let drag = null;  // { g } a section, or { g, i } a page
  const clear = () => nav.querySelectorAll('.dropbefore, .dropafter').forEach(x => x.classList.remove('dropbefore', 'dropafter'));
  // dragged down = lands after the target, up = before it (so the last place is reachable too)
  const down = t => drag.i == null ? +t.dataset.g > drag.g : t.tagName === 'A' && +t.dataset.g === drag.g && +t.dataset.i > drag.i;
  nav.addEventListener('dragstart', e => {
    const t = e.target.closest('h6, a'); if (!t) return;
    drag = t.tagName === 'H6' ? { g: +t.dataset.g } : { g: +t.dataset.g, i: +t.dataset.i };
    e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', '');
  });
  const target = e => { const t = e.target.closest('h6, a, .navtop'); return t && (drag && drag.i == null ? t.tagName === 'H6' || t.classList.contains('navtop') ? t : nav.querySelector(`h6[data-g="${t.dataset.g}"]`) : t); };
  nav.addEventListener('dragover', e => { if (!drag) return; const t = target(e); if (!t) return; e.preventDefault(); clear(); t.classList.add(down(t) ? 'dropafter' : 'dropbefore'); });
  nav.addEventListener('dragleave', e => { if (!nav.contains(e.relatedTarget)) clear(); });
  nav.addEventListener('dragend', () => { drag = null; clear(); });
  nav.addEventListener('drop', e => {
    const t = target(e); if (!drag || !t) return;
    e.preventDefault(); clear();
    const g = navOrder(), tg = +t.dataset.g;
    if (drag.i == null) {  // a section: after a lower section, before a higher one (never above the untitled top group)
      if (tg === drag.g) return;
      const [sec] = g.splice(drag.g, 1); g.splice(Math.max(1, tg), 0, sec);
    } else {  // a page: next to the page dropped on, or first in the section whose title it was dropped on
      const [id] = g[drag.g][1].splice(drag.i, 1);
      g[tg][1].splice(t.tagName === 'A' ? +t.dataset.i : 0, 0, id);  // same section, lower: the removal already shifted it, so this is "after"
    }
    drag = null; save(g);
  });
  nav.addEventListener('contextmenu', async e => {
    e.preventDefault();
    if (localStorage.getItem('navorder') && await confirmBox('ترتیب منو به حالت پیش‌فرض برگردد؟')) { localStorage.removeItem('navorder'); drawNav(); }
  });
})();

function about() {
  const bg = $(`<div class="modal"><div class="dlg"><h3>درباره PILE COMPILE</h3>
    <div class="muted" style="line-height:2;user-select:text">نسخه برنامه: ${esc(fa(BOOT.version))} · نسخه به‌روزرسان: ${esc(fa(BOOT.updater))}<br>توسعه‌دهنده: مصطفی داودی<br>
    <span dir="ltr">ODCC - Oil Design and Construction Co. | Planning &amp; Project Control</span><br>
    تلفن: <span dir="ltr">+989035585175</span><br>ایمیل: <span dir="ltr">chobakk72@gmail.com</span></div>
    <p class="muted upmsg">${icon('update')} در حال بررسی نسخه جدید…</p>
    <div class="bar"><span class="grow"></span><button class="upd primary">${icon('update')} بررسی به‌روزرسانی</button><button class="cancel">بستن</button></div></div></div>`);
  bg.querySelector('.cancel').onclick = () => bg.remove();
  bg.querySelector('.upd').onclick = () => { bg.remove(); manualUpdate(); };
  bg.onclick = e => { if (e.target === bg) bg.remove(); };
  document.body.append(bg);
  aboutCheck(bg);
}
// opening About checks by itself: up to date = a line here; a new version = the usual download dialog takes over
async function aboutCheck(bg) {
  const msg = bg.querySelector('.upmsg'), say = t => { msg.textContent = t; };
  try {
    let s = await api('update_state');
    if (s.state === 'idle' && !s.found) { if (await api('update_check') === 'no_repo') return say('آدرس مخزن به‌روزرسانی وارد نشده است'); s = await api('update_state'); }
    for (let i = 0; i < 40 && s.state === 'checking' && bg.isConnected; i++) { await new Promise(r => setTimeout(r, 500)); s = await api('update_state'); }
    if (!bg.isConnected) return;
    if (s.state === 'idle' && !s.found) return say(fa(`برنامه به‌روز است ✓ (نسخه ${s.current})`));
    if (s.state.startsWith('error')) return say('اتصال به گیت‌هاب ممکن نشد: ' + s.state.slice(7));
    if (s.state === 'checking') return say('گیت‌هاب جواب نداد؛ «بررسی به‌روزرسانی» را بزنید');
    bg.remove();
    if (s.state === 'ready') { updateLater = false; askInstall(s); } else watchUpdate(true);
  } catch (e) { if (bg.isConnected) say('بررسی انجام نشد'); }
}

// watch_updates: every minute ask the exe (GitHub hourly, exe side). A download is never silent: a manual check shows a dialog,
// an automatic one a progress card in the corner; a downloaded version asks (10 s countdown) before it closes the app to install.
function updateText(s, t0) {  // "3.2 از 7.0 مگابایت · 45٪ · حدود 12 ثانیه مانده"
  const mb = s.done / 1048576, tot = s.total / 1048576, sec = Math.max((Date.now() - t0) / 1000, 0.1);
  if (!s.total) return fa(`${mb.toFixed(1)} مگابایت دریافت شد`);
  const left = s.done ? Math.round((s.total - s.done) / (s.done / sec)) : 0;
  return fa(`${mb.toFixed(1)} از ${tot.toFixed(1)} مگابایت · ${Math.floor(s.done * 100 / s.total)}٪` + (s.done ? ` · حدود ${left >= 60 ? `${Math.floor(left / 60)} دقیقه و ${left % 60} ثانیه` : `${left} ثانیه`} مانده` : ''));
}
function updateBar(el, s) {  // el: .upbar; no size yet (or unknown): a moving stripe
  const known = s.total > 0;
  el.classList.toggle('busy', !known);
  el.firstElementChild.style.width = known ? `${Math.min(100, s.done * 100 / s.total).toFixed(1)}%` : '';
}
let updateUi = false, updateLater = false;  // a dialog/card is watching; the user chose «بعداً» for a downloaded version

// manual (button) = modal dialog; auto = small card in the corner so typing is not interrupted. Both poll the exe every 400 ms.
async function watchUpdate(manual) {
  if (updateUi) return; updateUi = true;
  const bg = manual
    ? $(`<div class="modal"><div class="dlg"><h3>${icon('update')} به‌روزرسانی</h3><p class="head">در حال بررسی نسخه جدید در گیت‌هاب…</p>
        <div class="upbar busy"><i></i></div><div class="muted prog"></div><div class="bar"><span class="grow"></span><button class="cancel">لغو</button></div></div></div>`)
    : $(`<div class="upcard"><b class="head">${icon('download')} در حال دریافت نسخه جدید…</b>
        <div class="upbar busy"><i></i></div><div class="muted prog"></div><div class="bar"><span class="grow"></span><button class="cancel">لغو</button></div></div>`);
  document.body.append(bg);
  const head = bg.querySelector('.head'), prog = bg.querySelector('.prog'), barEl = bg.querySelector('.upbar');
  let stop = false; const t0 = Date.now();
  const close = () => { bg.remove(); updateUi = false; };
  bg.querySelector('.cancel').onclick = () => { stop = true; api('update_state', { cancel: 'True' }); close(); toast('دانلود نسخه جدید لغو شد'); };
  while (!stop) {
    let s; try { s = await api('update_state'); } catch { s = null; }
    if (stop) return;
    if (s) {
      if (s.found) {
        head.textContent = fa(`نسخه جدید ${s.found.version} (نسخه فعلی ${s.current}) در حال دریافت…`);
        if (manual && s.found.notes && !bg.querySelector('.notes')) head.after($(`<p class="muted notes">${esc(s.found.notes.trim().slice(0, 300))}</p>`));
        updateBar(barEl, s); prog.textContent = updateText(s, t0);
      }
      if (s.state === 'idle' && !s.found) { close(); if (manual) toast('برنامه به‌روز است ✓'); return; }
      if (s.state.startsWith('error')) { close(); return toast((s.found ? 'دانلود نسخه جدید انجام نشد:\n' : 'اتصال به گیت‌هاب ممکن نشد:\n') + s.state.slice(7), 6000); }
      if (s.state === 'ready') { close(); updateLater = false; return askInstall(s); }
    }
    await new Promise(r => setTimeout(r, 400));
  }
}

// a downloaded version: say so, count down 10 s, then close the app and open the new one; «بعداً» = it installs at the next start
function askInstall(s) {
  if (updateUi) return; updateUi = true;
  const bg = $(`<div class="modal"><div class="dlg"><h3>${icon('check-circle')} نسخه جدید آماده نصب است</h3>
    <p class="msg"></p><div class="upbar"><i style="width:100%"></i></div>
    <div class="bar"><span class="grow"></span><button class="primary now">نصب الان</button><button class="cancel">بعداً</button></div></div></div>`);
  document.body.append(bg);
  const msg = bg.querySelector('.msg'), v = s.found ? s.found.version : 'جدید';
  let n = 10, done = false;
  const install = () => {
    if (done) return; done = true; clearInterval(tick);
    msg.textContent = fa(`در حال نصب نسخه ${v}…\nبرنامه بسته می‌شود و چند ثانیه بعد نسخه جدید خودش باز می‌شود.`);
    bg.querySelectorAll('button').forEach(b => b.disabled = true); bg.querySelector('.upbar').classList.add('busy');
    api('update_install');
  };
  const draw = () => msg.textContent = fa(`نسخه ${v} کامل دریافت شد.\nبرنامه ${n} ثانیه دیگر بسته می‌شود و نسخه جدید باز می‌شود (کارهای ذخیره نشده را ذخیره کنید).`);
  const tick = setInterval(() => { if (--n <= 0) install(); else draw(); }, 1000);
  draw();
  bg.querySelector('.now').onclick = install;
  bg.querySelector('.cancel').onclick = () => { clearInterval(tick); bg.remove(); updateUi = false; updateLater = true; toast('نسخه جدید دفعه بعد که برنامه باز شود نصب می‌شود', 4000); };
}

async function manualUpdate() {
  const r = await api('update_check');
  if (r === 'no_repo') return toast('اول آدرس مخزن را در «درباره» وارد کنید');
  updateLater = false;
  watchUpdate(true);
}
async function autoUpdate() {
  try {
    let s = await api('update_state', { auto: 'True' });
    for (let i = 0; i < 40 && s.state === 'checking' && !updateUi; i++) { await new Promise(r => setTimeout(r, 1000)); s = await api('update_state'); }  // GitHub answers within 30 s
    if (updateUi || s.state !== 'ready' || document.querySelector('.upready')) return;  // checks and downloads silently (user, 2026-12-17)
    const c = $(`<div class="upcard upready"><b>${icon('check-circle')} ${fa(`نسخه ${s.found ? s.found.version : 'جدید'} آماده است`)}</b>
      <div class="bar"><span class="grow"></span><button class="primary">راه‌اندازی مجدد</button></div></div>`);
    c.querySelector('button').onclick = () => { c.querySelector('button').disabled = true; api('update_install'); };
    document.body.append(c);
  } catch { }
}
setInterval(autoUpdate, 60000); setTimeout(autoUpdate, 5000);


// ---- Jalali date picker: any <input data-date> opens a month calendar; typing by hand still works
const jdiv = (a, b) => ~~(a / b), jmod = (a, b) => a - ~~(a / b) * b;
function jalCal(jy) {  // jalaali-js: leap flag + Gregorian day of 1 Farvardin
  const BR = [-61, 9, 38, 199, 426, 686, 756, 818, 1111, 1181, 1210, 1635, 2060, 2097, 2192, 2262, 2324, 2394, 2456, 3178];
  let gy = jy + 621, leapJ = -14, jp = BR[0], jm, jump = 0, n, i;
  for (i = 1; i < BR.length; i++) { jm = BR[i]; jump = jm - jp; if (jy < jm) break; leapJ += jdiv(jump, 33) * 8 + jdiv(jmod(jump, 33), 4); jp = jm; }
  n = jy - jp; leapJ += jdiv(n, 33) * 8 + jdiv(jmod(n, 33) + 3, 4);
  if (jmod(jump, 33) === 4 && jump - n === 4) leapJ += 1;
  const march = 20 + leapJ - (jdiv(gy, 4) - jdiv((jdiv(gy, 100) + 1) * 3, 4) - 150);
  if (jump - n < 6) n = n - jump + jdiv(jump + 4, 33) * 33;
  let leap = jmod(jmod(n + 1, 33) - 1, 4); if (leap === -1) leap = 4;
  return { leap, gy, march };
}
const g2d = (gy, gm, gd) => jdiv((gy + jdiv(gm - 8, 6) + 100100) * 1461, 4) + jdiv(153 * jmod(gm + 9, 12) + 2, 5) + gd - 34840408 - jdiv(jdiv(gy + 100100 + jdiv(gm - 8, 6), 100) * 3, 4) + 752;
const jDays = (y, m) => m <= 6 ? 31 : m <= 11 ? 30 : jalCal(y).leap === 0 ? 30 : 29;
const jWeekday = (y, m, d) => { const c = jalCal(y); return (g2d(c.gy, 3, c.march) + (m - 1) * 31 - jdiv(m, 7) * (m - 7) + d - 1 + 2) % 7; };  // 0 = شنبه
const pad2 = n => String(n).padStart(2, '0');

let dpEl = null;
function closeDatePicker() { dpEl && dpEl.remove(); dpEl = null; }
function openDatePicker(inp) {
  closeDatePicker();
  const today = BOOT.todayJ.split('/').map(Number);
  const cur = (en(inp.value).trim().match(/^(\d{4})\/(\d{1,2})\/(\d{1,2})$/) || []).slice(1).map(Number);
  let [y, m] = cur.length && cur[1] >= 1 && cur[1] <= 12 ? cur : today;
  dpEl = $(`<div class="datepick"></div>`);
  const pick = (d) => { inp.value = fa(`${y}/${pad2(m)}/${pad2(d)}`); closeDatePicker(); inp.dispatchEvent(new Event('input', { bubbles: true })); inp.dispatchEvent(new Event('change', { bubbles: true })); };
  const draw = () => {
    const first = jWeekday(y, m, 1), n = jDays(y, m);
    let cells = '';
    for (let i = 0; i < first; i++) cells += '<span></span>';
    for (let d = 1; d <= n; d++) {
      const cls = [d === cur[2] && m === cur[1] && y === cur[0] ? 'on' : '', d === today[2] && m === today[1] && y === today[0] ? 'today' : '', (first + d - 1) % 7 === 6 ? 'fri' : ''].join(' ');
      cells += `<button type="button" class="${cls}" data-d="${d}">${fa(d)}</button>`;
    }
    dpEl.innerHTML = `<div class="dp-head"><button type="button" class="dp-prev" title="ماه قبل">${icon('chevron-right')}</button><b>${MONTHS[m - 1]} ${fa(y)}</b><button type="button" class="dp-next" title="ماه بعد">${icon('chevron-left')}</button></div>
      <div class="dp-wd">${WD.map(w => `<span>${w[0]}</span>`).join('')}</div><div class="dp-grid">${cells}</div>
      <div class="dp-foot"><button type="button" class="dp-today">امروز</button><button type="button" class="dp-clear">پاک کردن</button></div>`;
  };
  dpEl.addEventListener('mousedown', e => e.preventDefault());  // keep focus in the input
  dpEl.addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b) return;
    if (b.dataset.d) return pick(+b.dataset.d);
    if (b.classList.contains('dp-prev')) { if (--m < 1) { m = 12; y--; } }
    else if (b.classList.contains('dp-next')) { if (++m > 12) { m = 1; y++; } }
    else if (b.classList.contains('dp-today')) { [y, m] = today; return pick(today[2]); }
    else if (b.classList.contains('dp-clear')) { inp.value = ''; closeDatePicker(); inp.dispatchEvent(new Event('change', { bubbles: true })); return; }
    draw();
  });
  draw();
  document.body.append(dpEl);
  const r = inp.getBoundingClientRect(), h = dpEl.offsetHeight, w = dpEl.offsetWidth;
  dpEl.style.top = (r.bottom + 4 + h > innerHeight ? Math.max(4, r.top - h - 4) : r.bottom + 4) + 'px';
  dpEl.style.left = Math.min(Math.max(4, r.right - w), innerWidth - w - 4) + 'px';
}
document.addEventListener('focusin', e => { if (e.target.matches && e.target.matches('input[data-date]')) openDatePicker(e.target); else if (dpEl && !dpEl.contains(e.target)) closeDatePicker(); });
document.addEventListener('mousedown', e => { if (dpEl && !dpEl.contains(e.target) && !(e.target.matches && e.target.matches('input[data-date]'))) closeDatePicker(); });
document.addEventListener('click', e => { if (e.target.matches && e.target.matches('input[data-date]') && !dpEl) openDatePicker(e.target); });
document.addEventListener('keydown', e => { if (dpEl && (e.key === 'Escape' || e.key === 'Tab' || e.key === 'Enter')) { closeDatePicker(); if (e.key === 'Escape') e.stopPropagation(); } }, true);

// ---- every on-screen table: drag a header's left edge to resize its column; right-click a header = fit to its longest text.
// Widths are remembered (localStorage) per page + set of headers; print/PDF tables are left alone.
(() => {
  const saved = JSON.parse(localStorage.getItem('colw') || '{}'), css = document.head.appendChild(document.createElement('style'));
  const save = () => localStorage.setItem('colw', JSON.stringify(saved));
  const draw = () => css.textContent = Object.entries(saved).map(([k, w]) => { const [t, i] = k.split('#');
    return w === 0 ? `table[data-cw="${t}"] tr > :nth-child(${i}) { display: none; }`  // 0 = hidden from the header menu
      : `table[data-cw="${t}"] tr > :nth-child(${i}) { box-sizing: border-box; width: ${w}px; min-width: ${w}px; max-width: ${w}px; overflow: hidden; text-overflow: ellipsis; }`; }).join('\n');
  const hash = s => { let h = 5381; for (const c of s) h = (h * 33 + c.codePointAt(0)) >>> 0; return h.toString(36); };
  const tag = root => root.querySelectorAll && [root, ...root.querySelectorAll('table')].forEach(tb => {
    if (tb.tagName !== 'TABLE' || !tb.tHead || tb.closest('#print, .paper, .pg, .datepick')) return;
    const nav = document.querySelector('#nav a.on'), heads = [...tb.tHead.querySelectorAll('th')].map(th => th.dataset.k || (th.firstChild && th.firstChild.textContent) || '');
    tb.dataset.cw = hash((nav ? nav.dataset.id : '') + '|' + heads.join('|'));
  });
  new MutationObserver(ms => ms.forEach(m => m.addedNodes.forEach(tag))).observe(document.body, { childList: true, subtree: true });
  const headAt = e => e.target.closest && e.target.closest('table[data-cw] thead th');
  const keyOf = th => th.closest('table').dataset.cw + '#' + (th.cellIndex + 1);
  const edge = (th, x) => x - th.getBoundingClientRect().left < 7;  // RTL: a column ends at its left edge
  let drag = null, dragged = false;
  document.addEventListener('mousemove', e => {
    if (drag) { saved[drag.k] = Math.max(24, Math.round(drag.w + drag.x - e.clientX)); draw(); return; }
    const th = headAt(e); if (th) th.style.cursor = edge(th, e.clientX) ? 'col-resize' : '';
  });
  document.addEventListener('mousedown', e => {
    const th = e.button === 0 && headAt(e); if (!th || !edge(th, e.clientX)) return;
    drag = { k: keyOf(th), w: th.getBoundingClientRect().width, x: e.clientX }; e.preventDefault();
  });
  document.addEventListener('mouseup', () => { if (!drag) return; drag = null; dragged = true; setTimeout(() => dragged = false); save(); });
  document.addEventListener('click', e => { if (dragged) { e.stopPropagation(); e.preventDefault(); } }, true);  // a resize is not a sort click
  const fit = (tb, i) => {
    const k = tb.dataset.cw + '#' + i;
    saved[k] = 1; draw();  // squeeze the column so every cell reports its full content width
    let w = 0;
    tb.querySelectorAll(`tr > :nth-child(${i})`).forEach(c => { if (c.colSpan === 1) w = Math.max(w, c.scrollWidth + parseFloat(getComputedStyle(c).paddingLeft) + [...c.querySelectorAll('input, select')].reduce((s, x) => s + Math.max(0, x.scrollWidth - x.clientWidth), 0)); });
    saved[k] = Math.max(24, Math.ceil(w) + 2);  // scrollWidth leaves out one side's padding
  };
  // right-click a header: column items, handed to the page's right-click menu below (e.colItems)
  document.addEventListener('contextmenu', e => {
    const th = headAt(e); if (!th) return;
    const tb = th.closest('table'), i = th.cellIndex + 1, k = keyOf(th), mine = Object.keys(saved).filter(x => x.startsWith(tb.dataset.cw + '#'));
    const done = () => { draw(); save(); };
    e.colItems = [
      [icon('arrow-expand-horizontal') + ' اندازه این ستون به اندازه متن', () => { fit(tb, i); done(); }],
      [icon('arrow-expand-horizontal') + ' همه ستون‌ها به اندازه متن', () => { [...th.parentNode.cells].forEach(c => saved[tb.dataset.cw + '#' + (c.cellIndex + 1)] !== 0 && fit(tb, c.cellIndex + 1)); done(); }],
      [icon('eye-off') + ' پنهان کردن این ستون', () => { saved[k] = 0; done(); }],
      [icon('format-list-checks') + ' انتخاب ستون‌ها…', () => {  // tick list of every column: ticked = shown (hidden ones keep their header text in textContent)
        const cs = [...th.parentNode.cells].filter(c => c.textContent.trim() && !c.classList.contains('pk')), at = c => tb.dataset.cw + '#' + (c.cellIndex + 1);
        dialog('انتخاب ستون‌ها', cs.map(c => ({ key: 'c' + c.cellIndex, type: 'check', text: c.textContent.replace(/[▲▼]/g, '').trim(), value: saved[at(c)] !== 0 })), v => {
          if (!cs.some(c => v['c' + c.cellIndex])) { toast('دست‌کم یک ستون را نگه دارید'); throw 0; }
          cs.forEach(c => { if (!v['c' + c.cellIndex]) saved[at(c)] = 0; else if (saved[at(c)] === 0) delete saved[at(c)]; });
          done();
        }, { ok: 'نمایش' });
      }],
      ...(mine.some(x => saved[x] === 0) ? [[icon('eye') + ' نمایش ستون‌های پنهان', () => { mine.filter(x => saved[x] === 0).forEach(x => delete saved[x]); done(); }]] : []),
      [icon('refresh') + ' اندازه پیش‌فرض این ستون', () => { delete saved[k]; done(); }],
      ...(mine.length ? [[icon('refresh') + ' همه ستون‌ها پیش‌فرض', () => { mine.forEach(x => delete saved[x]); done(); }]] : [])];
  });
  draw();
})();

// ---- right-click menu inside a page: on a table row it selects the row and offers copy (+ edit for editable cells), then the page's
// own toolbar buttons (ویرایش، پرونده، حذف…) so nothing is page-specific. Headers keep «fit column»; text boxes keep the normal menu.
(() => {
  let menu = null;
  const close = () => { if (menu) { menu.remove(); menu = null; } };
  const text = c => c.innerText.trim();
  const copy = s => api('clip', { text: s }).then(() => toast('کپی شد ✓'));
  const pageButtons = () => [...document.querySelectorAll('#page .bar button')].filter(b => !b.disabled && b.offsetParent && text(b) && !b.closest('.dlg'));
  document.addEventListener('contextmenu', e => {
    close();
    if (e.defaultPrevented || !e.target.closest || !e.target.closest('#page, .dlg') || e.target.closest('input, textarea, select, .datepick')) return;
    const items = [...(e.colItems || [])], tr = e.target.closest('tbody tr[data-i]'), td = tr && e.target.closest('td');
    if (tr) {
      tr.dispatchEvent(new MouseEvent('click', { bubbles: true }));  // select the row, like a left click on it (never flips a tick cell)
      if (td && text(td)) items.push([icon('content-copy') + ' کپی «' + esc(text(td).length > 30 ? text(td).slice(0, 30) + '…' : text(td)) + '»', () => copy(text(td))]);
      items.push([icon('content-copy') + ' کپی کل ردیف', () => copy([...tr.cells].filter(c => !c.classList.contains('pk')).map(text).filter(Boolean).join('\t'))]);
      if (td && td.classList.contains('ed')) items.push([icon('pencil') + ' ویرایش این خانه', () => td.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }))]);
    }
    const btns = e.target.closest('.dlg') ? [] : pageButtons();  // in a dialog: row actions only
    if (items.length && btns.length) items.push(null);
    btns.forEach(b => items.push([b.innerHTML, () => b.click(), b.classList.contains('danger')]));
    if (!items.length) return;
    e.preventDefault();
    menu = $(`<div class="ctx"></div>`);
    items.forEach(it => {
      if (!it) return menu.append(document.createElement('hr'));
      const b = $(`<button type="button"${it[2] ? ' class="danger"' : ''}>${it[0]}</button>`);
      b.onclick = () => { close(); it[1](); };
      menu.append(b);
    });
    document.body.append(menu);
    const r = menu.getBoundingClientRect();
    menu.style.left = Math.max(4, Math.min(e.clientX - r.width, innerWidth - r.width - 4)) + 'px';  // RTL: opens to the left of the pointer
    menu.style.top = Math.max(4, Math.min(e.clientY, innerHeight - r.height - 4)) + 'px';
  });
  document.addEventListener('mousedown', e => { if (menu && !menu.contains(e.target)) close(); }, true);
  document.addEventListener('keydown', e => { if (menu && e.key === 'Escape') close(); });
  addEventListener('blur', close); document.addEventListener('scroll', close, true);
})();

// developer menu (1.9.0): Ctrl+Shift+U, admin login (checked in the exe), then: show/hide مالی on this PC (1.9.3) and every PC that reported its use
document.addEventListener('keydown', e => {
  if (!(e.ctrlKey && e.shiftKey && e.code === 'KeyU') || document.querySelector('.modal')) return;
  e.preventDefault();
  dialog('منوی توسعه‌دهنده', [{ key: 'user', label: 'نام کاربری' }, { key: 'pass', label: 'رمز', type: 'html', html: '<input name="pass" type="password" autocomplete="off">' }], async v => {
    await api('dev_login', v);
    setTimeout(() => {
      const d = dialog('منوی توسعه‌دهنده', [{ key: 'fin', type: 'check', text: 'نمایش منوی «مالی» در این رایانه', value: finOn() },
        { type: 'html', html: '<div class="devlist muted">فهرست رایانه‌ها در حال خواندن…</div>' }],
        x => { sessionStorage.setItem('fin', x.fin ? '1' : '0'); drawNav(); toast(x.fin ? 'منوی مالی نمایش داده شد ✓' : 'منوی مالی پنهان شد ✓');
          if (!x.fin && FIN.has((document.querySelector('#nav a.on') || {}).dataset?.id || '')) go('dashboard'); }, { ok: 'ذخیره' });
      d.querySelector('.dlg').classList.add('dev');
      const box = d.querySelector('.devlist');
      api('dev_usage', v).then(rows => {
        const td = x => `<td>${esc(x == null ? '' : String(x))}</td>`;
        box.outerHTML = rows.length ? `<div><b>رایانه‌هایی که برنامه را اجرا کرده‌اند (${fa(rows.length)})</b><div class="scroll"><table><thead><tr>${['رایانه', 'کاربر ویندوز', 'نسخه', 'اولین اجرا', 'آخرین اجرا', 'دفعات اجرا', 'ویندوز'].map(h => `<th>${h}</th>`).join('')}</tr></thead>
          <tbody>${rows.map(r => `<tr>${[r.pc, r.user, r.version, fa(r.first || ''), fa(r.last || ''), fa(r.starts || 0), r.os].map(td).join('')}</tr>`).join('')}</tbody></table></div></div>` : '<p class="muted">هنوز رایانه‌ای گزارش نداده است.</p>';
      }, err => { box.textContent = 'فهرست رایانه‌ها خوانده نشد: ' + err.message; });
    });
  }, { ok: 'ورود' });
});
