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
const reinforced = (rest: string) => /^(CF|GF)|(CF|GF)$/.test(rest)

/** Gleiches Material? „PLA Matte“ passt zu „PLA“, „PLA-CF“ aber nicht (Fasern, andere Düse), „PETG“ nicht zu „PET“. */
export function sameType(a: string, b: string): boolean {
  const x = norm(a), y = norm(b)
  if (!x || !y) return true
  const fx = family(a), fy = family(b)
  if (fx && fy) return fx === fy && reinforced(x.slice(fx.length)) === reinforced(y.slice(fy.length))
  return x === y || x.startsWith(y) || y.startsWith(x)
}

/** Sucht für jedes benötigte Filament die passendste Spule im Bestand. */
export function matchStock(needs: FilamentUse[], spools: Spool[]): StockMatch[] {
  const active = spools.filter((s) => s.status === 'active')
  const taken = new Map<string, number>()
  return needs.map((need) => {
    const candidates = active
      .filter((s) => sameType(s.material, need.type))
      .map((s) => ({ s, d: Math.min(...s.colors.map((c) => colorDistance(c, need.color))) }))
      .sort((a, b) => a.d - b.d || b.s.remaining - a.s.remaining)
    const best = candidates.find((c) => c.d < 40 && c.s.remaining - (taken.get(c.s.id) ?? 0) >= need.grams) ?? candidates[0]
    if (!best) return { need, spool: null, enough: false, close: false }
    // Was andere Bedarfe schon von dieser Spule beanspruchen, fehlt diesem
    const free = best.s.remaining - (taken.get(best.s.id) ?? 0)
    taken.set(best.s.id, (taken.get(best.s.id) ?? 0) + need.grams)
    const close = best.d < 40
    return { need, spool: best.s, enough: close && free >= need.grams, close }
  })
}
