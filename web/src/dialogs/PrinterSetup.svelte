<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import type { FoundPrinter, PrinterConfig, PrinterKind } from '../lib/types'
  import { KINDS, MODELS, OTHER, kindOfModel, modelOfSerial } from '../lib/printers'
  import { t } from '../lib/i18n.svelte'

  let { config, onclose }: { config: PrinterConfig | null; onclose: () => void } = $props()

  const isNew = !config
  let p = $state<PrinterConfig>(
    config ? { ...config } : { id: Math.random().toString(16).slice(2, 14), name: 'H3C', model: 'H3C', kind: 'bambu', host: '', serial: '', accessCode: '', user: '', camera: 'auto', cameraUrl: '', slots: 0, enabled: true, readOnly: false },
  )
  const kind = $derived<PrinterKind>(p.kind ?? 'bambu')
  const bambu = $derived(kind === 'bambu')
  let testing = $state(false)
  let test = $state<{ mqtt: string; ftp: string; firmware: string | null } | null>(null)
  let showCode = $state(false)

  // ---- Bambu-Drucker melden sich im Heimnetz von selbst
  let searching = $state(false)
  let found = $state<FoundPrinter[] | null>(null)
  async function search() {
    searching = true
    found = null
    try {
      found = await call<FoundPrinter[]>('printers.find')
      // Der einzige neue: gleich übernehmen
      const fresh = found.filter((f) => !takenBy(f))
      if (bambu && fresh.length === 1 && !p.host.trim() && !p.serial.trim()) take(fresh[0])
    } catch (e) {
      app.error(e)
    } finally {
      searching = false
    }
  }
  const takenBy = (f: FoundPrinter) => app.data.printers.find((x) => x.id !== p.id && x.serial.toUpperCase() === f.serial)
  // Dieselbe Nummer unter zwei Adressen: eine davon kann sich nur als dieser Drucker ausgeben
  const twice = $derived(!!found?.some((f) => found!.some((x) => x.serial === f.serial && x.ip !== f.ip)))
  function take(f: FoundPrinter) {
    // Der Zugangscode gehört zu einem Drucker: nie an einen anderen schicken, auch nicht an einen, der sich nur als er ausgeben könnte
    if ((p.serial.trim() && p.serial.trim().toUpperCase() !== f.serial) || found?.some((x) => x.serial === f.serial && x.ip !== f.ip)) p.accessCode = ''
    test = null
    p.host = f.ip
    p.serial = f.serial
    serialTyped()
    if (f.name && (!p.name.trim() || p.name === p.model || p.name === t('Mein Drucker'))) p.name = f.name
  }

  const known = $derived(kindOfModel(p.model) != null)
  // Der Name folgt dem Modell, bis man ihn selbst ändert
  function setModel(m: string) {
    if (!p.name.trim() || p.name === p.model || p.name === t('Mein Drucker')) p.name = OTHER.some((o) => o.model === m) ? t('Mein Drucker') : m
    p.model = m
  }
  function pickModel(m: string) {
    setModel(m)
    const k = kindOfModel(m)
    if (k && k !== kind) setKind(k)
  }
  function setKind(k: PrinterKind) {
    p.kind = k
    test = null
    if (k !== 'bambu') p.readOnly = false
    // Zugangscode, Passwort und Schlüssel haben nichts miteinander zu tun: nie an ein anderes System schicken
    p.accessCode = ''
    if (!(k === 'bambu') && (p.camera === 'rtsp' || p.camera === 'jpeg')) p.camera = 'auto'
    // Ein Bambu-Modell spricht nur seine eigene Sprache und umgekehrt
    if ((k === 'bambu') !== (kindOfModel(p.model) === 'bambu')) setModel(OTHER.find((o) => o.kind === k)!.model)
  }
  // Die Seriennummer verrät das Modell; danach lässt es sich trotzdem von Hand ändern
  function serialTyped() {
    const m = modelOfSerial(p.serial)
    if (m && m !== p.model) setModel(m)
  }
  // Die Kanäle des Druckers unterscheiden Groß/klein: die Nummer so schicken, wie sie das Feld zeigt
  const clean = () => ({ ...$state.snapshot(p), host: p.host.trim(), serial: p.serial.trim().toUpperCase(), accessCode: p.accessCode.trim(), user: (p.user ?? '').trim(), cameraUrl: (p.cameraUrl ?? '').trim(), slots: Math.max(0, Math.min(16, Math.round(Number(p.slots) || 0))) })
  const cameraOk = $derived(p.camera !== 'url' || /^(https?|rtsps?):\/\/\S+$/i.test((p.cameraUrl ?? '').trim()))
  const valid = $derived(p.name.trim() && p.host.trim() && (!bambu || p.serial.trim()) && (kind === 'moonraker' || p.accessCode.trim()) && cameraOk)

  async function runTest() {
    testing = true
    test = null
    const asked = clean()
    const key = (c: PrinterConfig) => JSON.stringify([c.kind, c.host, c.serial, c.accessCode, c.user])
    try {
      const r = await call<NonNullable<typeof test>>('printers.test', asked)
      // Inzwischen eine andere Adresse gewählt: das Ergebnis gehört nicht zu ihr
      if (key(clean()) === key(asked)) test = r
    } catch (e) {
      app.error(e)
    } finally {
      testing = false
    }
  }

  async function save() {
    const r = await app.run('printers.save', clean(), isNew ? t('Drucker hinzugefügt') : t('Gespeichert'))
    if (r) {
      app.printerTab = p.id
      onclose()
    }
  }

  async function del() {
    const ok = await app.confirm(t('Drucker entfernen?'), t('{name} wird aus dem Materialmanager entfernt. Druckverlauf und Spulen bleiben erhalten.', { name: p.name }), t('Entfernen'), true)
    if (!ok) return
    await app.run('printers.delete', { id: p.id }, t('Drucker entfernt'))
    app.printerTab = null
    onclose()
  }
</script>

<Modal title={isNew ? t('Drucker verbinden') : t('{name} bearbeiten', { name: p.name })} width={760} {onclose}>
  <div class="cols">
    <form id="printer-form" class="form" onsubmit={(e) => { e.preventDefault(); save() }}>
      <div class="grid2">
        <label class="field">
          <span>{t('Modell')}</span>
          <select class="input" value={p.model} onchange={(e) => pickModel(e.currentTarget.value)}>
            {#if !known}<option value={p.model}>{p.model}</option>{/if}
            {#each MODELS as b}<optgroup label={b.brand}>{#each b.models as m}<option value={m}>{m}</option>{/each}</optgroup>{/each}
            <optgroup label={t('Nicht dabei?')}>{#each OTHER as o}<option value={o.model}>{o.kind === 'bambu' ? t('Anderer Drucker von Bambu Lab') : t(o.model)}</option>{/each}</optgroup>
          </select>
        </label>
        <label class="field"><span>{t('Name')}</span><input class="input" bind:value={p.name} /></label>
        <div class="field span2">
          <span id="mm-kind">{t('Verbindung über')}</span>
          <div class="seg kinds" role="group" aria-labelledby="mm-kind">
            {#each KINDS as k}<button type="button" class:on={kind === k.id} aria-pressed={kind === k.id} onclick={() => k.id !== kind && setKind(k.id)}>{k.label}</button>{/each}
          </div>
        </div>
        {#if bambu}
          <div class="field span2">
            <span id="mm-mode">{t('Was das Programm darf')}</span>
            <div class="modes" role="group" aria-labelledby="mm-mode">
              <button type="button" class:on={!p.readOnly} aria-pressed={!p.readOnly} onclick={() => (p.readOnly = false)}><strong>{t('Mitlesen und steuern')}</strong><small>{t('Drucke starten, anhalten, Licht, Fächer beschreiben. Braucht den Entwicklermodus.')}</small></button>
              <button type="button" class:on={p.readOnly} aria-pressed={!!p.readOnly} onclick={() => (p.readOnly = true)}><strong>{t('Nur mitlesen')}</strong><small>{t('Status, Fächer und Verbrauch. Bambu Handy und die Cloud laufen weiter.')}</small></button>
            </div>
          </div>
          <div class="field span2 find">
            <div class="frow">
              <button type="button" class="btn" disabled={searching} onclick={search}><Icon name="search" size={16} /> {searching ? t('Suche … (7 s)') : t('Im Netz suchen')}</button>
              <span class="muted small">{t('Findet IP-Adresse und Seriennummer von selbst.')}</span>
            </div>
            {#if found?.length}
              <ul class="hits">
                {#each found as f (f.serial + f.ip)}
                  {@const own = takenBy(f)}
                  {@const on = p.serial.trim().toUpperCase() === f.serial && p.host.trim() === f.ip}
                  <li>
                    <button type="button" class:on aria-pressed={on} disabled={!!own} onclick={() => take(f)}>
                      <Icon name={on ? 'check' : 'printer'} size={16} />
                      <span class="grow"><strong>{f.name || modelOfSerial(f.serial) || t('Drucker')}</strong> <span class="muted small num">{f.ip}, {f.serial}</span></span>
                      {#if own}<span class="faint small">{t('schon als „{name}“ dabei', { name: own.name })}</span>{/if}
                    </button>
                  </li>
                {/each}
              </ul>
              {#if twice}<small class="twice">{t('Achtung: Eine Seriennummer meldet sich unter zwei Adressen. Bitte mit der Adresse in den Netzwerkeinstellungen am Drucker vergleichen, bevor du den Zugangscode eingibst.')}</small>{/if}
            {:else if found}
              <small>{t('Keinen Drucker gefunden. Ist er eingeschaltet und im selben Netz (kein Gast-WLAN)? Fragt Windows nach der Firewall, private Netzwerke erlauben. Sonst die Angaben unten von Hand eintragen.')}</small>
            {/if}
          </div>
        {/if}
        <label class="field span2">
          <span>{bambu ? t('IP-Adresse') : t('Adresse')}</span>
          <input class="input num" bind:value={p.host} placeholder={bambu ? t('z. B. 192.168.1.50') : kind === 'octoprint' ? t('z. B. octopi.local oder 192.168.1.50:5000') : t('z. B. 192.168.1.50')} />
        </label>
        {#if bambu}
          <label class="field span2">
            <span>{t('Seriennummer')}</span>
            <input class="input num" bind:value={p.serial} oninput={serialTyped} placeholder={t('z. B. 0948BB540200427')} style="text-transform:uppercase" />
          </label>
        {:else if kind === 'prusalink'}
          <label class="field span2">
            <span>{t('Benutzer')}</span>
            <input class="input" bind:value={p.user} placeholder="maker" autocomplete="off" />
          </label>
        {/if}
        <label class="field span2">
          <span>{bambu ? t('Zugangscode (LAN)') : kind === 'prusalink' ? t('Passwort') : kind === 'moonraker' ? t('API-Schlüssel (nur falls verlangt)') : t('API-Schlüssel')}</span>
          <div class="input-group">
            <input class="input num" type={showCode ? 'text' : 'password'} bind:value={p.accessCode} autocomplete="off" />
            <button type="button" class="eye" onclick={() => (showCode = !showCode)} aria-label={t('Anzeigen')}><Icon name="eye" size={16} /></button>
          </div>
        </label>
        <label class="field">
          <span>{t('Kamera')}</span>
          <select class="input" bind:value={p.camera}>
            <option value="auto">{bambu ? t('Automatisch') : t('Vom Drucker gemeldete')}</option>
            {#if bambu}
              <option value="rtsp">RTSPS (X1, X2, H2, H3, P2S)</option>
              <option value="jpeg">JPEG (P1, A1, A2)</option>
            {/if}
            <option value="url">{t('Eigene Adresse')}</option>
            <option value="off">{t('Aus')}</option>
          </select>
        </label>
        {#if !bambu}
          <label class="field" title={t('Wie viele Spulen der Drucker gleichzeitig geladen hat, z. B. 5 bei einer MMU. Leer heißt: eine je Düse.')}>
            <span>{t('Spulenplätze')}</span>
            <input class="input num" type="number" min="0" max="16" placeholder={t('Automatisch')} value={p.slots || ''} oninput={(e) => (p.slots = Number(e.currentTarget.value) || 0)} />
          </label>
        {/if}
        {#if p.camera === 'url'}
          <label class="field span2">
            <span>{t('Adresse der Kamera')}</span>
            <input class="input num" bind:value={p.cameraUrl} placeholder="http://192.168.1.50/webcam/?action=stream" />
            <small>{t('MJPEG-Strom, einzelnes Bild oder rtsp://. Steht meist in der Weboberfläche des Druckers.')}</small>
          </label>
        {/if}
        <label class="check end" class:span2={!bambu}><input type="checkbox" bind:checked={p.enabled} /><span>{t('Verbindung aktiv')}</span></label>
      </div>

      <div class="test">
        <button type="button" class="btn" disabled={!valid || testing} onclick={runTest}>
          <Icon name="bolt" size={16} /> {testing ? t('Teste … (bis 15 s)') : t('Verbindung testen')}
        </button>
        {#if test}
          <ul class="results">
            <li class:ok={test.mqtt === 'ok'}><Icon name={test.mqtt === 'ok' ? 'check' : 'alert'} size={15} /> {bambu ? t('Status (MQTT): {v}', { v: test.mqtt === 'ok' ? t('verbunden') : test.mqtt }) : t('Verbindung: {v}', { v: test.mqtt === 'ok' ? t('verbunden') : test.mqtt })}</li>
            <li class:ok={test.ftp.startsWith('ok')}><Icon name={test.ftp.startsWith('ok') ? 'check' : 'alert'} size={15} /> {bambu ? t('Speicher (FTPS): {v}', { v: test.ftp.startsWith('ok') ? test.ftp.slice(4) : test.ftp }) : t('Speicher: {v}', { v: test.ftp.startsWith('ok') ? test.ftp.slice(4) : test.ftp })}</li>
            {#if test.firmware}<li class="ok"><Icon name="info" size={15} /> {t('Firmware {v}', { v: test.firmware })}</li>{/if}
          </ul>
        {/if}
      </div>
    </form>

    <div class="help">
      {#if kind === 'moonraker'}
        <h3>{t('Drucker mit Klipper')}</h3>
        <ol>
          <li>{@html t('Die Adresse ist dieselbe wie für <strong>Mainsail</strong> oder <strong>Fluidd</strong> im Browser. Den Anschluss (7125) ergänzt das Programm selbst.')}</li>
          <li>{t('Einen API-Schlüssel braucht es nur, wenn der Drucker Fremde abweist. Er steht dann in der Weboberfläche unter den Einstellungen.')}</li>
          <li>{t('Bei einigen Creality-Modellen (K1, Ender-3 V3) muss Moonraker erst freigeschaltet oder nachinstalliert werden.')}</li>
        </ol>
      {:else if kind === 'prusalink'}
        <h3>{t('Prusa mit PrusaLink')}</h3>
        <ol>
          <li>{@html t('Am Drucker <strong>Einstellungen → Netzwerk → PrusaLink</strong> öffnen und einschalten.')}</li>
          <li>{t('Dort stehen Adresse, Benutzer und Passwort.')}</li>
          <li>{t('Zum Senden von Dateien muss ein USB-Stick im Drucker stecken.')}</li>
        </ol>
        <p class="muted small">{t('Licht und Geschwindigkeit lassen sich über PrusaLink nicht steuern. Foto und Meldung zur ersten Schicht gibt es nicht, der Drucker nennt keine Schichten.')}</p>
      {:else if kind === 'octoprint'}
        <h3>{t('Drucker an OctoPrint')}</h3>
        <ol>
          <li>{t('Die Adresse ist dieselbe wie im Browser.')}</li>
          <li>{@html t('Den Schlüssel in OctoPrint unter <strong>Einstellungen → Anwendungsschlüssel</strong> anlegen.')}</li>
          <li>{t('OctoPrint muss mit dem Drucker verbunden sein, sonst gibt es keinen Druckstatus.')}</li>
        </ol>
        <p class="muted small">{t('Foto und Meldung zur ersten Schicht gibt es nicht, OctoPrint nennt keine Schichten.')}</p>
      {:else if p.readOnly}
        <h3>{t('Mitlesen neben der Cloud')}</h3>
        <ol>
          <li>{@html t('Der Nur-LAN-Modus kann <strong>aus</strong> bleiben. Bambu Handy und die Cloud funktionieren weiter.')}</li>
          <li>{@html t('Den <strong>Zugangscode</strong> zeigt der Drucker unter <strong>Einstellungen → Netzwerk</strong>.')}</li>
          <li>{@html t('Damit der Verbrauch je Farbe stimmt, am Drucker <strong>gesendete Dateien auf dem externen Speicher ablegen</strong> einschalten, falls es die Einstellung gibt.')}</li>
          <li>{t('Für das Kamerabild bei H2/H3-Modellen „LAN-Liveansicht“ einschalten.')}</li>
        </ol>
        <p class="muted small">{t('Drucke startest du wie gewohnt in Bambu Studio oder Bambu Handy, hier erscheinen sie von selbst. Ob deine Firmware das Mitlesen so zulässt, zeigt „Verbindung testen“.')}</p>
      {:else}
      <h3>{t('So geht es ohne Cloud')}</h3>
      <ol>
        <!-- eigene, feste Texte aus dem Wörterbuch -->
        <li>{@html t('Am Drucker <strong>Einstellungen → Netzwerk</strong> öffnen und <strong>Nur-LAN-Modus</strong> einschalten.')}</li>
        <li>{@html t('Darunter den <strong>Entwicklermodus</strong> einschalten. Erst dann lässt der Drucker andere Programme als Bambu Studio zu.')}</li>
        <li>{@html t('IP-Adresse und <strong>Zugangscode</strong> stehen auf derselben Seite, die Seriennummer unter <strong>Einstellungen → Gerät</strong>.')}</li>
        <li>{t('Für das Kamerabild bei H2/H3-Modellen „LAN-Liveansicht“ einschalten.')}</li>
      </ol>
      <p class="muted small">{t('Im Entwicklermodus ist der Drucker nicht mit der Bambu-Cloud verbunden. Die Handy-App funktioniert dann nur im selben Netz. Bambu Lab unterstützt den Entwicklermodus offiziell nicht; für die H3C ist er noch nicht bestätigt.')}</p>
      {/if}
      {#if !bambu}<p class="muted small">{t('Diese Drucker melden nicht, was eingelegt ist. Die Spule ordnest du auf der Druckerseite einmal zu, dann bucht jeder Druck von ihr ab.')}</p>{/if}
      <p class="muted small">{t('Ohne Verbindung funktionieren Spulen, Dateien und Warteschlange trotzdem. Drucke buchst du dann mit „Gedruckt“ von Hand.')}</p>
    </div>
  </div>

  {#snippet footer()}
    {#if !isNew}<button class="btn danger" onclick={del}><Icon name="trash" size={16} /> {t('Entfernen')}</button>{/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={onclose}>{t('Abbrechen')}</button>
    <button class="btn primary" type="submit" form="printer-form" disabled={!valid}>{isNew ? t('Verbinden') : t('Speichern')}</button>
  {/snippet}
</Modal>

<style>
  .modes {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 8px;
  }
  .modes button {
    display: flex;
    flex-direction: column;
    gap: 3px;
    padding: 10px 12px;
    text-align: left;
    color: var(--text);
    background: var(--raised);
    border: 1px solid var(--line);
    border-radius: 10px;
    cursor: pointer;
  }
  .modes button.on {
    border-color: var(--accent);
    box-shadow: inset 0 0 0 1px var(--accent);
  }
  .modes small {
    color: var(--muted);
    line-height: 1.35;
  }
  .frow {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .hits {
    list-style: none;
    margin: 8px 0 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .twice {
    display: block;
    margin-top: 8px;
    color: var(--warn);
  }
  .hits button {
    display: flex;
    align-items: center;
    gap: 10px;
    width: 100%;
    padding: 8px 12px;
    text-align: left;
    color: var(--text);
    background: var(--raised);
    border: 1px solid var(--line);
    border-radius: 10px;
    cursor: pointer;
  }
  .hits button.on {
    border-color: var(--accent);
  }
  .hits button:disabled {
    cursor: default;
    opacity: 0.7;
  }
  .cols {
    display: grid;
    grid-template-columns: 1fr 280px;
    gap: 24px;
  }
  .form {
    display: flex;
    flex-direction: column;
    gap: 18px;
  }
  .kinds {
    align-self: flex-start;
  }
  .end {
    align-self: end;
    padding-bottom: 9px;
  }
  .eye {
    position: absolute;
    right: 6px;
    border: 0;
    background: none;
    color: var(--muted);
    cursor: pointer;
    padding: 4px;
  }
  .test {
    display: flex;
    flex-direction: column;
    gap: 10px;
    align-items: flex-start;
  }
  .results {
    list-style: none;
    padding: 0;
    margin: 0;
    display: flex;
    flex-direction: column;
    gap: 5px;
    font-size: 13px;
    color: var(--warn);
  }
  .results li {
    display: flex;
    gap: 7px;
    align-items: flex-start;
  }
  .results li.ok {
    color: var(--ok);
  }
  .help {
    padding: 14px 16px;
    border-radius: var(--r-md);
    background: var(--bg-2);
    border: 1px solid var(--line);
    font-size: 13px;
  }
  .help ol {
    padding-left: 18px;
    margin: 10px 0;
    display: flex;
    flex-direction: column;
    gap: 7px;
  }
  .help p {
    margin: 8px 0 0;
  }
</style>
