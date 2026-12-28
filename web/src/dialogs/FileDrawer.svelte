<script lang="ts">
  import { onDestroy } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Drawer from '../lib/components/Drawer.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import Viewer3D from '../lib/components/Viewer3D.svelte'
  import FileThumb from '../lib/components/FileThumb.svelte'
  import type { FileEntry, ModelInfo, PrintJob } from '../lib/types'
  import { matchStock } from '../lib/match'
  import { duration, grams, bytes, date, fileStem, money } from '../lib/util'
  import { fileCost } from '../lib/insights'
  import { canPrint, startPrint, enqueue, archive, rename, remove } from '../lib/fileActions.svelte'
  import { slicerName } from '../lib/printers'
  import { t } from '../lib/i18n.svelte'

  let { path, onchanged }: { path: string; onchanged?: () => void } = $props()

  let entry = $state<FileEntry | null>(null)
  let info = $state<ModelInfo | null>(null)
  let jobs = $state<PrintJob[]>([])
  let plateUrl = $state('')
  let plate = $state(1)
  let mode = $state<'image' | '3d'>('image')
  let note = $state('')
  let tags = $state('')
  let project = $state('')
  const knownProjects = $derived([...new Set((app.data.fileProjects ?? []).map((x) => x.project))].sort((a, b) => a.localeCompare(b)))
  let error = $state('')

  async function load() {
    // Noch nicht gespeicherte Notiz gehört zur vorigen Datei: erst dort ablegen
    await flushNote()
    const want = path
    // Felder der vorigen Datei sofort leeren: Tippen, Stern oder Umbenennen gingen sonst bis zum Laden an die neue Datei
    if (entry && entry.path !== want) {
      entry = null
      info = null
      note = tags = project = ''
    }
    try {
      const d = await call<{ entry: FileEntry; info: ModelInfo; jobs: PrintJob[]; plateUrl: string }>('files.details', { path: want })
      if (want !== path) return   // inzwischen eine andere Datei gewählt
      entry = d.entry
      info = d.info
      jobs = d.jobs
      plateUrl = d.plateUrl
      note = d.entry.note?.note ?? ''
      tags = d.entry.note?.tags.join(', ') ?? ''
      project = d.entry.note?.project ?? ''
      const first = d.info.plates.find((p) => p.sliced) ?? d.info.plates[0]
      plate = first?.index ?? 1
      error = ''
      if (!d.entry.thumb && ['stl', 'obj'].includes(d.entry.kind)) mode = '3d'
    } catch (e: any) {
      if (want !== path) return   // Fehler der vorher gewählten Datei
      error = e?.message ?? String(e)
    }
  }

  $effect(() => {
    path
    mode = 'image'
    load()
  })

  const can3d = $derived(entry && ['3mf', 'stl', 'obj'].includes(entry.kind))
  const current = $derived(info?.plates.find((p) => p.index === plate))
  const needs = $derived(current?.filaments.filter((f) => f.grams > 0) ?? [])
  const stock = $derived(matchStock(needs, app.data.spools))
  const cost = $derived(app.data.settings.showFileCost && info ? fileCost(needs, current?.printSec ?? info.printSec, app.data.spools, app.data.settings) : null)
  const mainColor = $derived(needs[0]?.color ?? info?.filaments[0]?.color ?? '#C9D1DC')

  // Die Notiz merkt sich beim Tippen, zu welcher Datei sie gehört; ein Klick auf eine andere Datei schreibt sie nicht dorthin
  let pendingNote: { path: string; note: string; project: string; tags: string[] } | null = null
  let noteTimer: ReturnType<typeof setTimeout> | undefined
  function saveNote() {
    pendingNote = { path, note, project: project.trim(), tags: tags.split(',').map((x) => x.trim()).filter(Boolean) }
    clearTimeout(noteTimer)
    noteTimer = setTimeout(flushNote, 600)
  }
  async function flushNote() {
    clearTimeout(noteTimer)
    const p = pendingNote
    pendingNote = null
    if (!p) return
    try {
      await call('files.note', p)
    } catch (e) {
      app.error(e)
    }
  }
  onDestroy(() => { flushNote() })

  async function toggleFav() {
    if (!entry) return
    const n = await app.run<FileEntry['note']>('files.note', { path, favorite: !entry.note?.favorite })
    if (!n || !entry) return
    entry.note = n
    onchanged?.()
  }

  async function doRename() {
    if (!entry) return
    // Eine eben getippte Notiz zuerst zur Datei, solange sie noch dort liegt
    await flushNote()
    const p = await rename(entry)
    if (p) {
      app.fileDrawer = p
      onchanged?.()
    }
  }

  async function doArchive() {
    await flushNote()
    const p = await archive(path)
    if (p) {
      app.fileDrawer = null
      onchanged?.()
    }
  }

  async function doRemove() {
    await flushNote()
    if (await remove([path])) {
      app.fileDrawer = null
      onchanged?.()
    }
  }

  const resultLabel: Record<string, string> = { finished: t('fertig'), failed: t('fehlgeschlagen'), cancelled: t('abgebrochen'), running: t('läuft') }
</script>

<Drawer onclose={() => (app.fileDrawer = null)} width={500}>
  {#snippet header()}
    {#if entry}
      <h2 class="title">{info?.title && info.title !== fileStem(entry.name) ? info.title : fileStem(entry.name)}</h2>
      <span class="muted small">{entry.name}</span>
    {/if}
  {/snippet}

  {#if error}
    <div class="empty"><Icon name="alert" size={26} /><p>{error}</p></div>
  {:else if entry && info}
    <div class="stage">
      {#if mode === '3d'}
        <Viewer3D {path} color={mainColor} />
      {:else if entry.kind === '3mf' && current?.thumb}
        <img src="{plateUrl}&n={plate}" alt={t('Platte {n}', { n: plate })} />
      {:else}
        <FileThumb {entry} />
      {/if}
      {#if can3d}
        <div class="seg modes">
          <button class:on={mode === 'image'} onclick={() => (mode = 'image')}>{t('Bild')}</button>
          <button class:on={mode === '3d'} onclick={() => (mode = '3d')}><Icon name="cube" size={14} /> 3D</button>
        </div>
      {/if}
    </div>

    {#if info.plates.length > 1}
      <div class="plates">
        {#each info.plates as p}
          <button class="pl" class:on={plate === p.index} onclick={() => { plate = p.index; mode = 'image' }} title={p.name ?? t('Platte {n}', { n: p.index })}>
            {#if p.thumb}<img src="{plateUrl}&n={p.index}" alt="" />{:else}<span>{p.index}</span>{/if}
            {#if !p.sliced}<i class="ns"></i>{/if}
          </button>
        {/each}
      </div>
    {/if}

    <div class="actions">
      {#if canPrint(entry)}
        <button class="btn primary" onclick={() => startPrint(path)}><Icon name="print" size={16} /> {t('Drucken')}</button>
      {/if}
      <button class="btn" onclick={() => app.run('files.slicer', { path })}><Icon name="external" size={16} /> {slicerName(app.data.settings.slicerPath)}</button>
      {#if entry.location !== 'queue'}
        <button class="btn" onclick={async () => { await flushNote(); await enqueue([path]); app.fileDrawer = null; onchanged?.() }}><Icon name="queue" size={16} /> {t('Einreihen')}</button>
      {:else}
        <button class="btn" onclick={async () => { const p = path; await flushNote(); app.bookDialog = { path: p } }}><Icon name="check" size={16} /> {t('Gedruckt')}</button>
      {/if}
      <button class="btn icon" class:fav={entry.note?.favorite} title={t('Favorit')} onclick={toggleFav}><Icon name="star" size={16} fill={entry.note?.favorite} /></button>
    </div>

    <div class="facts">
      <div><span class="muted small">{t('Druckzeit')}</span><strong class="num">{duration(current?.printSec ?? info.printSec)}</strong></div>
      <div><span class="muted small">{t('Filament')}</span><strong class="num">{grams(current?.grams ?? info.grams, 1)}</strong></div>
      <div><span class="muted small">{t('Platten')}</span><strong class="num">{info.plates.length || 1}</strong></div>
    </div>

    {#if info.error}
      <p class="note warnline"><Icon name="alert" size={15} /> {t('Die Datei ist nicht lesbar: {error}', { error: info.error })}</p>
    {:else if info.kind === '3mf' && !info.sliced}
      <p class="note warnline"><Icon name="info" size={15} /> {t('Nicht geslict. Zum Drucken in Bambu Studio slicen und als „.gcode.3mf“ speichern.')}</p>
    {/if}

    {#if needs.length}
      <h3 class="sub">{t('Filament für Platte {n}', { n: plate })}</h3>
      <ul class="needs">
        {#each stock as m}
          <li>
            <span class="swatch big" style:background={m.need.color}></span>
            <span class="grow">
              <strong>{m.need.type || t('Filament')}</strong> <span class="num">{grams(m.need.grams, 1)}</span><br />
              {#if m.spool && m.close}
                <button class="lnk small" onclick={() => app.openSpool(m.spool!.id)}>{t('#{n} {color}, noch {g}', { n: m.spool.number, color: t(m.spool.colorName), g: grams(m.spool.remaining) })}</button>
              {:else if m.spool}
                <span class="muted small">{t('Ähnlich: #{n} {color}', { n: m.spool.number, color: t(m.spool.colorName) })}</span>
              {:else}
                <span class="muted small">{t('Keine passende Spule im Bestand')}</span>
              {/if}
            </span>
            {#if m.enough}<span class="badge ok"><Icon name="check" size={11} stroke={2.4} /> {t('da')}</span>
            {:else if m.spool && m.close}<span class="badge warn">{t('reicht nicht')}</span>
            {:else}<span class="badge bad">{t('fehlt')}</span>{/if}
          </li>
        {/each}
      </ul>
    {:else if info.filaments.length}
      <h3 class="sub">{t('Filamente im Projekt')}</h3>
      <div class="row wrap">
        {#each info.filaments as f}<span class="badge"><span class="swatch" style:background={f.color}></span>{f.type || t('Filament')}</span>{/each}
      </div>
    {/if}

    <h3 class="sub">{t('Angaben')}</h3>
    <dl class="kv">
      {#if info.designer}<dt>{t('Designer')}</dt><dd>{info.designer}</dd>{/if}
      {#if info.printerModel}<dt>{t('Drucker||einer')}</dt><dd>{info.printerModel}</dd>{/if}
      {#if info.nozzle}<dt>{t('Düse')}</dt><dd>{info.nozzle} mm</dd>{/if}
      {#if info.layerHeight}<dt>{t('Schichthöhe')}</dt><dd>{info.layerHeight} mm</dd>{/if}
      {#if info.application}<dt>{t('Erstellt mit')}</dt><dd>{info.application}</dd>{/if}
      <dt>{t('Größe')}</dt><dd>{bytes(entry.size)}</dd>
      <dt>{t('Geändert')}</dt><dd>{date(entry.modified, true)}</dd>
      {#if entry.note?.printed}<dt>{t('Gedruckt')}</dt><dd>{t('{n}×, zuletzt {d}', { n: entry.note.printed, d: date(entry.note.lastPrinted) })}</dd>{/if}
      {#if cost && cost.total > 0}<dt>{t('Kosten')}</dt><dd title={cost.estimated ? t('Teils mit dem Durchschnittspreis des Materials gerechnet') : ''}>{cost.estimated || cost.unknown ? t('etwa') + ' ' : ''}{money(cost.total, app.data.settings.currency)}<span class="faint small"> · {t('Material {x}', { x: money(cost.material, app.data.settings.currency) })}{cost.energy ? t(', Strom {x}', { x: money(cost.energy, app.data.settings.currency) }) : ''}</span></dd>{/if}
    </dl>

    <h3 class="sub">{t('Notizen')}</h3>
    <textarea class="input" rows="3" bind:value={note} oninput={saveNote} placeholder={t('z. B. Stützen nötig, mit 4 Wänden drucken')}></textarea>
    <input class="input tags" bind:value={tags} oninput={saveNote} placeholder={t('Schlagwörter, mit Komma getrennt')} />
    <input class="input tags" list="mm-projects" bind:value={project} oninput={saveNote} placeholder={t('Projekt, z. B. Gartenhaus')} />
    <datalist id="mm-projects">{#each knownProjects as p}<option value={p}></option>{/each}</datalist>

    {#if jobs.length}
      <h3 class="sub">{t('Bisherige Drucke')}</h3>
      <ul class="jobs">
        {#each jobs as j}
          <li>
            <span class="grow">{date(j.startedAt, true)}<br /><span class="faint small">{duration(j.durationSec)}</span></span>
            <span class="num">{grams(j.filaments.reduce((a, f) => a + f.grams, 0))}</span>
            <span class="badge" class:ok={j.result === 'finished' && !j.endOpen} class:bad={j.result === 'failed'}>{j.endOpen ? t('Ende offen') : resultLabel[j.result]}</span>
          </li>
        {/each}
      </ul>
    {/if}
  {/if}

  {#snippet footer()}
    <button class="btn sm" onclick={doRename}><Icon name="edit" size={15} /> {t('Umbenennen')}</button>
    <button class="btn sm" onclick={() => app.run('files.reveal', { path })}><Icon name="external" size={15} /> {t('Explorer')}</button>
    {#if entry?.location !== 'archive'}<button class="btn sm" onclick={doArchive}><Icon name="archive" size={15} /> {t('Archiv')}</button>{/if}
    <span class="grow"></span>
    <button class="btn sm danger" onclick={doRemove}><Icon name="trash" size={15} /></button>
  {/snippet}
</Drawer>

<style>
  .title {
    font-size: 19px;
    word-break: break-word;
  }
  .stage {
    position: relative;
    height: 300px;
    border-radius: var(--r-md);
    background: var(--bg-2);
    border: 1px solid var(--line);
    overflow: hidden;
    margin-top: 6px;
  }
  .stage > img {
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  .modes {
    position: absolute;
    top: 8px;
    right: 8px;
  }
  .plates {
    display: flex;
    gap: 6px;
    margin-top: 8px;
    overflow-x: auto;
    padding-bottom: 4px;
  }
  .pl {
    position: relative;
    width: 54px;
    height: 54px;
    flex: none;
    border-radius: 8px;
    border: 1px solid var(--line);
    background: var(--bg-2);
    padding: 2px;
    cursor: pointer;
    color: var(--muted);
  }
  .pl img {
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  .pl.on {
    border-color: var(--accent);
    box-shadow: 0 0 0 1px var(--accent);
  }
  .ns {
    position: absolute;
    top: 4px;
    right: 4px;
    width: 7px;
    height: 7px;
    border-radius: 50%;
    background: var(--faint);
  }
  .actions {
    display: flex;
    gap: 8px;
    margin: 14px 0;
    flex-wrap: wrap;
  }
  .fav {
    color: var(--accent-text);
  }
  .facts {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    border: 1px solid var(--line);
    border-radius: var(--r-md);
  }
  .facts > div {
    display: flex;
    flex-direction: column;
    padding: 10px 14px;
  }
  .facts > div + div {
    border-left: 1px solid var(--line);
  }
  .facts strong {
    font-family: var(--font-display);
    font-size: 17px;
  }
  .sub {
    margin: 20px 0 10px;
  }
  .note {
    display: flex;
    gap: 8px;
    align-items: flex-start;
    margin: 12px 0 0;
    font-size: 13px;
  }
  .warnline {
    color: var(--warn);
  }
  .needs,
  .jobs {
    list-style: none;
    margin: 0;
    padding: 0;
  }
  .needs li,
  .jobs li {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 9px 0;
    border-bottom: 1px solid var(--line);
  }
  .swatch.big {
    width: 22px;
    height: 22px;
  }
  .lnk {
    border: 0;
    background: none;
    padding: 0;
    color: var(--accent-text);
    cursor: pointer;
    font-weight: 560;
  }
  .wrap {
    flex-wrap: wrap;
    gap: 6px;
  }
  .tags {
    margin-top: 8px;
  }
</style>
