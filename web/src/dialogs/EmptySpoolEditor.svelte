<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import type { EmptySpool } from '../lib/types'
  import { BRAND_NAMES } from '../lib/filaments'
  import { t } from '../lib/i18n.svelte'

  const ed = app.emptyEditor!
  let x = $state<EmptySpool>($state.snapshot(ed.item) as EmptySpool)
  const isNew = ed.isNew
  let busy = $state(false)

  // Häufige leere Spulen; das Gewicht ist ein Richtwert, Wiegen ist genauer
  const PRESETS: { label: string; v: Partial<EmptySpool> }[] = [
    { label: 'Bambu Lab Mehrwegspule', v: { name: 'Bambu Lab Mehrwegspule', brand: 'Bambu Lab', kind: 'plastic', weight: 250, reusable: true } },
    { label: 'Pappspule', v: { name: 'Pappspule', brand: '', kind: 'cardboard', weight: 140, reusable: false } },
    { label: 'Kunststoffspule', v: { name: 'Kunststoffspule', brand: '', kind: 'plastic', weight: 220, reusable: false } },
  ]

  const brands = $derived([...new Set([...BRAND_NAMES, ...app.data.brands.map((b) => b.name)])].sort((a, b) => a.localeCompare(b)))
  const places = $derived([...new Set([...(app.data.settings.locations ?? []), ...(app.data.emptySpools ?? []).map((e) => e.location)].filter(Boolean))])
  // Geleertes Zahlenfeld ist null (und null >= 0 wäre in JavaScript wahr)
  const valid = $derived(x.name.trim().length > 0 && Number.isInteger(x.count) && x.count >= 0 && typeof x.weight === 'number' && Number.isFinite(x.weight) && x.weight >= 0)

  function close() {
    app.emptyEditor = null
  }

  async function save() {
    if (!valid || busy) return
    busy = true
    try {
      const r = await app.run('emptySpools.save', { item: x }, t('Gespeichert'))
      if (r) close()
    } finally {
      busy = false
    }
  }

  async function remove() {
    if (!(await app.confirm(t('Eintrag löschen?'), t('Die leeren Spulen dieser Art werden nicht mehr gezählt.'), t('Löschen'), true))) return
    await app.run('emptySpools.delete', { ids: [x.id] }, t('Gelöscht'))
    close()
  }
</script>

<Modal title={isNew ? t('Leere Spulen eintragen') : t('Leere Spulen bearbeiten')} subtitle={x.name} width={620} onclose={close}>
  <form id="empty-form" class="layout" onsubmit={(e) => { e.preventDefault(); save() }}>
    <div class="preview">
      <SpoolGraphic colors={['#3A4250']} pct={0} size={130} empty />
      <span class="display-num">{x.count}×</span>
      {#if x.reusable}<span class="badge refill"><Icon name="refill" size={12} stroke={2.2} /> {t('Für Refills')}</span>{/if}
    </div>
    <div class="grid">
      {#if isNew}
        <div class="field span2">
          <span>{t('Vorlage')}</span>
          <div class="row gap wrap">
            {#each PRESETS as p}<button type="button" class="chip" onclick={() => Object.assign(x, p.v, { name: t(p.v.name ?? '') })}>{t(p.label)}</button>{/each}
          </div>
        </div>
      {/if}
      <label class="field span2">
        <span>{t('Bezeichnung')}</span>
        <input class="input" bind:value={x.name} required placeholder={t('z. B. Bambu Lab Mehrwegspule')} />
      </label>
      <label class="field">
        <span>{t('Marke')}</span>
        <input class="input" list="mm-empty-brands" bind:value={x.brand} />
      </label>
      <div class="field">
        <span>{t('Art')}</span>
        <div class="seg" role="group" aria-label={t('Art')}>
          <button type="button" class:on={x.kind === 'plastic'} onclick={() => (x.kind = 'plastic')}>{t('Kunststoff')}</button>
          <button type="button" class:on={x.kind === 'cardboard'} onclick={() => (x.kind = 'cardboard')}>{t('Pappe')}</button>
          <button type="button" class:on={x.kind === 'other'} onclick={() => (x.kind = 'other')}>{t('Andere')}</button>
        </div>
      </div>
      <label class="field">
        <span>{t('Anzahl')}</span>
        <div class="input-group"><input class="input num" type="number" min="0" step="1" bind:value={x.count} /><span class="unit">{t('Stk.')}</span></div>
      </label>
      <label class="field">
        <span>{t('Leergewicht')}</span>
        <div class="input-group"><input class="input num" type="number" min="0" step="any" bind:value={x.weight} /><span class="unit">g</span></div>
      </label>
      <label class="field">
        <span>{t('Lagerort')}</span>
        <input class="input" list="mm-empty-places" bind:value={x.location} />
      </label>
      <label class="field check">
        <input type="checkbox" class="toggle" bind:checked={x.reusable} />
        <span>{t('Passt für Refills (Mehrwegspule)')}</span>
      </label>
      <label class="field span2">
        <span>{t('Notizen')}</span>
        <textarea class="input" rows="2" bind:value={x.notes}></textarea>
      </label>
    </div>
  </form>

  {#snippet footer()}
    {#if !isNew}<button class="btn danger" onclick={remove}><Icon name="trash" size={15} /> {t('Löschen')}</button>{/if}
    <span class="grow"></span>
    <button class="btn" onclick={close}>{t('Abbrechen')}</button>
    <button class="btn primary" type="submit" form="empty-form" disabled={!valid || busy}>{isNew ? t('Eintragen') : t('Speichern')}</button>
  {/snippet}
</Modal>

<datalist id="mm-empty-brands">{#each brands as b}<option value={b}></option>{/each}</datalist>
<datalist id="mm-empty-places">{#each places as p}<option value={p}></option>{/each}</datalist>

<style>
  .layout {
    display: grid;
    grid-template-columns: 150px 1fr;
    gap: 22px;
  }
  .preview {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 8px;
  }
  .grid {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 12px 14px;
  }
  .span2 {
    grid-column: span 2;
  }
  .check {
    flex-direction: row;
    align-items: center;
    gap: 10px;
    align-self: end;
    min-height: 34px;
  }
  .wrap {
    flex-wrap: wrap;
  }
</style>
