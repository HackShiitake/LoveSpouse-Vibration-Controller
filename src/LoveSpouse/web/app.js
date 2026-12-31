import { $, Scope, Level, fillPatterns, fillPads, showNow, tabs, clock } from './common.js';
import { t, list, languageMenu } from './i18n.js';

const send = (a, rest) => chrome.webview.postMessage({ a, ...rest });
const scope = new Scope($('scope'));
const level = new Level($('level'), v => send('level', { v }));
let wanted = 1, patterns = [], channel = 1, rules = '';

tabs($('tabs'));
for (const id of ['lang', 'lang-first']) languageMenu($(id), v => send('lang', { v }));
fillPads($('pads'), v => send('mode', { v }));
for (const id of ['limit', 'cap', 'cap-now']) for (let n = 1; n <= 10; n++) $(id).add(new Option(n, n));
$('limit').value = 10; $('cap').value = 7;
for (let n = 1; n <= 10; n++) $('guests').add(new Option(t('{n}人', { n }), n));
$('guests').value = 5;

let locked = false;
const stop = () => { if (locked) return; level.reset(); send('stop'); };
$('stop').onpointerdown = stop;   // react on press, not on release
$('stop').onclick = e => { if (e.detail === 0) stop(); }; // keyboard activation
addEventListener('keydown', e => {
  if (!$('hello').hidden && e.key !== 'Escape') return;
  if (e.key === 'Escape') { e.preventDefault(); if (!e.repeat) stop(); return; }
  if (e.repeat || e.ctrlKey || e.altKey || e.metaKey || e.target.matches('select, input[type=text]') || locked) return;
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
$('share').onclick = () => {
  const password = $('use-pass').checked ? $('pass').value : null;
  if (password !== null && password.length < 4) { $('pass').setCustomValidity(t('4文字以上にしてください')); $('pass').reportValidity(); return; }
  send('share', { minutes: +$('minutes').value, cap: +$('cap').value, modes: $('modes').checked, guests: +$('guests').value, password });
};
const askLock = open => { $('lock-ask').hidden = !open; $('lock-ok').checked = false; $('lock-go').disabled = true; };
$('lock-open').onclick = () => { askLock(true); $('lock-ask').scrollIntoView({ block: 'nearest' }); };
$('lock-no').onclick = () => askLock(false);
$('lock-ok').onchange = e => { $('lock-go').disabled = !e.target.checked; };
$('lock-go').onclick = () => { send('lock', { minutes: +$('lock-min').value, agreed: $('lock-ok').checked }); askLock(false); };
document.querySelectorAll('[data-unshare]').forEach(b => { b.onclick = () => send('unshare'); });
$('cap-now').onchange = $('modes-now').onchange = () => send('rules', { cap: +$('cap-now').value, modes: $('modes-now').checked });
$('resume').onclick = () => send('resume');
$('copy').onclick = () => send('copy');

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
    : items.every(x => x.state === 'ok') ? t('このPCで使えます。玩具が反応するかどうかは、実際に動かして確かめてください。') : '';
}
$('recheck').onclick = check;
$('about').onclick = () => { checked = false; hello(true); };
$('hello-close').onclick = () => hello(false);
$('agree-ok').onchange = e => { $('agree').disabled = !e.target.checked; };
$('agree').onclick = () => send('agree');
$('decline').onclick = () => send('quit');

const WHO = { local: '', api: t('ほかのアプリが操作しています') };

function state(s) {
  document.documentElement.classList.toggle('clear', s.clear);
  if (agreed !== s.agreed) { agreed = s.agreed; hello(!agreed); }
  showNow(s, patterns, scope, s.source === 'remote' ? t('{name}さんが操作中', { name: s.share.by ?? t('共有相手') }) : WHO[s.source] ?? '');
  level.limit(s.limit);
  level.follow(s.pattern || s.kind === 'mode' ? 0 : s.value);
  $('limit').value = s.limit; $('loop').checked = s.loop;
  if (channel !== s.channel) { channel = s.channel; $('channel').value = channel; }
  $('shock').hidden = channel === 1;
  const r = s.share;
  if (locked !== r.locked > 0) {
    locked = r.locked > 0; $('stop').disabled = locked;
    document.querySelector('.side').inert = document.querySelector('#level').inert = document.querySelector('.limit').inert = locked;
    document.documentElement.classList.toggle('locked', locked);
    $('stop').lastChild.hidden = locked;
    $('stop').firstChild.textContent = locked ? t('ロック中') : t('停止');
  }
  $('notice').hidden = !s.error && !locked;
  $('notice').textContent = [locked ? t('停止ロック中　残り {time}　止めるときは玩具の電源を切ってください', { time: clock(r.locked * 1000) }) : '', s.error ?? ''].filter(Boolean).join('　');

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
    if (rules !== r.cap + '/' + r.modes) { rules = r.cap + '/' + r.modes; $('cap-now').value = r.cap; $('modes-now').checked = r.modes; }
    $('s-rule').textContent = !r.modes ? t('変更はすぐ相手に反映されます。')
      : channel === 1 ? t('リズムには強さの上限が効きません。動くのは機能1だけです。')
      : t('リズムには強さの上限が効きません。機能2も動く設定です。玩具によっては電気刺激が出ます。');
    $('s-rule').classList.toggle('warn', r.modes && channel !== 1);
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
  else if (data.type === 'check') showCheck(data.items);
  else if (data.type === 'patterns') {
    patterns = data.list; $('empty').hidden = patterns.length > 0;
    fillPatterns($('patterns'), patterns, v => send('pattern', { v }));
  } else if (data.type === 'copied') {
    $('copy').textContent = data.ok ? t('コピーしました') : t('コピーできませんでした。上のURLを選択してください');
    setTimeout(() => { $('copy').textContent = t('URLをコピー'); }, 2000);
  }
});
send('ready');
