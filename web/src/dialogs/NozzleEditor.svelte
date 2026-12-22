<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import NozzleGraphic from '../lib/components/NozzleGraphic.svelte'
  import type { Nozzle } from '../lib/types'
  import { NOZZLE_DIAMETERS, NOZZLE_FITS, NOZZLE_FLOWS, NOZZLE_MATERIALS, NOZZLE_PRESETS, abrasiveOk, mm, stateLabel } from '../lib/nozzles'
  import { date } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  const ed = app.nozzleEditor!
  let n = $state<Nozzle>($state.snapshot(ed.nozzle) as Nozzle)
  let count = $state(ed.count)
  const isNew = ed.isNew

  const printer = $derived(app.data.printers.find((p) => p.id === n.printerId))
  const fits = $derived([...new Set([...app.data.printers.map((p) => p.model), ...NOZZLE_FITS])])
  const places = $derived([...new Set(['Ersatzteilbox', 'Werkzeugkiste', ...app.data.nozzles.map((x) => x.location).filter(Boolean)])])

  function preset(i: number) {
    if (i < 0) return
    Object.assign(n, NOZZLE_PRESETS[i].v)
  }

  function close() {
    app.nozzleEditor = null
  }

  async function save() {
    const x = $state.snapshot(n)
    // Neue Düse: Stunden zählen nur bei „Gebraucht“ (das Feld verschwindet bei „Neu“), ein leeres Feld ist 0 statt eines Fehlers
    if (isNew) x.hours = x.state === 'used' && Number.isFinite(x.hours) ? Math.max(0, x.hours) : 0
    const r = await app.run<Nozzle[]>('nozzles.save', { nozzle: x, count: isNew ? count : 1 },
      isNew ? (count > 1 ? t('{n} Düsen angelegt', { n: count }) : t('Düse angelegt')) : t('Düse gespeichert'))
    if (r) close()
  }
</script>

<Modal title={isNew ? t('Düse anlegen') : t('Düse #{n}', { n: n.number })} subtitle={isNew ? t('Ersatzteile, ausgebaute und eingebaute Düsen') : printer ? t('{state} in {name}', { state: stateLabel(n.state), name: printer.name }) : stateLabel(n.state)} width={640} onclose={close}>
  <form id="nozzle" class="wrap" onsubmit={(e) => { e.preventDefault(); save() }}>
    <div class="side">
      <div class="pic"><NozzleGraphic material={n.material} flow={n.flow} kind={n.kind} size={120} /></div>
      <strong class="num">{mm(n.diameter || 0)}</strong>
      <span class="muted small">{t(n.material)}{n.flow !== 'Standard' ? ', ' + t(n.flow) : ''}</span>
      {#if !abrasiveOk(n.material)}<span class="badge warn small">{t('nicht für CF/GF')}</span>{/if}
    </div>

    <div class="grid2">
      {#if isNew}
        <label class="field span2">
          <span>{t('Vorlage')}</span>
          <select class="input" onchange={(e) => preset(Number((e.target as HTMLSelectElement).value))}>
            <option value="-1">{t('Selbst eintragen …')}</option>
            {#each NOZZLE_PRESETS as p, i}<option value={i}>Bambu Lab Hotend {t(p.label)}</option>{/each}
          </select>
        </label>
      {/if}
      <label class="field">
        <span>{t('Bauart')}</span>
        <select class="input" bind:value={n.kind}>
          <option value="hotend">{t('Hotend komplett')}</option>
          <option value="nozzle">{t('Nur Düse')}</option>
        </select>
      </label>
      <label class="field">
        <span>{t('Marke')}</span>
        <input class="input" bind:value={n.brand} list="mm-nozzle-brands" />
      </label>
      <label class="field">
        <span>{t('Durchmesser')}</span>
        <div class="input-group"><input class="input num" type="number" min="0.1" max="2" step="0.05" bind:value={n.diameter} list="mm-nozzle-d" required /><span class="unit">mm</span></div>
      </label>
      <label class="field">
        <span>{t('Fluss')}</span>
        <select class="input" bind:value={n.flow}>
          {#each NOZZLE_FLOWS as f}<option value={f}>{t(f)}</option>{/each}
          {#if n.flow && !NOZZLE_FLOWS.includes(n.flow)}<option value={n.flow}>{n.flow}</option>{/if}
        </select>
      </label>
      <label class="field">
        <span>{t('Material')}</span>
        <input class="input" bind:value={n.material} list="mm-nozzle-mat" required />
      </label>
      <label class="field">
        <span>{t('Passend für')}</span>
        <input class="input" bind:value={n.fits} list="mm-nozzle-fits" placeholder={t('z. B. H3C')} />
      </label>
      {#if n.state !== 'installed'}
        <label class="field">
          <span>{t('Zustand')}</span>
          <select class="input" bind:value={n.state}>
            <option value="new">{t('Neu, unbenutzt')}</option>
            <option value="used">{t('Gebraucht')}</option>
            <option value="retired">{t('Ausgemustert')}</option>
          </select>
        </label>
        <label class="field">
          <span>{t('Liegt in')}</span>
          <input class="input" bind:value={n.location} list="mm-nozzle-places" placeholder={t('z. B. Ersatzteilbox')} />
        </label>
      {:else}
        <div class="field span2 info">
          <Icon name="info" size={15} /> {t('Eingebaut{where} seit {date}. Ausbauen geht über die Karte.', { where: (printer ? ' ' + t('in {name}', { name: printer.name }) : '') + (n.position ? ` (${t(n.position)})` : ''), date: date(n.installedAt) })}
        </div>
      {/if}
      {#if isNew && n.state === 'used'}
        <label class="field">
          <span>{t('Bisherige Druckstunden')}</span>
          <div class="input-group"><input class="input num" type="number" min="0" step="1" bind:value={n.hours} /><span class="unit">h</span></div>
        </label>
      {/if}
      <label class="field">
        <span>{t('Gekauft am')}</span>
        <input class="input" type="date" bind:value={n.purchaseDate} />
      </label>
      <label class="field">
        <span>{t('Preis')}</span>
        <div class="input-group"><input class="input num" type="number" min="0" step="0.01" bind:value={n.price} /><span class="unit">{app.data.settings.currency}</span></div>
      </label>
      <label class="field span2">
        <span>{t('Shop-Link')}</span>
        <input class="input" bind:value={n.shopUrl} placeholder={t('leer: Suche im Bambu-Shop')} />
      </label>
      <label class="field span2">
        <span>{t('Notizen')}</span>
        <textarea class="input" rows="2" bind:value={n.notes} placeholder={t('z. B. leicht verstopft gewesen, nur für PLA')}></textarea>
      </label>
      {#if isNew}
        <label class="field">
          <span>{t('Anzahl gleicher Düsen')}</span>
          <input class="input num" type="number" min="1" max="50" bind:value={count} />
        </label>
      {/if}
    </div>
  </form>

  <datalist id="mm-nozzle-d">{#each NOZZLE_DIAMETERS as d}<option value={d}></option>{/each}</datalist>
  <datalist id="mm-nozzle-mat">{#each NOZZLE_MATERIALS as m}<option value={m} label={t(m) === m ? undefined : t(m)}></option>{/each}</datalist>
  <datalist id="mm-nozzle-fits">{#each fits as f}<option value={f}></option>{/each}</datalist>
  <datalist id="mm-nozzle-places">{#each places as p}<option value={p} label={t(p) === p ? undefined : t(p)}></option>{/each}</datalist>
  <datalist id="mm-nozzle-brands"><option value="Bambu Lab"></option><option value="E3D"></option><option value="Micro Swiss"></option><option value="Phaetus"></option></datalist>

  {#snippet footer()}
    <button class="btn ghost" onclick={close}>{t('Abbrechen')}</button>
    <button class="btn primary" type="submit" form="nozzle">{isNew ? (count > 1 ? t('{n} anlegen', { n: count }) : t('Anlegen')) : t('Speichern')}</button>
  {/snippet}
</Modal>

<style>
  .wrap {
    display: grid;
    grid-template-columns: 150px 1fr;
    gap: 22px;
  }
  .side {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 4px;
    padding-top: 6px;
    text-align: center;
  }
  .pic {
    display: grid;
    place-items: center;
    width: 132px;
    height: 132px;
    margin-bottom: 8px;
    border-radius: 18px;
    background: var(--raised);
  }
  .side strong {
    font-size: 20px;
  }
  .info {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 10px 12px;
    border-radius: 10px;
    background: var(--raised);
    color: var(--text-2);
    font-size: 13px;
  }
</style>
