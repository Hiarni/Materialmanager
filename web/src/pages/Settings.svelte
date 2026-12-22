<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import type { ChangelogEntry, FfmpegStatus, Settings, Spool } from '../lib/types'
  import { parseCsv, uid } from '../lib/util'
  import { BRAND_NAMES } from '../lib/filaments'
  import { onMount } from 'svelte'

  const s = $derived(app.data.settings)
  const save = (patch: Partial<Settings>) => app.saveSettings(patch)

  const sections = [
    ['look', 'Darstellung'],
    ['start', 'Start und Fenster'],
    ['lib', 'Bibliothek'],
    ['mat', 'Material'],
    ['print', 'Druck und Verbrauch'],
    ['plan', 'Planung und Kosten'],
    ['cam', 'Kamera und Aufnahmen'],
    ['notify', 'Hinweise'],
    ['push', 'Hinweise aufs Handy'],
    ['web', 'Handy im Heimnetz'],
    ['apps', 'Programme'],
    ['data', 'Daten'],
    ['update', 'Programm-Update'],
    ['about', 'Über'],
  ] as const
  let current = $state('look')

  const REPO = 'https://github.com/Hiarni/Materialmanager'
  const REPO_LINKS = [
    { icon: 'github', label: 'Quellcode auf GitHub', hint: 'github.com/Hiarni/Materialmanager', url: REPO },
    { icon: 'download', label: 'Alle Versionen', hint: 'Setup und portable Ausgabe der aktuellen Version', url: REPO + '/releases' },
    { icon: 'history', label: 'Was ist neu', hint: 'Der vollständige Changelog', url: REPO + '/blob/main/CHANGELOG.md' },
    { icon: 'bug', label: 'Fehler melden oder Idee vorschlagen', hint: 'Öffnet ein neues Issue auf GitHub (braucht ein GitHub-Konto)', url: REPO + '/issues/new' },
  ]

  const ACCENTS = ['#F2A33A', '#F26B3A', '#E8506A', '#B07CF0', '#4F8CF0', '#2BB3A8', '#6CC24A']

  let newLoc = $state('')
  let newBrand = $state('')
  let newBrandW = $state<number | null>(null)

  async function addLibrary() {
    const path = await app.run<string | null>('dialog.folder', { title: 'Ordner für die Bibliothek wählen' })
    if (!path) return
    if (s.libraries.some((l) => l.path.toLowerCase() === path.toLowerCase())) return app.toast('Der Ordner ist schon dabei', 'info')
    const name = path.split(/[\\/]/).filter(Boolean).pop() ?? path
    await save({ libraries: [...s.libraries, { id: uid(), name, path }] })
    await app.loadRoots()
  }

  async function renameLibrary(id: string) {
    const l = s.libraries.find((x) => x.id === id)
    if (!l) return
    const n = await app.prompt('Bibliothek umbenennen', 'Name in der Seitenleiste', l.name)
    if (n?.trim()) await save({ libraries: s.libraries.map((x) => (x.id === id ? { ...x, name: n.trim() } : x)) })
    await app.loadRoots()
  }

  async function removeLibrary(id: string) {
    const ok = await app.confirm('Ordner entfernen?', 'Der Ordner verschwindet nur aus dem Materialmanager. Die Dateien bleiben auf der Festplatte.', 'Entfernen')
    if (!ok) return
    await save({ libraries: s.libraries.filter((x) => x.id !== id) })
    await app.loadRoots()
  }

  async function pickFolder(key: 'queueFolder' | 'archiveFolder' | 'downloadsFolder', title: string) {
    const path = await app.run<string | null>('dialog.folder', { title, start: s[key] })
    if (path) {
      await save({ [key]: path })
      await app.loadRoots()
    }
  }

  async function pickDir(key: 'timelapseFolder' | 'recordFolder' | 'backupFolder', title: string) {
    const path = await app.run<string | null>('dialog.folder', { title, start: s[key] })
    if (path) {
      await save({ [key]: path })
      app.info = await call('app.info')
    }
  }

  async function resetDir(key: 'timelapseFolder' | 'recordFolder' | 'backupFolder') {
    await save({ [key]: '' })
    app.info = await call('app.info')
  }

  const num = (e: Event) => +(e.currentTarget as HTMLInputElement).value
  const checked = (e: Event) => (e.currentTarget as HTMLInputElement).checked

  // ---- Handy-Hinweise
  const PUSH_EVENTS: [import('../lib/types').PushEvent, string, string][] = [
    ['done', 'Druck fertig', 'mit Foto vom fertigen Teil'],
    ['failed', 'Druck abgebrochen oder fehlgeschlagen', 'mit Fehlertext und Foto'],
    ['almost', 'Druck fast fertig', 'die Minuten stehen unter „Druck und Verbrauch“'],
    ['firstlayer', 'Erste Schicht fertig', 'mit Foto, um die Haftung zu prüfen'],
    ['cooled', 'Teil kann runter', 'Druckbett nach dem Druck abgekühlt'],
    ['started', 'Druck gestartet', ''],
    ['scheduled', 'Geplanter Druck', 'gestartet oder nicht gestartet'],
    ['low', 'Spule wird knapp', ''],
    ['maint', 'Wartung fällig', ''],
    ['download', 'Neue Druckdatei geladen', ''],
    ['update', 'Neue Programmversion', ''],
  ]
  let pushBusy = $state(false)
  const pushReady = $derived(!!(s.pushDiscord.trim() || s.pushNtfy.trim() || (s.pushTelegramToken.trim() && s.pushTelegramChat.trim())))

  function togglePush(ev: import('../lib/types').PushEvent, on: boolean) {
    const set = new Set(s.pushEvents)
    if (on) set.add(ev)
    else set.delete(ev)
    save({ pushEvents: [...set] })
  }

  async function testPush() {
    pushBusy = true
    try {
      const r = await call<{ errors: string[] }>('push.test')
      if (r.errors.length) app.toast(r.errors.join(' · '), 'bad')
      else app.toast('Testhinweis verschickt', 'ok')
    } catch (e) {
      app.error(e)
    } finally {
      pushBusy = false
    }
  }

  // ---- Fehlertexte von Bambu Lab
  let hmsBusy = $state(false)
  async function refreshHms() {
    hmsBusy = true
    try {
      const r = await call<{ count: number }>('hms.refresh')
      app.info = await call('app.info')
      app.toast(`${r.count} Fehlertexte geladen`, 'ok')
    } catch (e) {
      app.error(e)
    } finally {
      hmsBusy = false
    }
  }

  // ---- Handy im Heimnetz
  let web = $state<{ running: boolean; port: number; urls: string[]; error: string | null } | null>(null)
  let showPin = $state(false)
  async function loadWeb() {
    try { web = await call('web.status') } catch { web = null }
  }
  $effect(() => {
    s.webEnabled; s.webPort; s.webPin
    const t = setTimeout(loadWeb, 400)
    return () => clearTimeout(t)
  })
  async function newPin() {
    const pin = await call<string>('web.newPin')
    await save({ webPin: pin })
    showPin = true
  }
  async function toggleWeb(on: boolean) {
    if (on && s.webPin.trim().length < 4) {
      const pin = await call<string>('web.newPin')
      await save({ webEnabled: true, webPin: pin })
      showPin = true
      return
    }
    await save({ webEnabled: on })
  }

  const videoBytes = $derived((app.data.videos ?? []).reduce((a, v) => a + (v.size || 0), 0))

  async function backupNow() {
    const files = await app.run<string[]>('backup.now')
    if (files) app.toast(files.length > 1 ? `Gesichert in ${files.length} Ordnern` : 'Gesichert', 'ok')
  }

  async function pickExe(key: 'slicerPath' | 'ffmpegPath', title: string) {
    const path = await app.run<string | null>('dialog.file', { title, filter: 'Programme|*.exe' })
    if (path) {
      await save({ [key]: path })
      app.info = await call('app.info')
    }
  }

  function addLocation() {
    const v = newLoc.trim()
    if (!v || s.locations.includes(v)) return
    save({ locations: [...s.locations, v] })
    newLoc = ''
  }

  function addBrandWeight() {
    const b = newBrand.trim()
    if (!b || !newBrandW) return
    save({ brandSpoolWeights: { ...s.brandSpoolWeights, [b]: newBrandW } })
    newBrand = ''
    newBrandW = null
  }

  function removeBrandWeight(b: string) {
    const next = { ...s.brandSpoolWeights }
    delete next[b]
    save({ brandSpoolWeights: next })
  }

  async function importBackup() {
    const f = await app.run<{ path: string; content: string } | null>('data.readText', { title: 'Sicherung öffnen', filter: 'Sicherung (JSON)|*.json' })
    if (!f) return
    const ok = await app.confirm('Sicherung einspielen?', 'Alle Spulen, Drucke und Einstellungen werden durch den Inhalt der Datei ersetzt. Der jetzige Stand wird vorher im Sicherungsordner abgelegt.', 'Einspielen', true)
    if (!ok) return
    await app.run('data.importJson', { content: f.content }, 'Sicherung eingespielt')
    await app.reload()
    await app.loadRoots()
  }

  // CSV-Import von Spulen: Spaltennamen wie beim Export, fehlende Spalten bekommen Standardwerte.
  async function importCsv() {
    const f = await app.run<{ path: string; content: string } | null>('data.readText', { title: 'Spulen aus CSV einlesen', filter: 'CSV|*.csv;*.txt' })
    if (!f) return
    const rows = parseCsv(f.content.replace(/^\uFEFF/, ''))
    if (rows.length < 2) return app.toast('Die Datei enthält keine Spulen', 'warn')
    const head = rows[0].map((h) => h.trim().toLowerCase())
    const col = (row: string[], ...names: string[]) => {
      for (const n of names) {
        const i = head.indexOf(n.toLowerCase())
        if (i >= 0 && row[i] != null && row[i].trim() !== '') return row[i].trim()
      }
      return ''
    }
    // Zahlen auch mit Einheit („1000 g“, „19,99 €“) und Tausenderpunkt („1.000“) lesen; Unlesbares bleibt leer.
    const nr = (v: string) => {
      let t = v.replace(/[^\d,.\-]/g, '')
      if (!t) return null
      if (/^-?\d{1,3}(\.\d{3})+(,\d+)?$/.test(t)) t = t.replace(/\./g, '')
      const n = Number(t.replace(',', '.'))
      return Number.isFinite(n) ? n : null
    }
    const ok = await app.confirm(`${rows.length - 1} Spulen einlesen?`, 'Die Spulen werden zusätzlich zum jetzigen Bestand angelegt.', 'Einlesen')
    if (!ok) return
    let n = 0
    for (const r of rows.slice(1)) {
      const net = nr(col(r, 'Netto (g)', 'netto', 'net weight', 'weight')) ?? s.defaultNetWeight
      const colors = col(r, 'Farben', 'color_hex', 'hex', 'farbe', 'color', 'colour').split(/[\s,]+/).filter((c) => /^#?[0-9a-f]{6}$/i.test(c)).map((c) => (c.startsWith('#') ? c : '#' + c).toUpperCase())
      const status = col(r, 'Status')
      const spool: Spool = {
        id: uid(), number: 0, brand: col(r, 'Marke', 'brand', 'vendor', 'hersteller', 'manufacturer'), material: col(r, 'Material', 'type') || 'PLA',
        variant: col(r, 'Variante', 'variant'), colorName: col(r, 'Farbname', 'color name', 'farbe'), colors: colors.length ? colors : ['#FFFFFF'],
        diameter: nr(col(r, 'Durchmesser', 'diameter')) ?? 1.75, netWeight: net, spoolWeight: nr(col(r, 'Leerspule (g)', 'spool weight')) ?? s.defaultSpoolWeight,
        remaining: nr(col(r, 'Rest (g)', 'rest', 'remaining')) ?? net, price: nr(col(r, 'Preis', 'price')), purchaseDate: col(r, 'Kaufdatum', 'purchase date') || null,
        shop: col(r, 'Shop'), shopUrl: col(r, 'Shop-Link', 'link', 'url', 'shop url'), location: col(r, 'Ort', 'location', 'lagerort'), lot: col(r, 'Charge', 'lot'), nozzleMin: nr(col(r, 'Düse min')), nozzleMax: nr(col(r, 'Düse max')),
        bedTemp: nr(col(r, 'Bett', 'bed')), density: null, notes: col(r, 'Notizen', 'notes'), status: status === 'empty' || status === 'archived' ? status : 'active',
        favorite: false, rfidUuid: null, trayInfoIdx: null, openedAt: null, driedAt: null, tags: [], createdAt: '', updatedAt: '', lastUsedAt: null,
      }
      try {
        await call('spools.save', spool)
        n++
      } catch (e) {
        app.error(e)
        break
      }
    }
    app.toast(`${n} Spulen eingelesen`, 'ok')
  }

  // ---- ffmpeg für die Kamera
  let ff = $state<FfmpegStatus | null>(null)
  async function loadFfmpeg() {
    try {
      ff = await call<FfmpegStatus>('ffmpeg.status')
    } catch {}
  }
  onMount(loadFfmpeg)
  async function setFfmpegMode(mode: 'auto' | 'bundled' | 'custom') {
    await save({ ffmpegMode: mode })
    await loadFfmpeg()
  }
  async function useFfmpeg(path: string) {
    await save({ ffmpegMode: 'custom', ffmpegPath: path })
    await loadFfmpeg()
  }
  async function pickFfmpeg() {
    const r = await call<string[] | null>('dialog.file', { title: 'ffmpeg.exe wählen', filter: 'ffmpeg|ffmpeg.exe|Programme|*.exe' })
    if (r?.[0]) await useFfmpeg(r[0])
  }
  const ffSource = (src: string | undefined) =>
    src === 'bundled' ? 'mitgeliefert' : src === 'update' ? 'nachgeladen' : src === 'system' ? 'installiert' : src === 'custom' ? 'selbst gewählt' : ''
  const fu = $derived(app.update?.ffmpeg)
  async function checkFfmpeg() {
    try {
      app.update = await call('ffmpeg.check')
    } catch (e) {
      app.error(e)
    }
  }
  async function installFfmpeg() {
    try {
      app.update = await call('ffmpeg.install')
      await loadFfmpeg()
      if (app.update?.ffmpeg?.state === 'current') app.toast(`ffmpeg ${app.update.ffmpeg.current} ist installiert`, 'ok')
    } catch (e) {
      app.error(e)
    }
  }

  // ---- Programm-Update und Changelog
  const u = $derived(app.update)
  let changelog = $state<ChangelogEntry[]>([])
  let openVersions = $state<Record<string, boolean>>({})
  let earlierOpen = $state(false)
  let showAllEarlier = $state(false)
  onMount(() => {
    call<ChangelogEntry[]>('app.changelog').then((c) => (changelog = c)).catch(() => {})
  })
  const currentEntry = $derived(changelog.find((c) => c.version === u?.current) ?? changelog[0])
  const earlier = $derived(changelog.filter((c) => c !== currentEntry))
  const earlierShown = $derived(showAllEarlier ? earlier : earlier.slice(0, 5))

  const mb = (n: number) => (n / 1048576).toFixed(1).replace('.', ',') + ' MB'
  function checkedText(iso: string | null | undefined) {
    if (!iso) return 'Noch nicht geprüft'
    const d = new Date(iso)
    const time = d.toLocaleTimeString('de-AT', { hour: '2-digit', minute: '2-digit' })
    return d.toDateString() === new Date().toDateString() ? `Zuletzt geprüft um ${time}` : `Zuletzt geprüft am ${d.toLocaleDateString('de-AT')} um ${time}`
  }
  async function checkUpdate() {
    try {
      app.update = await call('update.check')
    } catch (e) {
      app.error(e)
    }
  }
  async function installUpdate() {
    const r = await app.run<{ restarting: boolean; openedPage: boolean }>('update.install')
    if (r?.openedPage) app.toast('Die Release-Seite ist im Browser offen. Diese Ausgabe tauscht sich nicht selbst aus.', 'info')
  }
  const updateMany = $derived(u && (u.state === 'available' || u.state === 'ready'))

  // ---- Start und Fenster
  async function setAutostart(on: boolean) {
    await save({ autostart: on })
    app.toast(on ? 'Startet ab jetzt mit Windows' : 'Startet nicht mehr mit Windows', 'ok')
  }

  function jump(id: string) {
    current = id
    document.getElementById('set-' + id)?.scrollIntoView({ behavior: 'smooth', block: 'start' })
  }

  // Aus der Befehlssuche: direkt zum Abschnitt
  $effect(() => {
    const id = app.settingsJump
    if (!id) return
    app.settingsJump = null
    requestAnimationFrame(() => jump(id))
  })

  function onScroll(e: Event) {
    const el = e.currentTarget as HTMLElement
    const top = el.getBoundingClientRect().top
    let best: string = sections[0][0]
    for (const [id] of sections) {
      const sec = document.getElementById('set-' + id)
      if (sec && sec.getBoundingClientRect().top - top < 120) best = id
    }
    current = best
  }
</script>

<section class="page" style:--page-w="1240px">
  <header class="page-head"><h1>Einstellungen</h1></header>
  <div class="layout">
    <nav class="toc">
      {#each sections as [id, label]}
        <button class:on={current === id} onclick={() => jump(id)}>{label}</button>
      {/each}
    </nav>

    <div class="page-body content" onscroll={onScroll}>
      <!-- Darstellung -->
      <section id="set-look" class="group">
        <h2>Darstellung</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>Sprache</strong><span class="muted small">Language of the interface, notifications and the phone page.</span></div>
            <div class="seg">
              <button class:on={s.language !== 'en'} onclick={() => save({ language: 'de' })}>Deutsch</button>
              <button class:on={s.language === 'en'} onclick={() => save({ language: 'en' })}>English</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Farbschema</strong><span class="muted small">„System“ folgt der Einstellung von Windows.</span></div>
            <div class="seg">
              <button class:on={s.theme === 'dark'} onclick={() => save({ theme: 'dark' })}>Dunkel</button>
              <button class:on={s.theme === 'light'} onclick={() => save({ theme: 'light' })}>Hell</button>
              <button class:on={s.theme === 'system'} onclick={() => save({ theme: 'system' })}>System</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Akzentfarbe</strong><span class="muted small">Für Knöpfe, Markierungen und Fortschritt.</span></div>
            <div class="accents">
              {#each ACCENTS as c}
                <button class="acc" class:on={s.accent.toUpperCase() === c} style:background={c} title={c} aria-label="Akzentfarbe {c}" onclick={() => save({ accent: c })}></button>
              {/each}
              <label class="acc custom" title="Eigene Farbe">
                <input type="color" value={s.accent} onchange={(e) => save({ accent: (e.currentTarget as HTMLInputElement).value.toUpperCase() })} />
                <Icon name="edit" size={13} />
              </label>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Dichte</strong><span class="muted small">Kompakt zeigt mehr Zeilen auf einmal.</span></div>
            <div class="seg">
              <button class:on={s.density === 'comfortable'} onclick={() => save({ density: 'comfortable' })}>Luftig</button>
              <button class:on={s.density === 'compact'} onclick={() => save({ density: 'compact' })}>Kompakt</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Größe der Vorschaubilder</strong><span class="muted small">Im Dateimanager und in der Warteschlange.</span></div>
            <input type="range" min="120" max="300" step="10" value={s.thumbSize} onchange={(e) => save({ thumbSize: +(e.currentTarget as HTMLInputElement).value })} />
            <span class="num muted val">{s.thumbSize} px</span>
          </div>
          <div class="line">
            <div class="grow"><strong>Größe der Oberfläche</strong><span class="muted small">Alles größer oder kleiner, auch mit Strg + Plus, Strg + Minus und Strg + 0.</span></div>
            <input type="range" min="0.8" max="1.5" step="0.1" value={s.uiZoom || 1} onchange={(e) => save({ uiZoom: +(e.currentTarget as HTMLInputElement).value })} />
            <span class="num muted val">{Math.round((s.uiZoom || 1) * 100)} %</span>
          </div>
          <div class="line">
            <div class="grow"><strong>Zeilenhöhe in Tabellen</strong><span class="muted small">Für Spulen, Dateien, Düsen und den Verlauf.</span></div>
            <div class="seg">
              <button class:on={s.rowHeight === 'compact'} onclick={() => save({ rowHeight: 'compact' })}>Eng</button>
              <button class:on={(s.rowHeight ?? 'normal') === 'normal'} onclick={() => save({ rowHeight: 'normal' })}>Normal</button>
              <button class:on={s.rowHeight === 'roomy'} onclick={() => save({ rowHeight: 'roomy' })}>Weit</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Größe der Spulenkarten</strong><span class="muted small">Im Regal und bei den Marken; auch direkt über den Regler auf der Seite „Spulen“.</span></div>
            <input type="range" min="150" max="280" step="10" value={s.spoolCardSize || 184} onchange={(e) => save({ spoolCardSize: +(e.currentTarget as HTMLInputElement).value })} />
            <span class="num muted val">{s.spoolCardSize || 184} px</span>
          </div>
          <div class="line">
            <div class="grow">
              <strong>Tabellen</strong>
              <span class="muted small">Spalten wählst du über das Spalten-Symbol rechts im Tabellenkopf, die Breite ziehst du am Spaltenrand, ein Klick auf den Kopf sortiert. {Object.keys(s.tables ?? {}).length ? `${Object.keys(s.tables).length} angepasst.` : 'Noch keine angepasst.'}</span>
            </div>
            <button class="btn sm" disabled={!Object.keys(s.tables ?? {}).length} onclick={() => save({ tables: {} })}>Alle zurücksetzen</button>
          </div>
          <div class="line">
            <div class="grow"><strong>Darstellung zurücksetzen</strong><span class="muted small">Größen, Dichte, Zeilenhöhe und Tabellen wieder wie am Anfang. Farben bleiben.</span></div>
            <button class="btn sm" onclick={() => save({ uiZoom: 1, rowHeight: 'normal', spoolCardSize: 184, thumbSize: 180, density: 'comfortable', tables: {} })}>Zurücksetzen</button>
          </div>
        </div>
      </section>

      <!-- Start und Fenster -->
      <section id="set-start" class="group">
        <h2>Start und Fenster</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>Mit Windows starten</strong><span class="muted small">Startet nach der Anmeldung, damit fertige Drucke und knappe Spulen auch ohne offenes Fenster gemeldet werden.</span></div>
            <input type="checkbox" class="toggle" checked={s.autostart} onchange={(e) => setAutostart((e.currentTarget as HTMLInputElement).checked)} />
          </label>
          <label class="line check-line sub" class:off={!s.autostart}>
            <div class="grow"><strong>Im Hintergrund starten</strong><span class="muted small">{s.trayIcon ? 'Nur das Symbol im Infobereich, ohne Fenster.' : 'Minimiert in der Taskleiste.'}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.autostart} checked={s.startMinimized} onchange={(e) => save({ startMinimized: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Symbol im Infobereich</strong><span class="muted small">Zeigt den Druckstatus. Klick öffnet das Fenster, Rechtsklick ein Menü mit „Beenden“.</span></div>
            <input type="checkbox" class="toggle" checked={s.trayIcon} onchange={(e) => save({ trayIcon: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line sub" class:off={!s.trayIcon}>
            <div class="grow"><strong>Minimieren in den Infobereich</strong><span class="muted small">Das Fenster verschwindet aus der Taskleiste.</span></div>
            <input type="checkbox" class="toggle" disabled={!s.trayIcon} checked={s.minimizeToTray} onchange={(e) => save({ minimizeToTray: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line sub" class:off={!s.trayIcon}>
            <div class="grow"><strong>Schließen in den Infobereich</strong><span class="muted small">Das Programm läuft weiter. Ganz beenden über das Menü am Symbol.</span></div>
            <input type="checkbox" class="toggle" disabled={!s.trayIcon} checked={s.closeToTray} onchange={(e) => save({ closeToTray: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Fortschritt in der Taskleiste</strong><span class="muted small">Grüner Balken im Programmsymbol, solange gedruckt wird; gelb bei Pause. Die Restzeit steht im Hinweis am Symbol im Infobereich.</span></div>
            <input type="checkbox" class="toggle" checked={s.taskbarProgress} onchange={(e) => save({ taskbarProgress: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Seitenleiste eingeklappt</strong><span class="muted small">Nur Symbole, mehr Platz für Inhalte. <span class="kbd">Strg</span> + <span class="kbd">B</span> schaltet um.</span></div>
            <input type="checkbox" class="toggle" checked={s.sidebarCollapsed} onchange={(e) => save({ sidebarCollapsed: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Fenstergröße</strong><span class="muted small">Größe und Lage merkt sich das Programm von selbst. Zurücksetzen holt die ursprüngliche Größe, mittig auf diesem Bildschirm.</span></div>
            <button class="btn sm" onclick={() => app.run('window.reset', {}, 'Fenstergröße zurückgesetzt')}><Icon name="refresh" size={15} /> Zurücksetzen</button>
          </div>
          <div class="line">
            <div class="grow"><strong>Programm beenden</strong><span class="muted small">Trennt die Drucker und schließt auch das Symbol im Infobereich.</span></div>
            <button class="btn sm" onclick={() => call('app.quit')}><Icon name="power" size={15} /> Beenden</button>
          </div>
        </div>
      </section>

      <!-- Bibliothek -->
      <section id="set-lib" class="group">
        <h2>Bibliothek</h2>
        <div class="panel box">
          <div class="line top">
            <div class="grow"><strong>Ordner mit Modellen</strong><span class="muted small">Diese Ordner zeigt der Dateimanager. Unterordner wie „CNC“ oder „3D Druck“ erscheinen von selbst.</span></div>
            <button class="btn sm" onclick={addLibrary}><Icon name="plus" size={15} /> Ordner hinzufügen</button>
          </div>
          <ul class="paths">
            {#each s.libraries as l (l.id)}
              <li>
                <Icon name="folder" size={17} />
                <div class="grow"><strong>{l.name}</strong><span class="muted small ellipsis">{l.path}</span></div>
                <button class="btn ghost icon sm" title="Umbenennen" onclick={() => renameLibrary(l.id)}><Icon name="edit" size={15} /></button>
                <button class="btn ghost icon sm" title="Entfernen" onclick={() => removeLibrary(l.id)}><Icon name="close" size={15} /></button>
              </li>
            {:else}
              <li class="muted">Noch kein Ordner. Füge den Ordner hinzu, in dem deine 3MF- und STL-Dateien liegen.</li>
            {/each}
          </ul>
          <div class="line">
            <Icon name="queue" size={17} />
            <div class="grow"><strong>Warteschlange</strong><span class="muted small ellipsis">{s.queueFolder || 'nicht gesetzt'}</span></div>
            <button class="btn sm" onclick={() => pickFolder('queueFolder', 'Ordner für die Warteschlange wählen')}>Ändern</button>
          </div>
          <div class="line">
            <Icon name="archive" size={17} />
            <div class="grow"><strong>Gedruckt</strong><span class="muted small ellipsis">{s.archiveFolder || 'nicht gesetzt'}</span></div>
            <button class="btn sm" onclick={() => pickFolder('archiveFolder', 'Ordner für gedruckte Dateien wählen')}>Ändern</button>
          </div>
          <div class="line">
            <Icon name="download" size={17} />
            <div class="grow"><strong>Downloads</strong><span class="muted small ellipsis">{s.downloadsFolder || 'Download-Ordner von Windows'}</span></div>
            {#if s.downloadsFolder}<button class="btn sm ghost" onclick={() => save({ downloadsFolder: '' })}>Standard</button>{/if}
            <button class="btn sm" onclick={() => pickFolder('downloadsFolder', 'Download-Ordner wählen')}>Ändern</button>
          </div>
          <div class="line">
            <div class="grow"><strong>Beim Einreihen</strong><span class="muted small">Verschieben hält die Bibliothek aufgeräumt, Kopieren lässt das Original liegen.</span></div>
            <div class="seg">
              <button class:on={s.queueMode === 'move'} onclick={() => save({ queueMode: 'move' })}>Verschieben</button>
              <button class:on={s.queueMode === 'copy'} onclick={() => save({ queueMode: 'copy' })}>Kopieren</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Neue Dateien in der Warteschlange</strong><span class="muted small">Wo eingereihte und aus den Downloads übernommene Dateien landen.</span></div>
            <div class="seg">
              <button class:on={s.queueInsert === 'top'} onclick={() => save({ queueInsert: 'top' })}>Oben</button>
              <button class:on={s.queueInsert !== 'top'} onclick={() => save({ queueInsert: 'bottom' })}>Unten</button>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>Abgebrochene Drucke wieder nach oben</strong><span class="muted small">Ein abgebrochener oder fehlgeschlagener Druck aus der Warteschlange steht danach wieder an erster Stelle.</span></div>
            <input type="checkbox" class="toggle" checked={s.requeueTop} onchange={(e) => save({ requeueTop: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Doppelte Dateien erkennen</strong><span class="muted small">Vergleicht den Inhalt, nicht nur den Namen. Meldet beim Ablegen und in den Downloads, wenn es die Datei schon gibt.</span></div>
            <input type="checkbox" class="toggle" checked={s.duplicateCheck} onchange={(e) => save({ duplicateCheck: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Archiv nach Monaten ordnen</strong><span class="muted small">Legt Unterordner wie „2026-12“ an.</span></div>
            <input type="checkbox" class="toggle" checked={s.archiveByMonth} onchange={(e) => save({ archiveByMonth: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Vorschaubilder</strong><span class="muted small">Werden zwischengespeichert und bei Bedarf neu erzeugt.</span></div>
            <button class="btn sm" onclick={() => app.run('cache.clear', {}, 'Vorschaubilder gelöscht')}>Zwischenspeicher leeren</button>
          </div>
        </div>
      </section>

      <!-- Material -->
      <section id="set-mat" class="group">
        <h2>Material</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>„Wird knapp“ ab</strong><span class="muted small">Spulen unter dieser Restmenge erscheinen in der Übersicht. Jede Spule kann eine eigene Grenze haben (Bearbeiten → Mehr).</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="10" value={s.lowStockGrams} onchange={(e) => save({ lowStockGrams: +(e.currentTarget as HTMLInputElement).value })} />
              <span class="unit">g</span>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>An das Trocknen erinnern</strong><span class="muted small">Zählt die Tage seit dem Öffnen oder dem letzten Trocknen. Verschlossene Spulen zählen nicht.</span></div>
            <input type="checkbox" class="toggle" checked={s.dryReminder} onchange={(e) => save({ dryReminder: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          {#snippet days(key: 'dryDaysLow' | 'dryDaysMid' | 'dryDaysHigh', title: string, desc: string)}
            <div class="line sub" class:off={!s.dryReminder}>
              <div class="grow"><strong>{title}</strong><span class="muted small">{desc}</span></div>
              <div class="input-group w">
                <input class="input num" type="number" min="1" step="1" disabled={!s.dryReminder} value={s[key]} onchange={(e) => save({ [key]: Math.max(1, +(e.currentTarget as HTMLInputElement).value) })} />
                <span class="unit">Tage</span>
              </div>
            </div>
          {/snippet}
          {@render days('dryDaysLow', 'Wenig empfindlich', 'PLA, ABS, ASA und Ähnliche')}
          {@render days('dryDaysMid', 'Mittel', 'PETG, PET, PCTG, TPU')}
          {@render days('dryDaysHigh', 'Stark empfindlich', 'PA (Nylon), PC, PVA, BVOH, PPS')}
          <label class="line check-line">
            <div class="grow"><strong>Etiketten mit dem Scanner lesen</strong><span class="muted small">Ein USB-Barcodescanner, der den QR-Code eines Etiketts liest, öffnet die Spule direkt. Funktioniert überall außer in Eingabefeldern.</span></div>
            <input type="checkbox" class="toggle" checked={s.scannerInput} onchange={(e) => save({ scannerInput: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Neue Spulen</strong><span class="muted small">Nettogewicht und Gewicht der leeren Spule als Vorgabe.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="50" value={s.defaultNetWeight} onchange={(e) => save({ defaultNetWeight: +(e.currentTarget as HTMLInputElement).value })} />
              <span class="unit">g netto</span>
            </div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="5" value={s.defaultSpoolWeight} onchange={(e) => save({ defaultSpoolWeight: +(e.currentTarget as HTMLInputElement).value })} />
              <span class="unit">g leer</span>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Währung</strong></div>
            <select class="input w" value={s.currency} onchange={(e) => save({ currency: (e.currentTarget as HTMLSelectElement).value })}>
              <option value="EUR">Euro (€)</option>
              <option value="CHF">Schweizer Franken</option>
              <option value="USD">US-Dollar</option>
              <option value="GBP">Pfund</option>
            </select>
          </div>
          <div class="line top">
            <div class="grow"><strong>Lagerorte</strong><span class="muted small">Zum Beispiel Trockenbox, Regal oben, AMS.</span></div>
          </div>
          <div class="tags">
            {#each s.locations as l}
              <span class="chip on">{l}<button class="x" aria-label="{l} entfernen" onclick={() => save({ locations: s.locations.filter((x) => x !== l) })}><Icon name="close" size={12} /></button></span>
            {/each}
            <form class="addtag" onsubmit={(e) => { e.preventDefault(); addLocation() }}>
              <input class="input sm" placeholder="Neuer Ort" bind:value={newLoc} />
              <button class="btn sm" disabled={!newLoc.trim()}>Hinzufügen</button>
            </form>
          </div>
          <div class="line top">
            <div class="grow"><strong>Leergewicht je Marke</strong><span class="muted small">Für das Wiegen. Lernt die App beim Anlegen von Spulen mit.</span></div>
          </div>
          <table class="table bw">
            <tbody>
              {#each Object.entries(s.brandSpoolWeights).sort((a, b) => a[0].localeCompare(b[0])) as [b, w]}
                <tr><td>{b}</td><td class="num" style="text-align:right">{w} g</td><td style="width:40px"><button class="btn ghost icon sm" aria-label="Entfernen" onclick={() => removeBrandWeight(b)}><Icon name="close" size={14} /></button></td></tr>
              {/each}
              <tr>
                <td><input class="input sm" placeholder="Marke" list="brands" bind:value={newBrand} /></td>
                <td><input class="input sm num" type="number" placeholder="Gramm" bind:value={newBrandW} /></td>
                <td><button class="btn sm icon" aria-label="Hinzufügen" disabled={!newBrand.trim() || !newBrandW} onclick={addBrandWeight}><Icon name="plus" size={14} /></button></td>
              </tr>
            </tbody>
          </table>
          <datalist id="brands">{#each BRAND_NAMES as b}<option value={b}></option>{/each}</datalist>
        </div>
      </section>

      <!-- Druck und Verbrauch -->
      <section id="set-print" class="group">
        <h2>Druck und Verbrauch</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>Verbrauch nach dem Druck</strong><span class="muted small">Die Gramm stammen aus der 3MF-Datei. Bei Abbruch wird anteilig gerechnet.</span></div>
            <div class="seg">
              <button class:on={s.usageBooking === 'ask'} onclick={() => save({ usageBooking: 'ask' })}>Nachfragen</button>
              <button class:on={s.usageBooking === 'auto'} onclick={() => save({ usageBooking: 'auto' })}>Sofort buchen</button>
              <button class:on={s.usageBooking === 'off'} onclick={() => save({ usageBooking: 'off' })}>Nicht buchen</button>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>Restmenge vom AMS übernehmen</strong><span class="muted small">Nur für Bambu-Spulen mit RFID. Nicht zusammen mit dem Buchen nach dem Druck nutzen, sonst zählt der Verbrauch doppelt.</span></div>
            <input type="checkbox" class="toggle" checked={s.useRfidRemain} onchange={(e) => save({ useRfidRemain: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Neue RFID-Spulen selbst anlegen</strong><span class="muted small">Steckt eine unbekannte Bambu-Spule im AMS, entsteht dafür eine Spule im Bestand.</span></div>
            <input type="checkbox" class="toggle" checked={s.autoCreateRfidSpools} onchange={(e) => save({ autoCreateRfidSpools: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Nach dem Druck archivieren</strong><span class="muted small">Die Datei wandert aus der Warteschlange ins Archiv, sobald der Druck fertig ist.</span></div>
            <input type="checkbox" class="toggle" checked={s.archiveAfterPrint} onchange={(e) => save({ archiveAfterPrint: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Vor dem Löschen fragen</strong><span class="muted small">Gelöschte Dateien landen immer im Papierkorb.</span></div>
            <input type="checkbox" class="toggle" checked={s.confirmDelete} onchange={(e) => save({ confirmDelete: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Strompreis</strong><span class="muted small">Für die Stromkosten je Druck im Verlauf. 0 rechnet keinen Strom.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="0.01" value={s.energyPrice} onchange={(e) => save({ energyPrice: Math.max(0, +(e.currentTarget as HTMLInputElement).value) })} />
              <span class="unit">{s.currency}/kWh</span>
            </div>
          </div>
          <div class="line sub" class:off={!(s.energyPrice > 0)}>
            <div class="grow"><strong>Leistung beim Drucken</strong><span class="muted small">Ein Schätzwert im Durchschnitt über den ganzen Druck. Genauer wird er mit einer Messsteckdose.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="1" step="10" disabled={!(s.energyPrice > 0)} value={s.printWatts} onchange={(e) => save({ printWatts: Math.max(1, +(e.currentTarget as HTMLInputElement).value) })} />
              <span class="unit">W</span>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>K-Wert beim Zuordnen ins AMS</strong><span class="muted small">Der Druckausgleich (Pressure Advance) wird je Spule, Drucker und Düse gemerkt. „Profil wählen“ nimmt die Kalibrierung, die im Drucker gespeichert ist; „Wert setzen“ schreibt die Zahl direkt ins Fach.</span></div>
            <div class="seg">
              <button class:on={s.kMode === 'select'} onclick={() => save({ kMode: 'select' })}>Profil wählen</button>
              <button class:on={s.kMode === 'set'} onclick={() => save({ kMode: 'set' })}>Wert setzen</button>
              <button class:on={s.kMode === 'off'} onclick={() => save({ kMode: 'off' })}>Aus</button>
            </div>
          </div>
          <label class="line check-line sub">
            <div class="grow"><strong>K-Werte vom Drucker lernen</strong><span class="muted small">Kalibriert der Drucker ein Fach (oder wählst du in Bambu Studio ein Profil), merkt sich die Spule den Wert. So bleibt er auch nach dem Wechsel in ein anderes Fach.</span></div>
            <input type="checkbox" class="toggle" checked={s.kLearn} onchange={(e) => save({ kLearn: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Düse prüfen</strong><span class="muted small">Vergleicht vor dem Druck die Düse aus der Datei mit der eingebauten: Durchmesser und ob Edelstahl für CF- oder GF-Filament reicht.</span></div>
            <div class="seg">
              <button class:on={s.nozzleCheck === 'warn'} onclick={() => save({ nozzleCheck: 'warn' })}>Warnen</button>
              <button class:on={s.nozzleCheck === 'block'} onclick={() => save({ nozzleCheck: 'block' })}>Druck sperren</button>
              <button class:on={s.nozzleCheck === 'off'} onclick={() => save({ nozzleCheck: 'off' })}>Aus</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>„Druck fast fertig“</strong><span class="muted small">So viele Minuten vor dem Ende kommt der Hinweis. 0 schaltet ihn ab.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" max="120" step="1" value={s.almostDoneMinutes} onchange={(e) => save({ almostDoneMinutes: Math.max(0, Math.min(120, Math.round(num(e)))) })} />
              <span class="unit">min</span>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>Fehlermeldungen in Klartext aktuell halten</strong><span class="muted small">Die Liste von Bambu Lab ist eingebaut{app.info?.hms ? ` (${app.info.hms.count} Texte)` : ''}. Eingeschaltet lädt die App sie höchstens einmal im Monat neu{s.hmsCheckedAt ? `, zuletzt am ${new Date(s.hmsCheckedAt).toLocaleDateString('de-AT')}` : ''}.</span></div>
            <button class="btn ghost sm" disabled={hmsBusy} onclick={(e) => { e.preventDefault(); refreshHms() }}>{hmsBusy ? 'Lädt …' : 'Jetzt laden'}</button>
            <input type="checkbox" class="toggle" checked={s.hmsOnline} onchange={(e) => save({ hmsOnline: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Drucker</strong><span class="muted small">{app.data.printers.length ? `${app.data.printers.length} eingerichtet` : 'Noch keiner eingerichtet'}</span></div>
            <button class="btn sm" onclick={() => app.go('printers')}>Zu den Druckern</button>
          </div>
        </div>
      </section>

      <!-- Planung und Kosten -->
      <section id="set-plan" class="group">
        <h2>Planung und Kosten</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>Kosten je Datei zeigen</strong><span class="muted small">In Warteschlange, Archiv und Druckdialog: Material nach dem Preis der passenden Spule (sonst Durchschnitt des Materials){s.energyPrice > 0 ? ' und Strom' : ''}.</span></div>
            <input type="checkbox" class="toggle" checked={s.showFileCost} onchange={(e) => save({ showFileCost: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Pause zwischen zwei Drucken</strong><span class="muted small">Für den Zeitplan der Warteschlange: Platte abnehmen, reinigen, aufheizen.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" max="240" step="5" value={s.planGapMin} onchange={(e) => save({ planGapMin: Math.max(0, Math.min(240, Math.round(num(e)))) })} />
              <span class="unit">min</span>
            </div>
          </div>
          <label class="line check-line sub" class:off={!s.quietHours}>
            <div class="grow"><strong>Warnen, wenn ein Druck in die Ruhezeit läuft</strong><span class="muted small">{s.quietHours ? `Ruhezeit ${s.quietFrom} bis ${s.quietTo}, einstellbar unter „Hinweise“.` : 'Erst die Ruhezeit unter „Hinweise“ einschalten.'}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.quietHours} checked={s.planWarnQuiet} onchange={(e) => save({ planWarnQuiet: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>Nachkauf-Prognose: Zeitraum</strong><span class="muted small">Aus dem Verbrauch dieser Tage rechnet die App, wann eine Sorte leer ist.</span></div>
            <div class="seg">
              {#each [30, 90, 180, 365] as d}<button class:on={s.forecastDays === d} onclick={() => save({ forecastDays: d })}>{d} Tage</button>{/each}
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>Vorwarnung</strong><span class="muted small">Ab so vielen Tagen bis leer gilt eine Sorte als „bald leer“.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="1" max="180" step="1" value={s.forecastWarnDays} onchange={(e) => save({ forecastWarnDays: Math.max(1, Math.min(180, Math.round(num(e)))) })} />
              <span class="unit">Tage</span>
            </div>
          </div>
          <label class="line check-line sub">
            <div class="grow"><strong>Auf die Einkaufsliste setzen</strong><span class="muted small">„Bald leer“ landet bei „Wird knapp“ auf der Übersicht, mit Shop-Link, auch wenn noch viel auf der Spule ist.</span></div>
            <input type="checkbox" class="toggle" checked={s.forecastToCart} onchange={(e) => save({ forecastToCart: checked(e) })} />
          </label>
        </div>
      </section>

      <!-- Kamera und Aufnahmen -->
      <section id="set-cam" class="group">
        <h2>Kamera und Aufnahmen</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>Jeden Druck als Video aufnehmen</strong><span class="muted small">In voller Qualität der Kamera: das Video wird nur kopiert, nicht neu kodiert. Bei P1 und A1 entsteht es aus den Einzelbildern (nahezu verlustfrei, aber nur so flüssig wie deren Kamera).</span></div>
            <input type="checkbox" class="toggle" checked={s.recordVideo} onchange={(e) => save({ recordVideo: checked(e) })} />
          </label>
          <div class="line sub">
            <div class="grow"><strong>Ordner</strong><span class="muted small ellipsis">{s.recordFolder || app.info?.recordDir || 'Videos\Materialmanager Aufnahmen'}</span></div>
            {#if s.recordFolder}<button class="btn ghost sm" onclick={() => resetDir('recordFolder')}>Standard</button>{/if}
            <button class="btn sm" onclick={() => pickDir('recordFolder', 'Ordner für Videoaufnahmen wählen')}>Ändern</button>
          </div>
          <div class="line sub">
            <div class="grow"><strong>Nach dem Druck weiter aufnehmen</strong><span class="muted small">Damit das fertige Teil noch im Bild ist.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" max="300" step="5" value={s.recordTailSec} onchange={(e) => save({ recordTailSec: Math.max(0, Math.min(300, Math.round(num(e)))) })} />
              <span class="unit">s</span>
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>Aufnahmen behalten</strong><span class="muted small">Ältere löscht die App selbst. 0 behält sie für immer.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="1" value={s.recordKeepDays} onchange={(e) => save({ recordKeepDays: Math.max(0, Math.round(num(e))) })} />
              <span class="unit">Tage</span>
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>Höchstens so viel Platz</strong><span class="muted small">Wird es mehr, gehen die ältesten Aufnahmen zuerst. 0 ohne Grenze. Belegt: {(videoBytes / 1024 ** 3).toLocaleString('de-AT', { maximumFractionDigits: 1 })} GB in {(app.data.videos ?? []).length} Aufnahmen.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="1" value={s.recordMaxGb} onchange={(e) => save({ recordMaxGb: Math.max(0, num(e)) })} />
              <span class="unit">GB</span>
            </div>
            <button class="btn ghost sm" onclick={async () => { const n = await app.run<number>('record.cleanup'); app.toast(n ? `${n} Aufnahmen gelöscht` : 'Nichts zu löschen', 'ok') }}>Jetzt aufräumen</button>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>Foto am Ende jedes Drucks</strong><span class="muted small">Erscheint im Verlauf beim Druck. Auch bei Abbruch, damit man sieht, was schiefging.</span></div>
            <input type="checkbox" class="toggle" checked={s.jobPhoto} onchange={(e) => save({ jobPhoto: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Foto nach der ersten Schicht</strong><span class="muted small">Zeigt, ob die erste Schicht gut haftet. Mit Handy-Hinweis lässt sich das von unterwegs prüfen.</span></div>
            <input type="checkbox" class="toggle" checked={s.firstLayerPhoto} onchange={(e) => save({ firstLayerPhoto: checked(e) })} />
          </label>
          <div class="line sub" class:off={!s.jobPhoto && !s.firstLayerPhoto}>
            <div class="grow"><strong>Fotos behalten</strong><span class="muted small">0 behält sie für immer.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="1" value={s.photoKeepDays} onchange={(e) => save({ photoKeepDays: Math.max(0, Math.round(num(e))) })} />
              <span class="unit">Tage</span>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>Zeitraffer vom Drucker holen</strong><span class="muted small">Ist beim Druck „Zeitraffer aufnehmen“ an, rendert der Drucker danach ein Video. Die App holt es und hängt es an den Druck im Verlauf.</span></div>
            <input type="checkbox" class="toggle" checked={s.fetchTimelapse} onchange={(e) => save({ fetchTimelapse: checked(e) })} />
          </label>
          <div class="line sub" class:off={!s.fetchTimelapse}>
            <div class="grow"><strong>Ordner</strong><span class="muted small ellipsis">{s.timelapseFolder || app.info?.timelapseDir || 'Videos\Materialmanager Zeitraffer'}</span></div>
            {#if s.timelapseFolder}<button class="btn ghost sm" onclick={() => resetDir('timelapseFolder')}>Standard</button>{/if}
            <button class="btn sm" disabled={!s.fetchTimelapse} onclick={() => pickDir('timelapseFolder', 'Ordner für Zeitraffer wählen')}>Ändern</button>
          </div>
          <label class="line check-line sub" class:off={!s.fetchTimelapse}>
            <div class="grow"><strong>Danach auf dem Drucker löschen</strong><span class="muted small">Spart Platz auf dem Druckerspeicher.</span></div>
            <input type="checkbox" class="toggle" disabled={!s.fetchTimelapse} checked={s.deleteTimelapseOnPrinter} onchange={(e) => save({ deleteTimelapseOnPrinter: checked(e) })} />
          </label>
          <p class="muted small foot">Aufnahmen und Fotos brauchen ffmpeg (unter „Programme“). Läuft eine Aufnahme, nutzt die Liveansicht dieselbe Verbindung zur Kamera.</p>
        </div>
      </section>

      <!-- Hinweise -->
      <section id="set-notify" class="group">
        <h2>Hinweise</h2>
        <div class="panel box">
          {#snippet note(key: 'notifyPrintDone' | 'notifyPrintError' | 'notifyLowStock' | 'notifyUpdate' | 'notifyMaintenance' | 'notifyDownloads', title: string, desc: string)}
            <label class="line check-line">
              <div class="grow"><strong>{title}</strong><span class="muted small">{desc}</span></div>
              <input type="checkbox" class="toggle" checked={s[key]} onchange={(e) => save({ [key]: (e.currentTarget as HTMLInputElement).checked })} />
            </label>
          {/snippet}
          {@render note('notifyPrintDone', 'Druck fertig', 'Ein Klick auf die Meldung öffnet die Drucker.')}
          {@render note('notifyPrintError', 'Druck abgebrochen oder fehlgeschlagen', 'Auch wenn der Drucker den Druck wegen eines Fehlers stoppt.')}
          {@render note('notifyLowStock', 'Spule wird knapp', `Einmal je Spule, sobald sie unter die Warngrenze fällt (Standard ${s.lowStockGrams} g).`)}
          {@render note('notifyMaintenance', 'Wartung fällig', 'Einmal je Aufgabe, bis sie als erledigt markiert ist.')}
          {@render note('notifyDownloads', 'Neue Druckdatei in den Downloads', 'Sobald der Browser eine 3MF-, STL- oder STEP-Datei fertig geladen hat.')}
          {@render note('notifyUpdate', 'Neue Programmversion', 'Nur wenn unter „Programm-Update“ nicht „Aus“ gewählt ist.')}
          <label class="line check-line">
            <div class="grow"><strong>Druck fast fertig</strong><span class="muted small">{s.almostDoneMinutes > 0 ? `${s.almostDoneMinutes} Minuten vor dem Ende, einstellbar unter „Druck und Verbrauch“.` : 'Unter „Druck und Verbrauch“ ausgeschaltet (0 Minuten).'}</span></div>
            <input type="checkbox" class="toggle" checked={s.notifyAlmostDone} onchange={(e) => save({ notifyAlmostDone: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Teil kann runter</strong><span class="muted small">Nach einem fertigen Druck, sobald das Druckbett abgekühlt ist. Abgekühlt löst sich das Teil leichter und die Platte verzieht sich nicht.</span></div>
            <input type="checkbox" class="toggle" checked={s.coolNotify} onchange={(e) => save({ coolNotify: checked(e) })} />
          </label>
          <div class="line sub" class:off={!s.coolNotify}>
            <div class="grow"><strong>Abgekühlt unter</strong><span class="muted small">PLA löst sich auf der Texturplatte meist ab etwa 30 °C, PETG eher bei Raumtemperatur.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="20" max="60" step="1" disabled={!s.coolNotify} value={s.coolTemp} onchange={(e) => save({ coolTemp: Math.max(20, Math.min(60, Math.round(num(e)))) })} />
              <span class="unit">°C</span>
            </div>
          </div>
          <label class="line check-line sub" class:off={!s.coolNotify}>
            <div class="grow"><strong>Danach das Licht ausschalten</strong><span class="muted small">Die Kammerbeleuchtung geht aus, sobald der Hinweis kommt.</span></div>
            <input type="checkbox" class="toggle" disabled={!s.coolNotify} checked={s.coolLightOff} onchange={(e) => save({ coolLightOff: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>Ruhezeit</strong><span class="muted small">In dieser Zeit erscheinen keine Hinweiskarten. Die Meldungen in der App bleiben.</span></div>
            <input type="checkbox" class="toggle" checked={s.quietHours} onchange={(e) => save({ quietHours: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line sub" class:off={!s.quietHours}>
            <div class="grow"><strong>Von – bis</strong><span class="muted small">Geht auch über Mitternacht, zum Beispiel 22:00 bis 07:00.</span></div>
            <input class="input time" type="time" disabled={!s.quietHours} value={s.quietFrom} onchange={(e) => save({ quietFrom: (e.currentTarget as HTMLInputElement).value })} />
            <span class="muted">–</span>
            <input class="input time" type="time" disabled={!s.quietHours} value={s.quietTo} onchange={(e) => save({ quietTo: (e.currentTarget as HTMLInputElement).value })} />
          </div>
          <p class="muted small foot">Die Hinweise erscheinen als Karte unten rechts über der Taskleiste, auch wenn das Fenster im Infobereich liegt. Ist das Fenster gerade vorne, reicht die Meldung in der App.</p>
        </div>
      </section>

      <!-- Hinweise aufs Handy -->
      <section id="set-push" class="group">
        <h2>Hinweise aufs Handy</h2>
        <div class="panel box">
          <p class="muted small intro">Kein Konto beim Materialmanager nötig: die Hinweise gehen direkt an einen Dienst, den du selbst einrichtest. Leere Felder bleiben aus.</p>
          <div class="line start">
            <span class="svc discord">D</span>
            <div class="grow"><strong>Discord</strong><span class="muted small">Webhook-Adresse aus den Kanaleinstellungen: Integrationen → Webhooks → Neuer Webhook → URL kopieren.</span>
              <input class="input" type="url" placeholder="https://discord.com/api/webhooks/…" value={s.pushDiscord} onchange={(e) => save({ pushDiscord: (e.currentTarget as HTMLInputElement).value.trim() })} />
            </div>
          </div>
          <div class="line start">
            <span class="svc ntfy">n</span>
            <div class="grow"><strong>ntfy</strong><span class="muted small">Kostenlose App ohne Anmeldung. Ein schwer zu erratendes Thema wählen und in der App abonnieren.</span>
              <input class="input" type="url" placeholder="https://ntfy.sh/mein-drucker-7f3k" value={s.pushNtfy} onchange={(e) => save({ pushNtfy: (e.currentTarget as HTMLInputElement).value.trim() })} />
            </div>
          </div>
          <div class="line start">
            <span class="svc tg">T</span>
            <div class="grow"><strong>Telegram</strong><span class="muted small">Bot bei @BotFather anlegen, Token eintragen, dem Bot schreiben und die Chat-ID eintragen.</span>
              <div class="two">
                <input class="input" type="password" autocomplete="off" placeholder="Bot-Token" value={s.pushTelegramToken} onchange={(e) => save({ pushTelegramToken: (e.currentTarget as HTMLInputElement).value.trim() })} />
                <input class="input" placeholder="Chat-ID" value={s.pushTelegramChat} onchange={(e) => save({ pushTelegramChat: (e.currentTarget as HTMLInputElement).value.trim() })} />
              </div>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>Testhinweis</strong><span class="muted small">{pushReady ? 'Geht an alle eingetragenen Dienste.' : 'Erst einen Dienst eintragen.'}</span></div>
            <button class="btn sm" disabled={!pushReady || pushBusy} onclick={testPush}><Icon name="send" size={15} /> {pushBusy ? 'Sendet …' : 'Senden'}</button>
          </div>
          <div class="line start" class:off={!pushReady}>
            <div class="grow"><strong>Wann</strong><span class="muted small">Unabhängig von den Hinweisen auf dem PC.</span>
              <div class="evs">
                {#each PUSH_EVENTS as [ev, title, desc]}
                  <label class="ev" class:on={s.pushEvents.includes(ev)}>
                    <input type="checkbox" checked={s.pushEvents.includes(ev)} disabled={!pushReady} onchange={(e) => togglePush(ev, checked(e))} />
                    <span><strong>{title}</strong>{#if desc}<span class="muted small">{desc}</span>{/if}</span>
                  </label>
                {/each}
              </div>
            </div>
          </div>
          <label class="line check-line" class:off={!pushReady}>
            <div class="grow"><strong>Kamerafoto mitschicken</strong><span class="muted small">Bei fertig, abgebrochen und erster Schicht.</span></div>
            <input type="checkbox" class="toggle" disabled={!pushReady} checked={s.pushPhoto} onchange={(e) => save({ pushPhoto: checked(e) })} />
          </label>
          <label class="line check-line" class:off={!pushReady}>
            <div class="grow"><strong>Ruhezeit auch hier</strong><span class="muted small">{s.quietHours ? `Von ${s.quietFrom} bis ${s.quietTo} kommt nichts aufs Handy.` : 'Die Ruhezeit ist unter „Hinweise“ ausgeschaltet.'}</span></div>
            <input type="checkbox" class="toggle" disabled={!pushReady} checked={s.pushQuiet} onchange={(e) => save({ pushQuiet: checked(e) })} />
          </label>
        </div>
      </section>

      <!-- Programme -->
      <!-- Handy im Heimnetz -->
      <section id="set-web" class="group">
        <h2>Handy im Heimnetz</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>Seite fürs Handy</strong><span class="muted small">Status, Kamerabild, Pause und Abbrechen im Browser des Handys, solange es im selben WLAN ist. Beim ersten Einschalten fragt die Windows-Firewall nach; dort nur „Private Netzwerke“ erlauben.</span></div>
            <input type="checkbox" class="toggle" checked={s.webEnabled} onchange={(e) => toggleWeb(checked(e))} />
          </label>
          {#if s.webEnabled}
            <div class="line sub">
              <div class="grow">
                {#if web?.error}<strong class="badc">Läuft nicht</strong><span class="muted small">{web.error}</span>
                {:else if web?.running}<strong>Erreichbar unter</strong>
                  <span class="small urls">{#each web.urls as u}<button class="lnk" title="Adresse kopieren" onclick={() => { navigator.clipboard.writeText(u); app.toast('Adresse kopiert', 'ok') }}>{u}</button>{:else}<span class="muted">Kein Netzwerk gefunden</span>{/each}</span>
                {:else}<strong>Startet …</strong>{/if}
              </div>
            </div>
          {/if}
          <div class="line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>PIN</strong><span class="muted small">Mindestens 4 Zeichen. Das Handy bleibt 30 Tage angemeldet; nach 5 falschen Versuchen ist es einige Minuten gesperrt.</span></div>
            <div class="input-group">
              <input class="input pin" type={showPin ? 'text' : 'password'} autocomplete="off" maxlength="32" disabled={!s.webEnabled} value={s.webPin} onchange={(e) => save({ webPin: (e.currentTarget as HTMLInputElement).value.trim() })} />
              <button class="btn icon sm" title={showPin ? 'PIN verbergen' : 'PIN zeigen'} disabled={!s.webEnabled} onclick={() => (showPin = !showPin)}><Icon name={showPin ? 'eyeOff' : 'eye'} size={15} /></button>
            </div>
            <button class="btn sm" disabled={!s.webEnabled} onclick={newPin}>Neue PIN</button>
          </div>
          <div class="line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>Port</strong><span class="muted small">Nur ändern, wenn ein anderes Programm ihn schon nutzt.</span></div>
            <input class="input num w" type="number" min="1024" max="65535" disabled={!s.webEnabled} value={s.webPort} onchange={(e) => save({ webPort: Math.max(1024, Math.min(65535, Math.round(num(e)))) })} />
          </div>
          <label class="line check-line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>Steuern erlauben</strong><span class="muted small">Pause, Fortsetzen, Abbrechen und Licht. Aus: das Handy sieht nur zu.</span></div>
            <input type="checkbox" class="toggle" disabled={!s.webEnabled} checked={s.webControl} onchange={(e) => save({ webControl: checked(e) })} />
          </label>
          <label class="line check-line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>Kamerabild zeigen</strong><span class="muted small">Ein Standbild alle paar Sekunden, damit das WLAN nicht leidet.</span></div>
            <input type="checkbox" class="toggle" disabled={!s.webEnabled} checked={s.webCamera} onchange={(e) => save({ webCamera: checked(e) })} />
          </label>
          <label class="line check-line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>Nur aus dem eigenen Netz</strong><span class="muted small">Lässt nur private Adressen zu (192.168.…, 10.…, auch Tailscale). Aus nur, wenn du weißt, warum.</span></div>
            <input type="checkbox" class="toggle" disabled={!s.webEnabled} checked={s.webLanOnly} onchange={(e) => save({ webLanOnly: checked(e) })} />
          </label>
        </div>
      </section>

      <section id="set-apps" class="group">
        <h2>Programme</h2>
        <div class="panel box">
          <div class="line">
            <Icon name="layers" size={17} />
            <div class="grow"><strong>Slicer</strong><span class="muted small ellipsis">{s.slicerPath || (app.info?.slicer ? `Gefunden: ${app.info.slicer}` : 'Bambu Studio wurde nicht gefunden')}</span></div>
            {#if s.slicerPath}<button class="btn ghost sm" onclick={() => save({ slicerPath: '' })}>Automatisch</button>{/if}
            <button class="btn sm" onclick={() => pickExe('slicerPath', 'Slicer wählen (zum Beispiel bambu-studio.exe oder orca-slicer.exe)')}>Wählen</button>
          </div>
          <div class="line">
            <Icon name="camera" size={17} />
            <div class="grow">
              <strong>ffmpeg für die Kamera</strong>
              <span class="muted small ellipsis">
                {#if ff?.active}Verwendet: {ff.active.version} ({ffSource(ff.active.source)}){#if ff.active.source !== 'bundled'} · {ff.active.path}{/if}
                {:else if ff?.mode === 'custom'}Noch keine ffmpeg.exe gewählt.
                {:else if ff}Keine Fassung gefunden.
                {:else}Wird gesucht …{/if}
              </span>
            </div>
            <div class="seg">
              <button class:on={s.ffmpegMode === 'auto'} onclick={() => setFfmpegMode('auto')}>Automatisch</button>
              <button class:on={s.ffmpegMode === 'bundled'} onclick={() => setFfmpegMode('bundled')}>Mitgeliefert</button>
              <button class:on={s.ffmpegMode === 'custom'} onclick={() => setFfmpegMode('custom')}>Eigenes</button>
            </div>
          </div>
          <p class="hint muted small">
            {#if s.ffmpegMode === 'auto'}Nimmt die neueste Fassung: die mitgelieferte oder eine schon installierte (zum Beispiel über winget). Bei gleicher Version die mitgelieferte.
            {:else if s.ffmpegMode === 'bundled'}Nimmt nur das ffmpeg, das mit dem Materialmanager kommt{ff?.own ? ` (${ff.own.version})` : ''}. Es wird mit dem Programm-Update aktuell gehalten.
            {:else}Nimmt genau die gewählte ffmpeg.exe. Updates dafür kommen nicht vom Materialmanager.{/if}
          </p>
          {#if s.ffmpegMode === 'custom'}
            <div class="line sub">
              <div class="grow"><strong>Gewählt</strong><span class="muted small ellipsis">{s.ffmpegPath || 'Keine'}</span></div>
              <button class="btn sm" onclick={pickFfmpeg}>Wählen</button>
            </div>
            {#each ff?.installed ?? [] as f (f.path)}
              <div class="line sub">
                <div class="grow"><strong class="num">{f.version}</strong><span class="muted small ellipsis">{f.path}</span></div>
                {#if s.ffmpegPath.toLowerCase() === f.path.toLowerCase()}<span class="badge ok">In Verwendung</span>
                {:else}<button class="btn ghost sm" onclick={() => useFfmpeg(f.path)}>Verwenden</button>{/if}
              </div>
            {:else}
              <p class="hint muted small">Kein installiertes ffmpeg gefunden (gesucht in PATH, winget und C:\ffmpeg).</p>
            {/each}
          {/if}
        </div>
      </section>

      <!-- Daten -->
      <section id="set-data" class="group">
        <h2>Daten</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>Sicherung</strong><span class="muted small">Eine Datei mit Spulen, Drucken und Einstellungen. Täglich legt die App zusätzlich selbst eine an.</span></div>
            <button class="btn sm" onclick={async () => { const f = await app.run<string>('data.exportJson'); if (f) app.toast('Sicherung gespeichert', 'ok') }}><Icon name="download" size={15} /> Speichern</button>
            <button class="btn sm" onclick={importBackup}><Icon name="upload" size={15} /> Einspielen</button>
          </div>
          <div class="line sub">
            <div class="grow"><strong>Tägliche Sicherungen behalten</strong><span class="muted small">Je Ordner die neuesten.</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="1" max="3650" step="1" value={s.backupKeepDays} onchange={(e) => save({ backupKeepDays: Math.max(1, Math.min(3650, Math.round(num(e)))) })} />
              <span class="unit">Tage</span>
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>Zusätzlich sichern nach</strong><span class="muted small ellipsis">{s.backupFolder || 'Nur im Programmordner. Ein zweiter Ort (OneDrive, USB-Stick, NAS) schützt vor einem Plattenausfall.'}</span></div>
            {#if s.backupFolder}<button class="btn ghost sm" onclick={() => resetDir('backupFolder')}>Entfernen</button>{/if}
            <button class="btn sm" onclick={() => pickDir('backupFolder', 'Zweiten Ordner für Sicherungen wählen')}>{s.backupFolder ? 'Ändern' : 'Wählen'}</button>
            <button class="btn sm" onclick={backupNow}>Jetzt sichern</button>
          </div>
          <div class="line">
            <div class="grow"><strong>Spulen aus CSV</strong><span class="muted small">Spalten wie beim CSV-Export der Spulenliste. Trennzeichen Strichpunkt oder Komma.</span></div>
            <button class="btn sm" onclick={importCsv}><Icon name="upload" size={15} /> CSV einlesen</button>
          </div>
          <div class="line">
            <div class="grow"><strong>Speicherort</strong><span class="muted small ellipsis">{app.info?.dataFile ?? ''}</span></div>
            <button class="btn sm" onclick={() => call('app.openFolder', { which: 'data' })}>Datenordner</button>
            <button class="btn sm" onclick={() => call('app.openFolder', { which: 'backups' })}>Sicherungen</button>
            <button class="btn ghost sm" onclick={() => call('app.openFolder', { which: 'log' })}>Protokoll</button>
          </div>
        </div>
      </section>

      <!-- Programm-Update -->
      <section id="set-update" class="group">
        <h2>Programm-Update</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow">
              <div class="vline">
                <strong>Version {u?.current ?? app.info?.version ?? '–'}</strong>
                {#if !u || u.state === 'idle'}<span class="badge">Noch nicht geprüft</span>
                {:else if u.state === 'checking'}<span class="badge">Wird geprüft …</span>
                {:else if u.state === 'current'}<span class="badge ok">Aktuell</span>
                {:else if u.state === 'available'}<span class="badge accent">v{u.latest} verfügbar</span>
                {:else if u.state === 'downloading'}<span class="badge accent">Lädt v{u.latest} …</span>
                {:else if u.state === 'ready'}<span class="badge accent">v{u.latest} bereit</span>
                {:else}<span class="badge bad">Prüfung fehlgeschlagen</span>{/if}
              </div>
              <span class="muted small">
                {#if u?.state === 'ready'}Wird beim Beenden installiert.
                {:else if u?.state === 'error'}{u.error}
                {:else}{checkedText(u?.checkedAt)}{/if}
              </span>
            </div>
            {#if u?.state === 'ready'}
              <button class="btn primary sm" onclick={installUpdate}><Icon name="refresh" size={15} /> Jetzt neu starten</button>
            {:else if u?.state === 'available'}
              <button class="btn primary sm" onclick={installUpdate}><Icon name="download" size={15} /> {u.canInstall ? 'Jetzt aktualisieren' : 'Zur Release-Seite'}</button>
            {:else}
              <button class="btn sm" disabled={u?.state === 'checking' || u?.state === 'downloading'} onclick={checkUpdate}><Icon name="refresh" size={15} /> Jetzt prüfen</button>
            {/if}
          </div>
          {#if u?.state === 'downloading'}
            <div class="dl">
              <div class="bar"><i style:width="{u.total > 0 ? (u.got / u.total) * 100 : 0}%"></i></div>
              <div class="dl-text small num"><span class="muted">{mb(u.got)}{u.total > 0 ? ` von ${mb(u.total)}` : ''}</span><span>{u.total > 0 ? Math.round((u.got / u.total) * 100) : 0} %</span></div>
            </div>
          {/if}
          {#if updateMany && u?.news.length}
            <div class="news">
              <strong>Das ist neu in v{u.latest}</strong>
              <ul>{#each u.news as n}<li>{n}</li>{/each}</ul>
              {#if !u.signed}<p class="small bad-text">Dieses Update hat keine gültige Signatur und wird nicht installiert.</p>{/if}
            </div>
          {/if}
          <div class="line">
            <div class="grow"><strong>Updates</strong>
              <span class="muted small">
                {#if s.updateMode === 'auto'}Lädt signierte Updates im Hintergrund und installiert sie erst beim Beenden, nie mitten in der Arbeit.
                {:else if s.updateMode === 'notify'}Prüft einmal am Tag und meldet eine neue Version. Installiert wird erst auf Klick.
                {:else}Fragt nie von selbst bei GitHub nach. „Jetzt prüfen“ geht trotzdem.{/if}
              </span>
            </div>
            <div class="seg">
              <button class:on={s.updateMode === 'auto'} onclick={() => save({ updateMode: 'auto' })}>Automatisch</button>
              <button class:on={s.updateMode === 'notify'} onclick={() => save({ updateMode: 'notify' })}>Nur Hinweis</button>
              <button class:on={s.updateMode === 'off'} onclick={() => save({ updateMode: 'off' })}>Aus</button>
            </div>
          </div>
          <div class="line">
            <Icon name="camera" size={17} />
            <div class="grow">
              <div class="vline">
                <strong>ffmpeg {fu?.current ?? '–'}</strong>
                {#if !fu || fu.state === 'idle'}<span class="badge">Noch nicht geprüft</span>
                {:else if fu.state === 'checking'}<span class="badge">Wird geprüft …</span>
                {:else if fu.state === 'current'}<span class="badge ok">Aktuell</span>
                {:else if fu.state === 'available'}<span class="badge accent">{fu.latest} verfügbar</span>
                {:else if fu.state === 'downloading'}<span class="badge accent">Lädt …</span>
                {:else}<span class="badge bad">Fehlgeschlagen</span>{/if}
              </div>
              <span class="muted small">
                {#if fu?.state === 'error'}{fu.error}
                {:else}Für die Kamera, vom Spiegel von gyan.dev mit Prüfsumme. Folgt der Einstellung „Updates“ oben.{/if}
              </span>
            </div>
            {#if fu?.state === 'available'}
              <button class="btn primary sm" onclick={installFfmpeg}><Icon name="download" size={15} /> Aktualisieren</button>
            {:else}
              <button class="btn sm" disabled={fu?.state === 'checking' || fu?.state === 'downloading'} onclick={checkFfmpeg}><Icon name="refresh" size={15} /> Prüfen</button>
            {/if}
          </div>
          {#if fu?.state === 'downloading'}
            <div class="dl">
              <div class="bar"><i style:width="{fu.total > 0 ? (fu.got / fu.total) * 100 : 0}%"></i></div>
              <div class="dl-text small num"><span class="muted">{mb(fu.got)}{fu.total > 0 ? ` von ${mb(fu.total)}` : ''}</span><span>{fu.total > 0 ? Math.round((fu.got / fu.total) * 100) : 0} %</span></div>
            </div>
          {/if}
          <div class="line changes">
            <div class="grow">
              <strong>Änderungen</strong>
              {#if currentEntry}
                {@render version(currentEntry)}
                {#if earlier.length}
                  <button class="fold-head" onclick={() => (earlierOpen = !earlierOpen)} aria-expanded={earlierOpen}>
                    <span class="chev" class:open={earlierOpen}><Icon name="right" size={14} /></span>
                    <span>Frühere Versionen · {earlier.length}</span>
                  </button>
                  {#if earlierOpen}
                    <div class="earlier">
                      {#each earlierShown as c (c.version)}{@render version(c)}{/each}
                      {#if earlier.length > 5}
                        <button class="link-btn" onclick={() => (showAllEarlier = !showAllEarlier)}>
                          {showAllEarlier ? 'Weniger anzeigen' : `${earlier.length - 5} ältere Versionen anzeigen`}
                        </button>
                      {/if}
                    </div>
                  {/if}
                {/if}
              {:else}
                <span class="muted small">Kein Changelog eingebaut.</span>
              {/if}
            </div>
          </div>
        </div>
      </section>

      {#snippet version(c: ChangelogEntry)}
        {@const open = !!openVersions[c.version]}
        <div class="ver">
          <button class="fold-head" onclick={() => (openVersions[c.version] = !open)} aria-expanded={open}>
            <span class="chev" class:open><Icon name="right" size={14} /></span>
            <strong class="num">{c.version}</strong>
            {#if !open && c.points[0]}<span class="muted small ellipsis teaser">{c.points[0]}</span>{/if}
          </button>
          {#if open}
            <ul class="pts">{#each c.points as p}<li>{p}</li>{/each}</ul>
            {#if c.fixes.length}
              <span class="muted small fx">Fehlerbehebungen</span>
              <ul class="pts muted">{#each c.fixes as f}<li>{f}</li>{/each}</ul>
            {/if}
          {/if}
        </div>
      {/snippet}

      <!-- Über -->
      <section id="set-about" class="group">
        <h2>Über Materialmanager</h2>
        <div class="panel box about">
          <div class="brand">
            <svg viewBox="0 0 40 40" width="44" height="44" aria-hidden="true">
              <circle cx="20" cy="20" r="18" fill="var(--bg-2)" />
              <circle cx="20" cy="20" r="14" fill="none" stroke="var(--accent)" stroke-width="7" />
              <circle cx="20" cy="20" r="5" fill="var(--bg)" />
            </svg>
            <div>
              <strong class="display-num">Materialmanager</strong>
              <span class="muted small">Version {app.info?.version ?? '–'}</span>
            </div>
          </div>
          <p class="muted">Filament, Modelle und Drucker an einem Ort. Läuft komplett auf diesem PC: kein Konto, keine Cloud. Mit Bambu-Lab-Druckern spricht die App direkt im Heimnetz (LAN-Modus).</p>
        </div>
        <div class="panel box links">
          {#each REPO_LINKS as l}
            <button class="line lnkrow" onclick={() => call('app.openUrl', { url: l.url })}>
              <span class="lic"><Icon name={l.icon} size={18} /></span>
              <div class="grow"><strong>{l.label}</strong><span class="muted small">{l.hint}</span></div>
              <Icon name="external" size={14} />
            </button>
          {/each}
        </div>
        <div class="panel box">
          <div class="line">
            <div class="grow">
              <strong>Lizenz</strong>
              <span class="muted small">GNU General Public License 3.0: frei nutzen, ändern und weitergeben, Änderungen bleiben unter derselben Lizenz.</span>
            </div>
            <button class="btn sm" onclick={() => call('app.openUrl', { url: REPO + '/blob/main/LICENSE' })}>Lizenztext <Icon name="external" size={12} /></button>
          </div>
          <div class="line">
            <div class="grow">
              <strong>Gebaut mit</strong>
              <span class="muted small">.NET 10, WebView2, Svelte 5, MQTTnet, FluentFTP und ffmpeg, jeweils unter ihrer eigenen Lizenz. Die Fehlertexte der Drucker stammen von Bambu Lab.</span>
            </div>
            <button class="btn ghost sm" onclick={() => call('app.openUrl', { url: REPO + '/blob/main/THIRD-PARTY-NOTICES.md' })}>Lizenzen der Bausteine <Icon name="external" size={12} /></button>
          </div>
          <div class="line">
            <div class="grow">
              <strong>Kein Bezug zu Bambu Lab</strong>
              <span class="muted small">Ein unabhängiges Projekt. Bambu Lab, Bambu Studio und AMS sind Marken der jeweiligen Inhaber.</span>
            </div>
          </div>
        </div>
      </section>
      <div style="height:40vh"></div>
    </div>
  </div>
</section>

<style>
  .layout {
    flex: 1;
    min-height: 0;
    display: flex;
  }
  .toc {
    width: calc(172px + var(--page-pad));
    flex: none;
    padding: 6px 0 0 var(--page-pad);
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .toc button {
    text-align: left;
    border: 0;
    background: none;
    padding: 7px 12px;
    border-radius: var(--r-sm);
    color: var(--muted);
    cursor: pointer;
    border-left: 2px solid transparent;
  }
  .toc button:hover {
    color: var(--text);
  }
  .toc button.on {
    color: var(--text);
    border-left-color: var(--accent);
    background: var(--bg-2);
    border-radius: 0 var(--r-sm) var(--r-sm) 0;
  }
  .content {
    padding-top: 0;
    padding-left: 28px;
  }
  .group {
    max-width: 1000px;
    margin-bottom: 30px;
  }
  .group h2 {
    margin: 4px 0 10px;
  }
  .box {
    padding: 4px 18px;
  }
  .line {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 13px 0;
    border-bottom: 1px solid var(--line);
  }
  .line:last-child {
    border-bottom: 0;
  }
  .line.top {
    border-bottom: 0;
    padding-bottom: 6px;
  }
  .line .grow {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
  }
  .check-line {
    cursor: pointer;
  }
  .val {
    width: 54px;
    text-align: right;
  }
  .w {
    width: 150px;
    flex: none;
  }
  .accents {
    display: flex;
    gap: 8px;
    align-items: center;
  }
  .acc {
    width: 24px;
    height: 24px;
    border-radius: 50%;
    border: 2px solid transparent;
    cursor: pointer;
    box-shadow: inset 0 0 0 1px rgb(0 0 0 / 0.2);
  }
  .acc.on {
    outline: 2px solid var(--text);
    outline-offset: 2px;
  }
  .acc.custom {
    position: relative;
    display: grid;
    place-items: center;
    background: var(--bg-2);
    color: var(--muted);
    border-color: var(--line);
  }
  .acc.custom input {
    position: absolute;
    inset: 0;
    opacity: 0;
    cursor: pointer;
  }
  .paths {
    list-style: none;
    margin: 0 0 6px;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .paths li {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 9px 12px;
    background: var(--bg-2);
    border-radius: var(--r-sm);
  }
  .paths li .grow {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .tags {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
    align-items: center;
    padding-bottom: 14px;
    border-bottom: 1px solid var(--line);
  }
  .tags .x {
    border: 0;
    background: none;
    color: inherit;
    padding: 0 0 0 4px;
    display: inline-grid;
    cursor: pointer;
    opacity: 0.7;
  }
  .addtag {
    display: flex;
    gap: 6px;
  }
  .addtag .input {
    width: 150px;
  }
  .bw {
    margin-bottom: 12px;
  }
  .hint {
    margin: -4px 0 12px 29px;
  }
  .about {
    padding: 18px;
  }
  .brand {
    display: flex;
    gap: 14px;
    align-items: center;
    margin-bottom: 10px;
  }
  .brand > div {
    display: flex;
    flex-direction: column;
  }
  .brand strong {
    font-size: 22px;
  }
  .about p {
    margin: 0;
    max-width: 62ch;
  }
  .lnkrow {
    width: 100%;
    border: 0;
    background: none;
    font: inherit;
    color: var(--text);
    text-align: left;
    cursor: pointer;
  }
  .lnkrow:hover {
    background: var(--hover);
  }
  .lnkrow > :global(svg:last-child) {
    color: var(--faint);
  }
  .lic {
    width: 32px;
    height: 32px;
    flex: none;
    display: grid;
    place-items: center;
    border-radius: 9px;
    background: var(--accent-soft);
    color: var(--accent);
  }
  .line.sub {
    padding-left: 22px;
    padding-top: 9px;
    padding-bottom: 9px;
  }
  .line.off {
    opacity: 0.5;
  }
  .intro {
    margin: 0 0 6px;
  }
  .line.start {
    align-items: flex-start;
  }
  .line .grow > .input {
    margin-top: 8px;
    width: 100%;
  }
  .two {
    display: grid;
    grid-template-columns: 1.4fr 1fr;
    gap: 8px;
    margin-top: 8px;
  }
  .svc {
    width: 30px;
    height: 30px;
    flex: none;
    border-radius: 9px;
    display: grid;
    place-items: center;
    font-weight: 800;
    font-size: 15px;
    color: #fff;
    margin-top: 2px;
  }
  .svc.discord {
    background: #5865f2;
  }
  .svc.ntfy {
    background: #338574;
  }
  .svc.tg {
    background: #2aa3e0;
  }
  .evs {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(240px, 1fr));
    gap: 6px;
    margin-top: 10px;
  }
  .ev {
    display: flex;
    gap: 10px;
    align-items: flex-start;
    padding: 9px 11px;
    border-radius: var(--r-sm);
    border: 1px solid var(--line);
    cursor: pointer;
    transition: border-color 0.12s, background 0.12s;
  }
  .ev.on {
    border-color: color-mix(in oklab, var(--accent) 55%, var(--line));
    background: color-mix(in oklab, var(--accent) 8%, transparent);
  }
  .ev input {
    margin-top: 3px;
    accent-color: var(--accent);
  }
  .ev span {
    display: flex;
    flex-direction: column;
    gap: 1px;
  }
  .time {
    width: 104px;
  }
  .note {
    display: flex;
    gap: 8px;
    align-items: center;
    margin: 12px 0 2px;
    color: var(--warn);
  }
  .foot {
    margin: 2px 0 12px;
  }
  .vline {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .dl {
    padding: 0 0 12px;
  }
  .dl-text {
    display: flex;
    justify-content: space-between;
    margin-top: 6px;
  }
  .news {
    margin: 0 0 12px;
    padding: 12px 14px;
    border-radius: var(--r-sm);
    background: var(--accent-soft);
    border-left: 3px solid var(--accent);
  }
  .news ul {
    margin: 6px 0 0;
    padding-left: 18px;
  }
  .bad-text {
    color: var(--bad);
    margin: 6px 0 0;
  }
  .changes {
    align-items: flex-start;
  }
  .fold-head {
    display: flex;
    align-items: center;
    gap: 8px;
    width: 100%;
    border: 0;
    background: none;
    padding: 7px 0;
    color: var(--text);
    cursor: pointer;
    text-align: left;
    min-width: 0;
  }
  .fold-head:hover .chev {
    color: var(--text);
  }
  .chev {
    display: inline-grid;
    color: var(--muted);
    transition: transform 0.15s;
  }
  .chev.open {
    transform: rotate(90deg);
  }
  .teaser {
    flex: 1;
    min-width: 0;
  }
  .pts {
    margin: 0 0 6px;
    padding-left: 40px;
  }
  .pts li {
    margin: 2px 0;
  }
  .fx {
    display: block;
    padding-left: 22px;
  }
  .earlier {
    padding-left: 22px;
  }
  .link-btn {
    border: 0;
    background: none;
    color: var(--accent);
    padding: 6px 0;
    cursor: pointer;
    font-weight: 600;
  }
  .toggle:disabled {
    cursor: default;
  }
  .toggle {
    appearance: none;
    width: 38px;
    height: 22px;
    border-radius: 99px;
    background: var(--raised);
    border: 1px solid var(--line-2);
    position: relative;
    cursor: pointer;
    flex: none;
    transition: background 0.15s;
  }
  .toggle::after {
    content: '';
    position: absolute;
    top: 2px;
    left: 2px;
    width: 16px;
    height: 16px;
    border-radius: 50%;
    background: var(--muted);
    transition: transform 0.15s, background 0.15s;
  }
  .toggle:checked {
    background: var(--accent);
    border-color: var(--accent);
  }
  .toggle:checked::after {
    transform: translateX(16px);
    background: var(--accent-ink);
  }
  @media (prefers-reduced-motion: reduce) {
    .toggle,
    .toggle::after {
      transition: none;
    }
  }
  .urls {
    display: flex;
    flex-wrap: wrap;
    gap: 4px 12px;
    margin-top: 2px;
  }
  .urls .lnk {
    border: 0;
    background: none;
    padding: 0;
    color: var(--accent);
    cursor: pointer;
    font-family: var(--font-mono, ui-monospace, monospace);
    font-size: 13px;
  }
  .badc {
    color: var(--bad);
  }
  .input.pin {
    width: 150px;
    letter-spacing: 0.12em;
  }
</style>
