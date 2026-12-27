import type { Spool } from './types'

/** Ein Einkauf: gleiche Spulen vom selben Tag aus demselben Shop zusammengefasst. */
export interface Purchase {
  date: string
  shop: string
  perKg: number
  count: number
  mount: 'spool' | 'refill'
}

export interface PriceHistory {
  purchases: Purchase[]
  low: Purchase
  last: Purchase
  /** Mittlerer bezahlter Preis je kg; ein einzelnes Angebot verschiebt ihn kaum. */
  usual: number
  /** Je Shop der letzte und der günstigste Preis. */
  shops: { shop: string; last: Purchase; low: number; count: number }[]
}

export interface Wanted {
  brand: string
  material: string
  variant: string
  mount?: string
}

const key = (x: Wanted) => [x.brand, x.material, x.variant].map((v) => (v ?? '').trim().toLowerCase()).join('|')
const mountOf = (x: { mount?: string }) => (x.mount === 'refill' ? 'refill' : 'spool')

/** Bezahlte Preise einer Sorte aus dem Bestand samt Archiv. Refills kosten weniger, darum nur mit ihresgleichen verglichen. */
export function priceHistory(want: Wanted, spools: Spool[], except?: string): PriceHistory | null {
  const m = new Map<string, Purchase>()
  for (const s of spools) {
    if (s.id === except || s.price == null || !(s.price > 0) || !(s.netWeight > 0) || key(s) !== key(want) || mountOf(s) !== mountOf(want)) continue
    const p: Purchase = { date: (s.purchaseDate || s.createdAt).slice(0, 10), shop: s.shop.trim(), perKg: (s.price / s.netWeight) * 1000, count: 1, mount: mountOf(s) }
    const k = `${p.date}|${p.shop.toLowerCase()}|${p.perKg.toFixed(2)}`
    const old = m.get(k)
    if (old) old.count++
    else m.set(k, p)
  }
  const purchases = [...m.values()].sort((a, b) => b.date.localeCompare(a.date))
  if (!purchases.length) return null
  const sorted = purchases.map((p) => p.perKg).sort((a, b) => a - b)
  const mid = sorted.length >> 1
  const shops = new Map<string, PriceHistory['shops'][number]>()
  for (const p of purchases) {
    const k = p.shop.toLowerCase()
    const x = shops.get(k)
    if (x) {
      x.low = Math.min(x.low, p.perKg)
      x.count += p.count
    } else shops.set(k, { shop: p.shop, last: p, low: p.perKg, count: p.count })
  }
  return {
    purchases,
    last: purchases[0],
    low: purchases.reduce((a, p) => (p.perKg < a.perKg ? p : a)),
    usual: sorted.length % 2 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2,
    shops: [...shops.values()].sort((a, b) => a.last.perKg - b.last.perKg),
  }
}

export type Verdict = 'best' | 'good' | 'usual' | 'high'

/** Ist der Preis gut? pct: Abstand zum üblichen in Prozent (negativ = günstiger). */
export function judgePrice(price: number | null | undefined, netWeight: number, h: PriceHistory | null): { verdict: Verdict; pct: number } | null {
  if (!h || price == null || !(price > 0) || !(netWeight > 0)) return null
  const perKg = (price / netWeight) * 1000
  const pct = Math.round((perKg / h.usual - 1) * 100)
  if (perKg < h.low.perKg - 0.005) return { verdict: 'best', pct }
  return { verdict: pct <= -5 ? 'good' : pct >= 5 ? 'high' : 'usual', pct }
}
