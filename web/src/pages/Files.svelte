<script lang="ts">
  import { untrack } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call, callWithFiles } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import FileThumb from '../lib/components/FileThumb.svelte'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import FileDrawer from '../dialogs/FileDrawer.svelte'
  import MovePicker from '../dialogs/MovePicker.svelte'
  import PageTabs from '../lib/components/PageTabs.svelte'
  import DataTable, { type Column } from '../lib/components/DataTable.svelte'
  import type { FileEntry, Listing } from '../lib/types'
  import { fileMenu, rename, remove, newFolder, enqueue, picker, displayName, moveTo, reportDuplicates } from '../lib/fileActions.svelte'
  import { renderThumb } from '../lib/render3d'
  import { shortDuration, grams, bytes, date, debounce, money } from '../lib/util'
  import { averagePrices, fileCost, plateOf, fileSec, fileGrams } from '../lib/insights'
  import { t, tn } from '../lib/i18n.svelte'

  const firstLib = $derived(app.roots.find((r) => r.kind === 'library')?.path ?? app.roots[0]?.path ?? '')
  let path = $state(app.filesPath ?? '')
  let listing = $state<Listing | null>(null)
  let results = $state<FileEntry[] | null>(null)
  let query = $state('')
  let kind = $state('')
  let sort = $state<'name' | 'date' | 'size' | 'time'>('date')
  let error = $state('')
  let loading = $state(false)
  let selected = $state<Set<string>>(new Set())
  let anchor: string | null = null
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)
  let dropTarget = $state<string | null>(null)
  let rendering = $state<Set<string>>(new Set())
  let history: string[] = []

  // ---- Projekte und Schlagwörter
  type Coll = { name: string; count: number }
  let colls = $state<{ projects: Coll[]; tags: Coll[] }>({ projects: [], tags: [] })
  let coll = $state<{ kind: 'project' | 'tag'; name: string } | null>(null)
  async function loadColls() {
    try { colls = await call('files.collections') } catch { /* ohne Projekte weiter */ }
  }
  $effect(() => {
    app.filesVersion
    app.data.fileProjects
    untrack(loadColls)
  })
  // Nur die Antwort der letzten Anfrage zählt (Suche oder Projekt), eine langsamere ältere wird verworfen
  let searchSeq = 0
  async function openColl(kind: 'project' | 'tag', name: string) {
    coll = { kind, name }
    query = ''
    const my = ++searchSeq
    const r = await call<FileEntry[]>('files.inCollection', kind === 'project' ? { project: name } : { tag: name })
    if (my === searchSeq) results = r
  }
  async function renameColl() {
    if (!coll) return
    const n = await app.prompt(coll.kind === 'project' ? t('Projekt umbenennen') : t('Schlagwort umbenennen'), t('Leer lassen entfernt es von allen Dateien'), coll.name, t('Speichern'), undefined, true)
    if (n == null) return
    await app.run('files.renameCollection', { kind: coll.kind, from: coll.name, to: n.trim() }, n.trim() ? t('Umbenannt') : t('Entfernt'))
    await loadColls()
    if (n.trim()) openColl(coll.kind, n.trim())
    else { coll = null; results = null }
  }
  const avg = $derived(averagePrices(app.data.spools))
  const costOf = (e: FileEntry) => {
    if (e.isDir || !e.info) return null
    const p = plateOf(e)
    return fileCost((p?.filaments ?? e.info.filaments).filter((f) => f.grams > 0), p?.printSec ?? e.info.printSec, app.data.spools, app.data.settings, avg)
  }

  const view = $derived(app.data.settings.fileView)
  const tsize = $derived(app.data.settings.thumbSize)

  $effect(() => {
    if (!path && firstLib) path = firstLib
  })

  async function load(p = path) {
    if (!p) return
    loading = true
    try {
      const r = await call<Listing>('files.list', { path: p })
      if (p !== path) return // inzwischen anderer Ordner offen
      listing = r
      error = ''
    } catch (e: any) {
      if (p !== path) return
      error = e?.message ?? String(e)
      listing = null
    } finally {
      if (p === path) loading = false
    }
  }

  $effect(() => {
    const p = path
    app.filesPath = p
    untrack(() => {
      selected = new Set()
      load(p)
    })
  })

  // Änderungen im Dateisystem (Explorer, Slicer, Druckende)
  $effect(() => {
    app.filesVersion
    untrack(refresh)
  })

  // Was gerade zu sehen ist neu laden: offenes Projekt, Suche oder Ordner
  function refresh() {
    if (query.trim() || kind) runSearch()   // eine Suche oder ein Typfilter bleibt stehen
    else if (coll) openColl(coll.kind, coll.name)
    load()   // auch hinter Suche oder Projekt: danach ist der Ordner wieder zu sehen
  }

  const runSearch = debounce(async () => {
    const q = query.trim()
    // Leeres Suchfeld bei offenem Projekt: wieder dessen Dateien zeigen (eine laufende Suche verfällt)
    if (!q && coll) {
      openColl(coll.kind, coll.name)
      return
    }
    const my = ++searchSeq
    if (!q && !kind) {
      results = null
      return
    }
    try {
      const r = await call<FileEntry[]>('files.search', { query: q, kind: kind || null })
      if (my === searchSeq) results = r
    } catch (e) {
      app.error(e)
    }
  }, 220)

  $effect(() => {
    query
    kind
    untrack(() => runSearch())
  })

  /** Suche, Filter und Projekt verlassen: sonst stünden im neuen Ordner weiter deren Treffer. */
  function leaveSearch() {
    searchSeq++   // eine noch laufende Anfrage gehört nicht mehr zu diesem Ordner
    coll = null
    results = null
    query = ''
    kind = ''
  }

  function go(p: string) {
    leaveSearch()
    if (p === path) return
    history.push(path)
    path = p
  }

  function back() {
    const p = history.pop()
    if (!p) return
    leaveSearch()
    path = p
  }

  const entries = $derived.by(() => {
    const files = results ?? listing?.files ?? []
    const list = files.filter((f) => !kind || f.kind === kind)
    const cmp: Record<string, (a: FileEntry, b: FileEntry) => number> = {
      name: (a, b) => a.name.localeCompare(b.name, 'de', { numeric: true }),
      date: (a, b) => b.modified.localeCompare(a.modified),
      size: (a, b) => b.size - a.size,
      time: (a, b) => fileSec(b) - fileSec(a),
    }
    return [...list].sort(cmp[sort])
  })
  const folders = $derived(results ? [] : (listing?.folders ?? []))
  const all = $derived([...folders, ...entries])
  // Nur, was gerade zu sehen ist: eine Suche lässt die Markierung stehen, Aktionen dürfen Ausgeblendetes nicht mitnehmen
  const picked = $derived(all.filter((e) => selected.has(e.path)).map((e) => e.path))
  // Kosten einmal je Liste: im Sortieren und in jeder Zelle neu gerechnet fror die Ansicht bei tausenden Dateien ein
  const costs = $derived(new Map(all.map((e) => [e.path, costOf(e)])))
  const costFor = (e: FileEntry) => (costs.has(e.path) ? costs.get(e.path)! : costOf(e))

  // STL/OBJ-Vorschaubilder im Hintergrund rendern; überschriebene Dateien (neu aus dem CAD) noch einmal
  const renderKey = (e: FileEntry) => `${e.path}|${e.modified}|${e.size}`
  $effect(() => {
    const todo = entries.filter((e) => e.needsRender && !e.thumb && !rendering.has(renderKey(e))).slice(0, 40)
    untrack(() => {
      for (const e of todo) {
        rendering.add(renderKey(e))
        rendering = new Set(rendering)
        renderThumb(e.path)
          .then((data) => call<string>('files.saveThumb', { path: e.path, data }))
          .then((url) => {
            e.thumb = url
            e.needsRender = false
            if (listing) listing = { ...listing }
            if (results) results = [...results]
          })
          .catch(() => (e.needsRender = false))
      }
    })
  })

  function click(ev: MouseEvent, e: FileEntry, order: FileEntry[] = all) {
    if (ev.ctrlKey) {
      const n = new Set(selected)
      n.has(e.path) ? n.delete(e.path) : n.add(e.path)
      selected = n
    // Erste Datei nicht mehr zu sehen (Filter, anderer Ordner): wie ein normaler Klick, sonst wäre die Auswahl leer
    } else if (ev.shiftKey && anchor && order.some((x) => x.path === anchor)) {
      const ids = order.map((x) => x.path)
      const a = ids.indexOf(anchor), b = ids.indexOf(e.path)
      selected = new Set(ids.slice(Math.min(a, b), Math.max(a, b) + 1))
    } else {
      selected = new Set([e.path])
      anchor = e.path
    }
  }

  function open(e: FileEntry) {
    if (e.isDir) go(e.path)
    else app.fileDrawer = e.path
  }

  function context(ev: MouseEvent, e: FileEntry) {
    ev.preventDefault()
    if (!selected.has(e.path)) selected = new Set([e.path])
    menu = { x: ev.clientX, y: ev.clientY, items: fileMenu(e, picked, { onOpen: () => open(e), onChanged: refresh }) }
  }

  function bgContext(ev: MouseEvent) {
    if ((ev.target as HTMLElement).closest('.tile, tr')) return
    ev.preventDefault()
    menu = {
      x: ev.clientX,
      y: ev.clientY,
      items: [
        { label: t('Neuer Ordner'), icon: 'folderPlus', run: () => newFolder(path), disabled: !!results },
        { label: t('Dateien hinzufügen …'), icon: 'upload', run: importDialog, disabled: !!results },
        { label: t('Im Explorer öffnen'), icon: 'external', run: () => app.run('files.reveal', { path }) },
        { sep: true },
        { label: t('Aktualisieren'), icon: 'refresh', run: () => refresh() },
      ],
    }
  }

  async function importDialog() {
    const files = await app.run<string[] | null>('dialog.file', { title: t('Dateien hinzufügen'), multi: true, filter: t('3D-Dateien') + '|*.3mf;*.stl;*.obj;*.step;*.stp;*.gcode|' + t('Alle Dateien') + '|*.*' })
    if (files?.length) {
      const r = await app.run<string[]>('files.import', { target: path, paths: files }, tn(files.length, '{n} Datei hinzugefügt', '{n} Dateien hinzugefügt'))
      refresh()
      if (r) reportDuplicates(r)
    }
  }

  // ---------------------------------------------------------------- Ziehen und Ablegen

  function dragStart(ev: DragEvent, e: FileEntry) {
    if (!selected.has(e.path)) selected = new Set([e.path])
    ev.dataTransfer!.setData('application/x-mm-paths', JSON.stringify(picked))
    ev.dataTransfer!.effectAllowed = 'copyMove'
  }

  function dragOverTarget(ev: DragEvent, target: string) {
    const types = ev.dataTransfer?.types ?? []
    if (!types.includes('application/x-mm-paths') && !types.includes('Files')) return
    ev.preventDefault()
    ev.stopPropagation()
    ev.dataTransfer!.dropEffect = ev.ctrlKey ? 'copy' : 'move'
    dropTarget = target
  }

  async function dropOn(ev: DragEvent, target: string) {
    ev.preventDefault()
    ev.stopPropagation()
    dropTarget = null
    const internal = ev.dataTransfer?.getData('application/x-mm-paths')
    if (internal) {
      const paths: string[] = JSON.parse(internal).filter((p: string) => p !== target)
      if (!paths.length) return
      if (target === 'queue') return enqueue(paths)
      await app.run(ev.ctrlKey ? 'files.copy' : 'files.move', { paths, target }, ev.ctrlKey ? t('Kopiert') : t('Verschoben'))
      refresh()
      return
    }
    const files = Array.from(ev.dataTransfer?.files ?? [])
    if (!files.length) return
    try {
      const r = target === 'queue'
        ? await callWithFiles<string[]>('files.import', { queue: true }, files)
        : await callWithFiles<string[]>('files.import', { target }, files)
      app.toast(tn(r.length, '{n} Datei übernommen', '{n} Dateien übernommen'), 'ok')
      refresh()
      reportDuplicates(r)
    } catch (e) {
      app.error(e)
    }
  }

  function keydown(ev: KeyboardEvent) {
    const el = ev.target as HTMLElement | null
    // In Eingabe- und Auswahlfeldern gehören Entf und Rücktaste dem Feld, nicht der Dateiliste
    if (el && (['INPUT', 'SELECT', 'TEXTAREA'].includes(el.tagName) || el.isContentEditable) || app.fileDrawer || menu || document.querySelector('.backdrop')) return
    // Schon behandelt (Etikett-Scanner öffnet eine Spule) oder Spulen-Schublade offen: Entf und Enter gehören nicht der Dateiliste
    if (ev.defaultPrevented || app.spoolDrawer) return
    const sel = all.filter((e) => selected.has(e.path))
    if (ev.key === 'Delete' && sel.length) remove(sel.map((e) => e.path)).then((ok) => { if (ok) refresh() })
    else if (ev.key === 'F2' && sel.length === 1) rename(sel[0]).then(() => refresh())
    else if (ev.key === 'Enter' && sel.length === 1) open(sel[0])
    else if (ev.key === 'Backspace') back()
    else if (ev.key === 'a' && ev.ctrlKey) {
      selected = new Set(all.map((e) => e.path))
      ev.preventDefault()
    } else if (ev.key === 'Escape') selected = new Set()
  }

  async function addLibrary() {
    const p = await app.run<string | null>('dialog.folder', { title: t('Ordner zur Bibliothek hinzufügen') })
    if (!p) return
    const name = p.split('\\').filter(Boolean).pop() ?? p
    const libs = [...app.data.settings.libraries, { id: Math.random().toString(16).slice(2, 14), name, path: p }]
    await app.saveSettings({ libraries: libs })
    await app.loadRoots()
    go(p)
  }

  const rootIcon: Record<string, string> = { queue: 'queue', archive: 'archive', library: 'folder' }
  // Spalten der Listenansicht (wählbar, Breite ziehbar, Sortierung per Klick auf den Kopf)
  const dirsFirst = (f: (a: FileEntry, b: FileEntry) => number) => (a: FileEntry, b: FileEntry) => Number(b.isDir) - Number(a.isDir) || f(a, b)
  const fileCols: Column<FileEntry>[] = [
    { id: 'thumb', label: '', width: 54, fixed: true },
    { id: 'name', label: t('Name'), fixed: true, sort: dirsFirst((a, b) => a.name.localeCompare(b.name)) },
    { id: 'filament', label: t('Filament'), width: 120 },
    { id: 'types', label: t('Material'), width: 120, hidden: true },
    { id: 'time', label: t('Druckzeit'), width: 100, align: 'right', sort: dirsFirst((a, b) => fileSec(a) - fileSec(b)) },
    { id: 'grams', label: t('Gewicht'), width: 90, align: 'right', sort: dirsFirst((a, b) => fileGrams(a) - fileGrams(b)) },
    { id: 'plates', label: t('Platten'), width: 80, align: 'right', hidden: true },
    { id: 'printer', label: t('Drucker||einer'), width: 100, hidden: true },
    { id: 'cost', label: t('Kosten'), width: 90, align: 'right', sort: dirsFirst((a, b) => (costFor(a)?.total ?? 0) - (costFor(b)?.total ?? 0)) },
    { id: 'project', label: t('Projekt'), width: 140, sort: dirsFirst((a, b) => (a.note?.project ?? '').localeCompare(b.note?.project ?? '')) },
    { id: 'printed', label: t('Gedruckt'), width: 90, align: 'right', hidden: true, sort: dirsFirst((a, b) => (a.note?.printed ?? 0) - (b.note?.printed ?? 0)) },
    { id: 'note', label: t('Notiz und Schlagworte'), width: 200, hidden: true },
    { id: 'ext', label: t('Typ'), width: 80, hidden: true },
    { id: 'modified', label: t('Geändert'), width: 150, sort: dirsFirst((a, b) => a.modified.localeCompare(b.modified)) },
    { id: 'size', label: t('Größe'), width: 100, align: 'right', sort: dirsFirst((a, b) => a.size - b.size) },
  ]

  const currentRoot = $derived(app.roots.filter((r) => path.toLowerCase().startsWith(r.path.toLowerCase())).sort((a, b) => b.path.length - a.path.length)[0])
</script>

<svelte:window onkeydown={keydown} />

<section class="page files" style:--tile="{tsize}px" style:--page-w="1760px">
  <header class="page-head">
    <PageTabs group="prints" />
    <span class="grow"></span>
    <div class="seg">
      <button class:on={view === 'grid'} onclick={() => app.saveSettings({ fileView: 'grid' })} title={t('Kacheln')}><Icon name="grid" size={16} /></button>
      <button class:on={view === 'list'} onclick={() => app.saveSettings({ fileView: 'list' })} title={t('Liste')}><Icon name="list" size={16} /></button>
    </div>
    {#if view === 'grid'}
      <input class="zoom" type="range" min="120" max="320" step="10" value={tsize} onchange={(e) => app.saveSettings({ thumbSize: Number((e.target as HTMLInputElement).value) })} aria-label={t('Größe der Vorschaubilder')} title={t('Größe der Vorschaubilder')} />
    {/if}
  </header>
  <div class="page-tools">
    <div class="search">
      <Icon name="search" size={16} />
      <input class="input" placeholder={t('In allen Ordnern suchen')} bind:value={query} />
    </div>
    <select class="input narrow" bind:value={kind} aria-label={t('Dateityp')}>
      <option value="">{t('Alle Typen')}</option>
      <option value="3mf">3MF</option>
      <option value="stl">STL</option>
      <option value="obj">OBJ</option>
      <option value="step">STEP</option>
      <option value="gcode">G-Code</option>
    </select>
    <select class="input narrow" bind:value={sort} aria-label={t('Sortierung')}>
      <option value="date">{t('Neueste zuerst')}</option>
      <option value="name">{t('Name')}</option>
      <option value="time">{t('Längste Druckzeit')}</option>
      <option value="size">{t('Größe')}</option>
    </select>
  </div>

  <div class="split">
    <aside class="places">
      {#each app.roots as r (r.id)}
        <button
          class="place"
          class:gap={r.kind === 'queue'}
          class:on={currentRoot?.id === r.id && !results}
          class:drop={dropTarget === r.path || (r.kind === 'queue' && dropTarget === 'queue')}
          onclick={() => go(r.path)}
          ondragover={(e) => dragOverTarget(e, r.kind === 'queue' ? 'queue' : r.path)}
          ondragleave={() => (dropTarget = null)}
          ondrop={(e) => dropOn(e, r.kind === 'queue' ? 'queue' : r.path)}
          title={r.path}
        >
          <Icon name={rootIcon[r.kind]} size={17} />
          <span class="grow ellipsis">{t(r.name)}</span>
          {#if !r.exists}<Icon name="alert" size={14} class="warn" />{:else}<span class="faint small num">{r.count}</span>{/if}
        </button>
      {/each}
      <button class="place add" onclick={addLibrary}><Icon name="plus" size={16} /><span>{t('Ordner hinzufügen')}</span></button>
      {#if colls.projects.length}
        <h4 class="phead">{t('Projekte')}</h4>
        {#each colls.projects as p (p.name)}
          <button class="place" class:on={coll?.kind === 'project' && coll.name === p.name} onclick={() => openColl('project', p.name)}>
            <Icon name="folder2" size={16} /><span class="grow ellipsis">{p.name}</span><span class="faint small num">{p.count}</span>
          </button>
        {/each}
      {/if}
      {#if colls.tags.length}
        <h4 class="phead">{t('Schlagwörter')}</h4>
        <div class="tagcloud">
          {#each colls.tags as tg (tg.name)}
            <button class="tagc" class:on={coll?.kind === 'tag' && coll.name === tg.name} onclick={() => openColl('tag', tg.name)}>#{tg.name}<span class="faint">{tg.count}</span></button>
          {/each}
        </div>
      {/if}
    </aside>

    <!-- svelte-ignore a11y_no_static_element_interactions -->
    <div
      class="content"
      class:drop={dropTarget === path}
      oncontextmenu={bgContext}
      ondragover={(e) => { if (!results) dragOverTarget(e, path) }}
      ondragleave={(e) => { if (!(e.currentTarget as HTMLElement).contains(e.relatedTarget as Node)) dropTarget = null }}
      ondrop={(e) => {
        if (!results) return dropOn(e, path)
        // Suche oder Projekt: nicht still in die Warteschlange (das täte der Fang für das ganze Fenster)
        e.preventDefault()
        e.stopPropagation()
        ;(e as any)._handled = true
        if (e.dataTransfer?.files.length) app.toast(t('Erst die Suche schließen, dann hier ablegen'), 'info')
      }}
      onclick={(e) => { if (!(e.target as HTMLElement).closest('.tile, tr')) selected = new Set() }}
      onkeydown={() => {}}
    >
      <div class="crumbs">
        <button class="btn ghost icon sm" onclick={back} disabled={history.length === 0} title={t('Zurück (Rücktaste)')}><Icon name="left" size={16} /></button>
        {#if coll && results && !query.trim() && !kind}
          <Icon name={coll.kind === 'project' ? 'folder2' : 'tag'} size={16} />
          <strong>{coll.kind === 'tag' ? '#' : ''}{coll.name}</strong>
          <span class="muted">{tn(results.length, '{n} Datei', '{n} Dateien')}{(() => { const sum = results.reduce((a, x) => a + (costFor(x)?.total ?? 0), 0); return sum > 0 ? t(', zusammen etwa {x}', { x: money(sum, app.data.settings.currency) }) : '' })()}</span>
          <button class="btn sm ghost" onclick={renameColl}><Icon name="edit" size={14} /> {t('Umbenennen')}</button>
          <button class="btn sm ghost" onclick={() => { searchSeq++; coll = null; results = null }}>{t('Schließen')}</button>
        {:else if results}
          <span class="muted">{query ? tn(entries.length, 'Ein Treffer für „{q}“', '{n} Treffer für „{q}“', { q: query }) : tn(entries.length, 'Ein Treffer', '{n} Treffer')}</span>
          <button class="btn sm ghost" onclick={() => { query = ''; kind = '' }}>{t('Suche beenden')}</button>
        {:else if listing}
          {#each listing.crumbs as c, i}
            {#if i > 0}<Icon name="right" size={13} class="faint" />{/if}
            <button class="crumb" class:last={i === listing.crumbs.length - 1} onclick={() => go(c.path)}
              ondragover={(e) => dragOverTarget(e, c.path)} ondrop={(e) => dropOn(e, c.path)}>{c.name}</button>
          {/each}
        {/if}
        <span class="grow"></span>
        <!-- Bei Suche oder Projekt ist der Ordner nicht zu sehen, in dem sie wirken -->
        <button class="btn sm ghost" disabled={!!results} onclick={() => newFolder(path)}><Icon name="folderPlus" size={15} /> {t('Neuer Ordner')}</button>
        <button class="btn sm ghost" disabled={!!results} onclick={importDialog}><Icon name="upload" size={15} /> {t('Hinzufügen')}</button>
      </div>

      <div class="scroll">
        {#if error && !results}
          <div class="empty"><Icon name="alert" size={28} /><h3>{t('Ordner nicht erreichbar')}</h3><p>{error}</p></div>
        {:else if all.length === 0 && !loading}
          <div class="empty">
            <Icon name={results ? 'search' : 'inbox'} size={30} />
            <h3>{results ? t('Nichts gefunden') : t('Dieser Ordner ist leer')}</h3>
            {#if !results}<p>{t('Ziehe 3MF-, STL- oder STEP-Dateien aus dem Explorer hierher. Sie werden in diesen Ordner kopiert.')}</p>{/if}
          </div>
        {:else if view === 'grid'}
          {#if folders.length}
            <div class="dirs">
              {#each folders as e (e.path)}
                <div
                  class="dirtile"
                  class:sel={selected.has(e.path)}
                  class:drop={dropTarget === e.path}
                  draggable="true"
                  ondragstart={(ev) => dragStart(ev, e)}
                  ondragover={(ev) => dragOverTarget(ev, e.path)}
                  ondrop={(ev) => dropOn(ev, e.path)}
                  onclick={(ev) => click(ev, e)}
                  ondblclick={() => open(e)}
                  oncontextmenu={(ev) => context(ev, e)}
                  onkeydown={(ev) => ev.key === 'Enter' && open(e)}
                  role="button"
                  tabindex="0"
                  title={e.name}
                >
                  <span class="dicon"><Icon name="folder" size={20} stroke={1.5} /></span>
                  <span class="grow ellipsis">{e.name}</span>
                  <span class="faint small num">{e.count ?? 0}</span>
                </div>
              {/each}
            </div>
          {/if}
          <div class="tiles">
            {#each entries as e (e.path)}
              <div
                class="tile"
                class:sel={selected.has(e.path)}
                class:drop={e.isDir && dropTarget === e.path}
                class:dir={e.isDir}
                draggable="true"
                ondragstart={(ev) => dragStart(ev, e)}
                ondragover={(ev) => e.isDir && dragOverTarget(ev, e.path)}
                ondrop={(ev) => e.isDir && dropOn(ev, e.path)}
                onclick={(ev) => click(ev, e)}
                ondblclick={() => open(e)}
                oncontextmenu={(ev) => context(ev, e)}
                onkeydown={() => {}}
                role="button"
                tabindex="0"
                title={e.name}
              >
                <div class="img">
                  {#if e.isDir}
                    <div class="folder"><Icon name="folder" size={Math.round(tsize / 2.6)} stroke={1.1} /><span class="faint small num">{e.count ?? 0}</span></div>
                  {:else}
                    <FileThumb entry={e} rendering={rendering.has(renderKey(e))} />
                    {#if e.note?.favorite}<span class="fav"><Icon name="star" size={13} fill /></span>{/if}
                    {#if e.info?.filaments?.length}
                      <span class="dots">
                        {#each e.info.filaments.slice(0, 8) as f}<span class="swatch" style:background={f.color} title={f.type}></span>{/each}
                      </span>
                    {/if}
                  {/if}
                </div>
                <div class="name">{displayName(e)}</div>
                {#if !e.isDir}
                  <div class="meta faint small num">
                    {#if fileSec(e)}<span><Icon name="clock" size={12} /> {shortDuration(fileSec(e))}</span>{/if}
                    {#if fileGrams(e)}<span><Icon name="weight" size={12} /> {grams(fileGrams(e))}</span>{/if}
                    {#if !e.info?.printSec && !e.info?.grams}<span>{e.ext.toUpperCase()}, {bytes(e.size)}</span>{/if}
                    {#if e.note?.printed}<span title={t('{n}× gedruckt', { n: e.note.printed })}><Icon name="check" size={12} /> {e.note.printed}</span>{/if}
                  </div>
                {/if}
              </div>
            {/each}
          </div>
        {:else}
          <DataTable
            id="files"
            columns={fileCols}
            rows={all}
            key={(e) => e.path}
            {selected}
            onrowclick={click}
            ondblclick={open}
            onrowcontext={context}
            rowdrag={{ start: dragStart, over: (ev, e) => e.isDir && dragOverTarget(ev, e.path), drop: (ev, e) => e.isDir && dropOn(ev, e.path) }}
          >
            {#snippet cell(e, c)}
              {#if c === 'thumb'}<div class="lthumb">{#if e.isDir}<Icon name="folder" size={22} />{:else}<FileThumb entry={e} />{/if}</div>
              {:else if c === 'name'}<strong>{displayName(e)}</strong>{#if !e.isDir}<span class="faint small"> .{e.ext}</span>{/if}
              {:else if c === 'filament'}{#each (e.info?.filaments ?? []).slice(0, 8) as f}<span class="swatch" style:background={f.color} style="margin-right:3px" title={f.type}></span>{/each}
              {:else if c === 'types'}<span class="muted">{[...new Set((e.info?.filaments ?? []).map((f) => f.type))].join(', ')}</span>
              {:else if c === 'time'}<span class="num">{e.isDir ? '' : shortDuration(fileSec(e))}</span>
              {:else if c === 'grams'}<span class="num">{e.isDir ? '' : grams(fileGrams(e))}</span>
              {:else if c === 'plates'}<span class="num muted">{e.info?.plates?.length || ''}</span>
              {:else if c === 'printer'}<span class="muted">{e.info?.printerModel ?? ''}</span>
              {:else if c === 'printed'}<span class="num muted">{e.note?.printed ? `${e.note.printed}×` : ''}</span>
              {:else if c === 'cost'}{@const k = costFor(e)}<span class="num" class:muted={k?.estimated} title={k ? t('Material {x}', { x: money(k.material, app.data.settings.currency) }) + (k.energy ? t(', Strom {x}', { x: money(k.energy, app.data.settings.currency) }) : '') + (k.estimated ? ` (${t('teils Durchschnittspreis')})` : '') : ''}>{k && k.total > 0 ? (k.estimated || k.unknown ? '≈ ' : '') + money(k.total, app.data.settings.currency) : ''}</span>
              {:else if c === 'project'}{#if e.note?.project}<button class="lnk proj" onclick={(ev) => { ev.stopPropagation(); openColl('project', e.note!.project!) }}>{e.note.project}</button>{/if}
              {:else if c === 'note'}<span class="muted">{[...(e.note?.tags ?? []), e.note?.note].filter(Boolean).join(' · ')}</span>
              {:else if c === 'modified'}<span class="muted">{date(e.modified, true)}</span>
              {:else if c === 'ext'}<span class="muted">{e.isDir ? t('Ordner') : e.ext.toUpperCase()}</span>
              {:else if c === 'size'}<span class="num muted">{e.isDir ? tn(e.count ?? 0, '{n} Eintrag', '{n} Einträge') : bytes(e.size)}</span>{/if}
            {/snippet}
          </DataTable>
        {/if}
      </div>
    </div>
  </div>

  {#if app.fileDrawer}<FileDrawer path={app.fileDrawer} onchanged={() => refresh()} />{/if}
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}
{#if picker.open}<MovePicker onmoved={() => refresh()} />{/if}

<style>
  .narrow {
    width: auto;
    height: 34px;
  }
  .zoom {
    width: 110px;
    accent-color: var(--accent);
  }
  .split {
    flex: 1;
    min-height: 0;
    display: grid;
    grid-template-columns: 220px 1fr;
    gap: 0;
    padding: 0 calc(var(--page-pad) - 28px) 0 var(--page-pad);
  }
  .places {
    display: flex;
    flex-direction: column;
    gap: 2px;
    padding: 4px 14px 20px 0;
    overflow: auto;
  }
  .place {
    display: flex;
    align-items: center;
    gap: 10px;
    height: 36px;
    padding: 0 10px;
    border: 1px solid transparent;
    border-radius: var(--r-sm);
    background: none;
    color: var(--text-2);
    cursor: pointer;
    text-align: left;
    font-weight: 540;
  }
  .place:hover {
    background: var(--hover);
  }
  .place.on {
    background: var(--raised);
    color: var(--text);
  }
  .place.on :global(.icon) {
    color: var(--accent);
  }
  .place.drop {
    border-color: var(--accent);
    background: var(--accent-soft);
  }
  .place.gap {
    margin-top: 10px;
  }
  .place.add {
    color: var(--muted);
    margin-top: 6px;
  }
  .phead {
    margin: 16px 10px 4px;
    font-size: 12px;
    font-weight: 600;
    color: var(--faint);
  }
  .tagcloud {
    display: flex;
    flex-wrap: wrap;
    gap: 5px;
    padding: 2px 6px;
  }
  .tagc {
    display: inline-flex;
    gap: 5px;
    align-items: center;
    border: 1px solid var(--line);
    background: none;
    color: var(--text-2);
    border-radius: 14px;
    padding: 2px 9px;
    font-size: 12.5px;
    cursor: pointer;
  }
  .tagc:hover {
    background: var(--hover);
  }
  .tagc.on {
    border-color: var(--accent);
    color: var(--accent);
  }
  .lnk.proj {
    border: 0;
    background: none;
    padding: 0;
    color: var(--accent);
    cursor: pointer;
    font: inherit;
  }
  .places :global(.warn) {
    color: var(--warn);
  }
  .content {
    display: flex;
    flex-direction: column;
    min-width: 0;
    min-height: 0;
    border-top-left-radius: var(--r-lg);
    border: 1px solid var(--line);
    border-right: 0;
    border-bottom: 0;
    background: var(--bg-2);
    position: relative;
  }
  .content.drop {
    outline: 2px dashed var(--accent);
    outline-offset: -6px;
  }
  .crumbs {
    display: flex;
    align-items: center;
    gap: 4px;
    padding: 10px 14px;
    border-bottom: 1px solid var(--line);
    min-height: 50px;
  }
  .crumb {
    border: 0;
    background: none;
    color: var(--muted);
    padding: 4px 6px;
    border-radius: 5px;
    cursor: pointer;
    font-weight: 560;
    max-width: 240px;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }
  .crumb:hover {
    background: var(--hover);
    color: var(--text);
  }
  .crumb.last {
    color: var(--text);
  }
  .scroll {
    flex: 1;
    overflow: auto;
    padding: 16px 18px 40px;
  }
  .dirs {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(210px, 1fr));
    gap: 8px;
    margin-bottom: 18px;
  }
  .dirtile {
    display: flex;
    align-items: center;
    gap: 10px;
    height: 46px;
    padding: 0 14px 0 10px;
    border-radius: var(--r-md);
    background: var(--panel);
    border: 1px solid var(--line);
    cursor: default;
    outline: none;
    font-weight: 600;
  }
  .dirtile:hover {
    background: var(--hover);
  }
  .dirtile:focus-visible {
    outline: 2px solid var(--accent);
  }
  .dirtile.sel {
    background: var(--accent-soft);
    border-color: color-mix(in oklab, var(--accent) 50%, transparent);
  }
  .dirtile.drop {
    border-color: var(--accent);
    border-style: dashed;
  }
  .dicon {
    width: 30px;
    height: 30px;
    border-radius: var(--r-sm);
    display: grid;
    place-items: center;
    background: var(--accent-soft);
    color: var(--accent);
    flex: none;
  }
  .tiles {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(var(--tile), 1fr));
    gap: 14px 12px;
  }
  .tile {
    display: flex;
    flex-direction: column;
    gap: 6px;
    padding: 8px;
    border-radius: var(--r-md);
    border: 1px solid transparent;
    cursor: default;
    outline: none;
  }
  .tile:hover {
    background: var(--hover);
  }
  .tile.sel {
    background: var(--accent-soft);
    border-color: color-mix(in oklab, var(--accent) 50%, transparent);
  }
  .tile.drop {
    border-color: var(--accent);
    border-style: dashed;
  }
  .img {
    position: relative;
    aspect-ratio: 1;
    border-radius: var(--r-sm);
    overflow: hidden;
    background: var(--panel);
    border: 1px solid var(--line);
  }
  .dir .img {
    background: transparent;
    border-color: transparent;
  }
  .folder {
    width: 100%;
    height: 100%;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    color: color-mix(in oklab, var(--accent) 70%, var(--muted));
  }
  .fav {
    position: absolute;
    top: 6px;
    right: 6px;
    color: var(--accent);
  }
  .dots {
    position: absolute;
    left: 6px;
    bottom: 6px;
    display: flex;
    gap: 3px;
    padding: 3px 4px;
    border-radius: 99px;
    background: color-mix(in oklab, var(--panel) 80%, transparent);
  }
  .dots .swatch {
    width: 10px;
    height: 10px;
  }
  .name {
    font-weight: 560;
    font-size: 13px;
    line-height: 1.3;
    display: -webkit-box;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
    word-break: break-word;
    text-align: center;
  }
  .meta {
    display: flex;
    justify-content: center;
    gap: 9px;
    flex-wrap: wrap;
  }
  .meta span {
    display: inline-flex;
    align-items: center;
    gap: 3px;
  }
  .lthumb {
    width: 40px;
    height: 40px;
    border-radius: 6px;
    overflow: hidden;
    background: var(--panel);
    display: grid;
    place-items: center;
    color: var(--accent);
  }
  /* Kopf der Listenansicht auf dem Hintergrund des Inhaltsbereichs */
  .content :global(.table th) {
    background: var(--bg-2);
  }
</style>
