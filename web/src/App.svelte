<script lang="ts">
  import { onMount } from 'svelte'
  import { call, callWithFiles } from './lib/api'
  import { scannedNumber } from './lib/scan'
  import { app, PRINT_PAGES, SPOOL_PAGES, type Page } from './lib/state.svelte'
  import Icon from './lib/components/Icon.svelte'
  import Overlays from './lib/components/Overlays.svelte'
  import { reportDuplicates } from './lib/fileActions.svelte'
  import SpoolGraphic from './lib/components/SpoolGraphic.svelte'
  import CommandPalette from './lib/components/CommandPalette.svelte'
  import Home from './pages/Home.svelte'
  import Spools from './pages/Spools.svelte'
  import Files from './pages/Files.svelte'
  import Queue from './pages/Queue.svelte'
  import Printers from './pages/Printers.svelte'
  import Downloads from './pages/Downloads.svelte'
  import NozzlesPage from './pages/Nozzles.svelte'
  import ShoppingPage from './pages/Shopping.svelte'
  import ShoppingEditor from './dialogs/ShoppingEditor.svelte'
  import EmptySpoolEditor from './dialogs/EmptySpoolEditor.svelte'
  import NozzleEditor from './dialogs/NozzleEditor.svelte'
  import History from './pages/History.svelte'
  import SettingsPage from './pages/Settings.svelte'
  import BrandEditor from './dialogs/BrandEditor.svelte'
  import SpoolEditor from './dialogs/SpoolEditor.svelte'
  import SpoolDrawer from './dialogs/SpoolDrawer.svelte'
  import PrintDialog from './dialogs/PrintDialog.svelte'
  import BookDialog from './dialogs/BookDialog.svelte'
  import EndDialog from './dialogs/EndDialog.svelte'
  import StocktakeDialog from './dialogs/StocktakeDialog.svelte'
  import WeighDialog from './dialogs/WeighDialog.svelte'
  import DryDialog from './dialogs/DryDialog.svelte'
  import LabelPrint from './dialogs/LabelPrint.svelte'
  import { stageLabel } from './lib/util'
  import { t, tn } from './lib/i18n.svelte'

  let failed = $state('')

  onMount(() => {
    app.init().catch((e) => (failed = e?.message ?? String(e)))
  })

  // Darstellung anwenden und die Titelleiste von Windows angleichen
  $effect(() => {
    const s = app.data.settings
    const root = document.documentElement
    const system = window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'
    const look = s.theme === 'system' ? system : s.theme === 'dark' || s.theme === 'warm' ? s.theme : 'light'
    root.dataset.theme = look
    root.dataset.density = s.density
    root.dataset.rows = s.rowHeight || 'normal'
    root.style.setProperty('--accent', s.accent || '#F2A33A')
    requestAnimationFrame(() => {
      const cs = getComputedStyle(root)
      call('window.theme', { look, bg: cs.getPropertyValue('--bg').trim(), fg: cs.getPropertyValue('--text').trim() }).catch(() => {})
    })
  })

  // Ein Eintrag kann mehrere Seiten als Reiter haben; ein Klick öffnet den zuletzt benutzten Reiter
  const nav: { id: Page; label: string; icon: string; pages?: Page[] }[] = [
    { id: 'home', label: 'Übersicht', icon: 'home' },
    { id: 'spools', label: 'Spulen', icon: 'spool', pages: SPOOL_PAGES },
    { id: 'files', label: 'Druckdateien', icon: 'folder', pages: PRINT_PAGES },
    { id: 'printers', label: 'Drucker', icon: 'printer' },
    { id: 'history', label: 'Verlauf', icon: 'history' },
    { id: 'nozzles', label: 'Düsen', icon: 'nozzle' },
  ]
  const target = (n: (typeof nav)[number]) => (n.id === 'files' ? app.lastPrints : n.id === 'spools' ? app.lastSpools : n.id)
  const isOn = (n: (typeof nav)[number]) => (n.pages ? n.pages.includes(app.page) : app.page === n.id)

  const queueCount = $derived(app.roots.find((r) => r.kind === 'queue')?.count ?? 0)

  function count(id: Page): number | null {
    if (id === 'spools') return app.activeSpools.length || null
    if (id === 'files') return queueCount + app.newDownloads || null
    if (id === 'history') return app.pendingReviews.length || null
    return null
  }

  const collapsed = $derived(app.data.settings.sidebarCollapsed)
  const toggleSidebar = () => app.saveSettings({ sidebarCollapsed: !collapsed })

  // Barcodescanner: tippt den QR-Inhalt eines Etiketts sehr schnell und schließt mit Enter ab.
  let scanBuf = ''
  let scanStart = 0
  let scanLast = 0
  function scanner(e: KeyboardEvent) {
    if (!app.data.settings.scannerInput) return false
    const el = e.target as HTMLElement | null
    if (el && (el.closest('input, textarea, select, [contenteditable]'))) return false
    const now = performance.now()
    if (now - scanLast > 80) {
      scanBuf = ''
      scanStart = now
    }
    scanLast = now
    if (e.key === 'Enter') {
      const n = scannedNumber(scanBuf)
      const fast = scanBuf.length >= 4 && (now - scanStart) / scanBuf.length < 40
      scanBuf = ''
      if (n == null || !fast) return false
      const s = app.data.spools.find((x) => x.number === n)
      // Bei offener Inventur hakt der Scan ab, auch wenn das Nummernfeld gerade nicht dran ist
      if (s && app.stocktakeOpen && app.data.stocktake) app.run('stocktake.check', { id: s.id, gross: null }, t('#{n} abgehakt', { n }))
      else if (s) app.openSpool(s.id)
      else app.toast(t('Spule #{n} gibt es nicht (mehr)', { n }), 'warn')
      e.preventDefault()
      return true
    }
    if (e.key.length === 1 && !e.ctrlKey && !e.altKey) scanBuf += e.key
    return false
  }

  // Tastenkürzel Strg+1..7, Strg+B klappt die Seitenleiste
  function keys(e: KeyboardEvent) {
    if (scanner(e)) return
    // Offener Dialog: nicht dahinter die Seite wechseln oder die Suche darüberlegen
    const dialog = !!document.querySelector('.backdrop')
    // Strg+K (oder Strg+P wie in vielen Programmen): Befehle und Suche
    if (e.ctrlKey && !e.shiftKey && !e.altKey && (e.key.toLowerCase() === 'k' || e.key.toLowerCase() === 'p')) {
      if (app.palette || !dialog) app.palette = !app.palette
      e.preventDefault()
      return
    }
    if (e.ctrlKey && !e.shiftKey && !e.altKey && e.key.toLowerCase() === 'b') {
      toggleSidebar()
      e.preventDefault()
      return
    }
    if (e.ctrlKey && !e.shiftKey && !e.altKey && /^[1-7]$/.test(e.key)) {
      const i = Number(e.key) - 1
      if (!dialog) {
        app.palette = false
        app.go(i < nav.length ? target(nav[i]) : 'settings')
      }
      e.preventDefault()
      return
    }
    // Strg + Plus/Minus/0: Größe der Oberfläche
    if (e.ctrlKey && !e.altKey && ['+', '=', '-', '0'].includes(e.key)) {
      const z = app.data.settings.uiZoom || 1
      const next = e.key === '0' ? 1 : Math.round(Math.min(1.5, Math.max(0.8, z + (e.key === '-' ? -0.1 : 0.1))) * 10) / 10
      if (next !== z) app.saveSettings({ uiZoom: next })
      e.preventDefault()
    }
  }

  // Dateien aus dem Explorer, die irgendwo außerhalb einer Ablagefläche landen, nicht im Fenster öffnen
  function blockDrop(e: DragEvent) {
    e.preventDefault()
  }

  let dropActive = $state(false)
  let dragDepth = 0
  function dragEnter(e: DragEvent) {
    if (!e.dataTransfer?.types.includes('Files')) return
    dragDepth++
    dropActive = true
  }
  function dragLeave() {
    dragDepth = Math.max(0, dragDepth - 1)
    if (dragDepth === 0) dropActive = false
  }
  async function dropAnywhere(e: DragEvent) {
    e.preventDefault()
    dragDepth = 0
    dropActive = false
    if (e.defaultPrevented && (e as any)._handled) return
    const files = Array.from(e.dataTransfer?.files ?? [])
    if (!files.length || (e as any)._handled) return
    // Standard: in die Warteschlange legen
    try {
      const r = await callWithFiles<string[]>('files.import', { queue: true }, files)
      app.toast(tn(r.length, '{n} Datei in die Warteschlange gelegt', '{n} Dateien in die Warteschlange gelegt'), 'ok')
      reportDuplicates(r)
    } catch (err) {
      app.error(err)
    }
  }
</script>

<svelte:window onkeydown={keys} ondragover={blockDrop} ondragenter={dragEnter} ondragleave={dragLeave} ondrop={dropAnywhere}
  ondropcapture={() => { dragDepth = 0; dropActive = false }} />

{#if failed}
  <div class="boot empty">
    <Icon name="alert" size={30} />
    <h3>{t('Die Daten konnten nicht geladen werden')}</h3>
    <p>{failed}</p>
  </div>
{:else if !app.ready}
  <div class="boot">
    <div class="spin"><SpoolGraphic colors={['#F2A33A']} pct={0.7} size={64} /></div>
  </div>
{:else}
  <div class="shell" class:folded={collapsed}>
    <nav class="side">
      <div class="brand">
        <SpoolGraphic colors={[app.data.settings.accent]} pct={0.75} size={30} />
        {#if !collapsed}
          <div class="grow">
            <strong>Materialmanager</strong>
            <span class="faint small">{t('lokal, ohne Konto')}</span>
          </div>
        {/if}
      </div>

      <button class="finder" class:icon={collapsed} onclick={() => (app.palette = true)} title={t('Suchen und Befehle (Strg+K)')}>
        <Icon name="search" size={16} />
        {#if !collapsed}<span class="grow">{t('Suchen')}</span><span class="kbd">{t('Strg K')}</span>{/if}
      </button>

      <div class="links">
        {#each nav as n}
          {@const c = count(n.id)}
          <button class="link" class:on={isOn(n)} onclick={() => app.go(target(n))} title={collapsed ? t('{label} (Strg+{n})', { label: t(n.label), n: nav.indexOf(n) + 1 }) : undefined}>
            <Icon name={n.icon} size={19} />
            {#if !collapsed}<span class="grow">{t(n.label)}</span>{/if}
            {#if c}<span class="count" class:attn={n.id === 'history'} class:pip={collapsed}>{c}</span>{/if}
          </button>
        {/each}
      </div>

      <div class="printers">
        {#each app.printerList as p (p.id)}
          {@const busy = p.link === 'online' && (p.stage === 'RUNNING' || p.stage === 'PAUSE')}
          {@const line = p.link !== 'online' ? (p.link === 'connecting' ? t('Verbinde …') : p.link === 'error' ? t('Keine Verbindung') : t('Nicht verbunden')) : busy ? `${stageLabel(p.stage)}, ${p.percent} %` : stageLabel(p.stage)}
          {#if collapsed}
            <button class="mini-ring" title="{p.name}: {line}" onclick={() => { app.printerTab = p.id; app.go('printers') }}>
              <svg viewBox="0 0 36 36" width="34" height="34" aria-hidden="true">
                <circle cx="18" cy="18" r="15" fill="none" stroke="var(--line)" stroke-width="3" />
                {#if busy}<circle cx="18" cy="18" r="15" fill="none" stroke="var(--accent)" stroke-width="3" stroke-linecap="round"
                    stroke-dasharray="{(p.percent / 100) * 94.2} 94.2" transform="rotate(-90 18 18)" />{/if}
              </svg>
              <span class="dot {p.link}" class:busy={p.stage === 'RUNNING'}></span>
            </button>
          {:else}
            <button class="mini" onclick={() => { app.printerTab = p.id; app.go('printers') }}>
              <span class="dot {p.link}" class:busy={p.stage === 'RUNNING'}></span>
              <span class="grow ellipsis">
                <strong class="ellipsis">{p.name}</strong>
                <span class="faint small ellipsis">{line}</span>
              </span>
            </button>
            {#if busy}
              <div class="bar mini-bar"><i style:width="{p.percent}%"></i></div>
            {/if}
          {/if}
        {/each}
      </div>

      <button class="link" class:on={app.page === 'settings'} onclick={() => app.go('settings')} title={collapsed ? t('Einstellungen (Strg+7)') : undefined}>
        <Icon name="settings" size={19} />
        {#if !collapsed}<span class="grow">{t('Einstellungen')}</span>{/if}
        {#if app.update && (app.update.state === 'available' || app.update.state === 'ready')}<span class="upd-dot" title={t('Update {v}', { v: app.update.latest })}></span>{/if}
      </button>
      <button class="link fold" onclick={toggleSidebar} title={collapsed ? t('Seitenleiste ausklappen (Strg+B)') : t('Seitenleiste einklappen (Strg+B)')}>
        <Icon name="sidebar" size={19} />
        {#if !collapsed}<span class="grow">{t('Einklappen')}</span>{/if}
      </button>
      <button class="link quit" onclick={() => call('app.quit')} title={collapsed ? t('Programm beenden') : t('Beendet das Programm ganz, nicht nur in den Infobereich')}>
        <Icon name="power" size={19} />
        {#if !collapsed}<span class="grow">{t('Beenden')}</span>{/if}
      </button>
    </nav>

    <main class="main">
      {#if app.page === 'home'}<Home />
      {:else if app.page === 'spools'}<Spools />
      {:else if app.page === 'files'}<Files />
      {:else if app.page === 'queue'}<Queue />
      {:else if app.page === 'downloads'}<Downloads />
      {:else if app.page === 'printers'}<Printers />
      {:else if app.page === 'nozzles'}<NozzlesPage />
      {:else if app.page === 'shopping'}<ShoppingPage />
      {:else if app.page === 'history'}<History />
      {:else if app.page === 'settings'}<SettingsPage />
      {/if}

      {#if app.spoolDrawer}<SpoolDrawer id={app.spoolDrawer} />{/if}
    </main>
  </div>

  {#if dropActive && app.page !== 'files' && app.page !== 'queue'}
    <div class="dropzone">
      <Icon name="inbox" size={34} />
      <strong>{t('Loslassen, um die Dateien in die Warteschlange zu legen')}</strong>
    </div>
  {/if}

  {#if app.spoolEditor}<SpoolEditor />{/if}
  {#if app.nozzleEditor}<NozzleEditor />{/if}
  {#if app.shoppingEditor}<ShoppingEditor />{/if}
  {#if app.emptyEditor}<EmptySpoolEditor />{/if}
  {#if app.brandDialog}
    {@const bd = app.brandDialog}
    <BrandEditor brand={bd.brand} name={bd.name} onclose={() => (app.brandDialog = null)} onsaved={bd.onsaved} />
  {/if}
  {#if app.printDialog}<PrintDialog />{/if}
  {#if app.bookDialog}{#key app.bookDialog}{#if app.data.jobs.find((j) => j.id === app.bookDialog?.jobId)?.endOpen}<EndDialog />{:else}<BookDialog />{/if}{/key}{/if}
  {#if app.stocktakeOpen}<StocktakeDialog />{/if}
  {#if app.weighDialog}<WeighDialog id={app.weighDialog} />{/if}
  {#if app.dryDialog}<DryDialog id={app.dryDialog} />{/if}
  {#if app.labelSpools}<LabelPrint ids={app.labelSpools} />{/if}
  {#if app.palette}<CommandPalette onclose={() => (app.palette = false)} />{/if}
{/if}

<Overlays />

<style>
  .boot {
    height: 100%;
    display: grid;
    place-items: center;
  }
  .spin {
    animation: spin 1.4s linear infinite;
  }
  @keyframes spin {
    to {
      transform: rotate(360deg);
    }
  }
  .shell {
    --side-w: var(--sidebar);
    display: grid;
    grid-template-columns: var(--side-w) 1fr;
    height: 100%;
    transition: grid-template-columns 0.18s ease;
  }
  .shell.folded {
    --side-w: 68px;
  }
  .folded .side {
    padding-inline: 10px;
    align-items: stretch;
  }
  .folded .brand {
    justify-content: center;
    padding-inline: 0;
  }
  .folded .link {
    justify-content: center;
    padding: 0;
  }
  .folded .link.on::before {
    left: -10px;
  }
  .count.pip {
    position: absolute;
    top: 3px;
    right: 3px;
    font-size: 10px;
    min-width: 16px;
    height: 16px;
    line-height: 16px;
    text-align: center;
    border-radius: 99px;
    padding: 0 4px;
    background: var(--raised);
    color: var(--text-2);
  }
  .count.pip.attn {
    background: var(--accent);
    color: var(--accent-ink);
  }
  .fold,
  .quit {
    color: var(--muted);
  }
  .upd-dot {
    width: 8px;
    height: 8px;
    border-radius: 50%;
    background: var(--accent);
    box-shadow: 0 0 0 3px var(--accent-soft);
    flex: none;
  }
  .folded .upd-dot {
    position: absolute;
    top: 7px;
    right: 12px;
  }
  .mini-ring {
    position: relative;
    display: grid;
    place-items: center;
    height: 44px;
    border: 0;
    background: transparent;
    border-radius: var(--r-sm);
    cursor: pointer;
  }
  .mini-ring:hover {
    background: var(--hover);
  }
  .mini-ring .dot {
    position: absolute;
  }
  .side {
    display: flex;
    flex-direction: column;
    gap: 6px;
    padding: 14px 12px 12px;
    background: var(--bg-2);
    border-right: 1px solid var(--line);
    min-height: 0;
  }
  .brand {
    display: flex;
    align-items: center;
    gap: 11px;
    padding: 6px 8px 18px;
  }
  .brand div {
    display: flex;
    flex-direction: column;
    line-height: 1.2;
  }
  .brand strong {
    font-family: var(--font-display);
    font-size: 16px;
    font-weight: 680;
    letter-spacing: -0.01em;
  }
  .links {
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .finder {
    display: flex;
    align-items: center;
    gap: 10px;
    height: 34px;
    margin: 0 0 10px;
    padding: 0 10px;
    border: 1px solid var(--line);
    border-radius: var(--r-sm);
    background: var(--hover);
    color: var(--muted);
    font: inherit;
    font-size: 13.5px;
    text-align: left;
    cursor: pointer;
  }
  .finder:hover {
    color: var(--text);
    border-color: var(--line-2, var(--line));
  }
  .finder.icon {
    justify-content: center;
    padding: 0;
  }
  .finder .kbd {
    font-size: 10.5px;
  }
  .link {
    display: flex;
    align-items: center;
    gap: 12px;
    height: calc(38px * var(--sp) + 2px);
    padding: 0 10px;
    border: 0;
    border-radius: var(--r-sm);
    background: transparent;
    color: var(--text-2);
    font-weight: 560;
    cursor: pointer;
    text-align: left;
    position: relative;
  }
  .link:hover {
    background: var(--hover);
    color: var(--text);
  }
  .link.on {
    background: var(--raised);
    color: var(--text);
  }
  .link.on::before {
    content: '';
    position: absolute;
    left: -12px;
    top: 9px;
    bottom: 9px;
    width: 3px;
    border-radius: 0 3px 3px 0;
    background: var(--accent);
  }
  .link.on :global(.icon) {
    color: var(--accent-text);
  }
  .count {
    font-size: 12px;
    color: var(--muted);
    font-variant-numeric: tabular-nums;
  }
  .count.attn {
    background: var(--accent);
    color: var(--accent-ink);
    border-radius: 99px;
    padding: 0 7px;
    font-weight: 700;
  }
  .printers {
    margin-top: auto;
    display: flex;
    flex-direction: column;
    gap: 4px;
    padding-bottom: 8px;
  }
  .mini {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 8px 10px;
    border-radius: var(--r-sm);
    border: 1px solid var(--line);
    background: var(--panel);
    cursor: pointer;
    text-align: left;
  }
  .mini:hover {
    border-color: var(--line-2);
  }
  .mini > span {
    display: flex;
    flex-direction: column;
    line-height: 1.25;
  }
  .mini-bar {
    height: 3px;
    margin: -2px 6px 2px;
  }
  .dot {
    width: 8px;
    height: 8px;
    border-radius: 50%;
    background: var(--faint);
    flex: none;
  }
  .dot.online {
    background: var(--ok);
  }
  .dot.online.busy {
    background: var(--accent);
    box-shadow: 0 0 0 4px var(--accent-soft);
  }
  .dot.connecting {
    background: var(--warn);
  }
  .dot.error {
    background: var(--bad);
  }
  .main {
    position: relative;
    min-width: 0;
    min-height: 0;
    overflow: hidden;
  }
  .dropzone {
    position: fixed;
    inset: 12px 12px 12px calc(var(--side-w, var(--sidebar)) + 12px);
    z-index: 90;
    border: 2px dashed var(--accent);
    border-radius: var(--r-lg);
    background: color-mix(in oklab, var(--bg) 82%, transparent);
    display: grid;
    place-content: center;
    justify-items: center;
    gap: 12px;
    pointer-events: none;
    color: var(--accent-text);
  }
  .dropzone strong {
    color: var(--text);
    font-size: 16px;
  }
</style>
