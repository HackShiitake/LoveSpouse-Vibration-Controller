import { $, Scope, Level, fillPatterns, fillPads, showNow, tabs, clock } from './common.js';
import { t, list, languageMenu } from './i18n.js';

const token = location.hash.slice(1);
const client = sessionStorage.id ??= [...crypto.getRandomValues(new Uint8Array(12))].map(b => b.toString(16).padStart(2, '0')).join('');
const END = {
  401: ['このリンクは使えません', '相手に新しいリンクを作ってもらってください。'],
  409: ['接続できる人数がいっぱいです', '誰かが抜けるまで、少し待ってからもう一度つないでください。'],
  410: ['リンクの有効期限が切れました', '相手に新しいリンクを作ってもらってください。'],
};
let patterns = [], scope, level, live = false, next = null, busy = false, misses = 0, modes, pick, sentAt = 0, seq = 0;

async function call(q) {
  const r = await fetch('/r', {
    method: 'POST', body: JSON.stringify({ client, ...q }), signal: AbortSignal.timeout(6000),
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
  live = false;
  const [title, text] = END[status] ?? ['つながりません', '相手が共有を終了したか、通信が途切れています。'];
  $('app').hidden = true; $('gate').hidden = false;
  $('g-title').textContent = t(title); $('g-text').textContent = t(text);
  $('join').textContent = t('もう一度つなぐ'); $('join').disabled = false; $('join').hidden = status === 401 || status === 410;
}

/** One request at a time. While one is in flight only the newest command is kept. */
async function pump() {
  if (busy || !live) return;
  busy = true;
  const q = next ?? { a: 'poll' }, mine = seq; next = null; sentAt = performance.now();
  try {
    const s = await call(q);
    misses = 0;
    if (live && mine === seq) show(s);
  } catch (e) {
    if (e.status in END) end(e.status, e.body);
    else if (++misses >= 4) end(0);
    else {
      $('notice').hidden = false; $('notice').textContent = t('通信が不安定です');
      if (q.a === 'stop' && !next) next = q; // a stop is always retried
    }
  }
  busy = false;
  if (next) setTimeout(pump, misses ? 300 : 0);
}
function send(a, v) {
  if (next?.a === 'stop' && a === 'poll') return;
  seq++; next = { a, v }; pump();
}

function show(s) {
  if (s.patterns) { patterns = s.patterns; fillPatterns($('patterns'), patterns, v => send('pattern', v)); }
  if (modes !== s.modes) {
    // The host can allow or forbid rhythms at any time.
    if (modes !== undefined && !s.patterns) next ??= { a: 'list' };
    modes = s.modes; $('t-mode').hidden = !modes;
    if (!modes) pick($('t-pattern'));
  }
  $('notice').hidden = !s.paused; $('notice').textContent = t('相手が操作を止めました。再開されるまでお待ちください');
  const active = s.kind !== 'off' || s.pattern;
  const who = !active ? '' : s.by === null ? t('相手が操作中') : t(s.by === s.me ? 'あなた（{name}）が操作中' : '{name}さんが操作中', { name: s.by });
  showNow(s, patterns, scope, who);
  $('names').textContent = t('残り {time}', { time: clock(Math.max(10, s.left) * 1000) }) + '・' + list(s.names.map(name => name === s.me ? t('{name}（あなた）', { name }) : name));
  $('lockbar').hidden = !s.locked; $('lock-left').textContent = t('残り {time}', { time: clock(s.locked * 1000) });
  level.limit(s.cap); level.follow(s.pattern || s.kind === 'mode' ? 0 : s.value);
  $('level').querySelector('input').disabled = s.paused;
  document.querySelectorAll('.side .pads button, .side .list button').forEach(b => { b.disabled = s.paused; });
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
      fillPads($('pads'), v => send('mode', v));
      $('t-mode').hidden = !s.modes;
      pick = tabs($('tabs'));
      const stop = () => { level.reset(); send('stop'); };
      $('unlock').onclick = () => send('unlock');
      $('stop').onpointerdown = stop;
      $('stop').onclick = e => { if (e.detail === 0) stop(); };
      addEventListener('keydown', e => { if (e.key === 'Escape' && !e.repeat) stop(); });
      setInterval(() => { if (live && performance.now() - sentAt > 1200) pump(); }, 300);
    }
    live = true; misses = 0; next = null; seq = 0;
    show(s);
  } catch (e) { end(e.status, e.body); }
};
try { $('name').value = localStorage.name ?? ''; } catch { /* private window */ }
$('name').onkeydown = $('pass').onkeydown = e => { if (e.key === 'Enter') $('join').click(); };
languageMenu($('lang'), v => { try { localStorage.lang = v; } catch { /* private window */ } location.reload(); });
if (!token) end(401);
