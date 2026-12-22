<script lang="ts">
  import { onDestroy } from 'svelte'
  import { app, slotName } from '../lib/state.svelte'
  import { call, on } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import type { FileEntry, ModelInfo, TrayState } from '../lib/types'
  import { duration, grams, fileStem, colorDistance } from '../lib/util'
  import { sameType } from '../lib/match'
  import { installedNozzles, nozzleProblems } from '../lib/nozzlecheck'
  import { fileCost, overlapsQuiet } from '../lib/insights'
  import { money } from '../lib/util'

  const req = app.printDialog!
  let entry = $state<FileEntry | null>(null)
  let info = $state<ModelInfo | null>(null)
  let plateUrl = $state('')
  let printerId = $state(req.printerId ?? app.printerList.find((p) => p.link === 'online')?.id ?? app.data.printers[0]?.id ?? '')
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
  const atText = $derived(atValid ? atDate.toLocaleString('de-AT', { weekday: 'short', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '')

  const off = on('print.progress', (d: { id: string; percent: number }) => {
    if (d.id === printerId) progress = d.percent
  })
  onDestroy(off)

  call<{ entry: FileEntry; info: ModelInfo; plateUrl: string }>('files.details', { path: req.path }).then((d) => {
    entry = d.entry
    info = d.info
    plateUrl = d.plateUrl
    plate = (d.info.plates.find((p) => p.sliced) ?? d.info.plates[0])?.index ?? 1
  }).catch((e) => app.error(e))

  const printer = $derived(app.printers[printerId])
  const trays = $derived<TrayState[]>(printer ? [...printer.ams.flatMap((a) => a.trays), ...printer.external].filter((t) => !t.empty) : [])
  const current = $derived(info?.plates.find((p) => p.index === plate))
  const needs = $derived(current?.filaments ?? [])
  // Filament-Index im Projekt (1-basiert) -> Zeile; Lücken für unbenutzte Filamente
  const maxIndex = $derived(Math.max(0, ...needs.map((f) => f.id), info?.filaments.length ?? 0))

  // Automatische Zuordnung: gleicher Typ, ähnlichste Farbe
  $effect(() => {
    const used = new Set<string>()
    const next: (string | null)[] = Array(maxIndex).fill(null)
    for (const f of [...needs].sort((a, b) => b.grams - a.grams)) {
      if (f.grams <= 0 && needs.length > 1) continue
      const best = trays
        .filter((t) => !used.has(t.slot))
        .map((t) => ({ t, d: (sameType(t.type, f.type) ? 0 : 1000) + colorDistance(t.color, f.color) }))
        .sort((a, b) => a.d - b.d)[0]
      if (best && best.d < 1100) {
        next[f.id - 1] = best.t.slot
        used.add(best.t.slot)
      }
    }
    slots = next
  })

  function trayLabel(t: TrayState) {
    const sp = t.spoolId ? app.spoolsById.get(t.spoolId) : null
    return `${slotName(t.slot)}: ${t.type}${sp ? ` – #${sp.number} ${sp.colorName}` : t.subBrand ? ` – ${t.subBrand}` : ''}${t.remain >= 0 ? ` (${t.remain} %)` : ''}`
  }

  const nozzleIssues = $derived(
    s.nozzleCheck === 'off' || !info
      ? []
      : nozzleProblems(info, needs.filter((f) => f.grams > 0 || needs.length === 1).map((f) => f.type), installedNozzles(printer, app.data.nozzles)),
  )

  const cost = $derived(s.showFileCost && current ? fileCost(needs.filter((f) => f.grams > 0), current.printSec, app.data.spools, s) : null)

  const problems = $derived.by(() => {
    const p: string[] = []
    if (!printer) p.push('Kein Drucker gewählt.')
    else if (printer.link !== 'online') p.push(`${printer.name} ist nicht verbunden.`)
    else if (!later && !['IDLE', 'FINISH', 'FAILED'].includes(printer.stage)) p.push(`${printer.name} ist gerade beschäftigt (${printer.stage}).`)
    p.push(...nozzleIssues)
    if (info && !current?.sliced) p.push('Diese Platte ist nicht geslict.')
    for (const f of needs.filter((x) => x.grams > 0)) {
      const slot = slots[f.id - 1]
      if (!slot) p.push(`Filament ${f.id} (${f.type}) hat kein Fach.`)
      else {
        const t = trays.find((x) => x.slot === slot)
        if (t && !sameType(t.type, f.type)) p.push(`Filament ${f.id}: ${f.type} im Projekt, aber ${t.type} im Fach.`)
        // Reicht die Spule? Sonst ein Fach mit gleichem Material und ähnlicher Farbe als Ersatz nennen
        const sp = t?.spoolId ? app.spoolsById.get(t.spoolId) : null
        const left = sp ? sp.remaining : t && t.remain >= 0 && t.weight ? (t.weight * t.remain) / 100 : null
        if (t && left != null && left < f.grams) {
          const backup = trays.find((x) => x.slot !== slot && !x.empty && x.amsId < 128 && t.amsId < 128 && sameType(x.type, t.type)
            && Math.min(...(x.colors.length ? x.colors : [x.color]).map((c) => colorDistance(c, t.color))) < 40 && !slots.includes(x.slot))
          p.push(`${slotName(slot)}: noch ${grams(left)}, gebraucht ${grams(f.grams)}.` + (backup ? ` Ersatz liegt in ${slotName(backup.slot)}; dafür in Bambu Studio die AMS-Nachfüllung einschalten.` : ' Kein Ersatz mit gleicher Farbe im AMS.'))
        }
      }
    }
    if (s.planWarnQuiet && s.quietHours && current?.printSec) {
      const start = later && atValid ? new Date(at) : new Date()
      const end = new Date(start.getTime() + current.printSec * 1000)
      if (overlapsQuiet(start, end, s.quietFrom, s.quietTo)) p.push(`Der Druck läuft in die Ruhezeit (${s.quietFrom}–${s.quietTo}), fertig etwa ${end.toLocaleTimeString('de-AT', { hour: '2-digit', minute: '2-digit' })}.`)
    }
    return p
  })
  const blocking = $derived(
    !printer || printer.link !== 'online' || !current?.sliced || needs.some((f) => f.grams > 0 && !slots[f.id - 1])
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
      app.toast(`Geplant für ${atText} auf ${printer?.name}`, 'ok')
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
      app.toast(`Druckauftrag an ${printer?.name} gesendet`, 'ok')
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

<Modal title="Drucken" subtitle={entry ? fileStem(entry.name) : ''} width={720} onclose={() => !busy && (app.printDialog = null)}>
  {#if !info}
    <p class="muted">Datei wird gelesen …</p>
  {:else}
    <div class="top">
      <div class="pv">
        {#if current?.thumb}<img src="{plateUrl}&n={plate}" alt="" />{:else}<Icon name="cube" size={40} />{/if}
      </div>
      <div class="grow col">
        <label class="field">
          <span>Drucker</span>
          <select class="input" bind:value={printerId}>
            {#each app.data.printers as p}
              <option value={p.id}>{p.name} ({app.printers[p.id]?.link === 'online' ? 'verbunden' : 'nicht verbunden'})</option>
            {/each}
          </select>
        </label>
        {#if info.plates.length > 1}
          <label class="field">
            <span>Platte</span>
            <select class="input" bind:value={plate}>
              {#each info.plates as p}<option value={p.index} disabled={!p.sliced}>Platte {p.index}{p.name ? `: ${p.name}` : ''}{p.sliced ? ` (${duration(p.printSec)})` : ' (nicht geslict)'}</option>{/each}
            </select>
          </label>
        {/if}
        <div class="facts muted small num">
          <span><Icon name="clock" size={13} /> {duration(current?.printSec)}</span>
          <span><Icon name="weight" size={13} /> {grams(current?.grams, 1)}</span>
          {#if cost && cost.total > 0}<span title="Material {money(cost.material, s.currency)}{cost.energy ? `, Strom ${money(cost.energy, s.currency)}` : ''}"><Icon name="coins" size={13} /> {cost.estimated || cost.unknown ? '≈ ' : ''}{money(cost.total, s.currency)}</span>{/if}
          {#if info.printerModel}<span><Icon name="printer" size={13} /> {info.printerModel}</span>{/if}
        </div>
      </div>
    </div>

    <h3 class="sub">Filament zuordnen</h3>
    <ul class="map">
      {#each needs.filter((f) => f.grams > 0 || needs.length === 1) as f}
        {@const t = trays.find((x) => x.slot === slots[f.id - 1])}
        <li>
          <span class="sw" style:background={f.color}></span>
          <span class="need"><strong>{f.type}</strong><br /><span class="muted small num">{grams(f.grams, 1)}</span></span>
          <Icon name="right" size={16} class="faint" />
          <span class="sw" style:background={t?.color ?? 'transparent'} class:none={!t}></span>
          <select class="input grow" bind:value={slots[f.id - 1]}>
            <option value={null}>Kein Fach</option>
            {#each trays as tr}<option value={tr.slot}>{trayLabel(tr)}</option>{/each}
          </select>
        </li>
      {:else}
        <li class="muted">Keine Filamentangaben in der Datei.</li>
      {/each}
    </ul>
    {#if trays.length === 0 && printer?.link === 'online'}
      <p class="muted small">Der Drucker meldet keine belegten Fächer.</p>
    {/if}

    <h3 class="sub">Vor dem Druck</h3>
    <div class="grid2">
      <label class="check"><input type="checkbox" bind:checked={bedLeveling} /><span>Druckbett vermessen</span></label>
      <label class="check"><input type="checkbox" bind:checked={flowCali} /><span>Flussrate kalibrieren</span></label>
      <label class="check"><input type="checkbox" bind:checked={vibrationCali} /><span>Vibrationen kompensieren</span></label>
      <label class="check"><input type="checkbox" bind:checked={timelapse} /><span>Zeitraffer aufnehmen</span></label>
    </div>

    <div class="when" class:on={later}>
      <label class="check"><input type="checkbox" bind:checked={later} /><span><strong>Später starten</strong></span></label>
      {#if later}
        <input class="input dt" type="datetime-local" bind:value={at} min={localIso(new Date())} />
        <span class="muted small">{atValid ? `Startet ${atText}, sobald ${printer?.name ?? 'der Drucker'} frei ist. Ist er 30 Minuten danach noch nicht frei, kommt ein Hinweis.` : 'Bitte eine Zeit in der Zukunft wählen.'}</span>
      {/if}
    </div>

    {#if problems.length}
      <ul class="problems">
        {#each problems as p}<li><Icon name="alert" size={14} /> {p}</li>{/each}
      </ul>
    {/if}

    {#if progress != null}
      <div class="up">
        <span class="small muted">Übertrage an den Drucker … {Math.round(progress)} %</span>
        <div class="bar"><i style:width="{progress}%"></i></div>
      </div>
    {/if}
  {/if}

  {#snippet footer()}
    <span class="muted small">{later ? 'Die App muss zur Startzeit laufen (auch im Infobereich).' : 'Die Datei wird per FTPS auf den Drucker geladen und dort gestartet.'}</span>
    <span class="grow"></span>
    <button class="btn ghost" disabled={busy} onclick={() => (app.printDialog = null)}>Abbrechen</button>
    {#if later}
      <button class="btn primary" disabled={busy || blocking} onclick={schedule}><Icon name="clock" size={16} /> Druck planen</button>
    {:else}
      <button class="btn primary" disabled={busy || blocking} onclick={start}><Icon name="print" size={16} /> Druck starten</button>
    {/if}
  {/snippet}
</Modal>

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
