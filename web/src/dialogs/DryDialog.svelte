<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import { spoolLabel, date } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  let { id }: { id: string } = $props()
  const s = app.spoolsById.get(id)!
  // Vorschlag aus dem Material-Katalog, sonst aus dem letzten Trocknen
  const mat = app.info?.catalog.materials.find((m) => m.name.toLowerCase() === s.material.toLowerCase())
  const last = s.dryings?.at(-1)
  let temp = $state<number | null>(last?.temp ?? mat?.dryTemp ?? null)
  let hours = $state<number | null>(last?.hours ?? mat?.dryHours ?? null)
  let note = $state('')
  let busy = false

  async function save() {
    // Enter und Klick zugleich (oder Doppelklick): nur einmal eintragen
    if (busy) return
    busy = true
    try {
      const r = await app.run('spools.dry', { id, temp, hours, note }, t('Trocknen eingetragen'))
      if (r) app.dryDialog = null
    } finally {
      busy = false
    }
  }
</script>

<Modal title={t('Getrocknet')} subtitle={spoolLabel(s)} width={480} onclose={() => (app.dryDialog = null)}>
  <form id="dry" class="w" onsubmit={(e) => { e.preventDefault(); save() }}>
    <SpoolGraphic colors={s.colors} pct={s.remaining / s.netWeight} size={110} variant={s.variant} />
    <div class="f">
      <div class="two">
        <label class="field">
          <span>{t('Temperatur')}</span>
          <div class="input-group"><input class="input num" type="number" min="30" max="120" step="1" bind:value={temp} /><span class="unit">°C</span></div>
        </label>
        <label class="field">
          <span>{t('Dauer')}</span>
          <div class="input-group"><input class="input num" type="number" min="0.5" max="72" step="0.5" bind:value={hours} /><span class="unit">h</span></div>
        </label>
      </div>
      <label class="field">
        <span>{t('Notiz')}</span>
        <input class="input" bind:value={note} placeholder={t('z. B. Trockenbox, Ofen, AMS-Trocknung')} />
      </label>
      {#if mat}<small class="muted">{t('Richtwert für {mat}: {temp} °C, {h} h.', { mat: mat.name, temp: mat.dryTemp, h: mat.dryHours })}</small>{/if}
      {#if last}<small class="muted">{t('Zuletzt getrocknet am {date}.', { date: date(last.at) })}</small>{/if}
    </div>
  </form>
  {#snippet footer()}
    <button class="btn ghost" onclick={() => (app.dryDialog = null)}>{t('Abbrechen')}</button>
    <button class="btn primary" type="submit" form="dry">{t('Eintragen')}</button>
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
