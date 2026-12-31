import { t } from './i18n.js';

export const $ = id => document.getElementById(id);

/** Names and order from the official app's dial. */
export const RHYTHMS = ['鼓動', 'ウェーブ', '跳躍', '絡みつき', 'クライマックス', '海の波', 'ダンス', 'うねり', 'チャチャ'].map(x => t(x));

export function clock(ms) {
  const s = Math.round(ms / 1000), pad = n => String(n).padStart(2, '0');
  if (ms < 10000) return t('{n}秒', { n: (ms / 1000).toFixed(1).replace(/\.0$/, '') });
  return s >= 3600 ? `${Math.floor(s / 3600)}:${pad(Math.floor(s / 60) % 60)}:${pad(s % 60)}` : `${Math.floor(s / 60)}:${pad(s % 60)}`;
}

/** The last few seconds of real output. Only animates while there is something to show. */
export class Scope {
  constructor(canvas, seconds = 10) {
    this.canvas = canvas; this.span = seconds * 1000; this.log = [{ t: -1e9, v: 0 }]; this.running = false;
    new ResizeObserver(() => this.draw()).observe(canvas);
  }
  /** v: 0-10, or a negative rhythm number. */
  set(v) {
    if (this.log[this.log.length - 1].v === v) return;
    this.log.push({ t: performance.now(), v });
    if (!this.running) { this.running = true; requestAnimationFrame(() => this.tick()); }
  }
  tick() {
    this.draw();
    const last = this.log[this.log.length - 1];
    if (last.v === 0 && performance.now() - last.t > this.span + 200) { this.log = [{ t: -1e9, v: 0 }]; this.running = false; this.draw(); return; }
    requestAnimationFrame(() => this.tick());
  }
  draw() {
    const c = this.canvas, dpr = devicePixelRatio || 1, w = c.clientWidth, h = c.clientHeight;
    if (!w || !h) return;
    if (c.width !== Math.round(w * dpr) || c.height !== Math.round(h * dpr)) { c.width = Math.round(w * dpr); c.height = Math.round(h * dpr); }
    const g = c.getContext('2d'), now = performance.now(), from = now - this.span;
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    g.clearRect(0, 0, w, h);
    const css = getComputedStyle(c), plain = css.color, wave = css.getPropertyValue('--wave');
    while (this.log.length > 1 && this.log[1].t < from) this.log.shift();
    const step = 9, bar = 5, count = Math.ceil(w / step), slot = this.span / count, base = Math.floor(now / slot);
    const shift = (now / slot - base) * step;
    for (let i = 0; i <= count + 1; i++) {
      const v = this.at((base - i) * slot);
      const level = v < 0 ? 5 + 2.5 * Math.sin((base - i) * .9) : v;
      const size = Math.max(3, level / 10 * h), x = w - i * step - shift + step - bar;
      g.globalAlpha = Math.max(.15, 1 - i / count * .85) * (v === 0 ? .5 : 1);
      g.fillStyle = v < 0 ? wave : plain;
      g.beginPath(); g.roundRect(x, (h - size) / 2, bar, size, 2.5); g.fill();
    }
    g.globalAlpha = 1;
  }
  at(t) { for (let i = this.log.length - 1; i >= 0; i--) if (this.log[i].t <= t) return this.log[i].v; return 0; }
}

/** The shape of a pattern as a filled step chart. */
export function spark(p) {
  const NS = 'http://www.w3.org/2000/svg', svg = document.createElementNS(NS, 'svg'), path = document.createElementNS(NS, 'path');
  let x = 0, d = 'M0 30';
  for (const [v, ms] of p.steps) {
    const y = 30 - (v < 0 ? 15 : Math.max(.8, v * 3)), w = ms / p.ms * 300;
    d += `V${y.toFixed(1)}H${(x += w).toFixed(2)}`;
  }
  path.setAttribute('d', d + 'V30Z');
  svg.setAttribute('viewBox', '0 0 300 30'); svg.setAttribute('preserveAspectRatio', 'none'); svg.setAttribute('aria-hidden', 'true');
  svg.append(path);
  return svg;
}

export function fillPatterns(list, patterns, play) {
  list.replaceChildren(...patterns.map(p => {
    const li = document.createElement('li'), b = document.createElement('button'), name = document.createElement('b'), len = document.createElement('span');
    name.textContent = p.name; len.textContent = clock(p.ms);
    b.title = p.author ? `${p.name} (${p.author})` : p.name;
    b.dataset.key = p.key;
    b.append(name, len, spark(p));
    b.onclick = () => play(p.key);
    li.append(b);
    return li;
  }));
}

export function fillPads(box, play) {
  for (let n = 1; n <= 9; n++) {
    const b = document.createElement('button');
    const num = document.createElement('i'), name = document.createElement('span');
    num.textContent = n; name.textContent = RHYTHMS[n - 1];
    b.append(num, name); b.dataset.mode = n;
    b.onclick = () => play(n);
    box.append(b);
  }
}

/** Strength slider with ticks. Follows outside changes except while being dragged. */
export class Level {
  constructor(box, onChange) {
    this.input = box.querySelector('input'); this.ticks = box.querySelector('.ticks'); this.held = false; this.quiet = 0;
    for (let n = 0; n <= 10; n++) {
      const s = document.createElement('span');
      s.textContent = n; s.style.left = n * 10 + '%';
      this.ticks.append(s);
    }
    this.input.oninput = () => {
      if (+this.input.value > this.cap) this.input.value = this.cap;
      this.quiet = performance.now() + 500; this.paint(); onChange(+this.input.value);
    };
    this.input.onpointerdown = () => { this.held = true; };
    for (const e of ['pointerup', 'pointercancel']) addEventListener(e, () => { this.held = false; });
    this.cap = 10; this.paint();
  }
  limit(cap) { this.cap = cap; [...this.ticks.children].forEach((s, n) => s.classList.toggle('over', n > cap)); }
  follow(v) { if (!this.held && performance.now() > this.quiet && +this.input.value !== v) { this.input.value = v; this.paint(); } }
  reset() { this.held = false; this.quiet = 0; this.input.value = 0; this.paint(); }
  paint() { const v = +this.input.value; this.input.style.setProperty('--fill', `calc(19px + (100% - 38px) * ${v / 10})`); }
}

/** Shows the current output in the big number, the scope and the highlighted buttons. */
export function showNow(s, patterns, scope, text) {
  const n = $('num'), on = s.kind !== 'off';
  n.textContent = s.kind === 'mode' ? 'R' + s.value : s.value;
  const p = s.pattern && patterns.find(x => x.key === s.pattern);
  $('what').firstChild.data = p ? p.name : s.kind === 'mode' ? RHYTHMS[s.value - 1] : on ? t('強さ {n}', { n: s.value }) : t('停止中');
  $('who').textContent = text;
  scope.set(s.kind === 'mode' ? -s.value : s.value);
  document.querySelectorAll('[data-mode]').forEach(b => b.classList.toggle('on', s.kind === 'mode' && !s.pattern && +b.dataset.mode === s.value));
  document.querySelectorAll('[data-key]').forEach(b => b.classList.toggle('on', b.dataset.key === s.pattern));
}

export function tabs(root) {
  const all = [...root.querySelectorAll('[role=tab]')];
  const pick = t => all.forEach(x => { x.setAttribute('aria-selected', x === t); x.tabIndex = x === t ? 0 : -1; $(x.getAttribute('aria-controls')).hidden = x !== t; });
  all.forEach((t, i) => {
    t.onclick = () => pick(t);
    t.onkeydown = e => {
      const d = { ArrowRight: 1, ArrowLeft: -1 }[e.key];
      if (d) { const n = all.filter(x => !x.hidden), next = n[(n.indexOf(t) + d + n.length) % n.length]; pick(next); next.focus(); }
    };
  });
  pick(all.find(x => !x.hidden));
  return pick;
}
