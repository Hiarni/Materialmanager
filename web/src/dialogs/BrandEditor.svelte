<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { BRAND_NAMES, VARIANTS, catalogSorts } from '../lib/filaments'
  import type { BrandInfo } from '../lib/types'

  interface Props {
    /** Bestehende Marke oder null für eine neue. */
    brand: BrandInfo | null
    onclose: () => void
    onsaved?: (name: string) => void
  }
  let { brand, onclose, onsaved }: Props = $props()

  const orig = brand?.name ?? null
  let b = $state<BrandInfo>(brand ? $state.snapshot(brand) as BrandInfo : { name: '', url: '', notes: '', sorts: [] })
  let mat = $state('PLA')
  let variant = $state('')

  const spoolCount = $derived(orig ? app.data.spools.filter((s) => s.brand.trim().toLowerCase() === orig.toLowerCase()).length : 0)
  const materials = $derived((app.info?.catalog.materials ?? []).map((m) => m.name))
  const suggest = $derived(catalogSorts(b.name).filter((x) => !b.sorts.some((y) => y.material === x.material && y.variant === x.variant)))
  const weight = $derived(app.data.settings.brandSpoolWeights[orig ?? ''] ?? null)

  function addSort(material = mat, v = variant) {
    material = material.trim()
    if (!material) return
    if (b.sorts.some((x) => x.material.toLowerCase() === material.toLowerCase() && x.variant.toLowerCase() === v.trim().toLowerCase())) return
    b.sorts = [...b.sorts, { material, variant: v.trim() }]
    variant = ''
  }

  async function save() {
    const r = await app.run<BrandInfo>('brands.save', { oldName: orig, brand: $state.snapshot(b) }, orig ? 'Marke gespeichert' : 'Marke angelegt')
    if (r) {
      onsaved?.(r.name)
      onclose()
    }
  }

  async function del() {
    if (!orig) return
    const ok = await app.confirm(`Marke „${orig}“ löschen?`, 'Die Marke verschwindet aus der Liste. Spulen gibt es zu ihr keine.', 'Löschen', true)
    if (!ok) return
    const r = await app.run('brands.delete', { name: orig }, 'Marke gelöscht')
    if (r !== undefined) {
      onsaved?.('')
      onclose()
    }
  }
</script>

<Modal title={orig ? `Marke „${orig}“` : 'Neue Marke'} subtitle={orig ? `${spoolCount} ${spoolCount === 1 ? 'Spule' : 'Spulen'} im Bestand` : 'Neue Marken entstehen auch von selbst, sobald du eine Spule mit ihr anlegst.'} width={560} {onclose}>
  <form id="brand" class="grid2" onsubmit={(e) => { e.preventDefault(); save() }}>
    <label class="field span2">
      <span>Name</span>
      <input class="input" list="mm-brand-names" bind:value={b.name} required placeholder="z. B. Bambu Lab" />
    </label>
    <label class="field span2">
      <span>Eigener Shop-Link</span>
      <input class="input" bind:value={b.url} placeholder="leer: Hersteller-Shop oder Preisvergleich" />
    </label>
    <label class="field span2">
      <span>Notiz</span>
      <textarea class="input" rows="2" bind:value={b.notes} placeholder="z. B. Rabattcode, Lieferzeit, Erfahrungen"></textarea>
    </label>

    <div class="field span2">
      <span>Sorten</span>
      <p class="faint small">Sorten mit Spulen im Bestand erscheinen von selbst. Hier legst du zusätzlich Sorten an, die du kennst oder nachkaufen willst.</p>
      <div class="sorts">
        {#each b.sorts as x, i (x.material + '|' + x.variant)}
          <span class="chip on">{x.material}{x.variant ? ' ' + x.variant : ''}
            <button type="button" class="x" aria-label="Entfernen" onclick={() => (b.sorts = b.sorts.filter((_, j) => j !== i))}><Icon name="close" size={12} /></button>
          </span>
        {:else}
          <span class="faint small">Noch keine eigenen Sorten</span>
        {/each}
      </div>
      <div class="add">
        <input class="input" list="mm-brand-materials" bind:value={mat} placeholder="Material" aria-label="Material" />
        <input class="input" list="mm-brand-variants" bind:value={variant} placeholder="Variante, z. B. Matte" aria-label="Variante"
          onkeydown={(e) => { if (e.key === 'Enter') { e.preventDefault(); addSort() } }} />
        <button type="button" class="btn" onclick={() => addSort()}><Icon name="plus" size={15} /> Sorte</button>
      </div>
      {#if suggest.length}
        <div class="sugg">
          <span class="faint small">Aus der Filament-Liste:</span>
          {#each suggest as x}
            <button type="button" class="chip" onclick={() => addSort(x.material, x.variant)}><Icon name="plus" size={12} /> {x.material}{x.variant ? ' ' + x.variant : ''}</button>
          {/each}
        </div>
      {/if}
    </div>
    {#if weight}
      <p class="faint small span2">Leere Spule dieser Marke: {weight} g (gelernt aus deinen Spulen).</p>
    {/if}
  </form>

  <datalist id="mm-brand-names">{#each BRAND_NAMES as n}<option value={n}></option>{/each}</datalist>
  <datalist id="mm-brand-materials">{#each materials as m}<option value={m}></option>{/each}</datalist>
  <datalist id="mm-brand-variants">{#each VARIANTS as v}<option value={v}></option>{/each}</datalist>

  {#snippet footer()}
    {#if orig}
      <button class="btn ghost danger" onclick={del} disabled={spoolCount > 0} title={spoolCount > 0 ? 'Zu dieser Marke gehören noch Spulen' : undefined}><Icon name="trash" size={15} /> Löschen</button>
    {/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={onclose}>Abbrechen</button>
    <button class="btn primary" type="submit" form="brand">{orig ? 'Speichern' : 'Anlegen'}</button>
  {/snippet}
</Modal>

<style>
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
