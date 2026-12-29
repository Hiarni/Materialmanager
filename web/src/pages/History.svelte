<script lang="ts">
  import { app, waitsForBooking } from '../lib/state.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import type { PrintJob, VideoFile } from '../lib/types'
  import { duration, grams, date, kg, money, num, toCsv, today, colorFamily, FAMILY_SWATCH, bytes } from '../lib/util'
  import MediaViewer, { type MediaItem } from '../dialogs/MediaViewer.svelte'
  import { mediaUrl } from '../lib/api'
  import ContextMenu, { type MenuItem } from '../lib/components/ContextMenu.svelte'
  import { REASONS, reasonText, reasonStats, nozzleTitle } from '../lib/failures'
  import { groupJobs, groupNozzles, groupProjects, yearReview, isFailed, isFinished, isRated, isConsumption, energyCost, type GroupStat } from '../lib/insights'
  import { t, tn, locale, logText } from '../lib/i18n.svelte'

  let tab = $state<'jobs' | 'stats' | 'usage' | 'media'>('jobs')
  let viewer = $state<{ title: string; subtitle: string; items: MediaItem[]; start: number } | null>(null)

  // ---- Fotos, Zeitraffer und Aufnahmen
  const videosByJob = $derived.by(() => {
    const m = new Map<string, VideoFile[]>()
    for (const v of app.data.videos ?? []) if (v.jobId) m.set(v.jobId, [...(m.get(v.jobId) ?? []), v].sort((a, b) => a.part - b.part))
    return m
  })
  const allVideos = $derived((app.data.videos ?? []).filter((v) => fits(v.printerId)).sort((a, b) => b.startedAt.localeCompare(a.startedAt)))
  const printerName = (id: string | null | undefined) => app.data.printers.find((p) => p.id === id)?.name ?? ''
  const vlen = (v: VideoFile) => (v.endedAt ? Math.max(0, (new Date(v.endedAt).getTime() - new Date(v.startedAt).getTime()) / 1000) : 0)

  async function deleteVideo(v: VideoFile) {
    const ok = await app.confirm(t('Aufnahme löschen?'), t('Die Videodatei ({size}) landet im Papierkorb von Windows.', { size: bytes(v.size) }), t('In den Papierkorb'), true)
    if (!ok) return false
    return (await app.run('record.delete', { id: v.id }, t('Aufnahme im Papierkorb'))) !== undefined
  }

  function videoItem(v: VideoFile, label: string): MediaItem {
    return {
      kind: 'video', label, src: mediaUrl(`video?v=${v.id}`),
      note: `${date(v.startedAt, true)}${vlen(v) ? `, ${duration(vlen(v))}` : ''}, ${bytes(v.size)}${v.endedAt ? '' : t(' (läuft noch)')}`,
      open: () => app.run('record.open', { id: v.id }), reveal: () => app.run('record.reveal', { id: v.id }), remove: () => deleteVideo(v),
    }
  }

  function mediaOf(j: PrintJob): MediaItem[] {
    const out: MediaItem[] = []
    const stamp = j.endedAt ? `?${new Date(j.endedAt).getTime()}` : ''
    if (j.photo) out.push({ kind: 'photo', label: t('Am Ende'), src: mediaUrl(`photo/${j.id}${stamp}`), note: j.result === 'finished' ? t('Kurz nach dem Ende des Drucks.') : t('Im Moment, als der Druck endete.') })
    if (j.firstLayerPhoto) out.push({ kind: 'photo', label: t('Erste Schicht'), src: mediaUrl(`photo/${j.id}-first`), note: t('Nach der ersten Schicht, um die Haftung zu prüfen.') })
    const vs = videosByJob.get(j.id) ?? []
    vs.forEach((v, i) => out.push(videoItem(v, vs.length > 1 ? t('Aufnahme {n}', { n: i + 1 }) : t('Aufnahme'))))
    if (j.timelapse) out.push({
      kind: 'video', label: t('Zeitraffer'), src: mediaUrl(`video?t=${j.id}`), note: t('Vom Drucker gerendert.'),
      open: () => app.run('job.openMedia', { id: j.id }), reveal: () => app.run('job.openMedia', { id: j.id, reveal: true }),
    })
    return out
  }

  function showMedia(j: PrintJob, start = 0) {
    viewer = { title: j.name, subtitle: `${date(j.startedAt, true)}${j.printerId ? `, ${printerName(j.printerId)}` : ''}`, items: mediaOf(j), start }
  }
  // ---- Nach Drucker: '' = alle, '-' = entfernte und ohne Drucker
  let printerFilter = $state('')
  const lost = (id: string | null | undefined) => !app.data.printers.some((p) => p.id === id)
  const hasLost = $derived(app.data.jobs.some((j) => lost(j.printerId)))
  const canFilter = $derived(app.data.printers.length + (hasLost ? 1 : 0) > 1)
  // Der gewählte Drucker kann inzwischen entfernt sein
  const only = $derived(canFilter && (printerFilter === '-' ? hasLost : !lost(printerFilter)) ? printerFilter : '')
  const fits = (id: string | null | undefined) => !only || (only === '-' ? lost(id) : id === only)
  const ourJobs = $derived(only ? app.data.jobs.filter((j) => fits(j.printerId)) : app.data.jobs)
  // Buchungen kennen den Drucker über ihren Druck; von Hand Gebuchtes gehört zu keinem
  const ourUsage = $derived.by(() => {
    if (!only) return app.data.usage
    const by = new Map(app.data.jobs.map((j) => [j.id, j.printerId]))
    return app.data.usage.filter((u) => fits(u.jobId ? by.get(u.jobId) : null))
  })
  const ourSpools = $derived.by(() => {
    if (!only) return app.data.spools
    const used = new Set(ourUsage.map((u) => u.spoolId))
    return app.data.spools.filter((s) => used.has(s.id))
  })

  let filter = $state<'all' | 'finished' | 'failed' | 'open'>('all')
  let range = $state<30 | 90 | 365 | 0>(90)

  const resultLabel: Record<string, string> = { finished: 'Fertig', failed: 'Fehlgeschlagen', cancelled: 'Abgebrochen', running: 'Läuft' }
  const kindLabel: Record<string, string> = { print: 'Druck', manual: 'Von Hand', weigh: 'Gewogen', rfid: 'AMS (RFID)' }

  const inRange = (iso: string) => range === 0 || Date.now() - new Date(iso).getTime() < range * 86400000

  const jobs = $derived(
    [...ourJobs]
      .filter((j) => inRange(j.startedAt))
      .filter((j) => filter === 'all' || (filter === 'open' ? waitsForBooking(j) : filter === 'failed' ? isFailed(j) || j.result === 'cancelled' : isFinished(j)))
      .sort((a, b) => b.startedAt.localeCompare(a.startedAt)),
  )

  const usage = $derived(ourUsage.filter((u) => inRange(u.at)).sort((a, b) => b.at.localeCompare(a.at)))

  const stats = $derived.by(() => {
    const done = ourJobs.filter((j) => j.result !== 'running' && inRange(j.startedAt))
    // Ein fertiger, aber als „Ausschuss“ bewerteter Druck zählt nicht als Erfolg
    const ok = done.filter((j) => isRated(j) && isFinished(j) && j.rating !== 'bad').length
    const rejected = done.filter((j) => isRated(j) && j.result === 'finished' && j.rating === 'bad').length
    const hours = done.reduce((a, j) => a + (j.durationSec ?? 0), 0) / 3600
    // Erfolgsquote wie bei Marken und Material: abgebrochene Drucke zählen nicht mit
    const rated = done.filter(isRated).length
    const consumed = usage.filter(isConsumption)
    const g = Math.max(0, consumed.reduce((a, u) => a + u.grams, 0))
    let cost = 0
    const byMat = new Map<string, number>()
    const byFam = new Map<string, number>()
    const byMonth = new Map<string, number>()
    for (const u of consumed) {
      const s = app.spoolsById.get(u.spoolId)
      if (s?.price != null && s.netWeight) cost += (s.price / s.netWeight) * u.grams
      const m = s?.material ?? '?'
      byMat.set(m, (byMat.get(m) ?? 0) + u.grams)
      if (s) {
        const f = colorFamily(s.colors[0])
        byFam.set(f, (byFam.get(f) ?? 0) + u.grams)
      }
      const mo = u.at.slice(0, 7)
      byMonth.set(mo, (byMonth.get(mo) ?? 0) + u.grams)
    }
    const failedG = ourJobs.filter((j) => isRated(j) && isFailed(j) && inRange(j.startedAt)).reduce((a, j) => a + j.filaments.reduce((x, f) => x + f.grams, 0), 0)
    const months = [...byMonth.entries()].map(([m, x]): [string, number] => [m, Math.max(0, x)]).sort((a, b) => a[0].localeCompare(b[0])).slice(-12)
    return {
      count: done.length, ok, rejected, rate: rated ? Math.round((ok / rated) * 100) : null, hours, g, cost, failedG,
      energy: energyCost(hours * 3600, app.data.settings),
      byMat: [...byMat.entries()].filter((x) => x[1] > 0).sort((a, b) => b[1] - a[1]),
      byFam: [...byFam.entries()].filter((x) => x[1] > 0).sort((a, b) => b[1] - a[1]),
      months,
      top: Object.entries(ourJobs.filter((j) => isFinished(j) && inRange(j.startedAt)).reduce((m, j) => ((m[j.name] = (m[j.name] ?? 0) + 1), m), {} as Record<string, number>)).sort((a, b) => b[1] - a[1]).slice(0, 6),
    }
  })
  // ---- Nach Marke, Material, Projekt und Jahresrückblick
  let groupBy = $state<'brand' | 'material' | 'sort' | 'nozzle' | 'project'>('brand')
  const nozzlesById = $derived(new Map(app.data.nozzles.map((n) => [n.id, n])))
  const rangeJobs = $derived(ourJobs.filter((j) => inRange(j.startedAt)))
  const groups = $derived<GroupStat[]>(
    groupBy === 'project'
      ? groupProjects(rangeJobs, app.projects, app.spoolsById, app.data.settings)
      : groupBy === 'nozzle'
        ? groupNozzles(rangeJobs, nozzlesById, nozzleTitle)
        : groupJobs(rangeJobs, app.spoolsById, groupBy, app.data.settings),
  )
  const groupName = $derived({ brand: t('Marke'), material: t('Material'), sort: t('Sorte'), nozzle: t('Düse'), project: t('Projekt') }[groupBy])
  const reasons = $derived(reasonStats(rangeJobs, app.spoolsById, nozzlesById))
  const maxReason = $derived(Math.max(1, ...reasons.map((r) => r.count)))
  const years = $derived([...new Set(ourJobs.map((j) => +j.startedAt.slice(0, 4)))].sort((a, b) => b - a))
  let year = $state(new Date().getFullYear())
  $effect(() => {
    if (years.length && !years.includes(year)) year = years[0]
  })
  const review = $derived(yearReview(year, ourJobs, ourUsage, ourSpools, app.spoolsById, app.data.settings, app.data.usage))
  const failPct = (g: GroupStat) => (g.jobs ? Math.round((g.failed / g.jobs) * 100) : 0)

  const maxMonth = $derived(Math.max(1, ...stats.months.map((m) => m[1])))
  const maxMat = $derived(Math.max(1, ...stats.byMat.map((m) => m[1])))

  function jobGrams(j: PrintJob) {
    return j.filaments.reduce((a, f) => a + f.grams, 0)
  }

  /** Material (aus den Spulenpreisen) und Strom eines Drucks. */
  function jobCost(j: PrintJob) {
    let m = 0
    for (const f of j.filaments) {
      const s = f.spoolId ? app.spoolsById.get(f.spoolId) : null
      if (s?.price != null && s.netWeight) m += (s.price / s.netWeight) * f.grams
    }
    return m + energyCost(j.durationSec ?? 0, app.data.settings)
  }

  async function rate(j: PrintJob, r: 'good' | 'bad') {
    await app.run('jobs.rate', { id: j.id, rating: j.rating === r ? null : r })
  }

  // Grund eines Fehldrucks: vorgegebene, schon einmal selbst geschriebene, eigener
  let menu = $state<{ x: number; y: number; items: MenuItem[] } | null>(null)
  function askReason(ev: MouseEvent, j: PrintJob) {
    const own = [...new Set(app.data.jobs.map((x) => x.failReason ?? '').filter((r) => r && !(REASONS as readonly string[]).includes(r)))].slice(0, 6)
    const set = (reason: string | null) => app.run('jobs.reason', { id: j.id, reason })
    const at = (ev.currentTarget as HTMLElement).getBoundingClientRect()
    menu = {
      x: at.left,
      y: at.bottom + 4,
      items: [
        ...[...REASONS, ...own].map((r) => ({ label: reasonText(r), icon: j.failReason === r ? 'check' : undefined, run: () => { set(r) } })),
        { sep: true },
        { label: t('Anderer Grund …'), run: async () => { const r = await app.prompt(t('Was ging schief?'), '', ''); if (r?.trim()) set(r) } },
        ...(j.failReason ? [{ label: t('Grund entfernen'), run: () => { set(null) } }] : []),
      ],
    }
  }

  async function del(j: PrintJob) {
    const ok = await app.confirm(t('Eintrag löschen?'), t('Der Druck verschwindet aus dem Verlauf. Bereits gebuchter Verbrauch bleibt auf den Spulen abgezogen.'), t('Löschen'), true)
    if (ok) await app.run('jobs.delete', { id: j.id })
  }

  async function exportCsv() {
    const rows = [
      [t('Start'), t('Ende'), t('Name'), t('Ergebnis'), t('Bewertung'), t('Testdruck'), t('Drucker'), t('Dauer (min)'), t('Filament (g)'), t('Kosten'), t('Gebucht'), t('Spulen')],
      ...jobs.map((j) => [j.startedAt, j.endedAt, j.name, (j.endOpen ? t('Ende offen') : t(resultLabel[j.result])), j.rating === 'good' ? t('gut') : j.rating === 'bad' ? t('Ausschuss') : '',
        j.test ? t('ja') : t('nein'), printerName(j.printerId),
        j.durationSec ? Math.round(j.durationSec / 60) : '', Math.round(jobGrams(j) * 10) / 10, Math.round(jobCost(j) * 100) / 100, j.booked ? t('ja') : t('nein'),
        j.filaments.map((f) => (f.spoolId ? `#${app.spoolsById.get(f.spoolId)?.number ?? '?'}` : '-') + ` ${f.grams}g`).join(', ')]),
    ]
    await app.run('data.saveText', { title: t('Druckverlauf speichern'), filter: 'CSV|*.csv', name: t('Druckverlauf-{d}.csv', { d: today() }), content: toCsv(rows) })
  }

  // „2026-03“ als lokale Zeit; new Date('2026-03-01') wäre UTC und westlich davon schon Februar
  const monthDate = (k: string) => new Date(+k.slice(0, 4), +k.slice(5, 7) - 1, 1)
  const monthName = (k: string) => monthDate(k).toLocaleDateString(locale(), { month: 'short' })
</script>

<section class="page">
  <header class="page-head">
    <h1>{t('Verlauf')}</h1>
    <div class="seg">
      <button class:on={tab === 'jobs'} onclick={() => (tab = 'jobs')}>{t('Drucke')}</button>
      <button class:on={tab === 'stats'} onclick={() => (tab = 'stats')}>{t('Statistik')}</button>
      <button class:on={tab === 'usage'} onclick={() => (tab = 'usage')}>{t('Buchungen')}</button>
      <button class:on={tab === 'media'} onclick={() => (tab = 'media')}>{t('Aufnahmen')}{#if allVideos.length}<span class="count">{allVideos.length}</span>{/if}</button>
    </div>
    {#if canFilter}
      <select class="input narrow" bind:value={() => only, (v) => (printerFilter = v)} aria-label={t('Drucker')}>
        <option value="">{t('Alle Drucker')}</option>
        {#each app.data.printers as p (p.id)}<option value={p.id}>{p.name}</option>{/each}
        {#if hasLost}<option value="-">{t('Ohne oder entfernter Drucker')}</option>{/if}
      </select>
    {/if}
    <select class="input narrow" bind:value={range}>
      <option value={30}>{t('30 Tage')}</option>
      <option value={90}>{t('90 Tage')}</option>
      <option value={365}>{t('12 Monate')}</option>
      <option value={0}>{t('Gesamt')}</option>
    </select>
    {#if tab === 'jobs'}<button class="btn icon" title={t('Als CSV exportieren')} onclick={exportCsv}><Icon name="download" size={17} /></button>{/if}
  </header>

  {#if tab === 'jobs'}
    <div class="page-tools">
      <button class="chip" class:on={filter === 'all'} onclick={() => (filter = 'all')}>{t('Alle')}</button>
      <button class="chip" class:on={filter === 'open'} onclick={() => (filter = 'open')}>{t('Nicht gebucht')} <span class="count">{app.pendingReviews.filter((j) => fits(j.printerId) && inRange(j.startedAt)).length}</span></button>
      <button class="chip" class:on={filter === 'finished'} onclick={() => (filter = 'finished')}>{t('Fertig')}</button>
      <button class="chip" class:on={filter === 'failed'} onclick={() => (filter = 'failed')}>{t('Fehlgeschlagen')}</button>
    </div>
  {/if}

  <div class="page-body">
    {#if tab === 'jobs'}
      {#if jobs.length === 0}
        <div class="empty">
          <Icon name="history" size={30} />
          <h3>{t('Noch keine Drucke in diesem Zeitraum')}</h3>
          <p>{t('Mit verbundenem Drucker erscheinen Drucke hier von selbst. Sonst in der Warteschlange auf „Gedruckt“ klicken.')}</p>
        </div>
      {:else}
        <ul class="jobs">
          <!-- Bei tausenden Drucken nur die neuesten 600 zeigen (wie die Buchungen), Bilder erst beim Hinscrollen -->
          {#each jobs.slice(0, 600) as j (j.id)}
            <li class="job panel">
              <div class="th">{#if j.thumb}<img src={j.thumb} alt="" loading="lazy" />{:else}<Icon name="cube" size={26} stroke={1.3} />{/if}</div>
              <div class="grow main">
                <strong class="ellipsis">{j.name}</strong>
                <span class="muted small">{date(j.startedAt, true)}{j.durationSec ? `, ${duration(j.durationSec)}` : ''}{j.printerId ? `, ${app.data.printers.find((p) => p.id === j.printerId)?.name ?? ''}` : ''}</span>
                {#if j.test}<span class="tst small"><Icon name="flask" size={13} /> {t('Testdruck, zählt nicht in der Erfolgsquote')}</span>{/if}
                {#if j.errorText && j.result !== 'finished'}
                  <span class="jerr small" title={j.errorCode ?? ''}><Icon name="alert" size={13} /> {j.errorText}</span>
                {/if}
                {#if isFailed(j) || (j.result === 'cancelled' && !j.endOpen)}
                  <button class="why small" class:set={!!j.failReason} onclick={(ev) => askReason(ev, j)}>{j.failReason ? reasonText(j.failReason) : t('Grund angeben')}</button>
                {/if}
                <div class="fil">
                  {#each j.filaments as f}
                    {@const s = f.spoolId ? app.spoolsById.get(f.spoolId) : null}
                    <button class="fchip" onclick={() => s && app.openSpool(s.id)} disabled={!s}>
                      <span class="swatch" style:background={s?.colors[0] ?? f.color}></span>{s ? `#${s.number} ${t(s.colorName)}` : f.type || t('Filament')} <span class="num muted">{grams(f.grams, 1)}</span>
                    </button>
                  {/each}
                </div>
              </div>
              <div class="media">
                {#if mediaOf(j).length}
                  {@const media = mediaOf(j)}
                  {#each media.slice(0, 3) as m, i}
                    <button class="mthumb" class:vid={m.kind === 'video'} title={m.label} onclick={() => showMedia(j, i)}>
                      {#if m.kind === 'photo'}<img src={m.src} alt="" loading="lazy" />{:else}<Icon name={m.label === t('Zeitraffer') ? 'clock' : 'play'} size={16} />{/if}
                      <span class="ml">{m.label}</span>
                    </button>
                  {/each}
                  {#if media.length > 3}<button class="mmore" onclick={() => showMedia(j, 3)}>+{media.length - 3}</button>{/if}
                {/if}
              </div>
              {#if j.result === 'finished' && !j.endOpen}
                <div class="rate" role="group" aria-label={t('Ergebnis bewerten')}>
                  <button class:on={j.rating === 'good'} class="good" title={t('Gut geworden')} onclick={() => rate(j, 'good')}><Icon name="check" size={14} /></button>
                  <button class:on={j.rating === 'bad'} class="bad" title={t('Ausschuss (zählt in der Statistik als Fehldruck)')} onclick={(ev) => { const ask = j.rating !== 'bad'; if (ask) askReason(ev, j); rate(j, 'bad') }}><Icon name="close" size={14} /></button>
                </div>
              {:else}
                <span class="rate"></span>
              {/if}
              <span class="badge" class:ok={j.result === 'finished' && !j.endOpen && j.rating !== 'bad'} class:bad={j.result === 'failed' || j.rating === 'bad'} class:accent={j.result === 'running'}>{j.endOpen ? t('Ende offen') : j.rating === 'bad' && j.result === 'finished' ? t('Ausschuss') : t(resultLabel[j.result])}</span>
              <span class="num g">{grams(jobGrams(j), 1)}{#if jobCost(j) > 0}<br /><span class="muted small">{money(jobCost(j), app.data.settings.currency)}</span>{/if}</span>
              {#if !j.booked && j.result !== 'running' && (j.endOpen || jobGrams(j) > 0 || !j.filaments.length)}
                <button class={['btn sm', waitsForBooking(j) && 'primary']} onclick={() => (app.bookDialog = { jobId: j.id })}>{j.endOpen ? t('Klären') : t('Buchen')}</button>
              {:else if j.booked}
                <span class="faint small booked"><Icon name="check" size={14} /> {t('gebucht')}</span>
              {:else}
                <span class="booked"></span>
              {/if}
              {#if j.result !== 'running'}
                <button class="btn ghost icon sm" class:tston={j.test} aria-pressed={!!j.test} title={j.test ? t('Kein Testdruck: wieder in der Erfolgsquote zählen') : t('Als Testdruck markieren: zählt nicht in der Erfolgsquote')} onclick={() => app.run('jobs.test', { id: j.id, test: !j.test })}><Icon name="flask" size={15} /></button>
              {:else}<span class="tstgap"></span>{/if}
              <button class="btn ghost icon sm" title={t('Löschen')} onclick={() => del(j)}><Icon name="trash" size={15} /></button>
            </li>
          {/each}
        </ul>
      {/if}
    {:else if tab === 'stats'}
      <div class="kpis">
        <div class="panel kpi"><span class="muted small">{t('Verdruckt')}</span><strong class="display-num">{kg(stats.g)} <small>kg</small></strong></div>
        <div class="panel kpi"><span class="muted small">{t('Materialkosten')}</span><strong class="display-num">{money(stats.cost, app.data.settings.currency)}</strong></div>
        <div class="panel kpi"><span class="muted small">{t('Drucke')}</span><strong class="display-num">{stats.count}</strong></div>
        <div class="panel kpi"><span class="muted small">{t('Erfolgsquote')}</span><strong class="display-num">{stats.rate ?? '–'}{#if stats.rate != null}<small> %</small>{/if}</strong></div>
        <div class="panel kpi"><span class="muted small">{t('Druckstunden')}</span><strong class="display-num">{Math.round(stats.hours)}</strong></div>
        <div class="panel kpi"><span class="muted small">{t('Fehldrucke')}</span><strong class="display-num">{grams(stats.failedG)}</strong>{#if stats.rejected}<span class="faint small">{t('davon {n} als Ausschuss bewertet', { n: stats.rejected })}</span>{/if}</div>
        {#if app.data.settings.energyPrice > 0}
          <div class="panel kpi"><span class="muted small">{t('Stromkosten')}</span><strong class="display-num">{money(stats.energy, app.data.settings.currency)}</strong><span class="faint small">{t('{w} W geschätzt', { w: app.data.settings.printWatts })}</span></div>
        {/if}
      </div>
      <div class="charts">
        <div class="panel card">
          <h2>{t('Verbrauch je Monat')}</h2>
          {#if stats.months.length === 0}<p class="muted">{t('Noch keine Buchungen.')}</p>{:else}
            <div class="mchart">
              {#each stats.months as [m, g]}
                <div class="mc" title="{m}: {grams(g)}">
                  <span class="num faint small">{g >= 1000 ? kg(g) + ' kg' : Math.round(g)}</span>
                  <i style:height="{(g / maxMonth) * 100}%"></i>
                  <span class="small muted">{monthName(m)}</span>
                </div>
              {/each}
            </div>
          {/if}
        </div>
        <div class="panel card">
          <h2>{t('Nach Material')}</h2>
          <ul class="hb">
            {#each stats.byMat as [m, g]}
              <li><span class="mn">{m}</span><span class="grow bar"><i style:width="{(g / maxMat) * 100}%"></i></span><span class="num muted">{grams(g)}</span></li>
            {:else}<li class="muted">{t('Noch keine Daten.')}</li>{/each}
          </ul>
        </div>
        <div class="panel card">
          <h2>{t('Nach Farbe')}</h2>
          {#if stats.byFam.length}
            <div class="famstrip">
              {#each stats.byFam as [f, g]}<span style:flex-grow={g} style:background={FAMILY_SWATCH[f]} title={`${t(f)}: ${grams(g)}`}></span>{/each}
            </div>
            <ul class="famlist">
              {#each stats.byFam as [f, g]}<li><span class="swatch" style:background={FAMILY_SWATCH[f]}></span>{t(f)}<span class="grow"></span><span class="num muted">{grams(g)}</span></li>{/each}
            </ul>
          {:else}<p class="muted">{t('Noch keine Daten.')}</p>{/if}
        </div>
        <div class="panel card wide">
          <div class="ghead">
            <h2>{t('Drucke im Vergleich')}</h2>
            <div class="seg sm">
              <button class:on={groupBy === 'brand'} onclick={() => (groupBy = 'brand')}>{t('Marke')}</button>
              <button class:on={groupBy === 'material'} onclick={() => (groupBy = 'material')}>{t('Material')}</button>
              <button class:on={groupBy === 'sort'} onclick={() => (groupBy = 'sort')}>{t('Sorte')}</button>
              <button class:on={groupBy === 'nozzle'} onclick={() => (groupBy = 'nozzle')}>{t('Düse')}</button>
              <button class:on={groupBy === 'project'} onclick={() => (groupBy = 'project')}>{t('Projekt')}</button>
            </div>
          </div>
          {#if groups.length}
            <table class="gt">
              <thead><tr><th>{groupName}</th><th class="r">{t('Drucke')}</th><th>{t('Fehldrucke')}</th><th class="r">{t('Filament')}</th><th class="r">{t('Stunden')}</th><th class="r">{t('Kosten')}</th></tr></thead>
              <tbody>
                {#each groups as g (g.name)}
                  <tr>
                    <td><strong>{g.name}</strong></td>
                    <td class="r num">{g.jobs}</td>
                    <td><span class="fail"><i style:width="{failPct(g)}%" class:hi={failPct(g) >= 20}></i></span><span class="num small" class:badc={failPct(g) >= 20}>{g.failed ? `${g.failed} · ${failPct(g)} %` : g.jobs ? '0' : '–'}</span></td>
                    <td class="r num">{grams(g.grams)}</td>
                    <td class="r num">{num(g.hours, 1)}</td>
                    <td class="r num">{g.cost > 0 ? money(g.cost, app.data.settings.currency) : '–'}</td>
                  </tr>
                {/each}
              </tbody>
            </table>
            <p class="faint small">{t('Fehldruck = vom Drucker abgebrochen, von dir als Ausschuss bewertet oder mit Grund abgebrochen. Ein Druck mit zwei Marken zählt bei beiden.')}{groupBy === 'nozzle' ? t(' Bei zwei Düsen im Drucker zählt er für beide.') : ''}{groupBy === 'project' ? t(' Kosten mit Strom.') : ''}</p>
          {:else}
            <p class="muted">{groupBy === 'project' ? t('Noch keine Datei einem Projekt zugeordnet. Rechtsklick auf eine Datei im Archiv → „Zu Projekt hinzufügen“.') : groupBy === 'nozzle' ? t('Noch keine Drucke mit einer eingebauten Düse aus deiner Liste. Ab jetzt merkt sich jeder Druck, welche drin war.') : t('Noch keine Drucke mit zugeordneten Spulen.')}</p>
          {/if}
        </div>
        {#if reasons.length}
          <div class="panel card wide">
            <h2>{t('Warum Drucke misslingen')}</h2>
            <ul class="hb why-list">
              {#each reasons as r (r.reason)}
                <li>
                  <span class="rn" class:faint={!r.reason}>{r.reason ? reasonText(r.reason) : t('Ohne Angabe')}</span>
                  <span class="wbar"><i style:width="{(r.count / maxReason) * 100}%" class:none={!r.reason}></i></span>
                  <span class="num">{r.count}</span>
                  <span class="small grow">{#if r.hot}<span class="badc">{t('Häuft sich bei {name}', { name: r.hot.name })}</span> <span class="muted">{t('{a} von {b} Drucken', { a: r.hot.count, b: r.hot.of })}</span>{:else if !r.reason}<span class="muted">{t('Den Grund trägst du unter „Drucke“ ein.')}</span>{/if}</span>
                </li>
              {/each}
            </ul>
          </div>
        {/if}
        <div class="panel card wide review">
          <div class="ghead">
            <h2>{t('Jahresrückblick')}</h2>
            {#if years.length > 1}
              <div class="seg sm">{#each years.slice(0, 5) as y}<button class:on={year === y} onclick={() => (year = y)}>{y}</button>{/each}</div>
            {/if}
          </div>
          {#if review.jobs || review.hours || review.grams}
            <div class="rv">
              <div><strong class="display-num">{review.jobs}</strong><span class="muted small">{t('Drucke, {n} gelungen', { n: review.ok })}</span></div>
              <div><strong class="display-num">{kg(review.grams)}<small> kg</small></strong><span class="muted small">{t('Filament verdruckt')}</span></div>
              <div><strong class="display-num">{Math.round(review.hours)}<small> h</small></strong><span class="muted small">{t('gedruckt, {d} Tage am Stück', { d: num(review.hours / 24, 1) })}</span></div>
              {#if review.cost > 0}<div><strong class="display-num">{money(review.cost, app.data.settings.currency)}</strong><span class="muted small">{app.data.settings.energyPrice > 0 ? t('Material und Strom') : t('Material')}</span></div>{/if}
            </div>
            <ul class="facts">
              {#if review.longest}<li><span class="muted">{t('Längster Druck')}</span><strong>{review.longest.name}</strong><span class="num">{duration(review.longest.durationSec)}</span></li>{/if}
              {#if review.busiestMonth}<li><span class="muted">{t('Fleißigster Monat')}</span><strong>{monthDate(review.busiestMonth[0]).toLocaleDateString(locale(), { month: 'long' })}</strong><span class="num">{tn(review.busiestMonth[1], '{n} Druck', '{n} Drucke')}</span></li>{/if}
              {#if review.topMaterial}<li><span class="muted">{t('Liebstes Material')}</span><strong>{review.topMaterial}</strong><span></span></li>{/if}
              {#if review.topColor}<li><span class="muted">{t('Liebste Farbe')}</span><strong>{t(review.topColor)}</strong><span></span></li>{/if}
              {#if review.spoolsEmptied}<li><span class="muted">{t('Spulen leer gedruckt')}</span><strong>{review.spoolsEmptied}</strong><span></span></li>{/if}
              {#if review.firstPrint}<li><span class="muted">{t('Erster Druck')}</span><strong>{date(review.firstPrint)}</strong><span></span></li>{/if}
            </ul>
          {:else}
            <p class="muted">{t('Für {year} gibt es noch keine Drucke.', { year })}</p>
          {/if}
        </div>
        <div class="panel card">
          <h2>{t('Am häufigsten gedruckt')}</h2>
          <ul class="hb">
            {#each stats.top as [n, c]}
              <li><span class="grow ellipsis">{n}</span><span class="num muted">{c}×</span></li>
            {:else}<li class="muted">{t('Noch keine Drucke.')}</li>{/each}
          </ul>
        </div>
      </div>
    {:else if tab === 'media'}
      {#if allVideos.length === 0}
        <div class="empty">
          <Icon name="video" size={30} />
          <h3>{t('Noch keine Aufnahmen')}</h3>
          <p>{app.data.settings.recordVideo ? t('Ab dem nächsten Druck nimmt die App jeden Druck auf.') : t('Unter „Einstellungen → Kamera und Aufnahmen“ lässt sich jeder Druck automatisch aufnehmen. Von Hand geht es auf der Druckerseite mit „Aufnehmen“.')}</p>
          {#if !app.data.settings.recordVideo}<button class="btn primary" onclick={() => app.saveSettings({ recordVideo: true })}><Icon name="video" size={16} /> {t('Jeden Druck aufnehmen')}</button>{/if}
        </div>
      {:else}
        <p class="muted small vsum">{tn(allVideos.length, '{n} Aufnahme, zusammen {size}.', '{n} Aufnahmen, zusammen {size}.', { size: bytes(allVideos.reduce((a, v) => a + v.size, 0)) })} {app.data.settings.recordKeepDays > 0 ? t('Ältere als {n} Tage löscht die App selbst.', { n: app.data.settings.recordKeepDays }) : t('Sie bleiben, bis du sie löschst.')}</p>
        <ul class="vids">
          {#each allVideos as v (v.id)}
            {@const j = v.jobId ? app.data.jobs.find((x) => x.id === v.jobId) : null}
            <li class="panel vrow">
              <button class="vplay" onclick={() => (viewer = { title: j?.name ?? t('Aufnahme von Hand'), subtitle: printerName(v.printerId), items: [videoItem(v, v.part > 1 ? t('Teil {n}', { n: v.part }) : t('Aufnahme'))], start: 0 })} aria-label={t('Abspielen')}>
                {#if j?.thumb}<img src={j.thumb} alt="" />{/if}<span class="pl"><Icon name="play" size={18} /></span>
              </button>
              <div class="grow main">
                <strong class="ellipsis">{j?.name ?? t('Von Hand aufgenommen')}{v.part > 1 ? `, ${t('Teil {n}', { n: v.part })}` : ''}</strong>
                <span class="muted small">{date(v.startedAt, true)}{vlen(v) ? `, ${duration(vlen(v))}` : ''}{printerName(v.printerId) ? `, ${printerName(v.printerId)}` : ''}</span>
              </div>
              {#if !v.endedAt}<span class="badge bad"><span class="rdot"></span> {t('läuft||Aufnahme')}</span>{/if}
              <span class="num muted small">{bytes(v.size)}</span>
              <button class="btn ghost icon sm" title={t('Im Ordner zeigen')} onclick={() => app.run('record.reveal', { id: v.id })}><Icon name="folder" size={15} /></button>
              <button class="btn ghost icon sm" title={t('Löschen')} disabled={!v.endedAt} onclick={() => deleteVideo(v)}><Icon name="trash" size={15} /></button>
            </li>
          {/each}
        </ul>
      {/if}
    {:else}
      <table class="table">
        <thead><tr><th>{t('Zeit')}</th><th>{t('Spule')}</th><th>{t('Art')}</th><th>{t('Notiz')}</th><th style="text-align:right">{t('Menge')}</th><th></th></tr></thead>
        <tbody>
          {#each usage.slice(0, 600) as u (u.id)}
            {@const s = app.spoolsById.get(u.spoolId)}
            <tr>
              <td class="muted num">{date(u.at, true)}</td>
              <td>{#if s}<button class="lnk" onclick={() => app.openSpool(s.id)}><span class="swatch" style:background={s.colors[0]}></span> #{s.number} {t(s.colorName)}</button>{:else}<span class="faint">{t('gelöscht')}</span>{/if}</td>
              <td>{kindLabel[u.kind] ? t(kindLabel[u.kind]) : u.kind}</td>
              <td class="muted ellipsis" style="max-width:320px">{logText(u.note ?? '')}</td>
              <td class="num" style="text-align:right" class:plus={u.grams < 0}>{u.grams > 0 ? '−' : '+'}{grams(Math.abs(u.grams), 1)}</td>
              <td style="width:40px"><button class="btn ghost icon sm" title={t('Zurücknehmen')} onclick={async () => { if (await app.confirm(t('Buchung zurücknehmen?'), t('Die Menge wird der Spule wieder gutgeschrieben. Wurde sie danach gewogen, bleibt der gewogene Rest.'), t('Zurücknehmen'))) app.run('usage.delete', { id: u.id, revert: true }) }}><Icon name="refresh" size={14} /></button></td>
            </tr>
          {:else}
            <tr><td colspan="6" class="muted">{t('Keine Buchungen in diesem Zeitraum.')}</td></tr>
          {/each}
        </tbody>
      </table>
    {/if}
  </div>
</section>

{#if menu}<ContextMenu {...menu} onclose={() => (menu = null)} />{/if}
{#if viewer}<MediaViewer {...viewer} onclose={() => (viewer = null)} />{/if}

<style>
  .tst {
    display: inline-flex;
    align-items: center;
    gap: 5px;
    color: var(--accent-text, var(--muted));
  }
  .tston {
    color: var(--accent-text, var(--accent));
    background: var(--raised);
  }
  .tstgap {
    width: 30px;
  }
  .why {
    align-self: flex-start;
    padding: 1px 9px;
    border-radius: 20px;
    border: 1px dashed var(--line-2);
    background: none;
    color: var(--muted);
  }
  .why:hover {
    color: var(--text);
  }
  .why.set {
    border: 1px solid color-mix(in oklab, var(--bad) 40%, var(--line));
    color: var(--bad);
  }
  .why-list .rn {
    width: 210px;
    flex: none;
  }
  .wbar {
    width: 160px;
    flex: none;
    height: 8px;
    border-radius: 5px;
    background: var(--bg-2);
    overflow: hidden;
  }
  .wbar i {
    display: block;
    height: 100%;
    background: var(--bad);
  }
  .wbar i.none {
    background: var(--line-2);
  }
  .jerr {
    display: inline-flex;
    align-items: center;
    gap: 5px;
    color: var(--bad);
    line-height: 1.35;
  }
  .media {
    display: flex;
    justify-content: flex-end;
    gap: 6px;
    flex: none;
    width: 268px;
  }
  .mthumb {
    position: relative;
    width: 72px;
    height: 54px;
    border-radius: var(--r-sm);
    border: 1px solid var(--line);
    background: #0b0d10;
    color: #fff;
    display: grid;
    place-items: center;
    overflow: hidden;
    cursor: zoom-in;
    padding: 0;
  }
  .mthumb.vid {
    cursor: pointer;
    background: color-mix(in oklab, var(--accent) 14%, #0b0d10);
    color: var(--accent);
  }
  .mthumb img {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    object-fit: cover;
  }
  .mthumb .ml {
    position: absolute;
    left: 0;
    right: 0;
    bottom: 0;
    font-size: 10px;
    line-height: 1;
    padding: 3px 4px;
    color: #fff;
    background: linear-gradient(transparent, rgb(0 0 0 / 0.75));
    text-align: left;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .mthumb:hover {
    border-color: var(--accent);
  }
  .mmore {
    width: 34px;
    border-radius: var(--r-sm);
    border: 1px dashed var(--line-2);
    background: transparent;
    color: var(--muted);
    cursor: pointer;
  }
  .vsum {
    margin: 0 0 10px;
  }
  .vids {
    list-style: none;
    margin: 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .vrow {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 8px 12px 8px 8px;
  }
  .vplay {
    position: relative;
    width: 96px;
    height: 54px;
    flex: none;
    border-radius: var(--r-sm);
    border: 1px solid var(--line);
    background: #0b0d10;
    overflow: hidden;
    padding: 0;
    cursor: pointer;
  }
  .vplay img {
    width: 100%;
    height: 100%;
    object-fit: contain;
    opacity: 0.55;
  }
  .vplay .pl {
    position: absolute;
    inset: 0;
    display: grid;
    place-items: center;
    color: #fff;
  }
  .vplay:hover {
    border-color: var(--accent);
  }
  .rdot {
    width: 7px;
    height: 7px;
    border-radius: 50%;
    background: currentColor;
  }
  .rate {
    display: flex;
    gap: 2px;
    width: 54px;
    flex: none;
  }
  .rate button {
    display: grid;
    place-items: center;
    width: 26px;
    height: 26px;
    border-radius: 50%;
    border: 1px solid var(--line);
    background: transparent;
    color: var(--faint);
    cursor: pointer;
  }
  .rate button:hover {
    color: var(--text);
  }
  .rate .good.on {
    background: var(--ok);
    border-color: var(--ok);
    color: #fff;
  }
  .rate .bad.on {
    background: var(--bad);
    border-color: var(--bad);
    color: #fff;
  }
  .kpi .faint {
    display: block;
  }
  .narrow {
    width: auto;
  }
  .jobs {
    list-style: none;
    margin: 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .job {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 10px 14px 10px 10px;
    border-radius: var(--r-md);
  }
  .th {
    width: 64px;
    height: 64px;
    border-radius: var(--r-sm);
    background: var(--bg-2);
    display: grid;
    place-items: center;
    overflow: hidden;
    color: var(--faint);
    flex: none;
  }
  .th img {
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  .main {
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .fil {
    display: flex;
    gap: 6px;
    flex-wrap: wrap;
    margin-top: 3px;
  }
  .fchip {
    display: inline-flex;
    align-items: center;
    gap: 5px;
    height: 22px;
    padding: 0 8px 0 5px;
    border-radius: 99px;
    font-size: 12px;
    background: var(--bg-2);
    border: 1px solid var(--line);
    cursor: pointer;
  }
  .fchip:disabled {
    cursor: default;
  }
  .job > .badge {
    width: 112px;
    flex: none;
    justify-content: center;
  }
  .g {
    width: 70px;
    text-align: right;
    font-weight: 650;
  }
  .booked {
    width: 78px;
    display: inline-flex;
    gap: 4px;
    align-items: center;
  }
  .kpis {
    display: grid;
    grid-template-columns: repeat(6, 1fr);
    gap: 12px;
    margin-bottom: 16px;
  }
  .kpi {
    padding: 14px 16px;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .kpi strong {
    font-size: 28px;
  }
  .kpi small {
    font-size: 15px;
    color: var(--muted);
  }
  .charts {
    display: grid;
    grid-template-columns: 1.4fr 1fr;
    gap: 16px;
  }
  .card {
    padding: 16px 18px;
  }
  .card h2 {
    margin-bottom: 14px;
  }
  .mchart {
    display: flex;
    align-items: flex-end;
    gap: 8px;
    height: 200px;
  }
  .mc {
    flex: 1;
    height: 100%;
    display: flex;
    flex-direction: column;
    justify-content: flex-end;
    align-items: center;
    gap: 4px;
  }
  .mc i {
    display: block;
    width: 100%;
    max-width: 42px;
    min-height: 2px;
    border-radius: 4px 4px 0 0;
    background: var(--accent);
  }
  .hb,
  .famlist {
    list-style: none;
    margin: 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .hb li,
  .famlist li {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .mn {
    width: 80px;
    flex: none;
    font-weight: 600;
  }
  .hb .bar {
    height: 8px;
  }
  .famstrip {
    display: flex;
    height: 26px;
    border-radius: 6px;
    overflow: hidden;
    gap: 2px;
    margin-bottom: 14px;
  }
  .famstrip span {
    flex-basis: 0;
    min-width: 3px;
  }
  .lnk {
    border: 0;
    background: none;
    padding: 0;
    cursor: pointer;
    display: inline-flex;
    gap: 6px;
    align-items: center;
  }
  .plus {
    color: var(--ok);
  }
  .wide {
    grid-column: 1 / -1;
  }
  .ghead {
    display: flex;
    align-items: center;
    gap: 12px;
    justify-content: space-between;
    margin-bottom: 10px;
  }
  .ghead h2 {
    margin: 0;
  }
  .gt {
    width: 100%;
    border-collapse: collapse;
    font-size: 13.5px;
  }
  .gt th {
    text-align: left;
    font-weight: 560;
    color: var(--muted);
    font-size: 12px;
    padding: 0 8px 6px;
  }
  .gt td {
    padding: 7px 8px;
    border-top: 1px solid var(--line);
  }
  .gt .r {
    text-align: right;
  }
  .fail {
    display: inline-block;
    width: 70px;
    height: 6px;
    border-radius: 3px;
    background: var(--hover);
    margin-right: 8px;
    vertical-align: middle;
    overflow: hidden;
  }
  .fail i {
    display: block;
    height: 100%;
    background: var(--muted);
  }
  .fail i.hi {
    background: var(--bad);
  }
  .badc {
    color: var(--bad);
  }
  .rv {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
    gap: 14px;
    margin-bottom: 14px;
  }
  .rv div {
    display: flex;
    flex-direction: column;
  }
  .rv strong {
    font-size: 30px;
    line-height: 1.1;
  }
  .rv small {
    font-size: 15px;
  }
  .facts {
    list-style: none;
    margin: 0;
    padding: 0;
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(360px, 1fr));
    gap: 0 28px;
  }
  .facts li {
    display: grid;
    grid-template-columns: 120px minmax(0, 1fr) auto;
    gap: 10px;
    padding: 7px 0;
    border-top: 1px solid var(--line);
    align-items: baseline;
  }
  .facts strong {
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }
</style>
