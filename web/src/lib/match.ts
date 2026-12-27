import type { Spool, FilamentUse } from './types'
import { colorDistance } from './util'

export interface StockMatch {
  need: FilamentUse
  spool: Spool | null
  enough: boolean
  close: boolean
}

function norm(t: string) {
  return t.toUpperCase().replace(/[\s-]/g, '')
}

// Grundmaterialien, längste zuerst: PETG ist kein PET, PCTG kein PC, PPS kein PP
const families = ['PETG', 'PCTG', 'PET', 'PLA', 'ABS', 'ASA', 'PAHT', 'PA12', 'PA6', 'PA', 'PC', 'TPU', 'PVA', 'BVOH', 'HIPS', 'PPS', 'PPA', 'PP', 'PVB', 'PE']
// Nur am ersten Wort: aus „PET-GF“ würde zusammengeschrieben sonst „PETG“ + „F“
const family = (raw: string) => {
  const first = raw.toUpperCase().trim().split(/[\s\-/]+/)[0] ?? ''
  return families.find((f) => first.startsWith(f))
}
// Fasern direkt hinter dem Grundmaterial oder am Ende („PA6-CF“, „PLA Tough CF“), nicht mitten im Wort („PC FR“)
// Kohle- und Glasfaser sind nicht dasselbe
const fibre = (rest: string) => rest.match(/^(CF|GF)/)?.[0] ?? rest.match(/(CF|GF)$/)?.[0]

/** Stützmaterial („PLA-S“, Sorte „Support W“): passt zum Grundmaterial, aber lieber zu seinesgleichen (wie PrinterManager.BestTray) */
const isSupport = (type: string, variant = '') => /-S\s*$/i.test(type) || /support/i.test(variant)
export const supportGap = (a: string, b: string, variantA = '') => (isSupport(a, variantA) === isSupport(b) ? 0 : 200)

/** Gleiches Material? „PLA Matte“ passt zu „PLA“, „PLA-CF“ aber nicht (Fasern, andere Düse), „PETG“ nicht zu „PET“. */
export function sameType(a: string, b: string): boolean {
  const x = norm(a), y = norm(b)
  if (!x || !y) return true
  const fx = family(a), fy = family(b)
  if (fx && fy) return fx === fy && fibre(x.slice(fx.length)) === fibre(y.slice(fy.length))
  return x === y || x.startsWith(y) || y.startsWith(x)
}

export interface Shortage {
  type: string
  color: string
  /** Bedarf der ganzen Warteschlange an diesem Filament */
  grams: number
  /** Rest aller passenden Spulen; null = keine in dieser Farbe */
  have: number | null
}

/**
 * Was fehlt für mehrere Drucke zusammen? Jeder Druck braucht eine Spule, die für ihn reicht: zwei Drucke dürfen sich auf zwei
 * Spulen verteilen. Darum einzeln zuordnen (große zuerst) und erst das Fehlende nach Sorte und Farbe zusammenfassen.
 */
export function shortages(needs: FilamentUse[], spools: Spool[]): Shortage[] {
  const same = (a: { type: string; color: string }, b: FilamentUse) => a.type === b.type && colorDistance(a.color, b.color) < 12
  const out: Shortage[] = []
  const all = matchStock([...needs].sort((a, b) => b.grams - a.grams), spools, true)
  for (const m of all) {
    if (m.enough || out.some((o) => same(o, m.need))) continue
    const fits = spools.filter((s) => s.status === 'active' && sameType(s.material, m.need.type) && s.colors.some((c) => colorDistance(c, m.need.color) < 40))
    // Was andere Farben schon von diesen Spulen brauchen, ist nicht mehr da
    const used = all.filter((o) => o.enough && !same(m.need, o.need) && fits.includes(o.spool!)).reduce((sum, o) => sum + o.need.grams, 0)
    out.push({
      type: m.need.type,
      color: m.need.color,
      grams: needs.filter((n) => same(m.need, n)).reduce((sum, n) => sum + n.grams, 0),
      have: fits.length ? fits.reduce((sum, s) => sum + s.remaining, 0) - used : null,
    })
  }
  return out
}

/** Sucht für jedes benötigte Filament die passendste Spule im Bestand; tight: bei gleicher Farbe die knappste, die noch reicht. */
export function matchStock(needs: FilamentUse[], spools: Spool[], tight = false): StockMatch[] {
  const active = spools.filter((s) => s.status === 'active')
  const taken = new Map<string, number>()
  return needs.map((need) => {
    const candidates = active
      .filter((s) => sameType(s.material, need.type))
      .map((s) => ({ s, d: Math.min(...s.colors.map((c) => colorDistance(c, need.color))) }))
      .sort((a, b) => a.d + supportGap(a.s.material, need.type, a.s.variant) - b.d - supportGap(b.s.material, need.type, b.s.variant) || (tight ? a.s.remaining - b.s.remaining : b.s.remaining - a.s.remaining))
    const best = candidates.find((c) => c.d < 40 && c.s.remaining - (taken.get(c.s.id) ?? 0) >= need.grams) ?? candidates[0]
    if (!best) return { need, spool: null, enough: false, close: false }
    // Was andere Bedarfe schon von dieser Spule beanspruchen, fehlt diesem
    const free = best.s.remaining - (taken.get(best.s.id) ?? 0)
    const close = best.d < 40
    // Eine Spule in der falschen Farbe ist nur ein Vorschlag, sie wird dafür nicht verbraucht
    if (close) taken.set(best.s.id, (taken.get(best.s.id) ?? 0) + need.grams)
    return { need, spool: best.s, enough: close && free >= need.grams, close }
  })
}

/** Reicht der Rest? Mit etwas Reserve, weil Restmengen selten aufs Gramm stimmen. */
export const lasts = (left: number, grams: number) => left >= grams * 1.05 + 5

/** Zwei gleich passende Fächer: das knappere, das noch reicht; reicht keines, das vollere. */
export function byRest(a: number, b: number, grams: number): number {
  const x = lasts(a, grams), y = lasts(b, grams)
  return x !== y ? (x ? -1 : 1) : x ? a - b : b - a
}

/**
 * Angebrochene Spule, die für diesen Druck gerade noch reicht: so werden Reste aufgebraucht statt gesammelt.
 * Gleiche Sorte und praktisch gleiche Farbe; etwas Reserve, weil Restmengen selten aufs Gramm stimmen.
 * `current` ist die vorgesehene Spule: reicht sie, muss der Rest spürbar kleiner sein als ihrer.
 */
export function leftoverFor(need: { type: string; color: string; grams: number }, spools: Spool[], current: Spool | null, exclude: ReadonlySet<string> = new Set()): Spool | null {
  if (need.grams <= 0) return null
  const short = !!current && current.remaining < need.grams
  const color = current?.colors[0] ?? need.color
  return spools
    .filter((s) => s.status === 'active' && s.id !== current?.id && !exclude.has(s.id) && lasts(s.remaining, need.grams))
    .filter((s) => sameType(s.material, need.type) && isSupport(s.material, s.variant) === isSupport(need.type))
    .filter((s) => !current || (sameType(s.material, current.material) && s.variant.trim().toLowerCase() === current.variant.trim().toLowerCase()))
    .filter((s) => s.colors.length === (current?.colors.length ?? 1) && colorDistance(s.colors[0], color) < 12)
    // Volle Spulen nur, wenn die vorgesehene nicht reicht
    .filter((s) => short || (s.remaining < s.netWeight * 0.95 && (!current || s.remaining <= current.remaining - 50)))
    .sort((a, b) => a.remaining - b.remaining)[0] ?? null
}
