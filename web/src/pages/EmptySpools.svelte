<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import type { EmptySpool } from '../lib/types'
  import { grams } from '../lib/util'
  import { t, tn } from '../lib/i18n.svelte'

  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)

  const s = $derived(app.data.settings)
  const all = $derived([...(app.data.emptySpools ?? [])].sort((a, b) => Number(b.reusable) - Number(a.reusable) || a.name.localeCompare(b.name)))
  const total = $derived(all.reduce((a, e) => a + e.count, 0))
  const reusable = $derived(all.filter((e) => e.reusable).reduce((a, e) => a + e.count, 0))
  const openRefills = $derived((app.data.shopping ?? []).filter((x) => x.status !== 'bought' && x.mount === 'refill').reduce((a, x) => a + x.quantity, 0))
  const refillsInUse = $derived(app.data.spools.filter((x) => x.status === 'active' && x.mount === 'refill').length)
  // Leer gedruckte Spulen, die noch nicht aufgehoben sind
  const emptied = $derived(app.data.spools.filter((x) => x.status === 'empty'))
  const kindLabel = (k: EmptySpool['kind']) => (k === 'cardboard' ? t('Pappe') : k === 'other' ? t('Andere') : t('Kunststoff'))

  async function adjust(e: EmptySpool, delta: number) {
    await app.run('emptySpools.adjust', { id: e.id, delta })
  }

  function more(ev: MouseEvent, e: EmptySpool) {
    ev.preventDefault()
    menu = {
      x: ev.clientX,
      y: ev.clientY,
      items: [
        { label: t('Bearbeiten'), icon: 'edit', run: () => (app.emptyEditor = { item: e, isNew: false }) },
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

<section class="page">
  <header class="page-head">
    <PageTabs group="spools" />
    <span class="grow"></span>
    <button class="btn primary" onclick={() => app.newEmptySpool()}><Icon name="plus" size={17} /> {t('Leere Spulen eintragen')}</button>
  </header>

  <div class="page-body">
    <div class="sum">
      <div><span class="display-num">{total}</span><span class="muted small">{t('leere Spulen')}</span></div>
      <div class="hot"><span class="display-num">{reusable}</span><span class="muted small">{t('davon für Refills')}</span></div>
      <div><span class="display-num">{openRefills}</span><span class="muted small">{t('Refills auf der Einkaufsliste')}</span></div>
      <div><span class="display-num">{refillsInUse}</span><span class="muted small">{t('Refills im Bestand')}</span></div>
    </div>

    {#if openRefills > reusable && s.refillSpoolCheck !== false}
      <div class="alert">
        <Icon name="refill" size={18} />
        <div class="grow">
          <strong>{tn(openRefills - reusable, 'Für {n} Refill auf der Einkaufsliste fehlt eine Mehrwegspule', 'Für {n} Refills auf der Einkaufsliste fehlen Mehrwegspulen')}</strong>
        </div>
        <button class="btn sm" onclick={() => app.go('shopping')}>{t('Einkaufsliste')}</button>
      </div>
    {/if}

    {#if emptied.length}
      <div class="emptied">
        <Icon name="info" size={16} />
        <span class="grow">{tn(emptied.length, '{n} Spule im Bestand ist leer gedruckt. Aufheben zählt die leere Spule hier mit und archiviert sie.', '{n} Spulen im Bestand sind leer gedruckt. Aufheben zählt die leeren Spulen hier mit und archiviert sie.')}</span>
        {#each emptied.slice(0, 4) as sp (sp.id)}
          <button class="btn sm" onclick={() => app.run('emptySpools.keepFrom', { id: sp.id }, t('Leere Spule aufgehoben'))} title={[sp.brand, sp.material, sp.colorName].filter(Boolean).join(' ')}>
            #{sp.number} {t('aufheben')}
          </button>
        {/each}
      </div>
    {/if}

    {#if all.length === 0}
      <div class="empty big">
        <SpoolGraphic colors={['#2E3643']} pct={0} size={110} empty />
        <h3>{t('Noch keine leeren Spulen eingetragen')}</h3>
        <p>{t('Refills kommen ohne Spule und brauchen eine Mehrwegspule. Trag ein, welche leeren Spulen du hast: Dann zeigt die Einkaufsliste, ob für jedes Refill eine da ist.')}</p>
        <button class="btn primary" onclick={() => app.newEmptySpool()}><Icon name="plus" size={16} /> {t('Leere Spulen eintragen')}</button>
      </div>
    {:else}
      <div class="cards">
        {#each all as e (e.id)}
          <div class="card" class:reuse={e.reusable} class:none={e.count === 0} oncontextmenu={(ev) => more(ev, e)} role="group">
            <button class="body" onclick={() => (app.emptyEditor = { item: e, isNew: false })}>
              <SpoolGraphic colors={['#3A4250']} pct={0} size={72} empty />
              <span class="txt">
                <strong class="ellipsis">{e.name}</strong>
                <span class="muted small ellipsis">{[e.brand, kindLabel(e.kind), grams(e.weight)].filter(Boolean).join(' · ')}</span>
                {#if e.location}<span class="faint small loc"><Icon name="pin" size={11} /> <span class="ellipsis">{e.location}</span></span>{/if}
              </span>
            </button>
            <div class="foot">
              {#if e.reusable}<span class="badge refill"><Icon name="refill" size={12} stroke={2.2} /> {t('Für Refills')}</span>{:else}<span class="badge">{t('Nicht für Refills')}</span>{/if}
              <span class="grow"></span>
              <button class="btn icon sm" onclick={() => adjust(e, -1)} disabled={e.count <= 0} aria-label={t('Eine weniger')}><Icon name="minus" size={14} /></button>
              <span class="count display-num">{e.count}</span>
              <button class="btn icon sm" onclick={() => adjust(e, 1)} aria-label={t('Eine mehr')}><Icon name="plus" size={14} /></button>
            </div>
          </div>
        {/each}
      </div>
    {/if}
  </div>
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}

<style>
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
  .sum > div.hot .display-num {
    color: var(--refill);
  }
  .alert,
  .emptied {
    display: flex;
    gap: 12px;
    align-items: center;
    flex-wrap: wrap;
    padding: 12px 14px;
    margin-bottom: 16px;
    border-radius: var(--r-md);
  }
  .alert {
    border: 1px solid color-mix(in oklab, var(--refill) 50%, transparent);
    background: color-mix(in oklab, var(--refill) 10%, transparent);
    color: var(--refill);
  }
  .alert strong {
    color: var(--text);
  }
  .emptied {
    border: 1px dashed var(--line-2);
    color: var(--muted);
  }
  .cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(290px, 1fr));
    gap: 12px;
  }
  .card {
    display: flex;
    flex-direction: column;
    border-radius: var(--r-md);
    background: var(--panel);
    border: 1px solid var(--line);
    overflow: hidden;
  }
  .card.reuse {
    border-top: 3px solid var(--refill);
  }
  .card.none {
    opacity: 0.7;
  }
  .body {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 14px;
    border: 0;
    background: none;
    color: inherit;
    text-align: left;
    cursor: pointer;
  }
  .body:hover {
    background: var(--hover);
  }
  .txt {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
  }
  .foot {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 8px 12px;
    border-top: 1px solid var(--line);
  }
  .loc {
    display: inline-flex;
    align-items: center;
    gap: 4px;
    min-width: 0;
  }
  .count {
    min-width: 34px;
    text-align: center;
    font-size: 20px;
  }
</style>
