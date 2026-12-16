// «قرارداد کارگاه» on the phone (1.2.3; «خلاصه» 1.2.4): the contract's text as the PC read it (app_setting contract_text:<id>), with the PC's key terms, search,
// topic groups and key figures. The PDF itself stays on the PC: the phone's copy of the data carries no file contents.
// The text part below is a copy of dotnet/src/web/contract.js: change both together.
'use strict';

// ---------------------------------------------------------------- text
// fold: one char for one char, so a hit in the folded text is at the same index in the shown text
const cFold = s => s.replace(/[۰-۹]/g, d => '۰۱۲۳۴۵۶۷۸۹'.indexOf(d)).replace(/[٠-٩]/g, d => '٠١٢٣٤٥٦٧٨٩'.indexOf(d))
  .replace(/[يى]/g, 'ی').replace(/ك/g, 'ک').replace(/[ةۀ]/g, 'ه').replace(/[أإآ]/g, 'ا').replace(/ؤ/g, 'و').replace(/\u00a0/g, ' ').replace(/[٬،,]/g, ',').toLowerCase();
// tidy once when read: presentation forms -> letters (NFKC), no harakat / tatweel / ZWNJ (PDFs drop it anyway) / bidi marks, single spaces
const cTidy = s => s.normalize('NFKC').replace(/[\u064B-\u065F\u0670\u0640\u200c\u200e\u200f\u202a-\u202e]/g, '').replace(/[ \t]+/g, ' ').replace(/ *\n */g, '\n').trim();

const C_GROUPS = [
  ['طرفین و موضوع', 'account-group', '#2F6FB0', /طرف (اول|دوم)|طرفین|موضوع قرارداد|نماینده|(مشخصات|نشانی|اقامتگاه) (کارفرما|پیمانکار)|کارفرما:|پیمانکار:/],
  ['مبلغ و بها', 'cash-multiple', '#2F8A3E', /مبلغ|ریال|تومان|بهای|قیمت|فی واحد|ارزش (کل|قرارداد)|برآورد/],
  ['پرداخت و صورت‌وضعیت', 'cash-check', '#1F8A7A', /پرداخت|صورت ?وضعیت|پیش ?پرداخت|علی ?الحساب|تسویه|قسط/],
  ['مدت و زمان‌بندی', 'calendar-month', '#7A5AB5', /مدت|زمان ?بندی|مهلت|تاریخ (شروع|پایان|تحویل|انعقاد)|شروع کار|تحویل (موقت|قطعی)|تمدید/],
  ['کسورات و تضمین', 'shield-check', '#B7791F', /کسور|حسن انجام|ضمانت|تضمین|سفته|سپرده|ودیعه|نگهداری/],
  ['جریمه و خسارت', 'alert', '#C2413A', /جریمه|خسارت|تاخیر|تأخیر|وجه التزام|کسر (از|می)/],
  ['تعهدات و وظایف', 'clipboard-edit', '#5B6B7A', /تعهد|متعهد|موظف|مکلف|وظایف|مسئولیت|مسئول/],
  ['بیمه و ایمنی', 'shield-check', '#D0662C', /بیمه|ایمنی|hse|حادثه|حوادث|تامین اجتماعی|تأمین اجتماعی/],
  ['نیرو، ماشین‌آلات و مصالح', 'account-hard-hat', '#8A6D3B', /کارگر|نیروی انسانی|پرسنل|ماشین ?آلات|تجهیزات|مصالح|ابزار/],
  ['مالیات و عوارض', 'scale-balance', '#6E6A63', /مالیات|عوارض|ارزش افزوده/],
  ['فسخ و خاتمه', 'close-circle', '#9B2C2C', /فسخ|خاتمه|تعلیق|انحلال|اقاله/],
  ['حل اختلاف', 'scale-balance', '#44546A', /اختلاف|داوری|داور|دادگاه|مراجع (قضایی|ذیصلاح)/],
];
const C_FACTS = [
  ['مبالغ', /\d[\d,.]*\s*(میلیون|میلیارد|هزار)?\s*(ریال|تومان)/g],
  ['درصدها', /\d+(\.\d+)?\s*(%|٪|درصد)/g],
  ['تاریخ‌ها', /1[34]\d\d\s*\/\s*\d{1,2}\s*\/\s*\d{1,2}|\d{1,2}\s*\/\s*\d{1,2}\s*\/\s*1[34]\d\d/g],
  ['مدت‌ها', /\d+\s*(روز|ماه|سال|هفته)( کاری| تقویمی)?/g],
];

// clauses: lines joined until a new «ماده / بند / تبصره / 1-» starts or the piece is long enough
function cClauses(pages) {
  const out = [];
  pages.forEach((t, i) => {
    let cur = '';
    const push = () => { if (cur.trim()) out.push({ page: i + 1, text: cur.trim() }); cur = ''; };
    t.split('\n').forEach(line => {
      if (/^\s*(ماده|بند|تبصره|فصل|\(?[0-9۰-۹]{1,2}\s*[-.)–])/.test(line) || cur.length > 420) push();
      cur += (cur ? ' ' : '') + line;
    });
    push();
  });
  out.forEach(c => { c.fold = cFold(c.text); c.groups = C_GROUPS.map((g, gi) => g[3].test(c.fold) ? gi : -1).filter(x => x >= 0); });
  return out;
}

// <mark> every hit of words (folded) in text, the rest escaped
function cMark(text, words) {
  const f = cFold(text), spans = [];
  words.forEach(w => { if (!w) return; for (let i = f.indexOf(w); i >= 0; i = f.indexOf(w, i + w.length)) spans.push([i, i + w.length]); });
  spans.sort((a, b) => a[0] - b[0]);
  let out = '', at = 0;
  spans.forEach(([a, b]) => { if (a < at) return; out += esc(text.slice(at, a)) + '<mark>' + esc(text.slice(a, b)) + '</mark>'; at = b; });
  return out + esc(text.slice(at));
}

// ---------------------------------------------------------------- خلاصه قرارداد: the key terms, found by their usual wording
const C_NUMW = 'بیست و پنج|دوازده|یازده|پانزده|بیست|سی|چهل|پنجاه|شصت|نود|نیم|یک|دو|سه|چهار|پنج|شش|هفت|هشت|نه|ده';
const C_PCT = new RegExp(`(?:\\d+(?:\\.\\d+)?|(?:^|[\\s(])(?:${C_NUMW}))\\s*(?:\\(\\s*[^)]{0,8}\\)\\s*)?(?:%|٪|درصد)`);
const C_DUR = new RegExp(`(?:\\d+|(?:^|[\\s(])(?:${C_NUMW}))\\s*(?:\\(\\s*[^)]{0,6}\\)\\s*)?(?:روز|ماه|سال|هفته)(?: کاری| تقویمی)?`);
// [title, icon, colour, every one of these must be in the clause, value to show]
const C_TERMS = [
  ['پیش‌پرداخت', 'cash-fast', '#2F8A3E', [/پیش ?پرداخت/], C_PCT],
  ['حسن انجام کار', 'shield-check', '#B7791F', [/حسن انجام کار/, /کسر|نگهداری/], C_PCT],
  ['سپرده بیمه', 'shield-check', '#D0662C', [/بیمه/, /کسر|سپرده|ودیعه/], C_PCT],
  ['تضمین انجام تعهدات', 'shield-check', '#7A5AB5', [/تضمین انجام تعهدات/, /چک|ضمانت ?نامه|سفته|معادل/], C_PCT],
  ['جریمه تأخیر', 'alert', '#C2413A', [/تاخیر/, /هر روز|روزانه/], C_PCT],
  ['دوره تضمین', 'calendar-check', '#2F6FB0', [/دوره تضمین/, /به مدت/], C_DUR],
  ['پرداخت صورت‌وضعیت', 'cash-check', '#1F8A7A', [/صورت ?وضعیت/, /پرداخت/, /روز/], C_DUR],
  ['تعدیل', 'scale-balance', '#6E6A63', [/تعدیل/], null],
  ['فسخ', 'close-circle', '#9B2C2C', [/فسخ/, /کارفرما/], null],
  ['حل اختلاف', 'scale-balance', '#44546A', [/اختلاف/, /طرفین|مراجع|داوری|دادگاه/], null],
];

/** facts: [[label, value, page]], terms: [{title, icon, colour, value, text, page}] */
function cSummary(pages, cl) {
  const all = pages.map(cTidy).join('\n\f\n'), fold = cFold(all);
  const pageAt = i => all.slice(0, i).split('\f').length;
  const pick = (re, g = 1) => { const m = re.exec(fold); return m ? [all.substr(m.index + m[0].indexOf(m[g]), m[g].length).trim(), pageAt(m.index)] : null; };
  const facts = [];
  const add = (label, hit) => hit && hit[0] && facts.push([label, hit[0].replace(/\s+/g, ' '), hit[1]]);
  [['کارفرما', 'کارفرما'], ['پیمانکار', 'پیمانکار'], ['موضوع قرارداد', 'موضوع قرارداد'], ['پروژه', 'پروژه'], ['شماره قرارداد', 'شماره قرارداد']]
    .forEach(([label, key]) => add(label, pick(new RegExp(`(?:^|\\n)\\s*${key}\\s*:\\s*([^\\n]{2,90})`))));
  add('تاریخ قرارداد', pick(/تاریخ قرارداد\s*:\s*[^\n\d]{0,4}(1[34]\d\d\/\d{1,2}\/\d{1,2})/));
  add('مبلغ قرارداد', pick(/مبلغ[^\n]{0,120}?به حروف\s*:?\s*([^)\n]{4,140}?(?:ریال|تومان))/) || pick(/مبلغ[^\n]{0,80}?(\d[\d,.\s]{3,}\s*(?:ریال|تومان))/));
  add('مدت قرارداد', pick(new RegExp(`مدت (?:قرارداد|اجرای کار|انجام کار|پیمان|کار)[^.\\n]{0,40}?(${C_DUR.source})`)));
  const terms = [];
  C_TERMS.forEach(([title, icon, colour, need, val]) => {
    const hits = cl.filter(c => need.every(r => r.test(c.fold)));
    if (!hits.length) return;
    const c = hits.find(h => val && val.test(h.fold)) || hits.find(h => h.text.length > 80) || hits[0];  // a bare heading says nothing
    const m = val && val.exec(c.fold), k = need[0].exec(c.fold).index;
    const from = Math.max(0, k - 40), text = (from ? '…' : '') + c.text.slice(from, from + 220).trim() + (c.text.length > from + 220 ? '…' : '');
    terms.push({ title, icon, colour, value: m ? c.text.substr(m.index, m[0].length).replace(/^[\s(]+/, '').replace(/\s+/g, ' ') : '', text, page: c.page });
  });
  return { facts, terms };
}

// ---------------------------------------------------------------- phone UI
function contractCard() {
  const rows = q(`SELECT r.id, r.file_name name, s.value txt FROM receipt r LEFT JOIN app_setting s ON s.key = 'contract_text:' || r.id WHERE r.owner = 'contract' ORDER BY r.id`);
  if (!rows.length) return '';
  return `<div class="card"><h2>قرارداد کارگاه</h2>${rows.map(r => r.txt
    ? `<div class="row tap" data-contract="${r.id}"><span>${esc(r.name)}</span><span class="m">جستجو ›</span></div>`
    : `<div class="row"><span>${esc(r.name)}</span><span class="m">یک بار روی رایانه باز شود</span></div>`).join('')}</div>`;
}

function contractOpen(id) {
  const r = q(`SELECT r.file_name name, s.value txt FROM receipt r JOIN app_setting s ON s.key = 'contract_text:' || r.id WHERE r.id = ?`, [id])[0];
  if (!r) return;
  const pages = JSON.parse(r.txt), cl = cClauses(pages);
  const bg = document.createElement('div'); bg.className = 'modal cview';
  bg.innerHTML = `<div class="card"><h2 class="hbar"><span>${esc(r.name)}</span><button class="cx">بستن</button></h2>
    <input type="search" class="cq" placeholder="جستجو در متن قرارداد (مثلاً: پیش پرداخت، جریمه)">
    <div class="actions ctabs"><button data-t="3" class="primary">خلاصه</button><button data-t="0">دسته‌ها</button><button data-t="1">ارقام کلیدی</button><button data-t="2">متن کامل</button></div>
    <div class="cbody"></div></div>`;
  document.body.append(bg);
  const body = bg.querySelector('.cbody'), inp = bg.querySelector('.cq');
  let tab = 3, group = -1;
  const sm = cSummary(pages, cl);
  const words = () => cFold(inp.value.replace(/‌/g, '')).trim().split(/\s+/).filter(Boolean);
  const show = () => {
    bg.querySelectorAll('.ctabs button').forEach(b => b.className = +b.dataset.t === tab ? 'primary' : '');
    const w = words();
    if (tab === 3) {
      body.innerHTML = (sm.facts.length ? `<div class="card">${sm.facts.map(([l, v, p]) => `<div class="row"><span class="m">${esc(l)}</span><span>${esc(v)}</span></div>`).join('')}</div>` : '')
        + sm.terms.map(t => `<div class="row"><span><b style="color:${t.colour}">${esc(t.title)}</b>${t.value ? ` · <b>${esc(t.value)}</b>` : ''}<br><span class="ctext m">${esc(t.text)}</span></span><span class="m">${fa(`ص ${t.page}`)}</span></div>`).join('')
        || '<div class="m">بند شناخته‌شده‌ای پیدا نشد؛ «دسته‌ها» را ببینید</div>';
    } else if (tab === 1) {
      body.innerHTML = C_FACTS.map(([t, re]) => {
        const seen = new Map();
        cl.forEach(c => { for (const m of c.fold.matchAll(re)) { const k = m[0].replace(/\s+/g, ' '); if (!seen.has(k)) seen.set(k, c.text.substr(m.index, m[0].length).replace(/\s+/g, ' ')); } });
        return seen.size ? `<h2>${esc(t)}</h2><div class="actions">${[...seen.values()].slice(0, 14).map(m => `<button data-fact="${esc(m)}">${esc(m)}</button>`).join('')}</div>` : '';
      }).join('') || '<div class="m">عدد، مبلغ یا تاریخی پیدا نشد</div>';
    } else if (tab === 2) {
      body.innerHTML = pages.map((p, i) => `<h2>${fa(`صفحه ${i + 1}`)}</h2><div class="ctext">${cMark(p, w).replace(/\n/g, '<br>')}</div>`).join('');
    } else {
      const hits = cl.filter(c => (group < 0 || c.groups.includes(group)) && w.every(x => c.fold.includes(x)));
      body.innerHTML = `<div class="actions">${C_GROUPS.map((g, gi) => [g, gi, cl.filter(c => c.groups.includes(gi)).length]).filter(x => x[2])
          .map(([g, gi, n]) => `<button data-g="${gi}" class="${gi === group ? 'primary' : ''}">${esc(g[0])} ${fa(n)}</button>`).join('')}</div>
        <p class="msg">${!w.length && group < 0 ? 'جستجو کنید یا یک دسته را بزنید' : fa(`${hits.length} بند`)}</p>
        ${w.length || group >= 0 ? hits.slice(0, 200).map(c => `<div class="row"><span class="ctext">${cMark(c.text, w)}</span><span class="m">${fa(`ص ${c.page}`)}</span></div>`).join('') : ''}`;
    }
    body.querySelectorAll('[data-g]').forEach(b => b.onclick = () => { group = group === +b.dataset.g ? -1 : +b.dataset.g; show(); });
    body.querySelectorAll('[data-fact]').forEach(b => b.onclick = () => { inp.value = b.dataset.fact; tab = 0; group = -1; show(); });
  };
  bg.querySelectorAll('.ctabs button').forEach(b => b.onclick = () => { tab = +b.dataset.t; show(); });
  bg.querySelector('.cx').onclick = () => bg.remove();
  inp.oninput = () => { if (tab === 3) tab = 0; show(); };  // typing shows the hits
  show();
}
