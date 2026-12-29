// Auswertungen, die nur aus vorhandenen Daten rechnen: Kosten je Datei, „Reicht die Spule?“,
// Nachkauf-Prognose, Zeitplan der Warteschlange und Statistik nach Marke/Material/Projekt.
import type { AppState, FileEntry, FilamentUse, Nozzle, PaEntry, PrintJob, PrinterStatus, Settings, Spool, StocktakeItem, TrayState, UsageEntry } from './types'
import { colorDistance } from './util'
import { sameType, supportGap } from './match'

/**
 * Verbrauch: gedruckt oder von Hand gebucht. Wiegen und RFID-Abgleich sind Korrekturen, kein Verbrauch. Eine von Hand
 * zurückgebuchte Menge zieht ab. „Restmenge geändert“ nach oben nicht: das kann auch ein neues Refill im selben Eintrag sein.
 */
export const isConsumption = (u: UsageEntry) => u.kind !== 'weigh' && u.kind !== 'rfid' && (u.grams > 0 || (u.grams < 0 && u.note !== 'Restmenge geändert'))

/** Gedruckt wird die erste geslicte Platte: Zeit und Gewicht einer Datei überall von ihr, nie die Summe aller Platten. */
export const plateOf = (e: FileEntry) => e.info?.plates.find((x) => x.sliced)
export const fileSec = (e: FileEntry) => plateOf(e)?.printSec ?? e.info?.printSec ?? 0
export const fileGrams = (e: FileEntry) => plateOf(e)?.grams ?? e.info?.grams ?? 0

// ------------------------------------------------------------------ Kosten

/** Preis je Gramm einer Spule; null ohne Preis. */
export function pricePerGram(s: Spool): number | null {
  return s.price != null && s.price > 0 && s.netWeight > 0 ? s.price / s.netWeight : null
}

/** Durchschnittspreis je Gramm je Material (nur Spulen mit Preis). */
export function averagePrices(spools: Spool[]): Map<string, number> {
  const sum = new Map<string, { p: number; n: number }>()
  for (const s of spools) {
    const g = pricePerGram(s)
    if (g == null) continue
    const k = s.material.toUpperCase()
    const e = sum.get(k) ?? { p: 0, n: 0 }
    e.p += g
    e.n++
    sum.set(k, e)
  }
  return new Map([...sum].map(([k, v]) => [k, v.p / v.n]))
}

export function energyCost(sec: number, st: Pick<Settings, 'energyPrice' | 'printWatts'>): number {
  return st.energyPrice > 0 ? (st.printWatts / 1000) * (sec / 3600) * st.energyPrice : 0
}

export interface FileCost {
  material: number
  energy: number
  total: number
  /** Ein Teil des Materials ist mit dem Durchschnittspreis geschätzt. */
  estimated: boolean
  /** Für mindestens ein Filament gibt es gar keinen Preis. */
  unknown: boolean
}

/**
 * Kosten vor dem Druck: je Filament der Preis der passendsten Spule im Bestand (gleiches Material, ähnliche Farbe),
 * sonst der Durchschnittspreis des Materials. Dazu Strom über die geschätzte Druckzeit.
 */
// Aktive Spulen mit Preis je Material, einmal je Spulenliste: sonst prüft jede Datei jedes Filament gegen jede Spule
const pricedCache = new WeakMap<Spool[], Map<string, Spool[]>>()
function pricedOfType(spools: Spool[], type: string): Spool[] {
  let m = pricedCache.get(spools)
  if (!m) pricedCache.set(spools, (m = new Map()))
  const key = type.toUpperCase()
  let list = m.get(key)
  if (!list) m.set(key, (list = spools.filter((s) => s.status === 'active' && sameType(s.material, type) && pricePerGram(s) != null)))
  return list
}

export function fileCost(needs: FilamentUse[], printSec: number | null | undefined, spools: Spool[], st: Settings, avg = averagePrices(spools)): FileCost | null {
  const used = needs.filter((n) => n.grams > 0)
  if (!used.length && !printSec) return null
  let material = 0
  let estimated = false
  let unknown = false
  for (const n of used) {
    const best = pricedOfType(spools, n.type)
      .map((s) => ({ s, d: Math.min(...s.colors.map((c) => colorDistance(c, n.color))), gap: supportGap(s.material, n.type, s.variant) }))
      .sort((a, b) => a.d + a.gap - b.d - b.gap)[0]
    if (best && best.d < 40) material += pricePerGram(best.s)! * n.grams
    else {
      const a = avg.get(n.type.toUpperCase()) ?? [...avg].find(([k]) => sameType(k, n.type))?.[1]
      if (a != null) { material += a * n.grams; estimated = true } else unknown = true
    }
  }
  const energy = energyCost(printSec ?? 0, st)
  return { material, energy, total: material + energy, estimated, unknown }
}

// ------------------------------------------------------------------ Reicht die Spule?

export interface SlotCheck {
  need: FilamentUse
  tray: TrayState | null
  spool: Spool | null
  /** Rest im Fach in Gramm (Spule oder AMS-Prozent); null = unbekannt. */
  remaining: number | null
  enough: boolean | null
  /** Fach mit gleichem Material und ähnlicher Farbe, auf das der Drucker bei leerer Spule wechseln kann. */
  backup: TrayState | null
  backupSpool: Spool | null
}

function trayGrams(t: TrayState, s: Spool | null): number | null {
  if (s) return s.remaining
  if (t.remain >= 0 && t.weight) return (t.weight * t.remain) / 100
  return null
}

/** Prüft, ob die geladenen Fächer eines Druckers für die Filamente einer Datei reichen. */
/** used: was frühere Dateien der Warteschlange aus einem Fach schon brauchen (Gramm je Fach). */
export function checkSlots(needs: FilamentUse[], printer: PrinterStatus | null | undefined, spoolsById: Map<string, Spool>, used?: Map<string, number>): SlotCheck[] {
  if (!printer) return []
  const trays = [...printer.ams.flatMap((a) => a.trays), ...printer.external].filter((t) => !t.empty)
  const taken = new Set<string>()
  return needs.filter((n) => n.grams > 0).map((need) => {
    const cands = trays
      .filter((t) => sameType(t.type, need.type))
      .map((t) => ({ t, d: Math.min(...(t.colors.length ? t.colors : [t.color]).map((c) => colorDistance(c, need.color))), gap: supportGap(t.type, need.type) }))
      .filter((c) => c.d < 40)
      .sort((a, b) => a.d + a.gap - b.d - b.gap)
    const main = cands.find((c) => !taken.has(c.t.slot))
    if (!main) return { need, tray: null, spool: null, remaining: null, enough: null, backup: null, backupSpool: null }
    taken.add(main.t.slot)
    const spool = main.t.spoolId ? spoolsById.get(main.t.spoolId) ?? null : null
    const raw = trayGrams(main.t, spool)
    const remaining = raw == null ? null : Math.max(0, raw - (used?.get(main.t.slot) ?? 0))
    const enough = remaining == null ? null : remaining >= need.grams
    const other = cands.find((c) => c.t.slot !== main.t.slot && c.gap === main.gap && c.t.amsId < 128 && main.t.amsId < 128)
    const backupSpool = other?.t.spoolId ? spoolsById.get(other.t.spoolId) ?? null : null
    return { need, tray: main.t, spool, remaining, enough, backup: other?.t ?? null, backupSpool }
  })
}

// ------------------------------------------------------------------ Nachkauf-Prognose

export interface Forecast {
  key: string
  spools: Spool[]
  remaining: number
  /** Verbrauch in Gramm je Tag im Beobachtungszeitraum. */
  perDay: number
  /** Tage bis leer; null = kein Verbrauch im Zeitraum. */
  days: number | null
}

export const sortKey = (s: Spool) => `${s.brand}|${s.material}|${s.variant}|${s.colorName}`.toLowerCase()

/** Wann ist eine Sorte (Marke, Material, Variante, Farbe) aufgebraucht, gemessen am Verbrauch der letzten Tage? */
export function forecasts(spools: Spool[], usage: UsageEntry[], days: number, now = Date.now()): Map<string, Forecast> {
  const span = Math.max(7, days)
  const from = now - span * 86400000
  const byId = new Map(spools.map((s) => [s.id, s]))
  const used = new Map<string, number>()
  for (const u of usage) {
    if (!isConsumption(u)) continue
    if (new Date(u.at).getTime() < from) continue
    const s = byId.get(u.spoolId)
    if (!s) continue
    const k = sortKey(s)
    used.set(k, (used.get(k) ?? 0) + u.grams)
  }
  // Nicht den ganzen Zeitraum ansetzen, wenn die älteste Spule der Sorte jünger ist
  const out = new Map<string, Forecast>()
  // Älteste Spule je Sorte in einem Durchgang (vorher je Sorte über alle Spulen)
  const firstOf = new Map<string, number>()
  for (const s of spools) {
    const k = sortKey(s)
    const at = new Date(s.createdAt).getTime() || now
    if (at < (firstOf.get(k) ?? Infinity)) firstOf.set(k, at)
  }
  for (const s of spools.filter((x) => x.status === 'active')) {
    const k = sortKey(s)
    const f = out.get(k) ?? { key: k, spools: [], remaining: 0, perDay: 0, days: null }
    f.spools.push(s)
    f.remaining += s.remaining
    out.set(k, f)
  }
  for (const f of out.values()) {
    const g = Math.max(0, used.get(f.key) ?? 0)
    const first = firstOf.get(f.key) ?? now
    const window = Math.max(7, Math.min(span, (now - first) / 86400000))
    f.perDay = g / window
    f.days = f.perDay > 0.05 ? f.remaining / f.perDay : null
  }
  return out
}

// ------------------------------------------------------------------ Zeitplan

export interface PlanItem {
  path: string
  name: string
  start: Date
  end: Date
  sec: number
  /** Druck fällt (ganz oder teilweise) in die Ruhezeit. */
  quiet: boolean
}

function minutesOf(hhmm: string): number {
  const [h, m] = hhmm.split(':').map((x) => +x || 0)
  return h * 60 + m
}

/** Liegt ein Zeitpunkt in der Ruhezeit (über Mitternacht möglich)? */
export function inQuiet(d: Date, from: string, to: string): boolean {
  // Ein geleertes Zeitfeld: keine Ruhezeit, wie im Programm (InQuietTime)
  if (!from || !to) return false
  const m = d.getHours() * 60 + d.getMinutes()
  const a = minutesOf(from), b = minutesOf(to)
  return a === b ? false : a < b ? m >= a && m < b : m >= a || m < b
}

/** Überschneidet sich [start, end] mit einer Ruhezeit? In 15-Minuten-Schritten geprüft. */
export function overlapsQuiet(start: Date, end: Date, from: string, to: string): boolean {
  for (let t = start.getTime(); t <= end.getTime(); t += 15 * 60000) if (inQuiet(new Date(t), from, to)) return true
  return inQuiet(end, from, to)
}

/**
 * Wann wäre jede Datei der Warteschlange fertig, wenn sie nacheinander auf einem Drucker laufen?
 * Start: jetzt oder nach dem laufenden Druck; dazwischen die eingestellte Pause.
 */
export function planQueue(
  items: { path: string; name: string; sec: number | null }[],
  printer: PrinterStatus | null | undefined,
  st: Settings,
  now = new Date(),
): PlanItem[] {
  const gap = Math.max(0, st.planGapMin) * 60000
  let t = now.getTime()
  // Nur ein verbundener Drucker: ein getrennter meldet sonst seinen eingefrorenen letzten Stand
  if (printer?.link === 'online' && ['RUNNING', 'PAUSE', 'PREPARE'].includes(printer.stage)) t += printer.remainingMin * 60000 + gap
  const out: PlanItem[] = []
  for (const it of items) {
    const sec = it.sec ?? 0
    const start = new Date(t)
    const end = new Date(t + sec * 1000)
    out.push({ path: it.path, name: it.name, start, end, sec, quiet: st.planWarnQuiet && st.quietHours && sec > 0 && overlapsQuiet(start, end, st.quietFrom, st.quietTo) })
    // Ungeslicte Dateien lassen sich nicht drucken: für sie auch keine Pause
    t = end.getTime() + (sec > 0 ? gap : 0)
  }
  return out
}

// ------------------------------------------------------------------ Statistik

export interface GroupStat {
  name: string
  jobs: number
  failed: number
  grams: number
  cost: number
  hours: number
}

/** Fehlgeschlagen = Abbruch durch Fehler, als Ausschuss bewertet oder mit angegebenem Grund selbst abgebrochen. */
/** Fertig, und das steht fest (nicht nur vermutet, weil niemand das Ende sah) */
export const isFinished = (j: PrintJob) => j.result === 'finished' && !j.endOpen
export const isFailed = (j: PrintJob) => j.result === 'failed' || (j.result === 'finished' && j.rating === 'bad') || (j.result === 'cancelled' && !!j.failReason)

/** Fertig, fehlgeschlagen oder mit Grund abgebrochen. Ohne Grund Abgebrochenes sagt nichts. */
const isSettled = (j: PrintJob) => j.result !== 'running' && !j.endOpen && (j.result !== 'cancelled' || !!j.failReason)
/** Zählt für Quote und Gründe. Testdrucke nicht: von ihnen bleiben nur Filament, Zeit und Kosten. */
export const isRated = (j: PrintJob) => isSettled(j) && !j.test

/** Drucke nach Marke oder Material der verwendeten Spulen (ein Druck mit zwei Marken zählt bei beiden). */
export function groupJobs(jobs: PrintJob[], spoolsById: Map<string, Spool>, by: 'brand' | 'material' | 'sort', st: Settings): GroupStat[] {
  const m = new Map<string, GroupStat>()
  for (const j of jobs) {
    if (!isSettled(j)) continue
    const names = new Set<string>()
    for (const f of j.filaments) {
      const s = f.spoolId ? spoolsById.get(f.spoolId) : null
      const name = by === 'brand' ? s?.brand || '' : by === 'sort' ? (s ? [s.brand, s.material, s.variant].filter(Boolean).join(' ') : '') : s?.material || f.type || ''
      if (!name) continue
      names.add(name)
      const g = m.get(name) ?? { name, jobs: 0, failed: 0, grams: 0, cost: 0, hours: 0 }
      g.grams += f.grams
      if (s) g.cost += (pricePerGram(s) ?? 0) * f.grams
      m.set(name, g)
    }
    for (const n of names) {
      const g = m.get(n)!
      if (!j.test) g.jobs++
      if (!j.test && isFailed(j)) g.failed++
      g.hours += (j.durationSec ?? 0) / 3600 / names.size
    }
  }
  return [...m.values()].sort((a, b) => b.grams - a.grams)
}

/** Drucke je Düse, die beim Start im Drucker steckte (bei zwei Düsen zählt der Druck bei beiden). */
export function groupNozzles(jobs: PrintJob[], nozzles: Map<string, Nozzle>, title: (n: Nozzle) => string): GroupStat[] {
  const m = new Map<string, GroupStat>()
  for (const j of jobs) {
    if (!isSettled(j)) continue
    for (const id of new Set(j.nozzles ?? [])) {
      const n = nozzles.get(id)
      if (!n) continue
      const g = m.get(id) ?? { name: title(n), jobs: 0, failed: 0, grams: 0, cost: 0, hours: 0 }
      if (!j.test) g.jobs++
      if (!j.test && isFailed(j)) g.failed++
      g.hours += (j.durationSec ?? 0) / 3600
      g.grams += j.filaments.reduce((a, f) => a + f.grams, 0)
      m.set(id, g)
    }
  }
  return [...m.values()].sort((a, b) => b.jobs - a.jobs)
}

/** Kosten und Drucke je Projekt (über den Dateipfad des Drucks). */
export function groupProjects(jobs: PrintJob[], projects: Map<string, string>, spoolsById: Map<string, Spool>, st: Settings): GroupStat[] {
  const m = new Map<string, GroupStat>()
  for (const j of jobs) {
    // Wie bei Marke und Material: abgebrochene Drucke zählen nicht, sonst bedeuten die Prozente zweierlei
    if (!isSettled(j) || !j.filePath) continue
    const p = projects.get(j.filePath.toLowerCase())
    if (!p) continue
    const g = m.get(p) ?? { name: p, jobs: 0, failed: 0, grams: 0, cost: 0, hours: 0 }
    if (!j.test) g.jobs++
    if (!j.test && isFailed(j)) g.failed++
    g.hours += (j.durationSec ?? 0) / 3600
    for (const f of j.filaments) {
      g.grams += f.grams
      const s = f.spoolId ? spoolsById.get(f.spoolId) : null
      if (s) g.cost += (pricePerGram(s) ?? 0) * f.grams
    }
    g.cost += energyCost(j.durationSec ?? 0, st)
    m.set(p, g)
  }
  return [...m.values()].sort((a, b) => b.cost - a.cost || b.jobs - a.jobs)
}

export interface YearReview {
  year: number
  jobs: number
  ok: number
  hours: number
  grams: number
  cost: number
  longest: PrintJob | null
  busiestMonth: [string, number] | null
  topMaterial: string | null
  topColor: string | null
  spoolsEmptied: number
  firstPrint: string | null
}

/** @param all alle Buchungen, wenn `usage` nur die eines Druckers sind: leer wurde eine Spule bei dem, der zuletzt mit ihr druckte */
export function yearReview(year: number, jobs: PrintJob[], usage: UsageEntry[], spools: Spool[], spoolsById: Map<string, Spool>, st: Settings, all = usage): YearReview {
  const y = String(year)
  const js = jobs.filter((j) => j.startedAt.startsWith(y) && j.result !== 'running')
  const us = usage.filter((u) => u.at.startsWith(y) && isConsumption(u))
  // Testdrucke brauchen Filament und Zeit, gezählt werden sie nicht: sonst wirkten sie wie misslungen
  const real = js.filter((j) => !j.test)
  const months = new Map<string, number>()
  for (const j of real) months.set(j.startedAt.slice(0, 7), (months.get(j.startedAt.slice(0, 7)) ?? 0) + 1)
  const mat = new Map<string, number>()
  const col = new Map<string, number>()
  let cost = 0
  for (const u of us) {
    const s = spoolsById.get(u.spoolId)
    if (!s) continue
    mat.set(s.material, (mat.get(s.material) ?? 0) + u.grams)
    col.set(s.colorName || s.colors[0], (col.get(s.colorName || s.colors[0]) ?? 0) + u.grams)
    cost += (pricePerGram(s) ?? 0) * u.grams
  }
  const hours = js.reduce((a, j) => a + (j.durationSec ?? 0), 0) / 3600
  cost += energyCost(hours * 3600, st)
  const top = (m: Map<string, number>) => [...m].sort((a, b) => b[1] - a[1])[0]?.[0] ?? null
  // Wann eine Spule leer wurde: letzte Buchung, nicht die letzte Änderung (Archivieren im Januar zählt nicht)
  const lastUse = new Map<string, string>()
  const lastPrint = new Map<string, UsageEntry>()
  for (const u of all) {
    if (u.grams <= 0) continue
    if ((lastUse.get(u.spoolId) ?? '') < u.at) lastUse.set(u.spoolId, u.at)
    if (u.kind === 'print' && (lastPrint.get(u.spoolId)?.at ?? '') < u.at) lastPrint.set(u.spoolId, u)
  }
  const own = all === usage ? null : new Set(usage)
  const emptiedHere = (s: Spool) => !own || !lastPrint.has(s.id) || own.has(lastPrint.get(s.id)!)
  return {
    year,
    jobs: real.length,
    ok: real.filter((j) => isFinished(j) && j.rating !== 'bad').length,
    hours,
    grams: Math.max(0, us.reduce((a, u) => a + u.grams, 0)),
    cost,
    longest: js.filter(isFinished).sort((a, b) => (b.durationSec ?? 0) - (a.durationSec ?? 0))[0] ?? null,
    busiestMonth: [...months].sort((a, b) => b[1] - a[1])[0] ?? null,
    topMaterial: top(mat),
    topColor: top(col),
    spoolsEmptied: spools.filter((s) => emptiedHere(s) && s.status !== 'active' && (lastUse.get(s.id) ?? s.updatedAt).startsWith(y) && s.remaining <= 1).length,
    firstPrint: js.map((j) => j.startedAt).sort()[0] ?? null,
  }
}

// ------------------------------------------------------------------ K-Wert

/** Düsendurchmesser wie der Drucker ihn meldet, als "0.4"; bei zwei Düsen der der gefragten Seite. */
export function nozzleOf(p: PrinterStatus | null | undefined, extruder?: number | null): string {
  const own = extruder == null ? null : p?.nozzles?.find((n) => n.id === extruder)?.diameter
  const raw = (own || p?.nozzleDiameter) ?? p?.nozzles?.find((n) => n.diameter)?.diameter ?? '0.4'
  const d = parseFloat(String(raw))
  return d > 0 ? String(+d.toFixed(2)) : '0.4'
}

/** Düse als Schlüssel wie im Programm („0.4“, „0.25“); Komma und Nullen am Ende erlaubt. '' = ungültig. */
export function normNozzle(raw: string | number | null | undefined): string {
  const d = parseFloat(String(raw ?? '').trim().replace(',', '.'))
  return Number.isFinite(d) && d > 0 && d < 5 ? String(+d.toFixed(2)) : ''
}

/** Gespeicherter K-Wert einer Spule für Drucker und Düse: von Hand vor gelernt, dann genau diese Seite vor „beide“ (wie im Programm). */
export function savedK(s: Spool | null | undefined, printerId: string, nozzle: string, extruder?: number | null) {
  const n = normNozzle(nozzle)
  const side = extruder ?? null
  // Ohne gefragte Seite: erst der für beide, dann die Hauptdüse
  const rank = (e: PaEntry) => (side == null ? e.extruder ?? -1 : (e.source === 'manual' ? 0 : 2) + (e.extruder === side ? 0 : 1))
  return s?.pa?.filter((e) => e.printerId === printerId && normNozzle(e.nozzle) === n && (side == null || e.extruder == null || e.extruder === side))
    .sort((a, b) => rank(a) - rank(b))[0] ?? null
}

export interface StocktakeView {
  /** Erwartete Spulen: am Ort (oder alle), dazu, was sonst noch auftauchte. */
  expected: number
  missing: Spool[]
  found: { spool: Spool; item: StocktakeItem }[]
  /** Gewogen und deutlich daneben: mindestens 20 g und 5 % der Spule. */
  off: { spool: Spool; item: StocktakeItem }[]
  weighed: number
  moved: number
}

/** Stand der laufenden Inventur. Was im Drucker steckt, wird nicht gesucht. */
export function stocktakeView(d: AppState): StocktakeView {
  const st = d.stocktake
  if (!st) return { expected: 0, missing: [], found: [], off: [], weighed: 0, moved: 0 }
  const items = new Map(st.items.map((i) => [i.spoolId, i]))
  const loaded = new Set(d.slotLinks.map((l) => l.spoolId))
  const at = st.location.trim().toLowerCase()
  const missing = d.spools
    .filter((s) => s.status === 'active' && !items.has(s.id) && !loaded.has(s.id) && (!at || s.location.trim().toLowerCase() === at))
    .sort((a, b) => a.number - b.number)
  const byId = new Map(d.spools.map((s) => [s.id, s]))
  const found = st.items
    .filter((i) => byId.has(i.spoolId))
    .map((item) => ({ item, spool: byId.get(item.spoolId)! }))
    .sort((a, b) => b.item.at.localeCompare(a.item.at))
  const off = found
    .filter(({ item, spool }) => item.weighed && Math.abs(item.after - item.before) >= Math.max(20, spool.netWeight * 0.05))
    .sort((a, b) => Math.abs(b.item.after - b.item.before) - Math.abs(a.item.after - a.item.before))
  return {
    expected: missing.length + found.length,
    missing,
    found,
    off,
    weighed: found.filter((f) => f.item.weighed).length,
    moved: found.filter((f) => f.item.from != null).length,
  }
}
