// Eigene Grundliste gängiger Filamente mit Shop-Verweisen.
// Farbwerte sind Näherungen für die Anzeige, Leergewichte typische Werte (beim ersten Wiegen prüfen).
import type { Spool } from './types'
import { t } from './i18n.svelte'

export interface CatalogEntry {
  key: string
  brand: string
  material: string
  variant: string
  colorName: string
  colors: string[]
  netWeight: number
  spoolWeight: number
}

interface Brand {
  name: string
  spool?: number
  home: string
  /** Suche im Hersteller-Shop; {q} wird ersetzt. Fehlt sie, öffnet der Link die Startseite. */
  search?: string
}

export const BRANDS: Record<string, Brand> = {
  'Bambu Lab': { name: 'Bambu Lab', spool: 250, home: 'https://eu.store.bambulab.com/', search: 'https://eu.store.bambulab.com/search?q={q}' },
  SUNLU: { name: 'SUNLU', spool: 165, home: 'https://www.sunlu.com/' },
  eSUN: { name: 'eSUN', spool: 224, home: 'https://www.esun3d.com/' },
  Polymaker: { name: 'Polymaker', spool: 140, home: 'https://shop.polymaker.com/', search: 'https://shop.polymaker.com/search?q={q}' },
  ELEGOO: { name: 'ELEGOO', spool: 150, home: 'https://eu.elegoo.com/', search: 'https://eu.elegoo.com/search?q={q}' },
  Prusament: { name: 'Prusament', spool: 200, home: 'https://www.prusa3d.com/category/prusament/' },
  Jayo: { name: 'Jayo', spool: 140, home: 'https://www.jayo3d.com/', search: 'https://www.jayo3d.com/search?q={q}' },
  Overture: { name: 'Overture', spool: 160, home: 'https://overture3d.com/', search: 'https://overture3d.com/search?q={q}' },
  Kingroon: { name: 'Kingroon', spool: 150, home: 'https://www.kingroon.com/', search: 'https://www.kingroon.com/search?q={q}' },
  Geeetech: { name: 'Geeetech', spool: 170, home: 'https://geeetech.com/' },
  Extrudr: { name: 'Extrudr', spool: 230, home: 'https://www.extrudr.com/de/' },
  'Das Filament': { name: 'Das Filament', spool: 250, home: 'https://www.dasfilament.de/' },
  Fiberlogy: { name: 'Fiberlogy', spool: 250, home: 'https://fiberlogy.com/en/' },
  ColorFabb: { name: 'ColorFabb', spool: 250, home: 'https://colorfabb.com/' },
  // Leergewicht unbekannt: gilt der Standard, bis die erste Spule gewogen ist
  Anycubic: { name: 'Anycubic', home: 'https://store.anycubic.com/' },
  Creality: { name: 'Creality', home: 'https://store.creality.com/' },
  Tinmorry: { name: 'Tinmorry', home: 'https://tinmorry.com/' },
}

/** Alle Marken für die Vorschlagsliste: die mit Shop-Angaben oben plus weitere bekannte Namen. */
export const BRAND_NAMES: string[] = [
  ...Object.keys(BRANDS),
  'Fillamentum', '3DJake', 'Eryone', 'Formfutura', 'Spectrum', 'Devil Design',
  'Azurefilm', 'add:north', 'Recreus', 'Inland', 'Hatchbox', 'Atomic',
].sort((a, b) => a.localeCompare(b, 'de', { sensitivity: 'base' }))

type C = [string, string]

const BASIC: C[] = [
  ['Weiß', '#F4F4F2'], ['Schwarz', '#161616'], ['Grau', '#8E9089'], ['Silber', '#A6A9AA'], ['Rot', '#C8352A'], ['Orange', '#F07A1A'],
  ['Gelb', '#F2D03B'], ['Grün', '#2FA35A'], ['Blau', '#2C5BD6'], ['Lila', '#7650C8'], ['Pink', '#E8609A'], ['Braun', '#7D5A44'],
]
const SHORT: C[] = [['Weiß', '#F4F4F2'], ['Schwarz', '#161616'], ['Grau', '#8E9089'], ['Rot', '#C8352A'], ['Blau', '#2C5BD6'], ['Orange', '#F07A1A']]
const SILK: C[] = [['Gold', '#D8A94A'], ['Silber', '#C0C4C8'], ['Kupfer', '#B87333'], ['Bronze', '#8C7853'], ['Blau', '#3A6FD8'], ['Rosa', '#E7A3B5'], ['Grün', '#3FA36B'], ['Lila', '#8E5CC9']]
const MATTE: C[] = [['Elfenbein', '#EDE8DA'], ['Anthrazit', '#2E2F31'], ['Aschgrau', '#9B9EA0'], ['Terrakotta', '#B5583A'], ['Scharlachrot', '#B3262B'], ['Mandarine', '#F08A2C'], ['Zitronengelb', '#F2D447'], ['Grasgrün', '#5FA24A'], ['Dunkelgrün', '#2F4F3A'], ['Eisblau', '#A9D3E8'], ['Marineblau', '#1F3A66'], ['Flieder', '#B49FD6'], ['Sakura-Rosa', '#EFB7C4'], ['Wüstensand', '#D6BE97'], ['Latte-Braun', '#A9825F']]
const BLACK: C[] = [['Schwarz', '#1E1F21']]

const LINES: [string, string, string, C[], number?][] = [
  // Bambu Lab
  ['Bambu Lab', 'PLA', 'Basic', [
    ['Jade-Weiß', '#FFFFFF'], ['Schwarz', '#000000'], ['Grau', '#8E9089'], ['Hellgrau', '#D1D3D5'], ['Dunkelgrau', '#545454'], ['Silber', '#A6A9AA'],
    ['Rot', '#C12E1F'], ['Kastanienrot', '#9D2235'], ['Orange', '#FF6A13'], ['Kürbisorange', '#FF9016'], ['Gelb', '#F4EE2A'], ['Sonnenblumengelb', '#FEC600'],
    ['Bambu-Grün', '#00AE42'], ['Mistelgrün', '#3F8E43'], ['Türkis', '#00B1B7'], ['Cyan', '#0086D6'], ['Kobaltblau', '#0056B8'], ['Blau', '#0A2989'],
    ['Blaugrau', '#5B6579'], ['Lila', '#5E43B7'], ['Indigo', '#482960'], ['Pink', '#F55A74'], ['Hot Pink', '#F5547C'], ['Magenta', '#EC008C'],
    ['Beige', '#F7E6DE'], ['Braun', '#9D432C'], ['Kakao', '#6F5034'], ['Gold', '#E4BD68'], ['Bronze', '#847D48'],
  ]],
  ['Bambu Lab', 'PLA', 'Matte', MATTE],
  ['Bambu Lab', 'PLA', 'Silk+', SILK],
  ['Bambu Lab', 'PLA', 'Basic Gradient', [['Arktis', '#7FD3E6'], ['Sonnenuntergang', '#F2994A'], ['Ozean', '#2D7DD2'], ['Bonbon', '#F58FB8']]],
  ['Bambu Lab', 'PLA', 'Tough+', SHORT],
  ['Bambu Lab', 'PLA-CF', '', BLACK],
  ['Bambu Lab', 'PETG', 'HF', [['Weiß', '#F4F4F2'], ['Schwarz', '#161616'], ['Grau', '#8E9089'], ['Rot', '#C8352A'], ['Orange', '#F47A20'], ['Gelb', '#F2D03B'], ['Grün', '#2FA35A'], ['Blau', '#2C5BD6'], ['Dunkelblau', '#1F3A66'], ['Creme', '#EFE6D2']]],
  ['Bambu Lab', 'PETG', 'Translucent', [['Klar', '#E8EEF2'], ['Orange', '#F5A15A'], ['Blau', '#7FA9E0'], ['Grün', '#8FD3A6'], ['Lila', '#B79BE0']]],
  ['Bambu Lab', 'PETG-CF', '', BLACK],
  ['Bambu Lab', 'ABS', '', SHORT],
  ['Bambu Lab', 'ASA', '', [['Weiß', '#F4F4F2'], ['Schwarz', '#161616'], ['Grau', '#8E9089']]],
  ['Bambu Lab', 'TPU', '95A HF', [['Schwarz', '#161616'], ['Weiß', '#F4F4F2'], ['Grau', '#8E9089'], ['Rot', '#C8352A'], ['Blau', '#2C5BD6']]],
  ['Bambu Lab', 'PA6-CF', '', BLACK],
  ['Bambu Lab', 'PAHT-CF', '', BLACK],
  ['Bambu Lab', 'PVA', 'Support', [['Natur', '#EFE9D6']], 500],
  // Sunlu
  ['SUNLU', 'PLA', '', BASIC],
  ['SUNLU', 'PLA', 'Meta', [['Weiß', '#F4F4F2'], ['Schwarz', '#161616'], ['Grau', '#8E9089'], ['Mintgrün', '#91E3B5'], ['Himmelblau', '#8BC6EC'], ['Rosa', '#F5B6CD']]],
  ['SUNLU', 'PLA', 'Matte', SHORT],
  ['SUNLU', 'PLA', 'Silk', SILK],
  ['SUNLU', 'PETG', '', [...SHORT, ['Transparent', '#E8EEF2']]],
  ['SUNLU', 'TPU', '', [['Schwarz', '#161616'], ['Weiß', '#F4F4F2'], ['Transparent', '#E8EEF2']]],
  // eSun
  ['eSUN', 'PLA+', '', [...BASIC, ['Hellgrau', '#C8C8C8'], ['Feuerrot', '#D3261C']]],
  ['eSUN', 'PETG', '', [...SHORT, ['Transparent', '#E8EEF2']]],
  ['eSUN', 'ABS+', '', SHORT],
  ['eSUN', 'PLA', 'Matte', SHORT],
  // Polymaker
  ['Polymaker', 'PLA', 'PolyTerra', [['Kohle', '#2E2F31'], ['Elfenbein', '#EDE8DA'], ['Sand', '#D4B98C'], ['Waldgrün', '#3E5B3A'], ['Saphir', '#2C4E9C'], ['Lava', '#C2402A'], ['Fossilgrau', '#8B8C86'], ['Rosé', '#E3A6A1']]],
  ['Polymaker', 'PLA', 'PolyLite', BASIC],
  ['Polymaker', 'PETG', 'PolyLite', SHORT],
  ['Polymaker', 'ASA', 'PolyLite', [['Weiß', '#F4F4F2'], ['Schwarz', '#161616'], ['Grau', '#8E9089']]],
  ['Polymaker', 'PLA', 'Panchroma Matte', MATTE.slice(0, 8)],
  // Elegoo
  ['ELEGOO', 'PLA', '', BASIC],
  ['ELEGOO', 'PLA+', '', SHORT],
  ['ELEGOO', 'PLA', 'Rapid', SHORT],
  ['ELEGOO', 'PETG', '', SHORT],
  // Prusament
  ['Prusament', 'PLA', '', [['Jet Black', '#121212'], ['Signal White', '#F2F2F0'], ['Galaxy Black', '#1C1C24'], ['Prusa Orange', '#FA6831'], ['Lipstick Red', '#C21E3A'], ['Azure Blue', '#2F6BD1'], ['Pearl Mouse', '#8C8C8C']]],
  ['Prusament', 'PETG', '', [['Jet Black', '#121212'], ['Signal White', '#F2F2F0'], ['Prusa Orange', '#FA6831'], ['Urban Grey', '#6D6E71'], ['Clear', '#E8EEF2']]],
  ['Prusament', 'ASA', '', [['Jet Black', '#121212'], ['Signal White', '#F2F2F0'], ['Prusa Orange', '#FA6831']], 850],
  // Weitere
  ['Jayo', 'PLA', '', BASIC],
  ['Jayo', 'PLA', 'Silk', SILK],
  ['Jayo', 'PETG', '', SHORT],
  ['Overture', 'PLA', '', BASIC],
  ['Overture', 'PLA', 'Matte', SHORT],
  ['Overture', 'PETG', '', SHORT],
  ['Kingroon', 'PLA', '', SHORT],
  ['Kingroon', 'PETG', '', SHORT],
  ['Geeetech', 'PLA', '', SHORT],
  ['Geeetech', 'PLA', 'Silk', SILK],
  ['Extrudr', 'PLA', 'NX2', SHORT, 1100],
  ['Extrudr', 'PETG', '', [...SHORT, ['Petrol', '#1F6F78']], 1100],
  ['Das Filament', 'PLA', '', BASIC],
  ['Das Filament', 'PETG', '', SHORT],
  ['Fiberlogy', 'PLA', 'Easy PLA', SHORT, 850],
  ['Fiberlogy', 'PETG', 'Easy PET-G', SHORT, 850],
  ['ColorFabb', 'PLA', 'PLA/PHA', SHORT, 750],
]

export const CATALOG: CatalogEntry[] = LINES.flatMap(([brand, material, variant, colors, net]) =>
  colors.map(([colorName, hex]) => ({
    key: `${brand}|${material}|${variant}|${colorName}`,
    brand, material, variant, colorName, colors: [hex],
    netWeight: net ?? 1000, spoolWeight: BRANDS[brand]?.spool ?? 250,
  })),
)

function fill(tpl: string, q: string) {
  return tpl.replace('{q}', encodeURIComponent(q).replace(/%20/g, '+'))
}

/** Preisvergleich als Ausweichlösung, wenn es keinen Hersteller-Shop gibt. */
/** Leergewicht der Marke laut Liste, null bei unbekannter Marke. */
export function catalogSpoolWeight(brand: string): number | null {
  const b = brand.trim().toLowerCase()
  return Object.entries(BRANDS).find(([k]) => k.toLowerCase() === b)?.[1].spool ?? null
}

export function compareUrl(q: string): string {
  return fill('https://geizhals.de/?fs={q}', q)
}

/** Shop-Link für eine Spule oder einen Listeneintrag: eigener Link, sonst Hersteller-Shop, sonst Preisvergleich. */
export function shopUrlFor(s: Pick<Spool, 'brand' | 'material' | 'variant' | 'colorName'> & { shopUrl?: string }): { url: string; label: string } {
  // Eingetragene Links ohne https:// („amazon.de/…“) ergänzen statt sie still zu übergehen.
  const own = s.shopUrl?.trim() ?? ''
  const url = /^https?:\/\//i.test(own) ? own : /^[\w-]+(\.[\w-]+)+(\/|$)/.test(own) ? 'https://' + own : ''
  if (url) {
    let host = ''
    try { host = new URL(url).hostname.replace(/^www\./, '') } catch {}
    return { url, label: host || t('Shop') }
  }
  const b = BRANDS[s.brand] ?? Object.values(BRANDS).find((x) => x.name.toLowerCase() === s.brand.trim().toLowerCase())
  const q = [s.material, s.variant, s.colorName].filter(Boolean).join(' ')
  if (b?.search && q) return { url: fill(b.search, q), label: t('{brand}-Shop', { brand: b.name }) }
  if (b) return { url: b.home, label: t('{brand}-Shop', { brand: b.name }) }
  return { url: compareUrl([s.brand, q].filter(Boolean).join(' ') + ' Filament'), label: t('Preisvergleich') }
}

/** Gängige Varianten (Sorten-Zusatz hinter dem Material). */
export const VARIANTS = ['Basic', 'Matte', 'Silk', 'Silk+', 'HF', 'Tough', 'Translucent', 'Galaxy', 'Sparkle', 'Metal', 'Marble', 'Wood', 'Glow', 'CF', 'GF', 'Pro', 'Gradient', 'Lite', 'Aero']

/** Sorten (Material + Variante) einer Marke aus der eingebauten Filament-Liste. */
export function catalogSorts(brand: string): { material: string; variant: string }[] {
  const seen = new Set<string>()
  const out: { material: string; variant: string }[] = []
  for (const c of CATALOG) {
    if (c.brand.toLowerCase() !== brand.trim().toLowerCase()) continue
    const k = `${c.material}|${c.variant}`
    if (seen.has(k)) continue
    seen.add(k)
    out.push({ material: c.material, variant: c.variant })
  }
  return out
}

/** Shop der Marke: eigener Link aus der Markenliste, sonst Hersteller-Shop, sonst Preisvergleich. */
export function brandShop(name: string, own?: string): { url: string; label: string } {
  return shopUrlFor({ brand: name, material: '', variant: '', colorName: '', shopUrl: own ?? '' })
}
