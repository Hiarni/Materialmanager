<script lang="ts">
  import { onDestroy } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call, on } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { isBambu } from '../lib/printers'
  import type { CheckStep, PrinterConfig } from '../lib/types'
  import { bytes, date } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  let { config, onclose }: { config: PrinterConfig; onclose: () => void } = $props()

  let steps = $state<CheckStep[]>([])
  // Feste Reihenfolge: so sieht man, was noch kommt
  // Klipper, PrusaLink und OctoPrint: kein AMS, und Befehle ließen sich nur mit Folgen am Drucker prüfen
  const PLAN = $derived((isBambu(config) ? [
    ['net', t('Netzwerk')], ['mqtt', t('Statusmeldungen')], ['fields', t('Angaben zum Druck')], ['cmd', t('Befehle')],
    ['ams', 'AMS'], ['nozzles', t('Düsen')], ['ftp', t('Speicher')], ['cam', t('Kamera')],
  ] : [
    ['net', t('Netzwerk')], ['mqtt', t('Statusmeldungen')], ['fields', t('Angaben zum Druck')],
    ...(steps.some((s) => s.id === 'nozzles') ? [['nozzles', t('Düsen')]] : []), ['ftp', t('Speicher')], ['cam', t('Kamera')],
  ]) as [string, string][])

  let running = $state(false)
  let done = $state(false)
  let saved = $state(false)
  let log = $state<{ active: boolean; exists: boolean; size: number; at: string | null } | null>(null)

  const st = $derived(app.printers[config.id])
  const bad = $derived(steps.filter((s) => s.state === 'bad').length)
  const warn = $derived(steps.filter((s) => s.state === 'warn').length)
  const current = $derived(running ? PLAN.find(([id]) => !steps.some((s) => s.id === id))?.[0] : null)

  const off = on('check.step', (d: { id: string; step: CheckStep }) => {
    if (d.id === config.id && running && !steps.some((s) => s.id === d.step.id)) steps = [...steps, d.step]
  })
  onDestroy(off)

  async function run() {
    running = true
    done = saved = false
    steps = []
    try {
      steps = await call<CheckStep[]>('printer.check', { id: config.id })
      done = true
    } catch (e) {
      app.error(e)
    } finally {
      running = false
    }
  }

  async function save() {
    const f = await app.run<string>('printer.checkSave', { id: config.id })
    if (f) {
      saved = true
      app.toast(t('Prüfbericht gespeichert'), 'ok', { label: t('Anzeigen'), run: () => app.run('printer.checkReveal') })
    }
  }

  const info = async () => (log = await call('printer.logInfo', { id: config.id }).catch(() => null))
  // Beendet sich der Mitschnitt nach dem Druck von selbst, zieht die Anzeige nach
  $effect(() => {
    st?.logging
    info()
  })
  async function toggleLog() {
    const want = !log?.active
    if (want && log?.exists && !(await app.confirm(t('Neuen Mitschnitt beginnen?'), t('Der vorhandene Mitschnitt wird dabei ersetzt.'), t('Beginnen')))) return
    const r = await app.run<NonNullable<typeof log>>('printer.log', { id: config.id, on: want })
    if (r) log = r
  }
</script>

<Modal title={t('{name} testen', { name: config.name })} subtitle={t('Prüft der Reihe nach, was der Drucker meldet und annimmt. Ein laufender Druck wird nicht gestört.')} width={640} {onclose}>
  <ol class="steps">
    {#each PLAN as [id, title] (id)}
      {@const s = steps.find((x) => x.id === id)}
      <li class={s?.state ?? (id === current ? 'now' : 'wait')} class:skipped={done && !s}>
        <span class="mark">
          {#if s}<Icon name={s.state === 'ok' ? 'check' : s.state === 'skip' ? 'minus' : 'alert'} size={15} stroke={2.2} />
          {:else if id === current}<span class="spin"></span>{/if}
        </span>
        <strong>{s?.title ?? title}</strong>
        <span class="txt">{s?.text ?? (id === current ? t('wird geprüft …') : done ? t('nicht geprüft, der Drucker antwortet nicht') : '')}</span>
      </li>
    {/each}
  </ol>

  {#if done}
    <p class="sum" class:good={!bad && !warn}>
      {bad ? (bad === 1 ? t('Eine Sache funktioniert nicht.') : t('{n} Dinge funktionieren nicht.', { n: bad })) : warn ? t('Es läuft, aber nicht alles ist vollständig.') : t('Alles in Ordnung.')}
    </p>
  {/if}

  <section class="log">
    <div class="grow">
      <strong>{t('Einen Druck mitschneiden')}</strong>
      <p class="muted small">
        {#if log?.active}{t('Läuft und endet drei Minuten nach dem Druck von selbst. Das Fenster kannst du schließen, das Programm muss laufen.')}
        {:else if log?.exists}{t('Vorhanden: {size}, {date}. Kommt mit in den Bericht.', { size: bytes(log.size), date: date(log.at) })}
        {:else}{t('Schreibt mit, was der Drucker während eines Drucks meldet. Hilft, wenn Mengen, Fächer oder das Druckende nicht stimmen.')}{/if}
      </p>
    </div>
    <button class="btn" onclick={toggleLog} disabled={!log}><Icon name={log?.active ? 'stop' : 'rec'} size={15} /> {log?.active ? t('Mitschnitt beenden') : t('Mitschnitt starten')}</button>
  </section>
  <p class="faint small">{t('Zugangscode, Seriennummern, Adressen und Dateinamen stehen nicht im Bericht.')}</p>

  {#snippet footer()}
    <button class="btn ghost" onclick={onclose}>{t('Schließen')}</button>
    <span class="grow"></span>
    {#if done}<button class="btn" onclick={run}><Icon name="refresh" size={15} /> {t('Noch einmal')}</button>{/if}
    {#if done}
      <button class="btn primary" onclick={save}><Icon name={saved ? 'check' : 'save'} size={16} /> {t('Bericht speichern')}</button>
    {:else}
      <button class="btn primary" onclick={run} disabled={running}><Icon name="play" size={15} /> {running ? t('Test läuft …') : t('Test starten')}</button>
    {/if}
  {/snippet}
</Modal>

<style>
  .steps {
    list-style: none;
    margin: 0;
    padding: 0;
  }
  li {
    display: grid;
    grid-template-columns: 22px 150px 1fr;
    gap: 10px;
    align-items: start;
    padding: 9px 0;
    border-bottom: 1px solid var(--line);
  }
  li strong {
    font-weight: 600;
  }
  .mark {
    display: grid;
    place-items: center;
    height: 20px;
    color: var(--faint);
  }
  .txt {
    color: var(--muted);
    overflow-wrap: anywhere;
  }
  .wait strong,
  .skipped .txt {
    color: var(--faint);
  }
  .ok .mark {
    color: var(--ok);
  }
  .warn .mark {
    color: var(--warn);
  }
  .bad .mark {
    color: var(--bad);
  }
  .bad .txt,
  .warn .txt {
    color: var(--text);
  }
  .spin {
    width: 13px;
    height: 13px;
    border-radius: 50%;
    border: 2px solid var(--line-2);
    border-top-color: var(--accent);
    animation: turn 0.8s linear infinite;
  }
  @keyframes turn {
    to {
      transform: rotate(360deg);
    }
  }
  @media (prefers-reduced-motion: reduce) {
    .spin {
      animation-duration: 3s;
    }
  }
  .sum {
    margin: 14px 0 0;
    font-weight: 600;
  }
  .sum.good {
    color: var(--ok);
  }
  .log {
    display: flex;
    align-items: center;
    gap: 16px;
    margin: 18px 0 10px;
    padding: 13px 15px;
    border-radius: var(--r-md);
    background: var(--bg-2);
    border: 1px solid var(--line);
  }
  .log p {
    margin: 3px 0 0;
  }
  .log .btn {
    flex: none;
  }
</style>
