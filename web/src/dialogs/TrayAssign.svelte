<script lang="ts">
  import { app, brandWeight, slotName } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import type { TrayState } from '../lib/types'
  import { grams, pct, spoolTitle, colorDistance, colorName } from '../lib/util'
  import { sameType } from '../lib/match'
  import { nozzleOf, savedK } from '../lib/insights'
  import { date } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  let { printerId, tray, onclose }: { printerId: string; tray: TrayState; onclose: () => void } = $props()

  let query = $state('')
  // Nur mitlesen: ans Fach lässt sich nichts senden
  const control = $derived(app.printers[printerId]?.caps.control !== false)
  let push = $state(!tray.rfid && !tray.manual)
  let chosen = $state<string | null>(tray.spoolId)

  const list = $derived.by(() => {
    const words = query.toLowerCase().split(/\s+/).filter(Boolean)
    return app.data.spools
      .filter((s) => s.status === 'active')
      .filter((s) => !words.length || words.every((w) => `#${s.number} ${s.brand} ${s.material} ${s.variant} ${s.colorName} ${t(s.colorName)}`.toLowerCase().includes(w)))
      .map((s) => ({ s, score: (tray.empty ? 0 : (sameType(s.material, tray.type) ? 0 : 500) + colorDistance(s.colors[0], tray.color || '#888888')) }))
      .sort((a, b) => a.score - b.score)
      .map((x) => x.s)
  })

  // ---- K-Wert (Druckausgleich)
  const printer = $derived(app.printers[printerId])
  const nozzle = $derived(nozzleOf(printer, tray.extruder))
  const chosenSpool = $derived(chosen ? app.spoolsById.get(chosen) ?? null : null)
  const stored = $derived(savedK(chosenSpool, printerId, nozzle, tray.extruder))
  // Fach laufend aus dem Druckerstatus, damit nach „Ins Fach senden“ der neue Wert erscheint
  const live = $derived([...(printer?.ams.flatMap((a) => a.trays) ?? []), ...(printer?.external ?? [])].find((x) => x.slot === tray.slot) ?? tray)
  const trayK = $derived(live.k != null && live.k > 0 ? live.k : null)
  const isDefault = $derived(live.caliIdx == null || live.caliIdx < 0)
  const linked = $derived(!!chosen && chosen === tray.spoolId)
  const kModeText = $derived(
    !control ? t('Dieser Drucker wird nur mitgelesen, der K-Wert im Fach bleibt, wie er ist.')
    : app.data.settings.kMode === 'off' ? t('Beim Übernehmen wird kein K-Wert gesetzt (unter Einstellungen → Druck und Verbrauch ausgeschaltet).')
    : !stored ? t('Ohne gespeicherten Wert bleibt der K-Wert im Fach, wie er ist.')
    : app.data.settings.kMode === 'select' && stored.caliIdx != null ? t('Beim Übernehmen wählt die App das Kalibrierprofil {n} im Drucker.', { n: stored.caliIdx })
    : t('Beim Übernehmen schreibt die App den gespeicherten Wert direkt ins Fach.'),
  )

  async function learnK() {
    const k = await app.run<number>('printer.learnK', { id: printerId, slot: tray.slot })
    if (k != null) app.toast(t('K {k} an der Spule gespeichert', { k: k.toFixed(3) }), 'ok')
  }

  async function applyK() {
    await app.run('printer.applyK', { id: printerId, slot: tray.slot }, t('K-Wert ans Fach gesendet'))
  }

  // In ein leeres Fach geht die Zuordnung nur zusammen mit dem Senden
  const blocked = $derived(!control && tray.empty && !tray.manual && !!chosen)
  async function save() {
    if (blocked) return
    const r = await app.run('printer.linkTray', { id: printerId, slot: tray.slot, spoolId: chosen, push: control && push && !!chosen }, chosen ? t('Spule zugeordnet') : t('Zuordnung entfernt'))
    if (r !== undefined) onclose()
  }

  // Ist die zugeordnete Spule wirklich die mit diesem Chip? Von Hand zugeordnet kann es noch die vorige sein
  const known = $derived(!!tray.uuid && app.spoolsById.get(tray.spoolId ?? '')?.rfidUuid?.toLowerCase() === tray.uuid.toLowerCase())

  function createFromTray() {
    // Ohne Angabe (oder 0 bei Fremdspulen) die Standard-Nettomenge, für Netto und Rest gleich
    const net = tray.weight || app.data.settings.defaultNetWeight
    app.newSpool({
      brand: tray.rfid ? 'Bambu Lab' : '',
      material: tray.type || 'PLA',
      variant: tray.subBrand.replace(tray.type, '').trim(),
      colors: tray.colors.length ? tray.colors : [tray.color || '#FFFFFF'],
      colorName: colorName(tray.color || '#FFFFFF'),
      netWeight: net,
      remaining: tray.remain >= 0 ? Math.round((net * tray.remain) / 100) : net,
      spoolWeight: (tray.rfid ? brandWeight('Bambu Lab') : null) ?? app.data.settings.defaultSpoolWeight,
      nozzleMin: tray.nozzleMin,
      nozzleMax: tray.nozzleMax,
      rfidUuid: tray.uuid,
      trayInfoIdx: tray.infoIdx,
      location: 'AMS',
    }, { printerId, slot: tray.slot })
    onclose()   // zuletzt: danach gibt es das Fach hier nicht mehr
  }
</script>

<Modal title={t('Spule für {slot}', { slot: slotName(tray.slot) })} subtitle={tray.manual ? t('Der Drucker meldet nicht, was eingelegt ist. Die Zuordnung gilt, bis du sie änderst.') : tray.empty ? t('Das Fach ist leer.') : t('Im Fach: {type}', { type: `${tray.type}${tray.subBrand ? ', ' + tray.subBrand : ''}${tray.rfid ? ` (${t('Bambu-RFID')})` : ''}` })} width={560} {onclose}>
  <div class="search" style="margin-bottom:10px">
    <Icon name="search" size={16} />
    <input class="input" placeholder={t('Spule suchen')} bind:value={query} style="width:100%" />
  </div>
  <div class="list">
    <button class="opt" class:on={chosen === null} onclick={() => (chosen = null)}>
      <span class="none"><Icon name="unlink" size={18} /></span>
      <span class="grow">{t('Keine Spule zuordnen')}</span>
    </button>
    {#each list as s (s.id)}
      <button class="opt" class:on={chosen === s.id} onclick={() => (chosen = s.id)} ondblclick={save}>
        <SpoolGraphic colors={s.colors} pct={pct(s)} size={38} variant={s.variant} />
        <span class="grow">
          <strong>#{s.number} {t(s.colorName)}</strong><br />
          <span class="muted small">{[s.brand, spoolTitle(s)].filter(Boolean).join(' ')}, {grams(s.remaining)}</span>
        </span>
        {#if app.slotOf(s.id)}<span class="badge">{app.slotOf(s.id)?.slot}</span>{/if}
      </button>
    {/each}
  </div>
  {#if !tray.manual && !tray.empty && (trayK != null || stored)}
    <div class="kbox">
      <div class="kcol">
        <span class="muted small">{t('Im Fach (Drucker)')}</span>
        <strong class="num">{trayK != null ? trayK.toFixed(3) : '–'}</strong>
        <span class="faint small">{trayK == null ? t('nicht gemeldet') : isDefault ? t('Standardwert') : t('Profil {n}', { n: live.caliIdx })}</span>
      </div>
      <div class="kcol">
        <span class="muted small">{t('An der Spule, Düse {d} mm', { d: nozzle })}</span>
        <strong class="num">{stored ? stored.k.toFixed(3) : '–'}</strong>
        <span class="faint small">{stored ? `${stored.source === 'manual' ? t('von Hand') : t('vom Drucker gelernt')}, ${date(stored.at)}` : chosenSpool ? t('noch keiner gespeichert') : t('keine Spule gewählt')}</span>
      </div>
      <div class="kact">
        {#if linked && trayK != null}<button class="btn sm" onclick={learnK} title={t('Den Wert aus dem Fach an der Spule speichern')}>{t('An Spule merken')}</button>{/if}
        {#if linked && stored && control}<button class="btn sm" onclick={applyK} title={t('Den gespeicherten Wert jetzt ins Fach senden')}>{t('Ins Fach senden')}</button>{/if}
      </div>
      <p class="faint small kfoot">{kModeText}</p>
    </div>
  {/if}
  {#if tray.manual}
    <!-- nichts zu senden -->
  {:else if !control && !tray.rfid}
    <p class="faint small pushc">{tray.empty ? t('Bitte die Spule zuerst einlegen und am Drucker angeben, was es ist. Das Programm liest hier nur mit.') : t('Die Zuordnung gilt nur hier. Was im Fach liegt, gibst du am Drucker an, das Programm liest nur mit.')}</p>
  {:else if !tray.rfid && !tray.empty}
    <label class="check pushc"><input type="checkbox" bind:checked={push} /><span>{t('Material, Farbe und Temperatur ans AMS senden, damit der Drucker das Fach richtig kennt')}</span></label>
  {:else if !tray.rfid && tray.empty}
    <label class="check pushc"><input type="checkbox" bind:checked={push} /><span>{t('Angaben ans AMS senden')}</span></label>
  {/if}
  {#snippet footer()}
    <!-- Eine über ihren Chip erkannte Spule gibt es schon: die Zuordnung spränge zu ihr zurück -->
    {#if !tray.manual && !tray.empty && !known}<button class="btn ghost" onclick={createFromTray}><Icon name="plus" size={16} /> {t('Als neue Spule anlegen')}</button>{/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={onclose}>{t('Abbrechen')}</button>
    <button class="btn primary" disabled={blocked} onclick={save}>{t('Übernehmen')}</button>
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
