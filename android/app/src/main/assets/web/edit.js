// Phone edits (0.4.0; money, contractors, prices 0.5.0; letters, goods forms, gate passes 0.6.0). An edit is written to the phone's copy at once and queued in outbox.json as one op:
//   { id, at, who, kind, key, set, seen, title, st }   kind: att | piece | report | emp | rec (a register row, key {t, id}, del) | call (price/base pay)
//   | form (a letter or goods form with rows: args = the desktop save route's args, seen = {updated_at})
// set = only the fields the user changed, seen = what this phone showed for them. The queue is uploaded to the private repo
// (A.send); the main PC applies it when its app is open and refuses an op if one of those fields changed there meanwhile
// (dotnet\src\Phone.cs: the PC wins). st: wait (not sent yet) > sent > ok / refused, read back from phone_op in a newer copy.
// A newer copy replaces the file, so ops it does not have yet (wait/sent) are written into it again (replay).
// Loaded before app.js: q, esc, fa, num, day, draw come from there at call time.
'use strict';

const stampNow = () => new Date().toISOString().replace('T', ' ').slice(0, 19) + '.000000';
let outbox = [];
try { outbox = JSON.parse(A.get('outbox.json') || '[]'); } catch (e) { outbox = []; }
const saveBox = () => A.put('outbox.json', JSON.stringify(outbox));
const pending = () => outbox.filter(o => o.st === 'wait' || o.st === 'sent');
function x(sql, args) { const e = A.x(sql, JSON.stringify(args || [])); if (e) throw new Error(e); }
const en = s => String(s ?? '').replace(/[۰-۹]/g, d => '۰۱۲۳۴۵۶۷۸۹'.indexOf(d)).replace(/[٠-٩]/g, d => '٠١٢٣٤٥٦٧٨٩'.indexOf(d)).replace(/[٬,]/g, '').trim();

// empty, 0 and '' are the same; numbers by value; text trimmed (Phone.Same on the PC)
function norm(v) {
  if (v === true) v = 1; if (v === false) v = 0;
  if (v == null) return null;
  const s = String(v).trim();
  if (s === '') return null;
  return s.length < 16 && !isNaN(+s) ? (+s === 0 ? null : +s) : s;  // a card or شبا number is longer than a JS number is exact
}
const same = (a, b) => norm(a) === norm(b);

// ---------------------------------------------------------------- the phone copy's values (same fields as Phone.Current)
const EMP_FIELDS = ['first_name', 'last_name', 'national_id', 'father_name', 'personnel_no', 'job_title', 'contractor_id', 'mobile', 'gender', 'birth_date', 'birth_place', 'education', 'field_of_study', 'marital_status',
  'children', 'address', 'postal_code', 'hire_date', 'termination_date', 'referrer', 'card_no', 'iban', 'insurance_no', 'notes', 'active'];
const CUR = {
  att: k => { const r = q(`SELECT status, lunch FROM attendance WHERE employee_id = ? AND work_date LIKE ?`, [String(k.employee_id), k.date + '%'])[0];
              return { status: r ? r.status : null, lunch: r ? r.lunch : 0 }; },
  piece: k => Object.fromEntries(q(`SELECT work_item_id i, quantity n FROM piecework_entry WHERE employee_id = ? AND work_date LIKE ?`, [String(k.employee_id), k.date + '%']).map(r => ['q' + r.i, r.n])),
  piecenote: k => q(`SELECT MAX(notes) notes FROM piecework_entry WHERE employee_id = ? AND work_date LIKE ?`, [String(k.employee_id), k.date + '%'])[0],
  report: k => {
    const r = q(`SELECT id, headcount, transport_count, notes, problems FROM daily_report WHERE contractor_id = ? AND report_date LIKE ?`, [String(k.contractor_id), k.date + '%'])[0];
    if (!r) return {};
    const c = { headcount: r.headcount, transport: r.transport_count, notes: r.notes, problems: r.problems };
    q(`SELECT work_item_id i, quantity n FROM daily_report_line WHERE report_id = ?`, [String(r.id)]).forEach(l => c['l' + l.i] = l.n);
    return c;
  },
  emp: k => q(`SELECT ${EMP_FIELDS.join(', ')} FROM employee WHERE id = ?`, [String(k.id)])[0] || {},
  rec: k => q(`SELECT ${REC[k.t].cols.join(', ')} FROM ${k.t} WHERE id = ?`, [String(k.id)])[0] || {},
};
// register rows (Phone.Rec on the PC): table -> columns the phone may change
const REC = {
  advance: { name: 'مساعده', date: 'paid_on', cols: ['employee_id', 'paid_on', 'amount', 'account', 'notes'] },
  payment: { name: 'پرداخت', date: 'paid_on', cols: ['paid_on', 'payee', 'national_id', 'amount', 'method', 'account', 'ref_no', 'purpose', 'notes'] },
  expense: { name: 'هزینه', date: 'spent_on', cols: ['spent_on', 'ledger', 'person', 'account', 'category', 'title', 'qty', 'unit', 'unit_price', 'amount', 'notes'] },
  income: { name: 'درآمد', date: 'received_on', cols: ['received_on', 'kind', 'payer', 'amount', 'notes'] },
  contractor: { name: 'پیمانکار', cols: ['name', 'workshop_label', 'role', 'notes', 'active'] },
  gp_pass: { name: 'گیت پاس', cols: ['kind', 'national_id', 'first_name', 'last_name', 'id_no', 'father', 'unit', 'role', 'start_date', 'days', 'face_place', 'tracking', 'yellow', 'white', 'notes'] },
};
const tableCols = {};
function colsOf(t) { return tableCols[t] = tableCols[t] || q(`PRAGMA table_info(${t})`); }

// ---------------------------------------------------------------- write one op into the phone copy
const presentCount = (d, cid) => q(`SELECT count(*) n FROM attendance a JOIN employee e ON e.id = a.employee_id WHERE a.work_date LIKE ? AND a.status = 'present' AND e.contractor_id = ?`, [d + '%', String(cid)])[0].n;
const servicesFor = n => Math.ceil((+n || 0) / 5) || null;
/** Entry.SyncHeadcount of the PC: the day's «تعداد نفر» follows attendance until typed by hand. Without it the report op would be refused: the PC's number moved first. */
function syncHeadcount(date, cid, before) {
  const kind = KIND[String((q(`SELECT workshop_label l FROM contractor WHERE id = ?`, [String(cid)])[0] || {}).l || '').trim()];
  if (!kind) return;
  const k = { date, contractor_id: cid }, cur = CUR.report(k), now = presentCount(date, cid), had = +cur.headcount || 0;
  if (had === now || (had && had !== before)) return;
  const s = { headcount: now || null };
  if (kind === 'basket' && (!+cur.transport || +cur.transport === servicesFor(had))) s.transport = servicesFor(now);
  LOCAL.report(k, s);
}
const LOCAL = {
  att(k, s) {
    const a = [String(k.employee_id), k.date + '%'];
    if ('status' in s) {
      const cid = (q(`SELECT contractor_id c FROM employee WHERE id = ?`, [String(k.employee_id)])[0] || {}).c, before = cid && presentCount(k.date, cid);
      if (s.status === 'present') x(`INSERT OR IGNORE INTO attendance(work_date, employee_id, status, notes, lunch, created_at, updated_at) VALUES(?, ?, 'present', NULL, 0, ?, ?)`, [k.date, k.employee_id, stampNow(), stampNow()]);
      else x(`DELETE FROM attendance WHERE employee_id = ? AND work_date LIKE ?`, a);
      if (cid) syncHeadcount(k.date, cid, before);
    }
    if ('lunch' in s) x(`UPDATE attendance SET lunch = ? WHERE employee_id = ? AND work_date LIKE ?`, [s.lunch ? 1 : 0, ...a]);
  },
  piece(k, s) {
    for (const [f, v] of Object.entries(s)) {
      const a = [String(k.employee_id), k.date + '%', f.slice(1)];
      if (!norm(v)) { x(`DELETE FROM piecework_entry WHERE employee_id = ? AND work_date LIKE ? AND work_item_id = ?`, a); continue; }
      x(`UPDATE piecework_entry SET quantity = ? WHERE employee_id = ? AND work_date LIKE ? AND work_item_id = ?`, [+v, ...a]);
      x(`INSERT OR IGNORE INTO piecework_entry(work_date, employee_id, work_item_id, quantity, notes, created_at, updated_at) VALUES(?, ?, ?, ?, NULL, ?, ?)`, [k.date, k.employee_id, +f.slice(1), +v, stampNow(), stampNow()]);
    }
  },
  piecenote(k, s) { x(`UPDATE piecework_entry SET notes = ? WHERE employee_id = ? AND work_date LIKE ?`, [norm(s.notes) === null ? null : s.notes, String(k.employee_id), k.date + '%']); },
  report(k, s, o) {
    if (o && o.del) {  // «حذف گزارش» (1.2.2)
      const r = q(`SELECT id FROM daily_report WHERE contractor_id = ? AND report_date LIKE ?`, [String(k.contractor_id), k.date + '%'])[0];
      if (r) { x(`DELETE FROM daily_report_line WHERE report_id = ?`, [r.id]); x(`DELETE FROM daily_report WHERE id = ?`, [r.id]); }
      return;
    }
    x(`INSERT OR IGNORE INTO daily_report(report_date, contractor_id, headcount, transport_count, problems, notes, created_at, updated_at) VALUES(?, ?, NULL, NULL, NULL, NULL, ?, ?)`, [k.date, k.contractor_id, stampNow(), stampNow()]);
    const id = q(`SELECT id FROM daily_report WHERE contractor_id = ? AND report_date LIKE ?`, [String(k.contractor_id), k.date + '%'])[0].id;
    const col = { headcount: 'headcount', transport: 'transport_count', notes: 'notes', problems: 'problems' };
    for (const [f, v] of Object.entries(s)) {
      if (col[f]) { x(`UPDATE daily_report SET ${col[f]} = ? WHERE id = ?`, [norm(v), id]); continue; }
      const a = [id, +f.slice(1)];
      if (!norm(v)) { x(`DELETE FROM daily_report_line WHERE report_id = ? AND work_item_id = ?`, a); continue; }
      x(`UPDATE daily_report_line SET quantity = ? WHERE report_id = ? AND work_item_id = ?`, [+v, ...a]);
      x(`INSERT OR IGNORE INTO daily_report_line(report_id, work_item_id, quantity) VALUES(?, ?, ?)`, [...a, +v]);
    }
  },
  emp(k, s) {
    if (k.id < 0) x(`INSERT OR IGNORE INTO employee(id, national_id, name_key, first_name, last_name, active, created_at, updated_at) VALUES(?, ?, '', ?, ?, 1, ?, ?)`,
                    [k.id, s.national_id || '', s.first_name || '', s.last_name || '', stampNow(), stampNow()]);
    for (const [f, v] of Object.entries(s)) if (EMP_FIELDS.includes(f)) x(`UPDATE employee SET ${f} = ? WHERE id = ?`, [f === 'active' ? (v ? 1 : 0) : norm(v) === null ? null : String(v).trim(), k.id]);
  },
};

LOCAL.rec = (k, s, o) => {
  if (o && o.del) { x(`DELETE FROM ${k.t} WHERE id = ?`, [k.id]); return; }
  if (k.id < 0 && !q(`SELECT 1 x FROM ${k.t} WHERE id = ?`, [String(k.id)]).length) {
    const fill = { created_at: stampNow(), updated_at: stampNow(), source: 'phone', ledger: 'card', payee_kind: 'other', active: 1 };
    const need = colsOf(k.t).filter(c => c.name !== 'id' && c.notnull && c.dflt_value == null).map(c => c.name);
    const vals = need.map(c => s[c] ?? fill[c] ?? (/INT|FLOAT|REAL|BOOL/i.test((colsOf(k.t).find(z => z.name === c) || {}).type) ? 0 : ''));
    x(`INSERT INTO ${k.t}(id, ${need.join(', ')}) VALUES(?${', ?'.repeat(need.length)})`, [k.id, ...vals]);
  }
  for (const [f, v] of Object.entries(s)) if (REC[k.t].cols.includes(f)) x(`UPDATE ${k.t} SET ${f} = ? WHERE id = ?`, [norm(v) === null && f !== 'active' ? null : v, k.id]);
};
LOCAL.call = (k, s, o) => {  // dated prices and base pay: the PC works out the periods; the next copy shows them
  if (o && LOCAL_CALL[o.route]) LOCAL_CALL[o.route](o);
  if (o && o.route === 'weekly_set') setWeekly(o.args.id, o.args.on === 'True');
  if (o && o.route === 'exit_back') x(`UPDATE exit_item SET back_date = ? WHERE form_id = ? AND back_date IS NULL`, [o.args.date, o.args.id]);
};
// letters and goods forms: header columns (form arg -> column) and their rows
const FORM = {
  letter: { name: 'نامه', head: { date: 'letter_date', number: 'number', attachment: 'attachment', recipient_title: 'recipient_title', recipient_name: 'recipient_name', subject: 'subject',
                                  greeting: 'greeting', body: 'body', closing: 'closing', signer: 'signer', notes: 'notes' } },
  entry_form: { name: 'ورود کالا', head: { date: 'form_date', number: 'number', code: 'code', notes: 'notes' }, items: 'entry_item',
                cols: ['description', 'quantity', 'unit', 'registry', 'serial', 'notes'] },
  exit_form: { name: 'خروج موقت', head: { date: 'form_date', person: 'person', company: 'company', gate: 'gate', purpose: 'purpose', notes: 'notes' }, items: 'exit_item',
               cols: ['description', 'serial', 'quantity', 'unit', 'reason', 'out_date', 'back_date', 'notes'] },
};
function fillRow(t, id, vals) {  // insert a row the phone made, with every NOT NULL column filled
  if (q(`SELECT 1 x FROM ${t} WHERE id = ?`, [String(id)]).length) return;
  const fill = { created_at: stampNow(), updated_at: stampNow(), source: 'phone', ledger: 'card', payee_kind: 'other', active: 1, kind: 'staff', ...vals };
  const need = colsOf(t).filter(c => c.name !== 'id' && c.notnull && c.dflt_value == null).map(c => c.name);
  x(`INSERT INTO ${t}(id, ${need.join(', ')}) VALUES(?${', ?'.repeat(need.length)})`,
    [id, ...need.map(c => fill[c] ?? (/INT|FLOAT|REAL|BOOL/i.test((colsOf(t).find(z => z.name === c) || {}).type) ? 0 : ''))]);
}
LOCAL.form = (k, s, o) => {
  const f = FORM[k.t], a = o.args;
  const head = Object.entries(f.head).map(([arg, col]) => [col, arg === 'attachment' ? (a[arg] === 'True' ? 1 : 0) : norm(a[arg]) === null ? null : a[arg]]);
  if (k.id < 0) fillRow(k.t, k.id, Object.fromEntries(head));
  for (const [col, v] of head) x(`UPDATE ${k.t} SET ${col} = ? WHERE id = ?`, [v, k.id]);
  (a.items || []).forEach((it, n) => {
    if (it.id < 0) fillRow(f.items, it.id, { form_id: k.id, row_no: n + 1 });
    for (const c of f.cols) x(`UPDATE ${f.items} SET ${c} = ? WHERE id = ?`, [norm(it[c]) === null ? null : it[c], it.id]);
    x(`UPDATE ${f.items} SET row_no = ? WHERE id = ?`, [n + 1, it.id]);
  });
};  // dated prices and base pay: the PC works out the periods; the next copy shows them

/** A register row deleted on the phone; seen = the row as the phone showed it (the PC refuses if it changed there). */
function delRec(t, id, title) {
  const cur = CUR.rec({ t, id });
  LOCAL.rec({ t, id }, {}, { del: true });
  queue({ kind: 'rec', key: { t, id }, set: {}, seen: cur, del: true, title });
}
/** Ask before a delete, in the app's own dialog; go runs on «حذف». */
const sure = (text, go) => form(text, [], go, null, 'حذف');
/** Every field of a report / piece / attendance set empty: that thing is deleted (a report with del, so the PC removes the row too). */
const blank = cur => Object.fromEntries(Object.keys(cur).map(f => [f, null]));
function delReport(k, title) {
  const cur = CUR.report(k);
  if (!Object.keys(cur).length) return;
  const set = blank(cur);
  LOCAL.report(k, set, { del: true });
  queue({ kind: 'report', key: k, set, seen: cur, del: true, title });
}
const delPiece = (id, name) => edit('piece', { date: day, employee_id: id }, blank(CUR.piece({ date: day, employee_id: id })), `حذف تولید ${name} ${dayName(day)}`);
/** A route call that also shows on this phone at once (LOCAL_CALL); key.tmp = the id of a row it makes here. */
function act(route, args, title, key = {}) { const op = { kind: 'call', route, args, key, set: {}, seen: {}, title }; LOCAL_CALL[route](op); queue(op); }
/** A route call with no "before" (price_set, wage_set): last one applied wins, like typing it on the PC. */
function queueCall(route, args, title) { queue({ kind: 'call', route, args, key: {}, set: {}, seen: {}, title }); }
function queue(op) {
  outbox.push({ id: Date.now().toString(36) + Math.random().toString(36).slice(2, 8), at: stampNow(), who: who(), ...op, st: 'wait' });
  saveBox(); badge(); sendSoon();
}

/** Save `values` (field -> new value) for one thing: only the changed fields are written and queued. True when something changed. */
function edit(kind, key, values, title) {
  const cur = CUR[kind](key);
  const set = {}, seen = {};
  for (const [f, v] of Object.entries(values)) if (!same(v, cur[f])) { set[f] = v; seen[f] = cur[f] ?? null; }
  if (!Object.keys(set).length) return false;
  LOCAL[kind](key, set);  // throws (nothing queued) when the phone copy refuses it
  queue({ kind, key, set, seen, title });
  return true;
}

// ---------------------------------------------------------------- sending and results
let sending = false, sendTimer = null;
function sendSoon() { clearTimeout(sendTimer); sendTimer = setTimeout(send, 3000); }  // quick taps go in one file
function send() {
  const batch = outbox.filter(o => o.st === 'wait');
  if (sending || !batch.length) return;
  sending = true;
  const t = new Date().toISOString().replace(/\D/g, '').slice(0, 14);
  window.onSend = (st, text) => {
    sending = false;
    if (st === 'ok') { batch.forEach(o => { if (o.st === 'wait') o.st = 'sent'; }); saveBox(); }
    badge(st === 'ok' ? '' : 'ارسال نشد (اینترنت؟)');
    if (st === 'ok' && outbox.some(o => o.st === 'wait')) sendSoon();
  };
  A.send(`ops-${t}-${device()}.json`, JSON.stringify({ device: device(), who: who(), ops: batch.map(({ st, msg, ...o }) => o) }));
}

/** A new copy came: read the PC's answers, write the still-open ops into the copy again, drop old finished ones. */
function afterCopy() {
  const has = q(`SELECT 1 x FROM sqlite_master WHERE name = 'phone_op'`).length;
  for (const o of pending()) {
    const r = has && q(`SELECT status, msg FROM phone_op WHERE id = ?`, [o.id])[0];
    if (r) { o.st = r.status === 'ok' ? 'ok' : 'refused'; o.msg = r.msg; o.done = stampNow(); }
  }
  for (const o of pending()) try { LOCAL[o.kind](o.key, o.set, o); } catch (e) { /* the PC will say */ }
  const old = new Date(Date.now() - 3 * 864e5).toISOString().replace('T', ' ');
  outbox = outbox.filter(o => !(o.st === 'ok' && (o.done || o.at) < old) && !(o.st === 'gone'));
  saveBox(); badge(); send();
}

// ---------------------------------------------------------------- who and which phone
function device() { let d = localStorage.dev; if (!d) localStorage.dev = d = Math.random().toString(36).slice(2, 8); return d; }
function who() { return localStorage.who || ''; }
function askWho(then) {
  if (who()) return then();
  form('نام شما', [{ k: 'who', label: 'نام شما (کنار هر تغییر روی رایانه دیده می‌شود)' }], v => { if (!v.who.trim()) throw new Error('نام را بنویسید'); localStorage.who = v.who.trim(); then(); });
}

// ---------------------------------------------------------------- the queue button in the header
function badge(err) {
  const b = document.getElementById('box');
  if (!b) return;
  const w = pending().length, bad = outbox.filter(o => o.st === 'refused').length;
  b.hidden = !w && !bad && !err;
  b.className = bad || err ? 'badbtn' : '';
  b.textContent = err ? '⚠ ارسال نشد' : bad ? `${fa(bad)} انجام نشد` : `${fa(w)} در صف`;
}
const when = at => new Intl.DateTimeFormat('fa-IR', { month: 'long', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZone: 'Asia/Tehran' }).format(new Date(at.slice(0, 19).replace(' ', 'T') + 'Z'));
const ST = { wait: 'در صف ارسال', sent: 'ارسال شد؛ منتظر رایانه اصلی', ok: 'روی رایانه اصلی ثبت شد ✓', refused: 'انجام نشد' };
function showBox() {
  const bg = document.createElement('div'); bg.className = 'modal';
  const list = outbox.slice().reverse();
  bg.innerHTML = `<div class="card"><h3>تغییرات این گوشی</h3>
    <p class="msg">تغییرها وقتی برنامه روی رایانه اصلی باز باشد ثبت می‌شوند. اگر همان مورد روی رایانه عوض شده باشد، نسخه رایانه می‌ماند.</p>
    <div style="max-height:55vh;overflow:auto">${list.map(o => `<div class="row"><span>${esc(o.title)}<br><span class="m">${esc(when(o.at))}</span></span>
      <span class="${o.st === 'refused' ? 'bad' : 'm'}" style="text-align:left">${ST[o.st]}${o.msg ? '<br>' + esc(o.msg) : ''}</span></div>`).join('') || '<div class="m">تغییری نیست</div>'}</div>
    <div style="display:flex;gap:8px;margin-top:10px"><button class="primary" id="bxsend">ارسال الان</button><span style="flex:1"></span>
    ${outbox.some(o => o.st === 'refused') ? '<button id="bxclear">پاک کردن «انجام نشد»ها</button>' : ''}<button id="bxclose">بستن</button></div></div>`;
  document.body.append(bg);
  bg.onclick = e => { if (e.target === bg) bg.remove(); };
  $('#bxclose').onclick = () => bg.remove();
  $('#bxsend').onclick = () => { send(); bg.remove(); };
  const c = $('#bxclear'); if (c) c.onclick = () => { outbox = outbox.filter(o => o.st !== 'refused'); saveBox(); badge(); bg.remove(); };
}

// ---------------------------------------------------------------- a small form dialog
// fields: { k, label, type: text | num | date (Jalali text, ISO value) | list (text with suggestions) | select | area | check, value, options }
function form(title, fields, onSave, extra, okText) {
  const bg = document.createElement('div'); bg.className = 'modal';
  const inp = f => f.type === 'select' ? `<select data-k="${f.k}">${(f.options || []).map(([t, v]) => `<option value="${esc(v)}"${String(v) === String(f.value ?? '') ? ' selected' : ''}>${esc(t)}</option>`).join('')}</select>`
    : f.type === 'area' ? `<textarea data-k="${f.k}" rows="2">${esc(f.value ?? '')}</textarea>`
    : f.type === 'list' ? `<input data-k="${f.k}" list="dl-${f.k}" value="${esc(f.value ?? '')}"><datalist id="dl-${f.k}">${(f.options || []).map(o => `<option value="${esc(o)}">`).join('')}</datalist>`
    : f.type === 'date' ? `<input data-k="${f.k}" inputmode="numeric" placeholder="۱۴۰۵/۰۹/۲۰" value="${esc(f.value ? fa(toJal(f.value)) : '')}">`
    : f.type === 'check' ? `<input type="checkbox" data-k="${f.k}"${f.value ? ' checked' : ''}> ${esc(f.text || '')}`
    : `<input data-k="${f.k}" ${f.type === 'num' ? 'inputmode="decimal"' : ''} value="${esc(f.type === 'num' && f.value != null ? fa(f.value) : f.value ?? '')}">`;
  bg.innerHTML = `<div class="card form"><h3>${esc(title)}</h3><div style="max-height:62vh;overflow:auto">
    ${fields.map(f => `<label${f.type === 'check' ? ' class="chk"' : ''}>${esc(f.label)}${inp(f)}</label>`).join('')}</div>
    <p class="msg bad" id="fmsg"></p>
    <div style="display:flex;gap:8px">${extra ? `<button id="fextra">${esc(extra.text)}</button>` : ''}<span style="flex:1"></span><button id="fcancel">انصراف</button><button class="primary" id="fsave">${esc(okText || 'ثبت')}</button></div></div>`;
  document.body.append(bg);
  $('#fcancel').onclick = () => bg.remove();
  if (extra) $('#fextra').onclick = () => { bg.remove(); extra.onClick(); };
  $('#fsave').onclick = () => {
    try {
      const v = {};
      bg.querySelectorAll('[data-k]').forEach(i => {
        const f = fields.find(z => z.k === i.dataset.k);
        v[f.k] = f.type === 'check' ? (i.checked ? 1 : 0) : f.type === 'num' ? (en(i.value) === '' ? null : +en(i.value)) : i.value.trim();
        if (f.type === 'date' && v[f.k]) { v[f.k] = toIso(en(v[f.k])); if (!v[f.k]) throw new Error(`«${f.label}»: تاریخ را مثل ۱۴۰۵/۰۹/۲۰ بنویسید`); }
        if (f.type === 'num' && v[f.k] != null && (isNaN(v[f.k]) || v[f.k] < 0)) throw new Error(`«${f.label}»: فقط عدد مثبت`);
      });
      onSave(v); bg.remove(); draw();
    } catch (e) { $('#fmsg').textContent = e.message; }
  };
  return bg;
}

// ---------------------------------------------------------------- the edit buttons of each page (draw() calls this)
const KIND = { 'سبد باف': 'basket', 'بتن ریز': 'concrete' };
const monthBar = () => `<div class="day"><button data-m="-1">ماه قبل</button><b class="tap" data-goday>${esc(monthName(day))}</b><button data-m="1">ماه بعد</button></div>`;
const goDay = () => form('رفتن به تاریخ', [{ k: 'd', label: 'تاریخ (هر روزی، گذشته یا آینده)', type: 'date', value: day }], v => { if (!v.d) throw new Error('تاریخ را بنویسید'); day = v.d; }, null, 'نمایش');
/** People for a select: active first, then the inactive ones (their old entries are editable too). */
const peopleOpts = where => q(`SELECT e.id, e.first_name || ' ' || e.last_name name, e.national_id, e.active FROM employee e ${where || ''} ORDER BY e.active DESC, e.last_name, e.first_name`)
  .map(e => ({ ...e, text: e.name + (e.active ? '' : ' (غیرفعال)') }));
function reportForm(cid, cname, kind) {
  const k = { date: day, contractor_id: cid }, cur = CUR.report(k);
  const items = q(`SELECT id, title, unit FROM work_item WHERE per_person = 0 AND "group" IN (?1, 'consumption') AND (active = 1 OR id IN (SELECT l.work_item_id FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id WHERE r.contractor_id = ?2 AND r.report_date LIKE ?3)) ORDER BY sort, id`, [kind, String(cid), day + '%']);
  const isNew = !Object.keys(cur).length, n0 = isNew ? presentCount(day, cid) || null : cur.headcount;  // a new report starts from attendance, as on the PC
  const fields = [{ k: 'date', label: 'تاریخ گزارش', type: 'date', value: day }, { k: 'headcount', label: 'تعداد نفرات', type: 'num', value: n0 },
    ...(kind === 'basket' ? [{ k: 'transport', label: 'سرویس ایاب‌وذهاب', type: 'num', value: isNew ? servicesFor(n0) : cur.transport }] : []),
    ...items.map(i => ({ k: 'l' + i.id, label: `${i.title} (${i.unit})`, type: 'num', value: cur['l' + i.id] })),
    { k: 'problems', label: 'مشکلات', type: 'area', value: cur.problems }, { k: 'notes', label: 'توضیحات', type: 'area', value: cur.notes }];
  const del = Object.keys(cur).length ? { text: 'حذف گزارش', onClick: () => sure(`گزارش ${cname} – ${dayName(day)} با همه عددهایش حذف شود؟`, () => delReport(k, `حذف گزارش ${cname} ${dayName(day)}`)) } : null;
  askWho(() => {
    const f = form(`گزارش ${cname} – ${dayName(day)}`, fields, v => {
      const { date: to, ...vals } = v;
      if (!to) throw new Error('تاریخ را بنویسید');
      if (to !== day && Object.keys(CUR.report({ ...k, date: to })).length) throw new Error(`${dayName(to)} برای ${cname} گزارش دارد؛ همان را ویرایش کنید`);
      if (isNew) k.date = to;
      edit('report', k, vals, `گزارش ${cname} ${dayName(k.date)}`);
      if (to !== k.date) act('report_move', { contractor_id: cid, date: day, to }, `گزارش ${cname}: از ${dayName(day)} به ${dayName(to)}`);
      day = to;
    }, del);
    const h = f.querySelector('[data-k=headcount]'), t = f.querySelector('[data-k=transport]');
    if (t) h.oninput = () => { t.value = fa(servicesFor(en(h.value)) ?? ''); };
  });
}
function pieceForm(empId) {
  const items = q(`SELECT id, title, unit, "group" grp FROM work_item WHERE per_person = 1 AND (active = 1 OR id IN (SELECT work_item_id FROM piecework_entry WHERE work_date LIKE ?)) ORDER BY sort, id`, [day + '%']);
  const FLAGS = [['solo', 'تکی'], ['day_wage', 'روز مزد']].filter(([c]) => colsOf('piecework_entry').some(z => z.name === c));
  const groups = [...new Set(items.map(i => i.grp))];
  const emps = peopleOpts(`LEFT JOIN contractor c ON c.id = e.contractor_id WHERE c.workshop_label = 'محمودیان' OR c.name = 'محمودیان' OR e.id IN (SELECT employee_id FROM piecework_entry WHERE work_date LIKE '${day}%')`);
  const open = id => {
    const cur = id ? CUR.piece({ date: day, employee_id: id }) : {}, note = id ? CUR.piecenote({ date: day, employee_id: id }).notes : null;
    const flagOf = (e, g, c) => !!(q(`SELECT MAX(${c}) v FROM piecework_entry WHERE employee_id = ? AND work_date LIKE ? AND work_item_id IN (SELECT id FROM work_item WHERE "group" = ?)`, [String(e), day + '%', g])[0] || {}).v;
    const name = (emps.find(e => e.id == id) || {}).name || '';
    // «گروه برش» (PC 1.9.37): tick the people he cut with that day; the group's برش money is shared only among them
    const hasCrew = colsOf('piecework_entry').some(c => c.name === 'crew');
    const cutIn = `SELECT id FROM work_item WHERE "group" = 'rebar_cut'`;
    const cutters = hasCrew ? q(`SELECT p.employee_id id, MAX(p.crew) crew FROM piecework_entry p WHERE p.work_date LIKE ? AND p.work_item_id IN (${cutIn}) GROUP BY p.employee_id`, [day + '%']) : [];
    const crewOf = e => (cutters.find(c => c.id == e) || {}).crew || null;
    const crew0 = id ? crewOf(id) : null;
    const mates = cutters.filter(c => c.id != id && emps.some(e => e.id == c.id));
    const f = form(`تولید پرسنل – ${dayName(day)}`, [{ k: 'emp', label: 'پرسنل', type: 'select', value: id ?? '', options: [['— انتخاب کنید —', ''], ...emps.map(e => [e.text, e.id])] },
      ...groups.flatMap(g => [...items.filter(i => i.grp === g).map(i => ({ k: 'q' + i.id, label: `${i.title} (${i.unit})`, type: 'num', value: cur['q' + i.id] })),
        ...FLAGS.map(([c, t]) => ({ k: `f|${g}|${c}`, label: `${PRICE_GROUPS[g]}: ${t}`, type: 'check', value: id && flagOf(id, g, c) }))]),
      { k: 'notes', label: 'توضیحات', type: 'area', value: note },
      ...mates.map(m => ({ k: 'm' + m.id, label: `برش با هم: ${(emps.find(e => e.id == m.id) || {}).name}`, type: 'check', value: crew0 && m.crew == crew0 })),
      ...(Object.keys(cur).length ? [{ k: 'to', label: 'تاریخ (برای انتقال عوض کنید)', type: 'date', value: day }, { k: 'toemp', label: 'مال چه کسی است (برای انتقال عوض کنید)', type: 'select', value: id, options: emps.map(e => [e.text, e.id]) }] : [])], v => {
        if (!v.emp) throw new Error('پرسنل را انتخاب کنید');
        const { emp, to, toemp, ...rest } = v, moved = to !== undefined && (to !== day || +toemp !== +emp);
        if (to === '') throw new Error('تاریخ را بنویسید');
        if (moved && Object.keys(CUR.piece({ date: to, employee_id: +toemp })).length) throw new Error('این نفر در آن تاریخ تولید دارد؛ همان را ویرایش کنید');
        const vals = Object.fromEntries(Object.entries(rest).filter(([k]) => k[0] === 'q'));
        const pname = (emps.find(e => e.id == emp) || {}).name || name;
        const key = { date: day, employee_id: +emp }, has = g => items.some(i => i.grp === g && norm(vals['q' + i.id]));
        if (norm(v.notes) && !groups.some(has)) throw new Error('اول عدد کار را وارد کنید، بعد توضیحات');
        for (const g of groups) if (!has(g) && FLAGS.some(([c]) => v[`f|${g}|${c}`] && !flagOf(emp, g, c))) throw new Error(`${PRICE_GROUPS[g]}: اول عدد کار را وارد کنید، بعد تیک بزنید`);
        edit('piece', key, vals, `تولید ${pname} ${dayName(day)}`);
        if (groups.some(has)) edit('piecenote', key, { notes: v.notes }, `توضیحات تولید ${pname} ${dayName(day)}`);
        for (const g of groups) for (const [c, t] of FLAGS) {
          const on = !!v[`f|${g}|${c}`];
          if (has(g) && on !== flagOf(emp, g, c)) pieceFlag({ date: day, employee_id: +emp, group: g, flag: c, on: on ? '1' : '' }, `${t} ${PRICE_GROUPS[g]} ${pname} ${dayName(day)}: ${on ? 'روشن' : 'خاموش'}`);
        }
        const move = () => { if (moved && groups.some(has)) { act('piece_move', { date: day, employee_id: +emp, to, to_employee: +toemp }, `انتقال تولید ${pname} ${dayName(day)} به ${(emps.find(e => e.id == toemp) || {}).name} ${dayName(to)}`); day = to; } };
        if (!hasCrew) return move();
        const own = crewOf(+emp), picked = mates.filter(m => m.id != emp && rest['m' + m.id]).map(m => m.id);
        const n = picked.length ? own || Math.max(0, ...cutters.map(c => c.crew || 0)) + 1 : null;
        const want = new Map(cutters.filter(c => own && c.crew == own).map(c => [c.id, null]));  // his old group: out unless ticked
        [+emp, ...picked].forEach(e => want.set(e, n));
        if (!picked.length) want.set(+emp, null);
        for (const [e, c] of want) {
          if (same(c, crewOf(e))) continue;
          const nm = (emps.find(z => z.id == e) || {}).name || '';
          pieceFlag({ date: day, employee_id: e, group: 'rebar_cut', flag: 'crew', on: c == null ? '' : String(c) }, `گروه برش ${nm} ${dayName(day)}: ${c == null ? '—' : fa(c)}`);
        }
        move();
      }, id && Object.keys(cur).length ? { text: 'حذف', onClick: () => sure(`تولید ${name} در ${dayName(day)} حذف شود؟`, () => delPiece(id, name)) } : null);
    f.querySelector('[data-k=emp]').onchange = e => { f.remove(); open(e.target.value ? +e.target.value : null); };
  };
  askWho(() => open(empId));
}
function pieceFlag(args, title) { LOCAL_CALL.piece_flag({ args }); queueCall('piece_flag', args, title); }
function empForm(id) {
  const xe = id != null ? extraOf((q(`SELECT extra FROM employee WHERE id = ?`, [String(id)])[0] || {}).extra) : {};
  const cur = { ...(id != null ? CUR.emp({ id }) : { active: 1 }), cert: xe['ش ش'], father_place: xe['محل تولد پدر'], mother_place: xe['محل تولد مادر'] };
  const cons = q(`SELECT id, name FROM contractor WHERE active = 1 OR id = ? ORDER BY id`, [String(cur.contractor_id ?? 0)]);
  const L = { first_name: 'نام *', last_name: 'نام خانوادگی *', national_id: 'کد ملی *', personnel_no: 'شماره پرسنلی', job_title: 'سمت', mobile: 'موبایل', father_name: 'نام پدر', cert: 'شماره شناسنامه', gender: 'جنسیت',
    birth_date: 'تاریخ تولد', birth_place: 'محل تولد', father_place: 'محل تولد پدر', mother_place: 'محل تولد مادر', education: 'تحصیلات', field_of_study: 'رشته', marital_status: 'وضعیت تأهل', children: 'تعداد فرزند',
    hire_date: 'تاریخ استخدام', termination_date: 'تاریخ ترک کار', referrer: 'معرف', card_no: 'شماره کارت', iban: 'شبا', insurance_no: 'شماره بیمه', postal_code: 'کد پستی', address: 'آدرس', notes: 'توضیحات' };
  const fields = Object.entries(L).map(([k, label]) => ({ k, label, type: k === 'notes' || k === 'address' ? 'area' : k.endsWith('_date') ? 'date' : k === 'children' ? 'num' : 'text', value: cur[k] }));
  fields.splice(5, 0, { k: 'contractor_id', label: 'پیمانکار / کارگاه', type: 'select', value: cur.contractor_id ?? '', options: [['—', ''], ...cons.map(c => [c.name, c.id])] });
  if (id != null) fields.push({ k: 'active', label: 'وضعیت', type: 'check', text: 'فعال', value: !!cur.active });
  askWho(() => form(id != null ? 'ویرایش پرسنل' : 'پرسنل جدید', fields, v => {
    for (const k of ['national_id', 'mobile', 'personnel_no', 'cert', 'card_no', 'iban', 'insurance_no', 'postal_code']) v[k] = en(v[k]);
    if (!v.first_name || !v.last_name) throw new Error('نام و نام خانوادگی الزامی است');
    if (!/^\d{10}$/.test(v.national_id)) throw new Error('کد ملی باید ۱۰ رقم باشد');
    v.contractor_id = v.contractor_id === '' ? null : +v.contractor_id;
    const key = { id: id != null ? id : -Date.now() };
    if (id == null) v.active = 1;
    const { cert, father_place, mother_place, ...main } = v, name = v.first_name + ' ' + v.last_name;
    edit('emp', key, main, (id != null ? 'ویرایش ' : 'پرسنل جدید: ') + name);
    const more = Object.fromEntries(Object.entries({ cert, father_place, mother_place }).filter(([k, z]) => !same(z, cur[k])));
    if (Object.keys(more).length) act('employee_more', { id: key.id, ...more }, 'ویرایش ' + name);
  }));
}

function bindEdits(el) {
  el.querySelectorAll('[data-goday]').forEach(b => b.onclick = goDay);
  el.querySelectorAll('[data-att]').forEach(r => r.onclick = e => askWho(() => {
    const id = +r.dataset.att, name = r.dataset.name, lunch = e.target.closest('[data-lunch]');
    try {
      if (lunch) edit('att', { employee_id: id, date: day }, { lunch: lunch.dataset.lunch === '1' ? 0 : 1 }, `ناهار ${name} ${dayName(day)}`);
      else edit('att', { employee_id: id, date: day }, { status: r.dataset.st === 'present' ? null : 'present' }, `${r.dataset.st === 'present' ? 'غایب' : 'حاضر'}: ${name} ${dayName(day)}`);
      draw();
    } catch (err) { alertMsg(err.message); }
  }));
  el.querySelectorAll('[data-rep]').forEach(b => b.onclick = () => reportForm(+b.dataset.rep, b.dataset.name, b.dataset.kind));
  el.querySelectorAll('[data-piece]').forEach(b => b.onclick = () => pieceForm(b.dataset.piece ? +b.dataset.piece : null));
  // «حذف همه» of a day (1.2.2): every person's production, or every «حاضر»
  el.querySelectorAll('[data-delpiece]').forEach(b => b.onclick = () => askWho(() => {
    const per = q(`SELECT DISTINCT p.employee_id id, e.first_name || ' ' || e.last_name name FROM piecework_entry p JOIN employee e ON e.id = p.employee_id WHERE p.work_date LIKE ?`, [day + '%']);
    sure(`تولید پرسنل ${dayName(day)} (${fa(per.length)} نفر) حذف شود؟`, () => per.forEach(r => delPiece(r.id, r.name)));
  }));
  el.querySelectorAll('[data-delatt]').forEach(b => b.onclick = () => askWho(() => {
    const per = q(`SELECT a.employee_id id, e.first_name || ' ' || e.last_name name FROM attendance a JOIN employee e ON e.id = a.employee_id WHERE a.work_date LIKE ?`, [day + '%']);
    sure(`حضور ${fa(per.length)} نفر در ${dayName(day)} پاک شود؟ (همه غایب می‌شوند)`, () => per.forEach(r => edit('att', { employee_id: r.id, date: day }, { status: null }, `غایب: ${r.name} ${dayName(day)}`)));
  }));
  el.querySelectorAll('[data-emp]').forEach(b => b.onclick = () => empForm(b.dataset.emp === '' ? null : +b.dataset.emp));
  el.querySelectorAll('[data-con]').forEach(b => b.onclick = () => recForm('contractor', b.dataset.con === '' ? null : +b.dataset.con));
  bindFin(el); bindForms(el); bindMore(el);
}
function alertMsg(t) { const s = $('#stamp'); s.textContent = t; s.classList.add('bad'); setTimeout(() => { s.classList.remove('bad'); s.textContent = stamp(); }, 4000); }

// ---------------------------------------------------------------- Jalali <-> ISO (jalaali-js algorithm)
const div = (a, b) => ~~(a / b), mod = (a, b) => a - ~~(a / b) * b;
function jalCal(jy) {
  const br = [-61, 9, 38, 199, 426, 686, 756, 818, 1111, 1181, 1210, 1635, 2060, 2097, 2192, 2262, 2324, 2394, 2456, 3178];
  let leapJ = -14, jp = br[0], jump = 0;
  for (let i = 1; i < br.length; i++) { const jm = br[i]; jump = jm - jp; if (jy < jm) break; leapJ += div(jump, 33) * 8 + div(mod(jump, 33), 4); jp = jm; }
  const n = jy - jp;
  leapJ += div(n, 33) * 8 + div(mod(n, 33) + 3, 4);
  if (mod(jump, 33) === 4 && jump - n === 4) leapJ += 1;
  const gy = jy + 621, leapG = div(gy, 4) - div((div(gy, 100) + 1) * 3, 4) - 150;
  return { gy, march: 20 + leapJ - leapG };
}
function g2d(gy, gm, gd) {
  const d = div((gy + div(gm - 8, 6) + 100100) * 1461, 4) + div(153 * mod(gm + 9, 12) + 2, 5) + gd - 34840408;
  return d - div(div(gy + 100100 + div(gm - 8, 6), 100) * 3, 4) + 752;
}
function d2g(jdn) {
  let j = 4 * jdn + 139361631;
  j = j + div(div(4 * jdn + 183187720, 146097) * 3, 4) * 4 - 3908;
  const i = div(mod(j, 1461), 4) * 5 + 308, gd = div(mod(i, 153), 5) + 1, gm = mod(div(i, 153), 12) + 1;
  return [div(j, 1461) - 100100 + div(8 - gm, 6), gm, gd];
}
function j2iso(jy, jm, jd) {
  const r = jalCal(jy), g = d2g(g2d(r.gy, 3, r.march) + (jm - 1) * 31 - div(jm, 7) * (jm - 7) + jd - 1);
  return `${g[0]}-${String(g[1]).padStart(2, '0')}-${String(g[2]).padStart(2, '0')}`;
}
/** «1405/9/20» -> «2026-12-11»; null when it is not a real date. */
function toIso(t) {
  const m = /^(\d{4})[\/\-.](\d{1,2})[\/\-.](\d{1,2})$/.exec(t || '');
  if (!m || +m[2] < 1 || +m[2] > 12 || +m[3] < 1 || +m[3] > (+m[2] <= 6 ? 31 : 30)) return null;
  const iso = j2iso(+m[1], +m[2], +m[3]);
  return toJal(iso) === `${m[1]}/${m[2].padStart(2, '0')}/${m[3].padStart(2, '0')}` ? iso : null;  // 30 Esfand of a common year
}
function toJal(iso) {
  const p = Object.fromEntries(new Intl.DateTimeFormat('en-US-u-ca-persian-nu-latn', { year: 'numeric', month: '2-digit', day: '2-digit', timeZone: 'UTC' })
    .formatToParts(new Date(String(iso).slice(0, 10) + 'T12:00:00Z')).map(x => [x.type, x.value]));
  return `${p.year.replace(/\D/g, '')}/${p.month}/${p.day}`;
}

// ---------------------------------------------------------------- «مالی» page: advances, payments, expenses, income, prices
let finTab = 'advance';
const FIN_TABS = [['advance', 'مساعده'], ['payment', 'پرداخت'], ['expense', 'هزینه'], ['income', 'درآمد'], ['pay', 'حقوق'], ['payday', 'روز پرداخت'], ['price', 'قیمت‌ها'], ['st', 'صورت وضعیت'], ['tax', 'فایل مالیاتی']];
const PRICE_GROUPS = { basket: 'سبد بافی', concrete: 'بتن ریزی', rebar_cut: 'برش میلگرد', stirrup: 'خاموت', box_weld: 'فول جوش باکس', box_assembly: 'مونتاژ باکس' };
const today = () => new Date().toISOString().slice(0, 10);
function finPage() {
  let h = `<div class="actions">${FIN_TABS.map(([k, t]) => `<button data-fintab="${k}"${k === finTab ? ' class="primary"' : ''}>${t}</button>`).join('')}</div>`;
  if (finTab === 'price') return h + pricePage();
  if (finTab === 'pay') return h + (payView() || payPage());
  if (finTab === 'payday') return h + payDayPage();
  if (finTab === 'st') return h + stPage();
  if (finTab === 'tax') return h + taxPage();
  const r = REC[finTab], mk = monthKey(day);
  h += `${monthBar()}`;
  const label = { advance: `(SELECT first_name || ' ' || last_name FROM employee WHERE id = t.employee_id)`, payment: 'payee', expense: `coalesce(title, category, person, '')`, income: `coalesce(payer, kind, '')` }[finTab];
  const sub = { advance: `coalesce(notes, '')`, payment: `coalesce(purpose, '')`, expense: `coalesce(category, '')`, income: `coalesce(kind, '')` }[finTab];
  const rc = q(`SELECT 1 x FROM sqlite_master WHERE name = 'receipt'`).length ? `(SELECT count(*) FROM receipt WHERE owner = '${finTab}' AND owner_id = t.id)` : '0';
  const rows = q(`SELECT id, ${r.date} d, amount, ${label} lbl, ${sub} sub, ${rc} rc FROM ${finTab} t WHERE ${r.date} BETWEEN ? AND ? ORDER BY ${r.date} DESC, id DESC`, [addDays(day, -40), addDays(day, 40)])
    .filter(x => monthKey(String(x.d).slice(0, 10)) === mk);
  const sum = rows.reduce((a, x) => a + (+x.amount || 0), 0);
  h += `<div class="actions"><button data-new="${finTab}">+ ${r.name} جدید</button></div>
    <p class="msg">${num(rows.length)} مورد · جمع ${num(sum)} ریال · برای ویرایش یا حذف روی هر ردیف بزنید</p>
    <div class="card">${rows.map(x => `<div class="row tap" data-rec="${finTab}:${x.id}"><span>${esc(x.lbl || '—')}<br><span class="m">${esc(fa(toJal(x.d)))}${x.sub ? ' · ' + esc(x.sub) : ''}</span></span><b>${num(x.amount)}<br><span class="chip" data-rcpt="${finTab}:${x.id}">${x.rc ? '📎 ' + fa(x.rc) : '+ رسید'}</span></b></div>`).join('') || '<div class="m">در این ماه چیزی ثبت نشده</div>'}</div>`;
  return h;
}
function pricePage() {
  const items = q(`SELECT w.id, w."group" g, w.title, w.unit, (SELECT unit_price FROM price p WHERE p.work_item_id = w.id AND p.effective_from <= ?1 AND (p.effective_to IS NULL OR p.effective_to >= ?1) ORDER BY p.id DESC LIMIT 1) price
                   FROM work_item w WHERE w.active = 1 AND w."group" IN (${Object.keys(PRICE_GROUPS).map(g => `'${g}'`).join(',')}) ORDER BY w.sort, w.id`, [today()]);
  const wages = q(`SELECT e.id, e.first_name || ' ' || e.last_name name, (SELECT daily_wage FROM wage_rate w WHERE w.employee_id = e.id AND w.effective_from <= ?1 AND (w.effective_to IS NULL OR w.effective_to >= ?1)
                   ORDER BY w.effective_from DESC, w.id DESC LIMIT 1) daily, e.active FROM employee e JOIN contractor c ON c.id = e.contractor_id AND c.workshop_label = 'محمودیان' WHERE e.active = 1 OR e.id IN (SELECT employee_id FROM wage_rate) ORDER BY e.active DESC, e.last_name`, [today()]);
  return `<p class="msg">قیمت امروز · روی هر ردیف بزنید: همه قیمت‌های گذشته و آینده‌اش را می‌بینید و ویرایش می‌کنید</p>
    <div class="card"><h2>قیمت کارها (ریال)</h2>${items.map(i => `<div class="row tap" data-price="${i.id}" data-name="${esc(i.title)}" data-v="${i.price ?? ''}"><span>${esc(i.title)}<br><span class="m">${esc(PRICE_GROUPS[i.g])} · هر ${esc(i.unit)}</span></span><b>${i.price == null ? '—' : num(i.price)}</b></div>`).join('')}</div>
    ${wages.length ? `<div class="card"><h2>حقوق پایه محمودیان (روزانه، ریال)</h2>${wages.map(w => `<div class="row tap" data-wage="${w.id}" data-name="${esc(w.name)}" data-v="${w.daily ?? ''}"><span>${esc(w.name)}${w.active ? '' : ' <span class="m">(غیرفعال)</span>'}</span><b>${w.daily == null ? '—' : num(w.daily)}</b></div>`).join('')}</div>` : ''}
    <div class="card"><h2>سرویس ایاب‌وذهاب</h2><div class="row tap" data-svc><span>قیمت هر سرویس (ریال)</span><b>${num(servicePrice())}</b></div></div>`;
}
const servicePrice = () => +(q(`SELECT value v FROM app_setting WHERE key = 'service_price'`)[0] || {}).v || 0;
const setSetting = (k, v) => x(`INSERT OR REPLACE INTO app_setting(key, value) VALUES(?, ?)`, [k, JSON.stringify(v)]);
const serviceForm = () => askWho(() => form('سرویس ایاب‌وذهاب', [{ k: 'p', label: 'قیمت هر سرویس (ریال)', type: 'num', value: servicePrice() }], v => {
  if (v.p == null) throw new Error('مبلغ را بنویسید');
  if (v.p !== servicePrice()) act('settings_save', { service_price: String(v.p) }, `قیمت سرویس: ${num(v.p)}`);
}));
/** A dialog with a list: rows [html, onTap], buttons [text, onTap] */
function listBox(title, rows, buttons) {
  const bg = document.createElement('div'); bg.className = 'modal';
  bg.innerHTML = `<div class="card"><h3>${esc(title)}</h3><div style="max-height:60vh;overflow:auto">${rows.map(([h], i) => `<div class="row tap" data-i="${i}">${h}</div>`).join('') || '<div class="m">چیزی ثبت نشده</div>'}</div>
    <div style="display:flex;gap:8px;margin-top:10px">${buttons.map(([t], i) => `<button data-b="${i}">${esc(t)}</button>`).join('')}<span style="flex:1"></span><button data-close>بستن</button></div></div>`;
  document.body.append(bg);
  bg.onclick = e => { const r = e.target.closest('[data-i]'), b = e.target.closest('[data-b]');
    if (r) { bg.remove(); rows[r.dataset.i][1](); } else if (b) { bg.remove(); buttons[b.dataset.b][1](); } else if (e.target === bg || e.target.closest('[data-close]')) bg.remove(); };
}
// every period of a price / a base pay (rate_edit, PC 1.9.78)
const RATE = { price: ['price', 'work_item_id', 'unit_price'], wage: ['wage_rate', 'employee_id', 'daily_wage'] };
const ratesOf = (t, own) => q(`SELECT id, ${RATE[t][2]} v, substr(effective_from, 1, 10) a, substr(effective_to, 1, 10) b, notes FROM ${RATE[t][0]} WHERE ${RATE[t][1]} = ? AND (effective_to IS NULL OR effective_to >= effective_from) ORDER BY effective_from, id`, [String(own)]);
function rateList(t, own, name, now) {
  listBox(name, ratesOf(t, own).reverse().map(r => [`<span>${esc(fa(toJal(r.a)))} تا ${r.b ? esc(fa(toJal(r.b))) : 'امروز به بعد'}<br><span class="m">${esc(r.notes || '')}</span></span><b>${num(r.v)}</b>`, () => rateForm(t, own, name, r)]),
    [['+ مبلغ جدید از یک تاریخ', () => (t === 'price' ? priceForm : wageForm)(own, name, now)]]);
}
function rateForm(t, own, name, r) {
  if (r.id < 0) return alertMsg('این مبلغ هنوز روی رایانه اصلی ثبت نشده؛ بعد از ثبت ویرایش کنید');
  const title = `${t === 'price' ? 'قیمت' : 'حقوق پایه'} ${name}`;
  askWho(() => form(`ویرایش ${title}`, [{ k: 'v', label: 'مبلغ (ریال)', type: 'num', value: r.v }, { k: 'a', label: 'از تاریخ', type: 'date', value: r.a }, { k: 'b', label: 'تا تاریخ (خالی = تا تغییر بعدی)', type: 'date', value: r.b },
    { k: 'n', label: 'توضیحات', value: r.notes }], v => {
      if (!v.v) throw new Error('مبلغ را بنویسید');
      act('rate_edit', { t, id: r.id, value: String(v.v), start: v.a, end: v.b || null, notes: v.n }, `${title}: ${num(v.v)} از ${v.a ? fa(toJal(v.a)) : ''}`);
    }, { text: 'حذف', onClick: () => sure(`${title}: ${num(r.v)} از ${fa(toJal(r.a))} حذف شود؟ بازه کناری جای آن را می‌گیرد.`, () => act('rate_edit', { t, id: r.id, del: 'True' }, `حذف ${title}: ${num(r.v)} از ${fa(toJal(r.a))}`)) }));
}
function recForm(t, id) {
  const r = REC[t], cur = id != null ? CUR.rec({ t, id }) : { [r.date]: day, ledger: 'card', active: 1 };
  const emps = () => peopleOpts();
  if (t === 'advance' && id != null) Object.assign(cur, q(`SELECT * FROM advance WHERE id = ?`, [String(id)])[0]);
  const distinct = (col, tb) => q(`SELECT DISTINCT ${col} v FROM ${tb} WHERE ${col} IS NOT NULL ORDER BY ${col}`).map(x => x.v);
  const F = {
    advance: () => [{ k: 'paid_on', label: 'تاریخ', type: 'date' }, { k: 'employee_id', label: 'پرسنل', type: 'select', options: [['— انتخاب کنید —', ''], ...emps().map(e => [e.text, e.id])] },
      { k: 'amount', label: 'مبلغ (ریال)', type: 'num' }, { k: 'account', label: 'حساب / کارت' }, { k: 'receipt', label: 'رسید (شماره پیگیری)' },
      ...(id > 0 ? [{ k: 'deducted_on', label: '', type: 'check', text: 'کسر شد (جای دیگر تسویه شده؛ از حقوق کم نمی‌شود)' }] : []), { k: 'notes', label: 'توضیحات', type: 'area' }],
    payment: () => [{ k: 'paid_on', label: 'تاریخ', type: 'date' }, { k: 'payee', label: 'گیرنده (پرسنل، پیمانکار یا نام دیگر)', type: 'list',
        options: [...emps().map(e => `${e.name} – ${e.national_id}`), ...distinct('name', 'contractor')] }, { k: 'national_id', label: 'کد ملی گیرنده' },
      { k: 'amount', label: 'مبلغ (ریال)', type: 'num' }, { k: 'method', label: 'روش پرداخت', type: 'list', options: ['کارت به کارت', 'نقد', 'چک', 'حواله', 'پایا', 'ساتنا'] },
      { k: 'account', label: 'شماره کارت / حساب' }, { k: 'ref_no', label: 'شماره پیگیری' }, { k: 'purpose', label: 'بابت' }, { k: 'notes', label: 'توضیحات', type: 'area' }],
    expense: () => [{ k: 'spent_on', label: 'تاریخ', type: 'date' }, { k: 'ledger', label: 'دفتر', type: 'select', options: [['هزینه کارت', 'card'], ['هزینه مالیاتی', 'tax']] },
      { k: 'title', label: 'شرح' }, { k: 'category', label: 'گروه', type: 'list', options: distinct('category', 'expense') }, { k: 'person', label: 'شخص' },
      { k: 'qty', label: 'تعداد', type: 'num' }, { k: 'unit', label: 'واحد' }, { k: 'unit_price', label: 'فی (ریال)', type: 'num' },
      { k: 'amount', label: 'مبلغ (ریال)', type: 'num' }, { k: 'account', label: 'حساب' }, { k: 'notes', label: 'توضیحات', type: 'area' }],
    income: () => [{ k: 'received_on', label: 'تاریخ', type: 'date' }, { k: 'kind', label: 'نوع', type: 'list', options: distinct('kind', 'income') }, { k: 'payer', label: 'پرداخت‌کننده' },
      { k: 'amount', label: 'مبلغ (ریال)', type: 'num' }, { k: 'notes', label: 'توضیحات', type: 'area' }],
    contractor: () => [{ k: 'name', label: 'نام *' }, { k: 'workshop_label', label: 'عنوان کارگاه', type: 'list', options: ['سبد باف', 'بتن ریز', 'محمودیان', ...distinct('workshop_label', 'contractor')].filter((v, i, a) => a.indexOf(v) === i) },
      { k: 'role', label: 'نقش / کار' }, { k: 'notes', label: 'توضیحات', type: 'area' }, ...(id != null ? [{ k: 'active', label: 'وضعیت', type: 'check', text: 'فعال' }] : [])],
  };
  const fields = F[t]().map(f => ({ ...f, value: cur[f.k] }));
  const what = v => t === 'contractor' ? v.name : `${v.amount ? num(v.amount) + ' ریال' : ''}`;
  const canDel = id != null && t !== 'contractor';
  askWho(() => form((id != null ? 'ویرایش ' : '') + r.name + (id != null ? '' : ' جدید'), fields, v => {
    if (t === 'contractor' ? !v.name : !v.amount) throw new Error(t === 'contractor' ? 'نام الزامی است' : 'مبلغ را بنویسید');
    if (r.date && !v[r.date]) throw new Error('تاریخ را بنویسید');
    if (t === 'advance' && !v.employee_id) throw new Error('پرسنل را انتخاب کنید');
    if (t === 'payment' && !v.payee) throw new Error('گیرنده را بنویسید');
    if (v.employee_id !== undefined) v.employee_id = v.employee_id === '' ? null : +v.employee_id;
    if (v.national_id) v.national_id = en(v.national_id);
    const key = { t, id: id != null ? id : -Date.now() }, title = `${r.name} ${what(v)}${r.date ? ' ' + fa(toJal(v[r.date])) : ''}`.trim();
    const { receipt, deducted_on, ...main } = v;
    if (t === 'advance' && id != null) delete main.employee_id;
    edit('rec', key, main, title);
    if (t !== 'advance') return;
    if (id != null && !same(v.employee_id, cur.employee_id)) act('adv_save', { id, key: 'employee_id', text: String(v.employee_id) }, title + ': تغییر نفر');
    if (!same(receipt, cur.receipt)) act('adv_save', { id: key.id, key: 'receipt', text: en(receipt) }, title + ': رسید');
    if (id > 0 && !!deducted_on !== !!cur.deducted_on) act('set_deducted', { ids: [id], deducted: deducted_on ? 'True' : 'False' }, title + (deducted_on ? ': کسر شد' : ': کسر نشده'));
  }, canDel ? { text: 'حذف', onClick: () => form(`این ${r.name} حذف شود؟`, [], () => delRec(t, id, `حذف ${r.name} ${what(cur)}`), null, 'بله، حذف شود') } : null));
}
function priceForm(id, name, v) {
  askWho(() => form(`قیمت جدید: ${name}`, [{ k: 'price', label: `قیمت فعلی ${v ? num(v) : '—'} · قیمت جدید (ریال)`, type: 'num' }, { k: 'start', label: 'از تاریخ', type: 'date', value: today() },
    { k: 'group', label: '', type: 'check', text: 'همه کارهای همین گروه' }, { k: 'notes', label: 'توضیحات' }], f => {
      if (!f.price) throw new Error('قیمت را بنویسید');
      act('price_set', { id, price: String(f.price), start: f.start, end: null, group: f.group ? 'True' : 'False', notes: f.notes }, `قیمت ${name}: ${num(f.price)} از ${fa(toJal(f.start))}`);
    }));
}
function wageForm(id, name, v) {
  askWho(() => form(`حقوق پایه: ${name}`, [{ k: 'value', label: `مزد روزانه فعلی ${v ? num(v) : '—'} · مزد روزانه جدید (ریال)`, type: 'num' }, { k: 'start', label: 'از تاریخ', type: 'date', value: today() }], f => {
    if (!f.value) throw new Error('مبلغ را بنویسید');
    act('wage_set', { employee_id: id, key: 'daily', value: String(f.value), start: f.start }, `حقوق پایه ${name}: ${num(f.value)} از ${fa(toJal(f.start))}`);
  }));
}
// ---------------------------------------------------------------- «فرم‌ها» page: letters, goods in, goods out, gate passes
let formTab = 'letter', formFilter = '';
const FORM_TABS = [['letter', 'نامه'], ['entry_form', 'ورود کالا'], ['exit_form', 'خروج موقت'], ['gp_pass', 'گیت پاس'], ['gp_medical', 'طب کار'], ['gp_class', 'کلاس ایمنی'], ['asset', 'اموال']];
function formsPage() {
  let h = `<div class="actions">${FORM_TABS.map(([k, t]) => `<button data-formtab="${k}"${k === formTab ? ' class="primary"' : ''}>${t}</button>`).join('')}</div>
    <div class="actions"><button data-newform="${formTab}">+ ${FORM_TABS.find(z => z[0] === formTab)[1]} جدید</button></div>
    <input type="search" id="find2" placeholder="جستجو" value="${esc(formFilter)}">`;
  const rows = {
    letter: () => q(`SELECT id, letter_date d, coalesce(number, '') no, coalesce(subject, '') a, coalesce(recipient_title, '') || ' ' || coalesce(recipient_name, '') b FROM letter ORDER BY letter_date DESC, id DESC`),
    entry_form: () => q(`SELECT f.id, f.form_date d, coalesce(f.code, f.number, '') no, coalesce(group_concat(i.description, '، '), '') a, coalesce(f.notes, '') b FROM entry_form f LEFT JOIN entry_item i ON i.form_id = f.id
                        GROUP BY f.id ORDER BY f.form_date DESC, f.id DESC`),
    exit_form: () => q(`SELECT f.id, f.form_date d, '' no, coalesce(group_concat(i.description, '، '), '') a, f.person || coalesce(' · ' || f.company, '') ||
                        CASE WHEN sum(i.back_date IS NULL AND i.id IS NOT NULL) > 0 THEN ' · بیرون' ELSE ' · عودت شد' END b FROM exit_form f LEFT JOIN exit_item i ON i.form_id = f.id GROUP BY f.id ORDER BY f.form_date DESC, f.id DESC`),
    gp_pass: () => q(`SELECT id, NULL d, national_id no, coalesce(first_name, '') || ' ' || coalesce(last_name, '') a, CASE kind WHEN 'guest' THEN 'مهمان' ELSE 'لیست اصلی' END || coalesce(' · ' || role, '') || coalesce(' · از ' || start_date, '') b
                      FROM gp_pass ORDER BY kind DESC, last_name, first_name`),
    gp_medical: () => q(`SELECT id, NULL d, coalesce(national_id, '') no, coalesce(name, '') a, 'انقضا ' || coalesce(expiry, '—') || coalesce(' · ' || company, '') b FROM gp_medical ORDER BY id DESC`),
    asset: () => assetRows(),
    gp_class: () => q(`SELECT id, NULL d, coalesce(national_id, '') no, coalesce(name, '') a, 'کلاس ' || coalesce(class_date, '—') || coalesce(' · ' || notes, '') b FROM gp_class ORDER BY id DESC`),
  }[formTab]();
  const f = formFilter.trim(), shown = f ? rows.filter(r => `${r.no} ${r.a} ${r.b}`.includes(f) || fa(`${r.no}`).includes(f)) : rows;
  return h + `<p class="msg">${num(shown.length)} مورد · برای ویرایش روی هر ردیف بزنید</p><div class="card">${shown.map(r => `<div class="row tap" data-form="${formTab}:${r.id}">
    <span>${esc(r.a || '—')}<br><span class="m">${esc(r.b)}</span></span><span class="m" style="text-align:left">${r.no !== '' ? esc(fa(r.no)) + '<br>' : ''}${r.d ? esc(fa(toJal(r.d))) : ''}</span></div>`).join('') || '<div class="m">چیزی نیست</div>'}</div>`;
}
function formEdit(t, id) {
  if (t === 'gp_pass') return gpForm(id);
  if (t === 'asset') return assetForm(id);
  if (t === 'gp_medical' || t === 'gp_class') return gpDocForm(t, id);
  const f = FORM[t], cur = id != null ? q(`SELECT * FROM ${t} WHERE id = ?`, [String(id)])[0] : null;
  const items = f.items ? (id != null ? q(`SELECT * FROM ${f.items} WHERE form_id = ? ORDER BY row_no, id`, [String(id)]) : []) : [];
  const head = Object.fromEntries(Object.entries(f.head).map(([arg, col]) => [arg, cur ? cur[col] : null]));
  if (!cur) { head.date = today(); if (t === 'letter') { head.signer = 'mahmoudian'; } if (t === 'exit_form') { head.gate = 'مشترک/19'; head.purpose = 'جهت تعمیر و عودت'; } }
  const H = {
    letter: [{ k: 'date', label: 'تاریخ', type: 'date' }, { k: 'number', label: 'شماره (خالی = شماره بعدی)', type: 'num' },
      { k: 'signer', label: 'امضاکننده', type: 'select', options: [['عنایت اله محمودیان مهر', 'mahmoudian'], ['احمدرضا کاروان', 'karvan']] },
      { k: 'recipient_title', label: 'عنوان گیرنده' }, { k: 'recipient_name', label: 'نام گیرنده' }, { k: 'subject', label: 'موضوع *' }, { k: 'greeting', label: 'سلام / خطاب' },
      { k: 'body', label: 'متن نامه', type: 'area' }, { k: 'closing', label: 'پایان' }, { k: 'attachment', label: '', type: 'check', text: 'پیوست دارد' }, { k: 'notes', label: 'یادداشت' }],
    entry_form: [{ k: 'date', label: 'تاریخ', type: 'date' }, { k: 'number', label: 'شماره فرم *', type: 'num' }, { k: 'code', label: 'کد فرم (خالی = خودکار)' }, { k: 'notes', label: 'توضیحات' }],
    exit_form: [{ k: 'date', label: 'تاریخ', type: 'date' }, { k: 'person', label: 'نماینده *' }, { k: 'company', label: 'شرکت' }, { k: 'gate', label: 'گیت' }, { k: 'purpose', label: 'منظور' }, { k: 'notes', label: 'توضیحات' }],
  }[t].map(z => ({ ...z, value: z.k === 'attachment' ? !!head.attachment : head[z.k] }));
  const IL = { description: 'شرح کالا', quantity: 'تعداد', unit: 'واحد', serial: 'سریال', reason: 'علت', registry: 'شماره ثبت', out_date: 'تاریخ خروج', back_date: 'تاریخ عودت', notes: 'توضیحات' };
  const rowsAll = [...items, ...Array.from({ length: 3 }, () => ({ id: null }))];
  const itemFields = f.items ? rowsAll.flatMap((it, n) => f.cols.map(c => ({ k: `i${n}_${c}`, label: `ردیف ${fa(n + 1)} – ${IL[c]}`, type: c === 'quantity' ? 'num' : c.endsWith('_date') ? 'date' : 'text', value: it[c] }))) : [];
  const extra = t === 'exit_form' && id != null && items.some(i => !i.back_date) ? { text: 'عودت شد', onClick: () => askWho(() => {
    queueCall('exit_back', { id, date: today() }, `عودت کالاهای خروج موقت ${fa(toJal(cur.form_date))} – ${cur.person}`); LOCAL.call({}, {}, { route: 'exit_back', args: { id, date: today() } }); draw(); }) } : null;
  askWho(() => form((id != null ? 'ویرایش ' : '') + f.name + (id != null ? '' : ' جدید'), [...H, ...itemFields], v => {
    const args = {};
    for (const arg of Object.keys(f.head)) args[arg] = arg in v ? v[arg] : head[arg];
    if (t === 'letter') { if (!v.subject) throw new Error('موضوع نامه را بنویسید'); args.attachment = v.attachment ? 'True' : 'False'; args.number = v.number == null ? (cur ? cur.number : null) : v.number; }
    if (t === 'entry_form' && v.number == null) throw new Error('شماره فرم را بنویسید');
    if (t === 'exit_form' && !v.person) throw new Error('نام نماینده را بنویسید');
    if (!args.date) throw new Error('تاریخ را بنویسید');
    for (const k of ['number']) if (args[k] != null) args[k] = String(args[k]);
    if (f.items) {
      args.items = rowsAll.map((it, n) => {
        const r = { id: it.id ?? -(Date.now() * 10 + n) };
        for (const c of f.cols) r[c] = v[`i${n}_${c}`];
        if (r.quantity != null) r.quantity = String(r.quantity);
        return r;
      }).filter(r => r.id > 0 || r.description || r.serial);
      if (!args.items.length) throw new Error('حداقل یک ردیف کالا بنویسید');
    }
    const key = { t, id: id != null ? id : -Date.now() };
    const op = { kind: 'form', key, args, set: {}, seen: cur ? { updated_at: cur.updated_at } : {}, title: `${f.name} ${fa(toJal(args.date))}${t === 'letter' ? ' – ' + args.subject : t === 'exit_form' ? ' – ' + args.person : ' شماره ' + fa(args.number)}` };
    LOCAL.form(key, {}, op);
    queue(op);
  }, extra));
}
function gpForm(id) {
  const cur = id != null ? q(`SELECT * FROM gp_pass WHERE id = ?`, [String(id)])[0] : { kind: 'staff' };
  const L = [['first_name', 'نام'], ['last_name', 'نام خانوادگی'], ['father', 'نام پدر'], ['id_no', 'شماره شناسنامه'], ['unit', 'واحد / بخش'], ['role', 'سمت'],
             ['start_date', 'تاریخ (مثل ۱۴۰۵/۰۹/۱۷)'], ['days', 'مدت (روز)'], ['face_place', 'محل زدن فیس'], ['tracking', 'کد رهگیری']];
  const MORE_GP = [['b_day', 'روز تولد'], ['b_month', 'ماه تولد'], ['b_year', 'سال تولد'], ['birth_place', 'محل تولد'], ['issue_place', 'محل صدور'], ['father_place', 'محل تولد پدر'], ['mother_place', 'محل تولد مادر'], ['coding', 'کدینگ'],
                   ['remark', 'متن طب کار و کلاس ایمنی (خالی = خودکار)']].filter(([k]) => colsOf('gp_pass').some(c => c.name === k));
  const fields = [{ k: 'kind', label: 'فهرست', type: 'select', options: [['لیست اصلی (پرسنل)', 'staff'], ['مهمان', 'guest']] }, { k: 'national_id', label: 'کد ملی *' },
    ...L.map(([k, label]) => ({ k, label, type: k === 'days' ? 'num' : 'text' })), ...MORE_GP.map(([k, label]) => ({ k, label })), { k: 'yellow', label: '', type: 'check', text: 'پاس زرد' }, { k: 'white', label: '', type: 'check', text: 'پاس سفید' },
    { k: 'notes', label: 'یادداشت', type: 'area' }].map(f => ({ ...f, value: cur[f.k] }));
  const name = `${cur.first_name || ''} ${cur.last_name || ''}`.trim();
  askWho(() => form(id != null ? `گیت پاس ${name}` : 'گیت پاس جدید', fields, v => {
    v.national_id = en(v.national_id);
    if (id == null || v.national_id !== cur.national_id || v.kind !== cur.kind) {
      if (!/^\d{8,12}$/.test(v.national_id)) throw new Error('کد ملی را بنویسید');
      if (v.kind === 'staff' && !q(`SELECT 1 x FROM employee WHERE national_id = ?`, [v.national_id]).length) throw new Error('این کد ملی در پرسنل نیست؛ اول در «پرسنل» ثبتش کنید یا «مهمان» را انتخاب کنید');
      const e = q(`SELECT first_name, last_name, father_name FROM employee WHERE national_id = ?`, [v.national_id])[0];
      if (e) { v.first_name = v.first_name || e.first_name; v.last_name = v.last_name || e.last_name; v.father = v.father || e.father_name; }
    }
    if (v.start_date) { v.start_date = en(v.start_date); if (!toIso(v.start_date)) throw new Error('تاریخ را مثل ۱۴۰۵/۰۹/۱۷ بنویسید'); }
    const gid = id != null ? id : -Date.now(), title = `گیت پاس ${`${v.first_name || ''} ${v.last_name || ''}`.trim() || name}`, main = { ...v };
    MORE_GP.forEach(([k]) => delete main[k]);
    if (id != null) {
      if (v.national_id !== cur.national_id || v.kind !== cur.kind) {
        if (q(`SELECT 1 x FROM gp_pass WHERE kind = ? AND national_id = ? AND id <> ?`, [v.kind, v.national_id, String(id)]).length) throw new Error('این کد ملی در همان فهرست هست');
        if (v.national_id !== cur.national_id) act('gp_save', { id, key: 'national_id', text: v.national_id }, title + ': کد ملی');
        if (v.kind !== cur.kind) act('gp_move', { id, to: v.kind }, `${title}: انتقال به ${v.kind === 'guest' ? 'مهمان' : 'لیست اصلی'}`);
      }
      delete main.national_id; delete main.kind;
    }
    edit('rec', { t: 'gp_pass', id: gid }, main, title);
    for (const [k, label] of MORE_GP) if (!same(v[k], cur[k])) act('gp_save', { id: gid, key: k, text: k === 'remark' ? v[k] : en(v[k]) }, `${title}: ${label}`);
  }, id != null ? { text: 'حذف', onClick: () => form(`گیت پاس ${name} حذف شود؟`, [], () => delRec('gp_pass', id, `حذف گیت پاس ${name}`), null, 'بله، حذف شود') } : null));
}
function bindForms(el) {
  el.querySelectorAll('[data-formtab]').forEach(b => b.onclick = () => { formTab = b.dataset.formtab; formFilter = ''; draw(); });
  el.querySelectorAll('[data-newform]').forEach(b => b.onclick = () => formEdit(b.dataset.newform, null));
  el.querySelectorAll('[data-form]').forEach(b => b.onclick = () => { const [t, id] = b.dataset.form.split(':'); formEdit(t, +id); });
  const f = $('#find2');
  if (f) f.oninput = () => { formFilter = f.value; const pos = f.selectionStart; draw(); const n = $('#find2'); n.focus(); n.setSelectionRange(pos, pos); };
}

function bindFin(el) {
  el.querySelectorAll('[data-fintab]').forEach(b => b.onclick = () => { finTab = b.dataset.fintab; draw(); });
  el.querySelectorAll('[data-m]').forEach(b => b.onclick = () => {
    const [y, m] = monthKey(day).split('-').map(Number), n = m + +b.dataset.m;
    day = j2iso(n < 1 ? y - 1 : n > 12 ? y + 1 : y, n < 1 ? 12 : n > 12 ? 1 : n, 1); draw();
  });
  el.querySelectorAll('[data-new]').forEach(b => b.onclick = () => recForm(b.dataset.new, null));
  el.querySelectorAll('[data-rec]').forEach(b => b.onclick = () => { const [t, id] = b.dataset.rec.split(':'); recForm(t, +id); });
  el.querySelectorAll('[data-rcpt]').forEach(b => b.onclick = e => { e.stopPropagation(); const [t, id] = b.dataset.rcpt.split(':'); receiptList(t, +id); });
  el.querySelectorAll('[data-pay]').forEach(b => b.onclick = () => payForm(+b.dataset.pay));
  el.querySelectorAll('[data-price]').forEach(b => b.onclick = () => rateList('price', +b.dataset.price, b.dataset.name, b.dataset.v));
  el.querySelectorAll('[data-svc]').forEach(b => b.onclick = serviceForm);
  el.querySelectorAll('[data-stmt]').forEach(b => b.onclick = () => stForm(b.dataset.stmt === '' ? null : +b.dataset.stmt));
  el.querySelectorAll('[data-stpdf]').forEach(b => b.onclick = e => { e.stopPropagation(); stPdf(+b.dataset.stpdf); });
  el.querySelectorAll('[data-taxxl]').forEach(b => b.onclick = () => taxCsv());
  el.querySelectorAll('[data-wage]').forEach(b => b.onclick = () => rateList('wage', +b.dataset.wage, b.dataset.name, b.dataset.v));
}

// ---------------------------------------------------------------- 1.2.0: what the PC app has that the phone lacked (PC 1.9.27 applies these)
// receipt photo for an advance / payment / expense / income: shrunk to a JPEG, queued as op "receipt" (bytes in base64)
function receiptList(t, id) {
  const rows = hasT('receipt') ? q(`SELECT id, file_name f, size_bytes n FROM receipt WHERE owner = ? AND owner_id = ? ORDER BY id`, [t, String(id)]) : [];
  if (!rows.length) return receiptPick(t, id);
  listBox('رسیدها (دیدن فایل روی رایانه است)', rows.map(r => [`<span>${esc(r.f)}<br><span class="m">${fa(Math.max(1, Math.round(r.n / 1024)))} KB</span></span><span class="m">حذف</span>`, () => r.id < 0 ? alertMsg('این رسید هنوز روی رایانه اصلی ثبت نشده')
    : askWho(() => sure(`رسید «${r.f}» حذف شود؟`, () => act('receipt_delete', { id: r.id }, `حذف رسید ${r.f}`)))]), [['+ عکس رسید', () => receiptPick(t, id)]]);
}
function receiptPick(t, id) {
  askWho(() => {
    const inp = document.createElement('input'); inp.type = 'file'; inp.accept = 'image/*';
    inp.onchange = () => {
      const f = inp.files[0]; if (!f) return;
      const img = new Image(), url = URL.createObjectURL(f);
      img.onload = () => {
        const k = Math.min(1, 1600 / Math.max(img.width, img.height)), c = document.createElement('canvas');
        c.width = Math.round(img.width * k); c.height = Math.round(img.height * k);
        c.getContext('2d').drawImage(img, 0, 0, c.width, c.height); URL.revokeObjectURL(url);
        const data = c.toDataURL('image/jpeg', 0.8).split(',')[1];
        const name = `رسید گوشی ${new Date().toISOString().slice(0, 19).replace(/[T:]/g, '-')}.jpg`;
        try { x(`INSERT INTO receipt(id, owner, owner_id, file_name, data, size_bytes, created_at) VALUES(?, ?, ?, ?, '', ?, ?)`, [-Date.now(), t, id, name, Math.round(data.length * 3 / 4), stampNow()]); } catch (e) { /* older copy: shown after the PC applies it */ }
        queue({ kind: 'receipt', args: { owner: t, id, name, data }, key: {}, set: {}, seen: {}, title: `رسید ${REC[t].name}` });
        draw();
      };
      img.onerror = () => alertMsg('این فایل عکس نیست');
      img.src = url;
    };
    inp.click();
  });
}
LOCAL.receipt = () => {};

// «حقوق»: the hand-typed cells of کارکرد و حقوق (set_payroll_input); in a month imported from a «کارکرد» file the counts are typed too (PC 1.9.78)
const PAY_IN = [['contract_days', 'روز کنتراتی'], ['hourly_deduction_h', 'کسر ساعتی'], ['incentive_ot_h', 'اضافه‌کار تشویقی'], ['hourly_ot_h', 'اضافه‌کار ساعتی'], ['bonus', 'پاداش (ریال)']];
const PAY_IMP = [['daily_wage', 'مزد روزانه (ریال)'], ['attendance_days', 'روز حضور'], ['piecework_amount', 'کنتراتی (ریال)']];
const NO_MONEY = `e.national_id NOT IN ('1284721191','4240090954')`;
function payMonth() { const [y, m] = monthKey(day).split('-').map(Number); return { y, m, text: `${y}/${m}` }; }
function payPage() {
  const { y, m } = payMonth(), has = c => colsOf('payroll_record').some(z => z.name === c);
  const rows = q(`SELECT p.id, p.source, e.first_name || ' ' || e.last_name name, ${PAY_IN.map(([k]) => has(k) ? 'p.' + k : 'NULL ' + k).join(', ')}, p.final_pay
                  FROM payroll_record p JOIN employee e ON e.id = p.employee_id WHERE p.year = ? AND p.month = ? AND ${NO_MONEY} ORDER BY e.last_name`, [String(y), String(m)]);
  return `${monthBar()}
    <p class="msg">${num(rows.length)} نفر · برای روز کنتراتی، اضافه‌کار، کسر ساعتی و پاداش روی نام بزنید (حقوق نهایی را رایانه اصلی دوباره حساب می‌کند)</p>
    <div class="card">${rows.map(r => `<div class="row tap" data-pay="${r.id}"><span>${esc(r.name)}<br><span class="m">${PAY_IN.filter(([k]) => r[k]).map(([k, t]) => `${t}: ${num(r[k])}`).join(' · ') || (r.source === 'import' ? 'از فایل «کارکرد»' : '—')}</span></span><b>${num(r.final_pay)}</b></div>`).join('') || '<div class="m">برای این ماه حقوقی روی رایانه اصلی ساخته نشده</div>'}</div>`;
}
function payForm(id) {
  const r = q(`SELECT p.*, e.first_name || ' ' || e.last_name name FROM payroll_record p JOIN employee e ON e.id = p.employee_id WHERE p.id = ?`, [String(id)])[0];
  if (!r) return;
  const mo = `${r.year}/${r.month}`, IN = r.source === 'import' ? [...PAY_IMP, ...PAY_IN] : PAY_IN;
  askWho(() => form(`${r.name} – ${fa(mo)}`, IN.map(([k, t]) => ({ k, label: t, type: 'num', value: r[k] || null })), v => {
    for (const [k, t] of IN) {
      if (same(v[k], r[k])) continue;
      act('set_payroll_input', { employee_id: r.employee_id, month: mo, key: k, value: v[k] == null ? '' : String(v[k]) }, `${t} ${r.name} ${fa(mo)}: ${v[k] == null ? '—' : num(v[k])}`);
    }
  }));
}

// gate pass «طب کار» / «کلاس ایمنی» rows (gp_doc_save, gp_delete); dates are stored as Shamsi text, like the PC
function gpDocForm(t, id) {
  const cls = t === 'gp_class', dc = cls ? 'class_date' : 'expiry', name = cls ? 'کلاس ایمنی' : 'طب کار';
  if (id != null && id < 0) return alertMsg('این ردیف هنوز روی رایانه اصلی ثبت نشده؛ بعد از ثبت ویرایش کنید');
  const cur = id != null ? q(`SELECT * FROM ${t} WHERE id = ?`, [String(id)])[0] || {} : {};
  const L = [['name', 'نام و نام خانوادگی'], ['national_id', 'کد ملی'], ['date', cls ? 'تاریخ کلاس (مثل ۱۴۰۵/۰۹/۲۰)' : 'تاریخ انقضا (مثل ۱۴۰۵/۰۹/۲۰)'], ...(cls ? [] : [['company', 'شرکت']]), ['notes', 'توضیحات']];
  const was = k => cur[k === 'date' ? dc : k];
  const fields = L.map(([k, label]) => ({ k, label, value: was(k) != null ? fa(was(k)) : '' }));
  const table = cls ? 'class' : 'medical';
  askWho(() => form((id != null ? 'ویرایش ' : '') + name + (id != null ? '' : ' جدید'), fields, v => {
    v.national_id = en(v.national_id); v.date = en(v.date);
    if (!v.name && !v.national_id) throw new Error('نام یا کد ملی را بنویسید');
    if (v.date && !toIso(v.date)) throw new Error('تاریخ را مثل ۱۴۰۵/۰۹/۲۰ بنویسید');
    const col = k => k === 'date' ? dc : k;
    if (id == null) {
      const tmp = -Date.now();
      fillRow(t, tmp, Object.fromEntries(L.map(([k]) => [col(k), v[k] || null])));
      queueCall('gp_doc_save', { table, name: v.name, national_id: v.national_id, date: v.date, ...(cls ? {} : { company: v.company }), notes: v.notes }, `${name} جدید: ${v.name || v.national_id}`);
      return;
    }
    for (const [k] of L) {
      if (same(v[k], k === 'date' || k === 'national_id' ? en(was(k) ?? '') : was(k))) continue;
      x(`UPDATE ${t} SET ${col(k)} = ? WHERE id = ?`, [v[k] || null, id]);
      queueCall('gp_doc_save', { table, id, key: k, text: v[k] }, `${name} ${v.name}: ${L.find(z => z[0] === k)[1]}`);
    }
  }, id != null ? { text: 'حذف', onClick: () => form(`این ردیف ${name} حذف شود؟`, [], () => {
    x(`DELETE FROM ${t} WHERE id = ?`, [id]); queueCall('gp_delete', { table: t, id }, `حذف ${name} ${cur.name || ''}`);
  }, null, 'بله، حذف شود') } : null));
}

// «اطلاعات کارگاه» (workplace_save): app_setting "workplace" = JSON of the setup window's details
const WP = [['name', 'نام کارگاه / پروژه'], ['company', 'شرکت / کارفرما'], ['address', 'نشانی کارگاه'], ['manager', 'سرپرست کارگاه'], ['phone', 'تلفن']];
function workplace() { try { return JSON.parse((q(`SELECT value FROM app_setting WHERE key = 'workplace'`)[0] || {}).value || '{}') || {}; } catch (e) { return {}; } }
function workplaceCard() {
  const w = workplace();
  return `<div class="card"><h2 class="hbar"><span>اطلاعات کارگاه</span><button id="wpedit">ویرایش</button></h2>${WP.map(([k, t]) => `<div class="row"><span class="m">${t}</span><span>${esc(w[k] || '—')}</span></div>`).join('')}</div>`;
}
function workplaceForm() {
  const w = workplace();
  askWho(() => form('اطلاعات کارگاه', WP.map(([k, label]) => ({ k, label, value: w[k] || '' })), v => {
    const n = { ...w, ...v };
    try { x(`INSERT OR REPLACE INTO app_setting(key, value) VALUES('workplace', ?)`, [JSON.stringify(n)]); } catch (e) { /* shown after the PC applies it */ }
    queueCall('workplace_save', v, 'اطلاعات کارگاه');
  }));
}

// «پرسنل»: Excel (CSV that Excel opens) and PDF/print of active people only, same columns as the PC (1.9.28)
const ACOLS = [['ردیف', 'row'], ['کد ملی', 'national_id'], ['نام و نام خانوادگی', 'name'], ['نام پدر', 'father_name'], ['ش. پرسنلی', 'personnel_no'], ['سمت', 'job_title'], ['کارگاه', 'con'], ['موبایل', 'mobile'], ['استخدام', 'hire']];
function activePeople() {
  return q(`SELECT e.national_id, e.first_name || ' ' || e.last_name name, e.father_name, e.personnel_no, e.job_title, coalesce(c.name, '') con, e.mobile, e.hire_date
            FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id WHERE e.active = 1 ORDER BY e.last_name, e.first_name`)
    .map((r, i) => ({ ...r, row: i + 1, hire: r.hire_date ? toJal(r.hire_date) : '' }));
}
function exportActive(kind) {
  const rows = activePeople(), title = `پرسنل فعال – ${toJal(today())}`;
  if (!rows.length) return alertMsg('پرسنل فعالی نیست');
  if (kind === 'xl') {
    const cell = v => `"${String(v ?? '').replace(/"/g, '""')}"`;
    const csv = '﻿' + [ACOLS.map(c => cell(c[0])), ...rows.map(r => ACOLS.map(c => c[1] === 'national_id' || c[1] === 'mobile' || c[1] === 'personnel_no' ? (r[c[1]] ? cell(`="${r[c[1]]}"`) : '""') : cell(r[c[1]])))].map(l => l.join(',')).join('\r\n');
    return A.share ? A.share(`پرسنل فعال ${toJal(today()).replace(/\//g, '-')}.csv`, csv, 'text/csv') : alertMsg('برنامه را به‌روز کنید');
  }
  const html = `<!DOCTYPE html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><style>@page{size:A4 landscape;margin:10mm}body{font-family:Tahoma,sans-serif;font-size:11px}
    h1{font-size:15px;text-align:center}table{width:100%;border-collapse:collapse}th,td{border:1px solid #444;padding:3px 5px;text-align:center}th{background:#eee}</style></head>
    <body><h1>${esc(fa(title))}</h1><table><tr>${ACOLS.map(c => `<th>${c[0]}</th>`).join('')}</tr>${rows.map(r => `<tr>${ACOLS.map(c => `<td>${esc(fa(r[c[1]] ?? ''))}</td>`).join('')}</tr>`).join('')}</table></body></html>`;
  A.print ? A.print(title, html) : alertMsg('برنامه را به‌روز کنید');
}

// «لیست هفتگی» (1.2.11, PC 1.9.69): active people plus or minus by hand (employee.extra "weekly"), the PC's columns and two-row header
const WCOLS = [['row', 'ردیف'], ['first_name', 'نام'], ['last_name', 'نام خانوادگی'], ['national_id', 'شماره ملی'], ['job', 'عنوان شغلی'], ['birth', 'تاریخ تولد'],
  ['cert', 'شماره شناسنامه'], ['father', 'نام پدر'], ['tracking', 'کد رهگیری'], ['birth_place', 'استخدام شده', 'محل تولد'], ['father_place', 'پدر', 'محل تولد'],
  ['mother_place', 'مادر', 'محل تولد'], ['school1', 'ابتدایی', 'شهر محل تحصیل'], ['school2', 'راهنمایی', 'شهر محل تحصیل'], ['school3', 'متوسطه', 'شهر محل تحصیل'],
  ['education', 'تحصیلات'], ['field', 'رشته تحصیلی'], ['marital', 'تاهل'], ['referrer', 'معرف'], ['company', 'نام شرکت'], ['hire', 'تاریخ استخدام'],
  ['mobile', 'شماره موبایل'], ['address', 'آدرس سکونت'], ['face', 'محل زدن فیس']];
const extraOf = v => { try { return JSON.parse(v || '{}') || {}; } catch (e) { return {}; } };
function setWeekly(id, on) {
  const r = q(`SELECT extra FROM employee WHERE id = ?`, [String(id)])[0]; if (!r) return;
  x(`UPDATE employee SET extra = ? WHERE id = ?`, [JSON.stringify({ ...extraOf(r.extra), weekly: on }), id]);
}
/** Everyone in the personnel sheet's order, with in = on the weekly list (same rule and sources as ApiWeekly.cs). */
function weeklyAll() {
  const gp = {}; q(`SELECT * FROM gp_pass WHERE kind = 'staff' ORDER BY id`).forEach(g => gp[g.national_id] = g);
  const first = (...v) => v.find(z => z != null && String(z).trim() !== '') ?? '';
  return q(`SELECT e.*, c.name contractor FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id ORDER BY e.id`).map(e => {
    const xe = extraOf(e.extra), g = gp[e.national_id] || {}, place = first(e.birth_place, g.birth_place);
    return { id: e.id, in: typeof xe.weekly === 'boolean' ? xe.weekly : !!e.active, first_name: e.first_name, last_name: e.last_name, national_id: e.national_id,
      job: e.job_title, birth: e.birth_date ? toJal(e.birth_date) : '', cert: first(xe['ش ش'], xe['شماره شناسنامه'], g.id_no), father: e.father_name, tracking: g.tracking,
      birth_place: place, father_place: first(xe['محل تولد پدر'], g.father_place), mother_place: first(xe['محل تولد مادر'], g.mother_place), school1: place, school2: place, school3: place,
      education: e.education, field: e.field_of_study, marital: e.marital_status, referrer: e.referrer, company: 'احداث - پ محمودیان',  // always (user, 2026-12-18)
     
      hire: e.hire_date ? toJal(e.hire_date) : '', mobile: e.mobile, address: e.address, face: g.face_place };
  });
}
const weeklyIn = () => weeklyAll().filter(r => r.in).map((r, i) => ({ ...r, row: i + 1 }));
function weeklyTitle() { const w = workplace().name; return (w ? w + ' – ' : '') + 'گزارش هفتگی'; }
function weeklySet(id, on, name) {
  askWho(() => { try { setWeekly(id, on); queueCall('weekly_set', { id, on: on ? 'True' : 'False' }, `${on ? 'افزودن به' : 'حذف از'} لیست هفتگی: ${name}`); draw(); } catch (e) { alertMsg(e.message); } });
}
function exportWeekly(kind) {
  const rows = weeklyIn(), date = toJal(today());
  if (!rows.length) return alertMsg('کسی در لیست نیست');
  if (kind === 'xl') {
    const cell = v => `"${String(v ?? '').replace(/"/g, '""')}"`, text = new Set(['national_id', 'mobile', 'cert', 'tracking']);
    const csv = '\ufeff' + [[cell(weeklyTitle())], [cell('تاریخ: ' + date)], WCOLS.map(c => cell(c[2] || c[1])), WCOLS.map(c => cell(c[2] ? c[1] : '')),
      ...rows.map(r => WCOLS.map(c => text.has(c[0]) && r[c[0]] ? cell(`="${r[c[0]]}"`) : cell(r[c[0]])))].map(l => l.join(',')).join('\r\n');
    return A.share ? A.share(`لیست هفتگی ${date.replace(/\//g, '-')}.csv`, csv, 'text/csv') : alertMsg('برنامه را به‌روز کنید');
  }
  const top = WCOLS.map((c, i) => !c[2] ? `<th rowspan="2">${c[1]}</th>` : !i || WCOLS[i - 1][2] !== c[2] ? `<th colspan="${WCOLS.filter(z => z[2] === c[2]).length}">${c[2]}</th>` : '').join('');
  const html = `<!DOCTYPE html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><style>@page{size:A4 landscape;margin:8mm}body{font-family:Tahoma,sans-serif;font-size:8px}
    .h{display:flex;justify-content:space-between;font-size:13px;font-weight:bold;margin-bottom:6px}table{width:100%;border-collapse:collapse}th,td{border:1px solid #444;padding:2px 3px;text-align:center}th{background:#D9E1F2}</style></head>
    <body><div class="h"><span>${esc(weeklyTitle())}</span><span>تاریخ: ${fa(date)}</span></div><table><tr>${top}</tr><tr>${WCOLS.filter(c => c[2]).map(c => `<th>${c[1]}</th>`).join('')}</tr>
    ${rows.map(r => `<tr>${WCOLS.map(c => `<td>${esc(fa(r[c[0]] ?? ''))}</td>`).join('')}</tr>`).join('')}</table></body></html>`;
  A.print ? A.print('لیست هفتگی', html) : alertMsg('برنامه را به‌روز کنید');
}

// ---------------------------------------------------------------- 1.2.13 (PC 1.9.72-1.9.74): «صورت وضعیت», «فایل مالیاتی», «اموال»
// ops are "call"s through the PC's own routes (st_save, st_delete, asset_save); key.tmp = the negative id of a row made on this phone
const LOCAL_CALL = {
  piece_flag: ({ args: a }) => x(`UPDATE piecework_entry SET ${{ crew: 'crew', solo: 'solo', day_wage: 'day_wage' }[a.flag]} = ? WHERE employee_id = ? AND work_date LIKE ? AND work_item_id IN (SELECT id FROM work_item WHERE "group" = ?)`,
    [a.flag === 'crew' ? +a.on || null : a.on ? 1 : 0, a.employee_id, a.date + '%', a.group]),
  // 1.2.18: the same change the PC route of that name makes (ApiEdit.cs, Ops.EditRate, Ops.SetPrice)
  report_move: ({ args: a }) => x(`UPDATE daily_report SET report_date = ? WHERE contractor_id = ? AND report_date LIKE ?`, [a.to, a.contractor_id, a.date + '%']),
  piece_move: ({ args: a }) => x(`UPDATE piecework_entry SET work_date = ?, employee_id = ?${a.to !== a.date && colsOf('piecework_entry').some(c => c.name === 'crew') ? ', crew = NULL' : ''} WHERE employee_id = ? AND work_date LIKE ?`,
    [a.to, a.to_employee, a.employee_id, a.date + '%']),
  employee_more: ({ args: a }) => {
    const r = q(`SELECT extra FROM employee WHERE id = ?`, [String(a.id)])[0], K = { cert: 'ش ش', father_place: 'محل تولد پدر', mother_place: 'محل تولد مادر' };
    if (r) x(`UPDATE employee SET extra = ? WHERE id = ?`, [JSON.stringify({ ...extraOf(r.extra), ...Object.fromEntries(Object.entries(K).filter(([k]) => k in a).map(([k, h]) => [h, a[k] || null])) }), a.id]);
  },
  set_payroll_input: ({ args: a }) => {
    if (colsOf('payroll_record').some(c => c.name === a.key)) x(`UPDATE payroll_record SET ${a.key} = ? WHERE employee_id = ? AND year || '/' || month = ?`, [+a.value || 0, a.employee_id, a.month]);
  },
  adv_save: ({ args: a }) => x(`UPDATE advance SET ${a.key === 'employee_id' ? 'employee_id' : 'receipt'} = ? WHERE id = ?`, [a.key === 'employee_id' ? +a.text : a.text || null, a.id]),
  set_deducted: ({ args: a }) => a.ids.forEach(i => x(`UPDATE advance SET deducted_on = ? WHERE id = ?`, [a.deducted === 'True' ? today() : null, i])),
  receipt_delete: ({ args: a }) => x(`DELETE FROM receipt WHERE id = ?`, [a.id]),
  settings_save: ({ args: a }) => setSetting('service_price', +a.service_price),
  gp_save: ({ args: a }) => { if (colsOf('gp_pass').some(c => c.name === a.key)) x(`UPDATE gp_pass SET ${a.key} = ? WHERE id = ?`, [a.text || null, a.id]); },
  gp_move: ({ args: a }) => x(`UPDATE gp_pass SET kind = ? WHERE id = ?`, [a.to, a.id]),
  machine_save: ({ args: a }) => x(`UPDATE machine SET ${{ name: 'name', unit: 'unit', total: 'total' }[a.key]} = ? WHERE id = ?`, [a.key === 'total' ? +a.text || 0 : a.text, a.id]),
  plan_save: ({ args: a }) => { setSetting('plan_daily_target', +a.plan_daily_target); setSetting('plan_baseline', +a.plan_baseline); setSetting('plan_baseline_date', a.date); },
  price_set: ({ args: a }) => {
    const ids = a.group === 'True' ? q(`SELECT id FROM work_item WHERE active = 1 AND "group" = (SELECT "group" FROM work_item WHERE id = ?)`, [String(a.id)]).map(r => r.id) : [a.id];
    ids.forEach(i => newRate('price', i, +a.price, a.start, a.notes));
  },
  wage_set: ({ args: a }) => newRate('wage', a.employee_id, +a.value, a.start, null),
  rate_edit: ({ args: a }) => {
    const [t, own] = RATE[a.t], o = q(`SELECT ${own} o FROM ${t} WHERE id = ?`, [String(a.id)])[0], all = o ? ratesOf(a.t, o.o) : [], i = all.findIndex(r => r.id === a.id), r = all[i];
    if (!r) return;
    const prev = all[i - 1], next = all[i + 1], to = (d, id) => x(`UPDATE ${t} SET effective_to = ? WHERE id = ?`, [d, id]), from = (d, id) => x(`UPDATE ${t} SET effective_from = ? WHERE id = ?`, [d, id]);
    const jp = prev && (!prev.b || prev.b >= addDays(r.a, -1)), jn = next && (!r.b || r.b >= addDays(next.a, -1));
    if (a.del) {
      if (all.length === 1) throw new Error('این تنها مبلغ ثبت‌شده است؛ آن را ویرایش کنید');
      to(addDays(r.a, -1), r.id); if (jp) to(r.b, prev.id); else if (jn) from(r.a, next.id); return;
    }
    if (!a.start) throw new Error('تاریخ شروع را بنویسید');
    if (a.end && a.end < a.start) throw new Error('تاریخ پایان قبل از تاریخ شروع است');
    if (prev && a.start <= (jp ? prev.a : prev.b)) throw new Error('تاریخ شروع روی بازه قبلی می‌افتد');
    if (next && (!a.end || (jn ? next.b && a.end >= next.b : a.end >= next.a))) throw new Error('تاریخ پایان روی بازه بعدی می‌افتد');
    x(`UPDATE ${t} SET ${RATE[a.t][2]} = ?, effective_from = ?, effective_to = ?, notes = ? WHERE id = ?`, [+a.value, a.start, a.end || null, a.notes || null, r.id]);
    if (jp) to(addDays(a.start, -1), prev.id); if (jn) from(addDays(a.end, 1), next.id);
  },
};
let rateTmp = 0;
/** A new amount from a day until the next change (Ops.SetPrice / WageSet with no end). */
function newRate(kind, own, value, start, notes) {
  if (!start) throw new Error('تاریخ شروع را بنویسید');
  const [t, ownCol, col] = RATE[kind], all = ratesOf(kind, own), at = all.find(r => r.a === start), next = all.find(r => r.a > start);
  if (at) return x(`UPDATE ${t} SET ${col} = ?, notes = ? WHERE id = ?`, [value, notes || at.notes, at.id]);
  all.filter(r => r.a < start && (!r.b || r.b >= start)).forEach(r => x(`UPDATE ${t} SET effective_to = ? WHERE id = ?`, [addDays(start, -1), r.id]));
  const id = -(Date.now() * 100 + rateTmp++ % 100);
  fillRow(t, id, { [ownCol]: own, [col]: value, effective_from: start, ...(kind === 'price' ? { basis: (q(`SELECT basis b FROM price WHERE work_item_id = ? LIMIT 1`, [String(own)])[0] || { b: 'per_piece' }).b } : {}) });
  x(`UPDATE ${t} SET effective_to = ?, notes = ? WHERE id = ?`, [next ? addDays(next.a, -1) : null, notes || null, id]);
}
const hasT = t => q(`SELECT 1 x FROM sqlite_master WHERE name = ?`, [t]).length > 0;
const MONTHS = ['فروردین', 'اردیبهشت', 'خرداد', 'تیر', 'مرداد', 'شهریور', 'مهر', 'آبان', 'آذر', 'دی', 'بهمن', 'اسفند'];
const stTotal = ls => ls.reduce((a, l) => a + (+l.quantity || 0) * (l.weight == null || l.weight === '' ? 1 : +l.weight) * (+l.unit_price || 0), 0);
const stLines = id => q(`SELECT * FROM statement_line WHERE statement_id = ? ORDER BY row_no, id`, [String(id)]);
/** "1405-08" -> the last day of that month (ISO), the cut-off of the production counts (StMonthEnd on the PC) */
const stMonthEnd = mo => { const [y, m] = mo.split('-').map(Number); return addDays(j2iso(m === 12 ? y + 1 : y, m === 12 ? 1 : m + 1, 1), -1); };
function stCounts(mo) {
  return Object.fromEntries(q(`SELECT w.code c, sum(l.quantity) n FROM daily_report_line l JOIN daily_report d ON d.id = l.report_id JOIN work_item w ON w.id = l.work_item_id
                               WHERE w."group" = 'concrete' AND substr(d.report_date, 1, 10) <= ? GROUP BY w.code`, [stMonthEnd(mo)]).map(r => [r.c, r.n]));
}
function stPage() {
  if (!hasT('statement')) return '<div class="card"><div class="m">این اطلاعات هنوز صورت وضعیت ندارد (برنامه رایانه اصلی را به‌روز کنید)</div></div>';
  const rows = q(`SELECT * FROM statement ORDER BY number DESC, id DESC`);
  return `<div class="actions"><button data-stmt="">+ صورت وضعیت جدید</button></div>
    <p class="msg">${num(rows.length)} صورت وضعیت · «جدید» ردیف‌های آخری را برمی‌دارد و تعداد شمع را از تولید تا آخر ماه می‌گیرد · برای ویرایش روی هر ردیف بزنید</p>
    <div class="card">${rows.map(r => { const ls = stLines(r.id); return `<div class="row tap" data-stmt="${r.id}"><span>شماره ${esc(fa(r.number))} · ${esc(r.period || '')}<br>
      <span class="m">${esc(fa(ls.filter(l => l.description).map(l => `${l.description}: ${l.quantity ?? 0}`).join('، ')))}</span></span>
      <b>${num(stTotal(ls))}<br><span class="chip" data-stpdf="${r.id}">PDF</span></b></div>`; }).join('') || '<div class="m">صورت وضعیتی نیست</div>'}</div>`;
}
const ST_LINE = [['description', 'شرح'], ['unit', 'واحد'], ['quantity', 'مقدار', 'num'], ['weight', 'ضریب وزنی', 'num'], ['unit_price', 'بهای واحد (ریال)', 'num'], ['approved', 'مقدار تایید شده', 'num'], ['notes', 'توضیحات']];
/** id null = a new one: the last one's header and rows, next number and month, pile counts from production (StGet on the PC) */
function stForm(id) {
  if (id != null && id < 0) return alertMsg('این صورت وضعیت هنوز روی رایانه اصلی ثبت نشده؛ بعد از ثبت ویرایش کنید');
  const last = q(`SELECT * FROM statement ORDER BY number DESC, id DESC LIMIT 1`)[0];
  if (id == null && !last) return alertMsg('اولین صورت وضعیت را روی رایانه اصلی بسازید');
  const cur = id != null ? q(`SELECT * FROM statement WHERE id = ?`, [String(id)])[0] : null;
  let mo = cur ? cur.month : null, lines;
  if (cur) lines = stLines(id).filter(l => l.description);
  else {
    let [y, m] = (last.month || monthKey(today())).split('-').map(Number);
    if (last.month && ++m > 12) { m = 1; y++; }
    mo = `${y}-${String(m).padStart(2, '0')}`;
    const counts = stCounts(mo);
    lines = stLines(last.id).filter(l => l.description).map(l => ({ ...l, id: null, approved: null, quantity: l.item_code ? counts[l.item_code] || 0 : l.quantity }));
  }
  const base = cur || last;
  lines = [...lines, ...Array.from({ length: 3 }, () => ({ id: null }))];  // empty rows to add; an emptied شرح takes its row off, as on the PC
  const fields = [{ k: 'number', label: 'شماره', type: 'num', value: cur ? cur.number : last.number + 1 },
    { k: 'month', label: 'ماه کارکرد (مثل ۱۴۰۵/۰۸)', value: mo ? fa(mo.replace('-', '/')) : '' }, { k: 'period', label: 'دوره (خالی = از روی ماه)', value: cur ? cur.period : '' },
    { k: 'contractor', label: 'پیمانکار', value: base.contractor || '' }, { k: 'contract_no', label: 'شماره قرارداد', value: base.contract_no }, { k: 'subject', label: 'موضوع قرارداد', value: base.subject },
    ...lines.flatMap((l, i) => ST_LINE.map(([c, label, type]) => ({ k: c + i, label: `ردیف ${fa(i + 1)} – ${label}`, type, value: l[c] }))),
    { k: 'notes', label: 'توضیحات', type: 'area', value: cur ? cur.notes || '' : '' }];
  askWho(() => form(cur ? `صورت وضعیت شماره ${fa(cur.number)}` : 'صورت وضعیت جدید', fields, v => {
    const mm = /^(1[34]\d\d)[\/-](\d{1,2})$/.exec(en(v.month));
    if (!mm || +mm[2] < 1 || +mm[2] > 12) throw new Error('ماه کارکرد را مثل ۱۴۰۵/۰۸ بنویسید');
    if (!v.number) throw new Error('شماره صورت وضعیت را بنویسید');
    if (q(`SELECT 1 x FROM statement WHERE number = ? AND id IS NOT ?`, [String(v.number), String(id ?? 0)]).length) throw new Error(`صورت وضعیت شماره ${fa(v.number)} قبلاً ثبت شده است`);
    const month = `${mm[1]}-${mm[2].padStart(2, '0')}`, auto = MONTHS[+mm[2] - 1] + mm[1], period = !v.period || (cur && v.period === cur.period && month !== cur.month) ? auto : v.period;
    const args = { ...(id != null ? { id } : {}), number: String(v.number), period, month, contract_no: v.contract_no, subject: v.subject, contractor: v.contractor, notes: v.notes,
      lines: lines.map((l, i) => ({ ...(l.id ? { id: l.id } : {}), item_code: v['description' + i] === l.description ? l.item_code : null,
        ...Object.fromEntries(ST_LINE.map(([c]) => [c, v[c + i] == null || v[c + i] === '' ? null : String(v[c + i])])) })).filter(l => l.id || l.description) };
    const op = { kind: 'call', route: 'st_save', args, key: id == null ? { tmp: -Date.now() } : {}, set: {}, seen: {}, title: `صورت وضعیت شماره ${fa(v.number)} – ${period}` };
    LOCAL_CALL.st_save(op);
    queue(op);
  }, cur ? { text: 'حذف', onClick: () => sure(`صورت وضعیت شماره ${fa(cur.number)} و همه ردیف‌هایش حذف شود؟`, () => {
    const op = { kind: 'call', route: 'st_delete', args: { id }, key: {}, set: {}, seen: {}, title: `حذف صورت وضعیت شماره ${fa(cur.number)}` };
    LOCAL_CALL.st_delete(op); queue(op);
  }) } : null));
}
LOCAL_CALL.st_save = o => {
  const a = o.args, sid = a.id ?? o.key.tmp, [y, m] = a.month.split('-').map(Number);
  if (sid < 0) fillRow('statement', sid, { number: +a.number, period: a.period });
  x(`UPDATE statement SET number = ?, period = ?, month = ?, sheet_date = ?, contract_no = ?, subject = ?, contractor = ?, notes = ? WHERE id = ?`,
    [+a.number, a.period, a.month, `${y}/${String(m).padStart(2, '0')}/${toJal(stMonthEnd(a.month)).slice(-2)}`, a.contract_no, a.subject, a.contractor || null, a.notes || null, sid]);
  a.lines.forEach((l, i) => {
    const lid = l.id ?? sid * 100 - i;
    if (!l.id) fillRow('statement_line', lid, { statement_id: sid, row_no: i + 1 });
    x(`UPDATE statement_line SET row_no = ?, description = ?, unit = ?, quantity = ?, weight = ?, unit_price = ?, approved = ?, item_code = ?, notes = ? WHERE id = ?`,
      [i + 1, l.description, l.unit, l.quantity, l.weight, l.unit_price, l.approved, l.item_code, l.notes, lid]);
  });
};
LOCAL_CALL.st_delete = o => { x(`DELETE FROM statement_line WHERE statement_id = ?`, [o.args.id]); x(`DELETE FROM statement WHERE id = ?`, [o.args.id]); };
// the PC's statementHtml (web/app.js): sheet WPA, then the monthly sheet with signatures
function stPdf(id) {
  const s = q(`SELECT * FROM statement WHERE id = ?`, [String(id)])[0]; if (!s) return;
  const lines = stLines(id).filter(l => l.description), B = 'border:1px solid #000;padding:5px;text-align:center;vertical-align:middle';
  const n = v => v == null || v === '' ? '' : num(v), w = l => l.weight == null || l.weight === '' ? 1 : +l.weight;
  const tot = l => (+l.quantity || 0) * w(l) * (+l.unit_price || 0), m = (s.month || '').split(/[-/]/);
  const monthTxt = m.length === 2 ? `${MONTHS[+m[1] - 1]} ماه ${fa(m[0])}` : esc(s.period || '');
  const info = [['شماره قرارداد :', s.contract_no], ['موضوع قرارداد :', s.subject], ['شرکت / پیمانکاری :', s.contractor], ['شماره صورت وضعیت :', fa(s.number ?? '')], ['دوره :', s.period]];
  const wpa = `<div class="pg">
    <div style="text-align:center;font-weight:bold;font-size:13pt">پروژه شمع کوبی و سویل مخازن ناحیه شمال شرقی پالایشگاه آبادان</div>
    <div style="text-align:center;font-weight:bold;font-size:12pt;margin:4px 0 10px">صورت مجلس احجام کار (قرار داد عملیات اجرائی ساخت شمع) ${esc(s.contractor || '')}</div>
    <table style="border-collapse:collapse;width:100%;margin-bottom:10px">${info.map(([k, v], i) => `<tr><td style="padding:3px 6px;width:24%;font-weight:bold">${k}</td><td style="padding:3px 6px">${esc(v == null ? '' : String(v))}</td>${i === 4 ? '<td style="padding:3px 6px">موقت : □ &nbsp;&nbsp; قطعی : □</td>' : '<td></td>'}</tr>`).join('')}</table>
    <table style="border-collapse:collapse;width:100%"><tr>${['ردیف', 'شرح', 'واحد', 'مقدار', 'ضریب وزنی', 'بهای واحد (ریال)', 'بهای کل (ریال)', 'توضیحات'].map(h => `<th style="${B};background:#D9E1F2">${h}</th>`).join('')}</tr>
    ${lines.map((l, i) => `<tr><td style="${B}">${fa(i + 1)}</td><td style="${B};text-align:right">${esc(l.description)}</td><td style="${B}">${esc(l.unit || '')}</td><td style="${B}">${n(l.quantity)}</td><td style="${B}">${fa(w(l))}</td><td style="${B}">${n(l.unit_price)}</td><td style="${B}">${n(tot(l))}</td><td style="${B}">${esc(l.notes || '')}</td></tr>`).join('')}
    <tr><td colspan="6" style="${B};font-weight:bold;text-align:right">جمع کل :</td><td style="${B};font-weight:bold">${n(lines.reduce((a, l) => a + tot(l), 0))}</td><td style="${B}"></td></tr></table>
    <div style="margin:40px 0 0 0;text-align:left;line-height:2.4">پیمانکار:<br>مهر، امضا و تاریخ:</div></div>`;
  const rows = []; for (let i = 0; i < 10; i++) rows.push(lines[i] || {});
  const mon = `<div class="pg">
    <table style="border-collapse:collapse;width:100%;margin-bottom:8px"><tr><td style="font-weight:bold;font-size:14pt">صورت وضعیت کارگاهی پیمانکاران</td><td style="text-align:left">تاریخ: <b>${fa(s.sheet_date || '')}</b></td></tr>
      <tr><td>نام پیمانکاری: آقای ${esc(s.contractor || '')}</td><td style="text-align:left">کارکرد : <b>${monthTxt}</b></td></tr></table>
    <table style="border-collapse:collapse;width:100%"><tr>${['ردیف', 'شرح عملیات', 'واحد', 'مقدار انجام شده', 'مقدار تایید شده', 'توضیحات'].map(h => `<th style="${B};background:#D9E1F2">${h}</th>`).join('')}</tr>
    ${rows.map((l, i) => `<tr style="height:26px"><td style="${B}">${fa(i + 1)}</td><td style="${B};text-align:right">${esc(l.description || '')}</td><td style="${B}">${esc(l.unit || '')}</td><td style="${B}">${n(l.quantity)}</td><td style="${B}">${n(l.approved)}</td><td style="${B}">${esc(l.notes || '')}</td></tr>`).join('')}</table>
    <table style="border-collapse:collapse;width:100%;margin-top:14px"><tr>${['نماینده پیمانکاری', 'سرپرست اجرا', 'سرپرست کنترل کیفیت', 'سرپرست دفتر فنی', 'سرپرست کارگاه'].map(h => `<td style="${B};height:90px;vertical-align:top;font-weight:bold">${h}</td>`).join('')}</tr></table></div>`;
  const title = `صورت وضعیت ${s.number} ${s.period || ''}`;
  const html = `<!DOCTYPE html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><style>@page{size:A4;margin:10mm}body{font-family:Tahoma,sans-serif;font-size:10pt;color:#000}.pg{page-break-after:always}</style></head><body>${wpa}${mon}</body></html>`;
  A.print ? A.print(title, html) : alertMsg('برنامه را به‌روز کنید');
}

// «فایل مالیاتی»: expenses of the ledger «هزینه مالیاتی» (tax) in the month, the columns of the finance workbook's tax sheet, oldest first
const TCOLS = [['spent_on', 'تاریخ'], ['category', 'نوع هزینه'], ['title', 'بابت'], ['person', 'نام و نام خانوادگی'], ['account', 'شماره حساب / کارت / شبا'], ['qty', 'تعداد'],
  ['unit', 'واحد'], ['unit_price', 'مبلغ واحد'], ['amount', 'مبلغ پرداختی ریال'], ['notes', 'توضیحات']];
const taxRows = () => q(`SELECT * FROM expense WHERE ledger = 'tax' AND spent_on BETWEEN ? AND ? ORDER BY spent_on, id`, [addDays(day, -40), addDays(day, 40) + 'z'])
  .filter(r => monthKey(String(r.spent_on).slice(0, 10)) === monthKey(day)).map(r => ({ ...r, spent_on: toJal(r.spent_on) }));
function taxPage() {
  const rows = taxRows();
  return `${monthBar()}
    <div class="actions"><button data-taxxl>اکسل</button></div>
    <p class="msg">${num(rows.length)} هزینه مالیاتی · جمع ${num(rows.reduce((a, r) => a + (+r.amount || 0), 0))} ریال · برای ویرایش روی هر ردیف بزنید؛ ثبت جدید در «هزینه» با دفتر «هزینه مالیاتی»</p>
    <div class="card">${rows.map(r => `<div class="row tap" data-rec="expense:${r.id}"><span>${esc(r.title || r.category || '—')}<br><span class="m">${esc(fa(r.spent_on))}${r.person ? ' · ' + esc(r.person) : ''}</span></span><b>${num(r.amount)}</b></div>`).join('') || '<div class="m">هزینه مالیاتی در این ماه نیست</div>'}</div>`;
}
function taxCsv() {
  const rows = taxRows(); if (!rows.length) return alertMsg('هزینه مالیاتی در این ماه نیست');
  const cell = v => `"${String(v ?? '').replace(/"/g, '""')}"`;
  const csv = '\ufeff' + [TCOLS.map(c => cell(c[1])), ...rows.map(r => TCOLS.map(c => c[0] === 'account' && r.account ? cell(`="${r.account}"`) : cell(r[c[0]])))].map(l => l.join(',')).join('\r\n');
  A.share ? A.share(`فایل مالیاتی ${monthKey(day)}.csv`, csv, 'text/csv') : alertMsg('برنامه را به‌روز کنید');
}

// «اموال»: the assets list; «بیرون» when its code or serial is in an exit form not yet back (as on the PC)
const AKEYS = [['name', 'نام کالا *'], ['code', 'کد اموال'], ['serial', 'شماره سریال'], ['model', 'مدل دستگاه'], ['brand', 'نام شرکت'], ['notes', 'توضیحات']];
const akey = v => en(v).toLowerCase();
function assetRows() {
  if (!hasT('asset')) return [];
  const out = new Map();
  q(`SELECT f.form_date d, group_concat(coalesce(i.serial, ''), ' ') s FROM exit_form f JOIN exit_item i ON i.form_id = f.id WHERE i.back_date IS NULL GROUP BY f.id`)
    .forEach(f => akey(f.s).split(/[^0-9a-z]+/).forEach(t => t && !out.has(t) && out.set(t, f.d)));
  return q(`SELECT * FROM asset ORDER BY id`).map(r => { const d = out.get(akey(r.code)) || out.get(akey(r.serial));
    return { id: r.id, d: null, no: r.code || '', a: r.name, b: [r.serial, r.model, r.brand].filter(Boolean).join(' · ') + (d ? ` · بیرون از ${fa(toJal(d))}` : '') }; });
}
function assetForm(id) {
  if (id != null && id < 0) return alertMsg('این کالا هنوز روی رایانه اصلی ثبت نشده؛ بعد از ثبت ویرایش کنید');
  const cur = id != null ? q(`SELECT * FROM asset WHERE id = ?`, [String(id)])[0] || {} : {};
  askWho(() => form(id != null ? 'ویرایش کالا' : 'کالای جدید', AKEYS.map(([k, label]) => ({ k, label, value: cur[k] ?? '' })), v => {
    v.code = en(v.code); v.serial = en(v.serial);  // Latin digits, as the PC stores them
    if (!v.name) throw new Error('نام کالا را بنویسید');
    if (id == null) {
      const op = { kind: 'call', route: 'asset_save', args: v, key: { tmp: -Date.now() }, set: {}, seen: {}, title: `اموال جدید: ${v.name}` };
      LOCAL_CALL.asset_save(op); return queue(op);
    }
    for (const [k, label] of AKEYS) {
      if (same(v[k], cur[k])) continue;
      const op = { kind: 'call', route: 'asset_save', args: { id, key: k, text: v[k] }, key: {}, set: {}, seen: {}, title: `اموال ${v.name}: ${label.replace(' *', '')}` };
      LOCAL_CALL.asset_save(op); queue(op);
    }
  }));
}
LOCAL_CALL.asset_save = o => {
  const a = o.args;
  if (a.id == null) { fillRow('asset', o.key.tmp, { name: a.name }); AKEYS.forEach(([k]) => x(`UPDATE asset SET ${k} = ? WHERE id = ?`, [a[k] || null, o.key.tmp])); }
  else if (AKEYS.some(([k]) => k === a.key)) x(`UPDATE asset SET ${a.key} = ? WHERE id = ?`, [a.text || null, a.id]);
};
