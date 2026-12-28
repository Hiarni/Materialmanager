<script lang="ts">
  import { onDestroy } from 'svelte'
  import { app, slotName } from '../lib/state.svelte'
  import { call, on } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import PrinterSetup from '../dialogs/PrinterSetup.svelte'
  import TrayAssign from '../dialogs/TrayAssign.svelte'
  import SkipObjects from '../dialogs/SkipObjects.svelte'
  import PrinterCheck from '../dialogs/PrinterCheck.svelte'
  import { nozzleOf, savedK } from '../lib/insights'
  import MaintPanel from '../lib/components/MaintPanel.svelte'
  import type { PrinterConfig, RemoteFile, TrayState } from '../lib/types'
  import { stageLabel, duration, eta, num, bytes, date, grams, pct, fileStem } from '../lib/util'
  import { isBambu } from '../lib/printers'
  import { t } from '../lib/i18n.svelte'

  let setup = $state<{ config: PrinterConfig | null } | null>(null)
  let assign = $state<TrayState | null>(null)
  let skipOpen = $state(false)
  let check = $state<PrinterConfig | null>(null)
  let camOn = $state(false)
  let frame = $state<string | null>(null)
  let camError = $state('')
  let storage = $state<RemoteFile[] | null>(null)
  let storagePath = $state('/')
  let storageBusy = $state(false)

  const id = $derived(app.printerTab && app.data.printers.some((p) => p.id === app.printerTab) ? app.printerTab : app.data.printers[0]?.id ?? null)
  const cfg = $derived(app.data.printers.find((p) => p.id === id) ?? null)
  const st = $derived(id ? app.printers[id] : null)
  const online = $derived(st?.link === 'online')
  const bambu = $derived(isBambu(cfg))
  // Tempo in Prozent: übliche Stufen, dazu der Wert, der gerade eingestellt ist
  const speeds = $derived([...new Set([50, 75, 100, 125, 150, st?.speedPercent ?? 100])].sort((a, b) => a - b))
  const busy = $derived(!!st && ['RUNNING', 'PAUSE', 'PREPARE'].includes(st.stage))
  const job = $derived(app.data.jobs.filter((j) => j.printerId === id && j.result === 'running').at(-1))

  const offFrame = on('camera.frame', (d: { id: string; data: string }) => {
    if (d.id === id && camOn) frame = 'data:image/jpeg;base64,' + d.data
  })
  const offErr = on('camera.error', (d: { id: string; message: string }) => {
    if (d.id === id) {
      camError = d.message
      camOn = false
    }
  })
  // Vom Programm beendet (Fenster in den Infobereich, Seite neu geladen)
  const offStopped = on('camera.stopped', () => {
    camOn = false
    frame = null
  })
  // Fenster im Infobereich oder minimiert: Liveansicht beenden, sonst liefe sie unsichtbar weiter
  function onVisibility() {
    if (!document.hidden || !camOn || !id) return
    camOn = false
    frame = null
    call('camera.stop', { id }).catch(() => {})
  }
  document.addEventListener('visibilitychange', onVisibility)
  onDestroy(() => {
    offFrame()
    offErr()
    offStopped()
    document.removeEventListener('visibilitychange', onVisibility)
    if (camOn && id) call('camera.stop', { id }).catch(() => {})
  })

  // Kamera beim Druckerwechsel stoppen
  let lastId: string | null = null
  $effect(() => {
    if (lastId && lastId !== id && camOn) {
      call('camera.stop', { id: lastId }).catch(() => {})
      camOn = false
      frame = null
    }
    if (lastId !== id) { storage = null; storagePath = '/' }
    lastId = id
  })

  async function toggleCam() {
    if (!id) return
    camError = ''
    if (camOn) {
      camOn = false
      frame = null
      await call('camera.stop', { id }).catch(() => {})
    } else {
      camOn = true
      try {
        await call('camera.start', { id })
      } catch (e: any) {
        camOn = false
        camError = e?.message ?? String(e)
      }
    }
  }

  async function cmd(c: string, extra: Record<string, unknown> = {}) {
    if (!id) return
    await app.run('printer.cmd', { id, cmd: c, ...extra })
  }

  async function stop() {
    // Die Rückfrage kann offen bleiben, bis schon der nächste Druck läuft: das Programm vergleicht
    const file = st?.file ?? ''
    const ok = await app.confirm(t('Druck abbrechen?'), t('Der laufende Druck wird beendet und lässt sich nicht fortsetzen.'), t('Druck abbrechen'), true)
    if (ok) cmd('stop', { file })
  }

  async function loadStorage(path = storagePath) {
    if (!id) return
    const forId = id
    storageBusy = true
    try {
      const list = await call<RemoteFile[]>('printer.files', { id: forId, path })
      // Inzwischen anderer Drucker gewählt: die Liste gehört nicht zu ihm (Löschen träfe den falschen)
      if (forId !== id) return
      storage = list
      storagePath = path
    } catch (e) {
      app.error(e)
    } finally {
      storageBusy = false
    }
  }

  // Läuft schon: ein zweiter Klick startet sonst einen zweiten Download derselben Datei
  let downloading = $state<string[]>([])
  async function downloadRemote(f: RemoteFile) {
    if (downloading.includes(f.path)) return
    downloading = [...downloading, f.path]
    try {
      const p = await app.run<string>('printer.fileDownload', { id, path: f.path, name: f.name }, t('In die Warteschlange geladen'))
      if (p) app.filesVersion++
    } finally {
      downloading = downloading.filter((x) => x !== f.path)
    }
  }

  async function deleteRemote(f: RemoteFile) {
    // Der Drucker, zu dem die Liste gehört; ein Wechsel während der Rückfrage löscht nicht auf dem neuen
    const forId = id
    const ok = await app.confirm(t('Vom Drucker löschen?'), t('„{name}“ wird vom Speicher des Druckers gelöscht.', { name: f.name }), t('Löschen'), true)
    if (!ok || forId !== id) return
    if ((await app.run('printer.fileDelete', { id: forId, path: f.path }, t('Gelöscht'))) !== undefined) loadStorage()
  }

  function humidityText(a: { humidity: number | null; humidityLevel: number | null }) {
    if (a.humidity != null) return `${a.humidity} %`
    if (a.humidityLevel != null) return ['', t('sehr trocken'), t('trocken'), t('mittel'), t('feucht'), t('nass')][a.humidityLevel] ?? t('Stufe {n}', { n: a.humidityLevel })
    return '–'
  }

  function humidityBad(a: { humidity: number | null; humidityLevel: number | null }) {
    return (a.humidity ?? 0) > 40 || (a.humidityLevel ?? 0) >= 4
  }

  // Aufnahme: Laufzeit sekündlich nachführen
  let now = $state(Date.now())
  const tick = setInterval(() => (now = Date.now()), 1000)
  onDestroy(() => clearInterval(tick))
  const recFor = $derived(st?.recording && st.recordingSince ? Math.max(0, Math.floor((now - new Date(st.recordingSince).getTime()) / 1000)) : 0)
  const clock = (sec: number) => {
    const h = Math.floor(sec / 3600), m = Math.floor((sec % 3600) / 60), s = sec % 60
    return (h ? `${h}:${String(m).padStart(2, '0')}` : String(m)) + ':' + String(s).padStart(2, '0')
  }
  let recBusy = $state(false)
  async function toggleRec() {
    if (!id || !st) return
    recBusy = true
    try {
      if (st.recording) await app.run('record.stop', { id }, t('Aufnahme gespeichert'))
      else await app.run('record.start', { id })
    } finally {
      recBusy = false
    }
  }
  let photoBusy = $state(false)
  async function photo() {
    if (!id) return
    photoBusy = true
    try {
      const file = await app.run<string>('camera.photo', { id })
      if (file) app.toast(t('Foto gespeichert'), 'ok', { label: t('Anzeigen'), run: () => app.run('files.reveal', { path: file }) })
    } finally {
      photoBusy = false
    }
  }

  // Fehlermeldungen: Schwere aus dem Code (1 schwer … 4 Hinweis)
  const SEV: Record<string, number> = { fatal: 1, serious: 2, common: 3, info: 4 }
  const sevName = ['', t('Schwerer Fehler'), t('Fehler'), t('Warnung'), t('Hinweis')]
  const rank = (s?: string) => SEV[s ?? ''] ?? 3
  const hmsSorted = $derived((st?.hms ?? []).slice().sort((a, b) => rank(a.severity) - rank(b.severity)))
  const hmsWorst = $derived(rank(hmsSorted[0]?.severity))
  let copied = $state('')
  async function copyCode(code: string) {
    await navigator.clipboard.writeText(code).catch(() => {})
    copied = code
    setTimeout(() => (copied = ''), 1500)
  }

  const R = 92
  const C = 2 * Math.PI * R
  const speedNames = ['', t('Leise'), t('Standard||Tempo'), t('Sport'), t('Turbo')]
</script>

{#snippet readOnly()}
  <div class="ro">
    <Icon name="eye" size={16} />
    <span class="small grow">{t('Nur mitlesen: Pausieren, Abbrechen und Licht bedienst du am Drucker oder in Bambu Handy.')}</span>
    <button class="btn sm" onclick={() => (setup = { config: cfg })}>{t('Umstellen')}</button>
  </div>
{/snippet}

<section class="page">
  <header class="page-head">
    <h1>{t('Drucker')}</h1>
    {#if app.data.printers.length > 1}
      <div class="seg">
        {#each app.data.printers as p}
          <button class:on={p.id === id} onclick={() => (app.printerTab = p.id)}>
            <span class="dot {app.printers[p.id]?.link ?? 'off'}"></span>{p.name}
          </button>
        {/each}
      </div>
    {/if}
    {#if cfg}
      <button class="btn" onclick={() => (check = cfg)}><Icon name="gauge" size={16} /> {t('Testen')}{#if st?.logging}<span class="logdot" title={t('Mitschnitt läuft')}></span>{/if}</button>
      <button class="btn" onclick={() => (setup = { config: cfg })}><Icon name="settings" size={16} /> {t('Verbindung')}</button>
    {/if}
    <button class="btn" class:primary={!cfg} onclick={() => (setup = { config: null })}><Icon name="plus" size={16} /> {t('Drucker verbinden')}</button>
  </header>

  <div class="page-body">
    {#if !cfg}
      <div class="intro panel">
        <div class="txt">
          <h2>{t('Dein Drucker, ohne Cloud')}</h2>
          <p>{t('Verbunden zeigt der Materialmanager live, was der Drucker macht und welche Spulen eingelegt sind, und bucht den Verbrauch nach jedem Druck automatisch ab. Alles läuft direkt im Heimnetz, ohne Konto.')}</p>
          <p>{t('Geht mit allen Bambu-Lab-Modellen, mit Druckern unter Klipper (Creality K1, Qidi, Sovol, Voron …), mit Prusa über PrusaLink und mit allem, was an OctoPrint hängt.')}</p>
          <p class="muted">{t('Bambu-Lab-Drucker lassen sich mitlesen, während Bambu Handy und die Cloud weiterlaufen. Zum Steuern brauchen sie den LAN-Modus mit Entwicklermodus. Ohne Verbindung funktionieren Spulen, Dateien und Warteschlange trotzdem.')}</p>
          <button class="btn primary" onclick={() => (setup = { config: null })}><Icon name="plus" size={16} /> {t('Drucker verbinden')}</button>
        </div>
        <div class="art">
          {#each ['#E8E8E8', '#1C1C1C', '#C8352A', '#2C5BD6', '#F2D03B', '#2FA35A', '#7650C8', '#F07A1A', '#14A8AE'] as c, i}
            <SpoolGraphic colors={[c]} pct={0.35 + ((i * 37) % 60) / 100} size={58} />
          {/each}
        </div>
      </div>
    {:else if st}
      {#if st.link !== 'online'}
        <div class="conn panel" class:err={st.link === 'error'}>
          <Icon name={st.link === 'connecting' ? 'refresh' : 'alert'} size={20} />
          <div class="grow">
            <strong>{st.link === 'connecting' ? t('Verbinde mit {name} …', { name: cfg.name }) : st.link === 'error' ? t('Keine Verbindung zu {name}', { name: cfg.name }) : t('{name} ist nicht verbunden', { name: cfg.name })}</strong>
            <div class="muted small">{st.linkError ?? (st.link === 'off' ? t('Die Verbindung ist ausgeschaltet oder es fehlen Zugangsdaten.') : t('{host}, wird automatisch erneut versucht.', { host: cfg.host }))}</div>
          </div>
          <button class="btn" onclick={() => (check = cfg)}>{t('Testen')}</button>
          <button class="btn" onclick={() => (setup = { config: cfg })}>{t('Einstellungen prüfen')}</button>
        </div>
      {/if}

      <div class="status">
        <!-- Fortschritt -->
        <div class="hero panel">
          <div class="ring">
            <svg viewBox="0 0 200 200" width="200" height="200">
              <circle cx="100" cy="100" r={R} fill="none" stroke="var(--raised)" stroke-width="7" />
              {#if busy}
                <circle cx="100" cy="100" r={R} fill="none" stroke="var(--accent)" stroke-width="7" stroke-linecap="round"
                  stroke-dasharray={C} stroke-dashoffset={C * (1 - st.percent / 100)} transform="rotate(-90 100 100)" class="prog" />
              {/if}
            </svg>
            <div class="inner">
              {#if job?.thumb}<img src={job.thumb} alt="" />{:else}<Icon name="printer" size={44} stroke={1.2} />{/if}
            </div>
          </div>
          <div class="info">
            <span class="stage" class:run={st.stage === 'RUNNING'} class:pause={st.stage === 'PAUSE'} class:fail={st.stage === 'FAILED'}>{online ? stageLabel(st.stage) : t('Offline')}</span>
            <h2 class="file">{fileStem(st.file) || (online ? t('Kein Druck') : cfg.name)}</h2>
            {#if busy}
              <div class="pct display-num">{st.percent}<small>%</small></div>
              <dl class="kv">
                <dt>{t('Restzeit')}</dt><dd class="num">{t('{d}, fertig um {eta}', { d: duration(st.remainingMin * 60), eta: eta(st.remainingMin) })}</dd>
                <dt>{t('Schicht')}</dt><dd class="num">{t('{a} von {b}', { a: st.layer, b: st.totalLayers })}</dd>
                {#if job}<dt>{t('Filament')}</dt><dd class="num">{grams(job.filaments.reduce((a, f) => a + f.grams, 0), 1)}</dd>{/if}
              </dl>
              {#if !st.caps.control}{@render readOnly()}{:else}
              <div class="ctrl">
                {#if st.stage === 'PAUSE'}
                  <button class="btn primary" onclick={() => cmd('resume')}><Icon name="play" size={16} /> {t('Fortsetzen')}</button>
                {:else}
                  <button class="btn" onclick={() => cmd('pause')}><Icon name="pause" size={16} /> {t('Pause')}</button>
                {/if}
                <button class="btn danger" onclick={stop}><Icon name="stop" size={16} /> {t('Abbrechen')}</button>
                {#if st.caps.skip}<button class="btn" title={t('Ein misslungenes Teil auslassen, der Rest druckt weiter')} onclick={() => (skipOpen = true)}><Icon name="skip" size={16} /> {t('Objekte')}{#if st.skippedObjects?.length}<span class="count">{st.skippedObjects.length}</span>{/if}</button>{/if}
                {#if st.caps.speed === 'levels'}<div class="seg speed" title={t('Geschwindigkeit')}>
                  {#each [1, 2, 3, 4] as l}<button class:on={st.speedLevel === l} onclick={() => cmd('speed', { level: l })}>{speedNames[l]}</button>{/each}
                </div>
                {:else if st.caps.speed === 'percent'}
                  <label class="tempo"><Icon name="gauge" size={15} /><span class="muted small">{t('Geschwindigkeit')}</span>
                    <select class="input num" value={st.speedPercent ?? 100} onchange={(e) => cmd('speed', { level: Number(e.currentTarget.value) })}>
                      {#each speeds as p}<option value={p}>{p} %</option>{/each}
                    </select>
                  </label>
                {/if}
              </div>
              {/if}
            {:else if online && !st.caps.control}
              <p class="muted">{t('Bereit für den nächsten Druck. Starte ihn in Bambu Studio oder Bambu Handy, er erscheint hier von selbst.')}</p>
              {@render readOnly()}
            {:else if online}
              <p class="muted">{t('Bereit für den nächsten Druck. Starte ihn aus der Warteschlange oder unter „Dateien“.')}</p>
              <div class="ctrl"><button class="btn" onclick={() => app.go('queue')}><Icon name="queue" size={16} /> {t('Zur Warteschlange')}</button></div>
            {/if}
          </div>
        </div>

        <!-- Temperaturen -->
        <div class="temps">
          {#if st.nozzles.length > 1}
            {#each st.nozzles as n}
              <div class="t panel"><Icon name="nozzle" size={18} /><span class="muted small">{t('Düse {n}', { n: n.id + 1 })}</span><strong class="num">{num(n.temp)}°</strong><span class="faint small num">{n.target ? `→ ${num(n.target)}°` : ''}</span></div>
            {/each}
          {:else}
            <div class="t panel"><Icon name="nozzle" size={18} /><span class="muted small">{t('Düse')}</span><strong class="num">{num(st.nozzle)}°</strong><span class="faint small num">{st.nozzleTarget ? `→ ${num(st.nozzleTarget)}°` : ''}</span></div>
          {/if}
          <div class="t panel"><Icon name="bed" size={18} /><span class="muted small">{t('Druckbett')}</span><strong class="num">{num(st.bed)}°</strong><span class="faint small num">{st.bedTarget ? `→ ${num(st.bedTarget)}°` : ''}</span></div>
          {#if st.chamber != null}<div class="t panel"><Icon name="temp" size={18} /><span class="muted small">{t('Bauraum')}</span><strong class="num">{num(st.chamber)}°</strong><span></span></div>{/if}
          {#if st.caps.light}<button class="t panel light" class:on={st.light} disabled={!online} onclick={() => cmd('light', { on: !st.light })}>
            <Icon name="light" size={18} /><span class="muted small">{t('Licht')}</span><strong>{st.light ? t('An') : t('Aus')}</strong><span></span>
          </button>{/if}
        </div>
      </div>

      {#if online && !bambu && st.printErrorText && ['FAILED', 'OFFLINE', 'PAUSE'].includes(st.stage)}
        <div class="hms panel sev1">
          <Icon name="alert" size={18} />
          <div class="grow">
            <strong>{st.stage === 'OFFLINE' ? t('Der Drucker ist nicht bereit') : st.stage === 'PAUSE' ? t('Der Drucker braucht Hilfe') : t('Der Druck wurde mit einem Fehler beendet')}</strong>
            <div class="muted small own">{st.printErrorText}</div>
          </div>
        </div>
      {:else if st.printErrorCode && st.stage === 'FAILED'}
        <div class="hms panel sev1">
          <Icon name="alert" size={18} />
          <div class="grow">
            <strong>{st.printErrorText || t('Der Druck wurde mit einem Fehler beendet')}</strong>
            <div class="muted small num">{t('Fehlercode {code}', { code: st.printErrorCode })}</div>
          </div>
        </div>
      {/if}
      {#if hmsSorted.length}
        <div class="hms panel sev{hmsWorst}">
          <Icon name={hmsWorst >= 4 ? 'info' : 'alert'} size={18} />
          <div class="grow">
            <strong>{hmsSorted.length === 1 ? t('Der Drucker meldet etwas') : t('Der Drucker meldet {n} Dinge', { n: hmsSorted.length })}</strong>
            <ul class="hlist">
              {#each hmsSorted as h}
                <li class="sev{rank(h.severity)}">
                  <span class="sv">{sevName[rank(h.severity)]}</span>
                  <span class="ht">{h.text || t('Für diesen Code gibt es noch keinen Text. Die Beschreibung steht im Wiki von Bambu Lab.')}</span>
                  <button class="code num" title={t('Code kopieren')} onclick={() => copyCode(h.code)}>{copied === h.code ? t('kopiert') : h.code}</button>
                  {#if h.url}<button class="btn ghost sm" onclick={() => app.run('app.openUrl', { url: h.url })}>Wiki <Icon name="external" size={12} /></button>{/if}
                </li>
              {/each}
            </ul>
          </div>
        </div>
      {/if}

      <!-- AMS -->
      <div class="section-title"><h2>{t('Material im Drucker')}</h2><span class="muted small">{st.caps.ams ? t('Fach anklicken, um eine Spule aus dem Bestand zuzuordnen') : t('Platz anklicken und die eingelegte Spule wählen, dann bucht jeder Druck von ihr ab')}</span></div>
      {#if st.ams.length === 0 && st.external.length === 0}
        <p class="muted">{online ? t('Der Drucker meldet kein AMS.') : t('Sobald der Drucker verbunden ist, erscheinen hier die Fächer.')}</p>
      {/if}
      <div class="units">
        {#each st.ams as a (a.id)}
          <div class="unit panel">
            <div class="uhead">
              <strong>{a.name}</strong>
              <span class="grow"></span>
              <span class="env" class:bad={humidityBad(a)} title={t('Luftfeuchte')}><Icon name="drop" size={14} /> {humidityText(a)}</span>
              {#if a.temp != null}<span class="env" title={t('Temperatur')}><Icon name="temp" size={14} /> {num(a.temp, 1)}°</span>{/if}
              {#if a.dryRemainingMin}<span class="env dry"><Icon name="flame" size={14} /> {t('trocknet, {d}', { d: duration(a.dryRemainingMin * 60) })}</span>{/if}
            </div>
            <div class="trays" style:--n={Math.max(a.trays.length, 1)}>
              {#each a.trays as tr (tr.slot)}
                {@const sp = tr.spoolId ? app.spoolsById.get(tr.spoolId) : null}
                <button class="tray" class:active={tr.active} onclick={() => (assign = tr)} title={slotName(tr.slot)}>
                  <span class="tn num">{tr.trayId + 1}</span>
                  <SpoolGraphic colors={tr.empty ? ['#555'] : sp ? sp.colors : tr.colors} pct={tr.empty ? 0 : sp ? pct(sp) : tr.remain >= 0 ? tr.remain / 100 : 0.8} size={78} empty={tr.empty} unknown={!tr.empty && !tr.type} active={tr.active} variant={sp?.variant ?? tr.subBrand} />
                  {#if tr.empty}
                    <span class="faint small">{t('leer')}</span>
                  {:else}
                    <strong class="small">{tr.type}</strong>
                    <span class="muted small ellipsis">{sp ? `#${sp.number} ${t(sp.colorName)}` : tr.subBrand || t('nicht zugeordnet')}</span>
                    <span class="faint small num">{sp ? grams(sp.remaining) : tr.remain >= 0 ? `${tr.remain} %` : ''}</span>
                    {#if tr.k && tr.k > 0}
                      {@const sk = savedK(sp, st.id, nozzleOf(st, tr.extruder), tr.extruder)}
                      <span class="kv-k num" class:diff={sk && Math.abs(sk.k - tr.k) > 0.0005} title={sk && Math.abs(sk.k - tr.k) > 0.0005 ? t('An der Spule gespeichert: K {k}', { k: sk.k.toFixed(3) }) : tr.caliIdx != null && tr.caliIdx >= 0 ? t('Kalibrierprofil {n}', { n: tr.caliIdx }) : t('Standardwert des Druckers')}>K {tr.k.toFixed(3)}</span>
                    {/if}
                  {/if}
                </button>
              {/each}
            </div>
          </div>
        {/each}
        {#if st.external.length}
          <div class="unit panel ext">
            <div class="uhead"><strong>{st.caps.ams ? t('Externe Spule') : st.external.length > 1 ? t('Eingelegte Spulen') : t('Eingelegte Spule')}</strong></div>
            <div class="trays" style:--n={st.caps.ams ? st.external.length : Math.max(5, st.external.length)}>
              {#each st.external as tr (tr.slot)}
                {@const sp = tr.spoolId ? app.spoolsById.get(tr.spoolId) : null}
                <button class="tray" class:active={tr.active} onclick={() => (assign = tr)} title={slotName(tr.slot)}>
                  {#if tr.manual && st.external.length > 1}<span class="tn num">{tr.trayId + 1}</span>{/if}
                  <SpoolGraphic colors={tr.empty ? ['#555'] : sp ? sp.colors : tr.colors} pct={tr.empty ? 0 : sp ? pct(sp) : 0.8} size={78} empty={tr.empty} active={tr.active} />
                  {#if tr.empty}<span class="faint small">{tr.manual ? t('Spule wählen') : t('leer')}</span>{:else}<strong class="small">{tr.type}</strong><span class="muted small ellipsis">{sp ? `#${sp.number} ${t(sp.colorName)}` : t('nicht zugeordnet')}</span>{#if tr.manual && sp}<span class="faint small num">{grams(sp.remaining)}</span>{/if}{/if}
                </button>
              {/each}
            </div>
          </div>
        {/if}
      </div>

      <div class="lower">
        <!-- Kamera -->
        <div class="panel cam">
          <div class="uhead">
            <strong>{t('Kamera')}</strong>
            {#if st.recording}
              <span class="rec" title={st.recordingManual ? t('Von Hand gestartet') : t('Nimmt den Druck auf')}><span class="rdot"></span>{t('Aufnahme')} <span class="num">{clock(recFor)}</span></span>
            {/if}
            <span class="grow"></span>
            <button class="btn icon sm ghost" title={t('Foto speichern (Bilder\\Materialmanager)')} disabled={!online || !st.cameraEnabled || photoBusy} onclick={photo}><Icon name="image" size={15} /></button>
            <button class="btn sm" class:recon={st.recording} title={st.recording ? t('Aufnahme beenden und speichern') : t('Video aufnehmen, bis du es beendest')} disabled={!online || !st.cameraEnabled || recBusy} onclick={toggleRec}>
              <Icon name={st.recording ? 'stop' : 'rec'} size={14} /> {st.recording ? t('Aufnahme beenden') : t('Aufnehmen')}
            </button>
            <button class="btn sm" disabled={!online || !st.cameraEnabled} onclick={toggleCam}><Icon name={camOn ? 'stop' : 'camera'} size={15} /> {camOn ? t('Stoppen') : t('Live ansehen')}</button>
          </div>
          <!-- Schwarze Fläche: Schrift immer in den dunklen Farben -->
          <div class="view" data-theme="dark" class:recording={st.recording}>
            {#if camOn && frame}<img src={frame} alt={t('Kamerabild')} />
            {:else if camOn}<span class="muted small">{t('Verbinde mit der Kamera …')}</span>
            {:else if camError}<span class="muted small err">{camError}</span>
            {:else}<span class="faint small">{!st.cameraEnabled ? (bambu || cfg.camera === 'off' ? t('Kamera in den Druckereinstellungen ausgeschaltet') : t('Der Drucker nennt keine Kamera. Unter „Verbindung“ lässt sich eine eigene Adresse eintragen.')) : st.recording ? t('Die Aufnahme läuft im Hintergrund. „Live ansehen“ zeigt das Bild dazu.') : t('Kamera ist aus')}</span>{/if}
          </div>
        </div>

        <!-- Speicher -->
        <div class="panel store">
          <div class="uhead">
            <strong>{t('Speicher des Druckers')}</strong>
            <span class="grow"></span>
            {#if storage && storagePath !== '/'}<button class="btn sm ghost" onclick={() => loadStorage(storagePath.split('/').slice(0, -1).join('/') || '/')}><Icon name="left" size={14} /> {storagePath}</button>{/if}
            <button class="btn sm" disabled={!online || storageBusy} onclick={() => loadStorage()}><Icon name="refresh" size={15} /> {storage ? t('Aktualisieren') : t('Anzeigen')}</button>
          </div>
          {#if storage}
            <ul class="rfiles">
              {#each storage as f (f.path)}
                <li>
                  <Icon name={f.isDir ? 'folder' : 'file'} size={16} />
                  {#if f.isDir}
                    <button class="lnk grow ellipsis" onclick={() => loadStorage(f.path)}>{f.name}</button>
                  {:else}
                    <span class="grow ellipsis" title={f.name}>{f.name}</span>
                    <span class="faint small num">{bytes(f.size)}</span>
                    <span class="faint small">{date(f.modified)}</span>
                    {#if /\.(3mf|b?gcode)$/i.test(f.name)}<button class="btn icon sm ghost" title={t('In die Warteschlange laden')} disabled={downloading.includes(f.path)} onclick={() => downloadRemote(f)}><Icon name="download" size={15} /></button>{/if}
                    {#if st.caps.control}<button class="btn icon sm ghost" title={t('Vom Drucker löschen')} onclick={() => deleteRemote(f)}><Icon name="trash" size={15} /></button>{/if}
                  {/if}
                </li>
              {:else}
                <li class="muted small">{t('Leer')}</li>
              {/each}
            </ul>
          {:else}
            <p class="faint small pad">{bambu ? t('Dateien auf SD-Karte oder internem Speicher, per FTPS.') : t('Dateien, die auf dem Drucker liegen.')}</p>
          {/if}
        </div>
      </div>

      <MaintPanel printerId={cfg.id} />

      <p class="foot faint small">
        {cfg.model}, {cfg.host}{st.firmware ? ', ' + t('Firmware {v}', { v: st.firmware }) : ''}{st.wifi ? ', ' + t('WLAN {v}', { v: st.wifi }) : ''}
        <button class="lnk small" onclick={() => (check = cfg)}>{t('Drucker testen')}</button>
      </p>
    {/if}
  </div>
</section>

{#if setup}<PrinterSetup config={setup.config} onclose={() => (setup = null)} />{/if}
{#if assign && id}<TrayAssign printerId={id} tray={assign} onclose={() => (assign = null)} />{/if}
{#if check}<PrinterCheck config={check} onclose={() => (check = null)} />{/if}
{#if skipOpen && id}<SkipObjects printerId={id} onclose={() => (skipOpen = false)} />{/if}

<style>
  .ro {
    display: flex;
    align-items: center;
    gap: 10px;
    max-width: 560px;
    margin-top: 14px;
    padding: 9px 12px;
    border-radius: 10px;
    background: var(--raised);
    color: var(--muted);
  }
  .dot {
    width: 7px;
    height: 7px;
    border-radius: 50%;
    background: var(--faint);
  }
  .dot.online {
    background: var(--ok);
  }
  .dot.error {
    background: var(--bad);
  }
  .dot.connecting {
    background: var(--warn);
  }
  .logdot {
    width: 7px;
    height: 7px;
    border-radius: 50%;
    background: var(--bad);
  }
  .intro {
    display: grid;
    grid-template-columns: 1fr 260px;
    gap: 30px;
    padding: 30px 34px;
    align-items: center;
    max-width: 980px;
  }
  .intro .txt {
    display: flex;
    flex-direction: column;
    gap: 12px;
    align-items: flex-start;
  }
  .intro p {
    margin: 0;
    max-width: 60ch;
  }
  .intro h2 {
    font-size: 24px;
  }
  .art {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    gap: 12px;
    justify-items: center;
  }
  .conn {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 14px 16px;
    margin-bottom: 16px;
    color: var(--warn);
  }
  .conn.err {
    color: var(--bad);
  }
  .conn strong {
    color: var(--text);
  }
  .status {
    display: grid;
    grid-template-columns: 1fr 300px;
    gap: 14px;
    margin-bottom: 26px;
  }
  .hero {
    display: flex;
    gap: 28px;
    padding: 22px 26px;
    align-items: center;
  }
  .ring {
    position: relative;
    width: 200px;
    height: 200px;
    flex: none;
  }
  .prog {
    transition: stroke-dashoffset 0.8s var(--ease);
  }
  .inner {
    position: absolute;
    inset: 22px;
    border-radius: 50%;
    overflow: hidden;
    display: grid;
    place-items: center;
    background: var(--bg-2);
    color: var(--faint);
  }
  .inner img {
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  .info {
    display: flex;
    flex-direction: column;
    gap: 6px;
    min-width: 0;
  }
  .stage {
    align-self: flex-start;
    font-size: 12.5px;
    font-weight: 650;
    color: var(--muted);
  }
  .stage.run {
    color: var(--accent-text);
  }
  .stage.pause {
    color: var(--warn);
  }
  .stage.fail {
    color: var(--bad);
  }
  .file {
    font-size: 22px;
    word-break: break-word;
  }
  .pct {
    font-size: 54px;
    line-height: 1;
    margin: 4px 0 6px;
  }
  .pct small {
    font-size: 24px;
    color: var(--muted);
    margin-left: 2px;
  }
  .ctrl {
    display: flex;
    gap: 8px;
    margin-top: 12px;
    flex-wrap: wrap;
    align-items: center;
  }
  .speed button {
    padding: 0 8px;
  }
  .temps {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 10px;
    align-content: start;
  }
  .t {
    display: grid;
    grid-template-columns: auto 1fr;
    grid-template-rows: auto auto;
    gap: 2px 10px;
    padding: 12px 14px;
    align-items: center;
    color: var(--muted);
    text-align: left;
  }
  .t strong {
    grid-column: 1 / -1;
    font-family: var(--font-display);
    font-size: 26px;
    color: var(--text);
    line-height: 1.1;
  }
  .t > span:last-child {
    grid-column: 1 / -1;
    min-height: 16px;
  }
  .light {
    cursor: pointer;
  }
  .tempo {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    color: var(--muted);
  }
  .tempo .input {
    width: 92px;
  }
  .own {
    white-space: pre-line;
    overflow-wrap: anywhere;
    max-height: 9em;
    overflow: auto;
  }
  .light.on {
    border-color: color-mix(in oklab, var(--accent) 50%, var(--line));
    color: var(--accent-text);
  }
  .hms {
    display: flex;
    gap: 12px;
    padding: 12px 16px;
    margin-bottom: 14px;
    color: var(--warn);
    border-left: 3px solid currentColor;
  }
  .hms.sev1,
  .hms.sev2 {
    color: var(--bad);
  }
  .hms.sev4 {
    color: var(--muted);
  }
  .hms strong {
    color: var(--text);
  }
  .hlist {
    list-style: none;
    margin: 8px 0 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .hlist li {
    display: flex;
    align-items: baseline;
    gap: 10px;
    color: var(--text);
  }
  .sv {
    flex: none;
    width: 118px;
    font-size: 12px;
    font-weight: 700;
    color: var(--warn);
  }
  .hlist .sev1 .sv,
  .hlist .sev2 .sv {
    color: var(--bad);
  }
  .hlist .sev4 .sv {
    color: var(--muted);
  }
  .ht {
    flex: 1;
    min-width: 0;
    line-height: 1.4;
  }
  .code {
    flex: none;
    font-size: 12px;
    color: var(--muted);
    background: var(--raised);
    border: 0;
    border-radius: 6px;
    padding: 2px 7px;
    cursor: copy;
  }
  .code:hover {
    color: var(--text);
  }
  .rec {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    margin-left: 10px;
    font-size: 12.5px;
    font-weight: 600;
    color: var(--bad);
  }
  .rdot {
    width: 8px;
    height: 8px;
    border-radius: 50%;
    background: var(--bad);
    animation: blink 1.4s ease-in-out infinite;
  }
  @keyframes blink {
    50% {
      opacity: 0.25;
    }
  }
  @media (prefers-reduced-motion: reduce) {
    .rdot {
      animation: none;
    }
  }
  .btn.recon {
    color: var(--bad);
    border-color: color-mix(in oklab, var(--bad) 45%, var(--line));
  }
  .view.recording {
    box-shadow: inset 0 0 0 2px color-mix(in oklab, var(--bad) 70%, transparent);
  }
  .units {
    display: flex;
    flex-wrap: wrap;
    gap: 14px;
    margin-bottom: 26px;
  }
  .unit {
    padding: 12px 14px 14px;
    flex: 1 1 auto;
  }
  .uhead {
    display: flex;
    align-items: center;
    gap: 12px;
    margin-bottom: 10px;
  }
  .env {
    display: inline-flex;
    align-items: center;
    gap: 4px;
    font-size: 12.5px;
    color: var(--muted);
  }
  .env.bad {
    color: var(--warn);
  }
  .env.dry {
    color: var(--accent-text);
  }
  .trays {
    display: grid;
    grid-template-columns: repeat(var(--n), minmax(96px, 1fr));
    gap: 8px;
  }
  .kv-k {
    font-size: 11px;
    color: var(--faint);
    letter-spacing: 0.02em;
  }
  .kv-k.diff {
    color: var(--warn);
  }
  .ctrl .count {
    margin-left: 4px;
    font-size: 11px;
    padding: 0 6px;
    border-radius: 9px;
    background: var(--bad);
    color: #fff;
  }
  .tray {
    position: relative;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 3px;
    padding: 10px 6px 8px;
    border-radius: var(--r-md);
    border: 1px solid var(--line);
    background: var(--bg-2);
    cursor: pointer;
    min-width: 0;
  }
  .tray:hover {
    border-color: var(--line-2);
  }
  .tray.active {
    border-color: var(--accent);
  }
  .tray > :global(svg) {
    margin-bottom: 4px;
  }
  .tray span,
  .tray strong {
    max-width: 100%;
  }
  .tn {
    position: absolute;
    top: 6px;
    left: 8px;
    font-size: 11px;
    color: var(--faint);
    font-weight: 700;
  }
  .lower {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 14px;
  }
  .cam,
  .store {
    padding: 12px 14px;
    min-width: 0;
  }
  .view {
    aspect-ratio: 16 / 9;
    border-radius: var(--r-sm);
    background: #0b0d10;
    display: grid;
    place-items: center;
    overflow: hidden;
    text-align: center;
    padding: 0;
  }
  .view img {
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  .err {
    color: var(--warn);
    padding: 16px;
  }
  .rfiles {
    list-style: none;
    margin: 0;
    padding: 0;
    max-height: 300px;
    overflow: auto;
  }
  .rfiles li {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 6px 2px;
    border-bottom: 1px solid var(--line);
    min-width: 0;
  }
  .lnk {
    border: 0;
    background: none;
    color: var(--accent-text);
    cursor: pointer;
    text-align: left;
    padding: 0;
  }
  .pad {
    padding: 6px 0;
  }
  .foot {
    margin-top: 18px;
    display: flex;
    gap: 14px;
    align-items: center;
  }
</style>
