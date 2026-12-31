<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import type { ChangelogEntry, FfmpegStatus, Settings, Spool } from '../lib/types'
  import { isoDate, parseCsv, uid } from '../lib/util'
  import BrandPicker from '../lib/components/BrandPicker.svelte'
  import { setLang, t, tn, locale, numLocale } from '../lib/i18n.svelte'
  import { onMount } from 'svelte'

  const s = $derived(app.data.settings)
  const save = (patch: Partial<Settings>) => app.saveSettings(patch)

  const sections = [
    ['look', t('Darstellung')],
    ['start', t('Start und Fenster')],
    ['lib', t('Bibliothek')],
    ['mat', t('Material')],
    ['shop', t('Einkaufsliste und Refills')],
    ['print', t('Druck und Verbrauch')],
    ['plan', t('Planung und Kosten')],
    ['cam', t('Kamera und Aufnahmen')],
    ['notify', t('Hinweise')],
    ['push', t('Hinweise aufs Handy')],
    ['web', t('Handy im Heimnetz')],
    ['apps', t('Programme')],
    ['data', t('Daten')],
    ['update', t('Programm-Update')],
    ['about', t('Über')],
  ] as const
  let current = $state('look')

  const REPO = 'https://github.com/Hiarni/Materialmanager'
  const REPO_LINKS = [
    { icon: 'github', label: t('Quellcode auf GitHub'), hint: 'github.com/Hiarni/Materialmanager', url: REPO },
    { icon: 'download', label: t('Alle Versionen'), hint: t('Setup und portable Ausgabe der aktuellen Version'), url: REPO + '/releases' },
    { icon: 'history', label: t('Was ist neu'), hint: t('Der vollständige Changelog'), url: REPO + '/blob/main/CHANGELOG.md' },
    { icon: 'bug', label: t('Fehler melden oder Idee vorschlagen'), hint: t('Öffnet ein neues Issue auf GitHub (braucht ein GitHub-Konto)'), url: REPO + '/issues/new' },
  ]

  const ACCENTS = ['#F2A33A', '#F26B3A', '#E8506A', '#B07CF0', '#4F8CF0', '#2BB3A8', '#6CC24A']

  let newLoc = $state('')
  let newBrand = $state('')
  let newBrandW = $state<number | null>(null)

  async function addLibrary() {
    const path = await app.run<string | null>('dialog.folder', { title: t('Ordner für die Bibliothek wählen') })
    if (!path) return
    if (s.libraries.some((l) => l.path.toLowerCase() === path.toLowerCase())) return app.toast(t('Der Ordner ist schon dabei'), 'info')
    const name = path.split(/[\\/]/).filter(Boolean).pop() ?? path
    await save({ libraries: [...s.libraries, { id: uid(), name, path }] })
    await app.loadRoots()
  }

  async function renameLibrary(id: string) {
    const l = s.libraries.find((x) => x.id === id)
    if (!l) return
    const n = await app.prompt(t('Bibliothek umbenennen'), t('Name in der Seitenleiste'), l.name)
    if (n?.trim()) await save({ libraries: s.libraries.map((x) => (x.id === id ? { ...x, name: n.trim() } : x)) })
    await app.loadRoots()
  }

  async function removeLibrary(id: string) {
    const ok = await app.confirm(t('Ordner entfernen?'), t('Der Ordner verschwindet nur aus dem Materialmanager. Die Dateien bleiben auf der Festplatte.'), t('Entfernen'))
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

  /** Zahl aus einem Feld speichern. Leer oder ungültig: nichts speichern, das Feld zeigt wieder den alten Wert (sonst würde 0 gespeichert). */
  function setNum(e: Event, key: string, fix: (v: number) => number = (v) => v) {
    const el = e.currentTarget as HTMLInputElement
    const v = el.value.trim() === '' ? NaN : +el.value.replace(',', '.')
    if (!Number.isFinite(v)) {
      el.value = String((s as unknown as Record<string, unknown>)[key] ?? '')
      return
    }
    save({ [key]: fix(v) } as Partial<Settings>)
  }
  const checked = (e: Event) => (e.currentTarget as HTMLInputElement).checked

  // ---- Handy-Hinweise
  const PUSH_EVENTS: [import('../lib/types').PushEvent, string, string][] = [
    ['done', t('Druck fertig'), t('mit Foto vom fertigen Teil')],
    ['failed', t('Druck abgebrochen oder fehlgeschlagen'), t('mit Fehlertext und Foto')],
    ['almost', t('Druck fast fertig'), t('die Minuten stehen unter „Druck und Verbrauch“')],
    ['firstlayer', t('Erste Schicht fertig'), t('mit Foto, um die Haftung zu prüfen')],
    ['cooled', t('Teil kann runter'), t('Druckbett nach dem Druck abgekühlt')],
    ['started', t('Druck gestartet'), ''],
    ['scheduled', t('Geplanter Druck'), t('gestartet oder nicht gestartet')],
    ['low', t('Spule wird knapp'), ''],
    ['maint', t('Wartung fällig'), ''],
    ['download', t('Neue Druckdatei geladen'), ''],
    ['update', t('Neue Programmversion'), ''],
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
      else app.toast(t('Testhinweis verschickt'), 'ok')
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
      app.toast(tn(r.count, '{n} Fehlertext geladen', '{n} Fehlertexte geladen'), 'ok')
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
    if (files) app.toast(files.length > 1 ? t('Gesichert in {n} Ordnern', { n: files.length }) : t('Gesichert'), 'ok')
  }

  async function pickExe(key: 'slicerPath' | 'ffmpegPath', title: string) {
    const path = await app.run<string | null>('dialog.file', { title, filter: t('Programme') + '|*.exe' })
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
    // Groß/klein zählt nicht: „bambu lab“ ändert das Gewicht von „Bambu Lab“, die Schreibweise bleibt
    const key = Object.keys(s.brandSpoolWeights).find((k) => k.toLowerCase() === b.toLowerCase()) ?? b
    save({ brandSpoolWeights: { ...s.brandSpoolWeights, [key]: newBrandW } })
    newBrand = ''
    newBrandW = null
  }

  function removeBrandWeight(b: string) {
    const next = { ...s.brandSpoolWeights }
    delete next[b]
    save({ brandSpoolWeights: next })
  }

  async function importBackup() {
    const f = await app.run<{ path: string; content: string } | null>('data.readText', { title: t('Sicherung öffnen'), filter: t('Sicherung (JSON)') + '|*.json' })
    if (!f) return
    const ok = await app.confirm(t('Sicherung einspielen?'), t('Alle Spulen, Drucke und Einstellungen werden durch den Inhalt der Datei ersetzt. Der jetzige Stand wird vorher im Sicherungsordner abgelegt.'), t('Einspielen'), true)
    if (!ok) return
    const lang = s.language
    try {
      await call('data.importJson', { path: f.path })
    } catch (e) {
      return app.error(e)
    }
    await app.reload()
    // Andere Sprache in der Sicherung: wie beim Umschalten einmal neu laden
    if (app.data.settings.language !== lang) {
      setLang(app.data.settings.language)
      location.reload()
      return
    }
    app.toast(t('Sicherung eingespielt'), 'ok')
    await app.loadRoots()
  }

  // CSV-Import von Spulen: Spaltennamen wie beim Export, fehlende Spalten bekommen Standardwerte.
  async function importCsv() {
    const f = await app.run<{ path: string; content: string } | null>('data.readText', { title: t('Spulen aus CSV einlesen'), filter: 'CSV|*.csv;*.txt' })
    if (!f) return
    const rows = parseCsv(f.content.replace(/^\uFEFF/, ''))
    if (rows.length < 2) return app.toast(t('Die Datei enthält keine Spulen'), 'warn')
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
    const ok = await app.confirm(tn(rows.length - 1, '{n} Spule einlesen?', '{n} Spulen einlesen?'), t('Die Spulen werden zusätzlich zum jetzigen Bestand angelegt.'), t('Einlesen'))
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
        mount: /refill/i.test(col(r, 'Art', 'mount')) ? 'refill' : 'spool',
        remaining: nr(col(r, 'Rest (g)', 'rest', 'remaining')) ?? net, price: nr(col(r, 'Preis', 'price')), purchaseDate: isoDate(col(r, 'Kaufdatum', 'purchase date')),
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
    app.toast(tn(n, '{n} Spule eingelesen', '{n} Spulen eingelesen'), 'ok')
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
    // Ohne „multi“ liefert der Dialog einen einzelnen Pfad (r[0] wäre nur „C“)
    const r = await call<string | null>('dialog.file', { title: t('ffmpeg.exe wählen'), filter: 'ffmpeg|ffmpeg.exe|' + t('Programme') + '|*.exe' })
    if (r) await useFfmpeg(r)
  }
  const ffSource = (src: string | undefined) =>
    src === 'bundled' ? t('mitgeliefert') : src === 'update' ? t('nachgeladen') : src === 'system' ? t('installiert') : src === 'custom' ? t('selbst gewählt') : ''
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
      if (app.update?.ffmpeg?.state === 'current') app.toast(t('ffmpeg {v} ist installiert', { v: app.update.ffmpeg.current }), 'ok')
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

  const mb = (n: number) => (n / 1048576).toLocaleString(numLocale(), { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + ' MB'
  function checkedText(iso: string | null | undefined) {
    if (!iso) return t('Noch nicht geprüft')
    const d = new Date(iso)
    const time = d.toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' })
    return d.toDateString() === new Date().toDateString()
      ? t('Zuletzt geprüft um {time}', { time })
      : t('Zuletzt geprüft am {date} um {time}', { date: d.toLocaleDateString(locale()), time })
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
    if (r?.openedPage) app.toast(t('Die Release-Seite ist im Browser offen. Diese Ausgabe tauscht sich nicht selbst aus.'), 'info')
  }
  const updateMany = $derived(u && (u.state === 'available' || u.state === 'ready'))

  // ---- Start und Fenster
  // Im Task-Manager abgeschaltet: der Schalter zeigt, was wirklich gilt
  let autostartOff = $state(false)
  call<{ on: boolean }>('autostart.state').then((r) => (autostartOff = app.data.settings.autostart && !r.on)).catch(() => {})
  const autostart = $derived(s.autostart && !autostartOff)
  async function setAutostart(on: boolean) {
    try {
      await save({ autostart: on })
      autostartOff = false
    } catch (e) {
      app.error(e)   // Registry gesperrt: der Schalter springt mit dem Nachladen zurück
      return
    }
    app.toast(on ? t('Startet ab jetzt mit Windows') : t('Startet nicht mehr mit Windows'), 'ok')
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
  <header class="page-head"><h1>{t('Einstellungen')}</h1></header>
  <div class="layout">
    <nav class="toc">
      {#each sections as [id, label]}
        <button class:on={current === id} onclick={() => jump(id)}>{label}</button>
      {/each}
    </nav>

    <div class="page-body content" onscroll={onScroll}>
      <!-- Darstellung -->
      <section id="set-look" class="group">
        <h2>{t('Darstellung')}</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>{t('Sprache')}</strong><span class="muted small">Language of the interface, notifications and the phone page.</span></div>
            <div class="seg">
              <button class:on={s.language !== 'en'} onclick={() => save({ language: 'de' })}>Deutsch</button>
              <button class:on={s.language === 'en'} onclick={() => save({ language: 'en' })}>English</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Farbschema')}</strong><span class="muted small">{t('„System“ wechselt wie Windows zwischen Hell und Dunkel.')}</span></div>
            <div class="seg">
              <button class:on={s.theme === 'dark'} onclick={() => save({ theme: 'dark' })}>{t('Dunkel')}</button>
              <button class:on={s.theme === 'light'} onclick={() => save({ theme: 'light' })}>{t('Hell')}</button>
              <button class:on={s.theme === 'warm'} onclick={() => save({ theme: 'warm' })}>{t('Warm')}</button>
              <button class:on={s.theme === 'system'} onclick={() => save({ theme: 'system' })}>{t('System')}</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Akzentfarbe')}</strong><span class="muted small">{t('Für Knöpfe, Markierungen und Fortschritt.')}</span></div>
            <div class="accents">
              {#each ACCENTS as c}
                <button class="acc" class:on={s.accent.toUpperCase() === c} style:background={c} title={c} aria-label={t('Akzentfarbe {c}', { c })} onclick={() => save({ accent: c })}></button>
              {/each}
              <label class="acc custom" title={t('Eigene Farbe')}>
                <input type="color" value={s.accent} onchange={(e) => save({ accent: (e.currentTarget as HTMLInputElement).value.toUpperCase() })} />
                <Icon name="edit" size={13} />
              </label>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Dichte')}</strong><span class="muted small">{t('Kompakt zeigt mehr Zeilen auf einmal.')}</span></div>
            <div class="seg">
              <button class:on={s.density === 'comfortable'} onclick={() => save({ density: 'comfortable' })}>{t('Luftig')}</button>
              <button class:on={s.density === 'compact'} onclick={() => save({ density: 'compact' })}>{t('Kompakt')}</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Größe der Vorschaubilder')}</strong><span class="muted small">{t('Im Dateimanager und in der Warteschlange.')}</span></div>
            <input type="range" min="120" max="300" step="10" value={s.thumbSize} onchange={(e) => setNum(e, 'thumbSize')} />
            <span class="num muted val">{s.thumbSize} px</span>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Größe der Oberfläche')}</strong><span class="muted small">{t('Alles größer oder kleiner, auch mit Strg + Plus, Strg + Minus und Strg + 0.')}</span></div>
            <input type="range" min="0.8" max="1.5" step="0.1" value={s.uiZoom || 1} onchange={(e) => setNum(e, 'uiZoom')} />
            <span class="num muted val">{Math.round((s.uiZoom || 1) * 100)} %</span>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Zeilenhöhe in Tabellen')}</strong><span class="muted small">{t('Für Spulen, Dateien, Düsen und den Verlauf.')}</span></div>
            <div class="seg">
              <button class:on={s.rowHeight === 'compact'} onclick={() => save({ rowHeight: 'compact' })}>{t('Eng')}</button>
              <button class:on={(s.rowHeight ?? 'normal') === 'normal'} onclick={() => save({ rowHeight: 'normal' })}>{t('Normal')}</button>
              <button class:on={s.rowHeight === 'roomy'} onclick={() => save({ rowHeight: 'roomy' })}>{t('Weit')}</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Größe der Spulenkarten')}</strong><span class="muted small">{t('Im Regal und bei den Marken; auch direkt über den Regler auf der Seite „Spulen“.')}</span></div>
            <input type="range" min="150" max="280" step="10" value={s.spoolCardSize || 184} onchange={(e) => setNum(e, 'spoolCardSize')} />
            <span class="num muted val">{s.spoolCardSize || 184} px</span>
          </div>
          <div class="line">
            <div class="grow">
              <strong>{t('Tabellen')}</strong>
              <span class="muted small">{t('Spalten wählst du über das Spalten-Symbol rechts im Tabellenkopf, die Breite ziehst du am Spaltenrand, ein Klick auf den Kopf sortiert.')} {Object.keys(s.tables ?? {}).length ? t('{n} angepasst.', { n: Object.keys(s.tables).length }) : t('Noch keine angepasst.')}</span>
            </div>
            <button class="btn sm" disabled={!Object.keys(s.tables ?? {}).length} onclick={() => save({ tables: {} })}>{t('Alle zurücksetzen')}</button>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Darstellung zurücksetzen')}</strong><span class="muted small">{t('Größen, Dichte, Zeilenhöhe und Tabellen wieder wie am Anfang. Farben bleiben.')}</span></div>
            <button class="btn sm" onclick={() => save({ uiZoom: 1, rowHeight: 'normal', spoolCardSize: 184, thumbSize: 180, density: 'comfortable', tables: {} })}>{t('Zurücksetzen')}</button>
          </div>
        </div>
      </section>

      <!-- Start und Fenster -->
      <section id="set-start" class="group">
        <h2>{t('Start und Fenster')}</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>{t('Mit Windows starten')}</strong><span class="muted small">{t('Startet nach der Anmeldung, damit fertige Drucke und knappe Spulen auch ohne offenes Fenster gemeldet werden.')}</span></div>
            <input type="checkbox" class="toggle" checked={autostart} onchange={(e) => setAutostart((e.currentTarget as HTMLInputElement).checked)} />
          </label>
          <label class="line check-line sub" class:off={!autostart}>
            <div class="grow"><strong>{t('Im Hintergrund starten')}</strong><span class="muted small">{s.trayIcon ? t('Nur das Symbol im Infobereich, ohne Fenster.') : t('Minimiert in der Taskleiste.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!autostart} checked={s.startMinimized} onchange={(e) => save({ startMinimized: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Symbol im Infobereich')}</strong><span class="muted small">{t('Zeigt den Druckstatus. Klick öffnet das Fenster, Rechtsklick ein Menü mit „Beenden“.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.trayIcon} onchange={(e) => save({ trayIcon: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line sub" class:off={!s.trayIcon}>
            <div class="grow"><strong>{t('Minimieren in den Infobereich')}</strong><span class="muted small">{t('Das Fenster verschwindet aus der Taskleiste.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.trayIcon} checked={s.minimizeToTray} onchange={(e) => save({ minimizeToTray: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line sub" class:off={!s.trayIcon}>
            <div class="grow"><strong>{t('Schließen in den Infobereich')}</strong><span class="muted small">{t('Das Programm läuft weiter. Ganz beenden über das Menü am Symbol.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.trayIcon} checked={s.closeToTray} onchange={(e) => save({ closeToTray: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Fortschritt in der Taskleiste')}</strong><span class="muted small">{t('Grüner Balken im Programmsymbol, solange gedruckt wird; gelb bei Pause. Die Restzeit steht im Hinweis am Symbol im Infobereich.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.taskbarProgress} onchange={(e) => save({ taskbarProgress: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Seitenleiste eingeklappt')}</strong><span class="muted small">{t('Nur Symbole, mehr Platz für Inhalte.')} <span class="kbd">{t('Strg')}</span> + <span class="kbd">B</span> {t('schaltet um.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.sidebarCollapsed} onchange={(e) => save({ sidebarCollapsed: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Fenstergröße')}</strong><span class="muted small">{t('Größe und Lage merkt sich das Programm von selbst. Zurücksetzen holt die ursprüngliche Größe, mittig auf diesem Bildschirm.')}</span></div>
            <button class="btn sm" onclick={() => app.run('window.reset', {}, t('Fenstergröße zurückgesetzt'))}><Icon name="refresh" size={15} /> {t('Zurücksetzen')}</button>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Programm beenden')}</strong><span class="muted small">{t('Trennt die Drucker und schließt auch das Symbol im Infobereich.')}</span></div>
            <button class="btn sm" onclick={() => call('app.quit')}><Icon name="power" size={15} /> {t('Beenden')}</button>
          </div>
        </div>
      </section>

      <!-- Bibliothek -->
      <section id="set-lib" class="group">
        <h2>{t('Bibliothek')}</h2>
        <div class="panel box">
          <div class="line top">
            <div class="grow"><strong>{t('Ordner mit Modellen')}</strong><span class="muted small">{t('Diese Ordner zeigt der Dateimanager. Unterordner wie „CNC“ oder „3D Druck“ erscheinen von selbst.')}</span></div>
            <button class="btn sm" onclick={addLibrary}><Icon name="plus" size={15} /> {t('Ordner hinzufügen')}</button>
          </div>
          <ul class="paths">
            {#each s.libraries as l (l.id)}
              <li>
                <Icon name="folder" size={17} />
                <div class="grow"><strong>{l.name}</strong><span class="muted small ellipsis">{l.path}</span></div>
                <button class="btn ghost icon sm" title={t('Umbenennen')} onclick={() => renameLibrary(l.id)}><Icon name="edit" size={15} /></button>
                <button class="btn ghost icon sm" title={t('Entfernen')} onclick={() => removeLibrary(l.id)}><Icon name="close" size={15} /></button>
              </li>
            {:else}
              <li class="muted">{t('Noch kein Ordner. Füge den Ordner hinzu, in dem deine 3MF- und STL-Dateien liegen.')}</li>
            {/each}
          </ul>
          <div class="line">
            <Icon name="queue" size={17} />
            <div class="grow"><strong>{t('Warteschlange')}</strong><span class="muted small ellipsis">{s.queueFolder || t('nicht gesetzt')}</span></div>
            <button class="btn sm" onclick={() => pickFolder('queueFolder', t('Ordner für die Warteschlange wählen'))}>{t('Ändern')}</button>
          </div>
          <div class="line">
            <Icon name="archive" size={17} />
            <div class="grow"><strong>{t('Gedruckt')}</strong><span class="muted small ellipsis">{s.archiveFolder || t('nicht gesetzt')}</span></div>
            <button class="btn sm" onclick={() => pickFolder('archiveFolder', t('Ordner für gedruckte Dateien wählen'))}>{t('Ändern')}</button>
          </div>
          <div class="line">
            <Icon name="download" size={17} />
            <div class="grow"><strong>{t('Downloads')}</strong><span class="muted small ellipsis">{s.downloadsFolder || t('Download-Ordner von Windows')}</span></div>
            {#if s.downloadsFolder}<button class="btn sm ghost" onclick={() => save({ downloadsFolder: '' })}>{t('Standard')}</button>{/if}
            <button class="btn sm" onclick={() => pickFolder('downloadsFolder', t('Download-Ordner wählen'))}>{t('Ändern')}</button>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Beim Einreihen')}</strong><span class="muted small">{t('Verschieben hält die Bibliothek aufgeräumt, Kopieren lässt das Original liegen.')}</span></div>
            <div class="seg">
              <button class:on={s.queueMode === 'move'} onclick={() => save({ queueMode: 'move' })}>{t('Verschieben')}</button>
              <button class:on={s.queueMode === 'copy'} onclick={() => save({ queueMode: 'copy' })}>{t('Kopieren')}</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Neue Dateien in der Warteschlange')}</strong><span class="muted small">{t('Wo eingereihte und aus den Downloads übernommene Dateien landen.')}</span></div>
            <div class="seg">
              <button class:on={s.queueInsert === 'top'} onclick={() => save({ queueInsert: 'top' })}>{t('Oben')}</button>
              <button class:on={s.queueInsert !== 'top'} onclick={() => save({ queueInsert: 'bottom' })}>{t('Unten')}</button>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>{t('Abgebrochene Drucke wieder nach oben')}</strong><span class="muted small">{t('Ein abgebrochener oder fehlgeschlagener Druck aus der Warteschlange steht danach wieder an erster Stelle.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.requeueTop} onchange={(e) => save({ requeueTop: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Doppelte Dateien erkennen')}</strong><span class="muted small">{t('Vergleicht den Inhalt, nicht nur den Namen. Meldet beim Ablegen und in den Downloads, wenn es die Datei schon gibt.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.duplicateCheck} onchange={(e) => save({ duplicateCheck: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Archiv nach Monaten ordnen')}</strong><span class="muted small">{t('Legt Unterordner wie „2026-12“ an.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.archiveByMonth} onchange={(e) => save({ archiveByMonth: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Vorschaubilder')}</strong><span class="muted small">{t('Werden zwischengespeichert und bei Bedarf neu erzeugt.')}</span></div>
            <button class="btn sm" onclick={() => app.run('cache.clear', {}, t('Vorschaubilder gelöscht'))}>{t('Zwischenspeicher leeren')}</button>
          </div>
        </div>
      </section>

      <!-- Material -->
      <section id="set-mat" class="group">
        <h2>{t('Material')}</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>{t('„Wird knapp“ ab')}</strong><span class="muted small">{t('Spulen unter dieser Restmenge erscheinen in der Übersicht. Jede Spule kann eine eigene Grenze haben (Bearbeiten → Mehr).')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="10" value={s.lowStockGrams} onchange={(e) => setNum(e, 'lowStockGrams')} />
              <span class="unit">g</span>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>{t('An das Trocknen erinnern')}</strong><span class="muted small">{t('Zählt die Tage seit dem Öffnen oder dem letzten Trocknen. Verschlossene Spulen zählen nicht.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.dryReminder} onchange={(e) => save({ dryReminder: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          {#snippet days(key: 'dryDaysLow' | 'dryDaysMid' | 'dryDaysHigh', title: string, desc: string)}
            <div class="line sub" class:off={!s.dryReminder}>
              <div class="grow"><strong>{title}</strong><span class="muted small">{desc}</span></div>
              <div class="input-group w">
                <input class="input num" type="number" min="1" step="1" disabled={!s.dryReminder} value={s[key]} onchange={(e) => setNum(e, key, (v) => Math.max(1, Math.round(v)))} />
                <span class="unit">{t('Tage')}</span>
              </div>
            </div>
          {/snippet}
          {@render days('dryDaysLow', t('Wenig empfindlich'), t('PLA, ABS, ASA und Ähnliche'))}
          {@render days('dryDaysMid', t('Mittel'), 'PETG, PET, PCTG, TPU')}
          {@render days('dryDaysHigh', t('Stark empfindlich'), 'PA (Nylon), PC, PVA, BVOH, PPS')}
          <label class="line check-line">
            <div class="grow"><strong>{t('Etiketten mit dem Scanner lesen')}</strong><span class="muted small">{t('Ein USB-Barcodescanner, der den QR-Code eines Etiketts liest, öffnet die Spule direkt. Funktioniert überall außer in Eingabefeldern.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.scannerInput} onchange={(e) => save({ scannerInput: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Neue Spulen')}</strong><span class="muted small">{t('Nettogewicht und Gewicht der leeren Spule als Vorgabe.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="50" value={s.defaultNetWeight} onchange={(e) => setNum(e, 'defaultNetWeight')} />
              <span class="unit">{t('g netto')}</span>
            </div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="5" value={s.defaultSpoolWeight} onchange={(e) => setNum(e, 'defaultSpoolWeight')} />
              <span class="unit">{t('g leer')}</span>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Währung')}</strong></div>
            <select class="input w" value={s.currency} onchange={(e) => save({ currency: (e.currentTarget as HTMLSelectElement).value })}>
              <option value="EUR">{t('Euro (€)')}</option>
              <option value="CHF">{t('Schweizer Franken')}</option>
              <option value="USD">{t('US-Dollar')}</option>
              <option value="GBP">{t('Pfund')}</option>
            </select>
          </div>
          <div class="line top">
            <div class="grow"><strong>{t('Lagerorte')}</strong><span class="muted small">{t('Zum Beispiel Trockenbox, Regal oben, AMS.')}</span></div>
          </div>
          <div class="tags">
            {#each s.locations as l}
              <span class="chip on">{l}<button class="x" aria-label={t('{name} entfernen', { name: l })} onclick={() => save({ locations: s.locations.filter((x) => x !== l) })}><Icon name="close" size={12} /></button></span>
            {/each}
            <form class="addtag" onsubmit={(e) => { e.preventDefault(); addLocation() }}>
              <input class="input sm" placeholder={t('Neuer Ort')} bind:value={newLoc} />
              <button class="btn sm" disabled={!newLoc.trim()}>{t('Hinzufügen')}</button>
            </form>
          </div>
          <div class="line top">
            <div class="grow"><strong>{t('Leergewicht je Marke')}</strong><span class="muted small">{t('Für das Wiegen. Lernt die App beim Anlegen von Spulen mit.')}</span></div>
          </div>
          <table class="table bw">
            <tbody>
              {#each Object.entries(s.brandSpoolWeights).sort((a, b) => a[0].localeCompare(b[0])) as [b, w]}
                <tr><td>{b}</td><td class="num" style="text-align:right">{w} g</td><td style="width:40px"><button class="btn ghost icon sm" aria-label={t('Entfernen')} onclick={() => removeBrandWeight(b)}><Icon name="close" size={14} /></button></td></tr>
              {/each}
              <tr>
                <td><BrandPicker small bind:value={newBrand} placeholder={t('Marke')} /></td>
                <td><input class="input sm num" type="number" placeholder={t('Gramm')} bind:value={newBrandW} /></td>
                <td><button class="btn sm icon" aria-label={t('Hinzufügen')} disabled={!newBrand.trim() || !newBrandW} onclick={addBrandWeight}><Icon name="plus" size={14} /></button></td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>

      <!-- Einkaufsliste und Refills -->
      <section id="set-shop" class="group">
        <h2>{t('Einkaufsliste und Refills')}</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>{t('Refills hervorheben')}</strong><span class="muted small">{t('Refills (ohne Spule) zeigen den Wickel ohne Flansch und ein farbiges Abzeichen, überall in der App.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.refillHighlight !== false} onchange={(e) => save({ refillHighlight: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Auch „Spule“ kennzeichnen')}</strong><span class="muted small">{t('Spulen mit eigener Spule bekommen ebenfalls ein Abzeichen, damit beides auf einen Blick klar ist.')}</span></div>
            <input type="checkbox" class="toggle" checked={!!s.mountBadgeSpool} onchange={(e) => save({ mountBadgeSpool: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Mehrwegspulen prüfen')}</strong><span class="muted small">{t('Stehen mehr Refills auf der Einkaufsliste, als leere Mehrwegspulen da sind, kommt ein Hinweis.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.refillSpoolCheck !== false} onchange={(e) => save({ refillSpoolCheck: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Leere Spulen selbst zählen')}</strong><span class="muted small">{t('Wird eine Spule leer, zählt sie unter „Leere Refill-Spulen“ bei ihrer Marke mit. Eine zurückgenommene Buchung nimmt das zurück.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.countEmptySpools !== false} onchange={(e) => save({ countEmptySpools: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Refill nimmt eine leere Mehrwegspule')}</strong><span class="muted small">{t('Beim Übernehmen oder Anlegen eines vollen Refills zählt eine leere Mehrwegspule weniger; ihr Gewicht gilt als Leergewicht.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.refillUsesEmpty !== false} onchange={(e) => save({ refillUsesEmpty: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Vorschläge auf der Einkaufsliste')}</strong><span class="muted small">{t('Spulen, die knapp werden oder bald leer sind, erscheinen oben auf der Liste zum Hinzufügen.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.shoppingSuggest !== false} onchange={(e) => save({ shoppingSuggest: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Gekaufte Einträge behalten')}</strong><span class="muted small">{t('Nach „Gekauft“ bleibt der Eintrag unter „Gekauft“ stehen; aus, dann verschwindet er, sobald die Spulen im Bestand sind.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.shoppingKeepBought !== false} onchange={(e) => save({ shoppingKeepBought: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Gruppieren')}</strong><span class="muted small">{t('Wie die Einkaufsliste gegliedert ist.')}</span></div>
            <div class="seg">
              {#each [['shop', t('Shop')], ['brand', t('Marke')], ['material', t('Sorte')], ['priority', t('Wichtigkeit')], ['none', t('Keine')]] as [v, l]}
                <button class:on={(s.shoppingGroup ?? 'shop') === v} onclick={() => save({ shoppingGroup: v as any })}>{l}</button>
              {/each}
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Ansicht')}</strong></div>
            <div class="seg">
              <button class:on={(s.shoppingView ?? 'list') === 'list'} onclick={() => save({ shoppingView: 'list' })}>{t('Liste')}</button>
              <button class:on={s.shoppingView === 'table'} onclick={() => save({ shoppingView: 'table' })}>{t('Tabelle')}</button>
            </div>
          </div>
        </div>
      </section>

      <!-- Druck und Verbrauch -->
      <section id="set-print" class="group">
        <h2>{t('Druck und Verbrauch')}</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>{t('Verbrauch nach dem Druck')}</strong><span class="muted small">{t('Die Gramm stammen aus der 3MF-Datei. Bei Abbruch wird anteilig gerechnet.')}</span></div>
            <div class="seg">
              <button class:on={s.usageBooking === 'ask'} onclick={() => save({ usageBooking: 'ask' })}>{t('Nachfragen')}</button>
              <button class:on={s.usageBooking === 'auto'} onclick={() => save({ usageBooking: 'auto' })}>{t('Sofort buchen')}</button>
              <button class:on={s.usageBooking === 'off'} onclick={() => save({ usageBooking: 'off' })}>{t('Nicht buchen')}</button>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>{t('Restmenge vom AMS übernehmen')}</strong><span class="muted small">{t('Nur für Bambu-Spulen mit RFID. Greift nur bei „Nicht buchen“, sonst zählte der Verbrauch doppelt.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.useRfidRemain} onchange={(e) => save({ useRfidRemain: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Neue RFID-Spulen selbst anlegen')}</strong><span class="muted small">{t('Steckt eine unbekannte Bambu-Spule im AMS, entsteht dafür eine Spule im Bestand.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.autoCreateRfidSpools} onchange={(e) => save({ autoCreateRfidSpools: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Nach dem Druck archivieren')}</strong><span class="muted small">{t('Die Datei wandert aus der Warteschlange ins Archiv, sobald der Druck fertig ist. Dateien mit mehreren Platten bleiben liegen.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.archiveAfterPrint} onchange={(e) => save({ archiveAfterPrint: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Vor dem Löschen fragen')}</strong><span class="muted small">{t('Gelöschte Dateien landen immer im Papierkorb.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.confirmDelete} onchange={(e) => save({ confirmDelete: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Strompreis')}</strong><span class="muted small">{t('Für die Stromkosten je Druck im Verlauf. 0 rechnet keinen Strom.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="0.01" value={s.energyPrice} onchange={(e) => setNum(e, 'energyPrice', (v) => Math.max(0, v))} />
              <span class="unit">{s.currency}/kWh</span>
            </div>
          </div>
          <div class="line sub" class:off={!(s.energyPrice > 0)}>
            <div class="grow"><strong>{t('Leistung beim Drucken')}</strong><span class="muted small">{t('Ein Schätzwert im Durchschnitt über den ganzen Druck. Genauer wird er mit einer Messsteckdose.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="1" step="10" disabled={!(s.energyPrice > 0)} value={s.printWatts} onchange={(e) => setNum(e, 'printWatts', (v) => Math.max(1, v))} />
              <span class="unit">W</span>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('K-Wert beim Zuordnen ins AMS')}</strong><span class="muted small">{t('Der Druckausgleich (Pressure Advance) wird je Spule, Drucker und Düse gemerkt. „Profil wählen“ nimmt die Kalibrierung, die im Drucker gespeichert ist; „Wert setzen“ schreibt die Zahl direkt ins Fach.')}</span></div>
            <div class="seg">
              <button class:on={s.kMode === 'select'} onclick={() => save({ kMode: 'select' })}>{t('Profil wählen')}</button>
              <button class:on={s.kMode === 'set'} onclick={() => save({ kMode: 'set' })}>{t('Wert setzen')}</button>
              <button class:on={s.kMode === 'off'} onclick={() => save({ kMode: 'off' })}>{t('Aus')}</button>
            </div>
          </div>
          <label class="line check-line sub">
            <div class="grow"><strong>{t('K-Werte vom Drucker lernen')}</strong><span class="muted small">{t('Kalibriert der Drucker ein Fach (oder wählst du in Bambu Studio ein Profil), merkt sich die Spule den Wert. So bleibt er auch nach dem Wechsel in ein anderes Fach.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.kLearn} onchange={(e) => save({ kLearn: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Düse prüfen')}</strong><span class="muted small">{t('Vergleicht vor dem Druck die Düse aus der Datei mit der eingebauten: Durchmesser und ob Edelstahl für CF- oder GF-Filament reicht.')}</span></div>
            <div class="seg">
              <button class:on={s.nozzleCheck === 'warn'} onclick={() => save({ nozzleCheck: 'warn' })}>{t('Warnen')}</button>
              <button class:on={s.nozzleCheck === 'block'} onclick={() => save({ nozzleCheck: 'block' })}>{t('Druck sperren')}</button>
              <button class:on={s.nozzleCheck === 'off'} onclick={() => save({ nozzleCheck: 'off' })}>{t('Aus')}</button>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('„Druck fast fertig“')}</strong><span class="muted small">{t('So viele Minuten vor dem Ende kommt der Hinweis. 0 schaltet ihn ab.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" max="120" step="1" value={s.almostDoneMinutes} onchange={(e) => setNum(e, 'almostDoneMinutes', (v) => Math.max(0, Math.min(120, Math.round(v))))} />
              <span class="unit">min</span>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>{t('Fehlermeldungen in Klartext aktuell halten')}</strong><span class="muted small">{app.info?.hms ? t('Die Liste von Bambu Lab ist eingebaut ({n} Texte).', { n: app.info.hms.count }) : t('Die Liste von Bambu Lab ist eingebaut.')} {s.hmsCheckedAt ? t('Eingeschaltet lädt die App sie höchstens einmal im Monat neu, zuletzt am {date}.', { date: new Date(s.hmsCheckedAt).toLocaleDateString(locale()) }) : t('Eingeschaltet lädt die App sie höchstens einmal im Monat neu.')}</span></div>
            <button class="btn ghost sm" disabled={hmsBusy} onclick={(e) => { e.preventDefault(); refreshHms() }}>{hmsBusy ? t('Lädt …') : t('Jetzt laden')}</button>
            <input type="checkbox" class="toggle" checked={s.hmsOnline} onchange={(e) => save({ hmsOnline: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Drucker')}</strong><span class="muted small">{app.data.printers.length ? t('{n} eingerichtet', { n: app.data.printers.length }) : t('Noch keiner eingerichtet')}</span></div>
            <button class="btn sm" onclick={() => app.go('printers')}>{t('Zu den Druckern')}</button>
          </div>
        </div>
      </section>

      <!-- Planung und Kosten -->
      <section id="set-plan" class="group">
        <h2>{t('Planung und Kosten')}</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>{t('Kosten je Datei zeigen')}</strong><span class="muted small">{s.energyPrice > 0 ? t('In Warteschlange, Archiv und Druckdialog: Material nach dem Preis der passenden Spule (sonst Durchschnitt des Materials) und Strom.') : t('In Warteschlange, Archiv und Druckdialog: Material nach dem Preis der passenden Spule (sonst Durchschnitt des Materials).')}</span></div>
            <input type="checkbox" class="toggle" checked={s.showFileCost} onchange={(e) => save({ showFileCost: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Pause zwischen zwei Drucken')}</strong><span class="muted small">{t('Für den Zeitplan der Warteschlange: Platte abnehmen, reinigen, aufheizen.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" max="240" step="5" value={s.planGapMin} onchange={(e) => setNum(e, 'planGapMin', (v) => Math.max(0, Math.min(240, Math.round(v))))} />
              <span class="unit">min</span>
            </div>
          </div>
          <label class="line check-line sub" class:off={!s.quietHours}>
            <div class="grow"><strong>{t('Warnen, wenn ein Druck in die Ruhezeit läuft')}</strong><span class="muted small">{s.quietHours ? t('Ruhezeit {from} bis {to}, einstellbar unter „Hinweise“.', { from: s.quietFrom, to: s.quietTo }) : t('Erst die Ruhezeit unter „Hinweise“ einschalten.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.quietHours} checked={s.planWarnQuiet} onchange={(e) => save({ planWarnQuiet: checked(e) })} />
          </label>
          <div class="line">
            <div class="grow"><strong>{t('Nachkauf-Prognose: Zeitraum')}</strong><span class="muted small">{t('Aus dem Verbrauch dieser Tage rechnet die App, wann eine Sorte leer ist.')}</span></div>
            <div class="seg">
              {#each [30, 90, 180, 365] as d}<button class:on={s.forecastDays === d} onclick={() => save({ forecastDays: d })}>{t('{n} Tage', { n: d })}</button>{/each}
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>{t('Vorwarnung')}</strong><span class="muted small">{t('Ab so vielen Tagen bis leer gilt eine Sorte als „bald leer“.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="1" max="180" step="1" value={s.forecastWarnDays} onchange={(e) => setNum(e, 'forecastWarnDays', (v) => Math.max(1, Math.min(180, Math.round(v))))} />
              <span class="unit">{t('Tage')}</span>
            </div>
          </div>
          <label class="line check-line sub">
            <div class="grow"><strong>{t('Bei „Wird knapp“ zeigen')}</strong><span class="muted small">{t('„Bald leer“ landet bei „Wird knapp“ auf der Übersicht, mit Shop-Link, auch wenn noch viel auf der Spule ist.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.forecastToCart} onchange={(e) => save({ forecastToCart: checked(e) })} />
          </label>
        </div>
      </section>

      <!-- Kamera und Aufnahmen -->
      <section id="set-cam" class="group">
        <h2>{t('Kamera und Aufnahmen')}</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>{t('Jeden Druck als Video aufnehmen')}</strong><span class="muted small">{t('In voller Qualität der Kamera: das Video wird nur kopiert, nicht neu kodiert. Bei P1 und A1 entsteht es aus den Einzelbildern (nahezu verlustfrei, aber nur so flüssig wie deren Kamera).')}</span></div>
            <input type="checkbox" class="toggle" checked={s.recordVideo} onchange={(e) => save({ recordVideo: checked(e) })} />
          </label>
          <div class="line sub">
            <div class="grow"><strong>{t('Ordner')}</strong><span class="muted small ellipsis">{s.recordFolder || app.info?.recordDir || t('Videos\\Materialmanager Aufnahmen')}</span></div>
            {#if s.recordFolder}<button class="btn ghost sm" onclick={() => resetDir('recordFolder')}>{t('Standard')}</button>{/if}
            <button class="btn sm" onclick={() => pickDir('recordFolder', t('Ordner für Videoaufnahmen wählen'))}>{t('Ändern')}</button>
          </div>
          <div class="line sub">
            <div class="grow"><strong>{t('Nach dem Druck weiter aufnehmen')}</strong><span class="muted small">{t('Damit das fertige Teil noch im Bild ist.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" max="300" step="5" value={s.recordTailSec} onchange={(e) => setNum(e, 'recordTailSec', (v) => Math.max(0, Math.min(300, Math.round(v))))} />
              <span class="unit">s</span>
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>{t('Aufnahmen behalten')}</strong><span class="muted small">{t('Ältere löscht die App selbst. 0 behält sie für immer.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="1" value={s.recordKeepDays} onchange={(e) => setNum(e, 'recordKeepDays', (v) => Math.max(0, Math.round(v)))} />
              <span class="unit">{t('Tage')}</span>
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>{t('Höchstens so viel Platz')}</strong><span class="muted small">{t('Wird es mehr, gehen die ältesten Aufnahmen zuerst. 0 ohne Grenze. Belegt: {gb} GB in {n} Aufnahmen.', { gb: (videoBytes / 1024 ** 3).toLocaleString(numLocale(), { maximumFractionDigits: 1 }), n: (app.data.videos ?? []).length })}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="1" value={s.recordMaxGb} onchange={(e) => setNum(e, 'recordMaxGb', (v) => Math.max(0, v))} />
              <span class="unit">GB</span>
            </div>
            <button class="btn ghost sm" onclick={async () => { const n = await app.run<number>('record.cleanup'); app.toast(n ? tn(n, '{n} Aufnahme gelöscht', '{n} Aufnahmen gelöscht') : t('Nichts zu löschen'), 'ok') }}>{t('Jetzt aufräumen')}</button>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>{t('Foto am Ende jedes Drucks')}</strong><span class="muted small">{t('Erscheint im Verlauf beim Druck. Auch bei Abbruch, damit man sieht, was schiefging.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.jobPhoto} onchange={(e) => save({ jobPhoto: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Foto nach der ersten Schicht')}</strong><span class="muted small">{t('Zeigt, ob die erste Schicht gut haftet. Mit Handy-Hinweis lässt sich das von unterwegs prüfen.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.firstLayerPhoto} onchange={(e) => save({ firstLayerPhoto: checked(e) })} />
          </label>
          <div class="line sub" class:off={!s.jobPhoto && !s.firstLayerPhoto}>
            <div class="grow"><strong>{t('Fotos behalten')}</strong><span class="muted small">{t('0 behält sie für immer.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="0" step="1" value={s.photoKeepDays} onchange={(e) => setNum(e, 'photoKeepDays', (v) => Math.max(0, Math.round(v)))} />
              <span class="unit">{t('Tage')}</span>
            </div>
          </div>
          <label class="line check-line">
            <div class="grow"><strong>{t('Zeitraffer vom Drucker holen')}</strong><span class="muted small">{t('Ist beim Druck „Zeitraffer aufnehmen“ an, rendert der Drucker danach ein Video. Die App holt es und hängt es an den Druck im Verlauf.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.fetchTimelapse} onchange={(e) => save({ fetchTimelapse: checked(e) })} />
          </label>
          <div class="line sub" class:off={!s.fetchTimelapse}>
            <div class="grow"><strong>{t('Ordner')}</strong><span class="muted small ellipsis">{s.timelapseFolder || app.info?.timelapseDir || t('Videos\\Materialmanager Zeitraffer')}</span></div>
            {#if s.timelapseFolder}<button class="btn ghost sm" onclick={() => resetDir('timelapseFolder')}>{t('Standard')}</button>{/if}
            <button class="btn sm" disabled={!s.fetchTimelapse} onclick={() => pickDir('timelapseFolder', t('Ordner für Zeitraffer wählen'))}>{t('Ändern')}</button>
          </div>
          <label class="line check-line sub" class:off={!s.fetchTimelapse}>
            <div class="grow"><strong>{t('Danach auf dem Drucker löschen')}</strong><span class="muted small">{t('Spart Platz auf dem Druckerspeicher.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.fetchTimelapse} checked={s.deleteTimelapseOnPrinter} onchange={(e) => save({ deleteTimelapseOnPrinter: checked(e) })} />
          </label>
          <p class="muted small foot">{t('Aufnahmen und Fotos brauchen ffmpeg (unter „Programme“). Läuft eine Aufnahme, nutzt die Liveansicht dieselbe Verbindung zur Kamera.')}</p>
        </div>
      </section>

      <!-- Hinweise -->
      <section id="set-notify" class="group">
        <h2>{t('Hinweise')}</h2>
        <div class="panel box">
          {#snippet note(key: 'notifyPrintDone' | 'notifyPrintError' | 'notifyLowStock' | 'notifyUpdate' | 'notifyMaintenance' | 'notifyDownloads', title: string, desc: string)}
            <label class="line check-line">
              <div class="grow"><strong>{title}</strong><span class="muted small">{desc}</span></div>
              <input type="checkbox" class="toggle" checked={s[key]} onchange={(e) => save({ [key]: (e.currentTarget as HTMLInputElement).checked })} />
            </label>
          {/snippet}
          {@render note('notifyPrintDone', t('Druck fertig'), t('Ein Klick auf die Meldung öffnet die Drucker.'))}
          {@render note('notifyPrintError', t('Druck abgebrochen oder fehlgeschlagen'), t('Auch wenn der Drucker den Druck wegen eines Fehlers stoppt.'))}
          {@render note('notifyLowStock', t('Spule wird knapp'), t('Einmal je Spule, sobald sie unter die Warngrenze fällt (Standard {g} g).', { g: s.lowStockGrams }))}
          {@render note('notifyMaintenance', t('Wartung fällig'), t('Einmal je Aufgabe, bis sie als erledigt markiert ist.'))}
          {@render note('notifyDownloads', t('Neue Druckdatei in den Downloads'), t('Sobald der Browser eine 3MF-, STL- oder STEP-Datei fertig geladen hat.'))}
          {@render note('notifyUpdate', t('Neue Programmversion'), t('Nur wenn unter „Programm-Update“ nicht „Aus“ gewählt ist.'))}
          <label class="line check-line">
            <div class="grow"><strong>{t('Druck fast fertig')}</strong><span class="muted small">{s.almostDoneMinutes > 0 ? t('{n} Minuten vor dem Ende, einstellbar unter „Druck und Verbrauch“.', { n: s.almostDoneMinutes }) : t('Unter „Druck und Verbrauch“ ausgeschaltet (0 Minuten).')}</span></div>
            <input type="checkbox" class="toggle" checked={s.notifyAlmostDone} onchange={(e) => save({ notifyAlmostDone: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Teil kann runter')}</strong><span class="muted small">{t('Nach einem fertigen Druck, sobald das Druckbett abgekühlt ist. Abgekühlt löst sich das Teil leichter und die Platte verzieht sich nicht.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.coolNotify} onchange={(e) => save({ coolNotify: checked(e) })} />
          </label>
          <div class="line sub" class:off={!s.coolNotify}>
            <div class="grow"><strong>{t('Abgekühlt unter')}</strong><span class="muted small">{t('PLA löst sich auf der Texturplatte meist ab etwa 30 °C, PETG eher bei Raumtemperatur.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="20" max="60" step="1" disabled={!s.coolNotify} value={s.coolTemp} onchange={(e) => setNum(e, 'coolTemp', (v) => Math.max(20, Math.min(60, Math.round(v))))} />
              <span class="unit">°C</span>
            </div>
          </div>
          <label class="line check-line sub" class:off={!s.coolNotify}>
            <div class="grow"><strong>{t('Danach das Licht ausschalten')}</strong><span class="muted small">{t('Die Kammerbeleuchtung geht aus, sobald der Hinweis kommt.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.coolNotify} checked={s.coolLightOff} onchange={(e) => save({ coolLightOff: checked(e) })} />
          </label>
          <label class="line check-line">
            <div class="grow"><strong>{t('Ruhezeit')}</strong><span class="muted small">{t('In dieser Zeit erscheinen keine Hinweiskarten. Die Meldungen in der App bleiben. Wartung, knappe Spulen und Updates werden danach gemeldet.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.quietHours} onchange={(e) => save({ quietHours: (e.currentTarget as HTMLInputElement).checked })} />
          </label>
          <div class="line sub" class:off={!s.quietHours}>
            <div class="grow"><strong>{t('Von – bis')}</strong><span class="muted small">{t('Geht auch über Mitternacht, zum Beispiel 22:00 bis 07:00.')}</span></div>
            <input class="input time" type="time" disabled={!s.quietHours} value={s.quietFrom} onchange={(e) => save({ quietFrom: (e.currentTarget as HTMLInputElement).value })} />
            <span class="muted">–</span>
            <input class="input time" type="time" disabled={!s.quietHours} value={s.quietTo} onchange={(e) => save({ quietTo: (e.currentTarget as HTMLInputElement).value })} />
          </div>
          <p class="muted small foot">{t('Die Hinweise erscheinen als Karte unten rechts über der Taskleiste, auch wenn das Fenster im Infobereich liegt. Ist das Fenster gerade vorne, reicht die Meldung in der App.')}</p>
        </div>
      </section>

      <!-- Hinweise aufs Handy -->
      <section id="set-push" class="group">
        <h2>{t('Hinweise aufs Handy')}</h2>
        <div class="panel box">
          <p class="muted small intro">{t('Kein Konto beim Materialmanager nötig: die Hinweise gehen direkt an einen Dienst, den du selbst einrichtest. Leere Felder bleiben aus.')}</p>
          <div class="line start">
            <span class="svc discord">D</span>
            <div class="grow"><strong>Discord</strong><span class="muted small">{t('Webhook-Adresse aus den Kanaleinstellungen: Integrationen → Webhooks → Neuer Webhook → URL kopieren.')}</span>
              <input class="input" type="url" placeholder="https://discord.com/api/webhooks/…" value={s.pushDiscord} onchange={(e) => save({ pushDiscord: (e.currentTarget as HTMLInputElement).value.trim() })} />
            </div>
          </div>
          <div class="line start">
            <span class="svc ntfy">n</span>
            <div class="grow"><strong>ntfy</strong><span class="muted small">{t('Kostenlose App ohne Anmeldung. Ein schwer zu erratendes Thema wählen und in der App abonnieren.')}</span>
              <input class="input" type="url" placeholder={t('https://ntfy.sh/mein-drucker-7f3k')} value={s.pushNtfy} onchange={(e) => save({ pushNtfy: (e.currentTarget as HTMLInputElement).value.trim() })} />
            </div>
          </div>
          <div class="line start">
            <span class="svc tg">T</span>
            <div class="grow"><strong>Telegram</strong><span class="muted small">{t('Bot bei @BotFather anlegen, Token eintragen, dem Bot schreiben und die Chat-ID eintragen.')}</span>
              <div class="two">
                <input class="input" type="password" autocomplete="off" placeholder={t('Bot-Token')} value={s.pushTelegramToken} onchange={(e) => save({ pushTelegramToken: (e.currentTarget as HTMLInputElement).value.trim() })} />
                <input class="input" placeholder={t('Chat-ID')} value={s.pushTelegramChat} onchange={(e) => save({ pushTelegramChat: (e.currentTarget as HTMLInputElement).value.trim() })} />
              </div>
            </div>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Testhinweis')}</strong><span class="muted small">{pushReady ? t('Geht an alle eingetragenen Dienste.') : t('Erst einen Dienst eintragen.')}</span></div>
            <button class="btn sm" disabled={!pushReady || pushBusy} onclick={testPush}><Icon name="send" size={15} /> {pushBusy ? t('Sendet …') : t('Senden')}</button>
          </div>
          <div class="line start" class:off={!pushReady}>
            <div class="grow"><strong>{t('Wann')}</strong><span class="muted small">{t('Unabhängig von den Hinweisen auf dem PC.')}</span>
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
            <div class="grow"><strong>{t('Kamerafoto mitschicken')}</strong><span class="muted small">{t('Bei fertig, abgebrochen und erster Schicht.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!pushReady} checked={s.pushPhoto} onchange={(e) => save({ pushPhoto: checked(e) })} />
          </label>
          <label class="line check-line" class:off={!pushReady}>
            <div class="grow"><strong>{t('Ruhezeit auch hier')}</strong><span class="muted small">{s.quietHours ? t('Von {from} bis {to} kommt nichts aufs Handy.', { from: s.quietFrom, to: s.quietTo }) : t('Die Ruhezeit ist unter „Hinweise“ ausgeschaltet.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!pushReady} checked={s.pushQuiet} onchange={(e) => save({ pushQuiet: checked(e) })} />
          </label>
        </div>
      </section>

      <!-- Programme -->
      <!-- Handy im Heimnetz -->
      <section id="set-web" class="group">
        <h2>{t('Handy im Heimnetz')}</h2>
        <div class="panel box">
          <label class="line check-line">
            <div class="grow"><strong>{t('Seite fürs Handy')}</strong><span class="muted small">{t('Drucker, Kamerabild und Spulen im Browser des Handys, solange es im selben WLAN ist. Etiketten scannen, wiegen und Inventur gehen direkt am Regal. Beim ersten Einschalten fragt die Windows-Firewall nach; dort nur „Private Netzwerke“ erlauben.')}</span></div>
            <input type="checkbox" class="toggle" checked={s.webEnabled} onchange={(e) => toggleWeb(checked(e))} />
          </label>
          {#if s.webEnabled}
            <div class="line sub">
              <div class="grow">
                {#if web?.error}<strong class="badc">{t('Läuft nicht')}</strong><span class="muted small">{web.error}</span>
                {:else if web?.running}<strong>{t('Erreichbar unter')}</strong>
                  <span class="small urls">{#each web.urls as u}<button class="lnk" title={t('Adresse kopieren')} onclick={() => { navigator.clipboard.writeText(u); app.toast(t('Adresse kopiert'), 'ok') }}>{u}</button>{:else}<span class="muted">{t('Kein Netzwerk gefunden')}</span>{/each}</span>
                {:else}<strong>{t('Startet …')}</strong>{/if}
              </div>
            </div>
          {/if}
          <div class="line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>PIN</strong><span class="muted small">{t('Mindestens 4 Zeichen. Das Handy bleibt 30 Tage angemeldet; nach 5 falschen Versuchen ist es einige Minuten gesperrt.')}</span></div>
            <div class="input-group">
              <input class="input pin" type={showPin ? 'text' : 'password'} autocomplete="off" maxlength="32" disabled={!s.webEnabled} value={s.webPin} onchange={(e) => save({ webPin: (e.currentTarget as HTMLInputElement).value.trim() })} />
              <button class="btn icon sm" title={showPin ? t('PIN verbergen') : t('PIN zeigen')} disabled={!s.webEnabled} onclick={() => (showPin = !showPin)}><Icon name={showPin ? 'eyeOff' : 'eye'} size={15} /></button>
            </div>
            <button class="btn sm" disabled={!s.webEnabled} onclick={newPin}>{t('Neue PIN')}</button>
          </div>
          <div class="line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>Port</strong><span class="muted small">{t('Nur ändern, wenn ein anderes Programm ihn schon nutzt.')}</span></div>
            <input class="input num w" type="number" min="1024" max="65535" disabled={!s.webEnabled} value={s.webPort} onchange={(e) => setNum(e, 'webPort', (v) => Math.max(1024, Math.min(65535, Math.round(v))))} />
          </div>
          <label class="line check-line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>{t('Steuern erlauben')}</strong><span class="muted small">{t('Pause, Fortsetzen, Abbrechen, Licht und Spulen ändern. Aus: das Handy sieht nur zu.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.webEnabled} checked={s.webControl} onchange={(e) => save({ webControl: checked(e) })} />
          </label>
          <label class="line check-line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>{t('Kamerabild zeigen')}</strong><span class="muted small">{t('Ein Standbild alle paar Sekunden, damit das WLAN nicht leidet.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.webEnabled} checked={s.webCamera} onchange={(e) => save({ webCamera: checked(e) })} />
          </label>
          <label class="line check-line sub" class:off={!s.webEnabled}>
            <div class="grow"><strong>{t('Nur aus dem eigenen Netz')}</strong><span class="muted small">{t('Lässt nur private Adressen zu (192.168.…, 10.…, auch Tailscale). Aus nur, wenn du weißt, warum.')}</span></div>
            <input type="checkbox" class="toggle" disabled={!s.webEnabled} checked={s.webLanOnly} onchange={(e) => save({ webLanOnly: checked(e) })} />
          </label>
        </div>
      </section>

      <section id="set-apps" class="group">
        <h2>{t('Programme')}</h2>
        <div class="panel box">
          <div class="line">
            <Icon name="layers" size={17} />
            <div class="grow"><strong>Slicer</strong><span class="muted small ellipsis">{s.slicerPath || (app.info?.slicer ? t('Gefunden: {path}', { path: app.info.slicer }) : t('Bambu Studio wurde nicht gefunden'))}</span></div>
            {#if s.slicerPath}<button class="btn ghost sm" onclick={() => save({ slicerPath: '' })}>{t('Automatisch')}</button>{/if}
            <button class="btn sm" onclick={() => pickExe('slicerPath', t('Slicer wählen (zum Beispiel bambu-studio.exe oder orca-slicer.exe)'))}>{t('Wählen')}</button>
          </div>
          <div class="line">
            <Icon name="camera" size={17} />
            <div class="grow">
              <strong>{t('ffmpeg für die Kamera')}</strong>
              <span class="muted small ellipsis">
                {#if ff?.active}{t('Verwendet: {v} ({src})', { v: ff.active.version, src: ffSource(ff.active.source) })}{#if ff.active.source !== 'bundled'}{' · '}{ff.active.path}{/if}
                {:else if ff?.mode === 'custom'}{t('Noch keine ffmpeg.exe gewählt.')}
                {:else if ff}{t('Keine Fassung gefunden.')}
                {:else}{t('Wird gesucht …')}{/if}
              </span>
            </div>
            <div class="seg">
              <button class:on={s.ffmpegMode === 'auto'} onclick={() => setFfmpegMode('auto')}>{t('Automatisch')}</button>
              <button class:on={s.ffmpegMode === 'bundled'} onclick={() => setFfmpegMode('bundled')}>{t('Mitgeliefert')}</button>
              <button class:on={s.ffmpegMode === 'custom'} onclick={() => setFfmpegMode('custom')}>{t('Eigenes')}</button>
            </div>
          </div>
          <p class="hint muted small">
            {#if s.ffmpegMode === 'auto'}{t('Nimmt die neueste Fassung: die mitgelieferte oder eine schon installierte (zum Beispiel über winget). Bei gleicher Version die mitgelieferte.')}
            {:else if s.ffmpegMode === 'bundled'}{ff?.own ? t('Nimmt nur das ffmpeg, das mit dem Materialmanager kommt ({v}). Es wird mit dem Programm-Update aktuell gehalten.', { v: ff.own.version }) : t('Nimmt nur das ffmpeg, das mit dem Materialmanager kommt. Es wird mit dem Programm-Update aktuell gehalten.')}
            {:else}{t('Nimmt genau die gewählte ffmpeg.exe. Updates dafür kommen nicht vom Materialmanager.')}{/if}
          </p>
          {#if s.ffmpegMode === 'custom'}
            <div class="line sub">
              <div class="grow"><strong>{t('Gewählt')}</strong><span class="muted small ellipsis">{s.ffmpegPath || t('Keine')}</span></div>
              <button class="btn sm" onclick={pickFfmpeg}>{t('Wählen')}</button>
            </div>
            {#each ff?.installed ?? [] as f (f.path)}
              <div class="line sub">
                <div class="grow"><strong class="num">{f.version}</strong><span class="muted small ellipsis">{f.path}</span></div>
                {#if s.ffmpegPath.toLowerCase() === f.path.toLowerCase()}<span class="badge ok">{t('In Verwendung')}</span>
                {:else}<button class="btn ghost sm" onclick={() => useFfmpeg(f.path)}>{t('Verwenden')}</button>{/if}
              </div>
            {:else}
              <p class="hint muted small">{t('Kein installiertes ffmpeg gefunden (gesucht in PATH, winget und C:\\ffmpeg).')}</p>
            {/each}
          {/if}
        </div>
      </section>

      <!-- Daten -->
      <section id="set-data" class="group">
        <h2>{t('Daten')}</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow"><strong>{t('Sicherung')}</strong><span class="muted small">{t('Eine Datei mit Spulen, Drucken und Einstellungen. Täglich legt die App zusätzlich selbst eine an. Sie enthält auch Zugangscodes, PIN und Tokens: nicht weitergeben.')}</span></div>
            <button class="btn sm" onclick={async () => { const f = await app.run<string>('data.exportJson'); if (f) app.toast(t('Sicherung gespeichert'), 'ok') }}><Icon name="download" size={15} /> {t('Speichern')}</button>
            <button class="btn sm" onclick={importBackup}><Icon name="upload" size={15} /> {t('Einspielen')}</button>
          </div>
          <div class="line sub">
            <div class="grow"><strong>{t('Tägliche Sicherungen behalten')}</strong><span class="muted small">{t('Je Ordner die neuesten.')}</span></div>
            <div class="input-group w">
              <input class="input num" type="number" min="1" max="3650" step="1" value={s.backupKeepDays} onchange={(e) => setNum(e, 'backupKeepDays', (v) => Math.max(1, Math.min(3650, Math.round(v))))} />
              <span class="unit">{t('Tage')}</span>
            </div>
          </div>
          <div class="line sub">
            <div class="grow"><strong>{t('Zusätzlich sichern nach')}</strong><span class="muted small ellipsis">{s.backupFolder || t('Nur im Programmordner. Ein zweiter Ort (OneDrive, USB-Stick, NAS) schützt vor einem Plattenausfall.')}</span>{#if s.backupFolder && s.backupFolderError}<span class="small bad-text">{t('Letzter Versuch fehlgeschlagen. Ist der Ordner erreichbar?')}</span>{/if}</div>
            {#if s.backupFolder}<button class="btn ghost sm" onclick={() => resetDir('backupFolder')}>{t('Entfernen')}</button>{/if}
            <button class="btn sm" onclick={() => pickDir('backupFolder', t('Zweiten Ordner für Sicherungen wählen'))}>{s.backupFolder ? t('Ändern') : t('Wählen')}</button>
            <button class="btn sm" onclick={backupNow}>{t('Jetzt sichern')}</button>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Spulen aus CSV')}</strong><span class="muted small">{t('Spalten wie beim CSV-Export der Spulenliste. Trennzeichen Strichpunkt oder Komma.')}</span></div>
            <button class="btn sm" onclick={importCsv}><Icon name="upload" size={15} /> {t('CSV einlesen')}</button>
          </div>
          <div class="line">
            <div class="grow"><strong>{t('Speicherort')}</strong><span class="muted small ellipsis">{app.info?.dataFile ?? ''}</span></div>
            <button class="btn sm" onclick={() => call('app.openFolder', { which: 'data' })}>{t('Datenordner')}</button>
            <button class="btn sm" onclick={() => call('app.openFolder', { which: 'backups' })}>{t('Sicherungen')}</button>
            <button class="btn ghost sm" onclick={() => call('app.openFolder', { which: 'log' })}>{t('Protokoll')}</button>
          </div>
        </div>
      </section>

      <!-- Programm-Update -->
      <section id="set-update" class="group">
        <h2>{t('Programm-Update')}</h2>
        <div class="panel box">
          <div class="line">
            <div class="grow">
              <div class="vline">
                <strong>{t('Version {v}', { v: u?.current ?? app.info?.version ?? '–' })}</strong>
                {#if !u || u.state === 'idle'}<span class="badge">{t('Noch nicht geprüft')}</span>
                {:else if u.state === 'checking'}<span class="badge">{t('Wird geprüft …')}</span>
                {:else if u.state === 'current'}<span class="badge ok">{t('Aktuell')}</span>
                {:else if u.state === 'available'}<span class="badge accent">{t('v{v} verfügbar', { v: u.latest })}</span>
                {:else if u.state === 'downloading'}<span class="badge accent">{t('Lädt v{v} …', { v: u.latest })}</span>
                {:else if u.state === 'ready'}<span class="badge accent">{t('v{v} bereit', { v: u.latest })}</span>
                {:else}<span class="badge bad">{t('Prüfung fehlgeschlagen')}</span>{/if}
              </div>
              <span class="muted small">
                {#if u?.state === 'ready'}{t('Wird beim Beenden installiert.')}
                {:else if u?.state === 'error'}{u.error}
                {:else}{checkedText(u?.checkedAt)}{/if}
              </span>
            </div>
            {#if u?.state === 'ready'}
              <button class="btn primary sm" onclick={installUpdate}><Icon name="refresh" size={15} /> {t('Jetzt neu starten')}</button>
            {:else if u?.state === 'available'}
              <button class="btn primary sm" onclick={installUpdate}><Icon name="download" size={15} /> {u.canInstall ? t('Jetzt aktualisieren') : t('Zur Release-Seite')}</button>
            {:else}
              <button class="btn sm" disabled={u?.state === 'checking' || u?.state === 'downloading'} onclick={checkUpdate}><Icon name="refresh" size={15} /> {t('Jetzt prüfen')}</button>
            {/if}
          </div>
          {#if u?.state === 'downloading'}
            <div class="dl">
              <div class="bar"><i style:width="{u.total > 0 ? (u.got / u.total) * 100 : 0}%"></i></div>
              <div class="dl-text small num"><span class="muted">{u.total > 0 ? t('{got} von {total}', { got: mb(u.got), total: mb(u.total) }) : mb(u.got)}</span><span>{u.total > 0 ? Math.round((u.got / u.total) * 100) : 0} %</span></div>
            </div>
          {/if}
          {#if updateMany && u?.news.length}
            <div class="news">
              <strong>{t('Das ist neu in v{v}', { v: u.latest })}</strong>
              <ul>{#each u.news as n}<li>{n}</li>{/each}</ul>
              {#if !u.signed}<p class="small bad-text">{t('Dieses Update hat keine gültige Signatur und wird nicht installiert.')}</p>{/if}
            </div>
          {/if}
          <div class="line">
            <div class="grow"><strong>{t('Updates')}</strong>
              <span class="muted small">
                {#if s.updateMode === 'auto'}{t('Lädt signierte Updates im Hintergrund und installiert sie erst beim Beenden, nie mitten in der Arbeit.')}
                {:else if s.updateMode === 'notify'}{t('Prüft einmal am Tag und meldet eine neue Version. Installiert wird erst auf Klick.')}
                {:else}{t('Fragt nie von selbst bei GitHub nach. „Jetzt prüfen“ geht trotzdem.')}{/if}
              </span>
            </div>
            <div class="seg">
              <button class:on={s.updateMode === 'auto'} onclick={() => save({ updateMode: 'auto' })}>{t('Automatisch')}</button>
              <button class:on={s.updateMode === 'notify'} onclick={() => save({ updateMode: 'notify' })}>{t('Nur Hinweis')}</button>
              <button class:on={s.updateMode === 'off'} onclick={() => save({ updateMode: 'off' })}>{t('Aus')}</button>
            </div>
          </div>
          <div class="line">
            <Icon name="camera" size={17} />
            <div class="grow">
              <div class="vline">
                <strong>ffmpeg {fu?.current ?? '–'}</strong>
                {#if !fu || fu.state === 'idle'}<span class="badge">{t('Noch nicht geprüft')}</span>
                {:else if fu.state === 'checking'}<span class="badge">{t('Wird geprüft …')}</span>
                {:else if fu.state === 'current'}<span class="badge ok">{t('Aktuell')}</span>
                {:else if fu.state === 'available'}<span class="badge accent">{t('{v} verfügbar', { v: fu.latest })}</span>
                {:else if fu.state === 'downloading'}<span class="badge accent">{t('Lädt …')}</span>
                {:else}<span class="badge bad">{t('Fehlgeschlagen')}</span>{/if}
              </div>
              <span class="muted small">
                {#if fu?.state === 'error'}{fu.error}
                {:else}{t('Für die Kamera, vom Spiegel von gyan.dev mit Prüfsumme. Folgt der Einstellung „Updates“ oben.')}{/if}
              </span>
            </div>
            {#if fu?.state === 'available'}
              <button class="btn primary sm" onclick={installFfmpeg}><Icon name="download" size={15} /> {t('Aktualisieren||Fassung')}</button>
            {:else}
              <button class="btn sm" disabled={fu?.state === 'checking' || fu?.state === 'downloading'} onclick={checkFfmpeg}><Icon name="refresh" size={15} /> {t('Prüfen')}</button>
            {/if}
          </div>
          {#if fu?.state === 'downloading'}
            <div class="dl">
              <div class="bar"><i style:width="{fu.total > 0 ? (fu.got / fu.total) * 100 : 0}%"></i></div>
              <div class="dl-text small num"><span class="muted">{fu.total > 0 ? t('{got} von {total}', { got: mb(fu.got), total: mb(fu.total) }) : mb(fu.got)}</span><span>{fu.total > 0 ? Math.round((fu.got / fu.total) * 100) : 0} %</span></div>
            </div>
          {/if}
          <div class="line changes">
            <div class="grow">
              <strong>{t('Änderungen')}</strong>
              {#if currentEntry}
                {@render version(currentEntry)}
                {#if earlier.length}
                  <button class="fold-head" onclick={() => (earlierOpen = !earlierOpen)} aria-expanded={earlierOpen}>
                    <span class="chev" class:open={earlierOpen}><Icon name="right" size={14} /></span>
                    <span>{t('Frühere Versionen · {n}', { n: earlier.length })}</span>
                  </button>
                  {#if earlierOpen}
                    <div class="earlier">
                      {#each earlierShown as c (c.version)}{@render version(c)}{/each}
                      {#if earlier.length > 5}
                        <button class="link-btn" onclick={() => (showAllEarlier = !showAllEarlier)}>
                          {showAllEarlier ? t('Weniger anzeigen') : tn(earlier.length - 5, '{n} ältere Version anzeigen', '{n} ältere Versionen anzeigen')}
                        </button>
                      {/if}
                    </div>
                  {/if}
                {/if}
              {:else}
                <span class="muted small">{t('Kein Changelog eingebaut.')}</span>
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
              <span class="muted small fx">{t('Fehlerbehebungen')}</span>
              <ul class="pts muted">{#each c.fixes as f}<li>{f}</li>{/each}</ul>
            {/if}
          {/if}
        </div>
      {/snippet}

      <!-- Über -->
      <section id="set-about" class="group">
        <h2>{t('Über Materialmanager')}</h2>
        <div class="panel box about">
          <div class="brand">
            <svg viewBox="0 0 40 40" width="44" height="44" aria-hidden="true">
              <circle cx="20" cy="20" r="18" fill="var(--bg-2)" />
              <circle cx="20" cy="20" r="14" fill="none" stroke="var(--accent)" stroke-width="7" />
              <circle cx="20" cy="20" r="5" fill="var(--bg)" />
            </svg>
            <div>
              <strong class="display-num">Materialmanager</strong>
              <span class="muted small">{t('Version {v}', { v: app.info?.version ?? '–' })}</span>
            </div>
          </div>
          <p class="muted">{t('Filament, Modelle und Drucker an einem Ort. Läuft komplett auf diesem PC: kein Konto, keine Cloud. Mit den Druckern spricht die App direkt im Heimnetz.')}</p>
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
              <strong>{t('Lizenz')}</strong>
              <span class="muted small">{t('GNU General Public License 3.0: frei nutzen, ändern und weitergeben, Änderungen bleiben unter derselben Lizenz.')}</span>
            </div>
            <button class="btn sm" onclick={() => call('app.openUrl', { url: REPO + '/blob/main/LICENSE' })}>{t('Lizenztext')} <Icon name="external" size={12} /></button>
          </div>
          <div class="line">
            <div class="grow">
              <strong>{t('Gebaut mit')}</strong>
              <span class="muted small">{t('.NET 10, WebView2, Svelte 5, MQTTnet, FluentFTP und ffmpeg, jeweils unter ihrer eigenen Lizenz. Die Fehlertexte der Drucker stammen von Bambu Lab.')}</span>
            </div>
            <button class="btn ghost sm" onclick={() => call('app.openUrl', { url: REPO + '/blob/main/THIRD-PARTY-NOTICES.md' })}>{t('Lizenzen der Bausteine')} <Icon name="external" size={12} /></button>
          </div>
          <div class="line">
            <div class="grow">
              <strong>{t('Kein Bezug zu den Herstellern')}</strong>
              <span class="muted small">{t('Ein unabhängiges Projekt. Bambu Lab, Bambu Studio, AMS, Prusa, Creality, Klipper, OctoPrint und andere Namen sind Marken der jeweiligen Inhaber.')}</span>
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
    color: var(--accent-text);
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
    color: var(--accent-text);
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
    color: var(--accent-text);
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
