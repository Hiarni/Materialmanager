<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import { grams, spoolLabel } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  let { id }: { id: string } = $props()
  const s = app.spoolsById.get(id)!
  let gross = $state<number | null>(null)
  let tare = $state(s.spoolWeight)

  // Leeres Feld: das gespeicherte Leergewicht, wie beim Speichern
  const rest = $derived(gross == null ? null : Math.max(0, Math.round((gross - (tare ?? s.spoolWeight)) * 10) / 10))
  const diff = $derived(rest == null ? null : s.remaining - rest)

  let busy = false
  async function save() {
    if (gross == null || busy) return
    busy = true
    try {
      const r = await app.run('spools.weigh', { id, gross, tare }, t('Restmenge: {g}', { g: grams(rest) }))
      if (r) app.weighDialog = null
    } finally {
      busy = false
    }
  }
</script>

<Modal title={t('Spule wiegen')} subtitle={spoolLabel(s)} width={480} onclose={() => (app.weighDialog = null)}>
  <form id="weigh" class="w" onsubmit={(e) => { e.preventDefault(); save() }}>
    <SpoolGraphic colors={s.colors} pct={rest != null ? rest / s.netWeight : s.remaining / s.netWeight} size={120} variant={s.variant} />
    <div class="f">
      <label class="field">
        <span>{t('Gewicht auf der Waage')}</span>
        <div class="input-group"><input class="input num big" type="number" min="0" step="any" bind:value={gross} autofocus /><span class="unit">g</span></div>
      </label>
      <label class="field">
        <span>{t('Davon leere Spule')}</span>
        <div class="input-group"><input class="input num" type="number" min="0" step="any" bind:value={tare} /><span class="unit">g</span></div>
        <small>{t('Einmal eine leere Spule dieser Marke wiegen, dann stimmt der Wert dauerhaft.')}</small>
      </label>
      {#if rest != null}
        <p class="res">
          {t('Restmenge')} <strong class="display-num">{grams(rest, 1)}</strong>
          {#if diff != null && Math.abs(diff) >= 1}
            <span class="muted small">({diff > 0 ? t('{g} weniger als gespeichert', { g: grams(diff, 1) }) : t('{g} mehr als gespeichert', { g: grams(-diff, 1) })})</span>
          {/if}
        </p>
      {/if}
    </div>
  </form>
  {#snippet footer()}
    <button class="btn ghost" onclick={() => (app.weighDialog = null)}>{t('Abbrechen')}</button>
    <button class="btn primary" type="submit" form="weigh" disabled={gross == null}>{t('Restmenge speichern')}</button>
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
  .big {
    font-size: 20px;
    height: 46px;
  }
  .res {
    margin: 0;
    display: flex;
    flex-direction: column;
  }
  .res strong {
    font-size: 26px;
  }
</style>
