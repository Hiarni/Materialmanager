<script lang="ts">
  import { app, waitsForBooking } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import type { PrintJob } from '../lib/types'
  import { date, duration, fileStem } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  // Der Drucker war aus: ob der Druck davor noch fertig wurde, weiß nur der Nutzer
  const id = app.bookDialog!.jobId!
  const job = $state.snapshot(app.data.jobs.find((j) => j.id === id)) as PrintJob

  async function answer(finished: boolean) {
    // Erst schließen: mit der Antwort wechselt der Druck den Stand, das Buchungsfenster öffnet sich danach mit den richtigen Mengen
    app.bookDialog = null
    try {
      await call('jobs.ended', { id, finished })
      await app.reload()
    } catch (e) {
      app.error(e)
      return
    }
    const j = app.data.jobs.find((x) => x.id === id)
    if (!app.bookDialog && j && app.data.settings.usageBooking !== 'off' && waitsForBooking(j)) app.bookDialog = { jobId: id }
  }
</script>

<Modal title={t('Wurde der Druck fertig?')} subtitle={fileStem(job.name)} width={520} onclose={() => (app.bookDialog = null)}>
  <p>
    {#if job.seenAt && job.percent != null && job.seenRemainingMin}
      {t('Der Drucker war zwischendurch aus, das Ende hat das Programm nicht gesehen. Zuletzt stand der Druck am {at} bei {pct} %, noch {rest}.', { at: date(job.seenAt, true), pct: job.percent, rest: duration(job.seenRemainingMin * 60) })}
    {:else}
      {t('Der Drucker war zwischendurch aus, das Ende hat das Programm nicht gesehen.')}
    {/if}
  </p>
  {#snippet footer()}
    <button class="btn ghost" onclick={() => (app.bookDialog = null)}>{t('Später')}</button>
    <span class="grow"></span>
    <button class="btn" onclick={() => answer(false)}>{t('Nein, abgebrochen')}</button>
    <button class="btn primary" onclick={() => answer(true)}>{t('Ja, fertig')}</button>
  {/snippet}
</Modal>
