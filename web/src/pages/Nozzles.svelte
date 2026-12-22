<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import NozzleGraphic from '../lib/components/NozzleGraphic.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import DataTable, { type Column } from '../lib/components/DataTable.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import type { Nozzle } from '../lib/types'
  import { abrasiveOk, hoursText, mm, nozzleHours, nozzleType, NOZZLE_POSITIONS, sameType, stateLabel } from '../lib/nozzles'
  import { t } from '../lib/i18n.svelte'
  import { date, money, relative } from '../lib/util'
  import { compareUrl } from '../lib/filaments'

  type Filter = 'all' | 'installed' | 'spare' | 'retired'
  let filter = $state<Filter>('all')
  let diameter = $state<number | null>(null)
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)
  let installing = $state<{ n: Nozzle; printerId: string; position: string } | null>(null)

  const s = $derived(app.data.settings)
  const view = $derived(s.nozzleView ?? 'cards')
  const all = $derived(app.data.nozzles)
  const hours = (n: Nozzle) => nozzleHours(n, app.data.jobs)
  const printerName = (id: string | null) => app.data.printers.find((p) => p.id === id)?.name ?? t('Drucker||einer')

  const counts = $derived({
    all: all.length,
    installed: all.filter((n) => n.state === 'installed').length,
    spare: all.filter((n) => n.state === 'new' || n.state === 'used').length,
    retired: all.filter((n) => n.state === 'retired').length,
  })
  const diameters = $derived([...new Set(all.map((n) => n.diameter))].sort((a, b) => a - b))
  // Gibt es den gewählten Durchmesser nicht mehr (oder nur noch einen, dann ohne Filterleiste), gilt der Filter nicht
  const activeDiameter = $derived(diameter != null && diameters.length > 1 && diameters.some((d) => Math.abs(d - diameter!) < 0.001) ? diameter : null)

  const shown = $derived(
    all
      .filter((n) =>
        filter === 'all' ? true : filter === 'installed' ? n.state === 'installed' : filter === 'spare' ? n.state === 'new' || n.state === 'used' : n.state === 'retired',
      )
      .filter((n) => activeDiameter == null || Math.abs(n.diameter - activeDiameter) < 0.001)
      .sort((a, b) => a.diameter - b.diameter || a.material.localeCompare(b.material) || a.number - b.number),
  )

  // Gruppen: je Drucker die eingebauten, dann Ersatz, dann Ausgemustert
  const groups = $derived.by(() => {
    const out: { id: string; title: string; sub?: string; items: Nozzle[] }[] = []
    for (const p of app.data.printers) {
      const items = shown.filter((n) => n.state === 'installed' && n.printerId === p.id).sort((a, b) => a.position.localeCompare(b.position))
      if (!items.length) continue
      const st = app.printers[p.id]
      const reported = (st?.nozzles ?? []).map((x) => x.diameter).filter(Boolean)
      out.push({ id: 'p' + p.id, title: t('Eingebaut in {name}', { name: p.name }), sub: reported.length ? t('Der Drucker meldet: {list}', { list: reported.map((d) => mm(parseFloat(d ?? ''))).join(', ') }) : undefined, items })
    }
    const orphan = shown.filter((n) => n.state === 'installed' && !app.data.printers.some((p) => p.id === n.printerId))
    if (orphan.length) out.push({ id: 'orphan', title: t('Eingebaut in einem gelöschten Drucker'), items: orphan })
    const spare = shown.filter((n) => n.state === 'new' || n.state === 'used').sort((a, b) => Number(a.state === 'used') - Number(b.state === 'used') || a.diameter - b.diameter)
    if (spare.length) out.push({ id: 'spare', title: t('Ersatz'), sub: t('{a} neu, {b} gebraucht', { a: spare.filter((n) => n.state === 'new').length, b: spare.filter((n) => n.state === 'used').length }), items: spare })
    const retired = shown.filter((n) => n.state === 'retired')
    if (retired.length) out.push({ id: 'retired', title: t('Ausgemustert'), items: retired })
    return out
  })

  // Für jede eingebaute Bauart sollte mindestens ein Ersatz da sein
  const noSpare = $derived.by(() => {
    const out: Nozzle[] = []
    for (const n of all.filter((x) => x.state === 'installed')) {
      if (all.some((x) => (x.state === 'new' || x.state === 'used') && sameType(x, n))) continue
      if (!out.some((x) => sameType(x, n))) out.push(n)
    }
    return out
  })

  function shopUrl(n: Nozzle) {
    if (n.shopUrl) return /^https?:\/\//.test(n.shopUrl) ? n.shopUrl : 'https://' + n.shopUrl
    const q = `${n.kind === 'hotend' ? 'hotend' : 'nozzle'} ${n.fits} ${n.diameter}`.trim()
    return /bambu/i.test(n.brand) ? `https://eu.store.bambulab.com/search?q=${encodeURIComponent(q).replace(/%20/g, '+')}` : compareUrl(`${n.brand} ${q}`)
  }

  function startInstall(n: Nozzle) {
    const printerId = n.printerId ?? app.data.printers[0]?.id ?? ''
    if (!printerId) {
      app.toast(t('Noch kein Drucker eingerichtet'), 'warn', { label: t('Einrichten'), run: () => app.go('printers') })
      return
    }
    installing = { n, printerId, position: n.position || 'links' }
  }

  async function install() {
    if (!installing) return
    const r = await app.run('nozzles.install', { id: installing.n.id, printerId: installing.printerId, position: installing.position }, t('#{n} eingebaut', { n: installing.n.number }))
    if (r) installing = null
  }

  const occupant = $derived(
    installing
      ? all.find((x) => x.id !== installing!.n.id && x.state === 'installed' && x.printerId === installing!.printerId && x.position.toLowerCase() === installing!.position.trim().toLowerCase())
      : undefined,
  )

  const takeOut = (n: Nozzle, state: 'used' | 'new' | 'retired') =>
    app.run('nozzles.remove', { id: n.id, state }, state === 'retired' ? t('#{n} ausgemustert', { n: n.number }) : t('#{n} ausgebaut', { n: n.number }))

  async function del(n: Nozzle) {
    const ok = await app.confirm(t('Düse #{n} löschen?', { n: n.number }), t('Sie verschwindet samt Verlauf. Abgenutzte Düsen besser ausmustern, dann bleiben die Stunden erhalten.'), t('Löschen'), true)
    if (ok) app.run('nozzles.delete', { ids: [n.id] }, t('Düse gelöscht'))
  }

  function more(e: MouseEvent, n: Nozzle) {
    e.preventDefault()
    e.stopPropagation()
    const items: MenuItem[] = [{ label: t('Bearbeiten'), icon: 'edit', run: () => (app.nozzleEditor = { nozzle: n, isNew: false, count: 1 }) }]
    if (n.state === 'installed') {
      items.push(
        { label: t('Ausbauen, gebraucht'), icon: 'down', run: () => takeOut(n, 'used') },
        { label: t('Ausbauen, wie neu'), icon: 'down', run: () => takeOut(n, 'new') },
        { label: t('Ausbauen und ausmustern'), icon: 'archive', run: () => takeOut(n, 'retired') },
        { label: t('An andere Stelle setzen …'), icon: 'refresh', run: () => startInstall(n) },
      )
    } else {
      items.push({ label: t('Einbauen …'), icon: 'up', run: () => startInstall(n) })
      if (n.state !== 'new') items.push({ label: t('Als neu markieren'), icon: 'check', run: () => takeOut(n, 'new') })
      if (n.state !== 'used') items.push({ label: t('Als gebraucht markieren'), icon: 'refresh', run: () => takeOut(n, 'used') })
      if (n.state !== 'retired') items.push({ label: t('Ausmustern'), icon: 'archive', run: () => takeOut(n, 'retired') })
    }
    items.push(
      { label: t('Gleiche nachkaufen'), icon: 'cart', run: () => window.open(shopUrl(n), '_blank') },
      { label: t('Gleiche nochmal anlegen'), icon: 'copy', run: () => app.newNozzle({ ...$state.snapshot(n), id: Math.random().toString(16).slice(2, 14), state: 'new', printerId: null, installedAt: null, position: '', hours: 0, log: [] }) },
      { sep: true },
      { label: t('Löschen'), icon: 'trash', danger: true, run: () => del(n) },
    )
    menu = { x: e.clientX, y: e.clientY, items }
  }

  const cols: Column<Nozzle>[] = [
    { id: 'pic', label: '', width: 48, fixed: true },
    { id: 'number', label: t('Nr.'), width: 60, sort: (a, b) => a.number - b.number },
    { id: 'type', label: t('Düse'), fixed: true, sort: (a, b) => a.diameter - b.diameter || a.material.localeCompare(b.material) },
    { id: 'flow', label: t('Fluss'), width: 100, sort: (a, b) => a.flow.localeCompare(b.flow) },
    { id: 'kind', label: t('Bauart'), width: 110, hidden: true },
    { id: 'state', label: t('Zustand'), width: 110, sort: (a, b) => a.state.localeCompare(b.state) },
    { id: 'where', label: t('Wo'), width: 190 },
    { id: 'hours', label: t('Druckstunden'), width: 120, align: 'right', sort: (a, b) => hours(a) - hours(b) },
    { id: 'fits', label: t('Passend für'), width: 110 },
    { id: 'brand', label: t('Marke'), width: 110, hidden: true },
    { id: 'bought', label: t('Gekauft'), width: 100, hidden: true, sort: (a, b) => (a.purchaseDate ?? '').localeCompare(b.purchaseDate ?? '') },
    { id: 'price', label: t('Preis'), width: 90, align: 'right', hidden: true, sort: (a, b) => (a.price ?? 0) - (b.price ?? 0) },
    { id: 'changed', label: t('Geändert'), width: 120, hidden: true, sort: (a, b) => a.updatedAt.localeCompare(b.updatedAt) },
    { id: 'notes', label: t('Notizen'), width: 200, hidden: true },
  ]
</script>

<section class="page">
  <header class="page-head">
    <PageTabs group="printer" />
    <span class="grow"></span>
    <div class="seg" role="group" aria-label={t('Ansicht')}>
      <button class:on={view === 'cards'} onclick={() => app.saveSettings({ nozzleView: 'cards' })} title={t('Karten')}><Icon name="grid" size={16} /></button>
      <button class:on={view === 'table'} onclick={() => app.saveSettings({ nozzleView: 'table' })} title={t('Tabelle')}><Icon name="list" size={16} /></button>
    </div>
    <button class="btn primary" onclick={() => app.newNozzle()}><Icon name="plus" size={17} /> {t('Düse anlegen')}</button>
  </header>
  <div class="page-tools">
    <div class="seg">
      <button class:on={filter === 'all'} onclick={() => (filter = 'all')}>{t('Alle')} <span class="faint">{counts.all}</span></button>
      <button class:on={filter === 'installed'} onclick={() => (filter = 'installed')}>{t('Eingebaut')} <span class="faint">{counts.installed}</span></button>
      <button class:on={filter === 'spare'} onclick={() => (filter = 'spare')}>{t('Ersatz')} <span class="faint">{counts.spare}</span></button>
      <button class:on={filter === 'retired'} onclick={() => (filter = 'retired')}>{t('Ausgemustert')} <span class="faint">{counts.retired}</span></button>
    </div>
    {#if diameters.length > 1}
      <span class="divider"></span>
      {#each diameters as d}
        <button class="chip" class:on={activeDiameter === d} onclick={() => (diameter = activeDiameter === d ? null : d)}>{mm(d)}</button>
      {/each}
    {/if}
  </div>

  <div class="page-body">
    {#if all.length === 0}
      <div class="empty big">
        <NozzleGraphic material="Gehärteter Stahl" size={84} />
        <h3>{t('Noch keine Düsen eingetragen')}</h3>
        <p>{t('Trag die eingebauten Hotends und deine Ersatzdüsen ein. Dann siehst du, was im Drucker steckt, wie viele Stunden eine Düse gelaufen ist und ob für jede Größe Ersatz da ist.')}</p>
        <button class="btn primary" onclick={() => app.newNozzle()}><Icon name="plus" size={16} /> {t('Erste Düse anlegen')}</button>
      </div>
    {:else}
      {#if noSpare.length && filter !== 'retired'}
        <div class="alert">
          <Icon name="alert" size={18} />
          <div>
            <strong>{t('Kein Ersatz im Regal für')}</strong>
            <div class="miss">
              {#each noSpare as n}
                <a class="badge" href={shopUrl(n)} target="_blank" rel="noreferrer" title={t('Im Shop suchen')}>{nozzleType(n)} <Icon name="cart" size={11} /></a>
              {/each}
            </div>
          </div>
        </div>
      {/if}

      {#if view === 'table'}
        <DataTable id="nozzles" columns={cols} rows={shown} key={(n) => n.id} onrowclick={(_, n) => (app.nozzleEditor = { nozzle: n, isNew: false, count: 1 })} onrowcontext={more}>
          {#snippet cell(n, c)}
            {#if c === 'pic'}<NozzleGraphic material={n.material} flow={n.flow} kind={n.kind} size={30} dim={n.state === 'retired'} />
            {:else if c === 'number'}<span class="num muted">#{n.number}</span>
            {:else if c === 'type'}<strong>{mm(n.diameter)}</strong> <span class="muted">{t(n.material)}</span>
            {:else if c === 'flow'}{t(n.flow)}
            {:else if c === 'kind'}<span class="muted">{n.kind === 'hotend' ? t('Hotend') : t('Nur Düse')}</span>
            {:else if c === 'state'}<span class="badge {n.state}">{stateLabel(n.state)}</span>
            {:else if c === 'where'}<span class="muted">{n.state === 'installed' ? `${printerName(n.printerId)}${n.position ? ', ' + t(n.position) : ''}` : n.location || '–'}</span>
            {:else if c === 'hours'}<span class="num">{hoursText(hours(n))}</span>
            {:else if c === 'fits'}<span class="muted">{n.fits || '–'}</span>
            {:else if c === 'brand'}<span class="muted">{n.brand}</span>
            {:else if c === 'bought'}<span class="muted">{date(n.purchaseDate)}</span>
            {:else if c === 'price'}<span class="num">{money(n.price, s.currency)}</span>
            {:else if c === 'changed'}<span class="muted">{relative(n.updatedAt)}</span>
            {:else if c === 'notes'}<span class="muted">{n.notes}</span>{/if}
          {/snippet}
        </DataTable>
      {:else}
        {#each groups as g (g.id)}
          <section class="group">
            <div class="ghead">
              <h2>{g.title}</h2>
              {#if g.sub}<span class="muted small">{g.sub}</span>{/if}
            </div>
            <div class="cards">
              {#each g.items as n (n.id)}
                {@const h = hours(n)}
                <!-- svelte-ignore a11y_no_static_element_interactions -->
                <div class="card" class:retired={n.state === 'retired'} oncontextmenu={(e) => more(e, n)}>
                  <span class="no num">#{n.number}</span>
                  <button class="pic" onclick={() => (app.nozzleEditor = { nozzle: n, isNew: false, count: 1 })} aria-label={t('Bearbeiten')}>
                    <NozzleGraphic material={n.material} flow={n.flow} kind={n.kind} size={76} dim={n.state === 'retired'} />
                  </button>
                  <div class="txt">
                    <strong class="display-num">{mm(n.diameter)}</strong>
                    <span class="small">{t(n.material)}{n.flow !== 'Standard' ? `, ${t(n.flow)}` : ''}</span>
                    <span class="muted small ellipsis">{[n.kind === 'hotend' ? t('Hotend') : t('Nur Düse'), n.fits, n.brand].filter(Boolean).join(' · ')}</span>
                  </div>
                  <div class="facts small">
                    <span class="badge {n.state}">{n.state === 'installed' && n.position ? t(n.position) : stateLabel(n.state)}</span>
                    <span class="num muted" title={t('Druckstunden')}><Icon name="clock" size={12} /> {hoursText(h)}</span>
                    {#if n.state !== 'installed' && n.location}<span class="muted ellipsis"><Icon name="pin" size={12} /> {n.location}</span>{/if}
                    {#if !abrasiveOk(n.material)}<span class="faint" title={t('Kohle- und Glasfaser schleifen diese Düse schnell ab')}>{t('nicht für CF/GF')}</span>{/if}
                  </div>
                  <div class="acts">
                    {#if n.state === 'installed'}
                      <button class="btn sm" onclick={() => takeOut(n, 'used')} title={t('Als gebraucht in den Ersatz legen')}><Icon name="down" size={14} /> {t('Ausbauen')}</button>
                    {:else if n.state !== 'retired'}
                      <button class="btn sm" onclick={() => startInstall(n)}><Icon name="up" size={14} /> {t('Einbauen')}</button>
                    {/if}
                    <button class="btn sm ghost icon" onclick={(e) => more(e, n)} aria-label={t('Weitere Aktionen')}><Icon name="more" size={16} /></button>
                  </div>
                </div>
              {/each}
            </div>
          </section>
        {/each}
      {/if}
    {/if}
  </div>
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}

{#if installing}
  <Modal title={t('Düse #{n} einbauen', { n: installing.n.number })} subtitle={nozzleType(installing.n)} width={460} onclose={() => (installing = null)}>
    <form id="install" class="grid2" onsubmit={(e) => { e.preventDefault(); install() }}>
      <label class="field span2">
        <span>{t('Drucker||einer')}</span>
        <select class="input" bind:value={installing.printerId}>
          {#each app.data.printers as p}<option value={p.id}>{p.name} ({p.model})</option>{/each}
        </select>
      </label>
      <label class="field span2">
        <span>{t('Stelle')}</span>
        <input class="input" list="mm-nozzle-pos" bind:value={installing.position} placeholder={t('z. B. links, rechts oder Halter 2')} />
      </label>
      {#if occupant}
        <p class="span2 small hint"><Icon name="info" size={14} /> {t('Dort steckt #{n} ({type}). Sie wird als gebraucht ausgebaut.', { n: occupant.number, type: nozzleType(occupant) })}</p>
      {/if}
    </form>
    <datalist id="mm-nozzle-pos">{#each NOZZLE_POSITIONS as p}<option value={p} label={t(p) === p ? undefined : t(p)}></option>{/each}</datalist>
    {#snippet footer()}
      <button class="btn ghost" onclick={() => (installing = null)}>{t('Abbrechen')}</button>
      <button class="btn primary" type="submit" form="install">{t('Einbauen')}</button>
    {/snippet}
  </Modal>
{/if}

<style>
  .divider {
    width: 1px;
    height: 22px;
    background: var(--line);
    margin: 0 4px;
  }
  .alert {
    display: flex;
    gap: 12px;
    align-items: flex-start;
    padding: 12px 14px;
    margin-bottom: 18px;
    border-radius: var(--r-md);
    border: 1px solid color-mix(in srgb, var(--warn) 45%, transparent);
    background: color-mix(in srgb, var(--warn) 10%, transparent);
    color: var(--warn);
  }
  .alert strong {
    color: var(--text);
  }
  .miss {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
    margin-top: 6px;
  }
  .miss .badge {
    display: inline-flex;
    align-items: center;
    gap: 4px;
    color: var(--text);
  }
  .group {
    margin-bottom: 28px;
  }
  .ghead {
    display: flex;
    align-items: baseline;
    gap: 12px;
    padding: 0 2px 10px;
    margin-bottom: 14px;
    border-bottom: 1px solid var(--line);
  }
  .ghead h2 {
    margin: 0;
  }
  .cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(214px, 1fr));
    gap: 14px;
  }
  .card {
    position: relative;
    display: flex;
    flex-direction: column;
    gap: 10px;
    padding: 14px;
    border: 1px solid var(--line);
    border-radius: var(--r-md);
    background: var(--panel);
  }
  .card:hover {
    border-color: var(--line-2);
  }
  .card.retired {
    background: transparent;
  }
  .no {
    position: absolute;
    top: 10px;
    right: 12px;
    font-size: 11.5px;
    color: var(--faint);
  }
  .pic {
    display: grid;
    place-items: center;
    height: 92px;
    border: 0;
    border-radius: 12px;
    background: var(--raised);
    cursor: pointer;
  }
  .txt {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .txt .display-num {
    font-size: 22px;
  }
  .facts {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 6px 10px;
    min-width: 0;
  }
  .facts span {
    display: inline-flex;
    align-items: center;
    gap: 4px;
  }
  .badge.installed {
    background: var(--accent-soft);
    color: var(--accent);
    border-color: transparent;
  }
  .badge.new {
    color: var(--ok);
  }
  .badge.retired {
    color: var(--faint);
  }
  .acts {
    display: flex;
    gap: 6px;
    margin-top: auto;
  }
  .acts .btn:first-child {
    flex: 1;
    justify-content: center;
  }
  .hint {
    display: flex;
    align-items: center;
    gap: 6px;
    margin: 0;
    color: var(--text-2);
  }
</style>
