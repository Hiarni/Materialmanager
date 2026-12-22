<script lang="ts">
  import { app, slotName } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import type { TrayState } from '../lib/types'
  import { grams, pct, spoolTitle, colorDistance, colorName } from '../lib/util'
  import { sameType } from '../lib/match'
  import { nozzleOf, savedK } from '../lib/insights'
  import { date } from '../lib/util'

  let { printerId, tray, onclose }: { printerId: string; tray: TrayState; onclose: () => void } = $props()

  let query = $state('')
  let push = $state(!tray.rfid)
  let chosen = $state<string | null>(tray.spoolId)

  const list = $derived.by(() => {
    const words = query.toLowerCase().split(/\s+/).filter(Boolean)
    return app.data.spools
      .filter((s) => s.status === 'active')
      .filter((s) => !words.length || words.every((w) => `#${s.number} ${s.brand} ${s.material} ${s.variant} ${s.colorName}`.toLowerCase().includes(w)))
      .map((s) => ({ s, score: (tray.empty ? 0 : (sameType(s.material, tray.type) ? 0 : 500) + colorDistance(s.colors[0], tray.color || '#888888')) }))
      .sort((a, b) => a.score - b.score)
      .map((x) => x.s)
  })

  // ---- K-Wert (Druckausgleich)
  const printer = $derived(app.printers[printerId])
  const nozzle = $derived(nozzleOf(printer))
  const chosenSpool = $derived(chosen ? app.spoolsById.get(chosen) ?? null : null)
  const stored = $derived(savedK(chosenSpool, printerId, nozzle))
  const trayK = $derived(tray.k != null && tray.k > 0 ? tray.k : null)
  const isDefault = $derived(tray.caliIdx == null || tray.caliIdx < 0)
  const linked = $derived(!!chosen && chosen === tray.spoolId)
  const kModeText = $derived(
    app.data.settings.kMode === 'off' ? 'Beim Übernehmen wird kein K-Wert gesetzt (unter Einstellungen → Druck und Verbrauch ausgeschaltet).'
    : !stored ? 'Ohne gespeicherten Wert bleibt der K-Wert im Fach, wie er ist.'
    : app.data.settings.kMode === 'select' && stored.caliIdx != null ? `Beim Übernehmen wählt die App das Kalibrierprofil ${stored.caliIdx} im Drucker.`
    : 'Beim Übernehmen schreibt die App den gespeicherten Wert direkt ins Fach.',
  )

  async function learnK() {
    const k = await app.run<number>('printer.learnK', { id: printerId, slot: tray.slot })
    if (k != null) app.toast(`K ${k.toFixed(3)} an der Spule gespeichert`, 'ok')
  }

  async function applyK() {
    await app.run('printer.applyK', { id: printerId, slot: tray.slot }, 'K-Wert ans Fach gesendet')
  }

  async function save() {
    await app.run('printer.linkTray', { id: printerId, slot: tray.slot, spoolId: chosen, push: push && !!chosen }, chosen ? 'Spule zugeordnet' : 'Zuordnung entfernt')
    onclose()
  }

  function createFromTray() {
    onclose()
    app.newSpool({
      brand: tray.rfid ? 'Bambu Lab' : '',
      material: tray.type || 'PLA',
      variant: tray.subBrand.replace(tray.type, '').trim(),
      colors: tray.colors.length ? tray.colors : [tray.color || '#FFFFFF'],
      colorName: colorName(tray.color || '#FFFFFF'),
      netWeight: tray.weight ?? app.data.settings.defaultNetWeight,
      remaining: tray.remain >= 0 ? Math.round(((tray.weight ?? 1000) * tray.remain) / 100) : (tray.weight ?? 1000),
      nozzleMin: tray.nozzleMin,
      nozzleMax: tray.nozzleMax,
      rfidUuid: tray.uuid,
      trayInfoIdx: tray.infoIdx,
      location: 'AMS',
    })
  }
</script>

<Modal title="Spule für {slotName(tray.slot)}" subtitle={tray.empty ? 'Das Fach ist leer.' : `Im Fach: ${tray.type}${tray.subBrand ? ', ' + tray.subBrand : ''}${tray.rfid ? ' (Bambu-RFID)' : ''}`} width={560} {onclose}>
  <div class="search" style="margin-bottom:10px">
    <Icon name="search" size={16} />
    <input class="input" placeholder="Spule suchen" bind:value={query} style="width:100%" />
  </div>
  <div class="list">
    <button class="opt" class:on={chosen === null} onclick={() => (chosen = null)}>
      <span class="none"><Icon name="unlink" size={18} /></span>
      <span class="grow">Keine Spule zuordnen</span>
    </button>
    {#each list as s (s.id)}
      <button class="opt" class:on={chosen === s.id} onclick={() => (chosen = s.id)} ondblclick={save}>
        <SpoolGraphic colors={s.colors} pct={pct(s)} size={38} variant={s.variant} />
        <span class="grow">
          <strong>#{s.number} {s.colorName}</strong><br />
          <span class="muted small">{[s.brand, spoolTitle(s)].filter(Boolean).join(' ')}, {grams(s.remaining)}</span>
        </span>
        {#if app.slotOf(s.id)}<span class="badge">{app.slotOf(s.id)?.slot}</span>{/if}
      </button>
    {/each}
  </div>
  {#if !tray.empty && (trayK != null || stored)}
    <div class="kbox">
      <div class="kcol">
        <span class="muted small">Im Fach (Drucker)</span>
        <strong class="num">{trayK != null ? trayK.toFixed(3) : '–'}</strong>
        <span class="faint small">{trayK == null ? 'nicht gemeldet' : isDefault ? 'Standardwert' : `Profil ${tray.caliIdx}`}</span>
      </div>
      <div class="kcol">
        <span class="muted small">An der Spule, Düse {nozzle} mm</span>
        <strong class="num">{stored ? stored.k.toFixed(3) : '–'}</strong>
        <span class="faint small">{stored ? `${stored.source === 'manual' ? 'von Hand' : 'vom Drucker gelernt'}, ${date(stored.at)}` : chosenSpool ? 'noch keiner gespeichert' : 'keine Spule gewählt'}</span>
      </div>
      <div class="kact">
        {#if linked && trayK != null}<button class="btn sm" onclick={learnK} title="Den Wert aus dem Fach an der Spule speichern">An Spule merken</button>{/if}
        {#if linked && stored}<button class="btn sm" onclick={applyK} title="Den gespeicherten Wert jetzt ins Fach senden">Ins Fach senden</button>{/if}
      </div>
      <p class="faint small kfoot">{kModeText}</p>
    </div>
  {/if}
  {#if !tray.rfid && !tray.empty}
    <label class="check pushc"><input type="checkbox" bind:checked={push} /><span>Material, Farbe und Temperatur ans AMS senden, damit der Drucker das Fach richtig kennt</span></label>
  {:else if !tray.rfid && tray.empty}
    <label class="check pushc"><input type="checkbox" bind:checked={push} /><span>Angaben ans AMS senden</span></label>
  {/if}
  {#snippet footer()}
    {#if !tray.empty}<button class="btn ghost" onclick={createFromTray}><Icon name="plus" size={16} /> Als neue Spule anlegen</button>{/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={onclose}>Abbrechen</button>
    <button class="btn primary" onclick={save}>Übernehmen</button>
  {/snippet}
</Modal>

<style>
  .list {
    display: flex;
    flex-direction: column;
    gap: 3px;
    max-height: 360px;
    overflow: auto;
  }
  .opt {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 7px 10px;
    border: 1px solid transparent;
    border-radius: var(--r-sm);
    background: none;
    cursor: pointer;
    text-align: left;
  }
  .opt:hover {
    background: var(--hover);
  }
  .opt.on {
    border-color: var(--accent);
    background: var(--accent-soft);
  }
  .none {
    width: 38px;
    height: 38px;
    display: grid;
    place-items: center;
    color: var(--muted);
  }
  .pushc {
    margin-top: 14px;
    font-size: 13px;
  }
  .kbox {
    display: grid;
    grid-template-columns: 1fr 1fr auto;
    gap: 4px 18px;
    align-items: center;
    margin-top: 14px;
    padding: 12px 14px;
    border: 1px solid var(--line);
    border-radius: var(--r-sm);
    background: var(--panel-2, var(--hover));
  }
  .kcol {
    display: flex;
    flex-direction: column;
    gap: 1px;
  }
  .kcol strong {
    font-size: 18px;
  }
  .kact {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .kfoot {
    grid-column: 1 / -1;
    margin: 6px 0 0;
  }
</style>
