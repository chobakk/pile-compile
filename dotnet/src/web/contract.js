// «قرارداد کارگاه» (1.9.31; «خلاصه قرارداد» 1.9.32): contract PDFs of the workplace. Opening one shows the PDF beside a reader of its text: key terms, search, topic
// groups (پرداخت، جریمه، فسخ…) and key figures (مبالغ، درصدها، تاریخ‌ها، مدت‌ها). The text is read here once (pdf.js; a page with
// no text layer = a scan, read by Persian OCR with tesseract.js), then kept in the DB (contract_text_save). All libraries are in lib/.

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

// ---------------------------------------------------------------- reading the PDF
let C_PDFJS, C_OCR;
async function cPdfjs() {
  if (!C_PDFJS) { C_PDFJS = await import('/lib/pdf.min.mjs'); C_PDFJS.GlobalWorkerOptions.workerSrc = '/lib/pdf.worker.min.mjs'; }
  return C_PDFJS;
}
async function cOcr() {
  if (C_OCR) return C_OCR;
  if (!window.Tesseract) await new Promise((ok, bad) => { const s = document.createElement('script'); s.src = '/lib/tesseract.min.js'; s.onload = ok; s.onerror = bad; document.head.append(s); });
  const o = location.origin + '/lib/';
  C_OCR = await Tesseract.createWorker('fas', 1, { workerPath: o + 'worker.min.js', corePath: o + 'tesseract-core-simd-lstm.wasm.js', langPath: o.slice(0, -1), cacheMethod: 'none' });
  return C_OCR;
}

// pdf.js gives text pieces (often one glyph each) in visual order. Rebuild each line in reading order: right to left on a
// Persian line, with runs of digits / Latin kept left to right; a space where pieces stand apart.
function cLines(items) {
  const lines = [];
  items.filter(it => it.str).forEach(it => {
    const y = it.transform[5], h = Math.abs(it.transform[3]) || 10;
    let l = lines.find(l => Math.abs(l.y - y) < Math.min(l.h, h) * 0.5);
    if (!l) lines.push(l = { y, h, items: [] });
    l.items.push(it);
  });
  lines.sort((a, b) => b.y - a.y);
  const ltr = s => /[0-9A-Za-z۰-۹٠-٩]/.test(s) && !/[\u0600-\u06FF\uFB50-\uFEFF]/.test(s);
  return lines.map(l => {
    const its = l.items.sort((a, b) => a.transform[4] - b.transform[4]);
    const all = its.map(i => i.str).join('');
    const rtl = (all.match(/[\u0600-\u06FF\uFB50-\uFEFF]/g) || []).length > (all.match(/[A-Za-z]/g) || []).length;
    const gap = (a, b) => b.transform[4] - (a.transform[4] + a.width) > l.h * 0.22;  // a left of b
    let out = '';
    if (!rtl) its.forEach((it, i) => { out += (i && gap(its[i - 1], it) && !/\s$/.test(out) && !/^\s/.test(it.str) ? ' ' : '') + it.str; });
    else {
      // right to left; a run of LTR pieces (and the spaces / separators inside it) is taken back in left-to-right order
      for (let i = its.length - 1; i >= 0;) {
        let j = i;
        if (ltr(its[i].str)) { while (j > 0 && (ltr(its[j - 1].str) || /^[\s.,/:٬٫%٪-]+$/.test(its[j - 1].str) && j > 1 && ltr(its[j - 2].str))) j--; }
        const run = its.slice(j, i + 1), piece = run.map((it, k) => (k && gap(run[k - 1], it) && !/\s$/.test(run[k - 1].str) ? ' ' : '') + it.str).join('');
        const right = i < its.length - 1 ? its[i + 1] : null;
        out += (right && gap(its[i], right) && !/\s$/.test(out) && !/^\s/.test(piece) ? ' ' : '') + (run.length > 1 ? piece : its[i].str);
        i = j - 1;
      }
    }
    return out;
  }).join('\n');
}

// Scans are often fed sideways. Try the turn that worked last first; when the OCR is unsure, try the other turns and keep the surest.
let C_TURN = 0;
const cTurn = (cv, deg) => {
  if (!deg) return cv;
  const r = document.createElement('canvas'), side = deg % 180;
  r.width = side ? cv.height : cv.width; r.height = side ? cv.width : cv.height;
  const g = r.getContext('2d'); g.translate(r.width / 2, r.height / 2); g.rotate(deg * Math.PI / 180); g.drawImage(cv, -cv.width / 2, -cv.height / 2);
  return r;
};
async function cOcrPage(cv) {
  const w = await cOcr();
  let best = null;
  for (const deg of [C_TURN, ...[0, 90, 270, 180].filter(d => d !== C_TURN)]) {
    const d = (await w.recognize(cTurn(cv, deg))).data;
    if (!best || d.confidence > best.confidence) best = { confidence: d.confidence, text: d.text, deg };
    if (d.confidence >= 60) break;  // a sure read (a wrong turn scores ~25-45 on real scans)
  }
  C_TURN = best.deg;
  return cPunct(best.text);
}
// Tesseract reads the Persian comma as » or a Latin comma; put it back (a » that closes a « on its line stays).
const cPunct = t => t.split('\n').map(l => (/\u00AB/.test(l) ? l : l.replace(/(?<=[\u0621-\u064A\u067E-\u06CC])\s*\u00BB/g, '\u060C'))
  .replace(/(?<=[\u0621-\u064A\u067E-\u06CC])\s*,(?=\s)/g, '\u060C')).join('\n');
console.assert(cPunct('\u0647\u00BB \u062A, \u0648\n\u00AB\u0634\u0645\u0639\u00BB 1,200') === '\u0647\u060C \u062A\u060C \u0648\n\u00AB\u0634\u0645\u0639\u00BB 1,200', 'cPunct');

/** Text of every page; a page with (almost) no text layer, or every page when ocrAll, is read by OCR. progress(i, n, ocr) */
async function cRead(id, ocrAll, progress) {
  const lib = await cPdfjs();
  const doc = await lib.getDocument({ url: `/doc/${id}.pdf`, isEvalSupported: false }).promise;
  const pages = [];
  for (let i = 1; i <= doc.numPages; i++) {
    const page = await doc.getPage(i);
    const tc = await page.getTextContent();
    let text = cLines(tc.items);
    if (ocrAll || text.replace(/\s/g, '').length < 40) {
      progress(i, doc.numPages, true);
      const vp = page.getViewport({ scale: 2.4 }), cv = document.createElement('canvas');
      cv.width = vp.width; cv.height = vp.height;
      await page.render({ canvasContext: cv.getContext('2d'), viewport: vp }).promise;
      text = await cOcrPage(cv);
    } else progress(i, doc.numPages, false);
    pages.push(cTidy(text));
    page.cleanup();
  }
  doc.destroy();
  return pages;
}

// ---------------------------------------------------------------- page: list of contracts (a tab of «اطلاعات کارگاه»)
function contractsTab() {
  const c = card('قراردادهای کارگاه');
  c.append($(`<span class="muted" style="line-height:1.9">فایل PDF قرارداد را اضافه کنید. با باز کردن، متن آن خوانده می‌شود (صفحه‌های اسکن‌شده با OCR فارسی) و می‌توانید در متن جستجو کنید و بندهای مهم را دسته‌بندی‌شده ببینید.</span>`));
  const list = $(`<div class="clist"></div>`), add = $(`<button class="primary">${icon('upload')} افزودن قرارداد (PDF)</button>`);
  const bb = $(`<div class="bar"></div>`); bb.append(add); c.append(bb, list);
  const draw = rows => {
    list.innerHTML = rows.length ? '' : `<div class="empty">${icon('file-pdf-box')}<b>هنوز قراردادی اضافه نشده</b></div>`;
    rows.forEach(r => {
      const e = $(`<div class="citem">${icon('file-pdf-box')}<div><b>${esc(r.name)}</b><small>${fa((r.size / 1048576).toFixed(1))} مگابایت · ${esc(fa(String(r.at || '').slice(0, 10)))} · ${r.indexed ? '✓ قابل جستجو' : 'هنوز خوانده نشده'}</small></div></div>`);
      const open = $(`<button class="primary">${icon('text-box-search')} باز کردن</button>`), del = $(`<button class="danger">${icon('delete')}</button>`);
      open.onclick = () => contractView(r, () => api('contract_list').then(x => x && draw(x)));
      del.onclick = async () => { if (await confirmBox(`قرارداد «${r.name}» حذف شود؟`)) draw(await api('contract_delete', { id: r.id })); };
      e.append(open, del); list.append(e);
    });
  };
  add.onclick = async () => { const r = await api('contract_add'); if (r) draw(r); };
  api('contract_list').then(r => r && draw(r));
  return c;
}

// ---------------------------------------------------------------- the viewer
async function contractView(row, onClose) {
  const v = $(`<div class="cview"><div class="vbar">${icon('file-pdf-box')}<b>${esc(row.name)}</b><span class="cinfo"></span></div>
    <div class="cbody"><div class="cside"></div><iframe class="cpdf" src="/doc/${row.id}.pdf"></iframe></div></div>`);
  const redo = $(`<button>${icon('refresh')} خواندن دوباره با OCR</button>`), close = $(`<button class="primary">${icon('close-circle')} بستن</button>`);
  v.querySelector('.vbar').append(redo, close);
  const side = v.querySelector('.cside'), frame = v.querySelector('.cpdf'), info = v.querySelector('.cinfo');
  const esc_ = e => { if (e.key === 'Escape') close.onclick(); };
  close.onclick = () => { v.remove(); document.removeEventListener('keydown', esc_); onClose && onClose(); };
  document.addEventListener('keydown', esc_);
  document.body.append(v);
  const goPage = p => { frame.src = `/doc/${row.id}.pdf#page=${p}`; };

  const read = async ocrAll => {
    side.innerHTML = `<div class="cprog"><b>در حال خواندن متن قرارداد…</b><div class="pbar"><i></i></div><small></small></div>`;
    const bar = side.querySelector('.pbar i'), note = side.querySelector('.cprog small');
    try {
      const pages = await cRead(row.id, ocrAll, (i, n, ocr) => { bar.style.width = (100 * i / n) + '%'; note.textContent = fa(`صفحه ${i} از ${n}`) + (ocr ? ' · OCR فارسی (صفحه اسکن‌شده، کمی طول می‌کشد)' : ''); });
      await api('contract_text_save', { id: row.id, pages });
      return pages;
    } catch (e) {
      side.innerHTML = `<div class="cprog"><b>متن خوانده نشد</b><small>${esc(e.message || e)}</small></div>`;
      throw e;
    }
  };
  redo.onclick = async () => { if (await confirmBox('همه صفحه‌ها دوباره با OCR فارسی خوانده شود؟ (وقتی متن خوانده‌شده به‌هم‌ریخته است)')) draw(await read(true)); };

  const draw = pages => {
    const cl = cClauses(pages), words = pages.reduce((n, p) => n + (p.match(/\S+/g) || []).length, 0);
    info.textContent = fa(`${pages.length} صفحه · ${words.toLocaleString('en-US')} کلمه · ${cl.length} بند`);
    side.innerHTML = '';
    const q = $(`<div class="csearch">${icon('magnify')}<input placeholder="جستجو در متن قرارداد… (مثلاً: پیش پرداخت، جریمه، ۵٪)"></div>`), inp = q.querySelector('input');
    const chips = $(`<div class="cchips"></div>`), facts = $(`<div class="cfacts"></div>`), head = $(`<div class="chead"></div>`), res = $(`<div class="cres"></div>`);
    let group = -1;
    C_GROUPS.forEach((g, gi) => {
      const n = cl.filter(c => c.groups.includes(gi)).length;
      if (!n) return;
      const b = $(`<button class="cchip" style="--c:${g[2]}">${icon(g[1])} ${esc(g[0])} <small>${fa(n)}</small></button>`);
      b.onclick = () => { group = group === gi ? -1 : gi; chips.querySelectorAll('.cchip').forEach(x => x.classList.toggle('on', x === b && group === gi)); show(); };
      chips.append(b);
    });
    C_FACTS.forEach(([t, re]) => {
      const seen = new Map();
      // matched in the folded text (\d is ASCII only), shown from the same place in the original
      cl.forEach(c => { for (const m of c.fold.matchAll(re)) { const k = m[0].replace(/\s+/g, ' '); if (!seen.has(k)) seen.set(k, c.text.substr(m.index, m[0].length).replace(/\s+/g, ' ')); } });
      if (!seen.size) return;
      const box = $(`<div><small>${esc(t)}</small></div>`);
      [...seen.values()].slice(0, 14).forEach(m => { const b = $(`<button class="cfact">${esc(m)}</button>`); b.onclick = () => { inp.value = m; group = -1; chips.querySelectorAll('.on').forEach(x => x.classList.remove('on')); show(); }; box.append(b); });
      facts.append(box);
    });
    const full = $(`<div class="cfull"></div>`);
    const showFull = words => { full.innerHTML = pages.map((p, i) => `<div class="cpage" data-p="${i + 1}"><h4>${fa(`صفحه ${i + 1}`)}</h4>${cMark(p, words).replace(/\n/g, '<br>')}</div>`).join(''); };
    full.onclick = e => { const p = e.target.closest('.cpage'); if (p) goPage(p.dataset.p); };
    const show = () => {
      const words = cFold(inp.value.replace(/\u200c/g, '')).trim().split(/\s+/).filter(Boolean);
      const hits = cl.filter(c => (group < 0 || c.groups.includes(group)) && words.every(w => c.fold.includes(w)));
      head.textContent = !words.length && group < 0 ? 'برای دیدن بندها جستجو کنید یا یک دسته را بزنید' : fa(`${hits.length} بند پیدا شد`) + (group >= 0 ? ` در «${C_GROUPS[group][0]}»` : '');
      res.innerHTML = '';
      if (words.length || group >= 0) hits.slice(0, 300).forEach(c => {
        const e = $(`<div class="chit"><span class="cpg">${fa(`ص ${c.page}`)}</span><div>${cMark(c.text, words)}</div>
          <div class="ctags">${c.groups.map(g => `<i style="--c:${C_GROUPS[g][2]}">${esc(C_GROUPS[g][0])}</i>`).join('')}</div></div>`);
        e.onclick = () => { goPage(c.page); res.querySelectorAll('.on').forEach(x => x.classList.remove('on')); e.classList.add('on'); };
        res.append(e);
      });
      showFull(words);
    };
    let timer; inp.oninput = () => { clearTimeout(timer); timer = setTimeout(show, 150); };
    const find = $(`<div class="col"></div>`); find.append(chips, head, res);
    const keys = $(`<div class="col"></div>`); keys.append(facts.children.length ? facts : $(`<div class="muted">عدد، مبلغ یا تاریخی پیدا نشد</div>`));
    // خلاصه: the contract at a glance, each line opens its page
    const sm = cSummary(pages, cl), sum = $(`<div class="col csum"></div>`);
    if (sm.facts.length) sum.append($(`<div class="cfactsbox">${sm.facts.map(([l, v, p]) => `<div data-p="${p}"><small>${esc(l)}</small><b>${esc(v)}</b></div>`).join('')}</div>`));
    sm.terms.forEach(t => sum.append($(`<div class="cterm" data-p="${t.page}" style="--c:${t.colour}">${icon(t.icon)}<div><b>${esc(t.title)}${t.value ? ` <span>${esc(t.value)}</span>` : ''}</b>
      <small>${esc(t.text)}</small></div><span class="cpg">${fa(`ص ${t.page}`)}</span></div>`)));
    if (!sum.children.length) sum.append($(`<div class="muted">بند شناخته‌شده‌ای پیدا نشد؛ از «دسته‌ها و جستجو» استفاده کنید.</div>`));
    sum.onclick = e => { const x = e.target.closest('[data-p]'); if (x) goPage(x.dataset.p); };
    const tb = tabs([['خلاصه قرارداد', sum], ['دسته‌ها و جستجو', find], ['ارقام کلیدی', keys], ['متن کامل', full]]);
    side.append(q, tb);
    inp.addEventListener('input', () => { if (tb.index() === 0) tb.querySelectorAll('.tab')[1].click(); });  // typing shows the hits
    show(); inp.focus();
  };

  const saved = await api('contract_text', { id: row.id });
  if (!document.body.contains(v)) return;
  draw(saved || await read(false));
}
