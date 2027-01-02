import { $, Scope, Level, fillPatterns, fillPads, Parts, partsLevel, showNow, tabs, clock } from './common.js';
import { t, list, languageMenu } from './i18n.js';
import { automation } from './auto.js';

const token = location.hash.slice(1);
const client = sessionStorage.id ??= [...crypto.getRandomValues(new Uint8Array(12))].map(b => b.toString(16).padStart(2, '0')).join('');
const END = {
  401: ['このリンクは使えません', '相手に新しいリンクを作ってもらってください。'],
  409: ['接続できる人数がいっぱいです', '誰かが抜けるまで、少し待ってからもう一度つないでください。'],
  410: ['リンクの有効期限が切れました', '相手に新しいリンクを作ってもらってください。'],
};
let patterns = [], scope, level, live = false, next = null, busy = false, misses = 0, modes, pick, sentAt = 0, seq = 0, parts;
/** The device the big slider, rhythms and patterns are for. */
let which = 'main', auto, rev = '', may = false, last = null;
let jobs = []; // about programs: each one counts, in order
const moves = new Map(); // newest value of each single function that is still to be sent

async function call(q) {
  const r = await fetch('/r', {
    method: 'POST', body: JSON.stringify({ client, d: which, rev, ...q }), signal: AbortSignal.timeout(6000),
    headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
  });
  if (!r.ok) throw Object.assign(new Error('http'), { status: r.status, body: await r.json().catch(() => ({})) });
  return r.json();
}

/** Asks for the password without losing what the guest page already shows. */
function askPassword(text) {
  $('g-title').textContent = t('パスワードが必要です'); $('g-text').textContent = text;
  $('pass').hidden = false; $('join').hidden = false; $('join').disabled = false; $('join').textContent = t('つなぐ');
  $('pass').select(); $('pass').focus();
}

function end(status, body) {
  if (status === 403) { askPassword(body.wrong ? t('パスワードが違います。') : t('相手から聞いたパスワードを入れてください。')); return; }
  if (status === 429) { askPassword(t('間違いが続いたため、{n}秒待ってから入れてください。', { n: body.seconds })); return; }
  if (live && status === 409) status = 0; // dropped, not refused
  live = false; auto?.close(); jobs = [];
  const [title, text] = END[status] ?? ['つながりません', '相手が共有を終了したか、通信が途切れています。'];
  $('app').hidden = true; $('gate').hidden = false;
  $('g-title').textContent = t(title); $('g-text').textContent = t(text);
  $('join').textContent = t('もう一度つなぐ'); $('join').disabled = false; $('join').hidden = status === 401 || status === 410;
}

/** One request at a time. While one is in flight only the newest command is kept. */
async function pump() {
  if (busy || !live) return;
  busy = true;
  const move = moves.entries().next().value;
  const job = next?.a === 'stop' ? null : jobs[0];
  const q = job ?? next ?? (move ? { a: 'part', ...move[1] } : { a: 'poll' }), mine = seq;
  if (job) jobs.shift(); else if (next) next = null; else if (move) moves.delete(move[0]); sentAt = performance.now();
  try {
    const s = await call(q);
    misses = 0;
    if (live) automate(s, q);
    // An answer about another device than the one chosen by now is old news.
    if (live && mine === seq && (q.d ?? which) === which) show(s);
  } catch (e) {
    if (e.status in END) end(e.status, e.body);
    else if (++misses >= 4) end(0);
    else {
      $('notice').hidden = false; $('notice').textContent = t('通信が不安定です');
      if (q.a === 'stop' && !next) next = q; // a stop is always retried
      // A late start would be a surprise, but nothing that was edited or ended may get lost.
      if (job && q.a !== 'start' && !(q.a === 'save' && jobs.some(j => j.a === 'save' && j.v.id === q.v.id))) jobs.unshift(q);
    }
  }
  busy = false;
  if (next || moves.size || jobs.length) setTimeout(pump, misses ? 300 : 0);
}
function send(a, v) {
  if (next?.a === 'stop' && a === 'poll') return;
  if (a === 'stop') { moves.clear(); jobs = jobs.filter(j => j.a !== 'start'); }
  seq++; next = { a, v, d: which }; pump();
}
const stop = () => { level.reset(); send('stop'); };
function program(a, rest = {}) {
  if (a === 'stop') { stop(); return; }
  if (a === 'save') jobs = jobs.filter(j => j.a !== 'save' || j.v.id !== rest.v.id); // only the newest version
  jobs.push({ a, ...rest }); pump();
}
function choose(id) { if (which === id) return; which = id; seq++; level.reset(); pump(); }

/** Devices and programs, when the host allows them. */
function automate(s, q) {
  if (s.auto) {
    if (s.programs) { rev = s.rev; auto.programs(s.programs); }
    if (!s.edit) auto.close();
    $('a-edit-row').hidden = $('a-routes').hidden = !s.edit;
    $('a-none').hidden = s.edit || $('a-keys').children.length > 0;
    auto.state({ toy: s.toy, rack: { units: s.units }, auto: s.auto, api: s.api, vrchat: s.vrchat, share: { locked: 0 } });
    auto.live(s.live);
    if (q.a === 'save') auto.saved(s.saved);
  } else { auto.close(); rev = ''; jobs = []; }
  may = !!s.auto; $('t-auto').hidden = !may;
  if (!may && !$('p-auto').hidden) pick($('t-pattern'));
  const units = may ? s.units.filter(u => !u.sensor && u.toy.phase === 'ready') : [], menu = JSON.stringify([s.toy?.name, units.map(u => [u.id, u.name])]);
  $('which-row').hidden = !units.length;
  if ($('which').dataset.shape !== menu) {
    $('which').dataset.shape = menu;
    $('which').replaceChildren(new Option(t('メイン') + ' (' + (s.toy?.name ?? 'Love Spouse') + ')', 'main'), ...units.map(u => new Option(u.name, u.id)));
  }
  if (which !== 'main' && !units.some(u => u.id === which)) choose('main');
  $('which').value = which;
  document.querySelectorAll('#a-keys button').forEach(b => { b.disabled = s.paused; });
  $('g-run').disabled = s.paused;
}
function move(id, v) { if (next?.a === 'stop') return; seq++; moves.set(id, { id, v, d: which }); pump(); }

function show(s) {
  last = s;
  // Press an active pattern again to stop it.
  if (s.patterns) { patterns = s.patterns; fillPatterns($('patterns'), patterns, v => last && last.pattern === v ? stop() : send('pattern', v)); }
  if (modes !== s.modes) {
    // The host can allow or forbid rhythms at any time.
    if (modes !== undefined && !s.patterns) next ??= { a: 'list' };
    modes = s.modes; $('t-mode').hidden = !modes;
    if (!modes) pick($('t-pattern'));
  }
  $('imitated').hidden = !s.other;
  const some = parts.show(s.parts, () => !s.paused);
  if (!some && !$('p-parts').hidden) pick($('t-pattern'));
  $('t-parts').hidden = !some;
  $('notice').hidden = !s.paused && !s.blocked;
  $('notice').textContent = s.paused ? t('相手が操作を止めました。再開されるまでお待ちください') : t('相手が「振動以外の機能」を許可すると操作できます');
  const active = s.kind !== 'off' || s.pattern || partsLevel(s.parts) > 0;
  const who = !active ? '' : s.source.startsWith('auto:') ? t('自動化で操作中') : s.by === null ? t('相手が操作中') : t(s.by === s.me ? 'あなた（{name}）が操作中' : '{name}さんが操作中', { name: s.by });
  showNow(s, patterns, scope, who);
  $('names').textContent = t('残り {time}', { time: clock(Math.max(10, s.left) * 1000) }) + '・' + list(s.names.map(name => name === s.me ? t('{name}（あなた）', { name }) : name));
  $('lockbar').hidden = !s.locked; $('lock-left').textContent = t('残り {time}', { time: clock(s.locked * 1000) });
  level.limit(s.cap); level.follow(s.pattern || s.kind === 'mode' ? 0 : s.value);
  $('level').querySelector('input').disabled = s.paused || s.blocked;
  document.querySelectorAll('#pads button, #patterns button').forEach(b => { b.disabled = s.paused || s.blocked; });
}

$('join').onclick = async () => {
  $('join').disabled = true;
  try {
    const s = await call({ a: 'join', name: $('name').value, password: $('pass').value });
    try { localStorage.name = $('name').value; } catch { /* private window */ }
    $('gate').hidden = true; $('app').hidden = false;
    if (!scope) {
      scope = new Scope($('scope'));
      level = new Level($('level'), v => send('level', v));
      fillPads($('pads'), v => last && last.kind === 'mode' && !last.pattern && last.value === v ? stop() : send('mode', v));
      $('t-mode').hidden = !s.modes;
      parts = new Parts($('parts'), move);
      pick = tabs($('tabs'));
      auto = automation(program, { guest: true, patterns: () => patterns, open: id => { choose(id); pick($(modes ? 't-mode' : 't-pattern')); } });
      $('which').onchange = e => choose(e.target.value);
      $('unlock').onclick = () => send('unlock');
      $('stop').onpointerdown = stop;
      $('stop').onclick = e => { if (e.detail === 0) stop(); };
      addEventListener('keydown', e => { if (e.key === 'Escape' && !e.repeat) stop(); });
      setInterval(() => { if (live && performance.now() - sentAt > (may && !($('editor').hidden && $('p-auto').hidden) ? 400 : 1200)) pump(); }, 300);
    }
    live = true; misses = 0; next = null; seq = 0; moves.clear(); jobs = [];
    automate(s, {});
    show(s);
  } catch (e) { end(e.status, e.body); }
};
try { $('name').value = localStorage.name ?? ''; } catch { /* private window */ }
$('name').onkeydown = $('pass').onkeydown = e => { if (e.key === 'Enter') $('join').click(); };
languageMenu($('lang'), v => { try { localStorage.lang = v; } catch { /* private window */ } location.reload(); });
if (!token) end(401);
