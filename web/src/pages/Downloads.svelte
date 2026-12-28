<script lang="ts">
  import { untrack } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import { slicerName } from '../lib/printers'
  import FileThumb from '../lib/components/FileThumb.svelte'
  import Places from '../lib/components/Places.svelte'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import FolderBar from '../lib/components/FolderBar.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import FileDrawer from '../dialogs/FileDrawer.svelte'
  import MovePicker from '../dialogs/MovePicker.svelte'
  import type { DownloadsInfo, FileEntry } from '../lib/types'
  import { shortDuration, grams, bytes, relative } from '../lib/util'
  import { displayName, moveTo, picker, remove } from '../lib/fileActions.svelte'
  import { t, tn } from '../lib/i18n.svelte'
  import { fileSec, fileGrams } from '../lib/insights'

  let data = $state<DownloadsInfo | null>(null)
  let query = $state('')
  let selected = $state<Set<string>>(new Set())
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)

  // Nur die Antwort der neuesten Abfrage zählt (nach einem Ordnerwechsel kam sonst die alte Liste zuletzt)
  let loadSeq = 0
  async function load() {
    const my = ++loadSeq
    try {
      const d = await call<DownloadsInfo>('downloads.list')
      if (my !== loadSeq) return
      data = d
      const paths = new Set(data.files.map((f) => f.path))
      selected = new Set([...selected].filter((p) => paths.has(p)))
    } catch (e) {
      app.error(e)
    }
  }

  // Nur bei geändertem Ordner neu laden, nicht bei jeder Speicherung (app.data wird dabei ersetzt)
  const folder = $derived(app.data.settings.downloadsFolder)
  // Doppelte suchen kostet auf dem NAS: nur neu laden, wenn sich im Download-Ordner etwas getan hat
  let lastFolder: string | undefined
  $effect(() => {
    app.filesVersion
    const f = folder
    untrack(() => {
      const norm = (p: string) => p.toLowerCase().replace(/\//g, '\\').replace(/\\+$/, '')
      const dl = data ? norm(data.folder) : ''
      // Auch Warteschlange und Archiv: dorthin kopierte Downloads gelten dann als „schon vorhanden“
      const s = app.data.settings
      const watched = [s.queueFolder, s.archiveFolder].filter(Boolean).map(norm)
      const touched = !dl || lastFolder !== f || app.changedDirs.length === 0 ||
        app.changedDirs.some((d) => { const x = norm(d); return x === dl || watched.some((w) => x === w || x.startsWith(w + '\\')) })
      lastFolder = f
      if (touched) load()
    })
  })

  const files = $derived.by(() => {
    const words = query.toLowerCase().split(/\s+/).filter(Boolean)
    return (data?.files ?? []).filter((f) => words.every((w) => f.name.toLowerCase().includes(w)))
  })
  // Nur, was gerade zu sehen ist: die Suche lässt die Markierung stehen, Aktionen dürfen Ausgeblendetes nicht mitnehmen
  const picked = $derived(files.filter((f) => selected.has(f.path)).map((f) => f.path))
  const dupWhere = (p: string) => {
    const s = app.data.settings
    const low = p.toLowerCase()
    if (s.archiveFolder && low.startsWith(s.archiveFolder.toLowerCase())) return t('schon im Archiv')
    if (s.queueFolder && low.startsWith(s.queueFolder.toLowerCase())) return t('schon in der Warteschlange')
    return t('schon vorhanden')
  }
  const isNew = (f: FileEntry) => Date.now() - new Date(f.modified).getTime() < 24 * 3600_000

  function toggle(p: string) {
    const next = new Set(selected)
    if (next.has(p)) next.delete(p)
    else next.add(p)
    selected = next
  }

  // Ein Doppelklick schickte dieselben Dateien zweimal los (Fehlermeldung oder „X (2).3mf“ in der Warteschlange)
  let taking = false
  async function toQueue(paths: string[]) {
    if (taking) return
    taking = true
    try {
      const r = await app.run<string[]>('downloads.take', { paths, target: 'queue' })
      if (!r) return
      app.toast(tn(r.length, 'Datei in der Warteschlange', '{n} Dateien in der Warteschlange'), 'ok', { label: t('Anzeigen'), run: () => app.go('queue') })
      selected = new Set()
      app.loadRoots()
      await load()
    } finally {
      taking = false
    }
  }

  function toArchive(paths: string[]) {
    moveTo(paths, false, () => {
      selected = new Set()
      app.loadRoots()
      load()
    })
  }

  async function del(paths: string[]) {
    await remove(paths)
    selected = new Set()
    load()
  }

  function context(ev: MouseEvent, f: FileEntry) {
    ev.preventDefault()
    const paths = selected.has(f.path) ? picked : [f.path]
    const many = paths.length > 1
    menu = {
      x: ev.clientX,
      y: ev.clientY,
      items: [
        { label: t('Details'), icon: 'eye', run: () => (app.fileDrawer = f.path), disabled: many },
        { label: t('In {slicer} öffnen', { slicer: slicerName(app.data.settings.slicerPath) }), icon: 'external', run: () => app.run('files.slicer', { path: f.path }), disabled: many },
        { sep: true },
        { label: many ? t('{n} in die Warteschlange', { n: paths.length }) : t('In die Warteschlange'), icon: 'queue', run: () => toQueue(paths) },
        { label: t('Ins Archiv verschieben …'), icon: 'folder', run: () => toArchive(paths) },
        { label: t('Im Explorer zeigen'), icon: 'external', run: () => app.run('files.reveal', { path: f.path }), disabled: many },
        { sep: true },
        { label: many ? t('{n} in den Papierkorb', { n: paths.length }) : t('In den Papierkorb'), icon: 'trash', danger: true, run: () => del(paths) },
      ],
    }
  }
</script>

<section class="page" style:--page-w="1760px">
  <header class="page-head">
    <PageTabs group="prints" />
  </header>
  <div class="page-tools">
    <div class="search">
      <Icon name="search" size={16} />
      <input class="input" placeholder={t('Downloads durchsuchen')} bind:value={query} />
    </div>
    <label class="check small">
      <input type="checkbox" checked={app.data.settings.notifyDownloads} onchange={(e) => app.saveSettings({ notifyDownloads: (e.target as HTMLInputElement).checked })} />
      {t('Bei neuen Druckdateien melden')}
    </label>
  </div>

  <div class="split">
    <Places current="downloads" ongo={(p) => { app.filesPath = p; app.go('files') }} oncoll={(kind, name) => { app.filesColl = { kind, name }; app.go('files') }} />
    <div class="content">
      <div class="dtop">
    <FolderBar
      label={t('Download-Ordner')}
      path={app.data.settings.downloadsFolder}
      fallback={data?.system ?? ''}
      onchange={async (p) => { await app.saveSettings({ downloadsFolder: p }); load() }}
      onreset={async () => { await app.saveSettings({ downloadsFolder: '' }); load() }}
    />
    <span class="grow"></span>
    {#if files.length > 1}
      <button class="btn sm ghost" onclick={() => toQueue(files.map((f) => f.path))}><Icon name="queue" size={15} /> {t('Alle in die Warteschlange')}</button>
    {/if}
      </div>
      <div class="scroll">
    {#if data && data.files.length === 0}
      <div class="empty big">
        <Icon name="download" size={34} />
        <h3>{t('Keine Druckdateien in den Downloads')}</h3>
        <p>{t('Lädst du ein Modell von MakerWorld, Printables oder Thingiverse herunter, erscheint es hier. Von hier aus legst du es mit einem Klick in die Warteschlange oder ins Archiv.')}</p>
      </div>
    {:else if data && files.length === 0}
      <div class="empty"><h3>{t('Nichts passt zu „{q}“', { q: query })}</h3></div>
    {:else}
      <ul class="list">
        {#each files as f (f.path)}
          <li class="item" class:sel={selected.has(f.path)} oncontextmenu={(ev) => context(ev, f)}>
            <input type="checkbox" class="pick" checked={selected.has(f.path)} onchange={() => toggle(f.path)} aria-label={t('Auswählen')} />
            <button class="thumb" onclick={() => (app.fileDrawer = f.path)} aria-label={t('Details')}><FileThumb entry={f} /></button>
            <div class="txt">
              <button class="nm ellipsis" onclick={() => (app.fileDrawer = f.path)}>{displayName(f)}{#if isNew(f)}<span class="badge accent">{t('neu')}</span>{/if}{#if f.duplicate}<span class="badge warn" title={t('Gleicher Inhalt: {path}', { path: f.duplicate })}><Icon name="copy" size={11} /> {dupWhere(f.duplicate)}</span>{/if}</button>
              <div class="meta muted small num">
                <span>{f.ext.toUpperCase()}</span>
                {#if fileSec(f)}<span><Icon name="clock" size={13} /> {shortDuration(fileSec(f))}</span>{/if}
                {#if fileGrams(f)}<span><Icon name="weight" size={13} /> {grams(fileGrams(f), 1)}</span>{/if}
                {#if f.info?.plates && f.info.plates.length > 1}<span><Icon name="layers" size={13} /> {t('{n} Platten', { n: f.info.plates.length })}</span>{/if}
                {#if f.info?.error}<span class="warn" title={f.info.error}>{t('nicht lesbar')}</span>{:else if f.kind === '3mf' && !f.info?.sliced}<span class="warn">{t('nicht geslict')}</span>{/if}
                <span>{bytes(f.size)}</span>
                <span title={f.modified}>{t('geladen {when}', { when: relative(f.modified) })}</span>
              </div>
            </div>
            <div class="acts">
              <button class="btn sm primary" onclick={() => toQueue([f.path])}><Icon name="queue" size={15} /> {t('Warteschlange')}</button>
              <button class="btn sm" onclick={() => toArchive([f.path])}><Icon name="folder" size={15} /> {t('Archiv …')}</button>
              <button class="btn sm ghost icon" title={t('Weitere Aktionen')} onclick={(ev) => context(ev, f)}><Icon name="more" size={16} /></button>
            </div>
          </li>
        {/each}
      </ul>
    {/if}
      </div>
    </div>
  </div>

  {#if picked.length > 0}
    <div class="bulk">
      <strong>{t('{n} ausgewählt', { n: picked.length })}</strong>
      <button class="btn sm ghost" onclick={() => (selected = new Set(files.map((f) => f.path)))}>{t('Alle')}</button>
      <span class="grow"></span>
      <button class="btn sm primary" onclick={() => toQueue(picked)}><Icon name="queue" size={15} /> {t('In die Warteschlange')}</button>
      <button class="btn sm" onclick={() => toArchive(picked)}><Icon name="folder" size={15} /> {t('Ins Archiv …')}</button>
      <button class="btn sm danger" onclick={() => del(picked)}><Icon name="trash" size={15} /> {t('Löschen')}</button>
      <button class="btn sm ghost icon" onclick={() => (selected = new Set())} aria-label={t('Auswahl aufheben')}><Icon name="close" size={15} /></button>
    </div>
  {/if}

  {#if app.fileDrawer}<FileDrawer path={app.fileDrawer} onchanged={load} />{/if}
  {#if picker.open}<MovePicker onmoved={load} />{/if}
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}

<style>
  .page {
    position: relative;
  }
  .check {
    display: flex;
    align-items: center;
    gap: 7px;
    margin-left: auto;
    color: var(--muted);
    cursor: pointer;
  }
  .split {
    flex: 1;
    min-height: 0;
    display: grid;
    grid-template-columns: 220px 1fr;
    padding: 0 calc(var(--page-pad) - 28px) 0 var(--page-pad);
  }
  .content {
    min-width: 0;
    min-height: 0;
    display: flex;
    flex-direction: column;
    border-top-left-radius: var(--r-lg);
    border: 1px solid var(--line);
    border-right: 0;
    border-bottom: 0;
    background: var(--bg-2);
  }
  .dtop {
    display: flex;
    align-items: center;
    gap: 8px;
    min-height: 50px;
    padding: 7px 14px;
    border-bottom: 1px solid var(--line);
  }
  .scroll {
    flex: 1;
    min-height: 0;
    overflow: auto;
    padding: 14px;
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
    padding: 10px 12px;
    border: 1px solid var(--line);
    border-radius: var(--r-md);
    background: var(--panel);
  }
  .item.sel {
    border-color: var(--accent);
    box-shadow: 0 0 0 1px var(--accent) inset;
  }
  .pick {
    width: 17px;
    height: 17px;
    accent-color: var(--accent);
  }
  .thumb {
    width: 72px;
    height: 72px;
    flex: none;
    border-radius: 10px;
    overflow: hidden;
    background: var(--raised);
    border: 1px solid var(--line);
  }
  .txt {
    flex: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
    gap: 5px;
  }
  .nm {
    display: flex;
    align-items: center;
    gap: 8px;
    font-weight: 650;
    font-size: 14.5px;
    text-align: left;
    max-width: 100%;
  }
  .nm:hover {
    color: var(--accent-text);
  }
  .meta {
    display: flex;
    flex-wrap: wrap;
    gap: 4px 14px;
  }
  .meta span {
    display: inline-flex;
    align-items: center;
    gap: 4px;
  }
  .warn {
    color: var(--warn);
  }
  .acts {
    display: flex;
    gap: 6px;
    flex: none;
  }
  .bulk {
    position: absolute;
    left: 50%;
    bottom: 22px;
    transform: translateX(-50%);
    display: flex;
    align-items: center;
    gap: 8px;
    width: min(820px, calc(100% - 56px));
    padding: 8px 8px 8px 16px;
    border-radius: var(--r-md);
    background: var(--raised);
    border: 1px solid var(--line-2);
    box-shadow: var(--shadow);
    z-index: 30;
  }
</style>
