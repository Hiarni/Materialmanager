<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import NozzleGraphic from '../lib/components/NozzleGraphic.svelte'
  import type { Nozzle } from '../lib/types'
  import { NOZZLE_DIAMETERS, NOZZLE_FITS, NOZZLE_FLOWS, NOZZLE_MATERIALS, NOZZLE_PRESETS, abrasiveOk, mm, STATE_LABEL } from '../lib/nozzles'
  import { date } from '../lib/util'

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
    const r = await app.run<Nozzle[]>('nozzles.save', { nozzle: $state.snapshot(n), count: isNew ? count : 1 },
      isNew ? (count > 1 ? `${count} Düsen angelegt` : 'Düse angelegt') : 'Düse gespeichert')
    if (r) close()
  }
</script>

<Modal title={isNew ? 'Düse anlegen' : `Düse #${n.number}`} subtitle={isNew ? 'Ersatzteile, ausgebaute und eingebaute Düsen' : `${STATE_LABEL[n.state]}${printer ? ' in ' + printer.name : ''}`} width={640} onclose={close}>
  <form id="nozzle" class="wrap" onsubmit={(e) => { e.preventDefault(); save() }}>
    <div class="side">
      <div class="pic"><NozzleGraphic material={n.material} flow={n.flow} kind={n.kind} size={120} /></div>
      <strong class="num">{mm(n.diameter || 0)}</strong>
      <span class="muted small">{n.material}{n.flow !== 'Standard' ? ', ' + n.flow : ''}</span>
      {#if !abrasiveOk(n.material)}<span class="badge warn small">nicht für CF/GF</span>{/if}
    </div>

    <div class="grid2">
      {#if isNew}
        <label class="field span2">
          <span>Vorlage</span>
          <select class="input" onchange={(e) => preset(Number((e.target as HTMLSelectElement).value))}>
            <option value="-1">Selbst eintragen …</option>
            {#each NOZZLE_PRESETS as p, i}<option value={i}>Bambu Lab Hotend {p.label}</option>{/each}
          </select>
        </label>
      {/if}
      <label class="field">
        <span>Bauart</span>
        <select class="input" bind:value={n.kind}>
          <option value="hotend">Hotend komplett</option>
          <option value="nozzle">Nur Düse</option>
        </select>
      </label>
      <label class="field">
        <span>Marke</span>
        <input class="input" bind:value={n.brand} list="mm-nozzle-brands" />
      </label>
      <label class="field">
        <span>Durchmesser</span>
        <div class="input-group"><input class="input num" type="number" min="0.1" max="2" step="0.05" bind:value={n.diameter} list="mm-nozzle-d" required /><span class="unit">mm</span></div>
      </label>
      <label class="field">
        <span>Fluss</span>
        <select class="input" bind:value={n.flow}>
          {#each NOZZLE_FLOWS as f}<option value={f}>{f}</option>{/each}
          {#if n.flow && !NOZZLE_FLOWS.includes(n.flow)}<option value={n.flow}>{n.flow}</option>{/if}
        </select>
      </label>
      <label class="field">
        <span>Material</span>
        <input class="input" bind:value={n.material} list="mm-nozzle-mat" required />
      </label>
      <label class="field">
        <span>Passend für</span>
        <input class="input" bind:value={n.fits} list="mm-nozzle-fits" placeholder="z. B. H3C" />
      </label>
      {#if n.state !== 'installed'}
        <label class="field">
          <span>Zustand</span>
          <select class="input" bind:value={n.state}>
            <option value="new">Neu, unbenutzt</option>
            <option value="used">Gebraucht</option>
            <option value="retired">Ausgemustert</option>
          </select>
        </label>
        <label class="field">
          <span>Liegt in</span>
          <input class="input" bind:value={n.location} list="mm-nozzle-places" placeholder="z. B. Ersatzteilbox" />
        </label>
      {:else}
        <div class="field span2 info">
          <Icon name="info" size={15} /> Eingebaut{printer ? ` in ${printer.name}` : ''}{n.position ? ` (${n.position})` : ''} seit {date(n.installedAt)}. Ausbauen geht über die Karte.
        </div>
      {/if}
      {#if isNew && n.state === 'used'}
        <label class="field">
          <span>Bisherige Druckstunden</span>
          <div class="input-group"><input class="input num" type="number" min="0" step="1" bind:value={n.hours} /><span class="unit">h</span></div>
        </label>
      {/if}
      <label class="field">
        <span>Gekauft am</span>
        <input class="input" type="date" bind:value={n.purchaseDate} />
      </label>
      <label class="field">
        <span>Preis</span>
        <div class="input-group"><input class="input num" type="number" min="0" step="0.01" bind:value={n.price} /><span class="unit">{app.data.settings.currency}</span></div>
      </label>
      <label class="field span2">
        <span>Shop-Link</span>
        <input class="input" bind:value={n.shopUrl} placeholder="leer: Suche im Bambu-Shop" />
      </label>
      <label class="field span2">
        <span>Notizen</span>
        <textarea class="input" rows="2" bind:value={n.notes} placeholder="z. B. leicht verstopft gewesen, nur für PLA"></textarea>
      </label>
      {#if isNew}
        <label class="field">
          <span>Anzahl gleicher Düsen</span>
          <input class="input num" type="number" min="1" max="50" bind:value={count} />
        </label>
      {/if}
    </div>
  </form>

  <datalist id="mm-nozzle-d">{#each NOZZLE_DIAMETERS as d}<option value={d}></option>{/each}</datalist>
  <datalist id="mm-nozzle-mat">{#each NOZZLE_MATERIALS as m}<option value={m}></option>{/each}</datalist>
  <datalist id="mm-nozzle-fits">{#each fits as f}<option value={f}></option>{/each}</datalist>
  <datalist id="mm-nozzle-places">{#each places as p}<option value={p}></option>{/each}</datalist>
  <datalist id="mm-nozzle-brands"><option value="Bambu Lab"></option><option value="E3D"></option><option value="Micro Swiss"></option><option value="Phaetus"></option></datalist>

  {#snippet footer()}
    <button class="btn ghost" onclick={close}>Abbrechen</button>
    <button class="btn primary" type="submit" form="nozzle">{isNew ? (count > 1 ? `${count} anlegen` : 'Anlegen') : 'Speichern'}</button>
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
