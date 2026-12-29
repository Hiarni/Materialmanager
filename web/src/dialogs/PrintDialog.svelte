<script lang="ts">
  import { onDestroy, untrack } from 'svelte'
  import { app, slotName } from '../lib/state.svelte'
  import { call, on } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import type { FileEntry, ModelInfo, Spool, TrayState } from '../lib/types'
  import { duration, grams, fileStem, colorDistance, spoolTitle } from '../lib/util'
  import { byRest, leftoverFor, sameType, supportGap } from '../lib/match'
  import { installedNozzles, nozzleProblems } from '../lib/nozzlecheck'
  import { fileCost, overlapsQuiet } from '../lib/insights'
  import { money, stageLabel } from '../lib/util'
  import { canControl, isBambu, takesFile } from '../lib/printers'
  import TrayAssign from './TrayAssign.svelte'
  import { t, locale } from '../lib/i18n.svelte'

  const req = app.printDialog!
  let entry = $state<FileEntry | null>(null)
  let info = $state<ModelInfo | null>(null)
  let plateUrl = $state('')
  // Nur Drucker, die mit dieser Datei etwas anfangen können; gibt es keinen, bleiben alle zur Wahl (mit Hinweis)
  const takers = app.data.printers.filter((p) => takesFile(p, req.path))
  const able = takers.filter(canControl)
  const choice = able.length ? able : takers.length ? takers : app.data.printers
  let printerId = $state(req.printerId ?? choice.find((p) => app.printers[p.id]?.link === 'online')?.id ?? choice[0]?.id ?? '')
  let plate = $state(1)
  let slots = $state<(string | null)[]>([])
  let busy = $state(false)
  let progress = $state<number | null>(null)
  const s = app.data.settings
  let bedLeveling = $state(s.printBedLeveling)
  let flowCali = $state(s.printFlowCali)
  let vibrationCali = $state(s.printVibrationCali)
  let timelapse = $state(s.printTimelapse)

  // Später starten: Vorschlag ist die nächste volle Stunde
  let later = $state(false)
  const pad = (n: number) => String(n).padStart(2, '0')
  const localIso = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`
  const nextHour = () => {
    const d = new Date()
    d.setHours(d.getHours() + 1, 0, 0, 0)
    return localIso(d)
  }
  let at = $state(nextHour())
  const atDate = $derived(new Date(at))
  const atValid = $derived(!isNaN(atDate.getTime()) && atDate.getTime() > Date.now() - 60_000)
  const atText = $derived(atValid ? atDate.toLocaleString(locale(), { weekday: 'short', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '')

  const off = on('print.progress', (d: { id: string; percent: number }) => {
    if (d.id === printerId) progress = d.percent
  })
  onDestroy(off)

  call<{ entry: FileEntry; info: ModelInfo; plateUrl: string }>('files.details', { path: req.path }).then((d) => {
    entry = d.entry
    info = d.info
    plateUrl = d.plateUrl
    plate = (d.info.plates.find((p) => p.sliced) ?? d.info.plates[0])?.index ?? 1
  }).catch((e) => { readError = e?.message ?? String(e) })
  let readError = $state('')

  const printer = $derived(app.printers[printerId])
  const bambu = $derived(isBambu(app.data.printers.find((p) => p.id === printerId)))
  let assign = $state<TrayState | null>(null)
  const spotOf = (id: number) => (bambu ? undefined : printer?.external.find((x) => x.manual && x.trayId === id - 1))
  const trays = $derived<TrayState[]>(printer ? [...printer.ams.flatMap((a) => a.trays), ...printer.external].filter((t) => !t.empty) : [])
  const current = $derived(info?.plates.find((p) => p.index === plate))
  const needs = $derived(current?.filaments ?? [])
  // Filament-Index im Projekt (1-basiert) -> Zeile; Lücken für unbenutzte Filamente
  const maxIndex = $derived(Math.max(0, ...needs.map((f) => f.id), info?.filaments.length ?? 0))

  // Automatische Zuordnung: gleicher Typ, ähnlichste Farbe. Nur neu, wenn sich Platte oder Fächer wirklich ändern,
  // nicht bei jeder Statusmeldung des Druckers (sonst springt eine eigene Wahl jede Sekunde zurück)
  const traySig = $derived(trays.map((x) => `${x.slot}:${x.type}:${x.color}`).join('|'))
  $effect(() => {
    void traySig
    void needs
    void maxIndex
    untrack(autoMap)
  })
  // Von Hand gewählte Fächer bleiben, solange Drucker und Platte dieselben sind und sich dieses Fach nicht ändert
  let picked = new Map<number, string>()
  let pickedFor = ''
  const sigOf = (slot: string | null) => traySig.split('|').find((x) => slot && x.startsWith(slot + ':')) ?? ''
  function pick(i: number) {
    picked.set(i, sigOf(slots[i]))
  }
  function autoMap() {
    const key = `${printerId}|${plate}`
    if (key !== pickedFor) { picked.clear(); pickedFor = key }
    const used = new Set<string>()
    const next: (string | null)[] = Array(maxIndex).fill(null)
    // Welche Düse oder welcher Platz druckt, steht im G-Code fest: Filament 1 ist Platz 1
    if (!bambu) {
      slots = next.map((_, i) => (trays.some((x) => x.slot === `ext:${i}`) ? `ext:${i}` : null))
      return
    }
    for (const [i, sig] of picked) {
      if (sigOf(slots[i]) !== sig) { picked.delete(i); continue }
      next[i] = slots[i]
      if (slots[i]) used.add(slots[i]!)
    }
    for (const f of [...needs].sort((a, b) => b.grams - a.grams)) {
      if ((f.grams <= 0 && needs.length > 1) || picked.has(f.id - 1)) continue
      const best = trays
        .filter((t) => !used.has(t.slot))
        .map((t) => ({ t, d: (sameType(t.type, f.type) ? 0 : 1000) + supportGap(t.type, f.type) + colorDistance(t.color, f.color) }))
        .sort((a, b) => a.d - b.d || byRest(leftIn(a.t), leftIn(b.t), f.grams))[0]
      if (best && best.d < 1100) {
        next[f.id - 1] = best.t.slot
        used.add(best.t.slot)
      }
    }
    slots = next
  }

  /** Was im Fach noch da ist: laut Bestand, sonst laut AMS; unbekannt gilt als voll. */
  function leftIn(tray: TrayState): number {
    const sp = tray.spoolId ? app.spoolsById.get(tray.spoolId) : null
    if (sp) return sp.remaining
    return tray.remain >= 0 && tray.weight ? (tray.weight * tray.remain) / 100 : 1e6
  }

  /** Je Fach der Vorschlag, statt der eingelegten eine fast leere Spule aufzubrauchen. */
  const leftovers = $derived.by(() => {
    const out: { slot: string; spool: Spool; tray: TrayState | null; need: number; short: boolean }[] = []
    const inUse = new Set(slots.map((x) => trays.find((tr) => tr.slot === x)?.spoolId).filter(Boolean) as string[])
    for (const slot of new Set(needs.filter((f) => f.grams > 0).map((f) => slots[f.id - 1]))) {
      const cur = app.spoolsById.get(trays.find((x) => x.slot === slot)?.spoolId ?? '')
      if (!slot || !cur) continue
      const mine = needs.filter((f) => f.grams > 0 && slots[f.id - 1] === slot)
      const need = mine.reduce((a, f) => a + f.grams, 0)
      const spool = leftoverFor({ type: mine[0].type, color: mine[0].color, grams: need }, app.data.spools, cur, new Set([...inUse, ...out.map((o) => o.spool.id)]))
      if (spool) out.push({ slot, spool, tray: trays.find((x) => x.spoolId === spool.id) ?? null, need, short: cur.remaining < need })
    }
    return out
  })
  function useLeftover(o: { slot: string; tray: TrayState | null }) {
    slots.forEach((x, i) => {
      if (x !== o.slot || !o.tray) return
      slots[i] = o.tray.slot
      pick(i)
    })
  }

  function trayLabel(tray: TrayState) {
    const sp = tray.spoolId ? app.spoolsById.get(tray.spoolId) : null
    return `${slotName(tray.slot)}: ${tray.type}${sp ? ` – #${sp.number} ${t(sp.colorName)}` : tray.subBrand ? ` – ${tray.subBrand}` : ''}${tray.remain >= 0 ? ` (${tray.remain} %)` : ''}`
  }

  const nozzleIssues = $derived(
    s.nozzleCheck === 'off' || !info
      ? []
      : nozzleProblems(info, needs.filter((f) => f.grams > 0 || needs.length === 1).map((f) => f.type), installedNozzles(printer, app.data.nozzles)),
  )

  const cost = $derived(s.showFileCost && current ? fileCost(needs.filter((f) => f.grams > 0), current.printSec, app.data.spools, s) : null)

  const problems = $derived.by(() => {
    const p: string[] = []
    if (!printer) p.push(t('Kein Drucker gewählt.'))
    else if (!printer.caps.control) p.push(t('{name} wird nur mitgelesen, Starten geht so nicht. Umstellen unter „Drucker“ → „Verbindung“, oder den Druck in Bambu Studio starten: Er erscheint hier von selbst.', { name: printer.name }))
    else if (!takesFile(printer, req.path)) p.push(bambu ? t('{name} druckt nur geslicte 3MF-Dateien.', { name: printer.name }) : t('{name} druckt nur G-Code. Bitte im Slicer für diesen Drucker slicen und als G-Code speichern.', { name: printer.name }))
    else if (printer.link !== 'online') p.push(t('{name} ist nicht verbunden.', { name: printer.name }))
    else if (!later && !['IDLE', 'FINISH', 'FAILED'].includes(printer.stage)) p.push(t('{name} ist gerade beschäftigt ({stage}).', { name: printer.name, stage: stageLabel(printer.stage) }))
    p.push(...nozzleIssues)
    if (info?.error) p.push(t('Die Datei ist nicht lesbar: {error}', { error: info.error }))
    else if (info && !current?.sliced) p.push(t('Diese Platte ist nicht geslict.'))
    const checkedSlots = new Set<string>()
    for (const f of needs.filter((x) => x.grams > 0)) {
      const slot = slots[f.id - 1]
      if (!slot) p.push(bambu ? t('Filament {n} ({type}) hat kein Fach.', { n: f.id, type: f.type }) : t('Für Filament {n} ist keine Spule gewählt. Gedruckt wird trotzdem, gebucht erst nach Rückfrage.', { n: f.id }))
      else {
        const tray = trays.find((x) => x.slot === slot)
        if (tray && !sameType(tray.type, f.type)) p.push(t('Filament {n}: {type} im Projekt, aber {tray} im Fach.', { n: f.id, type: f.type, tray: tray.type }))
        // Reicht die Spule? Sonst ein Fach mit gleichem Material und ähnlicher Farbe als Ersatz nennen
        const sp = tray?.spoolId ? app.spoolsById.get(tray.spoolId) : null
        const left = sp ? sp.remaining : tray && tray.remain >= 0 && tray.weight ? (tray.weight * tray.remain) / 100 : null
        // Mehrere Filamente aus demselben Fach: zusammenzählen, einmal melden
        const need = needs.filter((x) => x.grams > 0 && slots[x.id - 1] === slot).reduce((a, x) => a + x.grams, 0)
        if (tray && left != null && left < need && !checkedSlots.has(slot)) {
          checkedSlots.add(slot)
          const backup = trays.find((x) => x.slot !== slot && !x.empty && x.amsId < 128 && tray.amsId < 128 && sameType(x.type, tray.type)
            && Math.min(...(x.colors.length ? x.colors : [x.color]).map((c) => colorDistance(c, tray.color))) < 40 && !slots.includes(x.slot))
          p.push(t('{slot}: noch {left}, gebraucht {need}.', { slot: slotName(slot), left: grams(left), need: grams(need) }) + (!bambu ? '' : ' ' + (backup ? t('Ersatz liegt in {slot}; dafür in Bambu Studio die AMS-Nachfüllung einschalten.', { slot: slotName(backup.slot) }) : t('Kein Ersatz mit gleicher Farbe im AMS.'))))
        }
      }
    }
    if (s.planWarnQuiet && s.quietHours && current?.printSec) {
      const start = later && atValid ? new Date(at) : new Date()
      const end = new Date(start.getTime() + current.printSec * 1000)
      if (overlapsQuiet(start, end, s.quietFrom, s.quietTo)) p.push(t('Der Druck läuft in die Ruhezeit ({from}–{to}), fertig etwa {end}.', { from: s.quietFrom, to: s.quietTo, end: end.toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' }) }))
    }
    return p
  })
  const blocking = $derived(
    !printer || !printer.caps.control || !takesFile(printer, req.path) || printer.link !== 'online' || !current?.sliced || (bambu && needs.some((f) => f.grams > 0 && !slots[f.id - 1]))
      || (s.nozzleCheck === 'block' && nozzleIssues.length > 0) || (later && !atValid),
  )

  async function schedule() {
    busy = true
    try {
      await app.saveSettings({ printBedLeveling: bedLeveling, printFlowCali: flowCali, printVibrationCali: vibrationCali, printTimelapse: timelapse })
      await call('schedule.add', {
        path: req.path, printerId, plate, slots: $state.snapshot(slots), bedLeveling, flowCali, vibrationCali: vibrationCali, timelapse,
        at: at.length === 16 ? at + ':00' : at,
      })
      app.toast(t('Geplant für {at} auf {printer}', { at: atText, printer: printer?.name }), 'ok')
      app.printDialog = null
    } catch (e) {
      app.error(e)
    } finally {
      busy = false
    }
  }

  async function start() {
    busy = true
    progress = 0
    try {
      await app.saveSettings({ printBedLeveling: bedLeveling, printFlowCali: flowCali, printVibrationCali: vibrationCali, printTimelapse: timelapse })
      await call('printer.print', { id: printerId, path: req.path, plate, slots: $state.snapshot(slots), bedLeveling, flowCali, vibrationCali, timelapse })
      app.toast(t('Druckauftrag an {printer} gesendet', { printer: printer?.name }), 'ok')
      app.printDialog = null
      app.printerTab = printerId
      app.go('printers')
    } catch (e) {
      app.error(e)
      progress = null
    } finally {
      busy = false
    }
  }
</script>

<Modal title={t('Drucken')} subtitle={entry ? fileStem(entry.name) : ''} width={720} onclose={() => !busy && (app.printDialog = null)}>
  {#if !info && readError}
    <div class="empty"><Icon name="alert" size={26} /><p>{t('Die Datei ist nicht lesbar: {error}', { error: readError })}</p></div>
  {:else if !info}
    <p class="muted">{t('Datei wird gelesen …')}</p>
  {:else}
    <div class="top">
      <div class="pv">
        {#if current?.thumb}<img src="{plateUrl}&n={plate}" alt="" />{:else}<Icon name="cube" size={40} />{/if}
      </div>
      <div class="grow col">
        <label class="field">
          <span>{t('Drucker||einer')}</span>
          <select class="input" bind:value={printerId}>
            {#each choice as p}
              <option value={p.id}>{p.name} ({app.printers[p.id]?.link === 'online' ? t('verbunden') : t('nicht verbunden')})</option>
            {/each}
          </select>
        </label>
        {#if info.plates.length > 1}
          <label class="field">
            <span>{t('Platte')}</span>
            <select class="input" bind:value={plate}>
              {#each info.plates as p}<option value={p.index} disabled={!p.sliced}>{t('Platte {n}', { n: p.index })}{p.name ? `: ${p.name}` : ''}{p.sliced ? ` (${duration(p.printSec)})` : ` (${t('nicht geslict')})`}</option>{/each}
            </select>
          </label>
        {/if}
        <div class="facts muted small num">
          <span><Icon name="clock" size={13} /> {duration(current?.printSec)}</span>
          <span><Icon name="weight" size={13} /> {grams(current?.grams, 1)}</span>
          {#if cost && cost.total > 0}<span title={t('Material {x}', { x: money(cost.material, s.currency) }) + (cost.energy ? t(', Strom {x}', { x: money(cost.energy, s.currency) }) : '')}><Icon name="coins" size={13} /> {cost.estimated || cost.unknown ? '≈ ' : ''}{money(cost.total, s.currency)}</span>{/if}
          {#if info.printerModel}<span><Icon name="printer" size={13} /> {info.printerModel}</span>{/if}
        </div>
      </div>
    </div>

    <h3 class="sub">{bambu ? t('Filament zuordnen') : t('Eingelegte Spule')}</h3>
    <ul class="map">
      {#each needs.filter((f) => f.grams > 0 || needs.length === 1) as f}
        {@const tray = trays.find((x) => x.slot === slots[f.id - 1])}
        <li>
          <span class="sw" style:background={f.color}></span>
          <span class="need"><strong>{f.type || t('Filament')}</strong><br /><span class="muted small num">{grams(f.grams, 1)}</span></span>
          <Icon name="right" size={16} class="faint" />
          <span class="sw" style:background={tray?.color ?? 'transparent'} class:none={!tray}></span>
          {#if !bambu}
            {@const spot = spotOf(f.id)}
            {@const sp = tray?.spoolId ? app.spoolsById.get(tray.spoolId) : null}
            <span class="grow spot">
              {#if sp}<strong>#{sp.number} {sp.colorName ? t(sp.colorName) : spoolTitle(sp)}</strong><br /><span class="muted small">{t('{what}, noch {left}', { what: [sp.brand, spoolTitle(sp)].filter(Boolean).join(' '), left: grams(sp.remaining) })}</span>
              {:else}<span class="muted">{spot ? t('Keine Spule gewählt') : t('Der Drucker hat dafür keinen Platz.')}</span>{/if}
            </span>
            {#if spot}<button class="btn sm" onclick={() => (assign = spot)}>{sp ? t('Andere Spule') : t('Spule wählen')}</button>{/if}
          {:else}
          <select class="input grow" bind:value={slots[f.id - 1]} onchange={() => pick(f.id - 1)}>
            <option value={null}>{t('Kein Fach')}</option>
            {#each trays as tr}<option value={tr.slot}>{trayLabel(tr)}</option>{/each}
          </select>
          {/if}
        </li>
      {:else}
        <li class="muted">{t('Keine Filamentangaben in der Datei.')}</li>
      {/each}
    </ul>
    {#if bambu && trays.length === 0 && printer?.link === 'online'}
      <p class="muted small">{t('Der Drucker meldet keine belegten Fächer.')}</p>
    {/if}

    {#each leftovers as o (o.slot)}
      <div class="left">
        <Icon name="spool" size={18} />
        <span class="grow">
          <strong>{o.short ? t('Diese Spule reicht noch') : t('Rest aufbrauchen')}: #{o.spool.number} {o.spool.colorName ? t(o.spool.colorName) : spoolTitle(o.spool)}</strong><br />
          <span class="muted small">{t('Noch {left}, gebraucht {need}.', { left: grams(o.spool.remaining), need: grams(o.need) })}
            {o.tray ? t('Steckt in {slot}.', { slot: slotName(o.tray.slot) }) : app.slotOf(o.spool.id) ? t('Steckt gerade in {slot}.', { slot: `${app.slotOf(o.spool.id)!.printer}, ${app.slotOf(o.spool.id)!.slot}` }) : o.spool.location ? t('Liegt in {place}, statt {slot} einlegen.', { place: o.spool.location, slot: slotName(o.slot) }) : t('Statt {slot} einlegen.', { slot: slotName(o.slot) })}</span>
        </span>
        {#if o.tray}<button class="btn sm" onclick={() => useLeftover(o)}>{t('Dieses Fach nehmen')}</button>{/if}
      </div>
    {/each}

    {#if bambu}
    <h3 class="sub">{t('Vor dem Druck')}</h3>
    <div class="grid2">
      <label class="check"><input type="checkbox" bind:checked={bedLeveling} /><span>{t('Druckbett vermessen')}</span></label>
      <label class="check"><input type="checkbox" bind:checked={flowCali} /><span>{t('Flussrate kalibrieren')}</span></label>
      <label class="check"><input type="checkbox" bind:checked={vibrationCali} /><span>{t('Vibrationen kompensieren')}</span></label>
      <label class="check"><input type="checkbox" bind:checked={timelapse} /><span>{t('Zeitraffer aufnehmen')}</span></label>
    </div>
    {/if}

    <div class="when" class:on={later}>
      <label class="check"><input type="checkbox" bind:checked={later} /><span><strong>{t('Später starten')}</strong></span></label>
      {#if later}
        <input class="input dt" type="datetime-local" bind:value={at} min={localIso(new Date())} />
        <span class="muted small">{atValid ? t('Startet {at}, sobald {printer} frei ist. Ist er 30 Minuten danach noch nicht frei, kommt ein Hinweis.', { at: atText, printer: printer?.name ?? t('der Drucker') }) : t('Bitte eine Zeit in der Zukunft wählen.')}</span>
      {/if}
    </div>

    {#if problems.length}
      <ul class="problems">
        {#each problems as p}<li><Icon name="alert" size={14} /> {p}</li>{/each}
      </ul>
    {/if}

    {#if progress != null}
      <div class="up">
        <span class="small muted">{t('Übertrage an den Drucker … {p} %', { p: Math.round(progress) })}</span>
        <div class="bar"><i style:width="{progress}%"></i></div>
      </div>
    {/if}
  {/if}

  {#snippet footer()}
    <span class="muted small">{later ? t('Die App muss zur Startzeit laufen (auch im Infobereich).') : bambu ? t('Die Datei wird per FTPS auf den Drucker geladen und dort gestartet.') : t('Die Datei wird auf den Drucker geladen und dort gestartet. Druckbett vorher frei machen.')}</span>
    <span class="grow"></span>
    <button class="btn ghost" disabled={busy} onclick={() => (app.printDialog = null)}>{t('Abbrechen')}</button>
    {#if later}
      <button class="btn primary" disabled={busy || blocking} onclick={schedule}><Icon name="clock" size={16} /> {t('Druck planen')}</button>
    {:else}
      <button class="btn primary" disabled={busy || blocking} onclick={start}><Icon name="print" size={16} /> {t('Druck starten')}</button>
    {/if}
  {/snippet}
</Modal>
{#if assign}<TrayAssign {printerId} tray={assign} onclose={() => (assign = null)} />{/if}

<style>
  .top {
    display: flex;
    gap: 18px;
  }
  .pv {
    width: 170px;
    height: 170px;
    flex: none;
    border-radius: var(--r-md);
    border: 1px solid var(--line);
    background: var(--bg-2);
    display: grid;
    place-items: center;
    color: var(--faint);
    overflow: hidden;
  }
  .pv img {
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  .col {
    display: flex;
    flex-direction: column;
    gap: 12px;
  }
  .facts {
    display: flex;
    gap: 14px;
    flex-wrap: wrap;
  }
  .facts span {
    display: inline-flex;
    align-items: center;
    gap: 5px;
  }
  .sub {
    margin: 20px 0 10px;
  }
  .map {
    list-style: none;
    padding: 0;
    margin: 0;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .map li {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .sw {
    width: 26px;
    height: 26px;
    border-radius: 50%;
    flex: none;
    box-shadow: inset 0 0 0 1px rgb(127 127 127 / 0.4);
  }
  .sw.none {
    border: 1.5px dashed var(--line-2);
    box-shadow: none;
  }
  .left {
    display: flex;
    align-items: center;
    gap: 12px;
    margin-top: 10px;
    padding: 10px 12px;
    border-radius: var(--r-sm);
    border: 1px solid color-mix(in oklab, var(--ok) 35%, var(--line));
    background: color-mix(in oklab, var(--ok) 7%, transparent);
  }
  .spot {
    line-height: 1.3;
  }
  .left .btn {
    flex: none;
  }
  .need {
    width: 110px;
    flex: none;
    line-height: 1.25;
  }
  .problems {
    list-style: none;
    margin: 16px 0 0;
    padding: 10px 12px;
    border-radius: var(--r-sm);
    background: color-mix(in oklab, var(--warn) 8%, var(--panel));
    color: var(--warn);
    display: flex;
    flex-direction: column;
    gap: 4px;
    font-size: 13px;
  }
  .problems li {
    display: flex;
    gap: 7px;
    align-items: center;
  }
  .when {
    margin-top: 14px;
    padding: 10px 12px;
    border-radius: var(--r-sm);
    border: 1px solid var(--line);
    display: flex;
    align-items: center;
    gap: 12px;
    flex-wrap: wrap;
    transition: border-color 0.12s, background 0.12s;
  }
  .when.on {
    border-color: color-mix(in oklab, var(--accent) 50%, var(--line));
    background: color-mix(in oklab, var(--accent) 6%, transparent);
  }
  .when .dt {
    width: auto;
  }
  .when .small {
    flex-basis: 100%;
  }
  .up {
    margin-top: 16px;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
</style>
