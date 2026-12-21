<script lang="ts">
  import { app, slotName } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import type { TrayState } from '../lib/types'
  import { grams, pct, spoolTitle, colorDistance, colorName } from '../lib/util'
  import { sameType } from '../lib/match'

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
</style>
