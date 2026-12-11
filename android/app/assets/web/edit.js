// Phone edits (0.4.0). An edit is written to the phone's copy at once and queued in outbox.json as one op:
//   { id, at, who, kind, key, set, seen, title, st }   kind: att | piece | report | emp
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
  return s !== '' && !isNaN(+s) ? (+s === 0 ? null : +s) : s;
}
const same = (a, b) => norm(a) === norm(b);

// ---------------------------------------------------------------- the phone copy's values (same fields as Phone.Current)
const EMP_FIELDS = ['first_name', 'last_name', 'national_id', 'personnel_no', 'job_title', 'contractor_id', 'mobile', 'notes', 'active'];
const CUR = {
  att: k => { const r = q(`SELECT status, lunch FROM attendance WHERE employee_id = ? AND work_date LIKE ?`, [String(k.employee_id), k.date + '%'])[0];
              return { status: r ? r.status : null, lunch: r ? r.lunch : 0 }; },
  piece: k => Object.fromEntries(q(`SELECT work_item_id i, quantity n FROM piecework_entry WHERE employee_id = ? AND work_date LIKE ?`, [String(k.employee_id), k.date + '%']).map(r => ['q' + r.i, r.n])),
  report: k => {
    const r = q(`SELECT id, headcount, transport_count, notes, problems FROM daily_report WHERE contractor_id = ? AND report_date LIKE ?`, [String(k.contractor_id), k.date + '%'])[0];
    if (!r) return {};
    const c = { headcount: r.headcount, transport: r.transport_count, notes: r.notes, problems: r.problems };
    q(`SELECT work_item_id i, quantity n FROM daily_report_line WHERE report_id = ?`, [String(r.id)]).forEach(l => c['l' + l.i] = l.n);
    return c;
  },
  emp: k => q(`SELECT ${EMP_FIELDS.join(', ')} FROM employee WHERE id = ?`, [String(k.id)])[0] || {},
};

// ---------------------------------------------------------------- write one op into the phone copy
const LOCAL = {
  att(k, s) {
    const a = [String(k.employee_id), k.date + '%'];
    if ('status' in s) {
      if (s.status === 'present') x(`INSERT OR IGNORE INTO attendance(work_date, employee_id, status, notes, lunch, created_at, updated_at) VALUES(?, ?, 'present', NULL, 0, ?, ?)`, [k.date, k.employee_id, stampNow(), stampNow()]);
      else x(`DELETE FROM attendance WHERE employee_id = ? AND work_date LIKE ?`, a);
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
  report(k, s) {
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

/** Save `values` (field -> new value) for one thing: only the changed fields are written and queued. True when something changed. */
function edit(kind, key, values, title) {
  const cur = CUR[kind](key);
  const set = {}, seen = {};
  for (const [f, v] of Object.entries(values)) if (!same(v, cur[f])) { set[f] = v; seen[f] = cur[f] ?? null; }
  if (!Object.keys(set).length) return false;
  LOCAL[kind](key, set);  // throws (nothing queued) when the phone copy refuses it
  outbox.push({ id: Date.now().toString(36) + Math.random().toString(36).slice(2, 8), at: stampNow(), who: who(), kind, key, set, seen, title, st: 'wait' });
  saveBox(); badge(); sendSoon();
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
  for (const o of pending()) try { LOCAL[o.kind](o.key, o.set); } catch (e) { /* the PC will say */ }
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
// fields: { k, label, type: text | num | select | area | check, value, options: [[text, value]] }
function form(title, fields, onSave, extra) {
  const bg = document.createElement('div'); bg.className = 'modal';
  const inp = f => f.type === 'select' ? `<select data-k="${f.k}">${(f.options || []).map(([t, v]) => `<option value="${esc(v)}"${String(v) === String(f.value ?? '') ? ' selected' : ''}>${esc(t)}</option>`).join('')}</select>`
    : f.type === 'area' ? `<textarea data-k="${f.k}" rows="2">${esc(f.value ?? '')}</textarea>`
    : f.type === 'check' ? `<input type="checkbox" data-k="${f.k}"${f.value ? ' checked' : ''}> ${esc(f.text || '')}`
    : `<input data-k="${f.k}" ${f.type === 'num' ? 'inputmode="decimal"' : ''} value="${esc(f.type === 'num' && f.value != null ? fa(f.value) : f.value ?? '')}">`;
  bg.innerHTML = `<div class="card form"><h3>${esc(title)}</h3><div style="max-height:62vh;overflow:auto">
    ${fields.map(f => `<label${f.type === 'check' ? ' class="chk"' : ''}>${esc(f.label)}${inp(f)}</label>`).join('')}</div>
    <p class="msg bad" id="fmsg"></p>
    <div style="display:flex;gap:8px">${extra ? `<button id="fextra">${esc(extra.text)}</button>` : ''}<span style="flex:1"></span><button id="fcancel">انصراف</button><button class="primary" id="fsave">ثبت</button></div></div>`;
  document.body.append(bg);
  $('#fcancel').onclick = () => bg.remove();
  if (extra) $('#fextra').onclick = () => { bg.remove(); extra.onClick(); };
  $('#fsave').onclick = () => {
    try {
      const v = {};
      bg.querySelectorAll('[data-k]').forEach(i => {
        const f = fields.find(z => z.k === i.dataset.k);
        v[f.k] = f.type === 'check' ? (i.checked ? 1 : 0) : f.type === 'num' ? (en(i.value) === '' ? null : +en(i.value)) : i.value.trim();
        if (f.type === 'num' && v[f.k] != null && (isNaN(v[f.k]) || v[f.k] < 0)) throw new Error(`«${f.label}»: فقط عدد مثبت`);
      });
      onSave(v); bg.remove(); draw();
    } catch (e) { $('#fmsg').textContent = e.message; }
  };
  return bg;
}

// ---------------------------------------------------------------- the edit buttons of each page (draw() calls this)
const KIND = { 'سبد باف': 'basket', 'بتن ریز': 'concrete' };
function reportForm(cid, cname, kind) {
  const k = { date: day, contractor_id: cid }, cur = CUR.report(k);
  const items = q(`SELECT id, title, unit FROM work_item WHERE active = 1 AND per_person = 0 AND "group" IN (?, 'consumption') ORDER BY sort, id`, [kind]);
  const fields = [{ k: 'headcount', label: 'تعداد نفرات', type: 'num', value: cur.headcount },
    ...(kind === 'basket' ? [{ k: 'transport', label: 'سرویس ایاب‌وذهاب', type: 'num', value: cur.transport }] : []),
    ...items.map(i => ({ k: 'l' + i.id, label: `${i.title} (${i.unit})`, type: 'num', value: cur['l' + i.id] })),
    { k: 'problems', label: 'مشکلات', type: 'area', value: cur.problems }, { k: 'notes', label: 'توضیحات', type: 'area', value: cur.notes }];
  askWho(() => form(`گزارش ${cname} – ${dayName(day)}`, fields, v => edit('report', k, v, `گزارش ${cname} ${dayName(day)}`)));
}
function pieceForm(empId) {
  const items = q(`SELECT id, title, unit FROM work_item WHERE active = 1 AND per_person = 1 ORDER BY sort, id`);
  const emps = q(`SELECT id, first_name || ' ' || last_name name FROM employee WHERE active = 1 ORDER BY last_name, first_name`);
  const open = id => {
    const cur = id ? CUR.piece({ date: day, employee_id: id }) : {};
    const name = (emps.find(e => e.id == id) || {}).name || '';
    const f = form(`تولید پرسنل – ${dayName(day)}`, [{ k: 'emp', label: 'پرسنل', type: 'select', value: id ?? '', options: [['— انتخاب کنید —', ''], ...emps.map(e => [e.name, e.id])] },
      ...items.map(i => ({ k: 'q' + i.id, label: `${i.title} (${i.unit})`, type: 'num', value: cur['q' + i.id] }))], v => {
        if (!v.emp) throw new Error('پرسنل را انتخاب کنید');
        const { emp, ...vals } = v;
        edit('piece', { date: day, employee_id: +emp }, vals, `تولید ${(emps.find(e => e.id == emp) || {}).name || name} ${dayName(day)}`);
      });
    f.querySelector('[data-k=emp]').onchange = e => { f.remove(); open(e.target.value ? +e.target.value : null); };
  };
  askWho(() => open(empId));
}
function empForm(id) {
  const cur = id != null ? CUR.emp({ id }) : { active: 1 };
  const cons = q(`SELECT id, name FROM contractor WHERE active = 1 ORDER BY id`);
  const L = { first_name: 'نام *', last_name: 'نام خانوادگی *', national_id: 'کد ملی *', personnel_no: 'شماره پرسنلی', job_title: 'سمت', mobile: 'موبایل', notes: 'توضیحات' };
  const fields = Object.entries(L).map(([k, label]) => ({ k, label, type: k === 'notes' ? 'area' : k === 'national_id' || k === 'mobile' ? 'num' : 'text', value: cur[k] }));
  fields.splice(5, 0, { k: 'contractor_id', label: 'پیمانکار / کارگاه', type: 'select', value: cur.contractor_id ?? '', options: [['—', ''], ...cons.map(c => [c.name, c.id])] });
  fields.forEach(f => { if (f.k === 'national_id' || f.k === 'mobile') f.type = 'text'; });  // keep leading zeros
  if (id != null) fields.push({ k: 'active', label: 'وضعیت', type: 'check', text: 'فعال', value: !!cur.active });
  askWho(() => form(id != null ? 'ویرایش پرسنل' : 'پرسنل جدید', fields, v => {
    v.national_id = en(v.national_id); v.mobile = en(v.mobile);
    if (!v.first_name || !v.last_name) throw new Error('نام و نام خانوادگی الزامی است');
    if (!/^\d{10}$/.test(v.national_id)) throw new Error('کد ملی باید ۱۰ رقم باشد');
    v.contractor_id = v.contractor_id === '' ? null : +v.contractor_id;
    const key = { id: id != null ? id : -Date.now() };
    if (id == null) v.active = 1;
    edit('emp', key, v, (id != null ? 'ویرایش ' : 'پرسنل جدید: ') + v.first_name + ' ' + v.last_name);
  }));
}

function bindEdits(el) {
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
  el.querySelectorAll('[data-emp]').forEach(b => b.onclick = () => empForm(b.dataset.emp === '' ? null : +b.dataset.emp));
}
function alertMsg(t) { const s = $('#stamp'); s.textContent = t; s.classList.add('bad'); setTimeout(() => { s.classList.remove('bad'); s.textContent = stamp(); }, 4000); }
