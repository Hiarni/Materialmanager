<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import { spoolLabel, date } from '../lib/util'

  let { id }: { id: string } = $props()
  const s = app.spoolsById.get(id)!
  // Vorschlag aus dem Material-Katalog, sonst aus dem letzten Trocknen
  const mat = app.info?.catalog.materials.find((m) => m.name.toLowerCase() === s.material.toLowerCase())
  const last = s.dryings?.at(-1)
  let temp = $state<number | null>(last?.temp ?? mat?.dryTemp ?? null)
  let hours = $state<number | null>(last?.hours ?? mat?.dryHours ?? null)
  let note = $state('')

  async function save() {
    const r = await app.run('spools.dry', { id, temp, hours, note }, 'Trocknen eingetragen')
    if (r) app.dryDialog = null
  }
</script>

<Modal title="Getrocknet" subtitle={spoolLabel(s)} width={480} onclose={() => (app.dryDialog = null)}>
  <form id="dry" class="w" onsubmit={(e) => { e.preventDefault(); save() }}>
    <SpoolGraphic colors={s.colors} pct={s.remaining / s.netWeight} size={110} variant={s.variant} />
    <div class="f">
      <div class="two">
        <label class="field">
          <span>Temperatur</span>
          <div class="input-group"><input class="input num" type="number" min="30" max="120" step="1" bind:value={temp} /><span class="unit">°C</span></div>
        </label>
        <label class="field">
          <span>Dauer</span>
          <div class="input-group"><input class="input num" type="number" min="0.5" max="72" step="0.5" bind:value={hours} /><span class="unit">h</span></div>
        </label>
      </div>
      <label class="field">
        <span>Notiz</span>
        <input class="input" bind:value={note} placeholder="z. B. Trockenbox, Ofen, AMS-Trocknung" />
      </label>
      {#if mat}<small class="muted">Richtwert für {mat.name}: {mat.dryTemp} °C, {mat.dryHours} h.</small>{/if}
      {#if last}<small class="muted">Zuletzt getrocknet am {date(last.at)}.</small>{/if}
    </div>
  </form>
  {#snippet footer()}
    <button class="btn ghost" onclick={() => (app.dryDialog = null)}>Abbrechen</button>
    <button class="btn primary" type="submit" form="dry">Eintragen</button>
  {/snippet}
</Modal>

<style>
  .w {
    display: flex;
    gap: 22px;
    align-items: flex-start;
  }
  .f {
    flex: 1;
    display: flex;
    flex-direction: column;
    gap: 14px;
  }
  .two {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 12px;
  }
</style>
