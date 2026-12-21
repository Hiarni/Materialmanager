<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import type { Spool } from '../lib/types'
  import { grams, pct, spoolTitle, colorFamily, FAMILY_SWATCH, relative, money, pricePerKg, toCsv, today, lowLimit } from '../lib/util'
  import { call } from '../lib/api'

  let query = $state('')
  let material = $state<string | null>(app.spoolFilter?.material ?? null)
  let family = $state<string | null>(null)
  let status = $state<'active' | 'empty' | 'archived' | 'all'>('active')
  let location = $state<string>(app.spoolFilter?.location ?? '')
  let lowOnly = $state(app.spoolFilter?.low ?? false)
  let sort = $state<'used' | 'remaining' | 'brand' | 'material' | 'color' | 'number' | 'added'>('material')
  let selected = $state<Set<string>>(new Set())
  let lastClicked: string | null = null
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)
  app.spoolFilter = null

  const view = $derived(app.data.settings.spoolView)
  const isLowSpool = (s: Spool) => s.status === 'active' && s.remaining < lowLimit(s, app.data.settings)

  const byStatus = $derived(app.data.spools.filter((s) => status === 'all' || s.status === status))

  const materials = $derived.by(() => {
    const m = new Map<string, number>()
    for (const s of byStatus) m.set(s.material, (m.get(s.material) ?? 0) + 1)
    return [...m.entries()].sort((a, b) => b[1] - a[1])
  })

  const families = $derived.by(() => {
    const m = new Map<string, number>()
    for (const s of byStatus) {
      const f = colorFamily(s.colors[0])
      m.set(f, (m.get(f) ?? 0) + 1)
    }
    return Object.keys(FAMILY_SWATCH).filter((f) => m.has(f)).map((f) => [f, m.get(f)!] as const)
  })

  const locations = $derived([...new Set(app.data.spools.map((s) => s.location).filter(Boolean))].sort())

  const filtered = $derived.by(() => {
    const words = query.toLowerCase().split(/\s+/).filter(Boolean)
    let list = byStatus.filter((s) => {
      if (material && s.material !== material) return false
      if (family && colorFamily(s.colors[0]) !== family) return false
      if (location && s.location !== location) return false
      if (lowOnly && !isLowSpool(s)) return false
      if (words.length) {
        const hay = `#${s.number} ${s.brand} ${s.material} ${s.variant} ${s.colorName} ${s.colors.join(' ')} ${s.location} ${s.shop} ${s.lot} ${s.notes} ${s.tags.join(' ')}`.toLowerCase()
        if (!words.every((w) => hay.includes(w))) return false
      }
      return true
    })
    const cmp: Record<string, (a: Spool, b: Spool) => number> = {
      used: (a, b) => (b.lastUsedAt ?? b.updatedAt).localeCompare(a.lastUsedAt ?? a.updatedAt),
      remaining: (a, b) => a.remaining - b.remaining,
      brand: (a, b) => a.brand.localeCompare(b.brand) || a.material.localeCompare(b.material),
      material: (a, b) => a.material.localeCompare(b.material) || a.variant.localeCompare(b.variant) || hue(a) - hue(b),
      color: (a, b) => hue(a) - hue(b),
      number: (a, b) => a.number - b.number,
      added: (a, b) => b.createdAt.localeCompare(a.createdAt),
    }
    return [...list].sort(cmp[sort])
  })

  function hue(s: Spool) {
    const fam = Object.keys(FAMILY_SWATCH).indexOf(colorFamily(s.colors[0]))
    return fam * 1000 - s.remaining / 10
  }

  // Im Regal nach Material gruppieren
  const groups = $derived.by(() => {
    if (sort !== 'material') return [{ name: '', items: filtered, total: filtered.reduce((a, s) => a + s.remaining, 0) }]
    const m = new Map<string, Spool[]>()
    for (const s of filtered) {
      const k = s.material || 'Ohne Material'
      if (!m.has(k)) m.set(k, [])
      m.get(k)!.push(s)
    }
    return [...m.entries()].map(([name, items]) => ({ name, items, total: items.reduce((a, s) => a + s.remaining, 0) }))
  })

  function click(e: MouseEvent, s: Spool) {
    if (e.ctrlKey || e.metaKey) {
      toggle(s.id)
    } else if (e.shiftKey && lastClicked) {
      const ids = filtered.map((x) => x.id)
      const a = ids.indexOf(lastClicked), b = ids.indexOf(s.id)
      const next = new Set(selected)
      for (const id of ids.slice(Math.min(a, b), Math.max(a, b) + 1)) next.add(id)
      selected = next
    } else if (selected.size > 0) {
      toggle(s.id)
    } else {
      app.openSpool(s.id)
    }
    lastClicked = s.id
  }

  function toggle(id: string) {
    const next = new Set(selected)
    if (next.has(id)) next.delete(id)
    else next.add(id)
    selected = next
  }

  function context(e: MouseEvent, s: Spool) {
    e.preventDefault()
    const ids = selected.has(s.id) ? [...selected] : [s.id]
    const many = ids.length > 1
    menu = {
      x: e.clientX,
      y: e.clientY,
      items: [
        { label: 'Öffnen', icon: 'eye', run: () => app.openSpool(s.id), disabled: many },
        { label: 'Bearbeiten', icon: 'edit', run: () => app.editSpool(s.id), disabled: many },
        { label: 'Wiegen', icon: 'scale', run: () => (app.weighDialog = s.id), disabled: many },
        { label: 'Duplizieren', icon: 'copy', run: () => app.run('spools.duplicate', { id: s.id, count: 1 }, 'Spule dupliziert'), disabled: many },
        { sep: true },
        { label: many ? `Etiketten drucken (${ids.length})` : 'Etikett drucken', icon: 'qr', run: () => (app.labelSpools = ids) },
        { label: 'Ort festlegen …', icon: 'pin', run: () => setLocation(ids) },
        s.status === 'archived'
          ? { label: 'Zurück in den Bestand', icon: 'inbox', run: () => app.run('spools.status', { ids, status: 'active' }) }
          : { label: 'Archivieren', icon: 'archive', run: () => app.run('spools.status', { ids, status: 'archived' }, many ? `${ids.length} Spulen archiviert` : 'Spule archiviert') },
        { sep: true },
        { label: many ? `${ids.length} Spulen löschen` : 'Löschen', icon: 'trash', danger: true, run: () => remove(ids) },
      ],
    }
  }

  async function setLocation(ids: string[]) {
    const loc = await app.prompt('Ort festlegen', 'Wo liegen die Spulen?', '', 'Festlegen')
    if (loc != null) await app.run('spools.location', { ids, location: loc }, 'Ort gespeichert')
    selected = new Set()
  }

  async function remove(ids: string[]) {
    const ok = await app.confirm(
      ids.length > 1 ? `${ids.length} Spulen löschen?` : 'Spule löschen?',
      'Die Spulen und ihr Verbrauchsverlauf werden entfernt. Leere Spulen besser archivieren, dann bleibt die Statistik erhalten.',
      'Löschen',
      true,
    )
    if (!ok) return
    await app.run('spools.delete', { ids }, ids.length > 1 ? `${ids.length} Spulen gelöscht` : 'Spule gelöscht')
    selected = new Set()
  }

  async function exportCsv() {
    const rows: (string | number | null)[][] = [
      ['Nummer', 'Marke', 'Material', 'Variante', 'Farbname', 'Farben', 'Durchmesser', 'Netto (g)', 'Leerspule (g)', 'Rest (g)', 'Preis', 'Kaufdatum', 'Shop', 'Shop-Link', 'Ort', 'Charge', 'Düse min', 'Düse max', 'Bett', 'Status', 'Notizen'],
      ...app.data.spools.map((s) => [s.number, s.brand, s.material, s.variant, s.colorName, s.colors.join(' '), s.diameter, s.netWeight, s.spoolWeight, s.remaining, s.price, s.purchaseDate, s.shop, s.shopUrl, s.location, s.lot, s.nozzleMin, s.nozzleMax, s.bedTemp, s.status, s.notes]),
    ]
    const f = await app.run<string>('data.saveText', { title: 'Spulen als CSV speichern', filter: 'CSV|*.csv', name: `Spulen-${today()}.csv`, content: toCsv(rows) })
    if (f) app.toast('CSV gespeichert', 'ok')
  }

  function onKey(e: KeyboardEvent) {
    if ((e.target as HTMLElement)?.tagName === 'INPUT') return
    if (e.key === 'Escape') selected = new Set()
    if (e.key === 'a' && e.ctrlKey) {
      selected = new Set(filtered.map((s) => s.id))
      e.preventDefault()
    }
    if (e.key === 'Delete' && selected.size) remove([...selected])
    if (e.key === 'n' && e.ctrlKey) {
      app.newSpool()
      e.preventDefault()
    }
  }

  const statusCounts = $derived({
    active: app.data.spools.filter((s) => s.status === 'active').length,
    empty: app.data.spools.filter((s) => s.status === 'empty').length,
    archived: app.data.spools.filter((s) => s.status === 'archived').length,
  })
</script>

<svelte:window onkeydown={onKey} />

<section class="page">
  <header class="page-head">
    <h1>Spulen</h1>
    <div class="search">
      <Icon name="search" size={16} />
      <input class="input" placeholder="Suchen: Farbe, Marke, Ort, #12 …" bind:value={query} />
    </div>
    <div class="seg" role="group" aria-label="Ansicht">
      <button class:on={view === 'shelf'} onclick={() => app.saveSettings({ spoolView: 'shelf' })} title="Regal"><Icon name="shelf" size={16} /></button>
      <button class:on={view === 'table'} onclick={() => app.saveSettings({ spoolView: 'table' })} title="Tabelle"><Icon name="list" size={16} /></button>
    </div>
    <button class="btn icon" title="Als CSV exportieren" onclick={exportCsv}><Icon name="download" size={17} /></button>
    <button class="btn primary" onclick={() => app.newSpool()}><Icon name="plus" size={17} /> Spule anlegen</button>
  </header>

  <div class="page-tools">
    <div class="seg">
      <button class:on={status === 'active'} onclick={() => (status = 'active')}>Im Bestand <span class="faint">{statusCounts.active}</span></button>
      <button class:on={status === 'empty'} onclick={() => (status = 'empty')}>Leer <span class="faint">{statusCounts.empty}</span></button>
      <button class:on={status === 'archived'} onclick={() => (status = 'archived')}>Archiv <span class="faint">{statusCounts.archived}</span></button>
      <button class:on={status === 'all'} onclick={() => (status = 'all')}>Alle</button>
    </div>
    <span class="divider"></span>
    <button class="chip" class:on={lowOnly} onclick={() => (lowOnly = !lowOnly)}><Icon name="alert" size={14} /> Wird knapp</button>
    {#each materials as [m, n]}
      <button class="chip" class:on={material === m} onclick={() => (material = material === m ? null : m)}>{m} <span class="count">{n}</span></button>
    {/each}
  </div>
  <div class="page-tools second">
    {#each families as [f, n]}
      <button class="chip fam" class:on={family === f} onclick={() => (family = family === f ? null : f)} title="{f} ({n})">
        <span class="swatch" style:background={FAMILY_SWATCH[f]}></span>{f}
      </button>
    {/each}
    <span class="grow"></span>
    {#if locations.length}
      <select class="input sel" bind:value={location} aria-label="Ort">
        <option value="">Alle Orte</option>
        {#each locations as l}<option value={l}>{l}</option>{/each}
      </select>
    {/if}
    <select class="input sel" bind:value={sort} aria-label="Sortierung">
      <option value="material">Nach Material</option>
      <option value="color">Nach Farbe</option>
      <option value="remaining">Wenigste Restmenge</option>
      <option value="used">Zuletzt benutzt</option>
      <option value="added">Zuletzt angelegt</option>
      <option value="brand">Nach Marke</option>
      <option value="number">Nach Nummer</option>
    </select>
  </div>

  <div class="page-body">
    {#if app.data.spools.length === 0}
      <div class="empty first">
        <SpoolGraphic colors={['#2E3643']} pct={0} size={110} empty />
        <h3>Noch keine Spulen im Regal</h3>
        <p>Lege deine Spulen einmal an. Danach siehst du jederzeit, was noch da ist, was knapp wird und was ein Druck verbraucht hat.</p>
        <div class="row">
          <button class="btn primary" onclick={() => app.newSpool()}><Icon name="plus" size={17} /> Erste Spule anlegen</button>
          {#if app.printerList.some((p) => p.link === 'online')}
            <button class="btn" onclick={() => app.go('printers')}><Icon name="printer" size={17} /> Aus dem AMS übernehmen</button>
          {/if}
        </div>
      </div>
    {:else if filtered.length === 0}
      <div class="empty">
        <h3>Keine Spule passt zu diesem Filter</h3>
        <button class="btn" onclick={() => { query = ''; material = null; family = null; location = ''; lowOnly = false }}>Filter zurücksetzen</button>
      </div>
    {:else if view === 'shelf'}
      {#each groups as g (g.name)}
        <div class="shelf">
          {#if g.name}
            <div class="shelf-head">
              <h2>{g.name}</h2>
              <span class="muted num">{g.items.length} {g.items.length === 1 ? 'Spule' : 'Spulen'}, {grams(g.total)}</span>
            </div>
          {/if}
          <div class="cards">
            {#each g.items as s (s.id)}
              {@const slot = app.slotOf(s.id)}
              {@const isLow = isLowSpool(s)}
              <button
                class="card"
                class:sel={selected.has(s.id)}
                class:dim={s.status !== 'active'}
                onclick={(e) => click(e, s)}
                oncontextmenu={(e) => context(e, s)}
              >
                <span class="tick" class:on={selected.has(s.id)} role="checkbox" aria-checked={selected.has(s.id)} tabindex="-1"
                  onclick={(e) => { e.stopPropagation(); toggle(s.id) }} onkeydown={() => {}}>
                  <Icon name="check" size={13} stroke={2.6} />
                </span>
                <span class="no num">#{s.number}</span>
                <div class="art"><SpoolGraphic colors={s.colors} pct={pct(s)} size={112} variant={s.variant} active={!!slot} /></div>
                <div class="txt">
                  <strong class="ellipsis">{s.colorName || 'Ohne Farbname'}</strong>
                  <span class="muted ellipsis small">{[s.brand, spoolTitle(s)].filter(Boolean).join(' ')}</span>
                </div>
                <div class="amount">
                  <span class="display-num" class:low={isLow}>{grams(s.remaining)}</span>
                  <span class="faint small num">von {grams(s.netWeight)}</span>
                </div>
                <div class="bar"><i style:width="{pct(s) * 100}%" style:background={isLow ? 'var(--warn)' : s.colors[0]}></i></div>
                <div class="foot">
                  {#if slot}<span class="badge accent"><Icon name="link" size={11} /> {slot.slot.replace('AMS ', 'AMS ')}</span>
                  {:else if s.location}<span class="badge"><Icon name="pin" size={11} /> {s.location}</span>{/if}
                  {#if s.rfidUuid}<span class="badge" title="Bambu-Spule mit RFID">RFID</span>{/if}
                  {#if s.status === 'empty'}<span class="badge bad">leer</span>{/if}
                  {#if s.status === 'archived'}<span class="badge">archiviert</span>{/if}
                </div>
              </button>
            {/each}
          </div>
        </div>
      {/each}
    {:else}
      <table class="table">
        <thead>
          <tr>
            <th style="width:48px"></th>
            <th>Nr.</th>
            <th>Farbe</th>
            <th>Material</th>
            <th>Marke</th>
            <th style="text-align:right">Rest</th>
            <th style="width:120px"></th>
            <th>Ort</th>
            <th style="text-align:right">Preis/kg</th>
            <th>Zuletzt benutzt</th>
          </tr>
        </thead>
        <tbody>
          {#each filtered as s (s.id)}
            {@const slot = app.slotOf(s.id)}
            <tr class:sel={selected.has(s.id)} onclick={(e) => click(e, s)} oncontextmenu={(e) => context(e, s)}>
              <td><SpoolGraphic colors={s.colors} pct={pct(s)} size={30} variant={s.variant} /></td>
              <td class="num muted">#{s.number}</td>
              <td><strong>{s.colorName || '–'}</strong></td>
              <td>{spoolTitle(s)}</td>
              <td class="muted">{s.brand || '–'}</td>
              <td class="num" style="text-align:right" class:low={isLowSpool(s)}>{grams(s.remaining)}</td>
              <td><div class="bar"><i style:width="{pct(s) * 100}%" style:background={s.colors[0]}></i></div></td>
              <td>{slot ? slot.slot : s.location || '–'}</td>
              <td class="num" style="text-align:right">{money(pricePerKg(s), app.data.settings.currency)}</td>
              <td class="muted">{relative(s.lastUsedAt)}</td>
            </tr>
          {/each}
        </tbody>
      </table>
    {/if}
  </div>

  {#if selected.size > 0}
    <div class="bulk">
      <strong>{selected.size} ausgewählt</strong>
      <button class="btn sm ghost" onclick={() => (selected = new Set(filtered.map((s) => s.id)))}>Alle</button>
      <span class="grow"></span>
      <button class="btn sm" onclick={() => setLocation([...selected])}><Icon name="pin" size={15} /> Ort</button>
      <button class="btn sm" onclick={() => (app.labelSpools = [...selected])}><Icon name="qr" size={15} /> Etiketten</button>
      <button class="btn sm" onclick={async () => { await app.run('spools.status', { ids: [...selected], status: 'archived' }, 'Archiviert'); selected = new Set() }}><Icon name="archive" size={15} /> Archivieren</button>
      <button class="btn sm danger" onclick={() => remove([...selected])}><Icon name="trash" size={15} /> Löschen</button>
      <button class="btn sm ghost icon" onclick={() => (selected = new Set())} aria-label="Auswahl aufheben"><Icon name="close" size={15} /></button>
    </div>
  {/if}
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}

<style>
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
  .sel {
    width: auto;
    height: 30px;
  }
  .first {
    padding-top: 80px;
  }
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
    grid-template-columns: repeat(auto-fill, minmax(184px, 1fr));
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
    transition: border-color 0.12s, transform 0.12s var(--ease);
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
  .card.sel {
    border-color: var(--accent);
    box-shadow: 0 0 0 1px var(--accent) inset;
  }
  .card.dim .art {
    opacity: 0.55;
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
  .low {
    color: var(--warn);
  }
  .foot {
    display: flex;
    gap: 5px;
    flex-wrap: wrap;
    min-height: 20px;
  }
  .table tr {
    cursor: pointer;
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
