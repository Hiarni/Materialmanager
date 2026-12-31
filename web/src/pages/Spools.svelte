<script lang="ts">
  import { app, brandWeight } from '../lib/state.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import MountBadge from '../lib/components/MountBadge.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import DataTable, { type Column } from '../lib/components/DataTable.svelte'
  import EmptySpools from './EmptySpools.svelte'
  import { byBrand, isFavorite, sameBrand } from '../lib/brands'
  import type { Spool } from '../lib/types'
  import { grams, pct, spoolTitle, colorFamily, FAMILY_SWATCH, relative, money, pricePerKg, toCsv, today, lowLimit, date, kg } from '../lib/util'
  import { brandShop, catalogSorts } from '../lib/filaments'
  import { exportStudioProfile } from '../lib/fileActions.svelte'
  import { t, tn } from '../lib/i18n.svelte'

  let query = $state('')
  let material = $state<string | null>(app.spoolFilter?.material ?? null)
  let family = $state<string | null>(null)
  let status = $state<'active' | 'empties' | 'archived' | 'all'>('active')
  let location = $state<string>(app.spoolFilter?.location ?? '')
  let lowOnly = $state(app.spoolFilter?.low ?? false)
  let sort = $state<'used' | 'remaining' | 'brand' | 'material' | 'color' | 'number' | 'added'>('material')
  let brandSort = $state<'name' | 'count' | 'weight'>('name')
  let selected = $state<Set<string>>(new Set())
  let lastClicked: string | null = null
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)
  // Ein Filter von der Übersicht (z. B. „knapp“) zeigt alle Spulen, nicht die Marken
  let forceAll = $state(!!app.spoolFilter)
  app.spoolFilter = null
  // Von der Einkaufsliste oder der Suche aus: gleich zum Reiter mit den leeren Spulen
  $effect(() => {
    if (!app.showEmpties) return
    app.showEmpties = false
    status = 'empties'
  })

  const s = $derived(app.data.settings)
  const view = $derived(s.spoolView)
  const cardSize = $derived(s.spoolCardSize || 184)
  const browse = $derived(forceAll || query.trim() ? 'all' : s.spoolBrowse)
  const isLowSpool = (x: Spool) => x.status === 'active' && x.remaining < lowLimit(x, s)
  const daysText = (d: number | null | undefined) => d == null ? '–' : d < 1 ? t('heute') : d < 14 ? t('{n} Tagen', { n: Math.round(d) }) : d < 90 ? t('{n} Wochen', { n: Math.round(d / 7) }) : d < 730 ? t('{n} Monaten', { n: Math.round(d / 30) }) : t('über 2 Jahre')
  const NO_BRAND = '\u0000'
  const sortKey = (m: string, v: string) => `${m}|${v}`
  const sortName = (m: string, v: string) => [m, v].filter(Boolean).join(' ')

  const byStatus = $derived(app.data.spools.filter((x) => (status === 'all' || x.status === status) && (!lowOnly || isLowSpool(x))))

  // ------------------------------------------------------------ Marken → Sorten → Spulen

  const brandTiles = $derived.by(() => {
    const names: string[] = []
    for (const b of app.data.brands) if (!names.some((n) => sameBrand(n, b.name))) names.push(b.name)
    for (const x of app.data.spools) if (x.brand.trim() && !names.some((n) => sameBrand(n, x.brand.trim()))) names.push(x.brand.trim())
    if (app.data.spools.some((x) => !x.brand.trim())) names.push(NO_BRAND)
    const tiles = names.map((name) => {
      const all = app.data.spools.filter((x) => (name === NO_BRAND ? !x.brand.trim() : sameBrand(x.brand.trim(), name)))
      const inAll = new Set(all)
      const list = byStatus.filter((x) => inAll.has(x))
      const info = app.data.brands.find((b) => sameBrand(b.name, name))
      const sorts = new Set([...all.map((x) => sortKey(x.material, x.variant)), ...(info?.sorts ?? []).map((y) => sortKey(y.material, y.variant))])
      const colors: string[] = []
      for (const x of [...list].sort((a, b) => b.remaining - a.remaining)) if (!colors.includes(x.colors[0])) colors.push(x.colors[0])
      return { name, info, list, total: list.reduce((a, x) => a + x.remaining, 0), low: list.filter(isLowSpool).length, sorts: sorts.size, colors }
    })
    type T = (typeof tiles)[number]
    // Bei Filtern (leer, knapp …) nur Marken mit Treffern zeigen
    const shown = status === 'active' && !lowOnly ? tiles : tiles.filter((t) => t.list.length)
    const cmp = {
      name: () => 0,
      count: (a: T, b: T) => b.list.length - a.list.length,
      weight: (a: T, b: T) => b.total - a.total,
    }[brandSort]
    // Favoriten immer oben, bei Gleichstand alphabetisch
    const fav = (x: T) => Number(!!x.info?.favorite)
    return shown.sort((a, b) => (a.name === NO_BRAND ? 1 : b.name === NO_BRAND ? -1 : fav(b) - fav(a) || cmp(a, b) || byBrand(a.name, b.name)))
  })

  // ---- Spulenreihe in der Kachel: erst enger zusammenrücken, was dann noch nicht passt, wird „+N“
  const MINI = 44, GAP = 14, PLUS = 36
  let tilesW = $state(0)
  const rowW = $derived.by(() => {
    const min = cardSize + 40
    const cols = Math.max(1, Math.floor((tilesW + GAP) / (min + GAP)))
    // Innenabstand, Rahmen und der Platz für den Stern rechts oben
    return (tilesW - GAP * (cols - 1)) / cols - 34 - 22
  })
  function stackOf(n: number) {
    const fits = (step: number, w: number) => Math.max(1, Math.floor((w - MINI) / step) + 1)
    const shown = n <= fits(20, rowW) ? n : fits(20, rowW - PLUS)
    const room = (n > shown ? rowW - PLUS : rowW) - MINI
    const step = shown > 1 ? Math.min(30, room / (shown - 1)) : 30
    // Beim Darüberfahren fächert die Reihe nur so weit auf, wie Platz ist
    return { shown, more: n - shown, step, spread: shown > 1 ? Math.max(0, Math.min(3, room / (shown - 1) - step)) : 0 }
  }

  const brand = $derived(app.spoolBrand)
  const brandInfo = $derived(brand && brand !== NO_BRAND ? app.data.brands.find((b) => sameBrand(b.name, brand)) : undefined)
  const brandLabel = (n: string) => (n === NO_BRAND ? t('Ohne Marke') : n)
  const inBrand = $derived(brand == null ? [] : byStatus.filter((x) => (brand === NO_BRAND ? !x.brand.trim() : sameBrand(x.brand.trim(), brand))))

  const sortTiles = $derived.by(() => {
    if (brand == null) return []
    const all = app.data.spools.filter((x) => (brand === NO_BRAND ? !x.brand.trim() : sameBrand(x.brand.trim(), brand)))
    const keys: { m: string; v: string }[] = []
    const add = (m: string, v: string) => {
      if (!keys.some((k) => sameBrand(k.m, m) && sameBrand(k.v, v))) keys.push({ m, v })
    }
    for (const x of all) add(x.material, x.variant)
    for (const y of brandInfo?.sorts ?? []) add(y.material, y.variant)
    const tiles = keys.map(({ m, v }) => {
      const list = inBrand.filter((x) => sameBrand(x.material, m) && sameBrand(x.variant, v))
      const colors: string[] = []
      for (const x of list) if (!colors.includes(x.colors[0])) colors.push(x.colors[0])
      return { key: sortKey(m, v), m, v, list, total: list.reduce((a, x) => a + x.remaining, 0), low: list.filter(isLowSpool).length, colors }
    })
    const shown = status === 'active' && !lowOnly ? tiles : tiles.filter((t) => t.list.length)
    return shown.sort((a, b) => Number(b.list.length > 0) - Number(a.list.length > 0) || a.m.localeCompare(b.m) || a.v.localeCompare(b.v))
  })
  // Sorten der Marke aus der Filament-Liste, die weder im Bestand noch angelegt sind
  const moreSorts = $derived(brand && brand !== NO_BRAND ? catalogSorts(brand).filter((c) => !sortTiles.some((t) => sameBrand(t.m, c.material) && sameBrand(t.v, c.variant))) : [])

  const sortSel = $derived(app.spoolSort)
  const sortParts = $derived(sortSel ? { m: sortSel.split('|')[0], v: sortSel.split('|').slice(1).join('|') } : null)
  const inSort = $derived(sortParts ? inBrand.filter((x) => sameBrand(x.material, sortParts.m) && sameBrand(x.variant, sortParts.v)) : [])

  function openBrand(name: string | null) {
    app.spoolBrand = name
    app.spoolSort = null
    selected = new Set()
  }
  function openSort(key: string | null) {
    app.spoolSort = key
    selected = new Set()
  }
  // Gelöschte oder umbenannte Marke: zurück zur Übersicht
  $effect(() => {
    if (brand && brand !== NO_BRAND && !brandTiles.some((t) => sameBrand(t.name, brand)) && !app.data.brands.some((b) => sameBrand(b.name, brand))) openBrand(null)
  })

  function newInContext(extra: Partial<Spool> = {}) {
    const base: Partial<Spool> = {}
    if (browse === 'brands' && brand && brand !== NO_BRAND) base.brand = brandInfo?.name ?? brand
    if (browse === 'brands' && sortParts) {
      base.material = sortParts.m
      base.variant = sortParts.v
    }
    const b = extra.brand ?? base.brand
    if (brandWeight(b)) base.spoolWeight = brandWeight(b)!
    app.newSpool({ ...base, ...extra })
  }

  // ------------------------------------------------------------ Alle Spulen (Filter)

  const materials = $derived.by(() => {
    const m = new Map<string, number>()
    for (const x of byStatus) m.set(x.material, (m.get(x.material) ?? 0) + 1)
    return [...m.entries()].sort((a, b) => b[1] - a[1])
  })

  const families = $derived.by(() => {
    const m = new Map<string, number>()
    for (const x of byStatus) {
      const f = colorFamily(x.colors[0])
      m.set(f, (m.get(f) ?? 0) + 1)
    }
    return Object.keys(FAMILY_SWATCH).filter((f) => m.has(f)).map((f) => [f, m.get(f)!] as const)
  })

  const locations = $derived([...new Set(app.data.spools.map((x) => x.location).filter(Boolean))].sort())

  function hue(x: Spool) {
    const fam = Object.keys(FAMILY_SWATCH).indexOf(colorFamily(x.colors[0]))
    return fam * 1000 - x.remaining / 10
  }

  const cmp: Record<string, (a: Spool, b: Spool) => number> = {
    used: (a, b) => (b.lastUsedAt ?? b.updatedAt).localeCompare(a.lastUsedAt ?? a.updatedAt),
    remaining: (a, b) => a.remaining - b.remaining,
    brand: (a, b) => a.brand.localeCompare(b.brand) || a.material.localeCompare(b.material),
    material: (a, b) => a.material.localeCompare(b.material) || a.variant.localeCompare(b.variant) || hue(a) - hue(b),
    color: (a, b) => hue(a) - hue(b),
    number: (a, b) => a.number - b.number,
    added: (a, b) => b.createdAt.localeCompare(a.createdAt),
  }

  const filtered = $derived.by(() => {
    const words = query.toLowerCase().split(/\s+/).filter(Boolean)
    const list = byStatus.filter((x) => {
      if (material && x.material !== material) return false
      if (family && colorFamily(x.colors[0]) !== family) return false
      if (location && x.location !== location) return false
      if (words.length) {
        const hay = `#${x.number} ${x.brand} ${x.material} ${x.variant} ${x.colorName} ${t(x.colorName)} ${x.colors.join(' ')} ${x.location} ${x.shop} ${x.lot} ${x.notes} ${x.tags.join(' ')}`.toLowerCase()
        if (!words.every((w) => hay.includes(w))) return false
      }
      return true
    })
    return [...list].sort(cmp[sort])
  })

  // Was gerade als Spulen gezeigt wird (Liste oder Sorte)
  const shownSpools = $derived(browse === 'all' ? filtered : [...inSort].sort(cmp.color))

  // Im Regal nach Material gruppieren (nur „Alle Spulen“)
  const groups = $derived.by(() => {
    if (browse !== 'all' || sort !== 'material') return [{ name: '', items: shownSpools, total: shownSpools.reduce((a, x) => a + x.remaining, 0) }]
    const m = new Map<string, Spool[]>()
    for (const x of shownSpools) {
      const k = x.material || t('Ohne Material')
      if (!m.has(k)) m.set(k, [])
      m.get(k)!.push(x)
    }
    return [...m.entries()].map(([name, items]) => ({ name, items, total: items.reduce((a, x) => a + x.remaining, 0) }))
  })

  // ------------------------------------------------------------ Auswahl und Menü

  function click(e: MouseEvent, x: Spool, order: Spool[] = shownSpools) {
    if (e.ctrlKey || e.metaKey) {
      toggle(x.id)
    } else if (e.shiftKey && lastClicked) {
      // Erste Spule nicht mehr zu sehen (Filter, zugeklappte Gruppe): nur die angeklickte markieren
      if (!order.some((y) => y.id === lastClicked)) lastClicked = x.id
      const ids = order.map((y) => y.id)
      const a = ids.indexOf(lastClicked), b = ids.indexOf(x.id)
      const next = new Set(selected)
      for (const id of ids.slice(Math.min(a, b), Math.max(a, b) + 1)) next.add(id)
      selected = next
    } else if (picked.length > 0) {
      toggle(x.id)
    } else {
      app.openSpool(x.id)
    }
    lastClicked = x.id
  }

  function toggle(id: string) {
    const next = new Set(selected)
    if (next.has(id)) next.delete(id)
    else next.add(id)
    selected = next
  }

  function shopFor(x: Spool) {
    const info = app.data.brands.find((b) => sameBrand(b.name, x.brand))
    return brandShop(x.brand, x.shopUrl || info?.url).url
  }

  // Aktionen gelten nur für ausgewählte Spulen, die auch zu sehen sind (nicht für weggefilterte oder schon archivierte)
  const picked = $derived(shownSpools.filter((x) => selected.has(x.id)).map((x) => x.id))

  function context(e: MouseEvent, x: Spool) {
    e.preventDefault()
    const ids = picked.includes(x.id) ? picked : [x.id]
    const setStatus = async (status: string, msg?: string) => {
      await app.run('spools.status', { ids, status }, msg)
      if (ids.some((id) => selected.has(id))) selected = new Set()
    }
    const many = ids.length > 1
    menu = {
      x: e.clientX,
      y: e.clientY,
      items: [
        { label: t('Öffnen'), icon: 'eye', run: () => app.openSpool(x.id), disabled: many },
        { label: t('Bearbeiten'), icon: 'edit', run: () => app.editSpool(x.id), disabled: many },
        { label: t('Wiegen'), icon: 'scale', run: () => (app.weighDialog = x.id), disabled: many },
        { label: t('Duplizieren'), icon: 'copy', run: () => app.run('spools.duplicate', { id: x.id, count: 1 }, t('Spule dupliziert')), disabled: many },
        { label: t('Auf die Einkaufsliste'), icon: 'cart', run: async () => { for (const id of ids) await app.run('shopping.fromSpool', { id, quantity: 1 }, id === ids[ids.length - 1] ? t('Auf die Einkaufsliste gesetzt') : undefined) } },
        { label: t('Im Shop öffnen'), icon: 'external', run: () => window.open(shopFor(x), '_blank'), disabled: many },
        { label: t('Für Bambu Studio exportieren'), icon: 'export', run: () => exportStudioProfile(x), disabled: many },
        { sep: true },
        { label: many ? t('Etiketten drucken ({n})', { n: ids.length }) : t('Etikett drucken'), icon: 'qr', run: () => (app.labelSpools = ids) },
        { label: t('Ort festlegen …'), icon: 'pin', run: () => setLocation(ids) },
        x.status === 'archived'
          ? { label: t('Zurück in den Bestand'), icon: 'inbox', run: () => setStatus('active') }
          : { label: t('Archivieren'), icon: 'archive', run: () => setStatus('archived', many ? t('{n} Spulen archiviert', { n: ids.length }) : t('Spule archiviert')) },
        { sep: true },
        { label: many ? t('{n} Spulen löschen', { n: ids.length }) : t('Löschen'), icon: 'trash', danger: true, run: () => remove(ids) },
      ],
    }
  }

  async function setLocation(ids: string[]) {
    const loc = await app.prompt(t('Ort festlegen'), t('Wo liegen die Spulen? Leer lassen entfernt den Ort.'), '', t('Festlegen'), undefined, true)
    if (loc != null) await app.run('spools.location', { ids, location: loc }, t('Ort gespeichert'))
    selected = new Set()
  }

  async function remove(ids: string[]) {
    const ok = await app.confirm(
      ids.length > 1 ? t('{n} Spulen löschen?', { n: ids.length }) : t('Spule löschen?'),
      t('Die Spulen und ihr Verbrauchsverlauf werden entfernt. Leere Spulen besser archivieren, dann bleibt die Statistik erhalten.'),
      t('Löschen'),
      true,
    )
    if (!ok) return
    await app.run('spools.delete', { ids }, ids.length > 1 ? t('{n} Spulen gelöscht', { n: ids.length }) : t('Spule gelöscht'))
    selected = new Set()
  }

  async function exportCsv() {
    const rows: (string | number | null)[][] = [
      ['Nummer', 'Marke', 'Material', 'Variante', 'Farbname', 'Farben', 'Durchmesser', 'Netto (g)', 'Leerspule (g)', 'Art', 'Rest (g)', 'Preis', 'Kaufdatum', 'Shop', 'Shop-Link', 'Ort', 'Charge', 'Düse min', 'Düse max', 'Bett', 'Status', 'Notizen'],
      ...app.data.spools.map((x) => [x.number, x.brand, x.material, x.variant, x.colorName, x.colors.join(' '), x.diameter, x.netWeight, x.spoolWeight, x.mount ?? 'spool', x.remaining, x.price, x.purchaseDate, x.shop, x.shopUrl, x.location, x.lot, x.nozzleMin, x.nozzleMax, x.bedTemp, x.status, x.notes]),
    ]
    const f = await app.run<string>('data.saveText', { title: t('Spulen als CSV speichern'), filter: 'CSV|*.csv', name: `${t('Spulen')}-${today()}.csv`, content: toCsv(rows) })
    if (f) app.toast(t('CSV gespeichert'), 'ok')
  }

  function onKey(e: KeyboardEvent) {
    const t = e.target as HTMLElement | null
    if (t?.closest('input, textarea, select, .modal')) return
    // Spulen-Fenster, Menü oder Dialog offen: Esc und Rücktaste gehören denen, nicht der Ansicht dahinter
    if (status === 'empties' || app.spoolDrawer || menu || document.querySelector('.backdrop')) return
    if (e.key === 'Escape') {
      if (picked.length) selected = new Set()
      else if (browse === 'brands' && sortSel) openSort(null)
      else if (browse === 'brands' && brand != null) openBrand(null)
    }
    if (e.key === 'Backspace' && browse === 'brands') {
      if (sortSel) openSort(null)
      else if (brand != null) openBrand(null)
    }
    if (e.key === 'a' && e.ctrlKey) {
      selected = new Set(shownSpools.map((x) => x.id))
      e.preventDefault()
    }
    if (e.key === 'Delete' && picked.length) remove(picked)
    if (e.key === 'n' && e.ctrlKey) {
      newInContext()
      e.preventDefault()
    }
  }

  const statusCounts = $derived({
    active: app.data.spools.filter((x) => x.status === 'active').length,
    empties: (app.data.emptySpools ?? []).reduce((a, e) => a + (e.reusable ? e.count : 0), 0),
    archived: app.data.spools.filter((x) => x.status === 'archived').length,
  })

  // Tabelle: Spalten zum Ein- und Ausblenden
  const spoolCols: Column<Spool>[] = [
    { id: 'graphic', label: '', width: 52, fixed: true },
    { id: 'number', label: t('Nr.'), width: 64, sort: (a, b) => a.number - b.number },
    { id: 'color', label: t('Farbe'), fixed: true, sort: (a, b) => a.colorName.localeCompare(b.colorName) },
    { id: 'material', label: t('Sorte'), width: 150, sort: (a, b) => spoolTitle(a).localeCompare(spoolTitle(b)) },
    { id: 'mount', label: t('Spule/Refill'), width: 96, sort: (a, b) => (a.mount ?? 'spool').localeCompare(b.mount ?? 'spool') },
    { id: 'brand', label: t('Marke'), width: 130, sort: (a, b) => a.brand.localeCompare(b.brand) },
    { id: 'remaining', label: t('Rest'), width: 90, align: 'right', sort: (a, b) => a.remaining - b.remaining },
    { id: 'bar', label: t('Füllstand'), width: 120, sort: (a, b) => pct(a) - pct(b) },
    { id: 'pct', label: t('Prozent'), width: 80, align: 'right', hidden: true, sort: (a, b) => pct(a) - pct(b) },
    { id: 'net', label: t('Netto'), width: 80, align: 'right', hidden: true, sort: (a, b) => a.netWeight - b.netWeight },
    { id: 'location', label: t('Ort'), width: 130, sort: (a, b) => a.location.localeCompare(b.location) },
    { id: 'pricekg', label: t('Preis/kg'), width: 90, align: 'right', sort: (a, b) => (pricePerKg(a) ?? 0) - (pricePerKg(b) ?? 0) },
    { id: 'price', label: t('Preis'), width: 80, align: 'right', hidden: true, sort: (a, b) => (a.price ?? 0) - (b.price ?? 0) },
    { id: 'bought', label: t('Gekauft'), width: 100, hidden: true, sort: (a, b) => (a.purchaseDate ?? '').localeCompare(b.purchaseDate ?? '') },
    { id: 'shop', label: t('Shop'), width: 120, hidden: true },
    { id: 'forecast', label: t('Leer in'), width: 100, align: 'right', sort: (a, b) => (app.forecastOf(a)?.days ?? 1e9) - (app.forecastOf(b)?.days ?? 1e9) },
    { id: 'used', label: t('Zuletzt benutzt'), width: 130, sort: (a, b) => (a.lastUsedAt ?? '').localeCompare(b.lastUsedAt ?? '') },
    { id: 'added', label: t('Angelegt'), width: 110, hidden: true, sort: (a, b) => a.createdAt.localeCompare(b.createdAt) },
    { id: 'opened', label: t('Geöffnet'), width: 110, hidden: true, sort: (a, b) => (a.openedAt ?? '').localeCompare(b.openedAt ?? '') },
    { id: 'dried', label: t('Getrocknet'), width: 110, hidden: true, sort: (a, b) => (a.driedAt ?? '').localeCompare(b.driedAt ?? '') },
    { id: 'temps', label: t('Düse / Bett'), width: 120, hidden: true },
    { id: 'diameter', label: 'Ø', width: 64, align: 'right', hidden: true },
    { id: 'lot', label: t('Charge'), width: 100, hidden: true },
    { id: 'status', label: t('Zustand'), width: 100, hidden: true },
    { id: 'notes', label: t('Notizen'), width: 200, hidden: true },
  ]
</script>

<svelte:window onkeydown={onKey} />

<section class="page" style:--card="{cardSize}px">
  <header class="page-head">
    <PageTabs group="spools" />
    {#if status === 'empties'}
    <span class="grow"></span>
    <button class="btn primary" onclick={() => app.newEmptySpool()}><Icon name="plus" size={17} /> {t('Leere Spulen eintragen')}</button>
    {:else}
    <div class="seg" role="group" aria-label={t('Gliederung')}>
      <button class:on={browse === 'brands'} onclick={() => { forceAll = false; query = ''; app.saveSettings({ spoolBrowse: 'brands' }) }}>{t('Nach Marke')}</button>
      <button class:on={browse === 'all'} onclick={() => app.saveSettings({ spoolBrowse: 'all' })}>{t('Alle Spulen')}</button>
    </div>
    <span class="grow"></span>
    <div class="search">
      <Icon name="search" size={16} />
      <input class="input" placeholder={t('Suchen: Farbe, Marke, Ort, #12 …')} bind:value={query} />
    </div>
    <div class="seg" role="group" aria-label={t('Ansicht')}>
      <button class:on={view === 'shelf'} onclick={() => app.saveSettings({ spoolView: 'shelf' })} title={t('Regal')}><Icon name="shelf" size={16} /></button>
      <button class:on={view === 'table'} onclick={() => app.saveSettings({ spoolView: 'table' })} title={t('Tabelle')}><Icon name="list" size={16} /></button>
    </div>
    {#if view === 'shelf'}
      <input class="zoom" type="range" min="150" max="280" step="10" value={cardSize} onchange={(e) => app.saveSettings({ spoolCardSize: Number((e.target as HTMLInputElement).value) })} aria-label={t('Kartengröße')} title={t('Kartengröße')} />
    {/if}
    <button class="btn icon" title={t('Als CSV exportieren')} onclick={exportCsv}><Icon name="download" size={17} /></button>
    <button class="btn primary" onclick={() => newInContext()}><Icon name="plus" size={17} /> {t('Spule anlegen')}</button>
    {/if}
  </header>

  <div class="page-tools">
    <div class="seg">
      <button class:on={status === 'active'} onclick={() => (status = 'active')}>{t('Im Bestand')} <span class="faint">{statusCounts.active}</span></button>
      <button class:on={status === 'empties'} onclick={() => { status = 'empties'; selected = new Set() }}>{t('Leere Refill-Spulen')} <span class="faint">{statusCounts.empties}</span></button>
      <button class:on={status === 'archived'} onclick={() => (status = 'archived')}>{t('Archiv')} <span class="faint">{statusCounts.archived}</span></button>
      <button class:on={status === 'all'} onclick={() => (status = 'all')}>{t('Alle')}</button>
    </div>
    {#if status !== 'empties'}
    <span class="divider"></span>
    <button class="chip" class:on={lowOnly} onclick={() => (lowOnly = !lowOnly)}><Icon name="alert" size={14} /> {t('Wird knapp')}</button>
    {#if browse === 'all'}
      {#each materials as [m, n]}
        <button class="chip" class:on={material === m} onclick={() => (material = material === m ? null : m)}>{m} <span class="count">{n}</span></button>
      {/each}
      <span class="grow"></span>
      <button class="btn sm stk" class:running={!!app.data.stocktake} title={t('Regal für Regal prüfen, was wirklich da ist')} onclick={() => (app.stocktakeOpen = true)}><Icon name="check" size={15} /> {app.data.stocktake ? t('Inventur läuft') : t('Inventur')}</button>
    {:else}
      <nav class="crumbs" aria-label={t('Pfad')}>
        <button class="crumb" class:on={brand == null} onclick={() => openBrand(null)}>{t('Alle Marken')}</button>
        {#if brand != null}
          <Icon name="right" size={13} class="faint" />
          <button class="crumb" class:on={!sortSel} onclick={() => openSort(null)}>{brandLabel(brand)}</button>
        {/if}
        {#if sortParts}
          <Icon name="right" size={13} class="faint" />
          <span class="crumb on">{sortName(sortParts.m, sortParts.v) || t('Ohne Material')}</span>
        {/if}
      </nav>
      <span class="grow"></span>
      <button class="btn sm stk" class:running={!!app.data.stocktake} title={t('Regal für Regal prüfen, was wirklich da ist')} onclick={() => (app.stocktakeOpen = true)}><Icon name="check" size={15} /> {app.data.stocktake ? t('Inventur läuft') : t('Inventur')}</button>
      {#if brand == null}
        <select class="input narrow" bind:value={brandSort} aria-label={t('Marken sortieren')}>
          <option value="name">{t('Favoriten, dann A bis Z')}</option>
          <option value="count">{t('Meiste Spulen zuerst')}</option>
          <option value="weight">{t('Meiste Menge zuerst')}</option>
        </select>
      {/if}
    {/if}
    {/if}
  </div>
  {#if browse === 'all' && status !== 'empties'}
    <div class="page-tools second">
      {#each families as [f, n]}
        <button class="chip fam" class:on={family === f} onclick={() => (family = family === f ? null : f)} title="{t(f)} ({n})">
          <span class="swatch" style:background={FAMILY_SWATCH[f]}></span>{t(f)}
        </button>
      {/each}
      <span class="grow"></span>
      {#if locations.length}
        <select class="input narrow" bind:value={location} aria-label={t('Ort')}>
          <option value="">{t('Alle Orte')}</option>
          {#each locations as l}<option value={l}>{l}</option>{/each}
        </select>
      {/if}
      <select class="input narrow" bind:value={sort} aria-label={t('Sortierung')}>
        <option value="material">{t('Nach Material')}</option>
        <option value="color">{t('Nach Farbe')}</option>
        <option value="remaining">{t('Wenigste Restmenge')}</option>
        <option value="used">{t('Zuletzt benutzt')}</option>
        <option value="added">{t('Zuletzt angelegt')}</option>
        <option value="brand">{t('Nach Marke')}</option>
        <option value="number">{t('Nach Nummer')}</option>
      </select>
    </div>
  {/if}

  <div class="page-body">
    {#if status === 'empties'}
      <EmptySpools />
    {:else if app.data.spools.length === 0 && app.data.brands.length === 0}
      <div class="empty first">
        <SpoolGraphic colors={['#2E3643']} pct={0} size={110} empty />
        <h3>{t('Noch keine Spulen im Regal')}</h3>
        <p>{t('Lege deine Spulen einmal an. Danach siehst du jederzeit, was noch da ist, was knapp wird und was ein Druck verbraucht hat.')}</p>
        <div class="row">
          <button class="btn primary" onclick={() => app.newSpool()}><Icon name="plus" size={17} /> {t('Erste Spule anlegen')}</button>
          {#if app.printerList.some((p) => p.link === 'online')}
            <button class="btn" onclick={() => app.go('printers')}><Icon name="printer" size={17} /> {t('Aus dem AMS übernehmen')}</button>
          {/if}
        </div>
      </div>
    {:else if browse === 'brands' && brand == null}
      <!-- Ebene 1: Marken -->
      <div class="tiles" bind:clientWidth={tilesW}>
        {#each brandTiles as bt (bt.name)}
          {@const st = stackOf(bt.colors.length)}
          <div class="tilebox">
          {#if bt.name !== NO_BRAND}
            <button class="star" class:on={bt.info?.favorite} aria-pressed={!!bt.info?.favorite} onclick={() => app.setFavorite(bt.name, !bt.info?.favorite)}
              title={bt.info?.favorite ? t('Aus den Favoriten nehmen') : t('Als Favorit nach oben')} aria-label={bt.info?.favorite ? t('Aus den Favoriten nehmen') : t('Als Favorit nach oben')}><Icon name="star" size={17} fill={!!bt.info?.favorite} /></button>
          {/if}
          <button class="tile" onclick={() => openBrand(bt.name)} class:dim={bt.list.length === 0}>
            <div class="stack" aria-hidden="true" style:--step="{st.step}px" style:--spread="{st.spread}px">
              {#each bt.colors.slice(0, st.shown) as c, i}
                <span class="mini" style:z-index={50 - i} style:--i={i}><SpoolGraphic colors={[c]} pct={1} size={MINI} /></span>
              {:else}
                <span class="mini"><SpoolGraphic colors={['#3A4250']} pct={0} size={MINI} empty /></span>
              {/each}
              {#if st.more}<span class="plus num" title={tn(st.more, 'Eine weitere Farbe', '{n} weitere Farben')}>+{st.more}</span>{/if}
            </div>
            <strong class="bname ellipsis">{brandLabel(bt.name)}</strong>
            <span class="muted small num">
              {tn(bt.list.length, '{n} Spule', '{n} Spulen')}{#if bt.total}, {kg(bt.total)} kg{/if}
            </span>
            <span class="tfoot">
              <span class="faint small">{tn(bt.sorts, '{n} Sorte', '{n} Sorten')}</span>
              {#if bt.low}<span class="badge warn">{t('{n} knapp', { n: bt.low })}</span>{/if}
            </span>
          </button>
          </div>
        {/each}
        <button class="tile add" onclick={() => (app.brandDialog = { brand: null })}>
          <Icon name="plus" size={22} />
          <strong>{t('Marke anlegen')}</strong>
          <span class="faint small">{t('Entsteht auch von selbst mit der ersten Spule')}</span>
        </button>
      </div>
    {:else if browse === 'brands' && !sortSel}
      <!-- Ebene 2: Sorten einer Marke -->
      {@const shop = brand !== NO_BRAND ? brandShop(brandInfo?.name ?? brand!, brandInfo?.url) : null}
      <div class="bhead">
        <div class="grow">
          <h2>{brandLabel(brand!)}{#if brand !== NO_BRAND}<button class="hstar" class:on={isFavorite(brand!)} aria-pressed={isFavorite(brand!)} onclick={() => app.setFavorite(brand!, !isFavorite(brand!))} title={isFavorite(brand!) ? t('Aus den Favoriten nehmen') : t('Als Favorit nach oben')} aria-label={isFavorite(brand!) ? t('Aus den Favoriten nehmen') : t('Als Favorit nach oben')}><Icon name="star" size={20} fill={isFavorite(brand!)} /></button>{/if}</h2>
          <p class="muted small num">
            {tn(inBrand.length, '{n} Spule', '{n} Spulen')}, {grams(inBrand.reduce((a, x) => a + x.remaining, 0))}{#if brandWeight(brand)}, {t('leere Spule {g} g', { g: brandWeight(brand) })}{/if}
          </p>
          {#if brandInfo?.notes}<p class="note small">{brandInfo.notes}</p>{/if}
        </div>
        {#if shop}<a class="btn" href={shop.url} target="_blank" rel="noreferrer"><Icon name="cart" size={16} /> {shop.label}</a>{/if}
        {#if brand !== NO_BRAND}
          <button class="btn" onclick={() => (app.brandDialog = { brand: brandInfo ?? { name: brand!, url: '', notes: '', sorts: [] }, onsaved: (n) => { if (brand && brand !== NO_BRAND) openBrand(n || null) } })}><Icon name="edit" size={16} /> {t('Marke bearbeiten')}</button>
        {/if}
      </div>
      <div class="tiles">
        {#each sortTiles as st (st.key)}
          <button class="tile" onclick={() => openSort(st.key)} class:dim={st.list.length === 0}>
            <div class="swatches" aria-hidden="true">
              {#each st.colors.slice(0, 12) as c}<span class="dot" style:background={c}></span>{:else}<span class="faint small">{t('nicht im Bestand')}</span>{/each}
            </div>
            <strong class="sname">{sortName(st.m, st.v) || t('Ohne Material')}</strong>
            <span class="muted small num">{tn(st.list.length, '{n} Spule', '{n} Spulen')}{#if st.total}, {grams(st.total)}{/if}</span>
            {#if st.low}<span class="badge warn">{t('{n} knapp', { n: st.low })}</span>{/if}
          </button>
        {/each}
        <button class="tile add" onclick={() => newInContext()}>
          <Icon name="plus" size={22} />
          <strong>{t('Spule anlegen')}</strong>
          <span class="faint small">{t('für {brand}', { brand: brandLabel(brand!) })}</span>
        </button>
      </div>
      {#if moreSorts.length}
        <div class="more">
          <h3 class="small muted">{t('Weitere Sorten von {brand} in der Filament-Liste', { brand })}</h3>
          <div class="chips">
            {#each moreSorts as c}
              <button class="chip" onclick={() => newInContext({ material: c.material, variant: c.variant })} title={t('Spule dieser Sorte anlegen')}>
                <Icon name="plus" size={12} /> {sortName(c.material, c.variant)}
              </button>
            {/each}
          </div>
        </div>
      {/if}
    {:else if shownSpools.length === 0}
      <div class="empty">
        {#if browse === 'brands'}
          <h3>{status === 'active' ? t('Von dieser Sorte ist nichts im Bestand') : t('Von dieser Sorte ist nichts in dieser Auswahl')}</h3>
          <button class="btn primary" onclick={() => newInContext()}><Icon name="plus" size={16} /> {t('Spule anlegen')}</button>
        {:else}
          <h3>{t('Keine Spule passt zu diesem Filter')}</h3>
          <button class="btn" onclick={() => { query = ''; material = null; family = null; location = ''; lowOnly = false; forceAll = false }}>{t('Filter zurücksetzen')}</button>
        {/if}
      </div>
    {:else if view === 'shelf'}
      {#each groups as g (g.name)}
        <div class="shelf">
          {#if g.name}
            <div class="shelf-head">
              <h2>{g.name}</h2>
              <span class="muted num">{tn(g.items.length, '{n} Spule', '{n} Spulen')}, {grams(g.total)}</span>
            </div>
          {/if}
          <div class="cards">
            {#each g.items as x (x.id)}
              {@const slot = app.slotOf(x.id)}
              {@const isLow = isLowSpool(x)}
              <button
                class="card"
                class:picked={selected.has(x.id)}
                class:dim={x.status !== 'active'}
                onclick={(e) => click(e, x)}
                oncontextmenu={(e) => context(e, x)}
              >
                <span class="tick" class:on={selected.has(x.id)} role="checkbox" aria-checked={selected.has(x.id)} tabindex="-1"
                  onclick={(e) => { e.stopPropagation(); toggle(x.id) }} onkeydown={() => {}}>
                  <Icon name="check" size={13} stroke={2.6} />
                </span>
                <span class="no num">#{x.number}</span>
                <div class="art"><SpoolGraphic colors={x.colors} pct={pct(x)} size={Math.round(cardSize * 0.61)} variant={x.variant} active={!!slot} refill={x.mount === 'refill' && app.data.settings.refillHighlight !== false} /></div>
                {#if x.mount === 'refill'}<span class="refill-tag"><MountBadge mount={x.mount} /></span>{/if}
                <div class="txt">
                  <strong class="ellipsis">{x.colorName ? t(x.colorName) : t('Ohne Farbname')}</strong>
                  <span class="muted ellipsis small">{[browse === 'all' ? x.brand : '', spoolTitle(x)].filter(Boolean).join(' ')}</span>
                </div>
                <div class="amount">
                  <span class="display-num" class:low={isLow}>{grams(x.remaining)}</span>
                  <span class="faint small num">{t('von {g}', { g: grams(x.netWeight) })}</span>
                </div>
                <div class="bar"><i style:width="{pct(x) * 100}%" style:background={isLow ? 'var(--warn)' : x.colors[0]}></i></div>
                <div class="foot">
                  {#if slot}<span class="badge accent"><Icon name="link" size={11} /> {slot.slot}</span>
                  {:else if x.location}<span class="badge"><Icon name="pin" size={11} /> {x.location}</span>{/if}
                  {#if x.mount !== 'refill'}<MountBadge mount={x.mount} />{/if}
                  {#if x.rfidUuid}<span class="badge" title={t('Bambu-Spule mit RFID')}>RFID</span>{/if}
                  {#if x.status === 'empty'}<span class="badge bad">{t('leer')}</span>{/if}
                  {#if x.status === 'archived'}<span class="badge">{t('archiviert')}</span>{/if}
                </div>
              </button>
            {/each}
          </div>
        </div>
      {/each}
    {:else}
      <DataTable id="spools" columns={spoolCols} rows={shownSpools} key={(x) => x.id} {selected} onrowclick={click} onrowcontext={context}>
        {#snippet cell(x, c)}
          {#if c === 'graphic'}<SpoolGraphic colors={x.colors} pct={pct(x)} size={30} variant={x.variant} refill={x.mount === 'refill' && app.data.settings.refillHighlight !== false} />
          {:else if c === 'mount'}<MountBadge mount={x.mount} always={x.mount === 'refill'} />
          {:else if c === 'number'}<span class="num muted">#{x.number}</span>
          {:else if c === 'color'}<strong>{x.colorName ? t(x.colorName) : '–'}</strong>
          {:else if c === 'material'}{spoolTitle(x)}
          {:else if c === 'brand'}<span class="muted">{x.brand || '–'}</span>
          {:else if c === 'remaining'}<span class="num" class:low={isLowSpool(x)}>{grams(x.remaining)}</span>
          {:else if c === 'bar'}<div class="bar"><i style:width="{pct(x) * 100}%" style:background={x.colors[0]}></i></div>
          {:else if c === 'pct'}<span class="num">{Math.round(pct(x) * 100)} %</span>
          {:else if c === 'net'}<span class="num muted">{grams(x.netWeight)}</span>
          {:else if c === 'location'}{app.slotOf(x.id)?.slot ?? (x.location || '–')}
          {:else if c === 'pricekg'}<span class="num">{money(pricePerKg(x), s.currency)}</span>
          {:else if c === 'price'}<span class="num">{money(x.price, s.currency)}</span>
          {:else if c === 'bought'}<span class="muted">{date(x.purchaseDate)}</span>
          {:else if c === 'shop'}<span class="muted">{x.shop || '–'}</span>
          {:else if c === 'forecast'}{@const f = app.forecastOf(x)}<span class="num" class:muted={!f?.days || f.days > s.forecastWarnDays} class:soon={f?.days != null && f.days <= s.forecastWarnDays} title={f?.perDay ? (f.spools.length > 1 ? t('{g} je Woche verbraucht, {n} Spulen dieser Sorte', { g: grams(f.perDay * 7), n: f.spools.length }) : t('{g} je Woche verbraucht, eine Spule', { g: grams(f.perDay * 7) })) : t('Im Zeitraum nicht verbraucht')}>{daysText(f?.days)}</span>
          {:else if c === 'used'}<span class="muted">{relative(x.lastUsedAt)}</span>
          {:else if c === 'added'}<span class="muted">{date(x.createdAt)}</span>
          {:else if c === 'opened'}<span class="muted">{date(x.openedAt)}</span>
          {:else if c === 'dried'}<span class="muted">{date(x.driedAt)}</span>
          {:else if c === 'temps'}<span class="num muted">{x.nozzleMin && x.nozzleMax ? `${x.nozzleMin}–${x.nozzleMax} °C` : '–'}{x.bedTemp ? ` / ${x.bedTemp} °C` : ''}</span>
          {:else if c === 'diameter'}<span class="num muted">{x.diameter}</span>
          {:else if c === 'lot'}<span class="muted">{x.lot || '–'}</span>
          {:else if c === 'status'}<span class="muted">{x.status === 'active' ? t('im Bestand') : x.status === 'empty' ? t('leer') : t('archiviert')}</span>
          {:else if c === 'notes'}<span class="muted">{x.notes}</span>{/if}
        {/snippet}
      </DataTable>
    {/if}
  </div>

  {#if picked.length > 0}
    <div class="bulk">
      <strong>{t('{n} ausgewählt', { n: picked.length })}</strong>
      <button class="btn sm ghost" onclick={() => (selected = new Set(shownSpools.map((x) => x.id)))}>{t('Alle')}</button>
      <span class="grow"></span>
      <button class="btn sm" onclick={() => setLocation(picked)}><Icon name="pin" size={15} /> {t('Ort')}</button>
      <button class="btn sm" onclick={() => (app.labelSpools = picked)}><Icon name="qr" size={15} /> {t('Etiketten')}</button>
      <button class="btn sm" onclick={async () => { await app.run('spools.status', { ids: picked, status: 'archived' }, t('Archiviert')); selected = new Set() }}><Icon name="archive" size={15} /> {t('Archivieren')}</button>
      <button class="btn sm danger" onclick={() => remove(picked)}><Icon name="trash" size={15} /> {t('Löschen')}</button>
      <button class="btn sm ghost icon" onclick={() => (selected = new Set())} aria-label={t('Auswahl aufheben')}><Icon name="close" size={15} /></button>
    </div>
  {/if}
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}

<style>
  .stk.running {
    color: var(--ok);
    border-color: var(--ok);
  }
  .page {
    position: relative;
  }
  .page-tools.second {
    margin-top: -6px;
  }
  .divider {
    width: 1px;
    height: 22px;
    background: var(--line);
    margin: 0 4px;
  }
  .chip.fam {
    padding: 0 10px 0 7px;
  }
  .narrow {
    width: auto;
    height: 30px;
  }
  .zoom {
    width: 96px;
  }
  .crumbs {
    display: flex;
    align-items: center;
    gap: 4px;
    margin-left: 4px;
  }
  .crumb {
    display: inline-flex;
    align-items: center;
    height: 30px;
    padding: 0 8px;
    border: 0;
    border-radius: 8px;
    background: none;
    color: var(--muted);
    font-weight: 600;
    cursor: pointer;
  }
  button.crumb:hover {
    background: var(--hover);
    color: var(--text);
  }
  .crumb.on {
    color: var(--text);
  }
  .first {
    padding-top: 80px;
  }

  /* Kacheln für Marken und Sorten */
  .tiles {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(calc(var(--card) + 40px), 1fr));
    gap: 14px;
  }
  .tile {
    display: flex;
    flex-direction: column;
    align-items: flex-start;
    gap: 6px;
    min-height: 150px;
    padding: 16px;
    border: 1px solid var(--line);
    border-radius: var(--r-md);
    background: var(--panel);
    text-align: left;
    transition: border-color 0.12s;
  }
  .tile:hover {
    border-color: var(--line-2);
  }
  .tile.dim {
    background: transparent;
  }
  .tile.dim .stack,
  .tile.dim .sname {
    opacity: 0.6;
  }
  .stack {
    /* Die Stapelfolge der Spulen gilt nur hier drin, sonst lägen sie über dem Spulenfenster */
    isolation: isolate;
    display: flex;
    align-items: center;
    height: 44px;
    margin-bottom: 8px;
  }
  .mini + .mini {
    margin-left: calc(var(--step) - 44px);
  }
  .mini {
    flex: none;
    filter: drop-shadow(2px 0 3px rgb(0 0 0 / 0.35));
    transition: transform 0.25s var(--ease);
  }
  .tile:hover .mini {
    transform: translateX(calc(var(--i, 0) * var(--spread)));
  }
  .plus {
    flex: none;
    min-width: 30px;
    margin-left: 6px;
    font-size: 13.5px;
    font-weight: 650;
    color: var(--muted);
  }
  .tilebox {
    position: relative;
    display: grid;
    min-width: 0;
  }
  .star,
  .hstar {
    display: grid;
    place-items: center;
    border: 0;
    background: none;
    color: var(--faint);
    cursor: pointer;
  }
  .star {
    position: absolute;
    top: 8px;
    right: 8px;
    z-index: 2;
    width: 30px;
    height: 30px;
    border-radius: 8px;
    opacity: 0.55;
  }
  .hstar {
    display: inline-grid;
    width: 34px;
    height: 34px;
    margin-left: 6px;
    vertical-align: middle;
    border-radius: 8px;
  }
  .tilebox:hover .star,
  .star:focus-visible {
    opacity: 1;
  }
  .star:hover,
  .hstar:hover {
    background: var(--hover);
    color: var(--text);
  }
  .star.on,
  .hstar.on {
    color: var(--accent-text);
    opacity: 1;
  }
  .bname {
    font-family: var(--font-display);
    font-size: 19px;
    max-width: 100%;
  }
  .tfoot {
    display: flex;
    align-items: center;
    gap: 8px;
    margin-top: auto;
  }
  .swatches {
    display: flex;
    flex-wrap: wrap;
    gap: 4px;
    min-height: 22px;
    margin-bottom: 8px;
  }
  .dot {
    width: 20px;
    height: 20px;
    border-radius: 50%;
    box-shadow: 0 0 0 1px rgb(0 0 0 / 0.25) inset, 0 0 0 1px var(--line);
  }
  .sname {
    font-size: 16px;
  }
  .tile.add {
    align-items: center;
    justify-content: center;
    text-align: center;
    border-style: dashed;
    background: transparent;
    color: var(--muted);
  }
  .tile.add:hover {
    border-color: var(--accent);
    color: var(--text);
  }
  .bhead {
    display: flex;
    align-items: flex-start;
    gap: 10px;
    margin-bottom: 18px;
  }
  .bhead h2 {
    font-family: var(--font-display);
    font-size: 26px;
    margin: 0 0 2px;
  }
  .note {
    margin: 6px 0 0;
    color: var(--text-2);
    max-width: 70ch;
  }
  .more {
    margin-top: 26px;
  }
  .more h3 {
    margin: 0 0 10px;
    font-weight: 600;
  }
  .chips {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }

  /* Spulenkarten */
  .shelf {
    margin-bottom: 28px;
  }
  .shelf-head {
    display: flex;
    align-items: baseline;
    gap: 12px;
    padding: 0 2px 10px;
    margin-bottom: 14px;
    border-bottom: 1px solid var(--line);
  }
  .cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(var(--card), 1fr));
    gap: 14px;
  }
  .card {
    position: relative;
    display: flex;
    flex-direction: column;
    gap: 8px;
    padding: 16px 14px 12px;
    border: 1px solid var(--line);
    border-radius: var(--r-md);
    background: var(--panel);
    text-align: left;
    cursor: pointer;
    transition: border-color 0.12s;
  }
  .card:hover {
    border-color: var(--line-2);
  }
  .card:hover .art :global(svg) {
    transform: rotate(-14deg);
  }
  .art :global(svg) {
    transition: transform 0.5s var(--ease);
  }
  .card.picked {
    border-color: var(--accent);
    box-shadow: 0 0 0 1px var(--accent) inset;
  }
  .card.dim .art {
    opacity: 0.55;
  }
  /* Refill: gefülltes Abzeichen oben rechts auf der Karte, sofort sichtbar */
  .refill-tag {
    position: absolute;
    top: 30px;
    right: 9px;
    z-index: 2;
  }
  .art {
    display: grid;
    place-items: center;
    padding: 2px 0 6px;
  }
  .no {
    position: absolute;
    top: 10px;
    right: 12px;
    font-size: 11.5px;
    color: var(--faint);
  }
  .tick {
    position: absolute;
    top: 10px;
    left: 10px;
    width: 20px;
    height: 20px;
    border-radius: 6px;
    border: 1.5px solid var(--line-2);
    background: var(--panel);
    display: grid;
    place-items: center;
    color: transparent;
    opacity: 0;
    transition: opacity 0.1s;
  }
  .card:hover .tick,
  .tick.on {
    opacity: 1;
  }
  .tick.on {
    background: var(--accent);
    border-color: var(--accent);
    color: var(--accent-ink);
  }
  .txt {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .txt strong {
    font-size: 14.5px;
  }
  .amount {
    display: flex;
    align-items: baseline;
    gap: 6px;
  }
  .amount .display-num {
    font-size: 21px;
  }
  .soon {
    color: var(--warn);
  }
  .low {
    color: var(--warn);
  }
  .foot {
    display: flex;
    gap: 5px;
    flex-wrap: wrap;
    min-height: 20px;
  }
  .bulk {
    position: absolute;
    left: 50%;
    bottom: 22px;
    transform: translateX(-50%);
    display: flex;
    align-items: center;
    gap: 8px;
    width: min(760px, calc(100% - 56px));
    padding: 8px 8px 8px 16px;
    border-radius: var(--r-md);
    background: var(--raised);
    border: 1px solid var(--line-2);
    box-shadow: var(--shadow);
    animation: up 0.18s var(--ease);
    z-index: 30;
  }
  @keyframes up {
    from {
      opacity: 0;
      transform: translate(-50%, 10px);
    }
  }
</style>
