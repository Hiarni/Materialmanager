import type { Nozzle, PrintJob, Spool } from './types'
import { t } from './i18n.svelte'
import { isFailed } from './insights'
import { nozzleType } from './nozzles'

/** Vorgegebene Gründe; alles andere ist eigener Text. */
export const REASONS = ['adhesion', 'clog', 'filament', 'shift', 'support', 'strings', 'warp', 'model', 'printer'] as const

export function reasonText(r: string): string {
  switch (r) {
    case 'adhesion': return t('Haftung verloren')
    case 'clog': return t('Düse verstopft')
    case 'filament': return t('Filament gerissen oder leer')
    case 'shift': return t('Schichten versetzt')
    case 'support': return t('Stützen gescheitert')
    case 'strings': return t('Fäden oder feuchtes Filament')
    case 'warp': return t('Ecken hochgezogen')
    case 'model': return t('Modell oder Einstellungen')
    case 'printer': return t('Drucker oder Strom')
    default: return r
  }
}

/** Zählt für Quote und Gründe: fertig, fehlgeschlagen oder mit Grund abgebrochen. Ohne Grund Abgebrochenes sagt nichts. */
export const isRated = (j: PrintJob) => j.result !== 'running' && !j.endOpen && (j.result !== 'cancelled' || !!j.failReason)

export interface ReasonStat {
  /** '' = noch kein Grund angegeben */
  reason: string
  count: number
  /** Wo es sich häuft: mindestens zwei Fälle, mindestens die Hälfte davon und deutlich öfter als sonst. */
  hot: { kind: 'sort' | 'brand' | 'nozzle'; name: string; count: number; of: number } | null
}

export const sortTitle = (s: Spool) => [s.brand, s.material, s.variant].filter(Boolean).join(' ')

export function nozzleTitle(n: Nozzle): string {
  return `#${n.number} ${nozzleType(n)}`
}

export function namesOf(j: PrintJob, kind: 'sort' | 'brand' | 'nozzle', spools: Map<string, Spool>, nozzles: Map<string, Nozzle>): string[] {
  if (kind === 'nozzle') return [...new Set((j.nozzles ?? []).map((id) => nozzles.get(id)).filter((n): n is Nozzle => !!n).map(nozzleTitle))]
  const used = j.filaments.map((f) => (f.spoolId ? spools.get(f.spoolId) : null)).filter((s): s is Spool => !!s)
  return [...new Set(used.map((s) => (kind === 'brand' ? s.brand : sortTitle(s))).filter(Boolean))]
}

export function reasonStats(jobs: PrintJob[], spools: Map<string, Spool>, nozzles: Map<string, Nozzle>): ReasonStat[] {
  const rated = jobs.filter(isRated)
  const failed = rated.filter(isFailed)
  const groups = new Map<string, PrintJob[]>()
  for (const j of failed) {
    const k = j.failReason ?? ''
    groups.set(k, [...(groups.get(k) ?? []), j])
  }
  const kinds = ['sort', 'nozzle', 'brand'] as const
  const totals = Object.fromEntries(kinds.map((k) => [k, count(rated, k)])) as Record<(typeof kinds)[number], Map<string, number>>
  function count(list: PrintJob[], k: (typeof kinds)[number]) {
    const m = new Map<string, number>()
    for (const j of list) for (const n of namesOf(j, k, spools, nozzles)) m.set(n, (m.get(n) ?? 0) + 1)
    return m
  }
  return [...groups]
    .map(([reason, list]): ReasonStat => {
      let hot: ReasonStat['hot'] = null
      const usual = list.length / rated.length
      if (reason)
        for (const k of kinds) {
          const top = [...count(list, k)].sort((a, b) => b[1] - a[1])[0]
          if (!top || top[1] < 2 || top[1] * 2 < list.length) continue
          const of = totals[k].get(top[0]) ?? top[1]
          // Steckt es in fast jedem Druck, sagt die Häufung nichts
          if (top[1] / of < usual * 1.5) continue
          hot = { kind: k, name: top[0], count: top[1], of }
          break
        }
      return { reason, count: list.length, hot }
    })
    .sort((a, b) => (a.reason ? 0 : 1) - (b.reason ? 0 : 1) || b.count - a.count)
}
