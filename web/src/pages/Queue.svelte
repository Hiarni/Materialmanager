<script lang="ts">
  import { untrack } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call, callWithFiles } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import FileThumb from '../lib/components/FileThumb.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import FileDrawer from '../dialogs/FileDrawer.svelte'
  import MovePicker from '../dialogs/MovePicker.svelte'
  import type { FileEntry, FilamentUse } from '../lib/types'
  import { matchStock } from '../lib/match'
  import { duration, shortDuration, grams, colorDistance } from '../lib/util'
  import { canPrint, startPrint, fileMenu, picker, displayName, reportDuplicates } from '../lib/fileActions.svelte'
  import { installedNozzles, nozzleProblems } from '../lib/nozzlecheck'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import FolderBar from '../lib/components/FolderBar.svelte'

  let items = $state<FileEntry[]>([])
  let loaded = $state(false)
  let dragIdx = $state<number | null>(null)
  let overIdx = $state<number | null>(null)
  let dropping = $state(false)
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)

  async function load() {
    try {
      items = await call<FileEntry[]>('queue.list')
    } catch (e) {
      app.error(e)
    } finally {
      loaded = true
    }
  }

  $effect(() => {
    app.filesVersion
    untrack(load)
  })

  function needsOf(e: FileEntry): FilamentUse[] {
    const p = e.info?.plates.find((x) => x.sliced)
    return (p?.filaments ?? []).filter((f) => f.grams > 0)
  }

  const totals = $derived.by(() => {
    let sec = 0, g = 0
    const agg: FilamentUse[] = []
    for (const e of items) {
      sec += e.info?.printSec ?? 0
      g += e.info?.grams ?? 0
      for (const f of needsOf(e)) {
        const same = agg.find((a) => a.type === f.type && colorDistance(a.color, f.color) < 12)
        if (same) same.grams += f.grams
        else agg.push({ ...f })
      }
    }
    return { sec, g, agg: agg.sort((a, b) => b.grams - a.grams) }
  })
  // Nur nennen, was bekannt ist: ungeslicte Dateien haben weder Zeit noch Gewicht
  const summary = $derived.by(() => {
    const parts = [`${items.length} ${items.length === 1 ? 'Datei' : 'Dateien'}`]
    if (totals.sec > 0) parts.push(`zusammen ${duration(totals.sec)}`)
    if (totals.g > 0) parts.push(grams(totals.g))
    const raw = items.filter((e) => e.kind === '3mf' && !e.info?.sliced).length
    if (raw) parts.push(`${raw} nicht geslict`)
    return parts.join(', ')
  })

  async function pickFiles() {
    const paths = await app.run<string[] | null>('dialog.file', { title: 'Dateien in die Warteschlange legen', filter: 'Druckdateien|*.3mf;*.stl;*.obj;*.step;*.stp;*.gcode|Alle Dateien|*.*', multi: true })
    if (!paths?.length) return
    const r = await app.run<string[]>('files.import', { queue: true, paths })
    if (r) {
      app.toast(`${r.length} ${r.length === 1 ? 'Datei' : 'Dateien'} eingereiht`, 'ok')
      load()
      reportDuplicates(r)
    }
  }

  const stock = $derived(matchStock(totals.agg, app.data.spools))

  // Düse: gegen den Drucker, der gerade verbunden ist (sonst den ersten)
  const mainPrinter = $derived(app.printerList.find((p) => p.link === 'online') ?? app.printerList[0])
  const nozzleFacts = $derived(installedNozzles(mainPrinter, app.data.nozzles))
  function nozzleIssues(e: FileEntry) {
    if (app.data.settings.nozzleCheck === 'off' || !e.info) return []
    return nozzleProblems(e.info, needsOf(e).map((f) => f.type), nozzleFacts)
  }

  // Geplante Drucke
  const scheduled = $derived((app.data.scheduled ?? []).slice().sort((a, b) => a.at.localeCompare(b.at)))
  const planFor = (path: string) => scheduled.find((x) => x.path.toLowerCase() === path.toLowerCase() && x.state === 'waiting')
  const when = (iso: string) => new Date(iso).toLocaleString('de-AT', { weekday: 'short', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })
  const fileName = (p: string) => (p.split(/[\\/]/).pop() ?? p).replace(/\.gcode\.3mf$|\.3mf$/i, '')
  const printerName = (id: string) => app.data.printers.find((p) => p.id === id)?.name ?? 'Drucker'
  const missing = $derived(stock.filter((s) => !s.enough))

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
    items = list
    dragIdx = overIdx = null
    await app.run('queue.reorder', { paths: list.map((x) => x.path) })
  }

  async function move(i: number, d: number) {
    const j = i + d
    if (j < 0 || j >= items.length) return
    const list = [...items]
    ;[list[i], list[j]] = [list[j], list[i]]
    items = list
    await app.run('queue.reorder', { paths: list.map((x) => x.path) })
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
      app.toast(`${r.length} ${r.length === 1 ? 'Datei' : 'Dateien'} eingereiht`, 'ok')
      load()
      reportDuplicates(r)
    } catch (err) {
      app.error(err)
    }
  }

  function context(ev: MouseEvent, e: FileEntry) {
    ev.preventDefault()
    const extra: MenuItem[] = [
      { label: 'Aus der Warteschlange nehmen', icon: 'left', run: async () => { await app.run('queue.remove', { path: e.path }, 'Zurück in der Bibliothek'); load() } },
      { sep: true },
    ]
    menu = { x: ev.clientX, y: ev.clientY, items: [...extra, ...fileMenu(e, [e.path], { onOpen: () => (app.fileDrawer = e.path), onChanged: load })] }
  }
</script>

<section class="page">
  <header class="page-head">
    <PageTabs group="prints" />
    <span class="grow"></span>
    <button class="btn" onclick={pickFiles}><Icon name="plus" size={16} /> Dateien hinzufügen</button>
  </header>
  <div class="page-tools">
    <FolderBar
      label="Ordner der Warteschlange"
      path={app.data.settings.queueFolder}
      onchange={async (p) => { await app.saveSettings({ queueFolder: p }); await app.loadRoots(); load() }}
    />
    {#if items.length}
      <span class="muted num sum">{summary}</span>
    {/if}
  </div>

  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div class="page-body" class:dropping ondragover={zoneOver} ondragleave={(e) => { if (!(e.currentTarget as HTMLElement).contains(e.relatedTarget as Node)) dropping = false }} ondrop={zoneDrop}>
    {#if loaded && items.length === 0}
      <div class="empty big">
        <Icon name="queue" size={34} />
        <h3>Die Warteschlange ist leer</h3>
        <p>Ziehe 3MF-Dateien hierher, wähle sie aus oder hole sie aus den Downloads. Was gedruckt ist, wandert mit einem Klick ins Archiv und der Verbrauch wird von den Spulen abgezogen.</p>
        <div class="row">
          <button class="btn primary" onclick={pickFiles}><Icon name="plus" size={16} /> Dateien auswählen</button>
          <button class="btn" onclick={() => app.go('downloads')}><Icon name="download" size={16} /> Aus den Downloads</button>
          <button class="btn" onclick={() => app.go('files')}><Icon name="folder" size={16} /> Aus dem Archiv</button>
        </div>
      </div>
    {:else}
      {#if scheduled.length}
        <div class="plan">
          <div class="plan-head"><Icon name="clock" size={16} /><strong>Geplant</strong><span class="muted small">Startet zur Zeit, sobald der Drucker frei ist. Die App muss dafür laufen.</span></div>
          {#each scheduled as sp (sp.id)}
            <div class="plan-row" class:failed={sp.state === 'failed'}>
              <span class="when num">{when(sp.at)}</span>
              <span class="grow ellipsis"><strong>{fileName(sp.path)}</strong> <span class="muted">auf {printerName(sp.printerId)}</span></span>
              {#if sp.state === 'failed'}<span class="badge bad" title={sp.error ?? ''}><Icon name="alert" size={12} /> nicht gestartet</span>{/if}
              <button class="btn ghost sm" onclick={() => app.run('schedule.remove', { id: sp.id }, sp.state === 'failed' ? 'Entfernt' : 'Plan abgebrochen')}>{sp.state === 'failed' ? 'Entfernen' : 'Nicht starten'}</button>
            </div>
            {#if sp.state === 'failed' && sp.error}<p class="plan-err small">{sp.error}</p>{/if}
          {/each}
        </div>
      {/if}

      {#if missing.length}
        <div class="alert">
          <Icon name="alert" size={18} />
          <div>
            <strong>Für die ganze Warteschlange fehlt Material</strong>
            <div class="miss">
              {#each missing as m}
                <span class="badge"><span class="swatch" style:background={m.need.color}></span>{m.need.type} {grams(m.need.grams)}{m.spool && m.close ? `, da: ${grams(m.spool.remaining)}` : ''}</span>
              {/each}
            </div>
          </div>
        </div>
      {/if}

      <ol class="list">
        {#each items as e, i (e.path)}
          {@const needs = needsOf(e)}
          {@const st = matchStock(needs, app.data.spools)}
          {@const nz = nozzleIssues(e)}
          {@const plan = planFor(e.path)}
          <li
            class="item"
            class:dragging={dragIdx === i}
            class:over={overIdx === i && dragIdx !== i}
            draggable="true"
            ondragstart={(ev) => dragStart(ev, i)}
            ondragend={() => (dragIdx = overIdx = null)}
            ondragover={(ev) => dragOver(ev, i)}
            ondrop={(ev) => dropRow(ev, i)}
            oncontextmenu={(ev) => context(ev, e)}
          >
            <span class="grip" title="Ziehen zum Sortieren"><Icon name="grip" size={16} /></span>
            <span class="pos display-num">{i + 1}</span>
            <button class="thumb" onclick={() => (app.fileDrawer = e.path)} aria-label="Details"><FileThumb entry={e} /></button>
            <div class="txt">
              <button class="nm" onclick={() => (app.fileDrawer = e.path)}>{displayName(e)}</button>
              <div class="meta muted small num">
                {#if e.info?.printSec}<span><Icon name="clock" size={13} /> {shortDuration(e.info.printSec)}</span>{/if}
                {#if e.info?.grams}<span><Icon name="weight" size={13} /> {grams(e.info.grams, 1)}</span>{/if}
                {#if e.info?.plates && e.info.plates.length > 1}<span><Icon name="layers" size={13} /> {e.info.plates.length} Platten</span>{/if}
                {#if e.kind === '3mf' && !e.info?.sliced}<span class="warn">nicht geslict</span>{/if}
                {#if e.info?.nozzle}<span><Icon name="nozzle" size={13} /> {e.info.nozzle.split(',').map((x) => x.replace('.', ',')).join(' / ')} mm</span>{/if}
                {#if plan}<span class="planned"><Icon name="clock" size={13} /> geplant {when(plan.at)}</span>{/if}
              </div>
              {#if nz.length}
                <div class="nz" title={nz.join('\n')}><Icon name="alert" size={13} /> {nz[0]}{nz.length > 1 ? ` (+${nz.length - 1})` : ''}</div>
              {/if}
              <div class="fil">
                {#each st as m}
                  <span class="fchip" class:ok={m.enough} class:no={!m.enough} title={m.spool ? `#${m.spool.number} ${m.spool.colorName}: ${grams(m.spool.remaining)}` : 'nicht im Bestand'}>
                    <span class="swatch" style:background={m.need.color}></span>{m.need.type} {grams(m.need.grams)}
                    {#if !m.enough}<Icon name="alert" size={12} />{/if}
                  </span>
                {/each}
              </div>
            </div>
            <div class="acts">
              <button class="btn icon sm ghost" title="Nach oben" disabled={i === 0} onclick={() => move(i, -1)}><Icon name="up" size={15} /></button>
              <button class="btn icon sm ghost" title="Nach unten" disabled={i === items.length - 1} onclick={() => move(i, 1)}><Icon name="down" size={15} /></button>
              <button class="btn sm" onclick={() => app.run('files.slicer', { path: e.path })}><Icon name="external" size={15} /> Studio</button>
              {#if canPrint(e)}
                <button class="btn sm primary" onclick={() => startPrint(e.path)}><Icon name="print" size={15} /> Drucken</button>
              {/if}
              <button class="btn sm" title="Gedruckt: Verbrauch buchen und archivieren" onclick={() => (app.bookDialog = { path: e.path })}><Icon name="check" size={15} /> Gedruckt</button>
            </div>
          </li>
        {/each}
      </ol>
      <button class="dropbox" onclick={pickFiles}>
        <Icon name="upload" size={20} />
        <span><strong>Dateien hier ablegen</strong> oder klicken zum Auswählen</span>
        <span class="faint small">3MF, STL, OBJ, STEP und G-Code; sie kommen {app.data.settings.queueInsert === 'top' ? 'an den Anfang' : 'ans Ende'} der Warteschlange</span>
      </button>
    {/if}
    {#if dropping}<div class="dz"><Icon name="inbox" size={28} /> Loslassen zum Einreihen</div>{/if}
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
    color: var(--accent);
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
  .planned {
    color: var(--accent);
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
    color: var(--accent);
  }
  .meta {
    display: flex;
    gap: 14px;
  }
  .meta span {
    display: inline-flex;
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
    color: var(--accent);
    font-weight: 600;
    pointer-events: none;
    background: color-mix(in oklab, var(--bg) 70%, transparent);
  }
</style>
