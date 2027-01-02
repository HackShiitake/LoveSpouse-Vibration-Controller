import { $, RHYTHMS } from './common.js';
import { t } from './i18n.js';

/** The blocks. A sentence holds its controls in braces; "body" and "other" are lists of blocks inside. */
const KINDS = [
  { name: t('動かす'), cls: 'move', items: [
    { make: () => ({ t: 'level', d: 'main', v: 5 }), text: t('{d}の強さを{v}にする') },
    { make: () => ({ t: 'part', d: 'main', f: '', v: 1 }), text: t('{d}の{f}を{v}にする') },
    { make: () => ({ t: 'follow', sd: '', s: '', lo: 0, hi: 100, d: 'main', a: 0, b: 10 }), text: t('{sd}の{s}が{lo}～{hi}のとき、{d}の強さを{a}～{b}にする') },
    { make: () => ({ t: 'mode', d: 'main', v: 1 }), text: t('{d}でリズム{rhythm}を流す') },
    { make: () => ({ t: 'pattern', d: 'main', v: '' }), text: t('{d}でパターン{pattern}を流す') },
    { make: () => ({ t: 'stop', d: 'all' }), text: t('{all}を止める') },
  ] },
  { name: t('待つ'), cls: 'wait', items: [
    { make: () => ({ t: 'wait', v: 5 }), text: t('{sec}秒待つ') },
    { make: () => ({ t: 'wait', v: 3, w: 10 }), text: t('{sec}～{w}秒のどこかまで待つ') },
    { make: () => ({ t: 'until', if: sense(), most: 0 }), text: t('次のことが起きるまで待つ：{if}　最長{most}秒（0は無制限）') },
  ] },
  { name: t('くり返しと分かれ道'), cls: 'flow', items: [
    { make: () => ({ t: 'repeat', v: 3, body: [] }), text: t('{times}回くり返す') },
    { make: () => ({ t: 'forever', body: [] }), text: t('ずっとくり返す') },
    { make: () => ({ t: 'loop', if: sense(), body: [] }), text: t('次のことが起きるまでくり返す：{if}') },
    { make: () => ({ t: 'if', if: sense(), body: [], other: [] }), text: t('もし次のとおりなら：{if}'), other: t('そうでなければ') },
    { make: () => ({ t: 'both', body: [], other: [] }), text: t('次の2つを同時に行う'), other: t('同時に') },
  ] },
  { name: t('変数とプログラム'), cls: 'more', items: [
    { make: () => ({ t: 'set', n: 'A', v: 0 }), text: t('変数{n}を{num}にする') },
    { make: () => ({ t: 'add', n: 'A', v: 1 }), text: t('変数{n}に{num}を足す') },
    { make: () => ({ t: 'run', p: '' }), text: t('プログラム{p}を実行する') },
    { make: () => ({ t: 'end' }), text: t('このプログラムを終える') },
  ] },
];
const sense = () => ({ c: 'sense', d: firstSensor(), s: '', op: 'gt', v: 1 });
const kindOf = b => { for (const k of KINDS) for (const i of k.items) { const m = i.make(); if (m.t === b.t && (b.t !== 'wait' || 'w' in m === 'w' in b)) return { ...i, cls: k.cls }; } };
const CONDITIONS = [['sense', t('センサー')], ['var', t('変数')], ['elapsed', t('経過時間')], ['time', t('時刻')], ['chance', t('確率')]];
const OPS = { gt: t('より大きい'), lt: t('より小さい'), eq: t('と等しい'), chg: t('以上変わった'), on: t('押された'), off: t('離された') };
const COLORS = ['#0a6cff', '#0a7d35', '#b35a00', '#c81e33', '#8a3ffc', '#0b7a8c', '#4a5568'];
const DEEPEST = 15;

let devices = [], programs = [], firstSensor = () => '';
/** What devices can do, kept so that programs can be edited while nothing is connected. */
let known = {};
try { known = JSON.parse(localStorage.devices ?? '{}'); } catch { /* start afresh */ }

const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; };
const fresh = () => crypto.randomUUID().slice(0, 13);
/** New keys all the way down: the key is what lights up while a block is at work. */
const rekey = b => ({ ...structuredClone(b), k: fresh(), ...(b.body && { body: b.body.map(rekey) }), ...(b.other && { other: b.other.map(rekey) }) });
const uses = (programs, id) => JSON.stringify(programs).includes(`"${id}"`);
const depth = b => 1 + Math.max(0, ...[...(b.body ?? []), ...(b.other ?? [])].map(depth));

/** host.guest: the page of a share link, where devices are not added or connected. */
export function automation(send, host) {
  let current = null, slotOf = null, chosen = null, undo = [], timer = 0, running = [], errors = {}, senses = {}, at = [], shapes = {}, dragged = null, dirty = false;
  firstSensor = () => devices.find(d => d.senses.length)?.id ?? '';

  // ---- tab ----

  const isOn = id => running.includes(id);
  let held = null;
  function keys() {
    held?.(); // its element is about to go, and with it the release
    const shown = programs.filter(p => p.button);
    $('a-keys').hidden = !shown.length;
    $('a-keys').replaceChildren(...shown.map(p => {
      const b = el('button', isOn(p.id) ? 'on' : '', p.name || t('名前なし'));
      b.style.setProperty('--key', COLORS.includes(p.color) ? p.color : COLORS[0]); b.dataset.program = p.id;
      b.setAttribute('aria-pressed', isOn(p.id));
      if (p.hold) {
        let down = false; b.append(el('small', '', t('押している間')));
        const begin = () => { if (!down) { down = true; held = end; send('start', { v: p.id }); } }, end = () => { if (down) { down = false; held = null; send('end', { v: p.id }); } };
        b.onpointerdown = e => { if (e.button === 0) { b.setPointerCapture(e.pointerId); begin(); } };
        for (const e of ['pointerup', 'pointercancel', 'lostpointercapture', 'blur']) b.addEventListener(e, end);
        b.onkeydown = e => { if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); begin(); } }; b.onkeyup = end;
        b.oncontextmenu = e => e.preventDefault(); // a long press on a phone
      } else b.onclick = () => send(isOn(p.id) ? 'end' : 'start', { v: p.id });
      return b;
    }));
  }
  /** Only classes change while programs run; a key being held must stay the same element. */
  function lights() {
    for (const b of $('a-keys').children) { b.classList.toggle('on', isOn(b.dataset.program)); b.setAttribute('aria-pressed', isOn(b.dataset.program)); }
    $('t-auto').classList.toggle('live', running.length > 0);
    const wrong = programs.filter(p => errors[p.id]);
    $('a-error').hidden = !wrong.length; $('a-error').replaceChildren(...wrong.map(p => el('div', '', (p.name || t('名前なし')) + ': ' + errors[p.id])));
    if (!current) return;
    $('g-run').textContent = isOn(current.id) ? t('止める') : t('実行');
    $('g-error').hidden = !errors[current.id]; $('g-error').textContent = errors[current.id] ?? '';
  }

  const PHASE = { connecting: t('接続しています…'), lost: t('接続が切れました。つなぎ直しています…'), off: t('つながっていません') };
  function units(s) {
    const r = s.rack, shape = JSON.stringify([r.units.map(u => [u.id, u.name, u.sensor, u.toy.phase, u.toy.battery, u.toy.message, u.toy.senses.length]), s.toy.name, s.toy.brand, s.toy.phase]);
    if (shape !== shapes.units) {
      shapes.units = shape;
      const row = (id, name, text, click, ...more) => {
        const li = el('li'), b = el('button'); b.append(el('b', '', name), el('span', '', text)); if (click) b.onclick = click; else b.disabled = true;
        const live = el('span', 'live-senses'); live.dataset.device = id; li.append(b, live, ...more); return li;
      };
      $('a-units').replaceChildren(
        row('main', t('メイン') + ' (' + (s.toy.brand === 'lovespouse' ? 'Love Spouse' : s.toy.name) + ')', s.toy.brand === 'lovespouse' ? '' : PHASE[s.toy.phase] ?? t('接続中'), () => host.open('main')),
        ...r.units.map(u => {
          const tools = el('div', 'row'), drop = el('button', 'btn', t('外す')); drop.onclick = () => send('rackremove', { v: u.id });
          if (u.toy.phase === 'off') { const go = el('button', 'btn main', t('接続')); go.onclick = () => send('rackconnect', { v: u.id }); tools.append(go); }
          tools.append(drop); if (host.guest) tools.replaceChildren();
          const note = u.toy.message ? [el('p', 'hint', u.toy.message)] : [];
          return row(u.id, u.name, PHASE[u.toy.phase] ?? (u.toy.battery >= 0 ? t('接続中　電池 {n}%', { n: u.toy.battery }) : t('接続中')), u.sensor ? null : () => host.open(u.id), ...note, tools);
        }));
    }
    if (host.guest) return;
    $('a-message').hidden = !r.message; $('a-message').textContent = r.message ?? '';
    $('a-scan').textContent = r.scanning ? t('さがすのをやめる') : t('機器を追加'); $('a-scan').dataset.on = r.scanning ? '1' : '';
    const found = JSON.stringify(r.found);
    if (found !== shapes.found) {
      shapes.found = found; $('a-found-box').hidden = !r.found.length;
      $('a-found').replaceChildren(...r.found.map(f => { const li = el('li'), b = el('button'); b.append(el('b', '', f.name), el('span', '', f.brand)); b.onclick = () => send('rackadd', { v: f.id }); li.append(b); return li; }));
    }
  }
  if (!host.guest) $('a-scan').onclick = () => send($('a-scan').dataset.on ? 'rackscanstop' : 'rackscan');

  // ---- devices ----

  function learn(s) {
    const all = [{ id: 'main', name: t('メイン'), toy: s.toy, sensor: false }, ...s.rack.units];
    let news = false;
    devices = all.map(u => {
      const ready = u.toy.phase === 'ready' || u.id === 'main';
      if (ready) {
        const now = {
          senses: u.toy.senses.map(x => ({ id: x.id, label: t(x.label) + (x.tag ? ' ' + x.tag : ''), unit: x.unit, button: x.button, min: x.min, max: x.max })),
          // How strong a channel can get is for the person wearing it, and never for a program.
          parts: u.toy.parts.filter(p => p.id !== 'off' && p.id !== 'wave' && !(p.electric && p.setting)).map(p => ({ id: p.id, label: t(p.label) + (p.no ? ' ' + p.no : ''), max: p.action ? 1 : p.max, action: p.action })),
        };
        if (JSON.stringify(known[u.id]) !== JSON.stringify(now)) { known[u.id] = now; news = true; }
      }
      return { id: u.id, name: u.name, sensor: u.sensor, senses: known[u.id]?.senses ?? [], parts: known[u.id]?.parts ?? [] };
    });
    // The avatar in VRChat: a sensor that is never added or connected.
    const spoken = s.vrchat?.map(x => ({ id: x.id, label: t(x.label) + (x.tag ? '：' + x.tag : ''), unit: x.unit, button: false, min: 0, max: 100 }));
    if (spoken && JSON.stringify(known.vrchat?.senses) !== JSON.stringify(spoken)) { known.vrchat = { senses: spoken, parts: [] }; news = true; }
    if (spoken || uses(programs, 'vrchat')) devices.push({ id: 'vrchat', name: 'VRChat', sensor: true, senses: known.vrchat?.senses ?? [], parts: [] });
    if (news) try { localStorage.devices = JSON.stringify(known); } catch { /* only for this time */ }
    const shape = JSON.stringify(devices);
    if (shape !== shapes.devices) { shapes.devices = shape; if (current && !busy()) draw(); else shapes.stale = !!current; }
  }
  /** What calls of the HTTP API move. */
  let api = null;
  function routes() {
    if (!api) return;
    const shape = JSON.stringify([api, devices.map(d => [d.id, d.name, d.sensor]), programs.map(p => [p.id, p.name])]);
    if (shape === shapes.routes) return;
    shapes.routes = shape;
    for (const s of document.querySelectorAll('[data-route]')) {
      const kind = s.dataset.route, group = (label, options) => { const g = el('optgroup'); g.label = label; g.append(...options); return g; };
      s.replaceChildren(group(t('機器'), [...devices.filter(d => !d.sensor).map(d => new Option(d.name, d.id === 'main' ? 'main' : 'd:' + d.id)), new Option(t('すべての機器'), 'all')]));
      if (programs.length) s.append(group(t('自動化'), programs.map(p => new Option(p.name || t('名前なし'), 'p:' + p.id))));
      if (![...s.options].some(o => o.value === api[kind])) s.prepend(new Option(t('（ありません）'), api[kind]));
      s.value = api[kind]; s.onchange = () => send('route', { id: kind, v: s.value });
    }
  }
  const device = id => devices.find(d => d.id === id);
  const busy = () => $('g-script').contains(document.activeElement) && document.activeElement.matches('input, select') || dragged;

  // ---- editor ----

  /** Keeps what was before for "undo", then saves a moment later. */
  function change(act, redraw = true) {
    undo.push(JSON.stringify(current)); if (undo.length > 100) undo.shift();
    act(); dirty = true; $('g-undo').disabled = false;
    clearTimeout(timer); timer = setTimeout(save, 300);
    if (redraw) draw();
  }
  function save() { clearTimeout(timer); if (!current || !dirty) return; dirty = false; send('save', { v: current }); }

  function open(p) {
    save(); current = structuredClone(p); undo = []; slotOf = null; chosen = null; $('g-undo').disabled = true;
    props(); draw(); lights(); pickList();
  }
  function props() {
    $('g-name').value = current.name; $('g-button').checked = current.button; $('g-hold').checked = current.hold;
    for (const c of $('g-colors').children) c.setAttribute('aria-checked', c.value === current.color);
  }
  function pickList() {
    $('g-pick').replaceChildren(...programs.map(p => new Option(p.name || t('名前なし'), p.id)));
    if (current) { if (!programs.some(p => p.id === current.id)) $('g-pick').add(new Option(current.name, current.id)); $('g-pick').value = current.id; }
  }
  function create(blocks = [], name) {
    save(); let n = programs.length + 1; while (!name && programs.some(p => p.name === t('プログラム{n}', { n }))) n++;
    open({ id: fresh(), name: name ?? t('プログラム{n}', { n }), color: COLORS[programs.length % COLORS.length], hold: false, button: true, blocks: blocks.map(rekey) });
    dirty = true; save();
  }

  const SAMPLES = [
    [t('だんだん強くして、くり返す'), () => [{ t: 'repeat', v: 5, body: [{ t: 'level', d: 'main', v: 2 }, { t: 'wait', v: 5 }, { t: 'level', d: 'main', v: 5 }, { t: 'wait', v: 5 }, { t: 'level', d: 'main', v: 8 }, { t: 'wait', v: 3 }, { t: 'level', d: 'main', v: 0 }, { t: 'wait', v: 3 }] }]],
    [t('ボタンが押されるまで、くり返す'), () => [{ t: 'loop', if: { ...sense(), s: 'btn', op: 'on' }, body: [{ t: 'level', d: 'main', v: 4 }, { t: 'wait', v: 2 }, { t: 'level', d: 'main', v: 1 }, { t: 'wait', v: 1 }] }, { t: 'stop', d: 'all' }]],
    [t('圧力が高くなったら止め、下がったら再開する'), () => [{ t: 'forever', body: [{ t: 'level', d: 'main', v: 5 }, { t: 'until', if: { ...sense(), s: 'kpa', op: 'gt', v: 35 }, most: 0 }, { t: 'level', d: 'main', v: 0 }, { t: 'until', if: { ...sense(), s: 'kpa', op: 'lt', v: 25 }, most: 0 }, { t: 'wait', v: 5 }] }]],
  ];

  function draw() {
    if (!current) return;
    shapes.stale = false;
    const before = JSON.stringify(current), top = $('g-script').scrollTop;
    $('g-script').replaceChildren(slot(current.blocks));
    if (!current.blocks.length) {
      const box = el('div', 'samples'); box.append(el('p', 'hint', t('左のブロックを押すか、ここへドラッグしてください。ひな形から始めることもできます。')));
      for (const [name, make] of SAMPLES) { const b = el('button', 'btn', name); b.onclick = () => change(() => { current.blocks.push(...make().map(rekey)); }); box.append(b); }
      $('g-script').append(box);
    }
    $('g-script').scrollTop = top; light();
    if (JSON.stringify(current) !== before) { dirty = true; clearTimeout(timer); timer = setTimeout(save, 300); } // a first choice was filled in
  }

  function slot(blocks) {
    const box = el('div', 'slot'); box.blocks = blocks;
    box.append(...blocks.map(b => card(b, blocks)));
    if (!blocks.length) box.append(el('p', 'drop', t('ここに入れる')));
    box.onclick = e => { if (e.target === box || e.target.className === 'drop') { slotOf = blocks; chosen = null; mark(); } };
    return box;
  }
  function mark() {
    for (const c of $('g-script').querySelectorAll('.block')) c.classList.toggle('chosen', c.block === chosen);
    for (const s of $('g-script').querySelectorAll('.slot')) s.classList.toggle('chosen', !chosen && s.blocks === slotOf);
  }

  /** For fingers, which cannot drag: one place up or down, and at the end of a list out of the block around it. */
  function step(b, home, c, way) {
    const i = home.indexOf(b), around = c.parentElement.closest('.block');
    if (home[i + way]) change(() => { home.splice(i, 1); home.splice(i + way, 0, b); });
    else if (around) change(() => { home.splice(i, 1); const to = around.home; to.splice(to.indexOf(around.block) + (way > 0 ? 1 : 0), 0, b); });
  }

  function card(b, home) {
    const kind = kindOf(b), c = el('div', 'block ' + (kind?.cls ?? '')), head = el('div', 'head');
    c.block = b; c.home = home; c.dataset.k = b.k; head.tabIndex = 0;
    head.append(...(kind ? sentence(kind.text, b) : [b.t]));
    const up = el('button', 'step', '↑'), down = el('button', 'step', '↓');
    up.title = t('上へ'); up.onclick = e => { e.stopPropagation(); step(b, home, c, -1); };
    down.title = t('下へ'); down.onclick = e => { e.stopPropagation(); step(b, home, c, 1); };
    const tools = el('span', 'tools'), twin = el('button', '', '⧉'), gone = el('button', '', '×');
    twin.title = t('複製'); twin.onclick = e => { e.stopPropagation(); change(() => home.splice(home.indexOf(b) + 1, 0, rekey(b))); };
    gone.title = t('削除'); gone.onclick = e => { e.stopPropagation(); change(() => home.splice(home.indexOf(b), 1)); };
    tools.append(up, down, twin, gone); head.append(tools); c.append(head);
    if (b.body) c.append(slot(b.body));
    if (b.other) c.append(el('div', 'else', kind?.other), slot(b.other));
    // Dragging starts anywhere on the block except on its controls.
    c.onpointerdown = e => { e.stopPropagation(); c.draggable = !e.target.closest('input, select, button'); chosen = b; slotOf = home; mark(); };
    c.ondragstart = e => { e.stopPropagation(); dragged = { b, home }; e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', ''); requestAnimationFrame(() => c.classList.add('dragged')); };
    c.ondragend = dropEnd;
    head.onfocus = () => { chosen = b; slotOf = home; mark(); };
    head.onkeydown = e => {
      if (e.target !== head) return;
      const i = home.indexOf(b), again = act => { e.preventDefault(); change(act); [...$('g-script').querySelectorAll('.block')].find(x => x.block === b)?.firstChild.focus(); };
      if (e.key === 'Delete') again(() => home.splice(i, 1));
      else if (e.altKey && e.key === 'ArrowUp' && i > 0) again(() => home.splice(i - 1, 0, home.splice(i, 1)[0]));
      else if (e.altKey && e.key === 'ArrowDown' && i < home.length - 1) again(() => home.splice(i + 1, 0, home.splice(i, 1)[0]));
    };
    return c;
  }

  // ---- drag and drop ----

  const line = el('div', 'line');
  function dropEnd() { dragged = null; line.remove(); document.querySelectorAll('.dragged').forEach(x => x.classList.remove('dragged')); if (shapes.stale) draw(); }
  const level = box => { let n = 0; for (let e = box; (e = e.parentElement?.closest('.slot'));) n++; return n + 1; };
  const allowed = box => dragged && level(box) + depth(dragged.b) <= DEEPEST && !(dragged.home && [...$('g-script').querySelectorAll('.block')].find(x => x.block === dragged.b)?.contains(box));
  $('g-script').ondragenter = $('g-script').ondragover = e => {
    if (!dragged) return;
    const box = e.target.closest?.('.slot') ?? $('g-script').querySelector('.slot');
    if (!box || !allowed(box)) { line.remove(); return; }
    e.preventDefault();
    const cards = [...box.children].filter(x => x.classList.contains('block')), next = cards.find(x => { const r = x.getBoundingClientRect(); return e.clientY < r.top + Math.min(r.height, 44) / 2 || e.clientY < r.top + r.height / 2 && !x.querySelector('.slot'); });
    line.before_ = next?.block; line.home = box.blocks;
    if (next) next.before(line); else box.append(line);
  };
  $('g-script').ondrop = e => {
    if (!dragged || !line.parentElement) return;
    e.preventDefault();
    const { b, home } = dragged, to = line.home, next = line.before_;
    if (next === b) { dropEnd(); return; }
    dragged = null; line.remove();
    change(() => { if (home) home.splice(home.indexOf(b), 1); to.splice(next ? to.indexOf(next) : to.length, 0, b); chosen = b; slotOf = to; });
  };

  function add(b) {
    if (!current) return;
    change(() => {
      // Into an empty place that was clicked, else behind the chosen block, else at the end.
      const live = box => box === current.blocks || JSON.stringify(current.blocks).length && [...$('g-script').querySelectorAll('.slot')].some(s => s.blocks === box);
      const to = slotOf && live(slotOf) ? slotOf : current.blocks, i = chosen ? to.indexOf(chosen) : -1;
      to.splice(i < 0 ? to.length : i + 1, 0, b); chosen = b; slotOf = to;
    });
    [...$('g-script').querySelectorAll('.block')].find(x => x.block === b)?.scrollIntoView({ block: 'nearest' }); mark();
  }

  for (const k of KINDS) {
    $('g-palette').append(el('h2', '', k.name));
    for (const i of k.items) {
      const b = el('button', 'block ' + k.cls, i.text.replace(/\{if\}.*|[:：]?\s*\{if\}/, '').replace(/\{\w+\}/g, '◯').replace(/[:：]\s*$/, ''));
      b.draggable = true; b.onclick = () => add(rekey(i.make()));
      b.ondragstart = e => { dragged = { b: rekey(i.make()) }; e.dataTransfer.effectAllowed = 'copyMove'; e.dataTransfer.setData('text/plain', ''); }; b.ondragend = dropEnd;
      $('g-palette').append(b);
    }
  }

  // ---- the controls inside a sentence ----

  function sentence(text, b) {
    return text.split(/(\{\w+\})/).filter(Boolean).map(p => p[0] === '{' ? control(p.slice(1, -1), b) : document.createTextNode(p));
  }
  function menu(obj, key, options, redraw = true) {
    const s = el('select');
    for (const [v, name] of options) s.add(new Option(name, v));
    const has = options.some(o => String(o[0]) === String(obj[key]));
    if (!has) { const o = new Option(obj[key] === '' || obj[key] === undefined ? t('選んでください') : t('（ありません）'), obj[key] ?? ''); s.add(o, 0); s.classList.add('missing'); }
    s.value = obj[key] ?? '';
    s.onchange = () => change(() => { obj[key] = typeof options[0]?.[0] === 'number' ? +s.value : s.value; }, redraw);
    return s;
  }
  function number(obj, key, min, max, step = 1) {
    const i = el('input'); i.type = 'number'; i.min = min; i.max = max; i.step = step; i.value = obj[key];
    i.onchange = () => { let v = i.value === '' ? min : Math.max(min, Math.min(max, +i.value)); if (step === 1) v = Math.round(v); i.value = v; change(() => { obj[key] = v; }, false); };
    return i;
  }
  const outputs = () => devices.filter(d => !d.sensor).map(d => [d.id, d.name]);
  const sensors = () => devices.filter(d => d.senses.length).map(d => [d.id, d.name]);
  function reading(box, d, s) { const o = el('output'); o.dataset.read = d + '/' + s; box.append(o); return box; }
  function senseMenu(obj, dev, key) {
    const list = device(obj[dev])?.senses ?? [];
    if (!obj[key] && list.length) obj[key] = list[0].id;
    return reading(menuBox(menu(obj, key, list.map(x => [x.id, x.label]))), obj[dev], obj[key]);
  }
  const menuBox = m => { const s = el('span', 'with'); s.append(m); return s; };

  function control(name, b) {
    switch (name) {
      case 'd': return menu(b, 'd', outputs());
      case 'all': return menu(b, 'd', [['all', t('使うすべての機器')], ...outputs()]);
      case 'f': {
        const list = device(b.d)?.parts ?? []; if (!b.f && list.length) b.f = list[0].id;
        return menu(b, 'f', list.map(p => [p.id, p.label]));
      }
      case 'v': return b.t === 'part' ? number(b, 'v', 0, device(b.d)?.parts.find(p => p.id === b.f)?.max ?? 200) : number(b, 'v', 0, 10);
      case 'a': case 'b': return number(b, name, 0, 10);
      case 'sd': { if (!b.sd) b.sd = firstSensor(); return menu(b, 'sd', sensors()); }
      case 's': return senseMenu(b, 'sd', 's');
      case 'lo': case 'hi': return number(b, name, -32768, 32767, 'any');
      case 'rhythm': return menu(b, 'v', RHYTHMS.map((x, i) => [i + 1, `${i + 1} ${x}`]), false);
      case 'pattern': { const list = host.patterns(); if (!b.v && list.length) b.v = list[0].key; return menu(b, 'v', list.map(p => [p.key, p.name]), false); }
      case 'sec': return number(b, 'v', 0, 86400, 'any');
      case 'w': case 'most': return number(b, name, 0, 86400, 'any');
      case 'times': return number(b, 'v', 1, 1000000);
      case 'n': return word(b);
      case 'num': return number(b, 'v', -1e9, 1e9, 'any');
      case 'p': return menu(b, 'p', programs.filter(p => p.id !== current.id).map(p => [p.id, p.name || t('名前なし')]), false);
      case 'if': return condition(b);
      default: return document.createTextNode('');
    }
  }
  function word(obj) { const i = el('input', 'word'); i.type = 'text'; i.maxLength = 20; i.value = obj.n; i.onchange = () => change(() => { obj.n = i.value.trim() || 'A'; i.value = obj.n; }, false); return i; }

  function condition(b) {
    const c = b.if, box = el('span', 'cond');
    const type = menu(c, 'c', CONDITIONS.filter(x => x[0] !== 'chance' || b.t === 'if'));
    type.onchange = () => change(() => { b.if = { sense: sense(), var: { c: 'var', n: 'A', op: 'gt', v: 0 }, elapsed: { c: 'elapsed', v: 60 }, time: { c: 'time', at: '21:00' }, chance: { c: 'chance', v: 50 } }[type.value]; });
    box.append(type);
    const say = (text, parts) => box.append(...text.split(/(\{\w+\})/).filter(Boolean).map(p => p[0] === '{' ? parts[p.slice(1, -1)]() : document.createTextNode(p)));
    if (c.c === 'sense') {
      if (!c.d) c.d = firstSensor();
      const s = senseMenu(c, 'd', 's'), it = device(c.d)?.senses.find(x => x.id === c.s);
      if (it) { const fits = it.button ? ['on', 'off'] : ['gt', 'lt', 'chg']; if (!fits.includes(c.op)) c.op = fits[0]; }
      const ops = (it?.button || !it && ['on', 'off'].includes(c.op) ? ['on', 'off'] : ['gt', 'lt', 'chg']).map(o => [o, OPS[o]]), parts = { d: () => menu(c, 'd', sensors()), s: () => s, op: () => menu(c, 'op', ops), v: () => { const n = el('span', 'with'); n.append(number(c, 'v', -32768, 32767, 'any'), it?.unit ?? ''); return n; } };
      say(ops[0][0] === 'on' ? t('{d}の{s}が{op}') : t('{d}の{s}が{v}{op}'), parts);
    } else if (c.c === 'var') say(t('{n}が{v}{op}'), { n: () => word(c), v: () => number(c, 'v', -1e9, 1e9, 'any'), op: () => menu(c, 'op', ['gt', 'lt', 'eq'].map(o => [o, OPS[o]]), false) });
    else if (c.c === 'elapsed') say(t('開始から{v}秒たった'), { v: () => number(c, 'v', 0, 86400, 'any') });
    else if (c.c === 'time') say(t('{at}になった'), { at: () => { const i = el('input'); i.type = 'time'; i.value = c.at; i.onchange = () => { if (i.value) change(() => { c.at = i.value; }, false); else i.value = c.at; }; return i; } });
    else if (c.c === 'chance') say(t('{v}%の確率で当たり'), { v: () => number(c, 'v', 0, 100) });
    return box;
  }

  // ---- what is going on right now ----

  const show = v => v === undefined ? '–' : String(v);
  function light() {
    if (!$('editor').hidden) {
      for (const c of $('g-script').querySelectorAll('.block')) c.classList.toggle('at', at.includes(c.dataset.k));
      for (const o of $('g-script').querySelectorAll('[data-read]')) { const i = o.dataset.read.indexOf('/'); o.textContent = show(senses[o.dataset.read.slice(0, i)]?.[o.dataset.read.slice(i + 1)]); }
    }
    if (!$('p-auto').hidden)
      for (const box of $('a-units').querySelectorAll('[data-device]')) {
        const now = senses[box.dataset.device] ?? {}, list = device(box.dataset.device)?.senses ?? [];
        box.textContent = list.filter(x => x.id in now && (!x.button || list.length < 8 || now[x.id])).map(x => x.label + ' ' + (x.button ? (now[x.id] ? '●' : '○') : now[x.id] + (x.unit ?? ''))).join('　');
      }
  }

  // ---- buttons of the editor ----

  function view(open_) {
    if (!open_) { save(); $('editor').hidden = true; $('app').hidden = false; return; }
    $('editor').hidden = false; $('app').hidden = true;
    const again = programs.find(p => p.id === current?.id);
    if (again) open(again); else if (programs.length) open(programs[0]); else create();
  }
  /** Leaves the editor without a last save, which would be refused anyway. */
  function close() { clearTimeout(timer); dirty = false; if (!$('editor').hidden) { $('editor').hidden = true; $('app').hidden = false; } }
  $('a-edit').onclick = () => view(true);
  $('g-close').onclick = () => view(false);
  $('g-new').onclick = () => create();
  $('g-pick').onchange = e => { const p = programs.find(x => x.id === e.target.value); if (p) open(p); };
  $('g-run').onclick = () => { save(); send(isOn(current.id) ? 'end' : 'start', { v: current.id }); };
  $('g-stop').onpointerdown = () => send('stop'); $('g-stop').onclick = e => { if (e.detail === 0) send('stop'); };
  $('g-name').onchange = e => change(() => { current.name = e.target.value.trim(); }, false);
  $('g-button').onchange = e => change(() => { current.button = e.target.checked; }, false);
  $('g-hold').onchange = e => change(() => { current.hold = e.target.checked; }, false);
  $('g-copy').onclick = () => create(current.blocks, (current.name + ' 2').slice(0, 40));
  let sure = 0;
  $('g-delete').onclick = () => {
    if (!sure) { $('g-delete').textContent = t('本当に削除'); sure = setTimeout(() => { sure = 0; $('g-delete').textContent = t('削除'); }, 3000); return; }
    clearTimeout(sure); sure = 0; $('g-delete').textContent = t('削除');
    clearTimeout(timer); dirty = false; const id = current.id; current = null; send('delete', { v: id });
    programs = programs.filter(p => p.id !== id);
    if (programs.length) open(programs[0]); else view(false);
  };
  const back = () => { if (!undo.length) return; const was = undo.pop(); current = JSON.parse(was); dirty = true; clearTimeout(timer); timer = setTimeout(save, 300); $('g-undo').disabled = !undo.length; slotOf = chosen = null; props(); draw(); };
  $('g-undo').onclick = back;
  addEventListener('keydown', e => { if (!$('editor').hidden && e.ctrlKey && e.key === 'z' && !e.target.matches('input')) { e.preventDefault(); back(); } });
  $('g-colors').append(...COLORS.map(c => { const b = el('button'); b.value = c; b.style.background = c; b.setAttribute('role', 'radio'); b.setAttribute('aria-label', c); b.onclick = () => { change(() => { current.color = c; }, false); props(); }; return b; }));
  $('g-script').addEventListener('focusout', () => setTimeout(() => { if (shapes.stale && !busy()) draw(); }));

  return {
    state(s) {
      running = s.auto.running; errors = s.auto.errors;
      learn(s); units(s); lights();
      api = s.api; routes();
      if (s.share.locked > 0 && !$('editor').hidden) view(false);
    },
    live(x) { at = x.at; senses = x.senses; light(); },
    programs(list) { programs = list; keys(); pickList(); lights(); routes(); },
    close,
    saved(ok) { if (!ok) { $('g-error').hidden = false; $('g-error').textContent = t('保存できませんでした。ブロックが多すぎるか、プログラムが100個を超えています。'); } },
  };
}
