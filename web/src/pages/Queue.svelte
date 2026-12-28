<script lang="ts">
  import { untrack } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call, callWithFiles } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import FileThumb from '../lib/components/FileThumb.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import FileDrawer from '../dialogs/FileDrawer.svelte'
  import MovePicker from '../dialogs/MovePicker.svelte'
  import type { FileEntry, FilamentUse, ScheduledPrint } from '../lib/types'
  import { matchStock, shortages } from '../lib/match'
  import { duration, shortDuration, grams, money } from '../lib/util'
  import { mm } from '../lib/nozzles'
  import { averagePrices, checkSlots, fileCost, planQueue, inQuiet, plateOf, fileSec, fileGrams } from '../lib/insights'
  import { fewerSwaps, planSwaps, reorder, type SwapItem } from '../lib/swaps'
  import { slotName } from '../lib/state.svelte'
  import { canPrint, startPrint, fileMenu, picker, displayName, reportDuplicates } from '../lib/fileActions.svelte'
  import { installedNozzles, nozzleProblems } from '../lib/nozzlecheck'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import FolderBar from '../lib/components/FolderBar.svelte'
  import { t, tn, locale } from '../lib/i18n.svelte'

  let items = $state<FileEntry[]>([])
  let loaded = $state(false)
  let dragIdx = $state<number | null>(null)
  let overIdx = $state<number | null>(null)
  let dropping = $state(false)
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)

  // Späte Antworten verwerfen: eine ältere Liste machte sonst ein eben gezogenes Umsortieren rückgängig
  let loadSeq = 0
  async function load() {
    const my = ++loadSeq
    try {
      const list = await call<FileEntry[]>('queue.list')
      if (my === loadSeq) items = list
    } catch (e) {
      app.error(e)
    } finally {
      loaded = true
    }
  }

  // Auch das Programm selbst sortiert um (Fehldruck wieder nach oben)
  const queueOrder = $derived(app.data.settings.queueOrder.join('|'))
  $effect(() => {
    app.filesVersion
    queueOrder
    // Beim eigenen Umsortieren lädt sendOrder nach dem letzten Schritt
    untrack(() => { if (!ordersOpen) load() })
  })

  function needsOf(e: FileEntry): FilamentUse[] {
    const p = e.info?.plates.find((x) => x.sliced)
    return (p?.filaments ?? []).filter((f) => f.grams > 0)
  }

  const totals = $derived.by(() => {
    let sec = 0, g = 0
    // Gedruckt wird die erste geslicte Platte: Zeit und Gewicht überall von ihr, nicht die Summe aller Platten
    for (const e of items) {
      sec += fileSec(e)
      g += fileGrams(e)
    }
    return { sec, g }
  })
  // Nur nennen, was bekannt ist: ungeslicte Dateien haben weder Zeit noch Gewicht
  const summary = $derived.by(() => {
    const parts = [tn(items.length, '{n} Datei', '{n} Dateien')]
    if (totals.sec > 0) parts.push(t('zusammen {d}', { d: duration(totals.sec) }))
    if (totals.g > 0) parts.push(grams(totals.g))
    const raw = items.filter((e) => e.kind === '3mf' && !e.info?.sliced && !e.info?.error).length
    if (raw) parts.push(t('{n} nicht geslict', { n: raw }))
    if (cfg.showFileCost && totalCost > 0) parts.push(t('etwa {x}', { x: money(totalCost, cfg.currency) }))
    // Geplante Dateien enden zu ihrer Zeit, oft erst nach der Reihe
    const ends = items.map((e) => ({ at: planFor(e.path)?.at, sec: fileSec(e) })).filter((x) => x.at && x.sec > 0).map((x) => new Date(x.at!).getTime() + x.sec * 1000)
    if (lastEnd) ends.push(lastEnd.getTime())
    if (ends.length) parts.push(t('alles fertig {at}', { at: dayHm(new Date(Math.max(...ends))) }))
    return parts.join(', ')
  })

  async function pickFiles() {
    const paths = await app.run<string[] | null>('dialog.file', { title: t('Dateien in die Warteschlange legen'), filter: t('Druckdateien') + '|*.3mf;*.stl;*.obj;*.step;*.stp;*.gcode;*.bgcode|' + t('Alle Dateien') + '|*.*', multi: true })
    if (!paths?.length) return
    const r = await app.run<string[]>('files.import', { queue: true, paths })
    if (r) {
      app.toast(tn(r.length, '{n} Datei eingereiht', '{n} Dateien eingereiht'), 'ok')
      load()
      reportDuplicates(r)
    }
  }

  // Düse: gegen den Drucker, der gerade verbunden ist (sonst den ersten)
  const mainPrinter = $derived(app.printerList.find((p) => p.link === 'online') ?? app.printerList[0])
  const nozzleFacts = $derived(installedNozzles(mainPrinter, app.data.nozzles))
  function nozzleIssues(e: FileEntry) {
    if (app.data.settings.nozzleCheck === 'off' || !e.info) return []
    return nozzleProblems(e.info, needsOf(e).map((f) => f.type), nozzleFacts)
  }

  // Geplante Drucke
  const scheduled = $derived((app.data.scheduled ?? []).slice().sort((a, b) => a.at.localeCompare(b.at)))
  // Seit dem Planen (oder seit „Platte ist frei“) ist auf dem Drucker ein Druck fertig geworden: das Teil liegt wohl noch
  // auf der Platte, der Plan startet erst nach Bestätigung (wie im Programm: PlateCheckFrom)
  function plateBusy(sp: ScheduledPrint) {
    if (sp.state !== 'waiting') return false
    let from = sp.createdAt < sp.at ? sp.createdAt : sp.at
    if (sp.clearedAt && sp.clearedAt > from) from = sp.clearedAt
    // Wie BusyAtStart: das Ende selbst oder der Moment, in dem das Programm es bemerkt hat
    if ((app.data.lastEndAt?.[sp.printerId] ?? '') > from) return true
    return app.data.jobs.some((j) => j.printerId === sp.printerId && ((!!j.endedAt && j.endedAt > from) || (!!j.endSeenAt && j.endSeenAt > from)))
  }
  const planFor = (path: string) => scheduled.find((x) => x.path.toLowerCase() === path.toLowerCase() && (x.state === 'waiting' || x.state === 'started'))
  const when = (iso: string) => new Date(iso).toLocaleString(locale(), { weekday: 'short', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })
  const fileName = (p: string) => (p.split(/[\\/]/).pop() ?? p).replace(/\.gcode\.3mf$|\.3mf$|\.b?gcode$/i, '')
  const printerName = (id: string) => app.data.printers.find((p) => p.id === id)?.name ?? t('Drucker||einer')
  const missing = $derived(shortages(items.flatMap(needsOf), app.data.spools))

  // ---- Kosten, Zeitplan und „Reicht die Spule?“
  let clock = $state(Date.now())
  $effect(() => {
    const timer = setInterval(() => (clock = Date.now()), 60000)
    return () => clearInterval(timer)
  })
  const cfg = $derived(app.data.settings)
  const avg = $derived(averagePrices(app.data.spools))
  const costOf = (e: FileEntry) => (cfg.showFileCost && e.info ? fileCost(needsOf(e), plateOf(e)?.printSec ?? e.info.printSec, app.data.spools, cfg, avg) : null)
  const costs = $derived(new Map(items.map((e) => [e.path, costOf(e)])))
  const totalCost = $derived([...costs.values()].reduce((a, c) => a + (c?.total ?? 0), 0))
  // Die gerade laufende Datei liegt bis zum Ende noch in der Warteschlange, ihre Restzeit zählt schon als laufender Druck
  const runningPath = $derived(
    mainPrinter?.link === 'online' && ['RUNNING', 'PAUSE', 'PREPARE'].includes(mainPrinter.stage)
      ? app.data.jobs.filter((j) => j.printerId === mainPrinter.id && j.result === 'running').at(-1)?.filePath?.toLowerCase()
      : undefined,
  )
  // Geplante Dateien laufen zu ihrer Zeit, nicht in der Reihe
  const timeline = $derived(planQueue(items.filter((e) => !planFor(e.path) && e.path.toLowerCase() !== runningPath).map((e) => ({ path: e.path, name: displayName(e), sec: plateOf(e)?.printSec ?? e.info?.printSec ?? null })), mainPrinter, cfg, new Date(clock)))
  const planOf = $derived(new Map(timeline.map((p) => [p.path, p])))
  const lastEnd = $derived(timeline.filter((p) => p.sec > 0).at(-1)?.end ?? null)
  const hm = (d: Date) => d.toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' })
  const dayHm = (d: Date) => {
    const days = Math.round((new Date(d).setHours(0, 0, 0, 0) - new Date(clock).setHours(0, 0, 0, 0)) / 86400000)
    return days === 0 ? hm(d) : days === 1 ? t('morgen {t}', { t: hm(d) }) : `${d.toLocaleDateString(locale(), { weekday: 'short' })} ${hm(d)}`
  }
  // In Reihenfolge der Warteschlange: was frühere Dateien aus einem Fach brauchen, fehlt späteren
  const slotCheckMap = $derived.by(() => {
    const used = new Map<string, number>()
    const m = new Map<string, ReturnType<typeof checkSlots>>()
    for (const e of items) {
      const checks = checkSlots(needsOf(e), mainPrinter, app.spoolsById, used)
      for (const c of checks) if (c.tray) used.set(c.tray.slot, (used.get(c.tray.slot) ?? 0) + c.need.grams)
      m.set(e.path, checks)
    }
    return m
  })
  const slotChecks = (e: FileEntry) => slotCheckMap.get(e.path) ?? []

  // ---- Filamentwechsel von Hand: was ist vor welchem Druck einzulegen, und ginge es mit weniger?
  const swapItems = $derived<SwapItem[]>(items.map((e) => ({ path: e.path, needs: needsOf(e), fixed: !!planFor(e.path) || e.path.toLowerCase() === runningPath || !fileSec(e) })))
  // Nur an den Fächern hängen, nicht an jeder Statusmeldung des Druckers
  const traySig = $derived(JSON.stringify([...(mainPrinter?.ams.flatMap((a) => a.trays) ?? []), ...(mainPrinter?.external ?? [])].map((x) => [x.slot, x.empty, x.type, x.color])))
  const swaps = $derived.by(() => { void traySig; return untrackPrinter((p) => planSwaps(swapItems, p)) })
  const better = $derived.by(() => { void traySig; return untrackPrinter((p) => fewerSwaps(swapItems, p)) })
  function untrackPrinter<T>(f: (p: typeof mainPrinter) => T): T {
    void swapItems
    return untrack(() => f(mainPrinter))
  }
  let orderBefore = $state<string[] | null>(null)
  async function applyOrder(paths: string[]) {
    const byPath = new Map(items.map((e) => [e.path, e]))
    const list = reorder(items.map((e) => e.path), paths).map((p) => byPath.get(p)!)
    loadSeq++
    items = list
    await sendOrder(list)
  }
  async function sortBySwaps() {
    if (!better) return
    const before = items.map((e) => e.path)
    await applyOrder(better.paths)
    orderBefore = before
  }

  // Zeitleiste: von jetzt bis zum Ende des letzten Drucks, mit Ruhezeit
  const bar = $derived.by(() => {
    const now = clock
    const blocks = timeline.filter((p) => p.sec > 0)
    const running = mainPrinter?.link === 'online' && ['RUNNING', 'PAUSE', 'PREPARE'].includes(mainPrinter.stage) ? mainPrinter.remainingMin * 60000 : 0
    const end = Math.max(now + running, lastEnd?.getTime() ?? now)
    const span = Math.max(end - now, 3600000)
    const quiet: { l: number; w: number }[] = []
    if (cfg.quietHours) {
      let open: number | null = null
      for (let t = now; t <= now + span; t += 5 * 60000) {
        const q = inQuiet(new Date(t), cfg.quietFrom, cfg.quietTo)
        if (q && open == null) open = t
        if ((!q || t + 5 * 60000 > now + span) && open != null) {
          quiet.push({ l: ((open - now) / span) * 100, w: ((t - open) / span) * 100 })
          open = null
        }
      }
    }
    const ticks: { l: number; label: string }[] = []
    const step = span > 36 * 3600000 ? 6 * 3600000 : span > 12 * 3600000 ? 3 * 3600000 : 3600000
    const first = Math.ceil(now / step) * step
    for (let t = first; t < now + span; t += step) ticks.push({ l: ((t - now) / span) * 100, label: hm(new Date(t)) })
    return {
      running: running ? (running / span) * 100 : 0,
      blocks: blocks.map((p) => ({ p, i: items.findIndex((x) => x.path === p.path), l: ((p.start.getTime() - now) / span) * 100, w: Math.max(0.6, ((p.end.getTime() - p.start.getTime()) / span) * 100) })),
      quiet,
      ticks,
    }
  })

  // Reihenfolge per Ziehen ändern
  function dragStart(e: DragEvent, i: number) {
    dragIdx = i
    e.dataTransfer!.effectAllowed = 'move'
    e.dataTransfer!.setData('application/x-mm-queue', String(i))
  }

  function dragOver(e: DragEvent, i: number) {
    if (dragIdx == null) return
    e.preventDefault()
    e.stopPropagation()
    overIdx = i
  }

  async function dropRow(e: DragEvent, i: number) {
    if (dragIdx == null) return
    e.preventDefault()
    e.stopPropagation()
    const list = [...items]
    const [moved] = list.splice(dragIdx, 1)
    list.splice(i, 0, moved)
    orderBefore = null
    loadSeq++
    items = list
    dragIdx = overIdx = null
    await sendOrder(list)
  }

  // Der Reihe nach senden: gleichzeitige Aufrufe können sich im Programm überholen, dann gewänne eine ältere Reihenfolge
  let orderChain: Promise<unknown> = Promise.resolve()
  let ordersOpen = 0
  async function sendOrder(list: FileEntry[]) {
    ordersOpen++
    const mine = (orderChain = orderChain.then(() => app.run('queue.reorder', { paths: list.map((x) => x.path) })))
    await mine
    if (--ordersOpen === 0) load()   // eine verworfene Abfrage kann eine neue Datei enthalten haben
  }

  async function move(i: number, d: number) {
    const j = i + d
    if (j < 0 || j >= items.length) return
    const list = [...items]
    ;[list[i], list[j]] = [list[j], list[i]]
    orderBefore = null
    loadSeq++
    items = list
    await sendOrder(list)
  }

  // Dateien aus dem Explorer
  function zoneOver(e: DragEvent) {
    if (!e.dataTransfer?.types.includes('Files') || dragIdx != null) return
    e.preventDefault()
    e.stopPropagation()
    dropping = true
  }

  async function zoneDrop(e: DragEvent) {
    if (dragIdx != null) return
    e.preventDefault()
    e.stopPropagation()
    dropping = false
    const files = Array.from(e.dataTransfer?.files ?? [])
    if (!files.length) return
    try {
      const r = await callWithFiles<string[]>('files.import', { queue: true }, files)
      app.toast(tn(r.length, '{n} Datei eingereiht', '{n} Dateien eingereiht'), 'ok')
      load()
      reportDuplicates(r)
    } catch (err) {
      app.error(err)
    }
  }

  function context(ev: MouseEvent, e: FileEntry) {
    ev.preventDefault()
    const extra: MenuItem[] = [
      { label: t('Aus der Warteschlange nehmen'), icon: 'left', run: async () => { await app.run('queue.remove', { path: e.path }, t('Zurück in der Bibliothek')); load() } },
      { sep: true },
    ]
    menu = { x: ev.clientX, y: ev.clientY, items: [...extra, ...fileMenu(e, [e.path], { onOpen: () => (app.fileDrawer = e.path), onChanged: load })] }
  }
</script>

<section class="page">
  <header class="page-head">
    <PageTabs group="prints" />
    <span class="grow"></span>
    <button class="btn" onclick={pickFiles}><Icon name="plus" size={16} /> {t('Dateien hinzufügen')}</button>
  </header>
  <div class="page-tools">
    <FolderBar
      label={t('Ordner der Warteschlange')}
      path={app.data.settings.queueFolder}
      onchange={async (p) => { await app.saveSettings({ queueFolder: p }); await app.loadRoots(); load() }}
    />
    {#if items.length}
      <span class="muted num sum">{summary}</span>
    {/if}
  </div>

  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div class="page-body" class:dropping ondragover={zoneOver} ondragleave={(e) => { if (!(e.currentTarget as HTMLElement).contains(e.relatedTarget as Node)) dropping = false }} ondrop={zoneDrop}>
    <!-- Geplante Drucke auch bei leerer Warteschlange: eine Datei aus dem Archiv kann geplant sein -->
    {#if scheduled.length}
      <div class="plan">
        <div class="plan-head"><Icon name="clock" size={16} /><strong>{t('Geplant')}</strong><span class="muted small">{t('Startet zur Zeit, sobald der Drucker frei ist. Die App muss dafür laufen.')}</span></div>
        {#each scheduled as sp (sp.id)}
          <div class="plan-row" class:failed={sp.state === 'failed'}>
            <span class="when num">{when(sp.at)}</span>
            <span class="grow ellipsis"><strong>{fileName(sp.path)}</strong> <span class="muted">{t('auf {printer}', { printer: printerName(sp.printerId) })}</span></span>
            {#if sp.state === 'failed'}<span class="badge bad" title={sp.error ?? ''}><Icon name="alert" size={12} /> {t('nicht gestartet')}</span>{/if}
            {#if plateBusy(sp)}<button class="btn sm" onclick={() => app.run('schedule.plateClear', { id: sp.id }, t('Platte als frei gemerkt'))}><Icon name="check" size={14} /> {t('Platte ist frei')}</button>{/if}
            <!-- Schon an den Drucker geschickt: „Nicht starten“ hielte ihn nicht mehr auf, nur der Eintrag kann weg -->
            {#if sp.state === 'started'}<span class="badge accent"><Icon name="send" size={12} /> {t('an den Drucker geschickt')}</span>
              <button class="btn ghost sm" title={t('Entfernt nur den Eintrag. Einen schon gesendeten Druck hältst du am Drucker an.')} onclick={() => app.run('schedule.remove', { id: sp.id }, t('Entfernt'))}>{t('Entfernen')}</button>
            {:else}<button class="btn ghost sm" onclick={() => app.run('schedule.remove', { id: sp.id }, sp.state === 'failed' ? t('Entfernt') : t('Plan abgebrochen'))}>{sp.state === 'failed' ? t('Entfernen') : t('Nicht starten')}</button>{/if}
          </div>
          {#if sp.state === 'failed' && sp.error}<p class="plan-err small">{sp.error}</p>{/if}
          <!-- Warum er noch wartet (Drucker belegt, Hochladen fehlgeschlagen); die Platte hat ihren eigenen Hinweis -->
          {#if sp.state === 'waiting' && sp.error && !plateBusy(sp)}<p class="plan-warn small"><Icon name="alert" size={13} /> {t('Wartet noch: {grund}', { grund: sp.error })}</p>{/if}
          {#if plateBusy(sp)}<p class="plan-warn small"><Icon name="alert" size={13} /> {t('Seit dem Planen ist auf diesem Drucker ein Druck fertig geworden. Liegt nichts mehr auf der Platte, bestätige das, sonst startet der Plan nicht.')}</p>{/if}
        {/each}
      </div>
    {/if}

    {#if loaded && items.length === 0}
      <div class="empty big">
        <Icon name="queue" size={34} />
        <h3>{t('Die Warteschlange ist leer')}</h3>
        <p>{t('Ziehe 3MF-Dateien hierher, wähle sie aus oder hole sie aus den Downloads. Was gedruckt ist, wandert mit einem Klick ins Archiv und der Verbrauch wird von den Spulen abgezogen.')}</p>
        <div class="row">
          <button class="btn primary" onclick={pickFiles}><Icon name="plus" size={16} /> {t('Dateien auswählen')}</button>
          <button class="btn" onclick={() => app.go('downloads')}><Icon name="download" size={16} /> {t('Aus den Downloads')}</button>
          <button class="btn" onclick={() => app.go('files')}><Icon name="folder" size={16} /> {t('Aus dem Archiv')}</button>
        </div>
      </div>
    {:else}
      {#if missing.length}
        <div class="alert">
          <Icon name="alert" size={18} />
          <div>
            <strong>{t('Für die ganze Warteschlange fehlt Material')}</strong>
            <div class="miss">
              {#each missing as m}
                <span class="badge"><span class="swatch" style:background={m.color}></span>{m.type} {grams(m.grams)}{m.have == null ? '' : m.have >= m.grams ? t(', da: {g}, aber keine Spule reicht für den ganzen Druck', { g: grams(m.have) }) : t(', da: {g}', { g: grams(m.have) })}</span>
              {/each}
            </div>
          </div>
        </div>
      {/if}

      {#if bar.blocks.length}
        <div class="tl" aria-label={t('Zeitplan der Warteschlange')}>
          <div class="tl-track">
            {#each bar.quiet as q}<span class="tl-quiet" style:left="{q.l}%" style:width="{q.w}%" title={t('Ruhezeit {from}–{to}', { from: cfg.quietFrom, to: cfg.quietTo })}></span>{/each}
            {#if bar.running}<span class="tl-run" style:width="{bar.running}%" title={`${mainPrinter?.file}: ` + t('läuft noch {d}', { d: duration((mainPrinter?.remainingMin ?? 0) * 60) })}><span class="ellipsis">{mainPrinter?.file}</span></span>{/if}
            {#each bar.blocks as b (b.p.path)}
              <button class="tl-b" class:quiet={b.p.quiet} style:left="{b.l}%" style:width="{b.w}%" title={`${b.i + 1}. ${b.p.name}: ` + t('{start} bis {end}', { start: dayHm(b.p.start), end: dayHm(b.p.end) })} onclick={() => (app.fileDrawer = b.p.path)}><span>{b.i + 1}</span></button>
            {/each}
          </div>
          <div class="tl-ticks">{#each bar.ticks as tk}<span style:left="{tk.l}%">{tk.label}</span>{/each}</div>
        </div>
        {#if swaps.count || orderBefore}
          <div class="swap">
            <Icon name="spool" size={16} />
            <span>{swaps.count ? tn(swaps.count, '{n}-mal Filament einlegen', '{n}-mal Filament einlegen') : t('Alles Nötige ist schon eingelegt')}</span>
            {#if better}
              <button class="btn sm" onclick={sortBySwaps}><Icon name="sort" size={14} /> {t('Umsortieren, dann nur {n}-mal', { n: better.count })}</button>
            {/if}
            {#if orderBefore}<button class="btn sm ghost" onclick={() => { const p = orderBefore!; orderBefore = null; applyOrder(p) }}><Icon name="refresh" size={14} /> {t('Vorherige Reihenfolge')}</button>{/if}
          </div>
        {/if}
      {/if}

      <ol class="list">
        {#each items as e, i (e.path)}
          {@const needs = needsOf(e)}
          {@const st = matchStock(needs, app.data.spools)}
          {@const nz = nozzleIssues(e)}
          {@const plan = planFor(e.path)}
          {@const tp = planOf.get(e.path)}
          {@const cost = costs.get(e.path)}
          {@const slots = slotChecks(e).filter((x) => x.enough === false)}
          <li
            class="item"
            class:dragging={dragIdx === i}
            class:over={overIdx === i && dragIdx !== i}
            class:below={dragIdx != null && dragIdx < i}
            draggable="true"
            ondragstart={(ev) => dragStart(ev, i)}
            ondragend={() => (dragIdx = overIdx = null)}
            ondragover={(ev) => dragOver(ev, i)}
            ondrop={(ev) => dropRow(ev, i)}
            oncontextmenu={(ev) => context(ev, e)}
          >
            <span class="grip" title={t('Ziehen zum Sortieren')}><Icon name="grip" size={16} /></span>
            <span class="pos display-num">{i + 1}</span>
            <button class="thumb" onclick={() => (app.fileDrawer = e.path)} aria-label={t('Details')}><FileThumb entry={e} /></button>
            <div class="txt">
              <button class="nm" onclick={() => (app.fileDrawer = e.path)}>{displayName(e)}</button>
              <div class="meta muted small num">
                {#if fileSec(e)}<span><Icon name="clock" size={13} /> {shortDuration(fileSec(e))}</span>{/if}
                {#if fileGrams(e)}<span><Icon name="weight" size={13} /> {grams(fileGrams(e), 1)}</span>{/if}
                {#if e.info?.plates && e.info.plates.length > 1}<span><Icon name="layers" size={13} /> {t('{n} Platten', { n: e.info.plates.length })}</span>{/if}
                {#if e.info?.error}<span class="warn" title={e.info.error}>{t('nicht lesbar')}</span>{:else if e.kind === '3mf' && !e.info?.sliced}<span class="warn">{t('nicht geslict')}</span>{/if}
                {#if e.info?.nozzle}<span><Icon name="nozzle" size={13} /> {e.info.nozzle.split(',').map((x) => parseFloat(x)).filter((x) => x > 0).map((x) => mm(x)).join(' / ')}</span>{/if}
                {#if plan}<span class="planned"><Icon name="clock" size={13} /> {t('geplant {at}', { at: when(plan.at) })}</span>
                {:else if tp && tp.sec > 0}<span class:quietc={tp.quiet} title={tp.quiet ? t('Läuft in die Ruhezeit ({from}–{to})', { from: cfg.quietFrom, to: cfg.quietTo }) : t('Start etwa {at}', { at: dayHm(tp.start) })}><Icon name={tp.quiet ? 'moon' : 'flag'} size={13} /> {t('fertig {at}', { at: dayHm(tp.end) })}</span>{/if}
                {#if cost && cost.total > 0}<span title={t('Material {x}', { x: money(cost.material, cfg.currency) }) + (cost.energy ? t(', Strom {x}', { x: money(cost.energy, cfg.currency) }) : '') + (cost.estimated ? ` (${t('teils mit Durchschnittspreis')})` : '') + (cost.unknown ? t(', ohne Preis für ein Filament') : '')}><Icon name="coins" size={13} /> {cost.estimated || cost.unknown ? '≈ ' : ''}{money(cost.total, cfg.currency)}</span>{/if}
              </div>
              {#if swaps.loads.get(e.path)?.length}
                <div class="load">{t('Vorher einlegen:')} {#each swaps.loads.get(e.path)! as f}<span><span class="swatch" style:background={f.color}></span>{f.type}</span>{/each}</div>
              {/if}
              {#each slots as sc}
                <div class="nz" title={sc.backup ? t('Wenn die Spule leer ist, wechselt das AMS auf das Fach mit gleichem Material und gleicher Farbe (AMS-Nachfüllung in Bambu Studio einschalten).') : ''}>
                  <Icon name="alert" size={13} /> {t('{slot}: noch {left}, braucht {need}', { slot: slotName(sc.tray!.slot), left: grams(sc.remaining), need: grams(sc.need.grams) })}
                  {#if sc.backup}<span class="okc">· {t('weiter mit {slot}', { slot: slotName(sc.backup.slot) })}{sc.backupSpool ? ` (#${sc.backupSpool.number}, ${grams(sc.backupSpool.remaining)})` : ''}</span>{/if}
                </div>
              {/each}
              {#if nz.length}
                <div class="nz" title={nz.join('\n')}><Icon name="alert" size={13} /> {nz[0]}{nz.length > 1 ? ` (+${nz.length - 1})` : ''}</div>
              {/if}
              <div class="fil">
                {#each st as m}
                  <span class="fchip" class:ok={m.enough} class:no={!m.enough} title={m.spool ? `#${m.spool.number} ${t(m.spool.colorName)}: ${grams(m.spool.remaining)}` : t('nicht im Bestand')}>
                    <span class="swatch" style:background={m.need.color}></span>{m.need.type} {grams(m.need.grams)}
                    {#if !m.enough}<Icon name="alert" size={12} />{/if}
                  </span>
                {/each}
              </div>
            </div>
            <div class="acts">
              <button class="btn icon sm ghost" title={t('Nach oben')} disabled={i === 0} onclick={() => move(i, -1)}><Icon name="up" size={15} /></button>
              <button class="btn icon sm ghost" title={t('Nach unten')} disabled={i === items.length - 1} onclick={() => move(i, 1)}><Icon name="down" size={15} /></button>
              <button class="btn sm" onclick={() => app.run('files.slicer', { path: e.path })}><Icon name="external" size={15} /> {t('Studio')}</button>
              {#if canPrint(e)}
                <button class="btn sm primary" onclick={() => startPrint(e.path)}><Icon name="print" size={15} /> {t('Drucken')}</button>
              {/if}
              <button class="btn sm" title={t('Gedruckt: Verbrauch buchen und archivieren')} onclick={() => (app.bookDialog = { path: e.path })}><Icon name="check" size={15} /> {t('Gedruckt')}</button>
            </div>
          </li>
        {/each}
      </ol>
      <button class="dropbox" onclick={pickFiles}>
        <Icon name="upload" size={20} />
        <span><strong>{t('Dateien hier ablegen')}</strong> {t('oder klicken zum Auswählen')}</span>
        <span class="faint small">{app.data.settings.queueInsert === 'top' ? t('3MF, STL, OBJ, STEP und G-Code; sie kommen an den Anfang der Warteschlange') : t('3MF, STL, OBJ, STEP und G-Code; sie kommen ans Ende der Warteschlange')}</span>
      </button>
    {/if}
    {#if dropping}<div class="dz"><Icon name="inbox" size={28} /> {t('Loslassen zum Einreihen')}</div>{/if}
  </div>

  {#if app.fileDrawer}<FileDrawer path={app.fileDrawer} onchanged={load} />{/if}
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}
{#if picker.open}<MovePicker onmoved={load} />{/if}

<style>
  .page-body {
    position: relative;
  }
  .plan {
    border: 1px solid color-mix(in oklab, var(--accent) 40%, var(--line));
    background: color-mix(in oklab, var(--accent) 6%, var(--panel));
    border-radius: var(--r-md);
    padding: 10px 14px;
    margin-bottom: 14px;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .plan-head {
    display: flex;
    align-items: center;
    gap: 8px;
    color: var(--accent-text);
  }
  .plan-head .muted {
    color: var(--muted);
  }
  .plan-row {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 4px 0;
  }
  .plan-row .when {
    width: 128px;
    flex: none;
    font-weight: 600;
  }
  .plan-row.failed .when {
    color: var(--bad);
    text-decoration: line-through;
  }
  .plan-err {
    margin: -4px 0 4px 140px;
    color: var(--bad);
  }
  .plan-warn {
    display: flex;
    align-items: center;
    gap: 6px;
    margin: -4px 0 4px 140px;
    color: var(--warn);
  }
  .planned {
    color: var(--accent-text);
  }
  .quietc {
    color: var(--warn);
  }
  .okc {
    color: var(--ok);
    margin-left: 4px;
  }
  .swap {
    display: flex;
    align-items: center;
    gap: 10px;
    margin: -4px 0 14px;
    color: var(--muted);
  }
  .load {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 4px 10px;
    margin-top: 3px;
    font-size: 13px;
    color: var(--muted);
  }
  .load > span {
    display: inline-flex;
    align-items: center;
    gap: 5px;
    color: var(--text);
  }
  .tl {
    margin: 0 0 16px;
  }
  .tl-track {
    position: relative;
    height: 30px;
    border-radius: 8px;
    background: var(--panel);
    border: 1px solid var(--line);
    overflow: hidden;
  }
  .tl-quiet {
    position: absolute;
    top: 0;
    bottom: 0;
    background: repeating-linear-gradient(135deg, transparent 0 6px, color-mix(in srgb, var(--warn) 14%, transparent) 6px 8px);
  }
  .tl-run {
    display: flex;
    align-items: center;
    padding: 0 8px;
    font-size: 11px;
    color: var(--text-2);
    position: absolute;
    left: 0;
    top: 4px;
    bottom: 4px;
    border-radius: 0 6px 6px 0;
    background: color-mix(in srgb, var(--accent) 35%, transparent);
  }
  .tl-b {
    position: absolute;
    top: 4px;
    bottom: 4px;
    border: 0;
    border-radius: 6px;
    background: var(--accent);
    color: var(--on-accent, #161a21);
    font: inherit;
    font-size: 11px;
    font-weight: 650;
    cursor: pointer;
    overflow: hidden;
    padding: 0;
    box-shadow: inset -2px 0 0 var(--panel);
  }
  .tl-b.quiet {
    background: var(--warn);
    color: var(--panel);
  }
  .tl-b:hover {
    filter: brightness(1.12);
  }
  .tl-ticks {
    position: relative;
    height: 16px;
    margin-top: 3px;
  }
  .tl-ticks span {
    position: absolute;
    transform: translateX(-50%);
    font-size: 11px;
    color: var(--faint);
    font-variant-numeric: tabular-nums;
  }
  .nz {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    margin-top: 6px;
    font-size: 12.5px;
    color: var(--warn);
  }
  .big {
    padding-top: 90px;
  }
  .alert {
    display: flex;
    gap: 12px;
    padding: 12px 14px;
    margin-bottom: 14px;
    border-radius: var(--r-md);
    border: 1px solid color-mix(in oklab, var(--warn) 40%, var(--line));
    background: color-mix(in oklab, var(--warn) 7%, var(--panel));
    color: var(--warn);
  }
  .alert strong {
    color: var(--text);
  }
  .miss {
    display: flex;
    gap: 6px;
    flex-wrap: wrap;
    margin-top: 6px;
  }
  .list {
    list-style: none;
    margin: 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .item {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 10px 14px 10px 8px;
    border-radius: var(--r-md);
    border: 1px solid var(--line);
    background: var(--panel);
    transition: border-color 0.1s;
  }
  .item:hover {
    border-color: var(--line-2);
  }
  .item.dragging {
    opacity: 0.4;
  }
  .item.over {
    border-color: var(--accent);
    box-shadow: 0 -3px 0 0 var(--accent);
  }

  /* Nach unten gezogen: die Zeile landet unter dem Ziel */
  .item.over.below {
    box-shadow: 0 3px 0 0 var(--accent);
  }
  .grip {
    color: var(--faint);
    cursor: grab;
  }
  .pos {
    width: 26px;
    text-align: center;
    font-size: 22px;
    color: var(--muted);
  }
  .thumb {
    width: 92px;
    height: 92px;
    flex: none;
    border-radius: var(--r-sm);
    border: 1px solid var(--line);
    background: var(--bg-2);
    overflow: hidden;
    padding: 0;
    cursor: pointer;
  }
  .txt {
    flex: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 5px;
  }
  .nm {
    border: 0;
    background: none;
    padding: 0;
    text-align: left;
    font-size: 15.5px;
    font-weight: 620;
    cursor: pointer;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }
  .nm:hover {
    color: var(--accent-text);
  }
  .meta {
    display: flex;
    flex-wrap: wrap;
    gap: 3px 14px;
  }
  .meta span {
    display: inline-flex;
    white-space: nowrap;
    align-items: center;
    gap: 4px;
  }
  .warn {
    color: var(--warn);
  }
  .fil {
    display: flex;
    gap: 6px;
    flex-wrap: wrap;
  }
  .fchip {
    display: inline-flex;
    align-items: center;
    gap: 5px;
    height: 22px;
    padding: 0 8px 0 5px;
    border-radius: 99px;
    font-size: 12px;
    background: var(--bg-2);
    border: 1px solid var(--line);
  }
  .fchip.no {
    border-color: color-mix(in oklab, var(--warn) 50%, var(--line));
    color: var(--warn);
  }
  .acts {
    display: flex;
    gap: 6px;
    align-items: center;
  }
  .dropping {
    outline: 2px dashed var(--accent);
    outline-offset: -10px;
  }
  .sum {
    margin-left: auto;
  }
  .dropbox {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 4px;
    width: 100%;
    margin-top: 12px;
    padding: 20px;
    border: 1.5px dashed var(--line-2);
    border-radius: var(--r-md);
    color: var(--muted);
    text-align: center;
    transition: border-color 0.12s, background 0.12s, color 0.12s;
  }
  .dropbox:hover,
  .dropping .dropbox {
    border-color: var(--accent);
    background: var(--accent-soft);
    color: var(--text);
  }
  .dz {
    position: absolute;
    inset: 20px;
    display: grid;
    place-content: center;
    justify-items: center;
    gap: 8px;
    color: var(--accent-text);
    font-weight: 600;
    pointer-events: none;
    background: color-mix(in oklab, var(--bg) 70%, transparent);
  }
</style>
