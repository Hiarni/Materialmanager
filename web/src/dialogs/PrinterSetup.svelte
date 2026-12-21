<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import type { PrinterConfig } from '../lib/types'

  let { config, onclose }: { config: PrinterConfig | null; onclose: () => void } = $props()

  const isNew = !config
  let p = $state<PrinterConfig>(
    config ? { ...config } : { id: Math.random().toString(16).slice(2, 14), name: 'H3C', model: 'H3C', host: '', serial: '', accessCode: '', camera: 'auto', enabled: true },
  )
  let testing = $state(false)
  let test = $state<{ mqtt: string; ftp: string; firmware: string | null } | null>(null)
  let showCode = $state(false)

  const models = ['H3C', 'P3C', 'H2C', 'H2D', 'H2S', 'X1C', 'X1E', 'P2S', 'P1S', 'P1P', 'A1', 'A1 mini', 'Anderes Modell']
  const valid = $derived(p.name.trim() && p.host.trim() && p.serial.trim() && p.accessCode.trim())

  async function runTest() {
    testing = true
    test = null
    try {
      test = await call('printers.test', $state.snapshot(p))
    } catch (e) {
      app.error(e)
    } finally {
      testing = false
    }
  }

  async function save() {
    const r = await app.run('printers.save', $state.snapshot(p), isNew ? 'Drucker hinzugefügt' : 'Gespeichert')
    if (r) {
      app.printerTab = p.id
      onclose()
    }
  }

  async function del() {
    const ok = await app.confirm('Drucker entfernen?', `${p.name} wird aus dem Materialmanager entfernt. Druckverlauf und Spulen bleiben erhalten.`, 'Entfernen', true)
    if (!ok) return
    await app.run('printers.delete', { id: p.id }, 'Drucker entfernt')
    app.printerTab = null
    onclose()
  }
</script>

<Modal title={isNew ? 'Drucker verbinden' : `${p.name} bearbeiten`} width={760} {onclose}>
  <div class="cols">
    <form id="printer-form" class="form" onsubmit={(e) => { e.preventDefault(); save() }}>
      <div class="grid2">
        <label class="field"><span>Name</span><input class="input" bind:value={p.name} /></label>
        <label class="field">
          <span>Modell</span>
          <select class="input" bind:value={p.model}>{#each models as m}<option value={m}>{m}</option>{/each}</select>
        </label>
        <label class="field span2">
          <span>IP-Adresse</span>
          <input class="input num" bind:value={p.host} placeholder="z. B. 192.168.1.50" />
        </label>
        <label class="field span2">
          <span>Seriennummer</span>
          <input class="input num" bind:value={p.serial} placeholder="z. B. 0948BB540200427" style="text-transform:uppercase" />
        </label>
        <label class="field span2">
          <span>Zugangscode (LAN)</span>
          <div class="input-group">
            <input class="input num" type={showCode ? 'text' : 'password'} bind:value={p.accessCode} autocomplete="off" />
            <button type="button" class="eye" onclick={() => (showCode = !showCode)} aria-label="Anzeigen"><Icon name="eye" size={16} /></button>
          </div>
        </label>
        <label class="field">
          <span>Kamera</span>
          <select class="input" bind:value={p.camera}>
            <option value="auto">Automatisch</option>
            <option value="rtsp">RTSPS (X1, H2, H3, P2S)</option>
            <option value="jpeg">JPEG (P1, A1)</option>
            <option value="off">Aus</option>
          </select>
        </label>
        <label class="check end"><input type="checkbox" bind:checked={p.enabled} /><span>Verbindung aktiv</span></label>
      </div>

      <div class="test">
        <button type="button" class="btn" disabled={!valid || testing} onclick={runTest}>
          <Icon name="bolt" size={16} /> {testing ? 'Teste … (bis 15 s)' : 'Verbindung testen'}
        </button>
        {#if test}
          <ul class="results">
            <li class:ok={test.mqtt === 'ok'}><Icon name={test.mqtt === 'ok' ? 'check' : 'alert'} size={15} /> Status (MQTT): {test.mqtt === 'ok' ? 'verbunden' : test.mqtt}</li>
            <li class:ok={test.ftp.startsWith('ok')}><Icon name={test.ftp.startsWith('ok') ? 'check' : 'alert'} size={15} /> Speicher (FTPS): {test.ftp.startsWith('ok') ? test.ftp.slice(4) : test.ftp}</li>
            {#if test.firmware}<li class="ok"><Icon name="info" size={15} /> Firmware {test.firmware}</li>{/if}
          </ul>
        {/if}
      </div>
    </form>

    <div class="help">
      <h3>So geht es ohne Cloud</h3>
      <ol>
        <li>Am Drucker <strong>Einstellungen → Netzwerk</strong> öffnen und <strong>Nur-LAN-Modus</strong> einschalten.</li>
        <li>Darunter den <strong>Entwicklermodus</strong> einschalten. Erst dann lässt der Drucker andere Programme als Bambu Studio zu.</li>
        <li>IP-Adresse und <strong>Zugangscode</strong> stehen auf derselben Seite, die Seriennummer unter <strong>Einstellungen → Gerät</strong>.</li>
        <li>Für das Kamerabild bei H2/H3-Modellen „LAN-Liveansicht“ einschalten.</li>
      </ol>
      <p class="muted small">Im Entwicklermodus ist der Drucker nicht mit der Bambu-Cloud verbunden. Die Handy-App funktioniert dann nur im selben Netz. Bambu Lab unterstützt den Entwicklermodus offiziell nicht; für die H3C ist er noch nicht bestätigt.</p>
      <p class="muted small">Ohne Verbindung funktionieren Spulen, Dateien und Warteschlange trotzdem. Drucke buchst du dann mit „Gedruckt“ von Hand.</p>
    </div>
  </div>

  {#snippet footer()}
    {#if !isNew}<button class="btn danger" onclick={del}><Icon name="trash" size={16} /> Entfernen</button>{/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={onclose}>Abbrechen</button>
    <button class="btn primary" type="submit" form="printer-form" disabled={!valid}>{isNew ? 'Verbinden' : 'Speichern'}</button>
  {/snippet}
</Modal>

<style>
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
