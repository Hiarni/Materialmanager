// Filamentprofil für Bambu Studio / OrcaSlicer aus den Daten einer Spule.
// Aufbau wie ein Benutzer-Profil: erbt vom „Generic …“-Profil des Materials und überschreibt nur, was die Spule weiß.
// Werte sind wie in Bambu Studio Listen aus Text (je Extruder ein Eintrag).
import type { MaterialInfo, Spool } from './types'
import { t } from './i18n.svelte'

const GENERIC: Record<string, string> = {
  PLA: 'Generic PLA', 'PLA+': 'Generic PLA', 'PLA SILK': 'Generic PLA Silk', 'PLA-CF': 'Generic PLA-CF', PETG: 'Generic PETG',
  'PETG-CF': 'Generic PETG-CF', ABS: 'Generic ABS', ASA: 'Generic ASA', TPU: 'Generic TPU', PA: 'Generic PA', 'PA-CF': 'Generic PA-CF',
  PC: 'Generic PC', PVA: 'Generic PVA', HIPS: 'Generic HIPS', PET: 'Generic PETG', 'PLA MATTE': 'Generic PLA', 'PAHT-CF': 'Generic PA-CF',
}

/** Profilname wie in Bambu Studio üblich: Marke, Material, Variante, Farbe. */
export function profileName(s: Spool): string {
  return [s.brand, s.material, s.variant, s.colorName].filter(Boolean).join(' ').replace(/\s+/g, ' ').trim() || t('Spule {n}', { n: s.number })
}

/** Grundprofil zum Material; unbekannt (PA6-CF, PPA-CF, PCTG …): erst über die Familie aus dem Katalog (PA, PETG …), dann PLA. */
export function genericFor(material: string, family?: string): string {
  const m = material.toUpperCase().trim()
  const f = (family ?? '').toUpperCase().trim()
  const cf = /-(CF|GF)\b/.test(m) ? '-CF' : ''
  return GENERIC[m] ?? GENERIC[m.split(/[\s-]/)[0]] ?? (f ? GENERIC[f + cf] ?? GENERIC[f] : undefined) ?? 'Generic PLA'
}

export interface StudioOptions {
  /** Bambu-Studio-Druckermodelle, z. B. "Bambu Lab H2D 0.4 nozzle"; leer = alle. */
  printers?: string[]
  /** K-Wert für den Druckausgleich ins Profil schreiben. */
  k?: number | null
}

export function studioProfile(s: Spool, mat: MaterialInfo | undefined, opt: StudioOptions = {}): Record<string, unknown> {
  const name = profileName(s)
  const one = (v: number | string | null | undefined) => (v == null || v === '' ? undefined : [String(v)])
  const nMin = s.nozzleMin ?? mat?.nozzleMin
  const nMax = s.nozzleMax ?? mat?.nozzleMax
  // Mitte des Bereichs auf 5 °C gerundet, aber nie außerhalb des Bereichs (Bambu Studio warnt sonst)
  const clamp = (v: number) => Math.min(nMax ?? v, Math.max(nMin ?? v, v))
  const nozzle = nMin != null && nMax != null ? clamp(Math.round((nMin + nMax) / 2 / 5) * 5) : null
  const bed = s.bedTemp ?? (mat ? Math.round((mat.bedMin + mat.bedMax) / 2) : null)
  const pricePerKg = s.price != null && s.netWeight > 0 ? +(s.price / s.netWeight * 1000).toFixed(2) : null
  const p: Record<string, unknown> = {
    type: 'filament',
    name,
    inherits: genericFor(s.material, mat?.family),
    from: 'User',
    instantiation: 'true',
    filament_settings_id: [name],
    filament_vendor: one(s.brand || 'Generic'),
    filament_type: one(s.material.toUpperCase().split(/\s/)[0]),
    filament_colour: one(s.colors[0]?.toUpperCase()),
    filament_diameter: one(s.diameter || 1.75),
    filament_density: one(s.density ?? mat?.density),
    filament_cost: one(pricePerKg),
    filament_flow_ratio: one(s.flowRatio),
    nozzle_temperature: one(nozzle),
    nozzle_temperature_initial_layer: one(nozzle != null ? clamp(nozzle + 5) : null),
    nozzle_temperature_range_low: one(nMin),
    nozzle_temperature_range_high: one(nMax),
    hot_plate_temp: one(bed),
    hot_plate_temp_initial_layer: one(bed),
    textured_plate_temp: one(bed),
    textured_plate_temp_initial_layer: one(bed),
    enable_pressure_advance: opt.k ? ['1'] : undefined,
    pressure_advance: one(opt.k ?? null),
    // Leer heißt „alle Drucker“; ohne diese Angabe erbt das Profil die Liste von „Generic …“ (nur X1/P1S) und fehlt bei A1, H2D …
    compatible_printers: opt.printers?.length ? opt.printers : [],
    filament_notes: one([t('Aus dem Materialmanager, Spule #{n}', { n: s.number }), s.notes].filter(Boolean).join('\n')),
    version: '2.0.0.0',
  }
  for (const k of Object.keys(p)) if (p[k] === undefined) delete p[k]
  return p
}

export function profileFileName(s: Spool): string {
  return profileName(s).replace(/[\\/:*?"<>|]+/g, '-') + '.json'
}
