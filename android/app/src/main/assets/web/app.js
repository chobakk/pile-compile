// Pile Compile phone pages: every number comes from the database copy on the phone through A.q(sql, args).
// Edits (0.4.0, edit.js): tap a person on «حضور», «ویرایش» on «تولید», a person on «پرسنل».
// Dates in the database are Gregorian (yyyy-mm-dd); they are shown in the Persian calendar with Intl (no converter needed).
'use strict';
const $ = s => document.querySelector(s);
const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const FA = '۰۱۲۳۴۵۶۷۸۹';
const fa = v => String(v ?? '').replace(/\d/g, d => FA[d]);
const num = v => fa((Math.round((+v || 0) * 10) / 10).toLocaleString('en-US')).replace(/,/g, '٬');
const dt = d => new Date(d + 'T12:00:00Z');
// date parts from Intl, put together by hand: Intl's own Persian order differs between Android versions
const parts = (d, o) => Object.fromEntries(new Intl.DateTimeFormat('fa-IR-u-ca-persian', { ...o, timeZone: 'UTC' }).formatToParts(dt(d)).map(x => [x.type, x.value]));
const dayName = d => { const p = parts(d, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }); return `${p.weekday} ${p.day} ${p.month} ${p.year}`; };
const monthKey = d => { const p = Object.fromEntries(new Intl.DateTimeFormat('en-US-u-ca-persian-nu-latn', { year: 'numeric', month: 'numeric', timeZone: 'UTC' }).formatToParts(dt(d)).map(x => [x.type, x.value])); return p.year.replace(/\D/g, '') + '-' + p.month.padStart(2, '0'); };
const monthName = d => { const p = parts(d, { month: 'long', year: 'numeric' }); return `${p.month} ${p.year}`; };
const addDays = (d, n) => { const x = dt(d); x.setUTCDate(x.getUTCDate() + n); return x.toISOString().slice(0, 10); };

function q(sql, args) {
  const r = JSON.parse(A.q(sql, JSON.stringify(args || [])));
  if (r && r.error) throw new Error(r.error);
  return r;
}
const hasData = () => !!A.have();

let page = 'sum', day = null, empFilter = '', showOff = false;
const back = [];

function lastDay() {
  const r = q(`SELECT max(d) d FROM (SELECT max(work_date) d FROM attendance WHERE status = 'present' UNION ALL SELECT max(report_date) FROM daily_report)`);
  return r.length && r[0].d ? r[0].d.slice(0, 10) : new Date().toISOString().slice(0, 10);
}

// a copy is named pile-yyyyMMdd-HHmmss.db.gz in UTC: show when the main PC sent it
function stamp() {
  const n = A.have(), m = /pile-(\d{4})(\d\d)(\d\d)-(\d\d)(\d\d)(\d\d)/.exec(n || '');
  if (!m) return 'هنوز اطلاعاتی دریافت نشده';
  const t = new Date(Date.UTC(+m[1], m[2] - 1, +m[3], +m[4], +m[5], +m[6]));
  const p = Object.fromEntries(new Intl.DateTimeFormat('fa-IR-u-ca-persian', { day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZone: 'Asia/Tehran' }).formatToParts(t).map(x => [x.type, x.value]));
  return `اطلاعات رایانه اصلی: ${p.day} ${p.month}، ساعت ${p.hour}:${p.minute}`;
}

function dayBar() {
  return `<div class="day"><button data-d="-1">روز قبل</button><b class="tap" data-goday>${esc(dayName(day))}</b><button data-d="1">روز بعد</button></div>`;
}

const PAGES = {
  sum() {
    const mk = monthKey(day);
    const perDay = sql => Object.fromEntries(q(sql).map(r => [r.d.slice(0, 10), r.n]));
    const pres = perDay(`SELECT work_date d, count(*) n FROM attendance WHERE status = 'present' GROUP BY work_date`);
    const grp = g => perDay(`SELECT r.report_date d, sum(l.quantity) n FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id
                             JOIN work_item w ON w.id = l.work_item_id WHERE w."group" = '${g}' GROUP BY r.report_date`);
    const pour = grp('concrete'), basket = grp('basket');
    const month = o => Object.entries(o).filter(([d]) => monthKey(d) === mk).reduce((s, [, n]) => s + n, 0);
    const active = q(`SELECT count(*) n FROM employee WHERE active = 1`)[0].n;
    const types = q(`SELECT w.title t, sum(l.quantity) n FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id JOIN work_item w ON w.id = l.work_item_id
                     WHERE w."group" = 'concrete' AND r.report_date LIKE ? GROUP BY w.id ORDER BY w.sort, w.id`, [day + '%']);
    const k = (t, v, s) => `<div class="kpi"><span>${t}</span><b>${num(v)}</b><small>${s}</small></div>`;
    return dayBar() + `<div class="kpis">
        ${k('شمع بتن‌ریزی‌شده', pour[day] || 0, 'در ' + monthName(day) + ': ' + num(month(pour)))}
        ${k('سبد بافته‌شده', basket[day] || 0, 'در ' + monthName(day) + ': ' + num(month(basket)))}
        ${k('حاضر', pres[day] || 0, 'از ' + num(active) + ' پرسنل فعال')}
        ${k('نفر-روز حضور ماه', month(pres), monthName(day))}
      </div>
      <div class="card"><h2>بتن‌ریزی به تفکیک نوع</h2>${types.length ? types.map(r => `<div class="row"><span>${esc(r.t)}</span><b>${num(r.n)}</b></div>`).join('') : '<div class="m">در این روز بتن‌ریزی ثبت نشده</div>'}</div>
      ${workplaceCard()}${contractCard()}`;
  },

  att() {
    const rows = q(`SELECT e.id, e.first_name || ' ' || e.last_name name, e.job_title job, coalesce(c.name, 'بدون پیمانکار') con, a.lunch
                    FROM attendance a JOIN employee e ON e.id = a.employee_id LEFT JOIN contractor c ON c.id = e.contractor_id
                    WHERE a.work_date LIKE ? AND a.status = 'present' ORDER BY con, e.last_name`, [day + '%']);
    // two states only (1.9.5): an active person without a present mark that day is absent
    const absent = q(`SELECT e.id, e.first_name || ' ' || e.last_name name, e.job_title job, coalesce(c.name, 'بدون پیمانکار') || CASE WHEN e.active = 1 THEN '' ELSE ' (غیرفعال)' END con
                      FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id
                      WHERE (e.active = 1${showOff ? ' OR 1' : ''}) AND NOT EXISTS (SELECT 1 FROM attendance a WHERE a.employee_id = e.id AND a.work_date LIKE ? AND a.status = 'present')
                      ORDER BY con, e.last_name`, [day + '%']);
    const groups = {};
    rows.forEach(r => (groups[r.con] = groups[r.con] || []).push(r));
    let h = dayBar() + `<p class="msg">حاضر: ${num(rows.length)} نفر · غایب: ${num(absent.length)} نفر · برای تغییر حضور روی نام بزنید</p><div class="actions"><button id="showoff">${showOff ? 'پنهان کردن غیرفعال‌ها' : 'نمایش غیرفعال‌ها هم'}</button></div>`;
    if (!rows.length) h += '<div class="card"><div class="m">در این روز حضوری ثبت نشده</div></div>';
    else h += '<div class="card actions"><button data-delatt>پاک کردن حضور همه در این روز</button></div>';
    Object.entries(groups).forEach(([con, list]) => {
      h += `<div class="card"><h2>${esc(con)} – ${num(list.length)} نفر</h2>${list.map(r => `<div class="row tap" data-att="${r.id}" data-st="present" data-name="${esc(r.name)}"><span>${esc(r.name)}</span><span class="m">${esc(r.job)} <span class="chip${r.lunch ? ' on' : ''}" data-lunch="${r.lunch ? 1 : 0}">ناهار</span></span></div>`).join('')}</div>`;
    });
    if (absent.length) h += `<div class="card"><h2 class="bad">غایب – ${num(absent.length)} نفر</h2>${absent.map(r => `<div class="row tap" data-att="${r.id}" data-st="" data-name="${esc(r.name)}"><span>${esc(r.name)}</span><span class="m">${esc(r.con)}</span></div>`).join('')}</div>`;
    return h;
  },

  prod() {
    const reps = q(`SELECT r.id, r.contractor_id cid, c.name con, trim(c.workshop_label) lbl, r.headcount, r.problems, r.notes FROM daily_report r JOIN contractor c ON c.id = r.contractor_id
                    WHERE r.report_date LIKE ? ORDER BY c.name`, [day + '%']);
    const editBtn = (cid, name, lbl, text) => KIND[lbl] ? `<button data-rep="${cid}" data-name="${esc(name)}" data-kind="${KIND[lbl]}">${text}</button>` : '';
    let h = dayBar();
    const missing = q(`SELECT id, name, trim(workshop_label) lbl FROM contractor WHERE active = 1 ORDER BY id`).filter(c => KIND[c.lbl] && !reps.some(r => r.cid === c.id));
    if (missing.length) h += `<div class="card actions">${missing.map(c => editBtn(c.id, c.name, c.lbl, '+ گزارش ' + esc(c.name))).join('')}</div>`;
    reps.forEach(r => {
      const lines = q(`SELECT w.title t, w.unit u, l.quantity n FROM daily_report_line l JOIN work_item w ON w.id = l.work_item_id
                       WHERE l.report_id = ? AND l.quantity > 0 ORDER BY w.sort, w.id`, [String(r.id)]);
      h += `<div class="card"><h2 class="hbar"><span>${esc(r.con)}${r.headcount ? ' – ' + num(r.headcount) + ' نفر' : ''}</span>${editBtn(r.cid, r.con, r.lbl, 'ویرایش')}</h2>
        ${lines.map(l => `<div class="row"><span>${esc(l.t)}</span><b>${num(l.n)} <span class="tag">${esc(l.u)}</span></b></div>`).join('') || '<div class="m">کاری ثبت نشده</div>'}
        ${r.problems ? `<p class="bad">مشکلات: ${esc(r.problems)}</p>` : ''}${r.notes ? `<p class="m">${esc(r.notes)}</p>` : ''}</div>`;
    });
    const pw = q(`SELECT w.title t, w.unit u, sum(p.quantity) n, count(DISTINCT p.employee_id) k FROM piecework_entry p JOIN work_item w ON w.id = p.work_item_id
                  WHERE p.work_date LIKE ? GROUP BY w.id ORDER BY w.sort, w.id`, [day + '%']);
    const per = q(`SELECT p.employee_id id, e.first_name || ' ' || e.last_name name, group_concat(w.title || ': ' || p.quantity, '، ') t FROM piecework_entry p
                   JOIN employee e ON e.id = p.employee_id JOIN work_item w ON w.id = p.work_item_id WHERE p.work_date LIKE ? GROUP BY p.employee_id ORDER BY e.last_name`, [day + '%']);
    h += `<div class="card"><h2 class="hbar"><span>تولید پرسنل</span><span>${per.length ? '<button data-delpiece>حذف همه</button> ' : ''}<button data-piece="">+ ثبت</button></span></h2>${pw.map(l => `<div class="row"><span>${esc(l.t)} <span class="tag">(${num(l.k)} نفر)</span></span><b>${num(l.n)} <span class="tag">${esc(l.u)}</span></b></div>`).join('')}
      ${per.map(r => `<div class="row tap" data-piece="${r.id}"><span>${esc(r.name)}<br><span class="m">${esc(fa(String(r.t).replace(/\.0(?=،|$)/g, '')))}</span></span><span class="m">ویرایش</span></div>`).join('')}</div>`;

    return h;
  },

  emp() {
    const mk = monthKey(day);
    const days = {};
    q(`SELECT employee_id id, work_date d FROM attendance WHERE status = 'present' AND work_date >= ?`, [addDays(day, -40)])
      .forEach(r => { if (monthKey(r.d.slice(0, 10)) === mk) days[r.id] = (days[r.id] || 0) + 1; });
    const list = q(`SELECT e.id, e.first_name || ' ' || e.last_name name, e.job_title job, coalesce(c.name, '') con, e.personnel_no no
                    FROM employee e LEFT JOIN contractor c ON c.id = e.contractor_id WHERE e.active = ? ORDER BY e.last_name, e.first_name`, [showOff ? '0' : '1']);
    const f = empFilter.trim();
    const shown = f ? list.filter(r => (r.name + ' ' + r.job + ' ' + r.con + ' ' + (r.no || '')).includes(f)) : list;
    return `<input type="search" id="find" placeholder="جستجوی نام، سمت یا پیمانکار" value="${esc(empFilter)}">
      <div class="actions"><button data-emp="">+ پرسنل جدید</button><button id="showoff">${showOff ? 'نمایش فعال‌ها' : 'نمایش غیرفعال‌ها'}</button></div>
      <div class="actions"><button id="xlact">اکسل فعال‌ها</button><button id="pdfact">PDF / چاپ فعال‌ها</button></div>
      <p class="msg">${num(shown.length)} نفر ${showOff ? 'غیرفعال' : 'فعال'} · روزهای حضور در ${monthName(day)} · برای ویرایش روی نام بزنید</p>
      <div class="card">${shown.map(r => `<div class="row tap" data-emp="${r.id}"><span>${esc(r.name)}<br><span class="m">${esc(r.job)}${r.con ? ' · ' + esc(r.con) : ''}</span></span><b>${num(days[r.id] || 0)}</b></div>`).join('') || '<div class="m">کسی پیدا نشد</div>'}</div>
      <div class="card"><h2 class="hbar"><span>پیمانکارها</span><button data-con="">+ پیمانکار</button></h2>${q(`SELECT id, name, workshop_label lbl, active FROM contractor ORDER BY active DESC, id`)
        .map(c => `<div class="row tap" data-con="${c.id}"><span>${esc(c.name)}<br><span class="m">${esc(c.lbl || '')}</span></span><span class="m">${c.active ? 'فعال' : 'غیرفعال'}</span></div>`).join('')}</div>`;
  },

  weekly() {
    const rows = weeklyIn(), others = weeklyAll().filter(r => !r.in);
    return `<div class="actions"><input id="wadd" list="wadd-list" placeholder="افزودن: نام یا کد ملی"><datalist id="wadd-list">${others.map(r => `<option value="${esc(`${r.first_name} ${r.last_name} – ${r.national_id}`)}">`).join('')}</datalist><button id="waddgo">افزودن</button></div>
      <div class="actions"><button id="wxl">اکسل</button><button id="wpdf">PDF / چاپ</button></div>
      <p class="msg">${num(rows.length)} نفر · همه پرسنل فعال، کم و زیاد با دست · برای ویرایش مشخصات یا حذف از لیست روی نام بزنید</p>
      <div class="card">${rows.map(r => `<div class="row tap" data-wk="${r.id}" data-name="${esc(r.first_name + ' ' + r.last_name)}"><span>${num(r.row)}. ${esc(r.first_name + ' ' + r.last_name)}<br><span class="m">${esc(r.job || '')} · ${esc(fa(r.national_id))}</span></span><span class="m">ویرایش</span></div>`).join('') || '<div class="m">کسی در لیست نیست</div>'}</div>`;
  },
  fin: () => finPage(),
  forms: () => formsPage(),
  more: () => morePage(),
};

function draw() {
  document.querySelectorAll('#nav a').forEach(a => a.classList.toggle('on', a.dataset.p === page));
  $('#stamp').textContent = stamp();
  const el = $('#page');
  if (!hasData()) { el.innerHTML = '<div class="empty">برای دیدن اطلاعات، «بروزرسانی» را بزنید.<br>اینترنت لازم است.</div>'; return; }
  try {
    if (!day) day = lastDay();
    el.innerHTML = PAGES[page]();
  } catch (e) { el.innerHTML = `<div class="empty bad">خطا: ${esc(e.message)}</div>`; return; }
  el.querySelectorAll('[data-d]').forEach(b => b.onclick = () => { day = addDays(day, +b.dataset.d); draw(); });
  bindEdits(el);
  const so = $('#showoff'); if (so) so.onclick = () => { showOff = !showOff; draw(); };
  const xa = $('#xlact'); if (xa) xa.onclick = () => exportActive('xl');
  const pa = $('#pdfact'); if (pa) pa.onclick = () => exportActive('pdf');
  const wp = $('#wpedit'); if (wp) wp.onclick = workplaceForm;
  el.querySelectorAll('[data-wk]').forEach(r => r.onclick = () => form(`${r.dataset.name} از لیست هفتگی حذف شود؟`, [], () => weeklySet(+r.dataset.wk, false, r.dataset.name), { text: 'ویرایش مشخصات', onClick: () => empForm(+r.dataset.wk) }, 'بله، حذف شود'));
  const wx = $('#wxl'); if (wx) wx.onclick = () => exportWeekly('xl');
  const wpf = $('#wpdf'); if (wpf) wpf.onclick = () => exportWeekly('pdf');
  const wg = $('#waddgo'); if (wg) wg.onclick = () => {
    const v = en($('#wadd').value), nid = (v.match(/\d{8,10}/) || [])[0], name = v.split('–')[0].trim();
    const hit = weeklyAll().filter(r => !r.in && (nid ? r.national_id === nid.padStart(10, '0') : name && (r.first_name + ' ' + r.last_name).includes(name)));
    if (hit.length !== 1) return alertMsg(hit.length ? 'چند نفر پیدا شد: از فهرست انتخاب کنید' : 'این نفر در پرسنل نیست یا همین حالا در لیست است');
    weeklySet(hit[0].id, true, hit[0].first_name + ' ' + hit[0].last_name);
  };
  el.querySelectorAll('[data-contract]').forEach(r => r.onclick = () => contractOpen(+r.dataset.contract));
  badge();
  const find = $('#find');
  if (find) find.oninput = () => { empFilter = find.value; const pos = find.selectionStart; draw(); const n = $('#find'); n.focus(); n.setSelectionRange(pos, pos); };
}

document.querySelectorAll('#nav a').forEach(a => a.onclick = () => { if (a.dataset.p !== page) { back.push(page); page = a.dataset.p; draw(); scrollTo(0, 0); } });
window.goBack = () => { const m = document.querySelector('.modal'); if (m) { m.remove(); return true; } if (!back.length) return false; page = back.pop(); draw(); return true; };

const btn = $('#sync');
let atLast = true;  // the page shows the newest day: after a refresh it moves to the new newest day, else it stays put
function sync() { if (btn.disabled) return; atLast = !day || day === lastDay(); btn.disabled = true; btn.textContent = 'در حال دریافت…'; A.sync(); }
window.sync = sync;  // Main.onResume: every return to the app asks for the newest copy
setInterval(sync, 120000);  // and every 2 minutes while it is open (timers pause in the background)
window.onSync = (st, text) => {
  btn.disabled = false; btn.textContent = 'بروزرسانی';
  if (st === 'ok') { afterCopy(); if (atLast) day = null; if (!document.querySelector('.modal') && document.activeElement !== $('#find')) draw(); else $('#stamp').textContent = stamp(); }
  else if (st === 'same') { $('#stamp').textContent = stamp() + ' (جدیدترین)'; send(); }
  else $('#stamp').textContent = 'دریافت نشد: ' + text;
};
btn.onclick = sync;

// About + «check for update» of the app itself (not the data): Main.checkApp asks the private repo, then Android's installer takes over
const CHANGES = [['۱٫۲٫۱۹', '«ویرایش از گوشی»: نوار بالا و منوی پایین دیگر زیر ساعت و دکمه‌های گوشی نمی‌روند و صفحه با باز شدن کیبورد هم درست جا می‌شود'],
  ['۱٫۲٫۱۸', 'همه چیز، در همه منوها و برای هر تاریخی قابل ویرایش شد: روی تاریخ بالای صفحه بزنید و به هر روز یا ماهی بروید؛ انتقال گزارش یا تولید به تاریخ یا نفر دیگر؛ همه مشخصات پرسنل؛ نفر، رسید و «کسر شد» مساعده؛ قیمت‌ها و حقوق پایه گذشته؛ حقوق ماه‌های واردشده از فایل؛ متن و ردیف‌های صورت وضعیت، فرم‌ها و گیت پاس؛ ماشین‌آلات و برنامه تولید'],
  ['۱٫۲٫۱۷', 'ویرایش کامل گزارش روزانه: در «کنترل پروژه» روی هر ردیف بزنید (کارها، تعداد نفرات، حضور، ماشین‌آلات، موانع)، برای همه روزها؛ «تکی»، «روز مزد» و توضیحات در تولید پرسنل'], ['۱٫۲٫۱۶', 'داشبورد: جدول آمار روزانه غذا (حضور و ناهار هر روز)'], ['۱٫۲٫۱۵', 'همه منوهای رایانه روی گوشی: «بیشتر» (کنترل پروژه، آمار روزانه، جستجوی نفر، درخواست گیت پاس، بیمه پیمانکاران، نفر روز و تولید کلی، فرم خام، بررسی داده‌ها، تاریخچه تغییرات)؛ «حقوق» کامل مثل رایانه و «روز پرداخت» در مالی'], ['۱٫۲٫۱۴', 'اموال: کد و شماره سریال با عدد انگلیسی ذخیره می‌شود، مثل رایانه'], ['۱٫۲٫۱۳', 'مالی: «صورت وضعیت» (دیدن، جدید با تعداد شمع از تولید، ویرایش، حذف، PDF) و «فایل مالیاتی» (هزینه‌های مالیاتی ماه و اکسل)؛ فرم‌ها: «اموال» (فهرست، کالای جدید، ویرایش، بیرون بودن از خروج موقت)'], ['۱٫۲٫۱۰', 'مساعده: تاریخ، مبلغ، حساب و توضیحات را می‌شود ویرایش کرد'], ['۱٫۲٫۸', 'حقوق: روزی که «روز مزد» خورده، مزد روزانه هم می‌گیرد (حتی اگر حضور آن روز زده نشده) و روز کنتراتی حساب نمی‌شود؛ پول کارمزدی آن روز هم می‌ماند'], ['۱٫۲٫۷', 'برش: در فرم تولید پرسنل تیک بزنید آن روز با چه کسانی برش کرده؛ پول برش آن گروه فقط بین خودشان تقسیم می‌شود'], ['۱٫۲٫۶', 'حقوق: روز کنتراتی = تعداد روزهای «تولید پرسنل» در ماه؛ روز مزد = روز حضور − روز کنتراتی'], ['۱٫۲٫۵', 'تولید پرسنل، برش: «گروه» – کسانی که آن روز با هم کار کرده‌اند یک شماره می‌گیرند و پول برش هر گروه فقط بین خودشان تقسیم می‌شود'], ['۱٫۲٫۴', 'خلاصه قرارداد: طرفین، مبلغ، مدت و بندهای مهم (حسن انجام کار، بیمه، تضمین، جریمه تأخیر، فسخ و …) در یک نگاه'], ['۱٫۲٫۳', 'قرارداد کارگاه: جستجو در متن قرارداد، بندها به تفکیک موضوع و ارقام کلیدی (در «خلاصه»؛ متن از رایانه می‌آید)'], ['۱٫۲٫۲', 'حذف از گوشی: گزارش پیمانکار، تولید یک نفر یا همه تولید پرسنل یک روز، و پاک کردن حضور همه در یک روز (همه با پرسش «حذف شود؟»)'], ['۱٫۲٫۰', 'از گوشی: عکس رسید برای مساعده، پرداخت، هزینه و درآمد؛ «حقوق» (روز کنتراتی، اضافه‌کار، کسر ساعتی، پاداش)؛ طب کار و کلاس ایمنی گیت پاس؛ اطلاعات کارگاه؛ اکسل و PDF پرسنل فعال. برنامه با هر بار باز شدن نسخه تازه را می‌گیرد'], ['۰٫۶٫۱', '«درباره» خودش نسخه جدید را بررسی می‌کند؛ دیگر لازم نیست دکمه را بزنید'], ['۰٫۶٫۰', 'صفحه «فرم‌ها»: نامه، ورود کالا، خروج موقت (با «عودت شد») و گیت پاس از گوشی'], ['۰٫۵٫۰', 'صفحه «مالی»: مساعده، پرداخت، هزینه و درآمد (ثبت، ویرایش، حذف)، قیمت کارها و حقوق پایه؛ پیمانکارها در «پرسنل»'], ['۰٫۴٫۰', 'ویرایش از گوشی: حضور و ناهار، گزارش تولید پیمانکار، تولید پرسنل، پرسنل (جدید، ویرایش، فعال/غیرفعال). تغییرها وقتی برنامه روی رایانه اصلی باز باشد ثبت می‌شوند'], ['۰٫۳٫۰', 'اطلاعات خودکار تازه می‌شود: با هر بار باز کردن برنامه و هر ۲ دقیقه'], ['۰٫۲٫۰', 'دکمه «بررسی به‌روزرسانی» در «درباره»'], ['۰٫۱٫۰', 'نسخه اول: خلاصه، حضور، تولید و پرسنل']];
function about() {
  const bg = document.createElement('div'); bg.className = 'modal';
  bg.innerHTML = `<div class="card"><h3>درباره Pile Compile (نسخه موبایل)</h3>
    <div class="m">نسخه برنامه: ${esc(fa(A.version()))} · نسخه به‌روزرسان: ${esc(fa(A.checker ? A.checker() : '?'))}<br>
    توسعه‌دهنده: مصطفی داودی<br><span dir="ltr">ODCC - Oil Design and Construction Co. | Planning &amp; Project Control</span><br>
    ایمیل: <span dir="ltr">chobakk72@gmail.com</span><br>تلفن: <span dir="ltr">+989035585175</span><br>
    دیدن و ویرایش اطلاعات رایانه اصلی روی گوشی.</div>
    <p class="msg" id="upmsg"></p>
    <div style="display:flex;gap:8px"><button class="primary" id="upchk">بررسی به‌روزرسانی</button><span style="flex:1"></span><button id="upclose">بستن</button></div>
    <h2 style="margin-top:12px">آخرین تغییرات</h2>${CHANGES.slice(0, 10).map(([v, t]) => `<div class="row"><span>${esc(t)}</span><span class="m">${v}</span></div>`).join('')}</div>`;
  document.body.append(bg);
  const close = () => { bg.remove(); window.onApp = null; };
  bg.onclick = e => { if (e.target === bg) close(); };
  $('#upclose').onclick = close;
  const b = $('#upchk'), msg = $('#upmsg');
  b.onclick = () => {
    if (b.dataset.v) return A.installApp();
    b.disabled = true; msg.className = 'msg'; msg.textContent = 'در حال بررسی نسخه جدید…';
    window.onApp = (st, text) => {
      b.disabled = false; b.textContent = 'بررسی دوباره';
      if (st === 'same') msg.textContent = `برنامه به‌روز است ✓ (نسخه ${fa(text)})`;
      else if (st === 'ready') { msg.textContent = `نسخه ${fa(text)} دریافت شد. «نصب» را بزنید و در صفحه اندروید تأیید کنید.`; b.textContent = 'نصب'; b.dataset.v = text; A.installApp(); }
      else { msg.className = 'msg bad'; msg.textContent = 'بررسی انجام نشد (اینترنت را بررسی کنید): ' + text; }
    };
    A.checkApp();
  };
  b.onclick();  // opening About is the check; the button stays for «نصب» and a retry
}
$('#box').onclick = showBox;
draw();
sync();  // every start asks for the newest copy; offline, the last copy stays
