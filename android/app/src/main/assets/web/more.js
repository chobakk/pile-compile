// 1.2.15 (PC 1.9.75): the rest of the PC's menus. Loaded after edit.js, before app.js.
// Pages built from the PC's own sums (payroll, pay day, project report, man-days, checks) read table phone_view of the copy (dotnet\src\ApiPhone.cs);
// the rest are worked out here from the copy, like the PC routes they mirror (named next to each).
'use strict';

const view = k => { try { const r = q(`SELECT v FROM phone_view WHERE k = ?`, [k])[0]; return r ? JSON.parse(r.v) : null; } catch (e) { return null; } };
const NOVIEW = '<div class="card"><div class="m">این بخش را رایانه اصلی حساب می‌کند و هنوز نفرستاده؛ برنامه رایانه اصلی را به نسخه ۱٫۹٫۷۵ به‌روز کنید و «بروزرسانی» بزنید.</div></div>';

// ---------------------------------------------------------------- a scrolling table; cols [key, title, kind (m money, n number, f digits), total]
const cellv = (c, v) => v == null || v === '' ? '' : c[2] === 'm' || c[2] === 'n' ? num(v) : c[2] === 'f' ? fa(v) : esc(String(v));
function grid(cols, rows, tap) {
  const foot = cols.some(c => c[3]) ? `<tr class="ft">${cols.map((c, i) => `<td>${c[3] ? cellv(c, rows.reduce((s, r) => s + (+r[c[0]] || 0), 0)) : i ? '' : 'جمع'}</td>`).join('')}</tr>` : '';
  return `<div class="tbl"><table class="g"><tr>${cols.map(c => `<th>${esc(c[1])}</th>`).join('')}</tr>
    ${rows.map((r, i) => `<tr${tap && tap(r) != null ? ` class="tap" data-tap="${esc(tap(r))}"` : ''}${r._bad ? ' style="color:var(--bad)"' : ''}>${cols.map(c => `<td>${cellv(c, r[c[0]])}</td>`).join('')}</tr>`).join('')}${foot}</table></div>`;
}
/** PDF / print of a table, as the PC's gridHtml */
function gridPdf(title, cols, rows) {
  const B = 'border:1px solid #555;padding:3px 5px;text-align:center;vertical-align:middle';
  const foot = cols.some(c => c[3]) ? `<tr>${cols.map((c, i) => `<td style="${B};font-weight:bold;background:#F2F2F2">${c[3] ? cellv(c, rows.reduce((s, r) => s + (+r[c[0]] || 0), 0)) : i ? '' : 'جمع'}</td>`).join('')}</tr>` : '';
  prt(title, `<div style="font-size:14pt;font-weight:bold;color:#2F5597;margin-bottom:6px">${esc(title)}</div><table style="border-collapse:collapse;width:100%;font-size:8.5pt">
    <tr>${cols.map(c => `<th style="${B};background:#D9E1F2">${esc(c[1])}</th>`).join('')}</tr>${rows.map(r => `<tr>${cols.map(c => `<td style="${B}">${cellv(c, r[c[0]])}</td>`).join('')}</tr>`).join('')}${foot}</table>`, true);
}
/** Android's print screen (PDF or printer); landscape unless told otherwise (A.print3 from 1.2.15, older builds always landscape) */
function prt(title, body, land) {
  const html = `<!DOCTYPE html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><style>@font-face{font-family:Vazirmatn;src:url(file:///android_asset/web/vazir.ttf)}
    @page{size:A4 ${land ? 'landscape' : 'portrait'};margin:8mm}body{font-family:Vazirmatn,Tahoma,sans-serif;color:#000;margin:0}.pg{page-break-after:always}.pg:last-child{page-break-after:auto}</style></head><body dir="rtl">${body}</body></html>`;
  if (A.print3) A.print3(title, html, !!land); else if (A.print) A.print(title, html); else alertMsg('برنامه را به‌روز کنید');
}
const LOGO = 'file:///android_asset/web/logo.jpg';
const isoJ = s => { const i = toIso(en(s)); if (!i) throw new Error(`«${s}»: تاریخ را مثل ۱۴۰۵/۰۹/۲۰ بنویسید`); return i; };

// ---------------------------------------------------------------- مالی › حقوق (the PC's کارکرد و حقوق, view payroll|y/m) and روز پرداخت
let paySub = 'staff', pdFrom = null, pdTo = null;
const PAY_COLS = [['name', 'نام'], ['daily_wage', 'مزد روزانه', 'm'], ['attendance_days', 'روز حضور', 'n', 1], ['contract_days', 'روز کنتراتی', 'n', 1], ['wage_days', 'روز مزد', 'n', 1],
  ['hourly_deduction_h', 'کسر ساعتی', 'n'], ['incentive_ot_h', 'اضافه‌کار تشویقی', 'n'], ['hourly_ot_h', 'اضافه‌کار ساعتی', 'n'], ['final_hours', 'ساعت نهایی', 'n', 1],
  ['piecework_amount', 'کنتراتی', 'm', 1], ['bonus', 'پاداش', 'm', 1], ['final_pay', 'حقوق نهایی', 'm', 1], ['advance', 'مساعده ماه', 'm', 1], ['debt', 'بدهی ماه قبل', 'm', 1], ['net_pay', 'خالص پرداختی', 'm', 1]];
const PIECE_COLS = [['name', 'نام و نام خانوادگی'], ['rebar_cut', 'برش', 'm', 1], ['stirrup', 'خاموت', 'm', 1], ['box_weld', 'فول جوش', 'm', 1], ['box_assembly', 'مونتاژ', 'm', 1], ['total', 'جمع کل', 'm', 1]];
const DET_COLS = [['item', 'کار'], ['quantity', 'تعداد', 'n', 1], ['meters', 'متراژ', 'n', 1], ['unit_price', 'قیمت واحد', 'm'], ['basis', 'مبنا'], ['piece_price', 'قیمت هر عدد', 'm'], ['amount', 'مبلغ (ریال)', 'm', 1]];
function payView() {
  const { y, m } = payMonth(), d = view(`payroll|${y}/${m}`);
  if (!d) return null;
  const subs = [['staff', 'حقوق پرسنل'], ['basket', 'کارکرد ' + d.basket.name], ['concrete', 'کارکرد ' + d.concrete.name], ['piece', 'مبلغ تولید پرسنل']];
  let h = `${monthBar()}
    <div class="actions">${subs.map(([k, t]) => `<button data-paysub="${k}"${k === paySub ? ' class="primary"' : ''}>${esc(t)}</button>`).join('')}</div>`;
  if (paySub === 'staff') {
    const short = d.staff.filter(r => r.att_short).map(r => r.name), dw = d.staff.filter(r => r.dw_no_att).map(r => r.name);
    h += `<div class="actions"><button data-paypdf>PDF / چاپ</button></div>
      <p class="msg">فقط پرسنل محمودیان · حقوق نهایی = ساعت نهایی × مزد روزانه ÷ ۱۰ + کنتراتی + پاداش · خالص = حقوق نهایی − مساعده − بدهی ماه قبل · برای روز کنتراتی، اضافه‌کار، کسر ساعتی و پاداش روی نام بزنید (در ماه‌های واردشده از فایل، مزد روزانه، روز حضور و کنتراتی هم)</p>
      ${short.length ? `<p class="msg bad">حضور ناقص (روز کنتراتی بیشتر از حضور): ${esc(short.join('، '))}</p>` : ''}${dw.length ? `<p class="msg bad">«روز مزد» بدون حضور: ${esc(dw.join('، '))}</p>` : ''}
      <div class="card">${grid(PAY_COLS, d.staff, r => r.employee_id)}</div>`;
  } else if (paySub === 'piece') h += `<div class="card">${grid(PIECE_COLS, d.piece)}</div>`;
  else {
    const x = d[paySub], sc = [['label', ''], ...x.summary.months.map((mm, i) => ['m' + i, MONTHS[mm - 1], 'n']), ['total', 'جمع کل', 'n']];
    h += `<div class="card">${grid(sc, x.summary.rows)}</div><p class="msg">ریز ${esc(monthName(day))}: کار × قیمت همان روز = مبلغ</p><div class="card">${grid(DET_COLS, x.detail)}</div>`;
  }
  return h;
}
function payDayPage() {
  const months = view('payroll_months');
  if (!months) return NOVIEW;
  pdFrom = pdFrom || months[0]; pdTo = pdTo || months[0];
  const opt = sel => months.map(m => `<option value="${esc(m)}"${m === sel ? ' selected' : ''}>${esc(fa(m))}</option>`).join('');
  let h = `<div class="actions form"><label>از ماه<select id="pdfrom">${opt(pdFrom)}</select></label><label>تا ماه<select id="pdto">${opt(pdTo)}</select></label></div>`;
  const d = payDayView();
  if (!d) return h + '<div class="card"><div class="m">روز پرداخت روی گوشی فقط برای ۶ ماه آخر حقوق است؛ بازه قدیمی‌تر را روی رایانه ببینید</div></div>';
  const r = d.result, sum = k => r.rows.reduce((s, x) => s + (+x[k] || 0), 0);
  return h + `<div class="kpis"><div class="kpi"><span>جمع پرداختی</span><b>${num(sum('pay'))}</b><small>ریال – به پرسنل</small></div><div class="kpi"><span>بدهی به ما</span><b>${num(sum('owed'))}</b><small>ریال</small></div></div>
    <div class="actions"><button data-pdpdf>PDF / چاپ</button></div><p class="msg">برای شماره کارت و شبا روی نام بزنید</p><div class="card">${grid(payDayCols(r), r.rows, z => z.national_id)}</div>`;
}
const ymNum = m => m.split('/').reduce((s, v) => s * 100 + +v, 0);
const payDayView = () => { const [f, t] = [pdFrom, pdTo].sort((a, b) => ymNum(a) - ymNum(b)); return view(`pay_day|${f}|${t}`); };
const payDayCols = r => [['name', 'نام و نام خانوادگی'], ['national_id', 'کد ملی', 'f'], ['daily_wage', 'مزد روزانه', 'm'], ...r.months.map((m, i) => ['m' + i, 'حقوق نهایی ' + MONTHS[m[1] - 1], 'm', 1]),
  ['advance', 'مساعده', 'm', 1], ['debt', 'بدهی قبلی', 'm', 1], ['pay', 'پرداخت (ریال)', 'm', 1], ['owed', 'بدهی به ما', 'm', 1], ['card_no', 'شماره کارت', 'f'], ['iban', 'شماره شبا', 'f']];

// ---------------------------------------------------------------- «بیشتر»: every other PC menu
let moreTab = null, srch = { who: '', from: '', to: '' }, ins = { cid: '', from: '', to: '' }, gpKind = 'new', gpPick = new Set(), gpDate = '';
const MORE = [['project', 'کنترل پروژه (گزارش روزانه)'], ['dailyform', 'فرم آمار روزانه'], ['search', 'جستجوی نفر'], ['gporder', 'درخواست گیت پاس'], ['insurance', 'بیمه پیمانکاران'],
  ['repmandays', 'نفر روز و تولید کلی'], ['blank', 'فرم خام'], ['checks', 'بررسی داده‌ها'], ['audit', 'تاریخچه تغییرات']];
function morePage() {
  if (!moreTab) return `<div class="card">${MORE.map(([k, t]) => `<div class="row tap" data-more="${k}"><span>${t}</span><span class="m">‹</span></div>`).join('')}</div>
    <p class="msg">فقط روی رایانه: بیمه تأمین اجتماعی (لیست، پرداخت، افراد، لیست‌های ماهانه و دیسکت؛ دیتابیس برنامه بیمه فقط روی رایانه بیمه است)، ورود از اکسل، پشتیبان‌گیری و انتقال، حذف بازه، کارگاه جدید و تنظیمات.</p>`;
  return `<div class="actions"><button data-more="">‹ بازگشت</button><b style="align-self:center">${MORE.find(z => z[0] === moreTab)[1]}</b></div>` + MOREP[moreTab]();
}
// Entry.DayReport of the PC, worked out from the copy so an edit made here shows at once (1.2.17). Same rows as WorkRows / StaffRows there; tap = what a tap edits.
const WORK_ROWS = [['basket', 'بافت کیج'], ['pour', 'بتن ریزی']].flatMap(([c, t]) => ['p1_12', 'p1_15', 'p2_12', 'p2_15'].map(z => [`${c}_${z}`, `${t} پارت ${z[1]} - ${z.slice(3)} متری`]));
const STAFF_ROWS = [['آرماتور بند', 'basket'], ['قالب بند و بتن ریز', 'concrete'], ['جوشکار', null, ['جوشکار']], ['خاموت زن', null, ['خاموت']], ['فورمن', null, ['فورمن']], ['بویلر من', null, ['بویلر']],
  ['برش کار', null, ['برش']], ['اداری و مالی', null, ['اداری', 'مالی', 'منشی']], ['مدیریت', null, ['مدیریت', 'سرپرست']], ['ایمنی', null, ['ایمنی', 'ايمني']]];
function kindContractors() {  // the last contractor of each kind, as on the PC
  const o = {}; q(`SELECT id, name, trim(coalesce(workshop_label, '')) lbl FROM contractor ORDER BY id`).forEach(c => { if (KIND[c.lbl]) o[KIND[c.lbl]] = c; }); return o;
}
function dayReport(d) {
  const next = addDays(d, 1), sum = o => Object.values(o).reduce((a, b) => a + b, 0);
  const set = (k, dflt) => { const r = q(`SELECT value v FROM app_setting WHERE key = ?`, [k])[0]; if (!r || r.v == null) return dflt; try { return JSON.parse(r.v); } catch (e) { return r.v; } };
  const plan = { plan_daily_target: +set('plan_daily_target', 40), plan_baseline: +set('plan_baseline', -576), plan_baseline_date: set('plan_baseline_date', '2026-09-23') };
  const before = {}, now = {};
  q(`SELECT w.code, r.report_date >= ? t, sum(l.quantity) n FROM daily_report_line l JOIN daily_report r ON r.id = l.report_id JOIN work_item w ON w.id = l.work_item_id WHERE r.report_date < ? GROUP BY 1, 2`, [d, next])
    .forEach(r => (r.t ? now : before)[r.code] = r.n);
  const work = WORK_ROWS.map(([c, label]) => ({ label, before: before[c] || 0, today: now[c] || 0, total: (before[c] || 0) + (now[c] || 0), unit: 'عدد', tap: c.startsWith('pour') ? 'concrete' : 'basket' }));
  for (let i = 0; i < 4; i++) work[i].stock = work[i].total - work[i + 4].total;
  const kinds = kindContractors(), kindIds = Object.values(kinds).map(c => c.id);
  const heads = Object.fromEntries(q(`SELECT contractor_id c, headcount n FROM daily_report WHERE report_date LIKE ?`, [d + '%']).map(r => [r.c, r.n]));
  const emps = q(`SELECT e.contractor_id cid, coalesce(e.job_title, '') job, EXISTS (SELECT 1 FROM attendance a WHERE a.employee_id = e.id AND a.work_date LIKE ? AND a.status = 'present') p FROM employee e WHERE e.active = 1`, [d + '%'])
    .filter(e => !kindIds.includes(e.cid));
  const staff = STAFF_ROWS.map(([role, kind, words]) => {
    if (kind) { const n = (kinds[kind] && heads[kinds[kind].id]) || 0; return { role, total: n, present: n, tap: kind }; }
    const w = emps.filter(e => words.some(z => e.job.includes(z)));
    return { role, total: w.length, present: w.filter(e => e.p).length, tap: 'att' };
  });
  const saved = {};
  q(`SELECT machines m FROM project_day WHERE day < ? AND machines IS NOT NULL ORDER BY day`, [next]).forEach(r => Object.assign(saved, JSON.parse(r.m)));
  const machines = q(`SELECT * FROM machine WHERE active = 1 ORDER BY sort, id`).map(m => {
    const active = +(saved[m.id] ?? m.default_active);
    return { id: m.id, name: m.name, unit: m.unit, kind: m.kind, total: m.total, active, ready: m.kind === 'equipment' ? Math.max(m.total - active, 0) : null };
  });
  const pours = q(`SELECT substr(r.report_date, 1, 10) d, sum(l.quantity) n FROM daily_report r JOIN daily_report_line l ON l.report_id = r.id JOIN work_item w ON w.id = l.work_item_id
                   WHERE w."group" = 'concrete' AND r.report_date >= ? AND r.report_date < ? GROUP BY 1`, [plan.plan_baseline_date, next]).filter(r => r.n);
  const t = (pours.find(r => r.d === d) || {}).n || 0, pb = sum(work.slice(4).map(w => w.before)), pt = sum(work.slice(4).map(w => w.today));
  return { day: d, dayJ: toJal(d), work, staff, machines, staff_total: sum(staff.map(r => r.total)), staff_present: sum(staff.map(r => r.present)),
    pours_before: pb, pours_today: pt, pours_total: pb + pt, dev_today: t ? t - plan.plan_daily_target : 0, dev_all: plan.plan_baseline + sum(pours.map(r => r.n - plan.plan_daily_target)),
    worked: pt !== 0, problems: (q(`SELECT problems p FROM project_day WHERE day = ?`, [d])[0] || {}).p, plan, baseJ: toJal(plan.plan_baseline_date) };
}
const MOREP = {
  project() {
    const r = dayReport(day);
    const k = (t, v, s) => `<div class="kpi"><span>${t}</span><b>${num(v)}</b><small>${s || ''}</small></div>`;
    return dayBar() + `<div class="kpis">${k('تولید شمع تا دیروز', r.pours_before)}${k('تولید شمع امروز', r.pours_today, r.worked ? 'روز کاری' : 'تعطیل')}${k('مجموع', r.pours_total)}
      ${k('اختلاف امروز برنامه', r.dev_today, 'برنامه روزانه ' + fa(r.plan.plan_daily_target))}
      ${k('اختلاف کلی برنامه', r.dev_all, 'از ' + fa(r.baseJ))}</div>
      <p class="msg">برای ویرایش روی هر ردیف بزنید: کارهای اجرایی و تعداد نفرات، حضور، ماشین‌آلات و موانع</p>
      <div class="actions"><button data-pjpdf="0">PDF این روز</button><button data-pjpdf="1">PDF کل ماه</button><button data-pjplan>برنامه تولید</button></div>
      <div class="card">${grid([['label', 'کار های اجرایی'], ['before', 'تا دیروز', 'n'], ['today', 'امروز', 'n'], ['total', 'مجموع', 'n'], ['unit', 'واحد'], ['stock', 'کیج آماده', 'n']], r.work, w => w.tap)}</div>
      <div class="card">${grid([['role', 'نیروی انسانی'], ['total', 'تعداد کلی', 'n', 1], ['present', 'حضور', 'n', 1]], r.staff, s => s.tap)}</div>
      <div class="card"><h2>ماشین آلات</h2>${grid([['name', 'ماشین'], ['active', 'فعال', 'n'], ['ready', 'آماده به کار', 'n'], ['unit', 'واحد']], r.machines, m => m.id)}</div>
      <div class="card"><h2 class="hbar"><span>موانع و مشکلات</span><button data-pjprob>ویرایش</button></h2><div>${esc(r.problems || '—').replace(/\n/g, '<br>')}</div></div>`;
  },
  dailyform() {  // DailyForm + dailyFormHtml: printed from the day's attendance
    const d = dailyData(day), any = d.rows.length;
    return dayBar() + `<div class="actions"><button data-dfpdf${any ? '' : ' disabled'}>PDF / چاپ</button></div>
      <p class="msg">صفحه ۱ محمودیان، صفحه ۲ سایر پیمانکاران · برای تغییر حضور و ناهار روی ردیف بزنید</p>
      <div class="card">${any ? grid([['name', 'نام'], ['job', 'سمت'], ['con', 'پیمانکار'], ['ln', 'ناهار']], d.rows.map(r => ({ ...r, ln: dfLunch(d, r) ? '✓' : '' })), () => 'att') : '<div class="m">برای این روز حضور و غیابی ثبت نشده است</div>'}</div>`;
  },
  search() {  // PersonJobs
    const people = q(`SELECT id, first_name || ' ' || last_name name, national_id FROM employee ORDER BY last_name, first_name`);
    let h = `<div class="card form"><label>نام یا کد ملی<input id="swho" list="swho-l" value="${esc(srch.who)}"><datalist id="swho-l">${people.map(p => `<option value="${esc(p.name + ' – ' + p.national_id)}">`).join('')}</datalist></label>
      <label>از تاریخ<input id="sfrom" inputmode="numeric" placeholder="خالی = از ابتدا" value="${esc(srch.from)}"></label><label>تا تاریخ<input id="sto" inputmode="numeric" placeholder="خالی = امروز" value="${esc(srch.to)}"></label>
      <button class="primary" id="sgo">نمایش</button></div>`;
    const t = en(srch.who); if (!t) return h;
    const hit = people.filter(p => p.name + ' – ' + p.national_id === srch.who || p.national_id.includes(t) || p.name.includes(srch.who.trim()));
    if (hit.length !== 1) return h + `<div class="card"><div class="m">${hit.length ? fa(hit.length) + ' نفر پیدا شد؛ از فهرست یکی را انتخاب کنید' : 'نفری با این نام پیدا نشد'}</div></div>`;
    const d = personJobs(hit[0].id, srch.from ? isoJ(srch.from) : null, srch.to ? isoJ(srch.to) : null);
    return h + `<p class="msg">${esc(hit[0].name)} · کد ملی ${fa(hit[0].national_id)}</p><div class="actions"><button data-emp="${hit[0].id}">ویرایش مشخصات</button></div><div class="kpis"><div class="kpi"><span>حاضر</span><b>${num(d.present)}</b><small>روز</small></div>
      <div class="kpi"><span>غایب</span><b>${num(d.absent)}</b><small>روز</small></div></div>
      <div class="card"><h2>جمع هر کار</h2>${grid([['group', 'گروه'], ['item', 'کار'], ['unit', 'واحد'], ['quantity', 'جمع تعداد', 'n', 1], ['days', 'تعداد روز', 'n', 1]], d.totals)}</div>
      <div class="card"><h2>روز به روز</h2><p class="msg">برای ویرایش آن روز روی ردیف بزنید</p>${grid([['date', 'تاریخ', 'f'], ['status', 'حضور'], ['jobs', 'کارها'], ['notes', 'توضیحات']], d.days.map(r => ({ ...r, _bad: r.status === 'غایب' })), r => 'day:' + r.date)}</div>`;
  },
  gporder() {  // GpOrder: the people's dates and days are set and the request is kept; the PC prints its Excel form, the phone a plain list
    const list = q(`SELECT * FROM gp_pass WHERE kind = ? AND id > 0 ORDER BY last_name, first_name`, [gpKind === 'guest' ? 'guest' : 'staff']).map(r => ({ ...r, name: `${r.first_name || ''} ${r.last_name || ''}`.trim(), left: gpLeft(r) }));
    return `<div class="card form"><label>نوع<select id="gpk">${[['new', 'جدید'], ['renew', 'تمدید'], ['guest', 'مهمان']].map(([k, t]) => `<option value="${k}"${k === gpKind ? ' selected' : ''}>${t}</option>`).join('')}</select></label>
      <label>تاریخ درخواست<input id="gpd" inputmode="numeric" value="${esc(gpDate || fa(toJal(today())))}"></label></div>
      <div class="actions"><button id="gpsoon">رو به انقضا (۷ روز)</button><button class="primary" id="gpgo">ذخیره و چاپ (${fa(gpPick.size)} نفر)</button></div>
      <p class="msg">نفرات را تیک بزنید؛ «ذخیره» تاریخ شروع و مدت آن‌ها را در لیست اصلی می‌گذارد و درخواست روی رایانه ثبت می‌شود</p>
      <div class="card">${list.map(r => `<label class="row chk" style="display:flex;gap:8px"><input type="checkbox" data-gp="${r.id}"${gpPick.has(r.id) ? ' checked' : ''}><span style="flex:1">${esc(r.name)}<br><span class="m">${esc(fa(r.national_id))}</span></span>
        <span class="${r.left != null && r.left <= 7 ? 'bad' : 'm'}">${r.left == null ? '—' : fa(r.left) + ' روز'}</span></label>`).join('') || '<div class="m">کسی در این فهرست نیست</div>'}</div>`;
  },
  insurance() {  // InsList: everyone of a contractor present in the range, for the contractor to choose who is insured
    const cs = q(`SELECT id, name FROM contractor ORDER BY id`);
    let h = `<div class="card form"><label>پیمانکار<select id="icid">${cs.map(c => `<option value="${c.id}"${String(c.id) === String(ins.cid) ? ' selected' : ''}>${esc(c.name)}</option>`).join('')}</select></label>
      <label>از تاریخ<input id="ifrom" inputmode="numeric" placeholder="۱۴۰۵/۰۸/۰۱" value="${esc(ins.from)}"></label><label>تا تاریخ<input id="ito" inputmode="numeric" placeholder="۱۴۰۵/۰۸/۳۰" value="${esc(ins.to)}"></label>
      <button class="primary" id="igo">نمایش</button></div>`;
    if (!ins.from || !ins.to) return h;
    const rows = insList();
    return h + `<div class="actions"><button data-inspdf>PDF / چاپ</button></div><p class="msg">${num(rows.length)} نفر</p><div class="card">${grid(INS_COLS, rows, r => r.national_id)}</div>`;
  },
  repmandays() {
    const d = view('rep_mandays'); if (!d) return NOVIEW;
    return `<div class="actions"><button data-rmpdf>PDF / چاپ</button></div><div class="card">${grid([['n', 'ردیف', 'f'], ['title', 'شرح'], ...d.months.map((m, j) => ['m' + j, m, 'n']), ['total', 'جمع کل', 'n']], d.rows)}</div>`;
  },
  blank() {  // FormList: the same blank PDFs as the PC (assets/forms)
    return [['daily', 'روزانه', 'دو نسخه کنار هم روی یک برگ A4 افقی'], ['kolli', 'کلی', 'یک صفحه A4 عمودی']].map(([dir, t, hint]) => `<div class="card"><h2>${t} · ${hint}</h2>
      ${BLANK[dir].map(n => `<div class="row tap" data-blank="forms/${dir}/${n}.pdf"><span>${n}</span><span class="m">باز کردن / چاپ</span></div>`).join('')}</div>`).join('');
  },
  checks() {  // ChecksRoute (from the PC); merging duplicates stays on the PC: it backs up first
    const rows = view('checks'); if (!rows) return NOVIEW;
    const SEVT = { bad: 'مهم', warn: 'هشدار', info: 'اطلاع' };
    return `<p class="msg">${['bad', 'warn', 'info'].map(s => `${SEVT[s]}: ${fa(rows.filter(r => r.sev === s).length)}`).join(' · ')} · ادغام نفر تکراری روی رایانه</p>
      <div class="card">${rows.map(r => `<div class="row${(r.ids || []).length ? ` tap" data-emp="${r.ids[0]}` : ''}"><span>${esc(r.kind)} · ${esc(r.name || '')}<br><span class="m">${esc(fa(r.detail || ''))}</span></span><span class="${r.sev === 'info' ? 'm' : 'bad'}">${SEVT[r.sev]}</span></div>`).join('') || '<div class="m">مشکلی پیدا نشد ✓</div>'}</div>`;
  },
  audit() {
    const rows = q(`SELECT at, action, module, summary FROM audit_log ORDER BY id DESC LIMIT 300`);
    const ACT = { create: 'افزودن', update: 'ویرایش', delete: 'حذف', import: 'ورود', restore: 'بازیابی' };
    return `<p class="msg">۳۰۰ تغییر آخر</p><div class="card">${rows.map(r => `<div class="row"><span>${esc(r.summary || r.module)}<br><span class="m">${esc(ACT[r.action] || r.action)} · ${esc(fa(toJal(r.at)))} ${esc(fa(String(r.at).slice(11, 16)))}</span></span></div>`).join('') || '<div class="m">تغییری ثبت نشده</div>'}</div>`;
  },
};
const BLANK = { daily: ['بتن ریزی', 'برش', 'خاموت', 'سبد بافی', 'فول جوش', 'مونتاژ'], kolli: ['برش', 'خاموت', 'فول جوش', 'مونتاژ'] };

// ---- data the PC routes work out, here from the copy
function dailyData(d) {
  const cs = q(`SELECT id, name, trim(coalesce(workshop_label, '')) lbl FROM contractor ORDER BY id`);
  const main = (cs.find(c => c.name === 'محمودیان' || c.lbl === 'محمودیان') || {}).id, optIn = cs.filter(c => c.name === 'خوشرو' || c.lbl === 'سبد باف').map(c => c.id);
  const rows = q(`SELECT e.id, e.first_name || ' ' || e.last_name name, e.national_id, coalesce(e.job_title, '') job, e.contractor_id, coalesce(c.name, '') con, a.status, a.lunch
                  FROM attendance a JOIN employee e ON e.id = a.employee_id LEFT JOIN contractor c ON c.id = e.contractor_id WHERE a.work_date LIKE ? ORDER BY e.id`, [d + '%']);
  return { date: d, dateJ: toJal(d), rows, main, optIn };
}
const dfLunch = (d, r) => r.status === 'present' && (!d.optIn.includes(r.contractor_id) || !!r.lunch);
function dailyPdf(d) {  // dailyFormHtml of the PC
  const pages = [d.rows.filter(r => r.contractor_id === d.main), d.rows.filter(r => r.contractor_id !== d.main).sort((a, b) => ((a.contractor_id || 0) - (b.contractor_id || 0)) || a.id - b.id)].filter(p => p.length);
  const td = 'style="border:1px solid #000;padding:7px;text-align:center;vertical-align:middle;font-weight:bold"', green = td.replace('bold"', 'bold;background:#A9D08E"');
  const cols = [['ردیف', 4], ['نام و نام خانوادگی', 20], ['شماره ملی', 13], ['سمت', 11], ['از ساعت', 6], ['الی ساعت', 6], ['تعداد حضور', 7], ['تعداد ناهار', 8], ['توضیحات', 25]];
  const present = d.rows.filter(r => r.status === 'present').length, lunches = d.rows.filter(r => dfLunch(d, r)).length;
  let n = 0;
  prt(`آمار روزانه ${d.dateJ.replace(/\//g, '-')}`, pages.map(page => `<div class="pg"><table dir="rtl" style="border-collapse:collapse;font-size:9pt;width:100%">
    <tr><td ${td} colspan="2"><img src="${LOGO}" width="170"></td><td ${td}>آمار روزانه پیمانکاری<br>محمودیان</td><td ${td} colspan="2">تعداد شام</td>
    <td ${td} colspan="2">تعداد حضور &nbsp; ${fa(present)}</td><td ${td}>تعداد ناهار &nbsp; ${fa(lunches)}</td><td ${td}>تاریخ : &nbsp; ${fa(d.dateJ)}</td></tr>
    <tr>${cols.map(([t, w]) => `<td ${green} width="${w}%">${t}</td>`).join('')}</tr>
    ${page.map(r => { n++; return `<tr>${[fa(n), esc(r.name), fa(r.national_id), esc(r.job), '', '', r.status === 'present' ? fa(1) : '', dfLunch(d, r) ? fa(1) : '', ''].map((v, i) => `<td ${td} width="${cols[i][1]}%">${v}</td>`).join('')}</tr>`; }).join('')}
    <tr>${[['پیمانکار', 2], ['واحد اجرایی', 2], ['مدیریت کارگاه', 5]].map(([t, c]) => `<td ${td} colspan="${c}" height="110" valign="top">${t}<br><br>امضا :</td>`).join('')}</tr></table></div>`).join(''), false);
}
const GROUPS = { basket: 'سبد بافی', concrete: 'بتن ریزی', rebar_cut: 'برش میلگرد', stirrup: 'خاموت', box_weld: 'فول جوش باکس', box_assembly: 'مونتاژ باکس' };
function personJobs(id, from, to) {
  if (from && to && to < from) throw new Error('تاریخ «تا» قبل از «از» است');
  const rng = c => ` AND (?2 IS NULL OR substr(${c}, 1, 10) >= ?2) AND (?3 IS NULL OR substr(${c}, 1, 10) <= ?3)`;
  const args = [String(id), from, to].map(v => v ?? '');
  const days = {}, day1 = d => days[d] = days[d] || { iso: d, status: 'غایب', jobs: [], notes: [] }, totals = {};
  let present = 0;
  const qa = (sql) => q(sql.replace(/\?2 IS NULL/g, "?2 = ''").replace(/\?3 IS NULL/g, "?3 = ''"), args);  // the bridge binds text only: '' stands for none
  qa(`SELECT substr(work_date, 1, 10) d, status, notes FROM attendance WHERE employee_id = ?1` + rng('work_date')).forEach(r => {
    const x = day1(r.d); if (r.status === 'present') { x.status = 'حاضر'; present++; } if (r.notes) x.notes.push(r.notes); });
  const piece = qa(`SELECT substr(p.work_date, 1, 10) d, w."group" grp, w.title item, w.unit, p.quantity, p.notes FROM piecework_entry p JOIN work_item w ON w.id = p.work_item_id
                    WHERE p.employee_id = ?1` + rng('p.work_date') + ` ORDER BY p.work_date, w.sort, w.id`);
  piece.forEach(r => {
    const x = day1(r.d), g = GROUPS[r.grp] || r.grp; x.jobs.push(`${r.item} ${+r.quantity || 0}`); if (r.notes) x.notes.push(r.notes);
    const t = totals[g + '|' + r.item] = totals[g + '|' + r.item] || { group: g, item: r.item, unit: r.unit, quantity: 0, d: new Set() };
    t.quantity += +r.quantity || 0; t.d.add(r.d);
  });
  const keys = Object.keys(days).sort(), first = from || keys[0], last = !to || to > today() ? today() : to;
  const absent = first && first <= last ? Math.max(0, Math.round((dt(last) - dt(first)) / 864e5) + 1 - present) : 0;
  return { present, absent, days: keys.map(k => ({ date: toJal(k), status: days[k].status, jobs: days[k].jobs.join('، '), notes: days[k].notes.join(' · ') })),
    totals: Object.values(totals).map(t => ({ ...t, days: t.d.size })) };
}
const INS_COLS = [['name', 'نام و نام خانوادگی'], ['id_no', 'ش ش', 'f'], ['national_id', 'کد ملی', 'f'], ['father', 'نام پدر'], ['insurance_no', 'شماره بیمه', 'f'], ['job', 'سمت'],
  ['start', 'شروع', 'f'], ['end', 'پایان', 'f'], ['days', 'روز حضور', 'n', 1]];
function insList() {
  const f = isoJ(ins.from), t = isoJ(ins.to);
  return q(`SELECT e.*, count(*) days FROM attendance a JOIN employee e ON e.id = a.employee_id WHERE e.contractor_id = ? AND a.status = 'present'
            AND substr(a.work_date, 1, 10) BETWEEN ? AND ? GROUP BY e.id ORDER BY e.last_name, e.first_name`, [String(ins.cid), f, t]).map(e => {
    const xx = extraOf(e.extra);
    return { name: `${e.first_name} ${e.last_name}`.trim(), id_no: xx['ش ش'] || e.national_id, national_id: e.national_id, father: e.father_name, insurance_no: e.insurance_no || xx.per_bime,
      job: e.job_title, start: e.hire_date ? toJal(e.hire_date) : '', end: e.termination_date ? toJal(e.termination_date) : '', days: e.days };
  });
}
/** days left on a gate pass (start + days − today), null without a start date */
function gpLeft(r) { const s = r.start_date && toIso(en(r.start_date)); return s && r.days ? Math.round((dt(addDays(s, +r.days)) - dt(today())) / 864e5) : null; }
// the PC's dayHtml: one A4 landscape page per day
function dayPdf(list, name) {
  const logo = view('logo_right'), head = '#2F5597', light = '#D9E1F2', B = 'border:1px solid #555;padding:4px 5px;vertical-align:middle;';
  const n = v => v == null ? '' : num(v), cell = (v, o = {}) => `<td style="${B}text-align:${o.a || 'center'};background:${o.bg || '#fff'};${o.b ? 'font-weight:bold;' : ''}">${v}</td>`;
  const block = (title, heads, rows) => `<table style="border-collapse:collapse;width:100%"><tr><td colspan="${heads.length}" style="${B}background:${head};color:#fff;font-weight:bold;text-align:right">${title}</td></tr>
    <tr>${heads.map(h => cell(h, { bg: light, b: 1 })).join('')}</tr>${rows.map(row => `<tr>${row.map(([v, o]) => cell(v, o)).join('')}</tr>`).join('')}</table>`;
  const st = (t, v) => `<td style="${B}width:20%;text-align:center"><div style="color:#555;font-size:9pt">${t}</div><div style="font-size:20pt;font-weight:bold;color:${head}">${n(v)}</div></td>`;
  prt(name, list.map(r => `<div class="pg" style="font-size:8.5pt"><div style="display:flex;align-items:center;justify-content:space-between;border-bottom:3px solid ${head};padding-bottom:6px;margin-bottom:8px">
    ${logo ? `<img src="${logo}" style="height:58px">` : ''}<div style="font-size:17pt;font-weight:bold;color:${head}">گزارش روزانه گروه اجرایی ساخت شمع (کاروان)</div>
    <div style="background:${head};color:#fff;font-size:12pt;padding:6px 14px">تاریخ: <b>${fa(r.dayJ)}</b></div></div>
    <table style="width:100%;border-collapse:collapse"><tr><td style="width:47%;vertical-align:top;padding-left:4px">${block('کارهای اجرایی', ['ردیف', 'شرح', 'تا دیروز', 'امروز', 'مجموع', 'واحد'],
      r.work.map((w, i) => [[fa(i + 1)], [esc(w.label), { a: 'right' }], [n(w.before)], [n(w.today), { b: 1 }], [n(w.total), { b: 1 }], [esc(w.unit || '')]]))}</td>
    <td style="width:22%;vertical-align:top;padding:0 4px">${block('نیروی انسانی', ['شرح نفرات', 'تعداد کلی', 'حضور'], [...r.staff.map(s => [[esc(s.role), { a: 'right' }], [n(s.total)], [n(s.present), { b: 1 }]]),
      [['جمع کل', { b: 1, bg: light }], [n(r.staff_total), { b: 1, bg: light }], [n(r.staff_present), { b: 1, bg: light }]]])}</td>
    <td style="width:31%;vertical-align:top;padding-right:4px">${block('ماشین آلات', ['نام دستگاه', 'فعال', 'آماده به کار', 'واحد'], r.machines.map(m => [[esc(m.name), { a: 'right' }], [n(m.active), { b: 1 }], [n(m.ready)], [esc(m.unit || '')]]))}</td></tr></table>
    <table style="border-collapse:collapse;width:100%;margin-top:8px"><tr>${st('تولید شمع تا دیروز', r.pours_before)}${st('تولید شمع امروز', r.pours_today)}${st('مجموع', r.pours_total)}
      ${st(`اختلاف امروز برنامه (${fa(r.plan.plan_daily_target)} در روز)`, r.dev_today)}${st(`اختلاف کلی برنامه (از ${fa(r.baseJ)})`, r.dev_all)}</tr></table>
    <table style="border-collapse:collapse;width:100%;margin-top:8px"><tr><td style="${B}text-align:right;vertical-align:top"><b style="color:${head}">موانع و مشکلات :</b><br>${esc(r.problems || '—').replace(/\n/g, '<br>')}</td>
      <td style="${B}width:22%;height:100px;vertical-align:top;text-align:center;background:${light}"><b>امضاء سرپرست اجرائی (کاروان)</b></td><td style="${B}width:22%;vertical-align:top;text-align:center;background:${light}"><b>امضاء سرپرست اجرائی کارفرما</b></td></tr></table></div>`).join(''), true);
}

// ---- phone edits of these pages: «call»s through the PC's own routes (Phone.Calls); written into the copy too
LOCAL_CALL.save_day = o => {
  const a = o.args, iso = a.date.includes('-') ? a.date : toIso(en(a.date));
  x(`INSERT OR IGNORE INTO project_day(day, created_at, updated_at) VALUES(?, ?, ?)`, [iso, stampNow(), stampNow()]);
  if (a.machine_id == null) return x(`UPDATE project_day SET problems = ? WHERE day = ?`, [norm(a.problems) === null ? null : a.problems.trim(), iso]);
  const m = JSON.parse(q(`SELECT machines m FROM project_day WHERE day = ?`, [iso])[0].m || '{}');
  m[a.machine_id] = +en(a.text) || 0;
  x(`UPDATE project_day SET machines = ? WHERE day = ?`, [JSON.stringify(m), iso]);
};
LOCAL_CALL.gp_order = o => o.args.rows.forEach(r => x(`UPDATE gp_pass SET start_date = ?, days = ? WHERE id = ?`, [r.start_date, r.days, r.id]));

function bindMore(el) {
  el.querySelectorAll('[data-more]').forEach(b => b.onclick = () => { moreTab = b.dataset.more || null; draw(); scrollTo(0, 0); });
  el.querySelectorAll('[data-paysub]').forEach(b => b.onclick = () => { paySub = b.dataset.paysub; draw(); });
  el.querySelectorAll('tr[data-tap]').forEach(r => r.onclick = () => {
    if (page === 'fin' && finTab === 'pay') { const { y, m } = payMonth(), p = q(`SELECT id FROM payroll_record WHERE employee_id = ? AND year = ? AND month = ?`, [r.dataset.tap, String(y), String(m)])[0]; if (p) payForm(p.id); }
    const who = () => { const e = q(`SELECT id FROM employee WHERE national_id = ?`, [r.dataset.tap])[0]; if (e) empForm(e.id); };
    if (page === 'fin' && finTab === 'payday') who();
    if (page === 'more' && moreTab === 'insurance') who();
    if (page === 'more' && (moreTab === 'dailyform' || moreTab === 'search')) { if (moreTab === 'search') day = toIso(r.dataset.tap.slice(4)); back.push(page); page = moreTab === 'search' ? 'prod' : 'att'; draw(); return scrollTo(0, 0); }
    if (page === 'more' && moreTab === 'project') {
      const tap = r.dataset.tap, c = kindContractors()[tap];
      if (tap === 'att') { back.push(page); page = 'att'; draw(); return scrollTo(0, 0); }
      if (tap === 'basket' || tap === 'concrete') return c ? reportForm(c.id, c.name, tap) : alertMsg('پیمانکار این بخش تعریف نشده');
      const mm = dayReport(day).machines.find(z => String(z.id) === r.dataset.tap);
      askWho(() => form(mm.name, [{ k: 'n', label: `تعداد فعال در ${dayName(day)}`, type: 'num', value: mm.active }, { k: 'name', label: 'نام ماشین', value: mm.name }, { k: 'unit', label: 'واحد', value: mm.unit },
        ...(mm.kind === 'equipment' ? [{ k: 'total', label: 'تعداد کل', type: 'num', value: mm.total }] : [])], v => {
        if (!v.name) throw new Error('نام ماشین را بنویسید');
        for (const k of ['name', 'unit', 'total']) if (k in v && !same(v[k], mm[k])) act('machine_save', { id: mm.id, key: k, text: String(v[k] ?? 0) }, `ماشین آلات: ${v.name}`);
        if (same(v.n, mm.active)) return;
        const op = { kind: 'call', route: 'save_day', args: { date: day, machine_id: mm.id, text: String(v.n ?? 0) }, key: {}, set: {}, seen: {}, title: `${mm.name} ${dayName(day)}: ${fa(v.n ?? 0)}` };
        LOCAL_CALL.save_day(op); queue(op); })); }
  });
  const on = (s, f) => { const e = el.querySelector(s); if (e) e.onclick = f; };
  on('[data-paypdf]', () => { const { y, m } = payMonth(); gridPdf(`کارکرد و حقوق پرسنل – ${monthName(day)}`, PAY_COLS, view(`payroll|${y}/${m}`).staff); });
  on('[data-pdpdf]', () => { const d = payDayView(); gridPdf(`پرداخت حقوق ${fa(pdFrom)} تا ${fa(pdTo)}`, payDayCols(d.result), d.result.rows); });
  ['pdfrom', 'pdto'].forEach(i => { const s = el.querySelector('#' + i); if (s) s.onchange = () => { pdFrom = $('#pdfrom').value; pdTo = $('#pdto').value; draw(); }; });
  on('[data-pjplan]', () => { const { plan } = dayReport(day); askWho(() => form('برنامه تولید (روی همه گزارش‌ها اثر دارد)', [{ k: 't', label: 'برنامه روزانه (شمع)', type: 'num', value: plan.plan_daily_target },
    { k: 'b', label: 'اختلاف اولیه (منفی = عقب‌ماندگی)', value: fa(plan.plan_baseline) }, { k: 'd', label: 'شروع از تاریخ', type: 'date', value: plan.plan_baseline_date }], v => {
      const b = en(v.b).replace('−', '-');
      if (v.t == null || !/^-?\d+$/.test(b) || !v.d) throw new Error('هر سه را درست بنویسید');
      act('plan_save', { plan_daily_target: String(v.t), plan_baseline: b, date: v.d }, `برنامه تولید: ${fa(v.t)} در روز`); })); });
  on('[data-pjprob]', () => { const r = dayReport(day); askWho(() => form('موانع و مشکلات ' + dayName(day), [{ k: 'p', label: 'موانع و مشکلات', type: 'area', value: r.problems || '' }], v => {
    const op = { kind: 'call', route: 'save_day', args: { date: day, problems: v.p }, key: {}, set: {}, seen: {}, title: `موانع ${dayName(day)}` }; LOCAL_CALL.save_day(op); queue(op); })); });
  el.querySelectorAll('[data-pjpdf]').forEach(b => b.onclick = () => {
    const month = b.dataset.pjpdf === '1', mk = monthKey(day);
    let days = [day];
    if (month) {  // the whole month, stopping at today (ProjectDays)
      let d = addDays(day, 1 - +toJal(day).split('/')[2]);
      for (days = [d]; (d = addDays(d, 1)) <= today() && monthKey(d) === mk;) days.push(d);
    }
    const j = toJal(day).split('/');
    dayPdf(days.map(dayReport), month ? `گزارش روزانه عملکرد ${MONTHS[+j[1] - 1]} ماه ${j[0]}` : `گزارش روزانه ${j.join('-')}`);
  });
  on('[data-dfpdf]', () => dailyPdf(dailyData(day)));
  on('#sgo', () => { srch = { who: $('#swho').value, from: $('#sfrom').value, to: $('#sto').value }; try { draw(); } catch (e) { alertMsg(e.message); } });
  on('#igo', () => { ins = { cid: $('#icid').value, from: $('#ifrom').value, to: $('#ito').value }; draw(); });
  on('[data-inspdf]', () => gridPdf(`بیمه ${(q(`SELECT name FROM contractor WHERE id = ?`, [String(ins.cid)])[0] || {}).name || ''} از ${fa(ins.from)} تا ${fa(ins.to)}`, INS_COLS, insList()));
  on('[data-rmpdf]', () => { const d = view('rep_mandays'); gridPdf('نفر روز و تولید کلی', [['n', 'ردیف', 'f'], ['title', 'شرح'], ...d.months.map((m, j) => ['m' + j, m, 'n']), ['total', 'جمع کل', 'n']], d.rows); });
  el.querySelectorAll('[data-blank]').forEach(b => b.onclick = () => A.asset ? A.asset(b.dataset.blank) : alertMsg('برنامه را به‌روز کنید'));
  const gk = el.querySelector('#gpk'); if (gk) gk.onchange = () => { gpKind = gk.value; gpPick.clear(); draw(); };
  const gd = el.querySelector('#gpd'); if (gd) gd.onchange = () => { gpDate = gd.value; };
  el.querySelectorAll('[data-gp]').forEach(c => c.onchange = () => { c.checked ? gpPick.add(+c.dataset.gp) : gpPick.delete(+c.dataset.gp); $('#gpgo').textContent = `ذخیره و چاپ (${fa(gpPick.size)} نفر)`; });
  on('#gpsoon', () => { q(`SELECT * FROM gp_pass WHERE kind = 'staff' AND id > 0`).forEach(r => { const l = gpLeft(r); if (l != null && l <= 7) gpPick.add(r.id); }); draw(); });
  on('#gpgo', () => askWho(() => {
    try {
      if (!gpPick.size) throw new Error('حداقل یک نفر را تیک بزنید');
      const date = en($('#gpd').value), iso = isoJ(date), rows = q(`SELECT * FROM gp_pass WHERE id IN (${[...gpPick].join(',')})`);
      const args = { kind: gpKind, date: iso, rows: rows.map(r => ({ id: r.id, start_date: date, days: String(r.days || (gpKind === 'guest' ? 10 : 30)) })) };
      const op = { kind: 'call', route: 'gp_order', args, key: {}, set: {}, seen: {}, title: `درخواست گیت پاس ${fa(date)}: ${fa(rows.length)} نفر` };
      LOCAL_CALL.gp_order(op); queue(op);
      gridPdf(`درخواست گیت پاس (${{ new: 'جدید', renew: 'تمدید', guest: 'مهمان' }[gpKind]}) – ${fa(date)}`, [['row', 'ردیف', 'f'], ['name', 'نام و نام خانوادگی'], ['national_id', 'کد ملی', 'f'], ['father', 'نام پدر'],
        ['role', 'سمت'], ['start_date', 'از تاریخ', 'f'], ['days', 'مدت (روز)', 'f'], ['face_place', 'محل زدن فیس']],
        rows.map((r, i) => ({ ...r, row: i + 1, name: `${r.first_name || ''} ${r.last_name || ''}`.trim(), start_date: date, days: args.rows[i].days })));
      gpPick.clear(); draw();
    } catch (e) { alertMsg(e.message); }
  }));
}
