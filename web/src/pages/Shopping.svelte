<script lang="ts">
  import { judgePrice, priceHistory } from '../lib/prices'
  import { app } from '../lib/state.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import MountBadge from '../lib/components/MountBadge.svelte'
  import DataTable, { type Column } from '../lib/components/DataTable.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import type { ShoppingItem, Spool } from '../lib/types'
  import { lackingSpools } from '../lib/brands'
  import { catalogSpoolWeight, shopUrlFor } from '../lib/filaments'
  import { date, grams, lowLimit, money } from '../lib/util'
  import { t, tn } from '../lib/i18n.svelte'

  type Filter = 'open' | 'ordered' | 'bought' | 'all'
  let filter = $state<Filter>('open')
  let query = $state('')
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)
  let busy = $state<string[]>([])

  const s = $derived(app.data.settings)
  const view = $derived(s.shoppingView ?? 'list')
  const group = $derived(s.shoppingGroup ?? 'shop')
  const sort = $derived(s.shoppingSort ?? 'priority')
  const all = $derived(app.data.shopping ?? [])
  const cur = $derived(s.currency)

  const name = (x: ShoppingItem) => [x.brand, x.material, x.variant].filter(Boolean).join(' ')
  const label = (x: ShoppingItem) => `${name(x)}${x.colorName ? ', ' + t(x.colorName) : ''}`
  // Angebot einordnen: günstiger oder teurer als bisher für diese Sorte bezahlt
  const judge = (x: ShoppingItem) => (x.status === 'bought' ? null : judgePrice(x.price, x.netWeight, priceHistory(x, app.data.spools)))
  const total = (x: ShoppingItem) => (x.price != null ? x.price * x.quantity : null)
  const PRIO: Record<ShoppingItem['priority'], number> = { high: 0, normal: 1, low: 2 }
  const prioLabel = (p: ShoppingItem['priority']) => (p === 'high' ? t('Hoch') : p === 'low' ? t('Niedrig') : t('Normal'))
  const statusLabel = (st: ShoppingItem['status']) => (st === 'ordered' ? t('Bestellt') : st === 'bought' ? t('Gekauft') : t('Offen'))

  const counts = $derived({
    open: all.filter((x) => x.status === 'open').length,
    ordered: all.filter((x) => x.status === 'ordered').length,
    bought: all.filter((x) => x.status === 'bought').length,
    all: all.length,
  })

  const shown = $derived.by(() => {
    const q = query.trim().toLowerCase()
    const list = all
      .filter((x) => filter === 'all' || x.status === filter)
      .filter((x) => !q || [label(x), x.shop, x.notes, x.article].join(' ').toLowerCase().includes(q))
    const by: Record<string, (a: ShoppingItem, b: ShoppingItem) => number> = {
      priority: (a, b) => PRIO[a.priority] - PRIO[b.priority] || b.createdAt.localeCompare(a.createdAt),
      added: (a, b) => b.createdAt.localeCompare(a.createdAt),
      name: (a, b) => label(a).localeCompare(label(b)),
      price: (a, b) => (total(b) ?? -1) - (total(a) ?? -1),
    }
    return [...list].sort(by[sort] ?? by.priority)
  })

  // Gruppen nach Einstellung: Shop, Marke, Wichtigkeit oder Sorte
  const groups = $derived.by(() => {
    if (group === 'none') return [{ key: '', title: '', items: shown }]
    const keyOf = (x: ShoppingItem) =>
      group === 'shop' ? x.shop || t('Ohne Shop') : group === 'brand' ? x.brand || t('Ohne Marke') : group === 'material' ? [x.material, x.variant].filter(Boolean).join(' ') : prioLabel(x.priority)
    const map = new Map<string, ShoppingItem[]>()
    for (const x of shown) {
      const k = keyOf(x)
      map.set(k, [...(map.get(k) ?? []), x])
    }
    const order = group === 'priority' ? (k: string) => [t('Hoch'), t('Normal'), t('Niedrig')].indexOf(k) : null
    return [...map.entries()]
      .sort((a, b) => (order ? order(a[0]) - order(b[0]) : a[0].localeCompare(b[0])))
      .map(([key, items]) => ({ key, title: key, items }))
  })

  const sumOf = (items: ShoppingItem[]) => items.reduce((a, x) => a + (total(x) ?? 0), 0)
  const openItems = $derived(all.filter((x) => x.status !== 'bought'))
  const openSum = $derived(sumOf(openItems))
  const missingPrice = $derived(openItems.filter((x) => x.price == null).length)
  const openWeight = $derived(openItems.reduce((a, x) => a + x.netWeight * x.quantity, 0))

  // Refills brauchen Mehrwegspulen: offene Refills gegen leere Mehrwegspulen
  const openRefills = $derived(openItems.filter((x) => x.mount === 'refill').reduce((a, x) => a + x.quantity, 0))
  const freeReusable = $derived((app.data.emptySpools ?? []).filter((e) => e.reusable).reduce((a, e) => a + e.count, 0))
  const lacking = $derived(s.refillSpoolCheck !== false ? lackingSpools(openItems, app.data.emptySpools ?? []) : 0)

  // Vorschläge: Spulen, die knapp werden oder bald leer sind und noch nicht offen auf der Liste stehen
  const onList = (sp: Spool) =>
    openItems.some((x) => x.fromSpoolId === sp.id || (x.brand === sp.brand && x.material === sp.material && x.variant === sp.variant && x.colorName === sp.colorName && x.colors.join().toUpperCase() === sp.colors.join().toUpperCase() && x.mount === (sp.mount ?? 'spool')))
  const suggestions = $derived.by(() => {
    if (s.shoppingSuggest === false) return []
    return app.data.spools
      .filter((sp) => sp.status === 'active' && (sp.remaining < lowLimit(sp, s) || (app.forecastOf(sp)?.days ?? 1e9) <= (s.forecastWarnDays ?? 21)) && !onList(sp))
      .sort((a, b) => a.remaining - b.remaining)
      .slice(0, 8)
  })

  async function setStatus(x: ShoppingItem, status: ShoppingItem['status']) {
    await app.run('shopping.status', { ids: [x.id], status }, status === 'ordered' ? t('Als bestellt markiert') : t('Wieder offen'))
  }

  async function buy(x: ShoppingItem) {
    if (busy.includes(x.id)) return
    busy = [...busy, x.id]
    try {
      const made = await app.run<Spool[]>('shopping.buy', { id: x.id, location: '', useEmpty: s.refillUsesEmpty !== false, spoolWeight: catalogSpoolWeight(x.brand) })
      if (made) app.toast(tn(made.length, '{n} Spule im Bestand angelegt', '{n} Spulen im Bestand angelegt'), 'ok', made.length === 1 ? { label: t('Öffnen'), run: () => (app.spoolDrawer = made[0].id) } : undefined)
    } finally {
      busy = busy.filter((id) => id !== x.id)
    }
  }

  async function qty(x: ShoppingItem, delta: number) {
    // Erst nach dem Neuladen weiter: sonst rechnen zwei schnelle Klicks mit demselben alten Wert
    if (busy.includes(x.id)) return
    const n = Math.min(99, Math.max(1, x.quantity + delta))
    if (n === x.quantity) return
    busy = [...busy, x.id]
    try {
      await app.run('shopping.save', { item: { ...x, quantity: n } })
      await app.reload().catch(() => {})
    } finally {
      busy = busy.filter((id) => id !== x.id)
    }
  }

  async function remove(ids: string[]) {
    if (s.confirmDelete && !(await app.confirm(t('Von der Einkaufsliste löschen?'), tn(ids.length, '{n} Eintrag wird gelöscht.', '{n} Einträge werden gelöscht.'), t('Löschen'), true))) return
    await app.run('shopping.delete', { ids }, t('Gelöscht'))
  }

  function more(e: MouseEvent, x: ShoppingItem) {
    e.preventDefault()
    menu = {
      x: e.clientX,
      y: e.clientY,
      items: [
        { label: t('Bearbeiten'), icon: 'edit', run: () => app.editShopping(x.id) },
        { label: t('Im Shop öffnen'), icon: 'external', run: () => window.open(shopUrlFor(x).url, '_blank') },
        x.status === 'open'
          ? { label: t('Als bestellt markieren'), icon: 'send', run: () => setStatus(x, 'ordered') }
          : { label: t('Wieder offen'), icon: 'refresh', run: () => setStatus(x, 'open'), disabled: x.status === 'bought' },
        { label: t('Gekauft, in den Bestand'), icon: 'inbox', run: () => buy(x), disabled: x.status === 'bought' },
        { label: t('Noch einmal auf die Liste'), icon: 'copy', run: () => app.newShopping({ ...x, id: Math.random().toString(16).slice(2, 14), status: 'open', quantity: 1, orderedAt: null, boughtAt: null }) },
        { label: t('Löschen'), icon: 'trash', danger: true, run: () => remove([x.id]) },
      ],
    }
  }

  async function copyList() {
    const lines = openItems.map((x) => `${x.quantity}× ${label(x)}${x.mount === 'refill' ? ' (Refill)' : ''}, ${grams(x.netWeight)}${x.price != null ? `, ${money(x.price, cur)}` : ''}${x.shopUrl ? `\n   ${x.shopUrl}` : ''}`)
    await navigator.clipboard.writeText(lines.join('\n'))
    app.toast(t('Einkaufsliste kopiert'), 'ok')
  }

  const cols: Column<ShoppingItem>[] = [
    { id: 'pic', label: '', width: 52, fixed: true },
    { id: 'name', label: t('Filament'), fixed: true, sort: (a, b) => label(a).localeCompare(label(b)) },
    { id: 'mount', label: t('Spule/Refill'), width: 104, sort: (a, b) => a.mount.localeCompare(b.mount) },
    { id: 'weight', label: t('Netto'), width: 80, align: 'right', sort: (a, b) => a.netWeight - b.netWeight },
    { id: 'qty', label: t('Menge'), width: 110, align: 'center', sort: (a, b) => a.quantity - b.quantity },
    { id: 'price', label: t('Preis'), width: 90, align: 'right', sort: (a, b) => (a.price ?? 0) - (b.price ?? 0) },
    { id: 'total', label: t('Summe'), width: 96, align: 'right', sort: (a, b) => (total(a) ?? 0) - (total(b) ?? 0) },
    { id: 'shop', label: t('Shop'), width: 130, sort: (a, b) => a.shop.localeCompare(b.shop) },
    { id: 'priority', label: t('Wichtigkeit'), width: 100, sort: (a, b) => PRIO[a.priority] - PRIO[b.priority] },
    { id: 'status', label: t('Zustand'), width: 100, sort: (a, b) => a.status.localeCompare(b.status) },
    { id: 'added', label: t('Eingetragen'), width: 110, hidden: true, sort: (a, b) => a.createdAt.localeCompare(b.createdAt) },
    { id: 'article', label: t('Artikelnummer'), width: 120, hidden: true },
    { id: 'notes', label: t('Notizen'), width: 200, hidden: true },
    { id: 'act', label: '', width: 150, fixed: true },
  ]
</script>

{#snippet verdict(x: ShoppingItem)}
  {@const j = judge(x)}
  {#if j && j.verdict !== 'usual'}
    <span class="vd small" class:high={j.verdict === 'high'} title={j.verdict === 'best' ? t('Günstiger als je zuvor') : j.verdict === 'high' ? t('{p} % teurer als sonst', { p: j.pct }) : t('{p} % günstiger als sonst', { p: -j.pct })}>{j.verdict === 'best' ? t('Bestpreis') : `${j.pct > 0 ? '+' : '−'}${Math.abs(j.pct)} %`}</span>
  {/if}
{/snippet}

<section class="page">
  <header class="page-head">
    <PageTabs group="spools" />
    <span class="grow"></span>
    <div class="search">
      <Icon name="search" size={16} />
      <input class="input" placeholder={t('Suchen: Farbe, Marke, Shop …')} bind:value={query} />
    </div>
    <div class="seg" role="group" aria-label={t('Ansicht')}>
      <button class:on={view === 'list'} onclick={() => app.saveSettings({ shoppingView: 'list' })} title={t('Liste')}><Icon name="list" size={16} /></button>
      <button class:on={view === 'table'} onclick={() => app.saveSettings({ shoppingView: 'table' })} title={t('Tabelle')}><Icon name="columns" size={16} /></button>
    </div>
    <button class="btn primary" onclick={() => app.newShopping()}><Icon name="plus" size={17} /> {t('Eintrag hinzufügen')}</button>
  </header>
  <div class="page-tools">
    <div class="seg">
      <button class:on={filter === 'open'} onclick={() => (filter = 'open')}>{t('Offen')} <span class="faint">{counts.open}</span></button>
      <button class:on={filter === 'ordered'} onclick={() => (filter = 'ordered')}>{t('Bestellt')} <span class="faint">{counts.ordered}</span></button>
      <button class:on={filter === 'bought'} onclick={() => (filter = 'bought')}>{t('Gekauft')} <span class="faint">{counts.bought}</span></button>
      <button class:on={filter === 'all'} onclick={() => (filter = 'all')}>{t('Alle')} <span class="faint">{counts.all}</span></button>
    </div>
    <span class="divider"></span>
    <label class="pick">
      <span class="muted small">{t('Gruppieren')}</span>
      <select class="input sm" value={group} onchange={(e) => app.saveSettings({ shoppingGroup: (e.currentTarget as HTMLSelectElement).value as any })}>
        <option value="shop">{t('nach Shop')}</option>
        <option value="brand">{t('nach Marke')}</option>
        <option value="material">{t('nach Sorte')}</option>
        <option value="priority">{t('nach Wichtigkeit')}</option>
        <option value="none">{t('nicht gruppieren')}</option>
      </select>
    </label>
    {#if view === 'list'}
      <label class="pick">
        <span class="muted small">{t('Sortieren')}</span>
        <select class="input sm" value={sort} onchange={(e) => app.saveSettings({ shoppingSort: (e.currentTarget as HTMLSelectElement).value as any })}>
          <option value="priority">{t('Wichtigkeit')}</option>
          <option value="added">{t('Neueste zuerst')}</option>
          <option value="name">{t('Name')}</option>
          <option value="price">{t('Teuerste zuerst')}</option>
        </select>
      </label>
    {/if}
    <span class="grow"></span>
    {#if openItems.length}
      <button class="btn sm ghost" onclick={copyList} title={t('Offene Einträge als Text kopieren')}><Icon name="copy" size={15} /> {t('Kopieren')}</button>
    {/if}
  </div>

  <div class="page-body">
    {#if openItems.length}
      <div class="sum">
        <div><span class="display-num">{openItems.reduce((a, x) => a + x.quantity, 0)}</span><span class="muted small">{t('Stück offen')}</span></div>
        <div><span class="display-num">{grams(openWeight)}</span><span class="muted small">{t('Filament')}</span></div>
        <div>
          <span class="display-num">{money(openSum, cur)}</span>
          <span class="muted small">{missingPrice ? tn(missingPrice, 'Summe, {n} Eintrag ohne Preis', 'Summe, {n} Einträge ohne Preis') : t('Summe')}</span>
        </div>
        <div class:hot={openRefills > 0}>
          <span class="display-num">{openRefills}</span><span class="muted small">{tn(freeReusable, 'Refills, {n} leere Mehrwegspule da', 'Refills, {n} leere Mehrwegspulen da')}</span>
        </div>
      </div>
    {/if}

    {#if lacking > 0}
      <div class="alert">
        <Icon name="refill" size={18} />
        <div class="grow">
          <strong>{tn(lacking, 'Für {n} Refill fehlt eine Mehrwegspule', 'Für {n} Refills fehlen Mehrwegspulen')}</strong>
          <p class="small">{t('Refills kommen ohne Spule. Bestell Mehrwegspulen mit oder trag leere Spulen ein, die du schon hast.')}</p>
        </div>
        <button class="btn sm" onclick={() => app.go('emptyspools')}>{t('Leere Refill-Spulen')}</button>
      </div>
    {/if}

    {#if suggestions.length && filter !== 'bought'}
      <div class="suggest">
        <div class="sh"><Icon name="alert" size={15} /> <strong>{t('Wird knapp')}</strong> <span class="muted small">{t('Noch nicht auf der Liste')}</span></div>
        <div class="srow">
          {#each suggestions as sp (sp.id)}
            <div class="sg">
              <SpoolGraphic colors={sp.colors} pct={sp.netWeight ? sp.remaining / sp.netWeight : 0} size={34} variant={sp.variant} refill={sp.mount === 'refill' && s.refillHighlight !== false} />
              <div class="sgt">
                <strong class="ellipsis">{sp.colorName ? t(sp.colorName) : t('Ohne Farbname')}</strong>
                <span class="muted small ellipsis">#{sp.number} · {grams(sp.remaining)}</span>
              </div>
              <button class="btn icon sm" title={t('Auf die Einkaufsliste')} onclick={() => app.toShopping(sp.id)}><Icon name="plus" size={15} /></button>
            </div>
          {/each}
        </div>
      </div>
    {/if}

    {#if all.length === 0}
      <div class="empty big">
        <Icon name="cart" size={46} />
        <h3>{t('Die Einkaufsliste ist leer')}</h3>
        <p>{t('Trag Filamente ein, die du als Nächstes kaufen möchtest, mit Menge, Preis und Shop-Link. Spulen aus dem Bestand kommen per Rechtsklick „Auf die Einkaufsliste“ dazu.')}</p>
        <button class="btn primary" onclick={() => app.newShopping()}><Icon name="plus" size={16} /> {t('Ersten Eintrag hinzufügen')}</button>
      </div>
    {:else if shown.length === 0}
      <div class="empty">
        <p class="muted">{query ? t('Nichts gefunden.') : filter === 'ordered' ? t('Nichts bestellt.') : filter === 'bought' ? t('Noch nichts gekauft.') : t('Alles erledigt.')}</p>
      </div>
    {:else if view === 'table'}
      <DataTable id="shopping" columns={cols} rows={shown} key={(x) => x.id} onrowclick={(_, x) => app.editShopping(x.id)} onrowcontext={more}>
        {#snippet cell(x, c)}
          {#if c === 'pic'}<SpoolGraphic colors={x.colors} pct={1} size={30} variant={x.variant} refill={x.mount === 'refill' && s.refillHighlight !== false} />
          {:else if c === 'name'}<strong>{x.colorName ? t(x.colorName) : '–'}</strong> <span class="muted">{name(x)}</span>
          {:else if c === 'mount'}<MountBadge mount={x.mount} always />
          {:else if c === 'weight'}<span class="num muted">{grams(x.netWeight)}</span>
          {:else if c === 'qty'}<span class="num">{x.quantity}×</span>
          {:else if c === 'price'}<span class="num">{x.price != null ? money(x.price, cur) : '–'}</span> {@render verdict(x)}
          {:else if c === 'total'}<span class="num">{total(x) != null ? money(total(x), cur) : '–'}</span>
          {:else if c === 'shop'}<span class="muted">{x.shop || '–'}</span>
          {:else if c === 'priority'}<span class="prio {x.priority}">{prioLabel(x.priority)}</span>
          {:else if c === 'status'}<span class="badge" class:accent={x.status === 'ordered'} class:ok={x.status === 'bought'}>{statusLabel(x.status)}</span>
          {:else if c === 'added'}<span class="muted">{date(x.createdAt)}</span>
          {:else if c === 'article'}<span class="muted">{x.article || '–'}</span>
          {:else if c === 'notes'}<span class="muted ellipsis">{x.notes}</span>
          {:else if c === 'act'}{@render actions(x)}{/if}
        {/snippet}
      </DataTable>
    {:else}
      {#each groups as g (g.key)}
        {#if g.title}
          <div class="gh">
            <h3>{g.title}</h3>
            <span class="muted small">{tn(g.items.length, '{n} Eintrag', '{n} Einträge')}{sumOf(g.items) ? `, ${money(sumOf(g.items), cur)}` : ''}</span>
            {#if group === 'shop' && g.items.find((x) => x.shopUrl)}
              <button class="btn sm ghost" onclick={() => window.open(g.items.find((x) => x.shopUrl)!.shopUrl, '_blank')}><Icon name="external" size={14} /> {t('Shop öffnen')}</button>
            {/if}
          </div>
        {/if}
        <ul class="list">
          {#each g.items as x (x.id)}
            <li class:done={x.status === 'bought'} class:refill={x.mount === 'refill' && s.refillHighlight !== false} oncontextmenu={(e) => more(e, x)}>
              <button class="main" onclick={() => app.editShopping(x.id)}>
                <span class="prio-dot {x.priority}" title={t('Wichtigkeit: {p}', { p: prioLabel(x.priority) })}></span>
                <SpoolGraphic colors={x.colors} pct={1} size={46} variant={x.variant} refill={x.mount === 'refill' && s.refillHighlight !== false} />
                <span class="txt">
                  <strong class="ellipsis">{x.colorName ? t(x.colorName) : t('Ohne Farbname')}</strong>
                  <span class="muted small ellipsis">{name(x)} · {grams(x.netWeight)}{x.shop && group !== 'shop' ? ` · ${x.shop}` : ''}{x.notes ? ` · ${x.notes}` : ''}</span>
                </span>
                <MountBadge mount={x.mount} always={x.mount === 'refill'} />
                {#if x.status === 'ordered'}<span class="badge accent" title={x.orderedAt ? date(x.orderedAt) : ''}><Icon name="send" size={11} /> {t('Bestellt')}</span>{/if}
                {#if x.status === 'bought'}<span class="badge ok">{t('Gekauft {d}', { d: date(x.boughtAt) })}</span>{/if}
              </button>
              <div class="qty" aria-label={t('Menge')}>
                {#if x.status !== 'bought'}<button class="btn icon sm ghost" onclick={() => qty(x, -1)} disabled={x.quantity <= 1} aria-label={t('Weniger')}><Icon name="minus" size={14} /></button>{/if}
                <span class="num">{x.quantity}×</span>
                {#if x.status !== 'bought'}<button class="btn icon sm ghost" onclick={() => qty(x, 1)} disabled={x.quantity >= 99} aria-label={t('Mehr')}><Icon name="plus" size={14} /></button>{/if}
              </div>
              <div class="price">
                <span class="num">{total(x) != null ? money(total(x), cur) : '–'}</span>
                {#if x.price != null && x.quantity > 1}<span class="faint small num">{t('je {p}', { p: money(x.price, cur) })}</span>{/if}
                {@render verdict(x)}
              </div>
              {@render actions(x)}
            </li>
          {/each}
        </ul>
      {/each}
    {/if}
  </div>
</section>

{#snippet actions(x: ShoppingItem)}
  <div class="act">
    <button class="btn icon sm ghost" title={t('Im Shop öffnen')} onclick={(e) => { e.stopPropagation(); window.open(shopUrlFor(x).url, '_blank') }}><Icon name="external" size={15} /></button>
    {#if x.status === 'open'}
      <button class="btn sm" onclick={(e) => { e.stopPropagation(); setStatus(x, 'ordered') }} title={t('Als bestellt markieren')}>{t('Bestellt')}</button>
    {:else if x.status === 'ordered'}
      <button class="btn sm primary" disabled={busy.includes(x.id)} onclick={(e) => { e.stopPropagation(); buy(x) }} title={t('Gekauft: Spulen im Bestand anlegen')}>{t('Gekauft')}</button>
    {/if}
    <button class="btn icon sm ghost" title={t('Mehr')} onclick={(e) => { e.stopPropagation(); more(e, x) }}><Icon name="more" size={15} /></button>
  </div>
{/snippet}

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}

<style>
  .search {
    position: relative;
    display: flex;
    align-items: center;
  }
  .search :global(svg) {
    position: absolute;
    left: 10px;
    color: var(--faint);
    pointer-events: none;
  }
  .search .input {
    padding-left: 32px;
    width: 230px;
  }
  .pick {
    display: inline-flex;
    align-items: center;
    gap: 8px;
  }
  .sum {
    display: grid;
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 10px;
    margin-bottom: 16px;
  }
  .sum .display-num {
    font-size: 22px;
    line-height: 1.15;
  }
  .sum > div {
    display: flex;
    flex-direction: column;
    gap: 2px;
    padding: 12px 14px;
    border-radius: var(--r-md);
    background: var(--panel);
    border: 1px solid var(--line);
  }
  .sum > div.hot {
    border-color: color-mix(in oklab, var(--refill) 55%, transparent);
    background: color-mix(in oklab, var(--refill) 9%, var(--panel));
  }
  .sum > div.hot .display-num {
    color: var(--refill);
  }
  .alert {
    display: flex;
    gap: 12px;
    align-items: center;
    padding: 12px 14px;
    margin-bottom: 16px;
    border-radius: var(--r-md);
    border: 1px solid color-mix(in oklab, var(--refill) 50%, transparent);
    background: color-mix(in oklab, var(--refill) 10%, transparent);
    color: var(--refill);
  }
  .alert strong {
    color: var(--text);
  }
  .alert p {
    margin: 2px 0 0;
    color: var(--muted);
  }
  .suggest {
    margin-bottom: 18px;
    padding: 12px 14px;
    border-radius: var(--r-md);
    border: 1px dashed var(--line-2);
  }
  .sh {
    display: flex;
    align-items: center;
    gap: 8px;
    margin-bottom: 10px;
    color: var(--warn);
  }
  .sh strong {
    color: var(--text);
  }
  .srow {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(210px, 1fr));
    gap: 8px;
  }
  .sg {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 6px 8px;
    border-radius: 10px;
    background: var(--panel);
    min-width: 0;
  }
  .sgt {
    display: flex;
    flex-direction: column;
    min-width: 0;
    flex: 1;
  }
  .gh {
    display: flex;
    align-items: baseline;
    gap: 10px;
    margin: 18px 0 8px;
  }
  .gh:first-child {
    margin-top: 0;
  }
  .gh h3 {
    margin: 0;
    font-size: 15px;
  }
  .list {
    list-style: none;
    margin: 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .list li {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 6px 10px 6px 6px;
    border-radius: var(--r-md);
    background: var(--panel);
    border: 1px solid var(--line);
  }
  /* Refill: farbiger Rand links, auch beim schnellen Überfliegen der Liste sichtbar */
  .list li.refill {
    border-left: 4px solid var(--refill);
  }
  .list li.done {
    opacity: 0.62;
  }
  .main {
    display: flex;
    align-items: center;
    gap: 12px;
    flex: 1;
    min-width: 0;
    padding: 4px;
    border: 0;
    background: none;
    text-align: left;
    cursor: pointer;
    color: inherit;
    border-radius: 8px;
  }
  .main:hover {
    background: var(--hover);
  }
  .txt {
    display: flex;
    flex-direction: column;
    min-width: 0;
    flex: 1;
  }
  .prio-dot {
    width: 8px;
    height: 8px;
    border-radius: 50%;
    flex: none;
    background: var(--line-2);
  }
  .prio-dot.high {
    background: var(--bad);
  }
  .prio-dot.low {
    background: transparent;
    border: 1.5px solid var(--line-2);
  }
  .prio.high {
    color: var(--bad);
    font-weight: 650;
  }
  .prio.low {
    color: var(--muted);
  }
  .qty {
    display: flex;
    align-items: center;
    gap: 4px;
    min-width: 96px;
    justify-content: center;
  }
  .qty .num {
    min-width: 30px;
    text-align: center;
    font-weight: 650;
  }
  .vd {
    color: var(--ok);
    font-weight: 600;
    white-space: nowrap;
  }
  .vd.high {
    color: var(--warn);
  }
  .price {
    display: flex;
    flex-direction: column;
    align-items: flex-end;
    min-width: 86px;
  }
  .act {
    display: flex;
    align-items: center;
    gap: 4px;
    justify-content: flex-end;
  }
</style>
