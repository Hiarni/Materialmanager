// Markenliste für alle Auswahlfelder: Favoriten zuerst, der Rest alphabetisch
import { app } from './state.svelte'
import { BRAND_NAMES } from './filaments'
import type { EmptySpool, ShoppingItem } from './types'

export const sameBrand = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase()

export function isFavorite(name: string): boolean {
  return app.data.brands.some((b) => b.favorite && sameBrand(b.name, name))
}

/** Reihenfolge überall gleich: Favoriten oben, sonst A bis Z ohne Rücksicht auf Groß- und Kleinschreibung. */
export function byBrand(a: string, b: string): number {
  return Number(isFavorite(b)) - Number(isFavorite(a)) || a.localeCompare(b, 'de', { sensitivity: 'base' })
}

/** Alle Marken: eigene, die an Spulen stehen und die bekannten. Die eigene Schreibweise gewinnt. */
export function allBrands(): string[] {
  const seen = new Map<string, string>()
  for (const n of [...app.data.brands.map((b) => b.name), ...app.data.spools.map((s) => s.brand), ...BRAND_NAMES]) {
    const name = n.trim()
    if (name && !seen.has(name.toLowerCase())) seen.set(name.toLowerCase(), name)
  }
  return [...seen.values()].sort(byBrand)
}

/** Schreibweise der eigenen Marke, wenn es sie schon gibt („Sunlu“ im Bestand, „SUNLU“ in der Filament-Liste). */
export function ownSpelling(name: string): string {
  return app.data.brands.find((b) => sameBrand(b.name, name))?.name ?? name
}

/** Wie Shopping.TakeEmpty: die eigene Marke, dazu Mehrwegspulen von Bambu Lab und solche ohne Marke. */
export const fitsAll = (e: EmptySpool) => !e.brand.trim() || e.brand.toLowerCase().includes('bambu')
export function emptyFor(list: EmptySpool[], brand: string, needCount = true): EmptySpool | undefined {
  const ok = list.filter((e) => e.reusable && (!needCount || e.count > 0))
  return ok.find((e) => sameBrand(e.brand, brand)) ?? ok.find(fitsAll)
}

/** Für wie viele offene Refills der Einkaufsliste fehlt eine leere Spule? Erst die der eigenen Marke, dann die für alle. */
export function lackingSpools(items: ShoppingItem[], empties: EmptySpool[]): number {
  const left = empties.filter((e) => e.reusable && e.count > 0).map((e) => ({ e, n: e.count }))
  const need = new Map<string, number>()
  for (const x of items) if (x.status !== 'bought' && x.mount === 'refill') need.set(x.brand.trim().toLowerCase(), (need.get(x.brand.trim().toLowerCase()) ?? 0) + x.quantity)
  const take = (n: number, ok: (e: EmptySpool) => boolean) => {
    for (const l of left) {
      if (!n) break
      if (!ok(l.e)) continue
      const k = Math.min(n, l.n)
      l.n -= k
      n -= k
    }
    return n
  }
  const rest = [...need].map(([brand, n]) => take(n, (e) => sameBrand(e.brand, brand)))
  return rest.reduce((a, n) => a + take(n, fitsAll), 0)
}
