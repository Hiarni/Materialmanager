<script lang="ts">
  import { untrack } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import FileThumb from '../lib/components/FileThumb.svelte'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import FolderBar from '../lib/components/FolderBar.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import FileDrawer from '../dialogs/FileDrawer.svelte'
  import MovePicker from '../dialogs/MovePicker.svelte'
  import type { DownloadsInfo, FileEntry } from '../lib/types'
  import { shortDuration, grams, bytes, relative } from '../lib/util'
  import { displayName, moveTo, picker, remove } from '../lib/fileActions.svelte'

  let data = $state<DownloadsInfo | null>(null)
  let query = $state('')
  let selected = $state<Set<string>>(new Set())
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)

  async function load() {
    try {
      data = await call<DownloadsInfo>('downloads.list')
      const paths = new Set(data.files.map((f) => f.path))
      selected = new Set([...selected].filter((p) => paths.has(p)))
    } catch (e) {
      app.error(e)
    }
  }

  $effect(() => {
    app.filesVersion
    app.data.settings.downloadsFolder
    untrack(load)
  })

  const files = $derived.by(() => {
    const words = query.toLowerCase().split(/\s+/).filter(Boolean)
    return (data?.files ?? []).filter((f) => words.every((w) => f.name.toLowerCase().includes(w)))
  })
  const dupWhere = (p: string) => {
    const s = app.data.settings
    const low = p.toLowerCase()
    if (s.archiveFolder && low.startsWith(s.archiveFolder.toLowerCase())) return 'schon im Archiv'
    if (s.queueFolder && low.startsWith(s.queueFolder.toLowerCase())) return 'schon in der Warteschlange'
    return 'schon vorhanden'
  }
  const isNew = (f: FileEntry) => Date.now() - new Date(f.modified).getTime() < 24 * 3600_000

  function toggle(p: string) {
    const next = new Set(selected)
    if (next.has(p)) next.delete(p)
    else next.add(p)
    selected = next
  }

  async function toQueue(paths: string[]) {
    const r = await app.run<string[]>('downloads.take', { paths, target: 'queue' })
    if (!r) return
    app.toast(`${r.length === 1 ? 'Datei' : r.length + ' Dateien'} in der Warteschlange`, 'ok', { label: 'Anzeigen', run: () => app.go('queue') })
    selected = new Set()
    app.loadRoots()
    load()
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
    const paths = selected.has(f.path) ? [...selected] : [f.path]
    const many = paths.length > 1
    menu = {
      x: ev.clientX,
      y: ev.clientY,
      items: [
        { label: 'Details', icon: 'eye', run: () => (app.fileDrawer = f.path), disabled: many },
        { label: 'In Bambu Studio öffnen', icon: 'external', run: () => app.run('files.slicer', { path: f.path }), disabled: many },
        { sep: true },
        { label: many ? `${paths.length} in die Warteschlange` : 'In die Warteschlange', icon: 'queue', run: () => toQueue(paths) },
        { label: 'Ins Archiv verschieben …', icon: 'folder', run: () => toArchive(paths) },
        { label: 'Im Explorer zeigen', icon: 'external', run: () => app.run('files.reveal', { path: f.path }), disabled: many },
        { sep: true },
        { label: many ? `${paths.length} in den Papierkorb` : 'In den Papierkorb', icon: 'trash', danger: true, run: () => del(paths) },
      ],
    }
  }
</script>

<section class="page">
  <header class="page-head">
    <PageTabs group="prints" />
    <span class="grow"></span>
    {#if files.length > 1}
      <button class="btn" onclick={() => toQueue(files.map((f) => f.path))}><Icon name="queue" size={16} /> Alle in die Warteschlange</button>
    {/if}
  </header>
  <div class="page-tools">
    <FolderBar
      label="Download-Ordner"
      path={app.data.settings.downloadsFolder}
      fallback={data?.system ?? ''}
      onchange={(p) => app.saveSettings({ downloadsFolder: p })}
      onreset={() => app.saveSettings({ downloadsFolder: '' })}
    />
    <div class="search">
      <Icon name="search" size={16} />
      <input class="input" placeholder="Downloads durchsuchen" bind:value={query} />
    </div>
    <label class="check small">
      <input type="checkbox" checked={app.data.settings.notifyDownloads} onchange={(e) => app.saveSettings({ notifyDownloads: (e.target as HTMLInputElement).checked })} />
      Bei neuen Druckdateien melden
    </label>
  </div>

  <div class="page-body">
    {#if data && data.files.length === 0}
      <div class="empty big">
        <Icon name="download" size={34} />
        <h3>Keine Druckdateien in den Downloads</h3>
        <p>Lädst du ein Modell von MakerWorld, Printables oder Thingiverse herunter, erscheint es hier. Von hier aus legst du es mit einem Klick in die Warteschlange oder ins Archiv.</p>
      </div>
    {:else if data && files.length === 0}
      <div class="empty"><h3>Nichts passt zu „{query}“</h3></div>
    {:else}
      <ul class="list">
        {#each files as f (f.path)}
          <li class="item" class:sel={selected.has(f.path)} oncontextmenu={(ev) => context(ev, f)}>
            <input type="checkbox" class="pick" checked={selected.has(f.path)} onchange={() => toggle(f.path)} aria-label="Auswählen" />
            <button class="thumb" onclick={() => (app.fileDrawer = f.path)} aria-label="Details"><FileThumb entry={f} /></button>
            <div class="txt">
              <button class="nm ellipsis" onclick={() => (app.fileDrawer = f.path)}>{displayName(f)}{#if isNew(f)}<span class="badge accent">neu</span>{/if}{#if f.duplicate}<span class="badge warn" title={`Gleicher Inhalt: ${f.duplicate}`}><Icon name="copy" size={11} /> {dupWhere(f.duplicate)}</span>{/if}</button>
              <div class="meta muted small num">
                <span>{f.ext.toUpperCase()}</span>
                {#if f.info?.printSec}<span><Icon name="clock" size={13} /> {shortDuration(f.info.printSec)}</span>{/if}
                {#if f.info?.grams}<span><Icon name="weight" size={13} /> {grams(f.info.grams, 1)}</span>{/if}
                {#if f.info?.plates && f.info.plates.length > 1}<span><Icon name="layers" size={13} /> {f.info.plates.length} Platten</span>{/if}
                {#if f.kind === '3mf' && !f.info?.sliced}<span class="warn">nicht geslict</span>{/if}
                <span>{bytes(f.size)}</span>
                <span title={f.modified}>geladen {relative(f.modified)}</span>
              </div>
            </div>
            <div class="acts">
              <button class="btn sm primary" onclick={() => toQueue([f.path])}><Icon name="queue" size={15} /> Warteschlange</button>
              <button class="btn sm" onclick={() => toArchive([f.path])}><Icon name="folder" size={15} /> Archiv …</button>
              <button class="btn sm ghost icon" title="Weitere Aktionen" onclick={(ev) => context(ev, f)}><Icon name="more" size={16} /></button>
            </div>
          </li>
        {/each}
      </ul>
    {/if}
  </div>

  {#if selected.size > 0}
    <div class="bulk">
      <strong>{selected.size} ausgewählt</strong>
      <button class="btn sm ghost" onclick={() => (selected = new Set(files.map((f) => f.path)))}>Alle</button>
      <span class="grow"></span>
      <button class="btn sm primary" onclick={() => toQueue([...selected])}><Icon name="queue" size={15} /> In die Warteschlange</button>
      <button class="btn sm" onclick={() => toArchive([...selected])}><Icon name="folder" size={15} /> Ins Archiv …</button>
      <button class="btn sm danger" onclick={() => del([...selected])}><Icon name="trash" size={15} /> Löschen</button>
      <button class="btn sm ghost icon" onclick={() => (selected = new Set())} aria-label="Auswahl aufheben"><Icon name="close" size={15} /></button>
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
    color: var(--accent);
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
