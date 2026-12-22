<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import FilamentPicker from '../lib/components/FilamentPicker.svelte'
  import type { ShoppingItem } from '../lib/types'
  import { BRAND_NAMES, VARIANTS, shopUrlFor, type CatalogEntry } from '../lib/filaments'
  import { grams, money } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  const ed = app.shoppingEditor!
  let x = $state<ShoppingItem>($state.snapshot(ed.item) as ShoppingItem)
  const isNew = ed.isNew
  let picking = $state(false)
  let busy = $state(false)

  const s = $derived(app.data.settings)
  const catalog = $derived(app.info?.catalog)
  const brands = $derived([...new Set([...BRAND_NAMES, ...app.data.brands.map((b) => b.name), ...app.data.spools.map((y) => y.brand).filter(Boolean)])].sort((a, b) => a.localeCompare(b)))
  const shops = $derived([...new Set([...app.data.spools.map((y) => y.shop), ...(app.data.shopping ?? []).map((y) => y.shop)].filter(Boolean))].sort((a, b) => a.localeCompare(b)))
  const total = $derived(x.price != null ? x.price * x.quantity : null)
  const valid = $derived(x.material.trim().length > 0 && x.netWeight > 0 && Number.isInteger(x.quantity) && x.quantity >= 1 && (x.price == null || (Number.isFinite(x.price) && x.price >= 0)))

  function pick(e: CatalogEntry) {
    x.brand = e.brand
    x.material = e.material
    x.variant = e.variant
    x.colorName = e.colorName
    x.colors = [...e.colors]
    x.netWeight = e.netWeight
    // Anderes Filament gewählt: die Spule, von der der Eintrag kam, ist kein Vorbild mehr
    x.fromSpoolId = null
    picking = false
  }

  function close() {
    app.shoppingEditor = null
  }

  async function save() {
    if (!valid || busy) return
    busy = true
    try {
      const r = await app.run<ShoppingItem>('shopping.save', { item: x })
      if (r) {
        // Stand dasselbe Filament schon offen auf der Liste, kam die Eingabe dort dazu
        app.toast(isNew && r.id !== x.id ? t('Stand schon auf der Liste, Menge erhöht') : isNew ? t('Auf die Einkaufsliste gesetzt') : t('Gespeichert'), 'ok')
        close()
      }
    } finally {
      busy = false
    }
  }

  async function remove() {
    if (!(await app.confirm(t('Eintrag löschen?'), t('Der Eintrag verschwindet von der Einkaufsliste.'), t('Löschen'), true))) return
    await app.run('shopping.delete', { ids: [x.id] }, t('Gelöscht'))
    close()
  }
</script>

<Modal title={isNew ? t('Auf die Einkaufsliste') : t('Eintrag bearbeiten')} subtitle={[x.brand, x.material, x.variant].filter(Boolean).join(' ')} width={720} onclose={close}>
  {#if picking}
    <FilamentPicker onpick={pick} onskip={() => (picking = false)} />
  {:else}
    <form id="shop-form" class="layout" onsubmit={(e) => { e.preventDefault(); save() }}>
      <div class="preview">
        <SpoolGraphic colors={x.colors} pct={1} size={150} variant={x.variant} refill={x.mount === 'refill' && s.refillHighlight !== false} />
        <strong class="pname">{x.colorName ? t(x.colorName) : t('Farbe')}</strong>
        <span class="muted small">{[x.brand, x.material, x.variant].filter(Boolean).join(' ') || t('Material')}</span>
        <span class="muted small num">{x.quantity} × {grams(x.netWeight)}{total != null ? ` = ${money(total, s.currency)}` : ''}</span>
        <button type="button" class="btn sm" onclick={() => (picking = true)}><Icon name="search" size={15} /> {t('Aus dem Katalog')}</button>
      </div>

      <div class="grid">
        <div class="field span2">
          <span>{t('Gekauft als')}</span>
          <div class="seg mount-seg" role="group" aria-label={t('Gekauft als')}>
            <button type="button" class:on={x.mount === 'spool'} onclick={() => (x.mount = 'spool')}><Icon name="spool" size={15} /> {t('Mit Spule')}</button>
            <button type="button" class="refill-opt" class:on={x.mount === 'refill'} onclick={() => (x.mount = 'refill')}><Icon name="refill" size={15} /> {t('Refill ohne Spule')}</button>
          </div>
          {#if x.mount === 'refill'}<small>{t('Refills kommen ohne Spule. Du brauchst eine leere Mehrwegspule dafür.')}</small>{/if}
        </div>
        <label class="field">
          <span>{t('Marke')}</span>
          <input class="input" list="mm-shop-brands" bind:value={x.brand} placeholder={t('z. B. Bambu Lab')} />
        </label>
        <label class="field">
          <span>{t('Material')}</span>
          <input class="input" list="mm-shop-materials" bind:value={x.material} required />
        </label>
        <label class="field">
          <span>{t('Variante')}</span>
          <input class="input" list="mm-shop-variants" bind:value={x.variant} placeholder={t('z. B. Matte, Silk')} />
        </label>
        <label class="field">
          <span>{t('Farbname')}</span>
          <div class="row gap">
            <input class="color" type="color" bind:value={x.colors[0]} aria-label={t('Farbe')} />
            <input class="input grow" bind:value={x.colorName} />
          </div>
        </label>
        <label class="field">
          <span>{t('Filament netto')}</span>
          <div class="input-group"><input class="input num" type="number" min="1" step="any" bind:value={x.netWeight} /><span class="unit">g</span></div>
        </label>
        <label class="field">
          <span>{t('Durchmesser')}</span>
          <select class="input" bind:value={x.diameter}>
            <option value={1.75}>1,75 mm</option>
            <option value={2.85}>2,85 mm</option>
          </select>
        </label>
        <label class="field">
          <span>{t('Menge')}</span>
          <div class="input-group"><input class="input num" type="number" min="1" max="99" step="1" bind:value={x.quantity} /><span class="unit">{t('Stk.')}</span></div>
        </label>
        <label class="field">
          <span>{t('Preis je Stück')}</span>
          <div class="input-group"><input class="input num" type="number" min="0" step="any" bind:value={x.price} /><span class="unit">{s.currency}</span></div>
        </label>
        <label class="field">
          <span>{t('Shop')}</span>
          <input class="input" list="mm-shop-shops" bind:value={x.shop} placeholder={t('z. B. Bambu Lab Store')} />
        </label>
        <label class="field">
          <span>{t('Artikelnummer')}</span>
          <input class="input" bind:value={x.article} />
        </label>
        <label class="field span2">
          <span>{t('Shop-Link')}</span>
          <div class="row gap">
            <input class="input grow" bind:value={x.shopUrl} placeholder="https://…" />
            <button type="button" class="btn icon" title={t('Im Shop öffnen')} onclick={() => window.open(shopUrlFor(x).url, '_blank')}><Icon name="external" size={16} /></button>
          </div>
          <small>{t('Leer lassen, dann sucht der Knopf im Shop der Marke.')}</small>
        </label>
        <div class="field">
          <span>{t('Wichtigkeit')}</span>
          <div class="seg" role="group" aria-label={t('Wichtigkeit')}>
            <button type="button" class:on={x.priority === 'high'} onclick={() => (x.priority = 'high')}>{t('Hoch')}</button>
            <button type="button" class:on={x.priority === 'normal'} onclick={() => (x.priority = 'normal')}>{t('Normal')}</button>
            <button type="button" class:on={x.priority === 'low'} onclick={() => (x.priority = 'low')}>{t('Niedrig')}</button>
          </div>
        </div>
        {#if !isNew}
          <div class="field">
            <span>{t('Zustand')}</span>
            <div class="seg" role="group" aria-label={t('Zustand')}>
              <button type="button" class:on={x.status === 'open'} onclick={() => (x.status = 'open')}>{t('Offen')}</button>
              <button type="button" class:on={x.status === 'ordered'} onclick={() => (x.status = 'ordered')}>{t('Bestellt')}</button>
            </div>
          </div>
        {/if}
        <label class="field span2">
          <span>{t('Notizen')}</span>
          <textarea class="input" rows="2" bind:value={x.notes} placeholder={t('z. B. nur im Angebot, für Projekt X')}></textarea>
        </label>
      </div>
    </form>
  {/if}

  {#snippet footer()}
    {#if !isNew}<button class="btn danger" onclick={remove}><Icon name="trash" size={15} /> {t('Löschen')}</button>{/if}
    <span class="grow"></span>
    <button class="btn" onclick={close}>{t('Abbrechen')}</button>
    <button class="btn primary" type="submit" form="shop-form" disabled={!valid || busy || picking}>{isNew ? t('Hinzufügen') : t('Speichern')}</button>
  {/snippet}
</Modal>

<datalist id="mm-shop-brands">{#each brands as b}<option value={b}></option>{/each}</datalist>
<datalist id="mm-shop-materials">{#each catalog?.materials ?? [] as m}<option value={m.name}></option>{/each}</datalist>
<datalist id="mm-shop-variants">{#each VARIANTS as v}<option value={v}></option>{/each}</datalist>
<datalist id="mm-shop-shops">{#each shops as v}<option value={v}></option>{/each}</datalist>

<style>
  .layout {
    display: grid;
    grid-template-columns: 190px 1fr;
    gap: 22px;
  }
  .preview {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 6px;
    text-align: center;
  }
  .pname {
    margin-top: 4px;
  }
  .preview .btn {
    margin-top: 8px;
  }
  .grid {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 12px 14px;
  }
  .span2 {
    grid-column: span 2;
  }
  .color {
    width: 38px;
    height: 34px;
    padding: 2px;
    border: 1px solid var(--line);
    border-radius: 8px;
    background: var(--raised);
    cursor: pointer;
  }
  .mount-seg button {
    display: inline-flex;
    align-items: center;
    gap: 6px;
  }
  .mount-seg .refill-opt.on {
    background: var(--refill);
    color: var(--refill-ink);
  }
</style>
