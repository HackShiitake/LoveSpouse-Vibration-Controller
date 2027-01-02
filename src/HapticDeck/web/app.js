import { $, Scope, Level, fillPatterns, fillPads, Parts, showNow, tabs, clock } from './common.js';
import { t, list, languageMenu } from './i18n.js';
import { automation } from './auto.js';

const send = (a, rest) => chrome.webview.postMessage({ a, ...rest });
const scope = new Scope($('scope'));
const level = new Level($('level'), v => send('level', { v }));
let wanted = 1, patterns = [], channel = 1, rules = '', found = '', more = '';
const parts = new Parts($('y-parts'), (id, v) => own('part', { id, v }));
/** The toy tab shows the main device or one of those added for programs. */
let which = 'main', last = null;
const own = (a, rest) => send(a, { ...rest, d: which });

if (document.documentElement.classList.contains('android')) $('t-pad').hidden = false; // the stroke pad is an Android-only tab
const pick = tabs($('tabs'));
for (const id of ['lang', 'lang-first']) languageMenu($(id), v => send('lang', { v }));
// Press an active rhythm again to stop it.
fillPads($('pads'), v => last && last.kind === 'mode' && !last.pattern && last.value === v ? stop() : send('mode', { v }));
for (const id of ['limit', 'cap', 'cap-now']) for (let n = 1; n <= 10; n++) $(id).add(new Option(n, n));
$('limit').value = 10; $('cap').value = 7;
for (let n = 1; n <= 10; n++) $('guests').add(new Option(t('{n}人', { n }), n));
$('guests').value = 5;

let locked = false;
const stop = () => { if (locked) return; level.reset(); send('stop'); };

// Stroke pad (Android only; #pad shows under .android). Finger height sets the level; lift stops.
{
  const pad = $('pad');
  let padOn = false, padLast = -1;
  const padApply = e => {
    const r = pad.getBoundingClientRect();
    const y = Math.min(r.height, Math.max(0, e.clientY - r.top));
    const x = Math.min(r.width, Math.max(0, e.clientX - r.left));
    const v = Math.max(0, Math.min(level.cap, Math.round((1 - y / r.height) * 10)));
    pad.style.setProperty('--px', x / r.width * 100 + '%');
    pad.style.setProperty('--py', y / r.height * 100 + '%');
    pad.style.setProperty('--fill', v / 10 * 100 + '%');
    if (v !== padLast) { padLast = v; level.input.value = v; level.paint(); level.quiet = performance.now() + 500; send('level', { v }); }
  };
  pad.addEventListener('touchstart', e => e.preventDefault(), { passive: false });
  pad.oncontextmenu = e => e.preventDefault();
  pad.onpointerdown = e => { if (locked) return; padOn = true; padLast = -1; pad.classList.add('touching'); try { pad.setPointerCapture(e.pointerId); } catch (err) {} padApply(e); };
  pad.onpointermove = e => { if (padOn) padApply(e); };
  const padEnd = () => { if (!padOn) return; padOn = false; padLast = -1; pad.classList.remove('touching'); pad.style.setProperty('--fill', '0%'); stop(); };
  for (const ev of ['pointerup', 'pointercancel', 'pointerleave']) pad.addEventListener(ev, padEnd);
}
$('stop').onpointerdown = stop;   // react on press, not on release
$('stop').onclick = e => { if (e.detail === 0) stop(); }; // keyboard activation
addEventListener('keydown', e => {
  if ((!$('hello').hidden || !$('editor').hidden) && e.key !== 'Escape') return;
  if (e.key === 'Escape') { e.preventDefault(); if (!e.repeat) stop(); return; }
  if (e.repeat || e.ctrlKey || e.altKey || e.metaKey || e.target.matches('select, input[type=text], input[type=number]') || locked) return;
  if (/^[0-9]$/.test(e.key)) e.key === '0' ? stop() : send('level', { v: +e.key });
});

$('limit').onchange = e => send('limit', { v: +e.target.value });
$('loop').onchange = e => send('loop', { v: e.target.checked });
$('reload').onclick = () => send('reload');
$('folder').onclick = () => send('folder');
$('channel').onchange = e => {
  const v = +e.target.value;
  $('ask2').hidden = v === 1;
  if (v === 1) { send('channel', { v }); return; }
  // Anything that can reach function 2 needs a yes first.
  wanted = v; e.target.value = channel;
  $('ask-what').textContent = v === 0 ? t('「全体」にすると、機能2も動きます。') : '';
  $('no2').focus();
};
$('no2').onclick = () => { $('ask2').hidden = true; };
$('yes2').onclick = () => { $('ask2').hidden = true; send('channel', { v: wanted }); };

$('use-pass').onchange = e => { $('pass-row').hidden = !e.target.checked; if (e.target.checked) $('pass').focus(); };
$('pass').oninput = () => $('pass').setCustomValidity('');
const askShare = open => { $('s-ask').hidden = !open; $('share-row').hidden = open; };
$('s-no').onclick = () => askShare(false);
$('share').onclick = $('s-yes').onclick = e => {
  const password = $('use-pass').checked ? $('pass').value : null;
  if (password !== null && password.length < 4) { $('pass').setCustomValidity(t('4文字以上にしてください')); $('pass').reportValidity(); return; }
  if (e.currentTarget === $('share')) { askShare(true); $('s-ask').scrollIntoView({ block: 'nearest' }); $('s-no').focus({ preventScroll: true }); return; } // a yes first
  askShare(false);
  send('share', { agreed: true, minutes: +$('minutes').value, cap: +$('cap').value, modes: $('modes').checked, parts: $('parts-ok').checked, auto: $('auto-ok').checked, edit: $('auto-ok').checked && $('edit-ok').checked, guests: +$('guests').value, password });
};
const askLock = open => { $('lock-ask').hidden = !open; $('lock-ok').checked = false; $('lock-go').disabled = true; };
$('lock-open').onclick = () => { askLock(true); $('lock-ask').scrollIntoView({ block: 'nearest' }); };
$('lock-no').onclick = () => askLock(false);
$('lock-ok').onchange = e => { $('lock-go').disabled = !e.target.checked; };
$('lock-go').onclick = () => { send('lock', { minutes: +$('lock-min').value, agreed: $('lock-ok').checked }); askLock(false); };
document.querySelectorAll('[data-unshare]').forEach(b => { b.onclick = () => send('unshare'); });
$('cap-now').onchange = $('modes-now').onchange = $('parts-now').onchange = $('auto-now').onchange = $('edit-now').onchange = () => send('rules', { cap: +$('cap-now').value, modes: $('modes-now').checked, parts: $('parts-now').checked, auto: $('auto-now').checked, edit: $('auto-now').checked && $('edit-now').checked });
$('auto-ok').onchange = $('edit-ok').onchange = () => { $('edit-row').hidden = !$('auto-ok').checked; $('edit-warn').hidden = !($('auto-ok').checked && $('edit-ok').checked); };
$('y-scan').onclick = () => send($('y-scan').dataset.on ? 'scanstop' : 'scan');
$('y-back').onclick = () => send('lovespouse');
$('extras').onchange = e => {
  if (!e.target.checked) { $('y-ask').hidden = true; own('extras', { v: false }); return; }
  e.target.checked = false; $('y-ask').hidden = false; $('y-no').focus(); // a yes first
};
$('y-no').onclick = () => { $('y-ask').hidden = true; };
$('y-yes').onclick = () => { $('y-ask').hidden = true; own('extras', { v: true }); };
$('resume').onclick = () => send('resume');
$('copy').onclick = () => send('copy');

$('settings').onclick = () => pick($('t-set'));
$('d-open').onclick = () => { $('d-ask').hidden = false; $('d-ask').scrollIntoView({ block: 'nearest' }); };
$('d-no').onclick = () => { $('d-ask').hidden = true; };
$('d-reset').onclick = () => send('safetyreset');
$('slop').onclick = () => send('slop');
$('d-end').onclick = () => send('dev', { v: false });
/** Calls done only after the button was held for 5 seconds without a break. Letting go starts over. */
function hold(b, done) {
  const HOLD = 5000, fill = b.querySelector('i'), text = b.querySelector('span');
  let since = 0, timer = 0;
  const end = () => { clearInterval(timer); timer = 0; fill.style.width = 0; text.textContent = t('長押しで解放'); b.classList.remove('held'); };
  const begin = () => {
    if (timer) return;
    since = performance.now(); b.classList.add('held');
    const tick = () => {
      const held = performance.now() - since;
      if (held >= HOLD) { end(); done(); return; }
      fill.style.width = held / HOLD * 100 + '%'; text.textContent = t('あと{n}秒', { n: Math.ceil((HOLD - held) / 1000) });
    };
    timer = setInterval(tick, 50); tick();
  };
  b.onpointerdown = e => { if (e.button === 0) begin(); };
  // Android WebView fires its long-press gesture (contextmenu + pointercancel) ~0.5s in, which would abort the hold; suppress it.
  b.addEventListener('touchstart', e => e.preventDefault(), { passive: false });
  b.oncontextmenu = e => { e.preventDefault(); };
  for (const e of ['pointerup', 'pointerleave', 'pointercancel', 'blur']) b.addEventListener(e, end);
  b.onkeydown = e => { if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); begin(); } else end(); };
  b.onkeyup = end;
  addEventListener('blur', end);
}
hold($('d-hold'), () => { $('d-ask').hidden = true; send('dev', { v: true }); });
hold($('e-hold'), () => { $('e-ask').hidden = true; own('electric', { v: true }); });
$('electric').onchange = e => {
  if (!e.target.checked) { $('e-ask').hidden = true; own('electric', { v: false }); return; }
  e.target.checked = false; $('e-ask').hidden = false; $('e-ask').scrollIntoView({ block: 'nearest' }); $('e-no').focus({ preventScroll: true });
};
$('e-no').onclick = () => { $('e-ask').hidden = true; };
$('serial-go').onclick = () => {
  const ok = /^\d{7}$/.test($('serial').value.trim());
  $('serial-error').hidden = ok; $('serial-error').textContent = t('7桁の数字を入力してください。');
  if (ok) own('serial', { v: $('serial').value.trim() });
};
$('serial').onkeydown = e => { if (e.key === 'Enter') $('serial-go').click(); };
let serial = null;

/** Replaces the numbers a menu offers, keeping the choice when it still exists. */
function choices(select, values, text) {
  const shape = values.join();
  if (select.dataset.shape === shape) return;
  const was = +select.value; select.dataset.shape = shape;
  select.replaceChildren(...values.map(v => new Option(text(v), v)));
  select.value = values.includes(was) ? was : values.at(-1);
}
const span = n => n % 60 ? t('{n}分', { n }) : t('{n}時間', { n: n / 60 });
const upTo = (list, max) => [...new Set([...list.filter(n => n < max), max])];

let ruleShape = '';
function safety(s) {
  const now = Object.fromEntries(s.rules.map(r => [r.id, r]));
  $('settings').textContent = s.developer ? t('設定（開発者）') : t('設定');
  $('d-off').hidden = s.developer; $('d-on').hidden = !s.developer;
  // Unchanged limits keep the menus exactly as they are in the page.
  const changed = id => now[id].value !== now[id].normal;
  if (changed('lockMax') || $('lock-min').dataset.shape) choices($('lock-min'), upTo([3, 5, 10, 20, 30], now.lockMax.value), span);
  if (changed('shareMax') || $('minutes').dataset.shape) choices($('minutes'), changed('shareMax') ? upTo([15, 30, 60, 180], now.shareMax.value) : [15, 30, 60, 180], span);
  if (changed('guests') || $('guests').dataset.shape) choices($('guests'), Array.from({ length: now.guests.value }, (_, i) => i + 1), n => t('{n}人', { n }));
  $('lock-dev').hidden = !changed('guestLost');
  $('lock-dev').textContent = t('保護の値を変更中です。相手の通信が切れても、最大{n}秒動き続けます。', { n: now.guestLost.value });
  if (!ruleShape) {
    ruleShape = 'made';
    $('d-rules').replaceChildren(...s.rules.map(r => {
      const row = document.createElement('label'), name = document.createElement('span'), note = document.createElement('small'), box = document.createElement('span'), input = document.createElement('input');
      row.className = 'field rule'; row.dataset.rule = r.id; name.textContent = t(r.label);
      if (r.max === 1) { input.type = 'checkbox'; input.onchange = () => send('safety', { id: r.id, v: +input.checked }); }
      else {
        note.textContent = [t('初期値 {n}', { n: r.normal }), r.zero ? t(r.zero) : ''].filter(Boolean).join(list(['', '']));
        name.append(note);
        input.type = 'number'; input.min = r.min; input.max = r.max; input.step = 1;
        input.onchange = () => { const v = Math.round(+input.value); send('safety', { id: r.id, v: input.value === '' ? r.normal : Math.max(r.min, Math.min(r.max, v)) }); input.blur(); };
        input.onkeydown = e => { if (e.key === 'Enter') input.blur(); };
      }
      box.append(input, r.unit ? t(r.unit) : ''); row.append(name, box);
      return row;
    }));
  }
  for (const r of s.rules) {
    const row = $('d-rules').querySelector(`[data-rule=${r.id}]`), input = row.querySelector('input');
    row.classList.toggle('changed', r.value !== r.normal);
    if (r.max === 1) input.checked = r.value === 1; else if (document.activeElement !== input) input.value = r.value;
  }
}

const MARK = { ok: '✓', warn: '!', bad: '✕' };
let agreed = null, checked = false;
/** The first start and the "PC check & disclaimer" button share this page. */
function hello(open) {
  $('hello').hidden = !open; $('app').hidden = open;
  $('agree-row').hidden = $('decline').hidden = $('agree').hidden = agreed; $('hello-close').hidden = !agreed;
  if (open && !checked) check();
}
function check() {
  checked = true; $('recheck').disabled = true; $('check-sum').textContent = '';
  const li = document.createElement('li'), text = document.createElement('span');
  text.textContent = t('確認しています…'); li.append(text); $('checks').replaceChildren(li);
  send('check');
}
function showCheck(items) {
  $('recheck').disabled = false;
  $('checks').replaceChildren(...items.map(x => {
    const li = document.createElement('li'), mark = document.createElement('i'), name = document.createElement('b'), text = document.createElement('span');
    mark.textContent = MARK[x.state]; mark.className = x.state + '-mark'; mark.setAttribute('aria-hidden', 'true');
    name.textContent = t(x.name); text.textContent = t(x.text, x.values);
    li.append(mark, name, text);
    return li;
  }));
  $('check-sum').textContent = items.some(x => x.state === 'bad') ? t('問題が見つかりました。このままでも始められますが、玩具は動かないかもしれません。')
    : items.every(x => x.state === 'ok') ? t('この端末で使えます。玩具が反応するかどうかは、実際に動かして確かめてください。') : '';
}
$('recheck').onclick = check;
$('licenses').ontoggle = async () => { const box = $('licenses').lastChild; box.textContent ||= await (await fetch('licenses.txt')).text(); };
$('about').onclick = () => { checked = false; hello(true); };
$('hello-close').onclick = () => hello(false);
$('agree-ok').onchange = e => { $('agree').disabled = !e.target.checked; };
$('agree').onclick = () => send('agree');
$('decline').onclick = () => send('quit');

function row(text, sub, click) {
  const li = document.createElement('li'), b = document.createElement('button'), name = document.createElement('b'), small = document.createElement('span');
  name.textContent = text; small.textContent = sub; b.append(name, small); b.onclick = click; li.append(b);
  return li;
}

const auto = automation(send, { patterns: () => patterns, open: id => { choose(id); pick($('t-toy')); } });
function choose(id) {
  which = id; serial = null; $('y-ask').hidden = $('e-ask').hidden = true;
  if (last) state(last);
}
$('y-which').onchange = e => choose(e.target.value);
let sliding = 0;
$('y-level').oninput = e => { sliding = performance.now() + 500; slide(+e.target.value); own('level', { v: +e.target.value }); };
function slide(v) { $('y-level').value = v; $('y-level-n').textContent = v; $('y-level').style.setProperty('--fill', `calc(13px + (100% - 26px) * ${v / 10})`); }

for (const id of ['touch', 'self']) $('v-' + id).onchange = e => send('vrchat', { v: { [id]: e.target.checked } });
$('v-on').onchange = e => {
  if (!e.target.checked) { $('v-ask').hidden = true; send('vrchat', { v: { enabled: false } }); return; }
  e.target.checked = false; $('v-ask').hidden = false; $('v-ask').scrollIntoView({ block: 'nearest' }); $('v-no').focus({ preventScroll: true }); // a yes first
};
$('v-no').onclick = () => { $('v-ask').hidden = true; };
$('v-yes').onclick = () => { $('v-ask').hidden = true; send('vrchat', { agreed: true, v: { enabled: true } }); };
$('v-plain').onchange = e => send('vrchat', { v: { plain: e.target.value === '1' } });
$('v-resume').onclick = () => send('vrchatresume');
const ZONES = { socket: t('ソケット'), plug: t('プラグ'), touch: t('タッチ') };
let vrShape = '';
/** The link to VRChat: what it hears, and which device answers to which part of the avatar. */
function vrchat(v, s) {
  const on = v.phase !== 'off', set = v.settings;
  $('v-on').checked = on; $('v-more').hidden = !on; $('v-resume').hidden = !v.paused;
  $('v-touch').checked = set.touch; $('v-self').checked = set.self; $('v-plain').value = +set.plain;
  $('v-error').hidden = !v.error && !v.disabled; $('v-error').textContent = v.error ?? t('このアバターは、VRCFuryの設定で触覚（Haptics）がオフです。');
  $('v-state').textContent = v.paused ? t('停止中です。「VRChatを再開」を押すまで動きません。') : v.phase === 'waiting' ? t('VRChatを待っています…')
    : v.phase === 'found' ? t('VRChatが見つかりました。アバターからの通信を待っています…')
    : v.phase === 'live' ? (v.zones.length ? t('受信中。SPSの部位：{n}か所', { n: v.zones.length }) : t('受信中。このアバターには、まだSPSが見つかりません。')) : '';
  const devices = [{ id: 'main', name: t('メイン') + ' (' + (s.toy.brand === 'lovespouse' ? 'Love Spouse' : s.toy.name) + ')', toy: s.toy }, ...s.rack.units.filter(u => !u.sensor)];
  const shape = JSON.stringify([v.zones, set.rules, devices.map(d => [d.id, d.name, d.toy.parts.some(p => p.id === 'site')])]);
  if (shape === vrShape) return;
  vrShape = shape;
  $('v-rules').replaceChildren(...devices.map(d => {
    const r = { zone: '', react: 'depth', low: 1, high: 10, ...set.rules[d.id] }, box = document.createElement('div'); box.className = 'group';
    const field = (text, options, key, number) => {
      const l = document.createElement('label'), m = document.createElement('select'); l.className = 'field'; l.append(text, m);
      for (const [value, name] of options) m.add(new Option(name, value));
      if (![...m.options].some(o => o.value === String(r[key]))) m.add(new Option(String(r[key]).replace(/^\w+\//, '') + ' ' + t('（ありません）'), r[key]));
      m.value = r[key]; m.onchange = () => { r[key] = number ? +m.value : m.value; send('vrchatrule', { id: d.id, v: r }); };
      box.append(l);
    };
    field(d.name, [['', t('反応しない')], ['*', t('すべての部位')], ...Object.entries(ZONES).map(([k, n]) => [k, t('すべての{kind}', { kind: n })]), ...v.zones.map(z => [z.id, ZONES[z.kind] + '：' + z.name])], 'zone');
    if (r.zone) {
      field(t('反応のしかた'), [['depth', t('深さ')], ['move', t('動き')], ...(d.toy.parts.some(p => p.id === 'site') || r.react === 'site' ? [['site', t('深さに合わせた位置')]] : [])], 'react');
      const steps = Array.from({ length: 11 }, (_, n) => [n, n]);
      field(r.react === 'site' ? t('浅いときの位置') : t('弱いときの強さ'), steps, 'low', true); field(r.react === 'site' ? t('深いときの位置') : t('いちばん強いときの強さ'), steps, 'high', true);
      if (r.react === 'site') { const p = document.createElement('p'); p.className = 'hint'; p.style.padding = '4px 12px 10px'; p.textContent = t('「玩具」タブで「振動以外の機能を使う」をオンにすると動きます。端から端まで約1.5秒かけて動くので、速い動きには遅れます。'); box.append(p); }
    }
    return box;
  }));
}

/** What depends on the kind of the main toy, outside the toy tab. */
function kind(y) {
  const other = y.brand !== 'lovespouse';
  document.querySelectorAll('[data-lovespouse]').forEach(e => { e.hidden = other; });
  document.querySelectorAll('[data-other]').forEach(e => { e.hidden = !other; });
  $('imitated').hidden = !other;
  $('t-toy').classList.toggle('live', y.phase === 'ready');
}

/** The toy tab. */
function toy(y, unit) {
  const other = y.brand !== 'lovespouse', ready = y.phase === 'ready';
  $('y-name').textContent = unit ? unit.name : other ? y.name : 'Love Spouse';
  $('y-name').classList.toggle('ok', ready);
  $('y-info').textContent = unit && y.phase === 'off' ? t('つながっていません') : !other ? t('接続の操作はいりません。今までどおり使えます。')
    : y.phase === 'connecting' ? t('接続しています…') : y.phase === 'lost' ? t('接続が切れました。つなぎ直しています…')
    : y.battery >= 0 ? t('接続中　電池 {n}%', { n: y.battery }) : t('接続中');
  $('y-error').hidden = !y.message; $('y-error').textContent = y.message ?? '';
  $('y-back').hidden = !other || !!unit; $('y-find').hidden = !!unit || other && y.phase !== 'lost';
  $('y-level-row').hidden = !unit || !ready || !y.parts.some(p => p.main);
  if (unit && performance.now() > sliding && +$('y-level').value !== unit.level) slide(unit.level);
  $('y-scan').textContent = y.scanning ? t('さがすのをやめる') : t('さがす');
  $('y-scan').dataset.on = y.scanning ? '1' : '';
  const names = JSON.stringify([y.found, y.scanning]);
  if (names !== found) {
    found = names;
    $('y-found').replaceChildren(...y.found.map(f => row(f.name, f.brand, () => send('connect', { v: f.id }))));
    $('y-found').parentElement.hidden = !y.found.length;
  }
  const home = !other && !unit; // never connected, and never says what it has
  $('y-on').hidden = !ready && !home; $('y-home').hidden = !home;
  if (!ready && !home) { $('y-ask').hidden = $('e-ask').hidden = true; return; }
  $('extras').checked = y.extras; $('extras').closest('.group').hidden = y.parts.every(p => p.vibe || p.electric);
  $('y-parts').hidden = !parts.show(y.parts, p => p.electric ? y.electric : p.vibe || y.extras);
  const numbered = !y.serial || y.serial === 'ok';
  $('y-serial').hidden = $('serial-row').hidden = numbered; $('serial-go').disabled = y.serial === 'wait';
  if (serial !== y.serial) { serial = y.serial; $('serial-error').hidden = serial !== 'no'; $('serial-error').textContent = t('番号が違います。本体の表示を確かめてください。'); }
  $('e-group').hidden = !numbered || !y.parts.some(p => p.electric); $('electric').checked = y.electric;
  if (y.electric || $('e-group').hidden) $('e-ask').hidden = true;
  $('y-wave').hidden = !y.parts.some(p => p.id === 'wave');
  $('y-mains').hidden = $('y-parts').hidden || !y.parts.some(p => p.vibe);
  $('y-stroke').hidden = !y.parts.some(p => p.id === 'stroke');
  $('y-guess').hidden = y.known;
  if (!y.more.length) $('y-guess').textContent = t('この機種の情報がないため、機能は推測です。');
  else $('y-guess').textContent = t('この機種の情報がないため、機能は推測です。動かない機能や足りない機能は、下で追加して試してください。');
  const extra = JSON.stringify(y.more);
  if (extra !== more) {
    more = extra;
    $('y-more').closest('details').hidden = !y.more.length;
    $('y-more').replaceChildren(...y.more.map(m => {
      const l = document.createElement('label'), c = document.createElement('input');
      l.className = 'field'; c.type = 'checkbox'; c.checked = m.on; c.onchange = () => own('custom', { id: m.id, v: c.checked });
      l.append(m.no ? t('モーター{n}', { n: m.no }) : t(m.label) + (/^v\d$/.test(m.id) ? ' ' + m.id[1] : ''), c);
      return l;
    }));
  }
}

const WHO = { local: '', vrchat: t('VRChatで操作中'), api: t('ほかのアプリが操作しています') };

function state(s) {
  document.documentElement.classList.toggle('clear', s.clear);
  if (agreed !== s.agreed) { agreed = s.agreed; hello(!agreed); }
  const y = s.toy; s.parts = y.parts; safety(s.safety); last = s;
  const units = s.rack.units.filter(u => !u.sensor);
  if (which !== 'main' && !units.some(u => u.id === which)) { which = 'main'; serial = null; $('y-ask').hidden = $('e-ask').hidden = true; }
  const menu = JSON.stringify([y.name, units.map(u => [u.id, u.name])]);
  if ($('y-which').dataset.shape !== menu) {
    $('y-which').dataset.shape = menu;
    $('y-which').replaceChildren(new Option(t('メイン') + ' (' + (y.brand === 'lovespouse' ? 'Love Spouse' : y.name) + ')', 'main'), ...units.map(u => new Option(u.name, u.id)));
  }
  $('y-which').value = which; $('y-which-row').hidden = !units.length;
  const unit = units.find(u => u.id === which);
  kind(y); toy(unit ? unit.toy : y, unit); vrchat(s.vrchat, s); auto.state({ ...s, vrchat: s.vrchat.phase === 'off' ? null : s.vrchat.senses });
  const other = y.brand !== 'lovespouse', shock = y.parts.some(p => p.electric && p.main),
    asleep = y.phase === 'ready' && (shock ? !y.electric : !y.extras && !y.parts.some(p => p.vibe));
  showNow(s, patterns, scope, s.source === 'remote' || s.share.by ? t('{name}さんが操作中', { name: s.share.by ?? t('共有相手') }) : s.source.startsWith('auto:') ? t('自動化で操作中') : WHO[s.source] ?? '');
  level.limit(s.limit);
  level.follow(s.pattern || s.kind === 'mode' ? 0 : s.value);
  $('limit').value = s.limit; $('loop').checked = s.loop;
  if (channel !== s.channel) { channel = s.channel; $('channel').value = channel; }
  $('shock').hidden = channel === 1 || other;
  const r = s.share;
  if (locked !== r.locked > 0) {
    locked = r.locked > 0; $('stop').disabled = locked;
    document.querySelector('.side').inert = document.querySelector('#level').inert = document.querySelector('.limit').inert = document.querySelector('#pad').inert = locked;
    document.documentElement.classList.toggle('locked', locked);
    $('stop').lastChild.hidden = locked;
    $('stop').firstChild.textContent = locked ? t('ロック中') : t('停止');
  }
  $('notice').hidden = !s.error && !locked && !asleep;
  $('notice').textContent = [locked ? t('停止ロック中　残り {time}　止めるときは玩具の電源を切ってください', { time: clock(r.locked * 1000) }) : '', s.error ?? '', asleep && shock ? t('電気刺激器です。「玩具」で警告を読んで解放するまで、出力されません') : asleep ? t('この玩具に振動はありません。「玩具」で「振動以外の機能を使う」をオンにすると動きます') : ''].filter(Boolean).join('　');

  const on = r.phase === 'ready', wait = r.phase === 'starting';
  $('s-off').hidden = on || wait; $('s-wait').hidden = !wait; $('s-on').hidden = !on;
  if (wait) {
    if ($('s-msg').textContent !== r.message) $('s-msg').textContent = r.message;
    $('s-bar').value = r.percent; $('s-fill').style.width = `${r.percent}%`;
  } else $('s-fill').style.width = 0;
  $('s-error').hidden = r.phase !== 'error'; $('s-error').textContent = r.message ?? '';
  $('s-dl').hidden = !s.download;
  $('t-share').classList.toggle('live', on && r.connected);
  if (on) {
    $('s-status').textContent = r.paused ? t('相手の操作を止めています') : r.connected ? t('{n}人が接続しています', { n: r.names.length }) : t('相手を待っています');
    $('s-names').textContent = list(r.names.map(name => name === r.by ? t('{name}（操作中）', { name }) : name)); $('s-names').hidden = !r.names.length;
    $('s-status').classList.toggle('ok', r.connected && !r.paused);
    const now = [r.cap, r.modes, r.parts, r.auto, r.edit].join();
    $('edit-now-row').hidden = !r.auto; $('edit-now-warn').hidden = !r.edit;
    if (rules !== now) { rules = now; $('auto-now').checked = r.auto; $('edit-now').checked = r.edit; $('parts-now').checked = r.parts; $('cap-now').value = r.cap; $('modes-now').checked = r.modes; }
    $('s-rule').textContent = !r.modes ? t('変更はすぐ相手に反映されます。')
      : other ? t('リズムには強さの上限が効きません。')
      : channel === 1 ? t('リズムには強さの上限が効きません。動くのは機能1だけです。')
      : t('リズムには強さの上限が効きません。機能2も動く設定です。玩具によっては電気刺激が出ます。');
    $('s-rule').classList.toggle('warn', r.modes && channel !== 1 && !other);
    if ($('s-url').textContent !== r.url) $('s-url').textContent = r.url;
    $('s-left').textContent = clock(Math.max(10, r.left) * 1000);
    $('resume').hidden = !r.paused;
    $('s-who').textContent = r.password ? t('操作にはパスワードが必要です。相手に伝えてください。接続は{n}人までです。', { n: r.max }) : t('このURLを知っている人は誰でも操作できます。接続は{n}人までです。', { n: r.max });
    const can = r.connected && !r.paused;
    $('lock-open').disabled = !can; $('lock-why').hidden = can;
    $('lock-why').textContent = r.paused ? t('相手の操作を再開すると使えます。') : t('相手が接続すると使えます。');
    if (!can && !$('lock-ask').hidden) askLock(false);
  }
}

chrome.webview.addEventListener('message', ({ data }) => {
  if (data.type === 'state') state(data);
  else if (data.type === 'live') auto.live(data);
  else if (data.type === 'programs') auto.programs(data.list);
  else if (data.type === 'saved') auto.saved(data.ok);
  else if (data.type === 'check') showCheck(data.items);
  else if (data.type === 'patterns') {
    patterns = data.list; $('empty').hidden = patterns.length > 0;
    // Press an active pattern again to stop it.
    fillPatterns($('patterns'), patterns, v => last && last.pattern === v ? stop() : send('pattern', { v }));
  } else if (data.type === 'copied') {
    $('copy').textContent = data.ok ? t('コピーしました') : t('コピーできませんでした。上のURLを選択してください');
    setTimeout(() => { $('copy').textContent = t('URLをコピー'); }, 2000);
  }
});
send('ready');
