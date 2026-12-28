<script lang="ts">
  // Inhalt des Reiters „Leere Refill-Spulen“ im Bestand: gezählt nach Marke, von selbst und von Hand
  import { app, brandWeight } from '../lib/state.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import type { EmptySpool, Spool } from '../lib/types'
  import { catalogSpoolWeight } from '../lib/filaments'
  import { byBrand, isFavorite, lackingSpools, sameBrand } from '../lib/brands'
  import { grams, spoolTitle } from '../lib/util'
  import { t, tn } from '../lib/i18n.svelte'

  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)

  const s = $derived(app.data.settings)
  const all = $derived(app.data.emptySpools ?? [])
  const total = $derived(all.reduce((a, e) => a + (e.reusable ? e.count : 0), 0))
  const openRefills = $derived((app.data.shopping ?? []).filter((x) => x.status !== 'bought' && x.mount === 'refill').reduce((a, x) => a + x.quantity, 0))
  const lacking = $derived(s.refillSpoolCheck !== false ? lackingSpools(app.data.shopping ?? [], all) : 0)
  const refillsInUse = $derived(app.data.spools.filter((x) => x.status === 'active' && x.mount === 'refill').length)
  // Leer gedruckte Spulen: neue zählen von selbst mit, ältere (vor diesem Reiter geleerte) auf Knopfdruck
  const emptied = $derived(app.data.spools.filter((x) => x.status === 'empty').sort((a, b) => Number(!!a.keptIn) - Number(!!b.keptIn) || (b.lastUsedAt ?? '').localeCompare(a.lastUsedAt ?? '')))

  // Je Marke eine Karte
  const cards = $derived.by(() => {
    const names: string[] = []
    const add = (n: string) => { if (!names.some((x) => sameBrand(x, n))) names.push(n.trim()) }
    for (const e of all) if (e.reusable) add(e.brand)
    return names
      .sort((a, b) => Number(!a) - Number(!b) || byBrand(a, b))
      .map((brand) => {
        const items = all.filter((e) => e.reusable && sameBrand(e.brand, brand)).sort((a, b) => b.count - a.count)
        return { brand, items, count: items.reduce((a, e) => a + e.count, 0) }
      })
  })
  // Marken aus dem Bestand ohne Eintrag: ein Klick zählt die erste leere Spule
  const missing = $derived([...new Map(app.data.spools.filter((x) => x.brand.trim() && x.status !== 'archived').map((x) => [x.brand.trim().toLowerCase(), x.brand.trim()])).values()]
    .filter((n) => !cards.some((c) => sameBrand(c.brand, n))).sort(byBrand))
  const others = $derived(all.filter((e) => !e.reusable).sort((a, b) => byBrand(a.brand, b.brand) || a.name.localeCompare(b.name)))
  const kindLabel = (k: EmptySpool['kind']) => (k === 'cardboard' ? t('Pappe') : k === 'other' ? t('Andere') : t('Kunststoff'))

  const adjust = (e: EmptySpool, delta: number) => app.run('emptySpools.adjust', { id: e.id, delta })
  const addBrand = (brand: string) => app.countEmpty(brand, brandWeight(brand) ?? catalogSpoolWeight(brand) ?? s.defaultSpoolWeight)
  const edit = (e: EmptySpool) => (app.emptyEditor = { item: e, isNew: false })
  const archive = (x: Spool) => app.run('spools.status', { ids: [x.id], status: 'archived' }, t('Spule archiviert'))
  const archiveAll = () => app.run('spools.status', { ids: emptied.filter((x) => x.keptIn).map((x) => x.id), status: 'archived' }, t('Archiviert'))

  function more(ev: MouseEvent, e: EmptySpool) {
    ev.preventDefault()
    menu = {
      x: ev.clientX,
      y: ev.clientY,
      items: [
        { label: t('Bearbeiten'), icon: 'edit', run: () => edit(e) },
        { label: t('Mehrwegspulen im Shop suchen'), icon: 'cart', run: () => window.open('https://eu.store.bambulab.com/search?q=reusable%20spool', '_blank'), disabled: !e.reusable },
        { label: t('Löschen'), icon: 'trash', danger: true, run: () => remove(e) },
      ],
    }
  }

  async function remove(e: EmptySpool) {
    if (s.confirmDelete && !(await app.confirm(t('Eintrag löschen?'), t('Die leeren Spulen dieser Art werden nicht mehr gezählt.'), t('Löschen'), true))) return
    await app.run('emptySpools.delete', { ids: [e.id] }, t('Gelöscht'))
  }
</script>

{#snippet stepper(e: EmptySpool, big = false)}
  <span class="step" class:big>
    <button class="btn icon sm" onclick={() => adjust(e, -1)} disabled={e.count <= 0} aria-label={t('Eine weniger')}><Icon name="minus" size={14} /></button>
    <span class="count display-num">{e.count}</span>
    <button class="btn icon sm" onclick={() => adjust(e, 1)} aria-label={t('Eine mehr')}><Icon name="plus" size={14} /></button>
  </span>
{/snippet}

{#snippet line(e: EmptySpool, own: boolean)}
  <div class="line" oncontextmenu={(ev) => more(ev, e)} role="group">
    <button class="ln" onclick={() => edit(e)} title={t('Bearbeiten')}>
      <span>{t(e.name)}</span>
      <span class="faint small ellipsis">{[kindLabel(e.kind), grams(e.weight), e.location].filter(Boolean).join(', ')}</span>
    </button>
    {#if own}{@render stepper(e)}{:else}<button class="btn ghost icon sm" onclick={() => edit(e)} aria-label={t('Bearbeiten')}><Icon name="edit" size={14} /></button>{/if}
  </div>
{/snippet}

<div class="sum">
  <div class="hot"><span class="display-num">{total}</span><span class="muted small">{t('leere Refill-Spulen')}</span></div>
  <div><span class="display-num">{openRefills}</span><span class="muted small">{t('Refills auf der Einkaufsliste')}</span></div>
  <div><span class="display-num">{refillsInUse}</span><span class="muted small">{t('Refills im Bestand')}</span></div>
</div>

{#if lacking > 0}
  <div class="alert">
    <Icon name="refill" size={18} />
    <div class="grow">
      <strong>{tn(lacking, 'Für {n} Refill auf der Einkaufsliste fehlt eine Mehrwegspule', 'Für {n} Refills auf der Einkaufsliste fehlen Mehrwegspulen')}</strong>
    </div>
    <button class="btn sm" onclick={() => app.go('shopping')}>{t('Einkaufsliste')}</button>
  </div>
{/if}

{#if cards.length === 0 && others.length === 0 && missing.length === 0}
  <div class="empty big">
    <SpoolGraphic colors={['#2E3643']} pct={0} size={110} empty />
    <h3>{t('Noch keine leeren Spulen')}</h3>
    <p>{t('Wird eine Spule leer, zählt sie hier bei ihrer Marke mit. Ein neues Refill nimmt eine davon wieder weg.')}</p>
    <button class="btn primary" onclick={() => app.newEmptySpool()}><Icon name="plus" size={16} /> {t('Leere Spulen eintragen')}</button>
  </div>
{:else}
  <div class="cards">
    {#each cards as c (c.brand)}
      <div class="card" class:none={c.count === 0}>
        <div class="top">
          <SpoolGraphic colors={['#3A4250']} pct={0} size={44} empty />
          <strong class="bn ellipsis">{c.brand || t('Ohne Marke')}{#if isFavorite(c.brand)}<span class="fav" title={t('Favorit')}><Icon name="star" size={13} fill /></span>{/if}</strong>
          {#if c.items.length > 1}<span class="count big display-num">{c.count}</span>
          {:else}{@render stepper(c.items[0], true)}{/if}
        </div>
        {#each c.items as e (e.id)}{@render line(e, c.items.length > 1)}{/each}
      </div>
    {/each}
  </div>

  {#if missing.length}
    <div class="missing">
      <span class="faint small">{t('Weitere Marken aus deinem Bestand:')}</span>
      {#each missing as n (n)}<button class="chip" onclick={() => addBrand(n)} title={t('Eine leere Spule von {brand} zählen', { brand: n })}><Icon name="plus" size={12} /> {n}</button>{/each}
    </div>
  {/if}

  {#if others.length}
    <h3 class="sec">{t('Andere leere Spulen')} <span class="faint small">{t('passen nicht für Refills und zählen oben nicht mit')}</span></h3>
    <div class="cards">
      {#each others as e (e.id)}
        <div class="card">
          <div class="top">
            <SpoolGraphic colors={['#3A4250']} pct={0} size={44} empty />
            <strong class="bn ellipsis">{e.brand || t('Ohne Marke')}</strong>
            {@render stepper(e, true)}
          </div>
          {@render line(e, false)}
        </div>
      {/each}
    </div>
  {/if}
{/if}

{#if emptied.length}
  <div class="sechead">
    <h3 class="sec">{t('Leer gedruckte Spulen')} <span class="faint small num">{emptied.length}</span></h3>
    {#if emptied.filter((x) => x.keptIn).length > 1}<button class="btn sm" onclick={archiveAll}><Icon name="archive" size={14} /> {t('Gezählte archivieren')}</button>{/if}
  </div>
  <ul class="done">
    {#each emptied as x (x.id)}
      <li>
        <button class="dn" onclick={() => app.openSpool(x.id)}>
          <SpoolGraphic colors={x.colors} pct={0} size={34} variant={x.variant} />
          <span class="txt">
            <strong class="ellipsis"><span class="faint num">#{x.number}</span> {x.colorName ? t(x.colorName) : t('Ohne Farbname')}</strong>
            <span class="muted small ellipsis">{[x.brand, spoolTitle(x)].filter(Boolean).join(' ')}</span>
          </span>
        </button>
        {#if x.keptIn}
          <span class="badge refill"><Icon name="check" size={11} /> {t('gezählt')}</span>
          <button class="btn sm" onclick={() => archive(x)}><Icon name="archive" size={14} /> {t('Archivieren')}</button>
        {:else}
          <button class="btn sm" onclick={() => app.keepEmpty(x.id)} title={t('Zählt bei den leeren Spulen mit und archiviert die Spule')}><Icon name="refill" size={14} /> {t('Mitzählen')}</button>
        {/if}
      </li>
    {/each}
  </ul>
{/if}

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}

<style>
  .sum {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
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
  .sum > div.hot .display-num {
    color: var(--refill);
  }
  .alert {
    display: flex;
    gap: 12px;
    align-items: center;
    flex-wrap: wrap;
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
  .cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(290px, 1fr));
    gap: 12px;
  }
  .card {
    border-radius: var(--r-md);
    background: var(--panel);
    border: 1px solid var(--line);
    overflow: hidden;
  }
  .card.none {
    background: transparent;
  }
  .card.none .top > :global(svg),
  .card.none .bn {
    opacity: 0.6;
  }
  .top {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 12px 12px 12px 14px;
  }
  .bn {
    flex: 1;
    min-width: 0;
    font-family: var(--font-display);
    font-size: 17px;
  }
  .fav {
    display: inline-block;
    margin-left: 6px;
    color: var(--accent-text);
  }
  .missing {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 6px;
    margin-top: 14px;
  }
  .step {
    display: flex;
    align-items: center;
    gap: 4px;
    flex: none;
  }
  .count {
    min-width: 26px;
    text-align: center;
    font-size: 16px;
  }
  .big .count,
  .count.big {
    min-width: 32px;
    font-size: 23px;
  }
  .line {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 4px 12px 4px 4px;
    border-top: 1px solid var(--line);
  }
  .ln {
    flex: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 1px;
    padding: 6px 10px;
    border: 0;
    border-radius: var(--r-sm);
    background: none;
    color: var(--text-2);
    font: inherit;
    text-align: left;
    cursor: pointer;
  }
  .ln:hover,
  .dn:hover {
    background: var(--hover);
  }
  .sec {
    margin: 26px 0 10px;
    font-size: 15px;
  }
  .sec .small {
    font-weight: 500;
    margin-left: 4px;
  }
  .sechead {
    display: flex;
    align-items: flex-end;
    justify-content: space-between;
    gap: 12px;
  }
  .sechead .btn {
    margin-bottom: 8px;
  }
  .done {
    list-style: none;
    margin: 0;
    padding: 0;
    border: 1px solid var(--line);
    border-radius: var(--r-md);
    background: var(--panel);
    overflow: hidden;
  }
  .done li {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 4px 12px 4px 4px;
  }
  .done li + li {
    border-top: 1px solid var(--line);
  }
  .dn {
    flex: 1;
    min-width: 0;
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 6px 10px;
    border: 0;
    border-radius: var(--r-sm);
    background: none;
    color: inherit;
    font: inherit;
    text-align: left;
    cursor: pointer;
  }
  .txt {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
</style>
