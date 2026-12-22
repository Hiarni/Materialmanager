// Sprache der Oberfläche. Deutsch ist die Quelle: jeder Text steht im Code auf Deutsch und
// wird über t() nachgeschlagen. Die englischen Wörterbücher liegen in lib/i18n/en/*.ts
// (je Bereich eine Datei, Schlüssel = deutscher Text, Wert = englischer Text).

export type Lang = 'de' | 'en'

const stored = (() => {
  try { return localStorage.getItem('mm-lang') } catch { return null }
})()

export const i18n = $state<{ lang: Lang }>({ lang: stored === 'en' ? 'en' : 'de' })

const EN = new Map<string, string>()
const mods = import.meta.glob<Record<string, string>>('./i18n/en/*.ts', { eager: true, import: 'default' })
for (const dict of Object.values(mods)) for (const [k, v] of Object.entries(dict)) EN.set(k, v)

/**
 * Übersetzt einen deutschen Text. Platzhalter in geschweiften Klammern werden ersetzt:
 * Beispiel: Schlüssel „Spule #{n} ist leer“ mit { n: 12 }. Fehlt die Übersetzung, bleibt der deutsche Text.
 */
export function t(de: string, vars?: Record<string, string | number | null | undefined>): string {
  // „Text||Kontext“: gleiches deutsches Wort, je nach Stelle anders übersetzt; angezeigt wird nur „Text“
  const cut = de.indexOf('||')
  let s = i18n.lang === 'en' ? (EN.get(de) ?? (cut >= 0 ? de.slice(0, cut) : de)) : cut >= 0 ? de.slice(0, cut) : de
  if (vars) s = s.replace(/\{(\w+)\}/g, (m, k: string) => (k in vars ? String(vars[k] ?? '') : m))
  return s
}

/**
 * Texte, die das Programm selbst in die Daten schreibt (immer Deutsch: Spulen-Ereignisse, Buchungsnotizen),
 * für die Anzeige übersetzen. Unbekannte Texte (eigene Notizen) bleiben, wie sie sind.
 */
export function logText(text: string): string {
  if (!text || i18n.lang !== 'en') return text
  if (EN.has(text)) return t(text)
  const m = (re: RegExp) => text.match(re)
  let r: RegExpMatchArray | null
  if ((r = m(/^Angelegt als Kopie von #(\d+)$/))) return t('Angelegt als Kopie von #{n}', { n: r[1] })
  if ((r = m(/^Angelegt \((.+)\)$/))) return t('Angelegt ({place})', { place: r[1] })
  if ((r = m(/^Ort: (.+)$/))) return t('Ort: {place}', { place: r[1] })
  if ((r = m(/^Gewogen: (\d+) g brutto$/))) return t('Gewogen: {g} g brutto', { g: r[1] })
  if ((r = m(/^AMS meldet (\d+) %$/))) return t('AMS meldet {p} %', { p: r[1] })
  return text
}

/** Einzahl oder Mehrzahl: tn(n, '{n} Spule', '{n} Spulen'). */
export function tn(n: number, one: string, many: string, vars?: Record<string, string | number | null | undefined>): string {
  return t(n === 1 ? one : many, { n, ...vars })
}

/** Gebietsschema für Datum und Zeit (Österreich: „Jänner“). */
export function locale(): string {
  return i18n.lang === 'en' ? 'en-GB' : 'de-AT'
}

/** Gebietsschema für Zahlen: überall 1.234,5 bzw. 1,234.5 (de-AT trennte Tausender mit Leerzeichen). */
export function numLocale(): string {
  return i18n.lang === 'en' ? 'en-GB' : 'de-DE'
}

export function setLang(lang: string | null | undefined) {
  const l: Lang = lang === 'en' ? 'en' : 'de'
  if (l === i18n.lang) return
  i18n.lang = l
  try { localStorage.setItem('mm-lang', l) } catch { /* egal */ }
  document.documentElement.lang = l
}

