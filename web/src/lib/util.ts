import type { Spool } from './types'
import { t, locale, numLocale, i18n } from './i18n.svelte'

// Zahlenformate je Sprache (Deutsch: 1.234,5 · Englisch: 1,234.5)
const fmts = new Map<string, Intl.NumberFormat[]>()
function nfs(): Intl.NumberFormat[] {
  const l = numLocale()
  let f = fmts.get(l)
  if (!f) {
    f = [
      new Intl.NumberFormat(l, { maximumFractionDigits: 0 }),
      new Intl.NumberFormat(l, { maximumFractionDigits: 1 }),
      new Intl.NumberFormat(l, { minimumFractionDigits: 2, maximumFractionDigits: 2 }),
    ]
    fmts.set(l, f)
  }
  return f
}
const nf0 = { format: (n: number) => nfs()[0].format(n) }
const nf1 = { format: (n: number) => nfs()[1].format(n) }
const nf2 = { format: (n: number) => nfs()[2].format(n) }

export function grams(g: number | null | undefined, digits = 0): string {
  if (g == null || isNaN(g)) return '–'
  if (Math.abs(g) >= 10000) return nf1.format(g / 1000) + ' kg'
  return (digits ? nf1 : nf0).format(g) + ' g'
}

export function kg(g: number): string {
  return nf1.format(g / 1000)
}

export function num(n: number | null | undefined, digits = 0): string {
  if (n == null || isNaN(n)) return '–'
  return digits === 2 ? nf2.format(n) : digits === 1 ? nf1.format(n) : nf0.format(n)
}

export function money(v: number | null | undefined, currency = 'EUR'): string {
  if (v == null || isNaN(v)) return '–'
  try {
    return new Intl.NumberFormat(numLocale(), { style: 'currency', currency }).format(v)
  } catch {
    return nf2.format(v) + ' ' + currency
  }
}

export function duration(sec: number | null | undefined): string {
  if (sec == null || sec <= 0) return '–'
  // Erst auf ganze Minuten runden, dann teilen: sonst „1 Std 60 Min“ bei 7190 s
  const tm = Math.round(sec / 60)
  const d = Math.floor(tm / 1440)
  const h = Math.floor((tm % 1440) / 60)
  const m = tm % 60
  if (d > 0) return t('{d} T {h} Std', { d, h })
  if (h > 0) return m > 0 ? t('{h} Std {m} Min', { h, m }) : t('{h} Std', { h })
  return t('{m} Min', { m: Math.max(1, m) })
}

export function shortDuration(sec: number | null | undefined): string {
  if (sec == null || sec <= 0) return '–'
  const tm = Math.round(sec / 60)
  const h = Math.floor(tm / 60)
  const m = tm % 60
  return h > 0 ? `${h}:${String(m).padStart(2, '0')} h` : `${m} min`
}

export function bytes(b: number): string {
  if (b < 1024) return b + ' B'
  if (b < 1024 * 1024) return nf0.format(b / 1024) + ' KB'
  if (b < 1024 * 1024 * 1024) return nf1.format(b / 1024 / 1024) + ' MB'
  return nf1.format(b / 1024 / 1024 / 1024) + ' GB'
}

export function date(iso: string | null | undefined, withTime = false): string {
  if (!iso) return '–'
  const d = new Date(iso)
  if (isNaN(d.getTime())) return iso
  return d.toLocaleDateString(locale(), { day: '2-digit', month: '2-digit', year: 'numeric' }) +
    (withTime ? ', ' + d.toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' }) : '')
}

/** Eingetippte Zahl, auch mit Tausenderzeichen: „1.000“ sind auf Deutsch tausend, „1,000“ auf Englisch. Unlesbares ist NaN. */
export function typedNumber(v: string): number {
  const x = v.trim()
  const de = i18n.lang === 'de'
  const grouped = de ? /^-?[1-9]\d{0,2}(\.\d{3})+(,\d+)?$/ : /^-?[1-9]\d{0,2}(,\d{3})+(\.\d+)?$/
  return Number((grouped.test(x) ? x.replace(de ? /\./g : /,/g, '') : x).replace(',', '.'))
}

/** Datum aus einer Tabelle als JJJJ-MM-TT: Excel macht daraus beim Speichern „05.01.2026“ oder „1/5/2026“. Unlesbares ist null. */
export function isoDate(v: string): string | null {
  const iso = /^(\d{4})-(\d{1,2})-(\d{1,2})(?!\d)/.exec(v)
  const dmy = /^(\d{1,2})\.(\d{1,2})\.(\d{4})(?!\d)/.exec(v)
  const slash = /^(\d{1,2})\/(\d{1,2})\/(\d{4})(?!\d)/.exec(v)
  let [y, m, d] = iso ? [+iso[1], +iso[2], +iso[3]] : dmy ? [+dmy[3], +dmy[2], +dmy[1]] : slash ? [+slash[3], +slash[1], +slash[2]] : [0, 0, 0]
  // US-Excel schreibt „1/5/2026“ (Monat zuerst, ohne Null), britisches „05/01/2026“ (Tag zuerst)
  if (slash && (m > 12 || (d <= 12 && /^0|\/0/.test(v)))) [m, d] = [d, m]
  const x = new Date(Date.UTC(y, m - 1, d))
  return y >= 1900 && x.getUTCMonth() === m - 1 && x.getUTCDate() === d ? x.toISOString().slice(0, 10) : null
}

export function relative(iso: string | null | undefined): string {
  if (!iso) return '–'
  const d = new Date(iso).getTime()
  const diff = (Date.now() - d) / 1000
  if (diff < 60) return t('gerade eben')
  if (diff < 3600) return t('vor {n} Min', { n: Math.round(diff / 60) })
  if (diff < 86400) return t('vor {n} Std', { n: Math.round(diff / 3600) })
  const days = Math.round(diff / 86400)
  if (days === 1) return t('gestern')
  if (days < 30) return t('vor {n} Tagen', { n: days })
  return date(iso)
}

/** Lokale Zeit als „JJJJ-MM-TTThh:mm:ss“ wie im Programm (toISOString wäre UTC und um 1–2 Stunden verschoben). */
export function localIso(d: Date = new Date()): string {
  const p = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}:${p(d.getSeconds())}`
}

export function today(): string {
  const d = new Date()
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

export function eta(min: number): string {
  if (!min) return '–'
  const d = new Date(Date.now() + min * 60000)
  const sameDay = d.toDateString() === new Date().toDateString()
  return (sameDay ? '' : d.toLocaleDateString(locale(), { weekday: 'short' }) + ' ') + d.toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' })
}

// ------------------------------------------------------------ Farben

export function rgb(hex: string): [number, number, number] {
  const h = (hex || '#888888').replace('#', '')
  if (h.length < 6) return [136, 136, 136]
  return [parseInt(h.slice(0, 2), 16), parseInt(h.slice(2, 4), 16), parseInt(h.slice(4, 6), 16)]
}

export function luminance(hex: string): number {
  const [r, g, b] = rgb(hex).map((v) => {
    const c = v / 255
    return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4)
  })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

export function isLight(hex: string): boolean {
  return luminance(hex) > 0.42
}

export function shade(hex: string, amt: number): string {
  const [r, g, b] = rgb(hex)
  const f = (v: number) => Math.max(0, Math.min(255, Math.round(amt < 0 ? v * (1 + amt) : v + (255 - v) * amt)))
  return '#' + [f(r), f(g), f(b)].map((v) => v.toString(16).padStart(2, '0')).join('')
}

export function colorDistance(a: string, b: string): number {
  const [r1, g1, b1] = rgb(a)
  const [r2, g2, b2] = rgb(b)
  const rm = (r1 + r2) / 2
  const dr = r1 - r2, dg = g1 - g2, db = b1 - b2
  return Math.sqrt((2 + rm / 256) * dr * dr + 4 * dg * dg + (2 + (255 - rm) / 256) * db * db) / 3
}

export const NAMED_COLORS: [string, string][] = [
  ['Weiß', '#FFFFFF'], ['Elfenbein', '#F2EAD3'], ['Schwarz', '#000000'], ['Anthrazit', '#3A3D42'], ['Grau', '#8E9089'],
  ['Hellgrau', '#C8C8C8'], ['Silber', '#A6A9AA'], ['Rot', '#C12E1F'], ['Dunkelrot', '#8B1A1A'], ['Orange', '#FF6A13'],
  ['Gelb', '#F4D53F'], ['Gold', '#E4BD68'], ['Beige', '#D9C8A9'], ['Braun', '#7D5A44'], ['Grün', '#00AE42'],
  ['Dunkelgrün', '#1F5D3A'], ['Mintgrün', '#91E3B5'], ['Oliv', '#6B6F3A'], ['Türkis', '#00B1B7'], ['Hellblau', '#8BD5EE'],
  ['Blau', '#0A2989'], ['Kobaltblau', '#0047BB'], ['Marineblau', '#1B2A4A'], ['Violett', '#5E43B7'], ['Lila', '#9B59B6'],
  ['Pink', '#F55A74'], ['Rosa', '#F5B6CD'], ['Magenta', '#EC008C'], ['Bronze', '#847D48'], ['Kupfer', '#B87333'],
  ['Transparent', '#E8EEF2'], ['Hautfarbe', '#F0C7A8'], ['Sand', '#D4B98C'], ['Petrol', '#1F6F78'], ['Bordeaux', '#5C1A2A'],
]

export function colorName(hex: string): string {
  let best = '', bd = Infinity
  for (const [n, h] of NAMED_COLORS) {
    const d = colorDistance(hex, h)
    if (d < bd) { bd = d; best = n }
  }
  return best
}

/** Gruppen für den Farbfilter (grob nach Farbton). */
export function colorFamily(hex: string): string {
  const [r, g, b] = rgb(hex).map((v) => v / 255)
  const max = Math.max(r, g, b), min = Math.min(r, g, b)
  const l = (max + min) / 2
  const d = max - min
  const s = d === 0 ? 0 : d / (1 - Math.abs(2 * l - 1))
  if (s < 0.16 || d < 0.08) return l > 0.82 ? 'Weiß' : l < 0.18 ? 'Schwarz' : 'Grau'
  let h = 0
  if (max === r) h = ((g - b) / d) % 6
  else if (max === g) h = (b - r) / d + 2
  else h = (r - g) / d + 4
  h = (h * 60 + 360) % 360
  if (l < 0.3 && h > 15 && h < 50) return 'Braun'
  if (h < 15 || h >= 335) return h >= 335 && l > 0.6 ? 'Pink' : 'Rot'
  if (h < 42) return 'Orange'
  if (h < 68) return 'Gelb'
  if (h < 165) return 'Grün'
  if (h < 200) return 'Türkis'
  if (h < 255) return 'Blau'
  if (h < 295) return 'Violett'
  return 'Pink'
}

export const FAMILY_SWATCH: Record<string, string> = {
  Weiß: '#F4F4F2', Schwarz: '#141414', Grau: '#8E9089', Rot: '#C8352A', Orange: '#F07A1A', Gelb: '#F2D03B',
  Braun: '#7D5A44', Grün: '#2FA35A', Türkis: '#14A8AE', Blau: '#2C5BD6', Violett: '#7650C8', Pink: '#E8609A',
}

// ------------------------------------------------------------ Spulen

export function spoolTitle(s: Spool): string {
  return [s.material, s.variant].filter(Boolean).join(' ')
}

export function spoolLabel(s: Spool): string {
  return `${s.brand ? s.brand + ' ' : ''}${spoolTitle(s)}${s.colorName ? ', ' + t(s.colorName) : ''}`
}

export function pct(s: Spool): number {
  return s.netWeight > 0 ? Math.max(0, Math.min(1, s.remaining / s.netWeight)) : 0
}

export function pricePerKg(s: Spool): number | null {
  return s.price != null && s.netWeight > 0 ? (s.price / s.netWeight) * 1000 : null
}

/** Länge in Metern aus Gewicht, Durchmesser und Dichte. */
export function meters(g: number, diameter: number, density: number): number {
  const r = diameter / 20 // cm
  const area = Math.PI * r * r // cm²
  return g / density / area / 100
}

export function uid(): string {
  return Math.random().toString(16).slice(2, 14)
}

export function toCsv(rows: (string | number | null | undefined)[][]): string {
  // Excel auf Deutsch liest „12.3“ bei „;“ als Datum: Zahlen dort mit Dezimalkomma (das Einlesen versteht beides)
  const comma = i18n.lang === 'de'
  return rows
    .map((r) => r.map((c) => {
      // Genau drei Nachkommastellen mit Punkt läse das Einlesen als Tausender („1.234“): eine Null dahinter
      const s = c == null ? '' : typeof c !== 'number' ? String(c) : comma ? String(c).replace('.', ',') : String(c).replace(/(\.\d{3})$/, '$10')
      return /[;"\n]/.test(s) ? '"' + s.replace(/"/g, '""') + '"' : s
    }).join(';'))
    .join('\r\n')
}

export function parseCsv(text: string): string[][] {
  const rows: string[][] = []
  let row: string[] = [], cell = '', q = false
  const sep = text.split('\n')[0].includes(';') ? ';' : ','
  for (let i = 0; i < text.length; i++) {
    const c = text[i]
    if (q) {
      if (c === '"' && text[i + 1] === '"') { cell += '"'; i++ }
      else if (c === '"') q = false
      else cell += c
    } else if (c === '"') q = true
    else if (c === sep) { row.push(cell); cell = '' }
    else if (c === '\n') { row.push(cell.replace(/\r$/, '')); rows.push(row); row = []; cell = '' }
    else cell += c
  }
  if (cell || row.length) { row.push(cell.replace(/\r$/, '')); rows.push(row) }
  return rows.filter((r) => r.some((c) => c.trim()))
}

export function debounce<T extends (...a: any[]) => void>(f: T, ms: number): T {
  let t: any
  return ((...a: any[]) => {
    clearTimeout(t)
    t = setTimeout(() => f(...a), ms)
  }) as T
}

export function stageLabel(stage: string): string {
  switch (stage) {
    case 'RUNNING': return t('Druckt')
    case 'PREPARE': return t('Bereitet vor')
    case 'PAUSE': return t('Pausiert')
    case 'FINISH': return t('Fertig')
    case 'FAILED': return t('Abgebrochen')
    case 'IDLE': return t('Bereit')
    case 'SLICING': return t('Slict')
    case 'BUSY': return t('Beschäftigt')
    case 'OFFLINE': return t('Nicht bereit')
    default: return t('Unbekannt')
  }
}

export function fileStem(name: string): string {
  return name.replace(/\.gcode\.3mf$/i, '').replace(/\.(3mf|stl|obj|step|stp|b?gcode)$/i, '')
}

// ---------------------------------------------------------------- Warngrenze und Trocknen

/** Warngrenze einer Spule: eigene oder die allgemeine. */
export function lowLimit(s: { lowStock?: number | null }, settings: { lowStockGrams: number }): number {
  return s.lowStock != null && s.lowStock >= 0 ? s.lowStock : settings.lowStockGrams
}

const HIGH = /\b(PA\d*|PAHT|PPA|NYLON|PC|PVA|BVOH|PPS|PEEK|PEI)\b/i
const MID = /\b(PETG|PET|PCTG|TPU|TPE|HIPS)\b/i

/** Wie stark ein Material Feuchtigkeit zieht: PLA, ABS, ASA wenig; PETG, TPU mittel; PA, PC, PVA stark. */
export function moistureClass(material: string): 'low' | 'mid' | 'high' {
  const m = material.toUpperCase().replace(/[-+]/g, ' ')
  if (HIGH.test(m)) return 'high'
  if (MID.test(m)) return 'mid'
  return 'low'
}

/** Seit dem Öffnen oder letzten Trocknen vergangene Tage und ob Trocknen empfohlen ist. Verschlossene Spulen: null. */
export function dryState(
  s: { material: string; openedAt: string | null; driedAt: string | null; status: string },
  settings: { dryDaysLow: number; dryDaysMid: number; dryDaysHigh: number },
): { days: number; limit: number; due: boolean; cls: 'low' | 'mid' | 'high'; sinceDry: boolean } | null {
  const base = [s.openedAt, s.driedAt].filter(Boolean).sort().pop()
  if (!base || s.status !== 'active') return null
  const cls = moistureClass(s.material)
  const limit = cls === 'high' ? settings.dryDaysHigh : cls === 'mid' ? settings.dryDaysMid : settings.dryDaysLow
  const days = Math.max(0, Math.floor((Date.now() - new Date(base).getTime()) / 86400000))
  return { days, limit, due: limit > 0 && days >= limit, cls, sinceDry: !!s.driedAt && base === s.driedAt }
}
