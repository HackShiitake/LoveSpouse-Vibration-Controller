// The Japanese text is the key. i18n.json holds the other languages in the order of LANGS.
export const LANGS = { ja: '日本語', en: 'English', zh: '简体中文', ko: '한국어', es: 'Español', tl: 'Tagalog' };

let saved = null;
try { saved = localStorage.lang; } catch { /* private window */ }
const wanted = [new URLSearchParams(location.search).get('lang'), saved, ...navigator.languages];
export const lang = wanted.map(x => x?.toLowerCase().split('-')[0].replace('fil', 'tl')).find(x => x in LANGS) ?? 'en';

const column = Object.keys(LANGS).indexOf(lang) - 1;
const table = column < 0 ? {} : await (await fetch('i18n.json')).json();

export function t(text, values = {}) {
  return (table[text]?.[column] ?? text).replace(/\{(\w+)\}/g, (all, name) => values[name] ?? all);
}
export const list = names => names.join(lang === 'ja' || lang === 'zh' ? '、' : ', ');

/** Fills a language menu. The page is reloaded so that everything is redrawn. */
export function languageMenu(select, change) {
  for (const [code, name] of Object.entries(LANGS)) select.add(new Option(name, code));
  select.value = lang;
  select.onchange = () => change(select.value);
}

document.documentElement.lang = { zh: 'zh-Hans' }[lang] ?? lang;
document.title = t(document.title);
for (const e of document.querySelectorAll('[data-t]')) e.innerHTML = t(e.innerHTML.trim());
const texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
for (let n; (n = texts.nextNode());) if (n.data.trim()) n.data = n.data.replace(n.data.trim(), () => t(n.data.trim()));
for (const name of ['placeholder', 'aria-label', 'title'])
  for (const e of document.querySelectorAll(`[${name}]`)) e.setAttribute(name, t(e.getAttribute(name)));
document.documentElement.dataset.ready = '';
