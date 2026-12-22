<script lang="ts" module>
  export interface Column<T> {
    id: string
    label: string
    /** Breite in px; ohne Angabe teilt sich die Spalte den Rest. */
    width?: number
    align?: 'right' | 'center'
    /** Immer sichtbar, lässt sich nicht ausblenden. */
    fixed?: boolean
    /** Anfangs ausgeblendet. */
    hidden?: boolean
    /** Sortieren per Klick auf den Kopf. */
    sort?: (a: T, b: T) => number
  }
</script>

<script lang="ts" generics="T">
  import type { Snippet } from 'svelte'
  import { app } from '../state.svelte'
  import type { TableLayout } from '../types'
  import Icon from './Icon.svelte'
  import { t } from '../i18n.svelte'

  interface Props {
    /** Schlüssel, unter dem Spalten, Breiten und Sortierung gespeichert werden. */
    id: string
    columns: Column<T>[]
    rows: T[]
    key: (r: T) => string
    cell: Snippet<[T, string]>
    selected?: Set<string>
    /** `order`: die Zeilen, wie sie gerade zu sehen sind (für Umschalt+Klick). */
    onrowclick?: (e: MouseEvent, r: T, order: T[]) => void
    onrowcontext?: (e: MouseEvent, r: T) => void
    ondblclick?: (r: T) => void
    rowclass?: (r: T) => string
    empty?: string
    /** Zeilen ziehen und auf Zeilen ablegen (Dateien in Ordner). */
    rowdrag?: {
      start: (e: DragEvent, r: T) => void
      over?: (e: DragEvent, r: T) => void
      drop?: (e: DragEvent, r: T) => void
    }
  }
  let { id, columns, rows, key, cell, selected, onrowclick, onrowcontext, ondblclick, rowclass, empty, rowdrag }: Props = $props()

  const saved = $derived<TableLayout | undefined>(app.data.settings.tables?.[id])
  const byId = $derived(new Map(columns.map((c) => [c.id, c])))

  // Sichtbare Spalten in gespeicherter Reihenfolge; neue Spalten (nach einem Update) kommen hinten dazu
  const order = $derived.by(() => {
    const known = columns.map((c) => c.id)
    if (!saved?.columns?.length) return columns.filter((c) => !c.hidden || c.fixed).map((c) => c.id)
    const list = saved.columns.filter((c) => known.includes(c))
    for (const c of columns) if (c.fixed && !list.includes(c.id)) list.unshift(c.id)
    return list
  })
  const visible = $derived(order.map((c) => byId.get(c)!).filter(Boolean))

  let live = $state<Record<string, number>>({})
  const widthOf = (c: Column<T>) => live[c.id] ?? saved?.widths?.[c.id] ?? c.width

  const sortCol = $derived(saved?.sort && byId.get(saved.sort)?.sort ? saved.sort : null)
  const sorted = $derived.by(() => {
    if (!sortCol) return rows
    const f = byId.get(sortCol)!.sort!
    const list = [...rows].sort(f)
    return saved?.desc ? list.reverse() : list
  })

  function layout(): TableLayout {
    return {
      columns: [...order],
      widths: { ...(saved?.widths ?? {}) },
      sort: saved?.sort ?? null,
      desc: saved?.desc ?? false,
    }
  }

  function store(l: TableLayout) {
    app.saveSettings({ tables: { ...$state.snapshot(app.data.settings.tables ?? {}), [id]: l } })
  }

  function clickHead(c: Column<T>) {
    if (!c.sort || resizing) return
    const l = layout()
    if (l.sort === c.id) {
      if (!l.desc) l.desc = true
      else l.sort = null
    } else {
      l.sort = c.id
      l.desc = false
    }
    store(l)
  }

  // Breite ziehen am rechten Rand des Spaltenkopfs
  let resizing = false
  function startResize(e: PointerEvent, c: Column<T>) {
    e.preventDefault()
    e.stopPropagation()
    const th = (e.currentTarget as HTMLElement).parentElement!
    const startX = e.clientX
    const startW = th.getBoundingClientRect().width
    resizing = true
    const move = (ev: PointerEvent) => {
      live = { ...live, [c.id]: Math.max(48, Math.round(startW + ev.clientX - startX)) }
    }
    const up = () => {
      window.removeEventListener('pointermove', move)
      window.removeEventListener('pointerup', up)
      const l = layout()
      if (live[c.id]) l.widths[c.id] = live[c.id]
      store(l)
      setTimeout(() => {
        resizing = false
        live = {}
      }, 50)
    }
    window.addEventListener('pointermove', move)
    window.addEventListener('pointerup', up)
  }

  function resetWidth(c: Column<T>) {
    const l = layout()
    delete l.widths[c.id]
    store(l)
  }

  // Spaltenauswahl
  let menuOpen = $state(false)
  let menuEl = $state<HTMLDivElement>()
  const menuOrder = $derived([...order, ...columns.map((c) => c.id).filter((c) => !order.includes(c))])

  function toggleCol(cid: string) {
    const l = layout()
    if (l.columns.includes(cid)) {
      if (byId.get(cid)?.fixed || l.columns.length <= 1) return
      l.columns = l.columns.filter((x) => x !== cid)
    } else {
      // an der Stelle einfügen, an der sie im Menü steht
      const pos = menuOrder.indexOf(cid)
      const after = menuOrder.slice(0, pos).filter((x) => l.columns.includes(x)).pop()
      l.columns.splice(after ? l.columns.indexOf(after) + 1 : 0, 0, cid)
    }
    store(l)
  }

  function shift(cid: string, d: number) {
    const l = layout()
    const i = l.columns.indexOf(cid)
    const j = i + d
    if (i < 0 || j < 0 || j >= l.columns.length) return
    ;[l.columns[i], l.columns[j]] = [l.columns[j], l.columns[i]]
    store(l)
  }

  function reset() {
    const next = { ...$state.snapshot(app.data.settings.tables ?? {}) }
    delete next[id]
    app.saveSettings({ tables: next })
  }

  function outside(e: MouseEvent) {
    if (menuOpen && menuEl && !menuEl.contains(e.target as Node)) menuOpen = false
  }
</script>

<svelte:window onmousedown={outside} onkeydown={(e) => e.key === 'Escape' && (menuOpen = false)} />

<div class="dt">
  <table class="table" class:fixed={visible.some((c) => widthOf(c))}>
    <colgroup>
      {#each visible as c (c.id)}<col style:width={widthOf(c) ? `${widthOf(c)}px` : undefined} />{/each}
      <col style="width:40px" />
    </colgroup>
    <thead>
      <tr>
        {#each visible as c (c.id)}
          <th
            class:sortable={!!c.sort}
            class:sorted={sortCol === c.id}
            style:text-align={c.align}
            onclick={() => clickHead(c)}
            aria-sort={sortCol === c.id ? (saved?.desc ? 'descending' : 'ascending') : undefined}
          >
            <span class="lab">{c.label}{#if sortCol === c.id}<Icon name={saved?.desc ? 'down' : 'up'} size={12} stroke={2.4} />{/if}</span>
            <!-- svelte-ignore a11y_no_static_element_interactions -->
            <span class="grab" onpointerdown={(e) => startResize(e, c)} ondblclick={() => resetWidth(c)} title={t('Breite ziehen, Doppelklick setzt zurück')}></span>
          </th>
        {/each}
        <th class="cfg">
          <button class="btn ghost icon sm" title={t('Spalten wählen')} aria-label={t('Spalten wählen')} aria-expanded={menuOpen} onclick={() => (menuOpen = !menuOpen)}>
            <Icon name="columns" size={15} />
          </button>
          {#if menuOpen}
            <div class="menu" bind:this={menuEl}>
              <div class="mh"><strong>{t('Spalten')}</strong><span class="faint small">{t('Breite am Spaltenrand ziehen')}</span></div>
              {#each menuOrder as cid (cid)}
                {@const c = byId.get(cid)!}
                {@const on = order.includes(cid)}
                <div class="mrow" class:off={!on}>
                  <label>
                    <input type="checkbox" checked={on} disabled={c.fixed} onchange={() => toggleCol(cid)} />
                    <span>{c.label || t('Bild')}</span>
                  </label>
                  {#if on}
                    <button class="btn ghost icon xs" disabled={order.indexOf(cid) === 0} onclick={() => shift(cid, -1)} aria-label={t('Nach links')}><Icon name="up" size={13} /></button>
                    <button class="btn ghost icon xs" disabled={order.indexOf(cid) === order.length - 1} onclick={() => shift(cid, 1)} aria-label={t('Nach rechts')}><Icon name="down" size={13} /></button>
                  {/if}
                </div>
              {/each}
              <button class="btn sm ghost wide" onclick={reset}><Icon name="refresh" size={14} /> {t('Zurücksetzen')}</button>
            </div>
          {/if}
        </th>
      </tr>
    </thead>
    <tbody>
      {#each sorted as r (key(r))}
        <tr
          class={rowclass?.(r)}
          class:sel={selected?.has(key(r))}
          class:click={!!onrowclick}
          onclick={(e) => onrowclick?.(e, r, sorted)}
          oncontextmenu={(e) => onrowcontext?.(e, r)}
          ondblclick={() => ondblclick?.(r)}
          draggable={rowdrag ? 'true' : undefined}
          ondragstart={(e) => rowdrag?.start(e, r)}
          ondragover={(e) => rowdrag?.over?.(e, r)}
          ondrop={(e) => rowdrag?.drop?.(e, r)}
        >
          {#each visible as c (c.id)}<td style:text-align={c.align}>{@render cell(r, c.id)}</td>{/each}
          <td></td>
        </tr>
      {:else}
        <tr><td class="none muted" colspan={visible.length + 1}>{empty ?? t('Nichts gefunden')}</td></tr>
      {/each}
    </tbody>
  </table>
</div>

<style>
  .dt {
    position: relative;
  }
  table.fixed {
    table-layout: fixed;
  }
  th {
    position: relative;
    user-select: none;
  }
  th .lab {
    display: inline-flex;
    align-items: center;
    gap: 4px;
    overflow: hidden;
    text-overflow: ellipsis;
    max-width: 100%;
  }
  th.sorted {
    color: var(--text);
  }
  .grab {
    position: absolute;
    top: 0;
    right: -4px;
    width: 9px;
    height: 100%;
    cursor: col-resize;
    z-index: 2;
  }
  .grab::after {
    content: '';
    position: absolute;
    left: 4px;
    top: 25%;
    height: 50%;
    width: 1px;
    background: var(--line-2);
    opacity: 0;
    transition: opacity 0.1s;
  }
  th:hover .grab::after {
    opacity: 1;
  }
  th.cfg {
    padding: 2px 4px;
    text-align: right;
    overflow: visible;
  }
  td {
    overflow: hidden;
    text-overflow: ellipsis;
  }
  tr.click {
    cursor: pointer;
  }
  .none {
    padding: 28px 10px;
    text-align: center;
  }
  .menu {
    position: absolute;
    right: 0;
    top: calc(100% + 6px);
    z-index: 40;
    width: 250px;
    max-height: 420px;
    overflow: auto;
    padding: 8px;
    border-radius: var(--r-md);
    background: var(--raised);
    border: 1px solid var(--line-2);
    box-shadow: var(--shadow);
    text-align: left;
    font-weight: 400;
    color: var(--text);
    cursor: default;
  }
  .mh {
    display: flex;
    flex-direction: column;
    padding: 2px 6px 8px;
    font-size: 13px;
  }
  .mrow {
    display: flex;
    align-items: center;
    gap: 2px;
    padding: 1px 2px 1px 6px;
    border-radius: 7px;
  }
  .mrow:hover {
    background: var(--hover);
  }
  .mrow label {
    flex: 1;
    display: flex;
    align-items: center;
    gap: 8px;
    height: 30px;
    font-size: 13px;
    cursor: pointer;
  }
  .mrow.off label span {
    color: var(--muted);
  }
  .btn.xs {
    width: 24px;
    height: 24px;
  }
  .wide {
    width: 100%;
    justify-content: center;
    margin-top: 6px;
  }
</style>
