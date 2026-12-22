// Düsen und Hotends: Vorlagen, Vorschläge und Berechnungen
import type { Nozzle, PrintJob } from './types'
import { t, numLocale } from './i18n.svelte'

export const NOZZLE_MATERIALS = ['Gehärteter Stahl', 'Edelstahl', 'Wolframkarbid', 'Messing', 'Kupfer vernickelt']
export const NOZZLE_FLOWS = ['Standard', 'Hochfluss']
export const NOZZLE_DIAMETERS = [0.2, 0.4, 0.6, 0.8]
export const NOZZLE_FITS = ['H3C', 'H2C', 'H2D', 'H2S', 'X1 / P1', 'P2S', 'A1 / A1 mini']
export const NOZZLE_POSITIONS = ['links', 'rechts', 'Halter 1', 'Halter 2', 'Halter 3', 'Halter 4', 'Halter 5', 'Halter 6']

export const STATE_LABEL: Record<Nozzle['state'], string> = { new: 'neu', used: 'gebraucht', installed: 'eingebaut', retired: 'ausgemustert' }

/** Zustand in der Sprache der Oberfläche. */
export function stateLabel(s: Nozzle['state']): string {
  return t(STATE_LABEL[s])
}

/** Vorlagen nach dem Angebot von Bambu Lab für die Induktions-Hotends (H2C, gleiche Bauart bei H3C angenommen). */
export const NOZZLE_PRESETS: { label: string; v: Partial<Nozzle> }[] = [
  { label: '0,2 mm Edelstahl, Standard', v: { kind: 'hotend', diameter: 0.2, material: 'Edelstahl', flow: 'Standard' } },
  { label: '0,4 mm gehärtet, Standard', v: { kind: 'hotend', diameter: 0.4, material: 'Gehärteter Stahl', flow: 'Standard' } },
  { label: '0,6 mm gehärtet, Standard', v: { kind: 'hotend', diameter: 0.6, material: 'Gehärteter Stahl', flow: 'Standard' } },
  { label: '0,8 mm gehärtet, Standard', v: { kind: 'hotend', diameter: 0.8, material: 'Gehärteter Stahl', flow: 'Standard' } },
  { label: '0,4 mm gehärtet, Hochfluss', v: { kind: 'hotend', diameter: 0.4, material: 'Gehärteter Stahl', flow: 'Hochfluss' } },
  { label: '0,6 mm gehärtet, Hochfluss', v: { kind: 'hotend', diameter: 0.6, material: 'Gehärteter Stahl', flow: 'Hochfluss' } },
  { label: '0,8 mm gehärtet, Hochfluss', v: { kind: 'hotend', diameter: 0.8, material: 'Gehärteter Stahl', flow: 'Hochfluss' } },
]

export function mm(d: number): string {
  return `${d.toLocaleString(numLocale(), { minimumFractionDigits: 1, maximumFractionDigits: 2 })} mm`
}

export function nozzleTitle(n: Pick<Nozzle, 'diameter' | 'material'>): string {
  return `${mm(n.diameter)} ${t(n.material)}`
}

/** Kurzform für Hinweise: „0,4 mm gehärtet, Hochfluss“. */
export function nozzleType(n: Pick<Nozzle, 'diameter' | 'material' | 'flow'>): string {
  const m = n.material === 'Gehärteter Stahl' ? t('gehärtet') : t(n.material)
  return `${mm(n.diameter)} ${m}${n.flow && n.flow !== 'Standard' ? ', ' + t(n.flow) : ''}`
}

/** Edelstahl und Messing nutzen sich mit Kohle- oder Glasfaser schnell ab. */
export function abrasiveOk(material: string): boolean {
  return !/edelstahl|messing|kupfer/i.test(material)
}

/** Druckstunden: frühere Einbauten plus Drucke im jetzigen Drucker seit dem Einbau. */
export function nozzleHours(n: Nozzle, jobs: PrintJob[]): number {
  let h = n.hours || 0
  if (n.state === 'installed' && n.printerId && n.installedAt) {
    const since = new Date(n.installedAt).getTime()
    for (const j of jobs) if (j.printerId === n.printerId && j.durationSec && new Date(j.startedAt).getTime() >= since) h += j.durationSec / 3600
  }
  return h
}

export const sameType = (a: Nozzle, b: Nozzle) =>
  Math.abs(a.diameter - b.diameter) < 0.001 && a.material.toLowerCase() === b.material.toLowerCase() && (a.flow || 'Standard') === (b.flow || 'Standard')

export function hoursText(h: number): string {
  return h < 10 ? `${h.toLocaleString(numLocale(), { maximumFractionDigits: 1 })} h` : `${Math.round(h).toLocaleString(numLocale())} h`
}
