import type { FilamentUse, PrinterStatus } from './types'
import { sameType, supportGap } from './match'
import { colorDistance } from './util'

/** Ein Filament, wie es von Hand in ein Fach kommt. */
export interface Fila {
  type: string
  color: string
}

export interface SwapItem {
  path: string
  needs: FilamentUse[]
  /** Bleibt an seinem Platz: geplant, läuft gerade oder nicht geslict. */
  fixed?: boolean
}

export interface SwapPlan {
  /** Je Datei, was davor eingelegt werden muss. */
  loads: Map<string, Fila[]>
  count: number
}

const same = (a: Fila, b: Fila) => sameType(a.type, b.type) && supportGap(a.type, b.type) === 0 && colorDistance(a.color, b.color) < 40

function trays(printer: PrinterStatus | null | undefined): { slots: number; loaded: Fila[]; outside: Fila[] } {
  const ams = printer?.ams.flatMap((a) => a.trays) ?? []
  // Ohne AMS zählt die Spule außen; ohne Meldung vom Drucker ein AMS mit vier Fächern annehmen
  const all = ams.length ? ams : (printer?.external ?? [])
  const filled = (list: typeof all) => list.filter((t) => !t.empty).map((t) => ({ type: t.type, color: t.color }))
  // Neben einem AMS steckt die Spule außen einfach dauernd: nie nachzuladen, belegt kein Fach
  return { slots: all.length || 4, loaded: filled(all), outside: ams.length ? filled(printer?.external ?? []) : [] }
}

/** Jedes Filament als Nummer: gleiche Sorte und Farbe ist dieselbe Spule. */
function index(items: SwapItem[], loaded: Fila[], outside: Fila[]) {
  const all: Fila[] = []
  const id = (f: Fila) => {
    const i = all.findIndex((x) => same(x, f))
    return i >= 0 ? i : all.push({ type: f.type, color: f.color }) - 1
  }
  const start = [...new Set(loaded.map(id))]
  const always = new Set(outside.map(id))
  return { all, start, needs: items.map((x) => [...new Set(x.needs.filter((n) => n.grams > 0).map(id))].filter((f) => !always.has(f))) }
}

/** Einlegen in dieser Reihenfolge; heraus kommt immer, was am längsten nicht mehr gebraucht wird. */
function simulate(order: number[], needs: number[][], start: number[], slots: number): { count: number; loads: number[][] } {
  let inside = [...start]
  let count = 0
  const loads = order.map((o, pos) => {
    const fresh = needs[o].filter((f) => !inside.includes(f))
    const next = (f: number) => {
      const i = order.findIndex((x, j) => j > pos && needs[x].includes(f))
      return i < 0 ? Infinity : i
    }
    for (const f of fresh) {
      if (inside.length >= slots) {
        const out = inside.filter((x) => !needs[o].includes(x)).sort((a, b) => next(b) - next(a))[0]
        if (out != null) inside = inside.filter((x) => x !== out)
      }
      inside.push(f)
    }
    count += fresh.length
    return fresh
  })
  return { count, loads }
}

/** Bringt die genannten Dateien in diese Reihenfolge; was inzwischen dazukam, behält seinen Platz. */
export function reorder(now: string[], wanted: string[]): string[] {
  const known = wanted.filter((p) => now.includes(p))
  let k = 0
  return now.map((p) => (known.includes(p) ? known[k++] : p))
}

/** Was in der jetzigen Reihenfolge vor welchem Druck einzulegen ist. */
export function planSwaps(items: SwapItem[], printer: PrinterStatus | null | undefined): SwapPlan {
  const { slots, loaded, outside } = trays(printer)
  const { all, start, needs } = index(items, loaded, outside)
  const r = simulate(items.map((_, i) => i), needs, start, slots)
  return { count: r.count, loads: new Map(items.map((x, i) => [x.path, r.loads[i].map((f) => all[f])])) }
}

/**
 * Reihenfolge mit weniger Handgriffen, oder null, wenn die jetzige schon so gut ist.
 * Verschiebt immer eine Datei, solange das etwas spart: findet nicht immer das Allerbeste, ändert aber auch nur, was sich lohnt.
 */
export function fewerSwaps(items: SwapItem[], printer: PrinterStatus | null | undefined): { paths: string[]; count: number } | null {
  const free = items.map((x, i) => (x.fixed ? -1 : i)).filter((i) => i >= 0)
  if (free.length < 2 || free.length > 80) return null
  const { slots, loaded, outside } = trays(printer)
  const { start, needs } = index(items, loaded, outside)
  // Feste Dateien behalten ihren Platz, die anderen füllen die Lücken der Reihe nach
  const full = (part: number[]) => {
    let k = 0
    return items.map((x, i) => (x.fixed ? i : part[k++]))
  }
  // Bei gleich vielen Handgriffen zählt, wie wenig sich verschiebt
  const cost = (part: number[]) => simulate(full(part), needs, start, slots).count + part.reduce((sum, x, i) => sum + Math.abs(free.indexOf(x) - i), 0) * 1e-4
  // Lange Listen: nach einem Moment gilt das bis dahin Beste, die Oberfläche soll nicht stocken
  const until = performance.now() + 80
  const climb = (from: number[]) => {
    let best = from, c = cost(from)
    for (let round = 0; round < 12 && c > 0 && performance.now() < until; round++) {
      let better: number[] | null = null
      for (let a = 0; a < best.length && performance.now() < until; a++)
        for (let b = 0; b < best.length; b++) {
          if (a === b) continue
          const next = [...best]
          next.splice(b, 0, next.splice(a, 1)[0])
          const n = cost(next)
          if (n < c) { better = next; c = n }
        }
      if (!better) break
      best = better
    }
    return { best, c }
  }
  // Zweiter Anlauf: immer die Datei als nächste, für die am wenigsten fehlt
  const greedy: number[] = []
  let inside = [...start]
  const rest = [...free]
  while (rest.length) {
    rest.sort((x, y) => needs[x].filter((f) => !inside.includes(f)).length - needs[y].filter((f) => !inside.includes(f)).length || x - y)
    const n = rest.shift()!
    greedy.push(n)
    inside = [...new Set([...needs[n], ...inside])].slice(0, Math.max(slots, needs[n].length))
  }
  const now = cost(free)
  const [b, a] = [climb(greedy), climb(free)]
  const win = a.c <= b.c ? a : b
  return Math.floor(win.c) < Math.floor(now) ? { paths: full(win.best).map((i) => items[i].path), count: Math.floor(win.c) } : null
}
