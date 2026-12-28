<script lang="ts">
  import { app, brandWeight } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { BRAND_NAMES, VARIANTS, catalogSorts } from '../lib/filaments'
  import type { BrandInfo } from '../lib/types'
  import { t, tn } from '../lib/i18n.svelte'

  interface Props {
    /** Bestehende Marke oder null für eine neue. */
    brand: BrandInfo | null
    /** Vorbelegter Name, wenn er im Markenfeld schon getippt war. */
    name?: string
    onclose: () => void
    onsaved?: (name: string) => void
  }
  let { brand, name = '', onclose, onsaved }: Props = $props()

  const orig = brand?.name ?? null
  let b = $state<BrandInfo>(brand ? $state.snapshot(brand) as BrandInfo : { name, url: '', notes: '', favorite: false, sorts: [] })
  let mat = $state('PLA')
  let variant = $state('')

  const spoolCount = $derived(orig ? app.data.spools.filter((s) => s.brand.trim().toLowerCase() === orig.toLowerCase()).length : 0)
  const materials = $derived((app.info?.catalog.materials ?? []).map((m) => m.name))
  const suggest = $derived(catalogSorts(b.name).filter((x) => !b.sorts.some((y) => y.material === x.material && y.variant === x.variant)))
  const weight = $derived(brandWeight(orig))

  function addSort(material = mat, v = variant) {
    material = material.trim()
    if (!material) return
    if (b.sorts.some((x) => x.material.toLowerCase() === material.toLowerCase() && x.variant.toLowerCase() === v.trim().toLowerCase())) return
    b.sorts = [...b.sorts, { material, variant: v.trim() }]
    variant = ''
  }

  let busy = $state(false)

  async function save() {
    if (busy) return
    busy = true
    const r = await app.run<BrandInfo>('brands.save', { oldName: orig, brand: $state.snapshot(b) }, orig ? t('Marke gespeichert') : t('Marke angelegt'))
    busy = false
    if (r) {
      onsaved?.(r.name)
      onclose()
    }
  }

  async function del() {
    if (!orig) return
    const ok = await app.confirm(t('Marke „{name}“ löschen?', { name: orig }), t('Die Marke verschwindet aus der Liste. Spulen gibt es zu ihr keine.'), t('Löschen'), true)
    if (!ok) return
    const r = await app.run('brands.delete', { name: orig }, t('Marke gelöscht'))
    if (r !== undefined) {
      onsaved?.('')
      onclose()
    }
  }
</script>

<Modal title={orig ? t('Marke „{name}“', { name: orig }) : t('Neue Marke')} subtitle={orig ? tn(spoolCount, '{n} Spule im Bestand', '{n} Spulen im Bestand') : t('Neue Marken entstehen auch von selbst, sobald du eine Spule mit ihr anlegst.')} width={560} {onclose}>
  <form id="brand" class="grid2" onsubmit={(e) => { e.preventDefault(); save() }}>
    <div class="field span2">
      <label for="mm-brand-name">{t('Name')}</label>
      <div class="row gap">
        <input id="mm-brand-name" class="input grow" list="mm-brand-names" bind:value={b.name} required placeholder={t('z. B. Bambu Lab')} />
        <button type="button" class="btn fav" class:on={b.favorite} aria-pressed={!!b.favorite} onclick={() => (b.favorite = !b.favorite)} title={t('Favoriten stehen in jeder Markenliste oben')}><Icon name="star" size={16} fill={!!b.favorite} /> {t('Favorit')}</button>
      </div>
    </div>
    <label class="field span2">
      <span>{t('Eigener Shop-Link')}</span>
      <input class="input" bind:value={b.url} placeholder={t('leer: Hersteller-Shop oder Preisvergleich')} />
    </label>
    <label class="field span2">
      <span>{t('Notiz')}</span>
      <textarea class="input" rows="2" bind:value={b.notes} placeholder={t('z. B. Rabattcode, Lieferzeit, Erfahrungen')}></textarea>
    </label>

    <div class="field span2">
      <span>{t('Sorten')}</span>
      <p class="faint small">{t('Sorten mit Spulen im Bestand erscheinen von selbst. Hier legst du zusätzlich Sorten an, die du kennst oder nachkaufen willst.')}</p>
      <div class="sorts">
        {#each b.sorts as x, i (x.material + '|' + x.variant)}
          <span class="chip on">{x.material}{x.variant ? ' ' + x.variant : ''}
            <button type="button" class="x" aria-label={t('Entfernen')} onclick={() => (b.sorts = b.sorts.filter((_, j) => j !== i))}><Icon name="close" size={12} /></button>
          </span>
        {:else}
          <span class="faint small">{t('Noch keine eigenen Sorten')}</span>
        {/each}
      </div>
      <div class="add">
        <input class="input" list="mm-brand-materials" bind:value={mat} placeholder={t('Material')} aria-label={t('Material')} />
        <input class="input" list="mm-brand-variants" bind:value={variant} placeholder={t('Variante, z. B. Matte')} aria-label={t('Variante')}
          onkeydown={(e) => { if (e.key === 'Enter') { e.preventDefault(); addSort() } }} />
        <button type="button" class="btn" onclick={() => addSort()}><Icon name="plus" size={15} /> {t('Sorte')}</button>
      </div>
      {#if suggest.length}
        <div class="sugg">
          <span class="faint small">{t('Aus der Filament-Liste:')}</span>
          {#each suggest as x}
            <button type="button" class="chip" onclick={() => addSort(x.material, x.variant)}><Icon name="plus" size={12} /> {x.material}{x.variant ? ' ' + x.variant : ''}</button>
          {/each}
        </div>
      {/if}
    </div>
    {#if weight}
      <p class="faint small span2">{t('Leere Spule dieser Marke: {g} g (gelernt aus deinen Spulen).', { g: weight })}</p>
    {/if}
  </form>

  <datalist id="mm-brand-names">{#each BRAND_NAMES as n}<option value={n}></option>{/each}</datalist>
  <datalist id="mm-brand-materials">{#each materials as m}<option value={m}></option>{/each}</datalist>
  <datalist id="mm-brand-variants">{#each VARIANTS as v}<option value={v}></option>{/each}</datalist>

  {#snippet footer()}
    {#if orig}
      <button class="btn ghost danger" onclick={del} disabled={spoolCount > 0} title={spoolCount > 0 ? t('Zu dieser Marke gehören noch Spulen') : undefined}><Icon name="trash" size={15} /> {t('Löschen')}</button>
    {/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={onclose}>{t('Abbrechen')}</button>
    <button class="btn primary" type="submit" form="brand" disabled={busy}>{orig ? t('Speichern') : t('Anlegen')}</button>
  {/snippet}
</Modal>

<style>
  .fav.on {
    color: var(--accent-text);
    border-color: var(--accent);
  }
  .sorts,
  .sugg {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 6px;
    margin-top: 4px;
  }
  .sugg {
    margin-top: 10px;
  }
  .chip .x {
    display: grid;
    place-items: center;
    margin-left: 2px;
    opacity: 0.7;
  }
  .chip .x:hover {
    opacity: 1;
  }
  .add {
    display: grid;
    grid-template-columns: 1fr 1.4fr auto;
    gap: 8px;
    margin-top: 8px;
  }
</style>
