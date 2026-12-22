<script lang="ts">
  import PageTabs from '../lib/components/PageTabs.svelte'
  import { onDestroy } from 'svelte'
  import { app, slotName } from '../lib/state.svelte'
  import { call, on } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import PrinterSetup from '../dialogs/PrinterSetup.svelte'
  import TrayAssign from '../dialogs/TrayAssign.svelte'
  import SkipObjects from '../dialogs/SkipObjects.svelte'
  import { nozzleOf, savedK } from '../lib/insights'
  import MaintPanel from '../lib/components/MaintPanel.svelte'
  import type { PrinterConfig, RemoteFile, TrayState } from '../lib/types'
  import { stageLabel, duration, eta, num, bytes, date, grams, pct } from '../lib/util'

  let setup = $state<{ config: PrinterConfig | null } | null>(null)
  let assign = $state<TrayState | null>(null)
  let skipOpen = $state(false)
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
  onDestroy(() => {
    offFrame()
    offErr()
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
    if (lastId !== id) storage = null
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
    const ok = await app.confirm('Druck abbrechen?', 'Der laufende Druck wird beendet und lässt sich nicht fortsetzen.', 'Druck abbrechen', true)
    if (ok) cmd('stop')
  }

  async function loadStorage(path = storagePath) {
    if (!id) return
    storageBusy = true
    try {
      storage = await call<RemoteFile[]>('printer.files', { id, path })
      storagePath = path
    } catch (e) {
      app.error(e)
    } finally {
      storageBusy = false
    }
  }

  async function downloadRemote(f: RemoteFile) {
    const p = await app.run<string>('printer.fileDownload', { id, path: f.path }, 'In die Warteschlange geladen')
    if (p) app.filesVersion++
  }

  async function deleteRemote(f: RemoteFile) {
    const ok = await app.confirm('Vom Drucker löschen?', `„${f.name}“ wird vom Speicher des Druckers gelöscht.`, 'Löschen', true)
    if (ok && (await app.run('printer.fileDelete', { id, path: f.path }, 'Gelöscht')) !== undefined) loadStorage()
  }

  function humidityText(a: { humidity: number | null; humidityLevel: number | null }) {
    if (a.humidity != null) return `${a.humidity} %`
    if (a.humidityLevel != null) return ['', 'sehr trocken', 'trocken', 'mittel', 'feucht', 'nass'][a.humidityLevel] ?? `Stufe ${a.humidityLevel}`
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
      if (st.recording) await app.run('record.stop', { id }, 'Aufnahme gespeichert')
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
      if (file) app.toast('Foto gespeichert', 'ok', { label: 'Anzeigen', run: () => app.run('files.reveal', { path: file }) })
    } finally {
      photoBusy = false
    }
  }

  // Fehlermeldungen: Schwere aus dem Code (1 schwer … 4 Hinweis)
  const SEV: Record<string, number> = { fatal: 1, serious: 2, common: 3, info: 4 }
  const sevName = ['', 'Schwerer Fehler', 'Fehler', 'Warnung', 'Hinweis']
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
  const speedNames = ['', 'Leise', 'Standard', 'Sport', 'Turbo']
</script>

<section class="page">
  <header class="page-head">
    <PageTabs group="printer" />
    <span class="grow"></span>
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
      <button class="btn" onclick={() => (setup = { config: cfg })}><Icon name="settings" size={16} /> Verbindung</button>
    {/if}
    <button class="btn" class:primary={!cfg} onclick={() => (setup = { config: null })}><Icon name="plus" size={16} /> Drucker verbinden</button>
  </header>

  <div class="page-body">
    {#if !cfg}
      <div class="intro panel">
        <div class="txt">
          <h2>Dein Drucker, ohne Cloud</h2>
          <p>Verbunden zeigt der Materialmanager live, was der Drucker macht, welche Spulen im AMS stecken, wie feucht es dort ist, und bucht den Verbrauch nach jedem Druck automatisch ab. Alles läuft direkt im Heimnetz, ohne Bambu-Konto.</p>
          <p class="muted">Dafür braucht der Drucker den LAN-Modus mit eingeschaltetem Entwicklermodus. Ohne Verbindung funktionieren Spulen, Dateien und Warteschlange trotzdem.</p>
          <button class="btn primary" onclick={() => (setup = { config: null })}><Icon name="plus" size={16} /> Drucker verbinden</button>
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
            <strong>{st.link === 'connecting' ? `Verbinde mit ${cfg.name} …` : st.link === 'error' ? `Keine Verbindung zu ${cfg.name}` : `${cfg.name} ist nicht verbunden`}</strong>
            <div class="muted small">{st.linkError ?? (st.link === 'off' ? 'Die Verbindung ist ausgeschaltet oder es fehlen Zugangsdaten.' : `${cfg.host}, wird automatisch erneut versucht.`)}</div>
          </div>
          <button class="btn" onclick={() => (setup = { config: cfg })}>Einstellungen prüfen</button>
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
            <span class="stage" class:run={st.stage === 'RUNNING'} class:pause={st.stage === 'PAUSE'} class:fail={st.stage === 'FAILED'}>{online ? stageLabel(st.stage) : 'Offline'}</span>
            <h2 class="file">{st.file || (online ? 'Kein Druck' : cfg.name)}</h2>
            {#if busy}
              <div class="pct display-num">{st.percent}<small>%</small></div>
              <dl class="kv">
                <dt>Restzeit</dt><dd class="num">{duration(st.remainingMin * 60)}, fertig um {eta(st.remainingMin)}</dd>
                <dt>Schicht</dt><dd class="num">{st.layer} von {st.totalLayers}</dd>
                {#if job}<dt>Filament</dt><dd class="num">{grams(job.filaments.reduce((a, f) => a + f.grams, 0), 1)}</dd>{/if}
              </dl>
              <div class="ctrl">
                {#if st.stage === 'PAUSE'}
                  <button class="btn primary" onclick={() => cmd('resume')}><Icon name="play" size={16} /> Fortsetzen</button>
                {:else}
                  <button class="btn" onclick={() => cmd('pause')}><Icon name="pause" size={16} /> Pause</button>
                {/if}
                <button class="btn danger" onclick={stop}><Icon name="stop" size={16} /> Abbrechen</button>
                <button class="btn" title="Ein misslungenes Teil auslassen, der Rest druckt weiter" onclick={() => (skipOpen = true)}><Icon name="skip" size={16} /> Objekte{#if st.skippedObjects?.length}<span class="count">{st.skippedObjects.length}</span>{/if}</button>
                <div class="seg speed" title="Geschwindigkeit">
                  {#each [1, 2, 3, 4] as l}<button class:on={st.speedLevel === l} onclick={() => cmd('speed', { level: l })}>{speedNames[l]}</button>{/each}
                </div>
              </div>
            {:else if online}
              <p class="muted">Bereit für den nächsten Druck. Starte ihn aus der Warteschlange oder unter „Dateien“.</p>
              <div class="ctrl"><button class="btn" onclick={() => app.go('queue')}><Icon name="queue" size={16} /> Zur Warteschlange</button></div>
            {/if}
          </div>
        </div>

        <!-- Temperaturen -->
        <div class="temps">
          {#if st.nozzles.length > 1}
            {#each st.nozzles as n}
              <div class="t panel"><Icon name="nozzle" size={18} /><span class="muted small">Düse {n.id + 1}</span><strong class="num">{num(n.temp)}°</strong><span class="faint small num">{n.target ? `→ ${num(n.target)}°` : ''}</span></div>
            {/each}
          {:else}
            <div class="t panel"><Icon name="nozzle" size={18} /><span class="muted small">Düse</span><strong class="num">{num(st.nozzle)}°</strong><span class="faint small num">{st.nozzleTarget ? `→ ${num(st.nozzleTarget)}°` : ''}</span></div>
          {/if}
          <div class="t panel"><Icon name="bed" size={18} /><span class="muted small">Druckbett</span><strong class="num">{num(st.bed)}°</strong><span class="faint small num">{st.bedTarget ? `→ ${num(st.bedTarget)}°` : ''}</span></div>
          {#if st.chamber != null}<div class="t panel"><Icon name="temp" size={18} /><span class="muted small">Bauraum</span><strong class="num">{num(st.chamber)}°</strong><span></span></div>{/if}
          <button class="t panel light" class:on={st.light} disabled={!online} onclick={() => cmd('light', { on: !st.light })}>
            <Icon name="light" size={18} /><span class="muted small">Licht</span><strong>{st.light ? 'An' : 'Aus'}</strong><span></span>
          </button>
        </div>
      </div>

      {#if st.printErrorCode && st.stage === 'FAILED'}
        <div class="hms panel sev1">
          <Icon name="alert" size={18} />
          <div class="grow">
            <strong>{st.printErrorText || 'Der Druck wurde mit einem Fehler beendet'}</strong>
            <div class="muted small num">Fehlercode {st.printErrorCode}</div>
          </div>
        </div>
      {/if}
      {#if hmsSorted.length}
        <div class="hms panel sev{hmsWorst}">
          <Icon name={hmsWorst >= 4 ? 'info' : 'alert'} size={18} />
          <div class="grow">
            <strong>Der Drucker meldet {hmsSorted.length === 1 ? 'etwas' : `${hmsSorted.length} Dinge`}</strong>
            <ul class="hlist">
              {#each hmsSorted as h}
                <li class="sev{rank(h.severity)}">
                  <span class="sv">{sevName[rank(h.severity)]}</span>
                  <span class="ht">{h.text || 'Für diesen Code gibt es noch keinen Text. Die Beschreibung steht im Wiki von Bambu Lab.'}</span>
                  <button class="code num" title="Code kopieren" onclick={() => copyCode(h.code)}>{copied === h.code ? 'kopiert' : h.code}</button>
                  <button class="btn ghost sm" onclick={() => app.run('app.openUrl', { url: h.url })}>Wiki <Icon name="external" size={12} /></button>
                </li>
              {/each}
            </ul>
          </div>
        </div>
      {/if}

      <!-- AMS -->
      <div class="section-title"><h2>Material im Drucker</h2><span class="muted small">Fach anklicken, um eine Spule aus dem Bestand zuzuordnen</span></div>
      {#if st.ams.length === 0 && st.external.length === 0}
        <p class="muted">{online ? 'Der Drucker meldet kein AMS.' : 'Sobald der Drucker verbunden ist, erscheinen hier die Fächer.'}</p>
      {/if}
      <div class="units">
        {#each st.ams as a (a.id)}
          <div class="unit panel">
            <div class="uhead">
              <strong>{a.name}</strong>
              <span class="grow"></span>
              <span class="env" class:bad={humidityBad(a)} title="Luftfeuchte"><Icon name="drop" size={14} /> {humidityText(a)}</span>
              {#if a.temp != null}<span class="env" title="Temperatur"><Icon name="temp" size={14} /> {num(a.temp, 1)}°</span>{/if}
              {#if a.dryRemainingMin}<span class="env dry"><Icon name="flame" size={14} /> trocknet, {duration(a.dryRemainingMin * 60)}</span>{/if}
            </div>
            <div class="trays" style:--n={Math.max(a.trays.length, 1)}>
              {#each a.trays as t (t.slot)}
                {@const sp = t.spoolId ? app.spoolsById.get(t.spoolId) : null}
                <button class="tray" class:active={t.active} onclick={() => (assign = t)} title={slotName(t.slot)}>
                  <span class="tn num">{t.trayId + 1}</span>
                  <SpoolGraphic colors={t.empty ? ['#555'] : sp ? sp.colors : t.colors} pct={t.empty ? 0 : sp ? pct(sp) : t.remain >= 0 ? t.remain / 100 : 0.8} size={78} empty={t.empty} unknown={!t.empty && !t.type} active={t.active} variant={sp?.variant ?? t.subBrand} />
                  {#if t.empty}
                    <span class="faint small">leer</span>
                  {:else}
                    <strong class="small">{t.type}</strong>
                    <span class="muted small ellipsis">{sp ? `#${sp.number} ${sp.colorName}` : t.subBrand || 'nicht zugeordnet'}</span>
                    <span class="faint small num">{sp ? grams(sp.remaining) : t.remain >= 0 ? `${t.remain} %` : ''}</span>
                    {#if t.k && t.k > 0}
                      {@const sk = savedK(sp, st.id, nozzleOf(st))}
                      <span class="kv-k num" class:diff={sk && Math.abs(sk.k - t.k) > 0.0005} title={sk && Math.abs(sk.k - t.k) > 0.0005 ? `An der Spule gespeichert: K ${sk.k.toFixed(3)}` : t.caliIdx != null && t.caliIdx >= 0 ? `Kalibrierprofil ${t.caliIdx}` : 'Standardwert des Druckers'}>K {t.k.toFixed(3)}</span>
                    {/if}
                  {/if}
                </button>
              {/each}
            </div>
          </div>
        {/each}
        {#if st.external.length}
          <div class="unit panel ext">
            <div class="uhead"><strong>Externe Spule</strong></div>
            <div class="trays" style:--n={st.external.length}>
              {#each st.external as t (t.slot)}
                {@const sp = t.spoolId ? app.spoolsById.get(t.spoolId) : null}
                <button class="tray" class:active={t.active} onclick={() => (assign = t)}>
                  <SpoolGraphic colors={t.empty ? ['#555'] : sp ? sp.colors : t.colors} pct={t.empty ? 0 : sp ? pct(sp) : 0.8} size={78} empty={t.empty} active={t.active} />
                  {#if t.empty}<span class="faint small">leer</span>{:else}<strong class="small">{t.type}</strong><span class="muted small ellipsis">{sp ? `#${sp.number} ${sp.colorName}` : 'nicht zugeordnet'}</span>{/if}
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
            <strong>Kamera</strong>
            {#if st.recording}
              <span class="rec" title={st.recordingManual ? 'Von Hand gestartet' : 'Nimmt den Druck auf'}><span class="rdot"></span>Aufnahme <span class="num">{clock(recFor)}</span></span>
            {/if}
            <span class="grow"></span>
            <button class="btn icon sm ghost" title="Foto speichern (Bilder\Materialmanager)" disabled={!online || !st.cameraEnabled || photoBusy} onclick={photo}><Icon name="image" size={15} /></button>
            <button class="btn sm" class:recon={st.recording} title={st.recording ? 'Aufnahme beenden und speichern' : 'Video aufnehmen, bis du es beendest'} disabled={!online || !st.cameraEnabled || recBusy} onclick={toggleRec}>
              <Icon name={st.recording ? 'stop' : 'rec'} size={14} /> {st.recording ? 'Aufnahme beenden' : 'Aufnehmen'}
            </button>
            <button class="btn sm" disabled={!online || !st.cameraEnabled} onclick={toggleCam}><Icon name={camOn ? 'stop' : 'camera'} size={15} /> {camOn ? 'Stoppen' : 'Live ansehen'}</button>
          </div>
          <div class="view" class:recording={st.recording}>
            {#if camOn && frame}<img src={frame} alt="Kamerabild" />
            {:else if camOn}<span class="muted small">Verbinde mit der Kamera …</span>
            {:else if camError}<span class="muted small err">{camError}</span>
            {:else}<span class="faint small">{!st.cameraEnabled ? 'Kamera in den Druckereinstellungen ausgeschaltet' : st.recording ? 'Die Aufnahme läuft im Hintergrund. „Live ansehen“ zeigt das Bild dazu.' : 'Kamera ist aus'}</span>{/if}
          </div>
        </div>

        <!-- Speicher -->
        <div class="panel store">
          <div class="uhead">
            <strong>Speicher des Druckers</strong>
            <span class="grow"></span>
            {#if storage && storagePath !== '/'}<button class="btn sm ghost" onclick={() => loadStorage(storagePath.split('/').slice(0, -1).join('/') || '/')}><Icon name="left" size={14} /> {storagePath}</button>{/if}
            <button class="btn sm" disabled={!online || storageBusy} onclick={() => loadStorage()}><Icon name="refresh" size={15} /> {storage ? 'Aktualisieren' : 'Anzeigen'}</button>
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
                    {#if /\.3mf$/i.test(f.name)}<button class="btn icon sm ghost" title="In die Warteschlange laden" onclick={() => downloadRemote(f)}><Icon name="download" size={15} /></button>{/if}
                    <button class="btn icon sm ghost" title="Vom Drucker löschen" onclick={() => deleteRemote(f)}><Icon name="trash" size={15} /></button>
                  {/if}
                </li>
              {:else}
                <li class="muted small">Leer</li>
              {/each}
            </ul>
          {:else}
            <p class="faint small pad">Dateien auf SD-Karte oder internem Speicher, per FTPS.</p>
          {/if}
        </div>
      </div>

      <MaintPanel printerId={cfg.id} />

      <p class="foot faint small">
        {cfg.model}, {cfg.host}{st.firmware ? `, Firmware ${st.firmware}` : ''}{st.wifi ? `, WLAN ${st.wifi}` : ''}
        <button class="lnk small" onclick={async () => { const raw = await app.run<string>('printer.raw', { id }); if (raw) await app.run('data.saveText', { title: 'Rohdaten speichern', filter: 'JSON|*.json', name: 'drucker-status.json', content: raw }) }}>Rohdaten speichern</button>
      </p>
    {/if}
  </div>
</section>

{#if setup}<PrinterSetup config={setup.config} onclose={() => (setup = null)} />{/if}
{#if assign && id}<TrayAssign printerId={id} tray={assign} onclose={() => (assign = null)} />{/if}
{#if skipOpen && id}<SkipObjects printerId={id} onclose={() => (skipOpen = false)} />{/if}

<style>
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
    color: var(--accent);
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
  .light.on {
    border-color: color-mix(in oklab, var(--accent) 50%, var(--line));
    color: var(--accent);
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
    color: var(--accent);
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
    color: var(--accent);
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
