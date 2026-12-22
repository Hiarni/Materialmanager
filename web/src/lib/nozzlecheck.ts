// Passt die Düse zur Datei? Durchmesser aus der 3MF gegen die eingebaute Düse,
// und ob Edelstahl für CF/GF-Filament (abrasiv) reicht.
import type { ModelInfo, Nozzle, PrinterStatus } from './types'
import { t, numLocale } from './i18n.svelte'

/** CF- oder GF-Filament schleift die Düse ab (PLA-CF, PAHT-CF, PETG-GF …). */
export const abrasive = (type: string) => /\b(CF|GF)\d*\b/i.test(type)

/**
 * hardened | soft | null; versteht die Meldung des Druckers (hardened_steel, HS01, stainless_steel, brass) und die
 * Düsenliste, auch englisch eingetragen. Weich heißt: Kohle- und Glasfaser schleifen sie schnell ab (Edelstahl, Messing, Kupfer).
 */
export function hardness(type: string | null | undefined): 'hardened' | 'soft' | null {
  const t = (type ?? '').trim().toLowerCase()
  if (!t) return null
  if (t.includes('hard') || t.includes('gehärt') || t.includes('wolfram') || t.includes('tungsten') || /^h[sh]\d/.test(t)) return 'hardened'
  if (/stain|edelstahl|messing|brass|kupfer|copper/.test(t) || /^s[s]?\d/.test(t)) return 'soft'
  return null
}

const parseMm = (v: string | number | null | undefined) => {
  const n = typeof v === 'number' ? v : parseFloat(String(v ?? '').replace(',', '.'))
  return Number.isFinite(n) && n > 0 ? Math.round(n * 100) / 100 : null
}
const mm = (n: number) => `${n.toLocaleString(numLocale())} mm`

const and = () => ' ' + t('und') + ' '

export interface NozzleFacts {
  /** Durchmesser, die der Drucker meldet oder die in der Düsenliste als eingebaut stehen. */
  diameters: number[]
  kinds: ('hardened' | 'soft')[]
}

export function installedNozzles(printer: PrinterStatus | undefined, list: Nozzle[]): NozzleFacts {
  const d = new Set<number>()
  const k = new Set<'hardened' | 'soft'>()
  if (printer) {
    for (const n of printer.nozzles ?? []) {
      const v = parseMm(n.diameter)
      if (v) d.add(v)
      const h = hardness(n.type)
      if (h) k.add(h)
    }
    const v = parseMm(printer.nozzleDiameter)
    if (v) d.add(v)
    const h = hardness(printer.nozzleType)
    if (h) k.add(h)
  }
  // Der Drucker meldet nicht immer alles: was in „Düsen“ als eingebaut steht, zählt mit
  for (const n of list) {
    if (n.state !== 'installed' || (printer && n.printerId !== printer.id)) continue
    const v = parseMm(n.diameter)
    if (v) d.add(v)
    const h = hardness(n.material)
    if (h) k.add(h)
  }
  return { diameters: [...d].sort(), kinds: [...k] }
}

/** Hinweise in Klartext; leer, wenn alles passt oder nichts bekannt ist. */
export function nozzleProblems(info: ModelInfo | null | undefined, filamentTypes: string[], facts: NozzleFacts): string[] {
  const out: string[] = []
  const wanted = [...new Set(String(info?.nozzle ?? '').split(/[\s,;]+/).map(parseMm).filter((x): x is number => x != null))]
  if (wanted.length && facts.diameters.length) {
    const missing = wanted.filter((w) => !facts.diameters.some((d) => Math.abs(d - w) < 0.01))
    if (missing.length)
      out.push(
        t(facts.diameters.length > 1 ? 'Geslict für {want} Düse, eingebaut sind {have}.' : 'Geslict für {want} Düse, eingebaut ist {have}.', {
          want: missing.map(mm).join(and()),
          have: facts.diameters.map(mm).join(and()),
        }),
      )
  }
  const rough = [...new Set(filamentTypes.filter(abrasive))]
  if (rough.length && facts.kinds.length && facts.kinds.every((k) => k === 'soft'))
    out.push(t('{types} schleift Edelstahl und Messing ab: dafür eine gehärtete Düse einbauen.', { types: rough.join(', ') }))
  return out
}
