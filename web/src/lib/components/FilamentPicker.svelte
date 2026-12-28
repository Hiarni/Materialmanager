<script lang="ts">
  import Icon from './Icon.svelte'
  import { CATALOG, shopUrlFor, type CatalogEntry } from '../filaments'
  import { byBrand, isFavorite } from '../brands'
  import { call } from '../api'
  import { isLight } from '../util'
  import { t, tn } from '../i18n.svelte'

  interface Props {
    onpick: (e: CatalogEntry) => void
    onskip?: () => void
  }
  let { onpick, onskip }: Props = $props()

  let query = $state('')
  let brand = $state<string | null>(null)
  let material = $state<string | null>(null)

  const brands = $derived([...new Set(CATALOG.map((e) => e.brand))].sort(byBrand))
  const materials = $derived([...new Set(CATALOG.filter((e) => !brand || e.brand === brand).map((e) => e.material))])

  const list = $derived.by(() => {
    const words = query.toLowerCase().split(/\s+/).filter(Boolean)
    return CATALOG.filter((e) => {
      if (brand && e.brand !== brand) return false
      if (material && e.material !== material) return false
      const hay = `${e.brand} ${e.material} ${e.variant} ${e.colorName} ${t(e.colorName)}`.toLowerCase()
      return words.every((w) => hay.includes(w))
    })
  })

  // nach Produktlinie gruppieren
  const groups = $derived.by(() => {
    const m = new Map<string, CatalogEntry[]>()
    for (const e of list) {
      const k = [e.brand, e.material, e.variant].filter(Boolean).join(' ')
      if (!m.has(k)) m.set(k, [])
      m.get(k)!.push(e)
    }
    return [...m.entries()]
  })

  function openShop(e: CatalogEntry, ev: MouseEvent) {
    ev.stopPropagation()
    call('app.openUrl', { url: shopUrlFor(e).url })
  }
</script>

<div class="picker">
  <div class="top">
    <div class="search grow">
      <Icon name="search" size={16} class="icon" />
      <!-- svelte-ignore a11y_autofocus -->
      <input class="input" placeholder={t('Suchen, z. B. „Bambu PLA Matte Terrakotta“')} bind:value={query} autofocus />
    </div>
    {#if onskip}<button type="button" class="btn" onclick={onskip}>{t('Ohne Vorlage anlegen')}</button>{/if}
  </div>
  <div class="chips">
    <button type="button" class="chip" class:on={!brand} onclick={() => { brand = null; material = null }}>{t('Alle Marken')}</button>
    {#each brands as b}
      <button type="button" class="chip" class:on={brand === b} onclick={() => { brand = brand === b ? null : b; material = null }}>{#if isFavorite(b)}<Icon name="star" size={12} fill />{/if}{b}</button>
    {/each}
  </div>
  {#if brand}
    <div class="chips">
      {#each materials as m}
        <button type="button" class="chip" class:on={material === m} onclick={() => (material = material === m ? null : m)}>{m}</button>
      {/each}
    </div>
  {/if}

  <div class="list">
    {#each groups as [line, entries] (line)}
      <section>
        <h3>{line} <span class="faint small">{tn(entries.length, '{n} Farbe', '{n} Farben')}</span>
          <button type="button" class="shoplink small" onclick={(ev) => openShop(entries[0], ev)} title={t('Im Shop ansehen')}><Icon name="external" size={13} /> {shopUrlFor({ ...entries[0], colorName: '' }).label}</button>
        </h3>
        <div class="swatches">
          {#each entries as e (e.key)}
            <button type="button" class="sw" onclick={() => onpick(e)} title="{line}, {t(e.colorName)}">
              <span class="dot" style:background={e.colors[0]} class:light={isLight(e.colors[0])}></span>
              <span class="ellipsis">{t(e.colorName)}</span>
            </button>
          {/each}
        </div>
      </section>
    {:else}
      <div class="empty"><Icon name="search" size={26} /><h3>{t('Nichts gefunden')}</h3><p>{t('Nicht in der Liste? Dann „Ohne Vorlage anlegen“ und die Daten selbst eintragen.')}</p></div>
    {/each}
  </div>
  <p class="faint small foot">{t('Farbwerte sind Näherungen. Der Shop-Link öffnet die Suche im Hersteller-Shop; einen eigenen Link kannst du je Spule eintragen.')}</p>
</div>

<style>
  .picker {
    display: flex;
    flex-direction: column;
    gap: 10px;
    min-height: 0;
  }
  .top {
    display: flex;
    gap: 8px;
  }
  .top .search {
    flex: 1;
    width: auto;
    max-width: none;
  }
  .chips {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .list {
    height: 52vh;
    overflow: auto;
    padding-right: 4px;
    display: flex;
    flex-direction: column;
    gap: 16px;
    margin-top: 4px;
  }
  h3 {
    display: flex;
    align-items: baseline;
    gap: 8px;
    margin: 0 0 8px;
    font-size: 14px;
  }
  .shoplink {
    margin-left: auto;
    border: 0;
    background: none;
    color: var(--accent-text);
    cursor: pointer;
    display: inline-flex;
    gap: 4px;
    align-items: center;
    font-weight: 600;
  }
  .swatches {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(150px, 1fr));
    gap: 6px;
  }
  .sw {
    display: flex;
    align-items: center;
    gap: 9px;
    height: 38px;
    padding: 0 10px 0 6px;
    border-radius: var(--r-sm);
    border: 1px solid var(--line);
    background: var(--panel);
    cursor: pointer;
    text-align: left;
    min-width: 0;
  }
  .sw:hover {
    border-color: var(--accent);
    background: var(--hover);
  }
  .dot {
    width: 24px;
    height: 24px;
    flex: none;
    border-radius: 50%;
    box-shadow: inset 0 0 0 5px rgb(0 0 0 / 0.18);
  }
  .dot.light {
    box-shadow: inset 0 0 0 5px rgb(0 0 0 / 0.1), 0 0 0 1px var(--line-2);
  }
  .foot {
    margin: 0;
  }
</style>
