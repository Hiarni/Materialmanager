// Druckermodelle und womit das Programm sie anspricht.
import type { FileEntry, PrinterConfig, PrinterKind, PrinterStatus } from './types'

export const KINDS: { id: PrinterKind; label: string }[] = [
  { id: 'bambu', label: 'Bambu Lab' },
  { id: 'moonraker', label: 'Klipper' },
  { id: 'prusalink', label: 'PrusaLink' },
  { id: 'octoprint', label: 'OctoPrint' },
]

/** Anfang der Seriennummer je Modell: so erkennt die Einrichtung das Modell selbst. */
const BAMBU: [string, string][] = [
  ['H3C', '32X'], ['P3C', '331'], ['X2D', '20P'], ['H2C', '31B'], ['H2D Pro', '239'], ['H2D', '094'], ['H2S', '093'], ['P2S', '22E'], ['A2L', '26A'],
  ['X1C', '00M'], ['X1E', '03W'], ['X1', '00W'], ['P1S', '01P'], ['P1P', '01S'], ['A1', '039'], ['A1 mini', '030'],
]

/** Auswahl in der Einrichtung, nach Hersteller. „Anderer …“ sind die Einträge für alles, was nicht dabei ist. */
export const MODELS: { brand: string; kind: PrinterKind; models: string[] }[] = [
  { brand: 'Bambu Lab', kind: 'bambu', models: BAMBU.map(([m]) => m) },
  { brand: 'Prusa', kind: 'prusalink', models: ['Prusa CORE One', 'Prusa XL', 'Prusa MK4S', 'Prusa MK4', 'Prusa MK3.9', 'Prusa MK3.5', 'Prusa MINI+'] },
  { brand: 'Creality', kind: 'moonraker', models: ['Creality K1', 'Creality K1C', 'Creality K1 Max', 'Creality K1 SE', 'Creality K2 Plus', 'Creality K2 Pro', 'Creality K2', 'Creality Ender-3 V3', 'Creality Ender-3 V3 KE'] },
  { brand: 'Qidi', kind: 'moonraker', models: ['Qidi Q1 Pro', 'Qidi Q2', 'Qidi Plus4', 'Qidi X-Max 3', 'Qidi X-Plus 3', 'Qidi X-Smart 3'] },
  { brand: 'Sovol', kind: 'moonraker', models: ['Sovol SV08', 'Sovol SV08 Max', 'Sovol SV07', 'Sovol SV06 ACE', 'Sovol Zero'] },
  { brand: 'Elegoo', kind: 'moonraker', models: ['Elegoo Neptune 4', 'Elegoo Neptune 4 Pro', 'Elegoo Neptune 4 Plus', 'Elegoo Neptune 4 Max'] },
  { brand: 'Voron', kind: 'moonraker', models: ['Voron 0', 'Voron 2.4', 'Voron Trident', 'Voron Switchwire'] },
  { brand: 'RatRig', kind: 'moonraker', models: ['RatRig V-Core', 'RatRig V-Minion'] },
]
export const OTHER: { kind: PrinterKind; model: string }[] = [
  { kind: 'bambu', model: 'Anderes Modell' },
  { kind: 'moonraker', model: 'Anderer Drucker mit Klipper' },
  { kind: 'prusalink', model: 'Anderer Drucker mit PrusaLink' },
  { kind: 'octoprint', model: 'Anderer Drucker mit OctoPrint' },
]

export const kindOfModel = (model: string): PrinterKind | null =>
  MODELS.find((b) => b.models.includes(model))?.kind ?? OTHER.find((o) => o.model === model)?.kind ?? null

export function modelOfSerial(serial: string): string | null {
  const s = serial.trim().toUpperCase()
  return BAMBU.find(([, prefix]) => s.startsWith(prefix))?.[0] ?? null
}

export const isBambu = (p: { kind?: PrinterKind } | null | undefined) => !p?.kind || p.kind === 'bambu'

/** Druckt dieser Drucker die Datei? Bambu Lab nimmt geslicte 3MF, alle anderen G-Code (Prusa auch .bgcode). */
export function takesFile(p: PrinterConfig | PrinterStatus, name: string): boolean {
  if (isBambu(p)) return /\.3mf$/i.test(name)
  return p.kind === 'prusalink' ? /\.b?gcode$/i.test(name) : /\.gcode$/i.test(name)
}

/** Nimmt der Drucker Befehle an, oder liest das Programm nur mit? */
export const canControl = (p: PrinterConfig | null | undefined) => !(isBambu(p) && p?.readOnly)

/** Lässt sich die Datei auf einem der eingerichteten Drucker drucken? Ohne Drucker gilt Bambu Lab. */
export function printable(e: FileEntry, printers: PrinterConfig[]): boolean {
  if (e.kind !== '3mf' && e.kind !== 'gcode') return false
  return !!e.info?.sliced && (printers.length ? printers.some((p) => takesFile(p, e.name)) : e.kind === '3mf')
}

/** Name des eingestellten Slicers; ohne Angabe Bambu Studio. */
export function slicerName(path: string | null | undefined): string {
  const exe = (path ?? '').split(/[\\/]/).pop()!.toLowerCase()
  if (!exe || exe.includes('bambu')) return 'Bambu Studio'
  return exe.includes('orca') ? 'OrcaSlicer' : exe.includes('prusa') ? 'PrusaSlicer' : exe.includes('superslicer') ? 'SuperSlicer' : exe.includes('cura') ? 'Cura' : exe.includes('creality') ? 'Creality Print' : 'Slicer'
}
