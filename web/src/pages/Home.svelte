<script lang="ts">
  import { untrack } from 'svelte'
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import FileThumb from '../lib/components/FileThumb.svelte'
  import { shopUrlFor } from '../lib/filaments'
  import type { FileEntry, Spool } from '../lib/types'
  import { grams, kg, pct, spoolTitle, colorFamily, FAMILY_SWATCH, stageLabel, duration, eta, shortDuration, money, fileStem, lowLimit } from '../lib/util'
  import { t, tn, locale } from '../lib/i18n.svelte'
  import { isConsumption, fileSec } from '../lib/insights'

  let queue = $state<FileEntry[]>([])
  let queueSeq = 0
  let hover = $state<Spool | null>(null)
  // Auch das Programm selbst sortiert um (Fehldruck wieder nach oben)
  const queueOrder = $derived(app.data.settings.queueOrder.join('|'))

  $effect(() => {
    app.filesVersion
    queueOrder
    const my = ++queueSeq
    untrack(() => call<FileEntry[]>('queue.list').then((q) => { if (my === queueSeq) queue = q }).catch(() => {}))
  })

  const famOrder = Object.keys(FAMILY_SWATCH)
  // Das Regal als Farbband: jede Spule so breit wie ihre Restmenge
  const strip = $derived(
    [...app.activeSpools].sort((a, b) => famOrder.indexOf(colorFamily(a.colors[0])) - famOrder.indexOf(colorFamily(b.colors[0])) || a.material.localeCompare(b.material)),
  )
  const total = $derived(app.totalGrams)

  const byMaterial = $derived.by(() => {
    const m = new Map<string, number>()
    for (const s of app.activeSpools) m.set(s.material, (m.get(s.material) ?? 0) + s.remaining)
    return [...m.entries()].sort((a, b) => b[1] - a[1]).slice(0, 7)
  })
  const maxMat = $derived(Math.max(1, ...byMaterial.map((x) => x[1])))

  const days = $derived.by(() => {
    const out: { day: string; g: number; label: string }[] = []
    const map = new Map<string, number>()
    for (const u of app.data.usage) {
      if (!isConsumption(u)) continue
      const d = u.at.slice(0, 10)
      map.set(d, (map.get(d) ?? 0) + u.grams)
    }
    const now = new Date()
    for (let i = 29; i >= 0; i--) {
      // Kalendertage: der Tag der Zeitumstellung hat 23 oder 25 Stunden
      const d = new Date(now.getFullYear(), now.getMonth(), now.getDate() - i)
      const key = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
      out.push({ day: key, g: Math.max(0, map.get(key) ?? 0), label: d.toLocaleDateString(locale(), { day: 'numeric', month: 'short' }) })
    }
    return out
  })
  const used30 = $derived(days.reduce((a, d) => a + d.g, 0))
  const maxDay = $derived(Math.max(1, ...days.map((d) => d.g)))
  const value = $derived(app.activeSpools.reduce((a, s) => a + (s.price != null ? (s.price * s.remaining) / s.netWeight : 0), 0))
  const hasPrices = $derived(app.activeSpools.some((s) => s.price != null))

  const lows = $derived([...app.lowStock].sort((a, b) => a.remaining - b.remaining).slice(0, 6))
  /** „Bald leer“ nach dem Verbrauch, nur wenn die Prognose auf die Einkaufsliste soll; je Sorte die leerste Spule. */
  const soonAll = $derived(
    app.data.settings.forecastToCart ? app.soonEmpty.map((f) => ({ f, s: [...f.spools].sort((a, b) => a.remaining - b.remaining)[0] })) : [],
  )
  const soon = $derived(soonAll.slice(0, Math.max(0, 6 - lows.length)))
  const weeks = (d: number) => (d < 1 ? t('heute') : d < 14 ? tn(Math.round(d), 'in {n} Tag', 'in {n} Tagen') : t('in {n} Wochen', { n: Math.round(d / 7) }))
  const running = $derived(app.printerList.filter((p) => p.link === 'online' && ['RUNNING', 'PAUSE', 'PREPARE'].includes(p.stage)))
  const queueTime = $derived(queue.reduce((a, q) => a + fileSec(q), 0))

  function jobThumb(printerId: string) {
    return app.data.jobs.filter((j) => j.printerId === printerId && j.result === 'running').at(-1)?.thumb
  }

  const hasLibrary = $derived(app.roots.some((r) => r.kind === 'library' && r.count > 0))
  const showSetup = $derived(!app.data.settings.onboarded && (app.data.spools.length === 0 || app.data.printers.length === 0 || !hasLibrary))

  /** Einkaufsliste: knappe Spulen, gleiche Sorte nur einmal, mit Shop-Link. */
  async function copyShoppingList() {
    const seen = new Set<string>()
    const lines: string[] = []
    const forecast = new Set(soonAll.map((x) => x.s.id))
    for (const s of [...app.lowStock, ...soonAll.map((x) => x.s)]) {
      const key = `${s.brand}|${s.material}|${s.variant}|${s.colorName}`.toLowerCase()
      if (seen.has(key)) continue
      seen.add(key)
      // Liegt dieselbe Sorte noch voll im Regal, muss nichts gekauft werden. Die Prognose rechnet die Ersatzspulen
      // schon mit ein: was sie meldet, wird auch mit ihnen knapp
      const spare = !forecast.has(s.id) && app.activeSpools.some((o) => o.id !== s.id && `${o.brand}|${o.material}|${o.variant}|${o.colorName}`.toLowerCase() === key && o.remaining >= o.netWeight * 0.5)
      if (spare) continue
      lines.push(`- ${[s.brand, spoolTitle(s), s.colorName].filter(Boolean).join(' ')} (${t('noch {g}', { g: grams(s.remaining) })}): ${shopUrlFor(s).url}`)
    }
    if (!lines.length) return app.toast(t('Von allen knappen Sorten liegt noch eine volle Spule da'), 'info')
    await navigator.clipboard.writeText(`${t('Filament nachkaufen')}\n${lines.join('\n')}`)
    app.toast(tn(lines.length, '{n} Sorte in der Zwischenablage', '{n} Sorten in der Zwischenablage'), 'ok')
  }
</script>

<section class="page">
  <div class="page-body home">
    <!-- Regal -->
    <div class="shelf">
      <div class="head">
        <div>
          <h1 class="big"><span class="display-num">{kg(total)}</span> {t('kg Filament')}</h1>
          <p class="muted">
            {tn(app.activeSpools.length, '{n} Spule im Bestand', '{n} Spulen im Bestand')}{#if hasPrices}{t(', Restwert {v}', { v: money(value, app.data.settings.currency) })}{/if}{#if used30 > 0}{t(', {g} verdruckt in 30 Tagen', { g: grams(used30) })}{/if}
          </p>
        </div>
        <button class="btn" onclick={() => app.go('spools')}>{t('Alle Spulen')}</button>
        <button class="btn primary" onclick={() => app.newSpool()}><Icon name="plus" size={16} /> {t('Spule')}</button>
      </div>

      {#if strip.length}
        <div class="strip" role="list" onmouseleave={() => (hover = null)}>
          {#each strip as s (s.id)}
            <button
              class="band"
              role="listitem"
              style:flex-grow={Math.max(s.remaining, total * 0.004)}
              style:--c={s.colors[0]}
              style:--c2={s.colors[1] ?? s.colors[0]}
              class:multi={s.colors.length > 1}
              class:low={s.remaining < lowLimit(s, app.data.settings)}
              onmouseenter={() => (hover = s)}
              onclick={() => app.openSpool(s.id)}
              aria-label="{t(s.colorName)} {spoolTitle(s)}, {grams(s.remaining)}"
            ></button>
          {/each}
        </div>
        <div class="legend">
          {#if hover}
            <span class="swatch" style:background={hover.colors[0]}></span>
            <strong>#{hover.number} {t(hover.colorName)}</strong>
            <span class="muted">{[hover.brand, spoolTitle(hover)].filter(Boolean).join(' ')}</span>
            <span class="num">{grams(hover.remaining)}</span>
            {#if app.slotOf(hover.id)}<span class="badge accent">{app.slotOf(hover.id)?.slot}</span>{:else if hover.location}<span class="badge">{hover.location}</span>{/if}
          {:else}
            <span class="faint">{t('Jeder Streifen ist eine Spule, so breit wie das, was noch drauf ist.')}</span>
          {/if}
        </div>
      {:else}
        <div class="strip empty-strip"><span class="faint">{t('Hier erscheint dein Filament als Farbband, sobald Spulen angelegt sind.')}</span></div>
      {/if}
    </div>

    {#if app.pendingReviews.length}
      <button class="review panel" onclick={() => (app.bookDialog = { jobId: app.pendingReviews[0].id })}>
        <Icon name="check" size={18} />
        <span class="grow"><strong>{tn(app.pendingReviews.length, 'Ein Druck wartet auf die Verbrauchsbuchung', '{n} Drucke warten auf die Verbrauchsbuchung')}</strong><br /><span class="muted small">{app.pendingReviews[0].endOpen ? t('Wurde „{name}“ fertig?', { name: app.pendingReviews[0].name }) : t('„{name}“ zuerst', { name: app.pendingReviews[0].name })}</span></span>
        <span class="btn sm primary">{app.pendingReviews[0].endOpen ? t('Klären') : t('Jetzt buchen')}</span>
      </button>
    {/if}

    {#if app.maintDue.length}
      <button class="review panel" onclick={() => app.go('printers')}>
        <Icon name="settings" size={18} />
        <span class="grow"><strong>{tn(app.maintDue.length, 'Eine Wartung ist fällig', '{n} Wartungen sind fällig')}</strong><br /><span class="muted small">{app.maintDue.map((m) => t(m.name)).slice(0, 3).join(', ')}</span></span>
        <span class="btn sm">{t('Ansehen')}</span>
      </button>
    {/if}

    {#if app.dryDue.length}
      <button class="review panel" onclick={() => app.openSpool(app.dryDue[0].id)}>
        <Icon name="drop" size={18} />
        <span class="grow"><strong>{tn(app.dryDue.length, 'Eine Spule sollte getrocknet werden', '{n} Spulen sollten getrocknet werden')}</strong><br /><span class="muted small">{app.dryDue.slice(0, 3).map((s) => `${t(s.colorName)} ${s.material}`.trim()).join(', ')}{app.dryDue.length > 3 ? ' …' : ''}</span></span>
        <span class="btn sm">{t('Ansehen')}</span>
      </button>
    {/if}

    {#if showSetup}
      <div class="setup panel">
        <div class="sh">
          <h2>{t('Einrichten in drei Schritten')}</h2>
          <button class="btn sm ghost" onclick={() => app.saveSettings({ onboarded: true })}>{t('Ausblenden')}</button>
        </div>
        <div class="steps">
          <button class="step" class:done={hasLibrary} onclick={() => app.go('settings')}>
            <span class="n display-num">1</span>
            <span><strong>{t('Dateiordner festlegen')}</strong><br /><span class="muted small">{t('Wo deine 3MF- und STL-Dateien liegen. Warteschlange und Archiv kommen daneben.')}</span></span>
          </button>
          <button class="step" class:done={app.data.spools.length > 0} onclick={() => app.newSpool()}>
            <span class="n display-num">2</span>
            <span><strong>{t('Spulen anlegen')}</strong><br /><span class="muted small">{t('Einmal erfassen, dann rechnet der Materialmanager mit. Bambu-Spulen mit RFID erkennt er im AMS selbst.')}</span></span>
          </button>
          <button class="step" class:done={app.data.printers.length > 0} onclick={() => app.go('printers')}>
            <span class="n display-num">3</span>
            <span><strong>{t('Drucker verbinden')}</strong><br /><span class="muted small">{t('Optional, im LAN ohne Cloud. Bringt Live-Status, AMS-Belegung und automatische Buchung.')}</span></span>
          </button>
        </div>
      </div>
    {/if}

    <div class="row2">
      <!-- Drucker -->
      <div class="panel card">
        <div class="section-title"><h2>{t('Drucker')}</h2><button class="btn sm ghost" onclick={() => app.go('printers')}>{t('Öffnen')}</button></div>
        {#if app.printerList.length === 0}
          <p class="muted">{t('Noch kein Drucker verbunden.')}</p>
          <button class="btn sm" onclick={() => app.go('printers')}><Icon name="plus" size={15} /> {t('Drucker verbinden')}</button>
        {:else}
          {#each app.printerList as p (p.id)}
            {@const busy = ['RUNNING', 'PAUSE', 'PREPARE'].includes(p.stage) && p.link === 'online'}
            <button class="pr" onclick={() => { app.printerTab = p.id; app.go('printers') }}>
              <div class="pth">
                {#if busy && jobThumb(p.id)}<img src={jobThumb(p.id)} alt="" />{:else}<Icon name="printer" size={26} stroke={1.3} />{/if}
              </div>
              <div class="grow pinfo">
                <span class="muted small">{p.name}, {p.link === 'online' ? stageLabel(p.stage) : t('offline')}</span>
                <strong class="ellipsis">{busy ? fileStem(p.file) : p.link === 'online' ? t('Bereit') : p.linkError ?? t('Nicht verbunden')}</strong>
                {#if busy}
                  <div class="bar"><i style:width="{p.percent}%"></i></div>
                  <span class="muted small num">{t('{p} %, noch {d}, fertig {eta}', { p: p.percent, d: duration(p.remainingMin * 60), eta: eta(p.remainingMin) })}</span>
                {/if}
              </div>
              {#if p.link === 'online'}
                <div class="minis">
                  {#each [...p.ams.flatMap((a) => a.trays), ...p.external.filter((x) => x.manual)].slice(0, 9) as tray}
                    <span class="ms" style:background={tray.empty ? 'transparent' : tray.color} class:empty={tray.empty} class:act={tray.active}></span>
                  {/each}
                </div>
              {/if}
            </button>
          {/each}
        {/if}
      </div>

      <!-- Warteschlange -->
      <div class="panel card">
        <div class="section-title">
          <h2>{t('Als Nächstes')}</h2>
          {#if queue.length}<span class="muted small num">{t('{n} in der Warteschlange, {d}', { n: queue.length, d: duration(queueTime) })}</span>{/if}
          <button class="btn sm ghost" onclick={() => app.go('queue')}>{t('Öffnen')}</button>
        </div>
        {#if queue.length === 0}
          <p class="muted">{t('Nichts eingereiht. Ziehe 3MF-Dateien einfach ins Fenster.')}</p>
        {:else}
          <div class="next">
            {#each queue.slice(0, 4) as q, i (q.path)}
              <button class="nx" onclick={() => app.go('queue')} title={q.name}>
                <div class="nimg"><FileThumb entry={q} /><span class="pos">{i + 1}</span></div>
                <span class="ellipsis small">{fileStem(q.name)}</span>
                <span class="faint small num">{shortDuration(fileSec(q))}</span>
              </button>
            {/each}
          </div>
        {/if}
      </div>
    </div>

    <div class="row3">
      <!-- Knapp -->
      <div class="panel card">
        <div class="section-title">
          <h2>{t('Wird knapp')}</h2>
          {#if app.lowStock.length || soon.length}
            <button class="btn ghost sm" title={t('Einkaufsliste in die Zwischenablage kopieren')} onclick={copyShoppingList}><Icon name="copy" size={14} /> {t('Liste')}</button>
          {:else}
            <span class="muted small">{t('unter {g}', { g: grams(app.data.settings.lowStockGrams) })}</span>
          {/if}
        </div>
        {#if lows.length === 0 && soon.length === 0}
          <p class="muted">{t('Alles gut gefüllt.')}</p>
        {:else}
          <ul class="lows">
            {#each lows as s (s.id)}
              <li>
                <button onclick={() => app.openSpool(s.id)}>
                  <SpoolGraphic colors={s.colors} pct={pct(s)} size={34} variant={s.variant} />
                  <span class="grow"><strong>{t(s.colorName)}</strong><br /><span class="muted small">{[s.brand, spoolTitle(s)].filter(Boolean).join(' ')}</span></span>
                  <span class="num warnc">{grams(s.remaining)}</span>
                </button>
                <button class="buy" title={t('Nachkaufen: {shop} öffnen', { shop: shopUrlFor(s).label })} aria-label={t('Nachkaufen')} onclick={() => call('app.openUrl', { url: shopUrlFor(s).url })}><Icon name="cart" size={16} /></button>
              </li>
            {/each}
            {#each soon as { f, s } (f.key)}
              <li class="soonrow">
                <button onclick={() => app.openSpool(s.id)} title={t('{w} je Woche verbraucht, noch {r}', { w: grams(f.perDay * 7), r: grams(f.remaining) }) + (f.spools.length > 1 ? t(' auf {n} Spulen', { n: f.spools.length }) : '')}>
                  <SpoolGraphic colors={s.colors} pct={pct(s)} size={34} variant={s.variant} />
                  <span class="grow"><strong>{t(s.colorName)}</strong><br /><span class="muted small">{[s.brand, spoolTitle(s)].filter(Boolean).join(' ')}</span></span>
                  <span class="soonc small">{t('leer {when}', { when: weeks(f.days ?? 0) })}</span>
                </button>
                <button class="buy" title={t('Nachkaufen: {shop} öffnen', { shop: shopUrlFor(s).label })} aria-label={t('Nachkaufen')} onclick={() => call('app.openUrl', { url: shopUrlFor(s).url })}><Icon name="cart" size={16} /></button>
              </li>
            {/each}
          </ul>
          {#if app.lowStock.length > lows.length}
            <button class="btn sm ghost" onclick={() => { app.spoolFilter = { low: true }; app.go('spools') }}>{t('Alle {n} anzeigen', { n: app.lowStock.length })}</button>
          {/if}
        {/if}
      </div>

      <!-- Verbrauch -->
      <div class="panel card">
        <div class="section-title"><h2>{t('Verbrauch')}</h2><span class="muted small num">{t('30 Tage, {g}', { g: grams(used30) })}</span></div>
        <div class="chart" role="img" aria-label={t('Verbrauch pro Tag in den letzten 30 Tagen')}>
          {#each days as d}
            <div class="col" title="{d.label}: {grams(d.g)}"><i style:height="{(d.g / maxDay) * 100}%"></i></div>
          {/each}
        </div>
        <div class="axis faint small"><span>{days[0].label}</span><span>{t('heute')}</span></div>
      </div>

      <!-- Material -->
      <div class="panel card">
        <div class="section-title"><h2>{t('Nach Material')}</h2></div>
        {#if byMaterial.length === 0}
          <p class="muted">{t('Noch keine Daten.')}</p>
        {:else}
          <ul class="mats">
            {#each byMaterial as [m, g]}
              <li>
                <button onclick={() => { app.spoolFilter = { material: m }; app.go('spools') }}>
                  <span class="mn">{m}</span>
                  <span class="grow bar"><i style:width="{(g / maxMat) * 100}%"></i></span>
                  <span class="num muted">{kg(g)} kg</span>
                </button>
              </li>
            {/each}
          </ul>
        {/if}
      </div>
    </div>
  </div>
</section>

<style>
  .home {
    padding-top: 26px;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .shelf {
    padding: 4px 0 6px;
  }
  .head {
    display: flex;
    align-items: flex-end;
    gap: 10px;
    margin-bottom: 18px;
  }
  .head > div {
    margin-right: auto;
  }
  .head p {
    margin: 6px 0 0;
  }
  h1.big {
    font-size: 40px;
    font-weight: 600;
    font-variation-settings: 'wdth' 80;
  }
  h1.big .display-num {
    font-size: 58px;
    letter-spacing: -0.035em;
  }
  .strip {
    display: flex;
    gap: 2px;
    height: 112px;
    border-radius: var(--r-md);
    overflow: hidden;
    background: var(--bg-2);
  }
  .band {
    flex-basis: 0;
    min-width: 3px;
    border: 0;
    padding: 0;
    cursor: pointer;
    background:
      repeating-linear-gradient(0deg, rgb(255 255 255 / 0.06) 0 2px, rgb(0 0 0 / 0.07) 2px 4px),
      linear-gradient(90deg, rgb(255 255 255 / 0.18), transparent 40%, rgb(0 0 0 / 0.22)),
      var(--c);
    transition: transform 0.15s var(--ease), filter 0.15s;
    transform-origin: bottom;
  }
  .band.multi {
    background:
      repeating-linear-gradient(0deg, rgb(255 255 255 / 0.06) 0 2px, rgb(0 0 0 / 0.07) 2px 4px),
      linear-gradient(180deg, var(--c), var(--c2));
  }
  .band:hover {
    transform: scaleY(1.06);
    filter: brightness(1.12);
  }
  .band.low {
    opacity: 0.55;
  }
  .empty-strip {
    display: grid;
    place-items: center;
    border: 1px dashed var(--line-2);
  }
  .legend {
    display: flex;
    align-items: center;
    gap: 10px;
    min-height: 34px;
    padding-top: 10px;
  }
  .review {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 12px 16px;
    text-align: left;
    cursor: pointer;
    border-color: color-mix(in oklab, var(--accent) 45%, var(--line));
    color: var(--accent-text);
  }
  .review strong {
    color: var(--text);
  }
  .setup {
    padding: 18px 20px;
  }
  .sh {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-bottom: 14px;
  }
  .steps {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    gap: 12px;
  }
  .step {
    display: flex;
    gap: 14px;
    padding: 14px;
    border-radius: var(--r-md);
    border: 1px solid var(--line);
    background: var(--bg-2);
    text-align: left;
    cursor: pointer;
    align-items: flex-start;
  }
  .step:hover {
    border-color: var(--line-2);
  }
  .step .n {
    font-size: 30px;
    line-height: 1;
    color: var(--accent-text);
  }
  .step.done .n {
    color: var(--ok);
  }
  .step.done strong {
    text-decoration: line-through;
    text-decoration-color: var(--muted);
  }
  .row2 {
    display: grid;
    grid-template-columns: 1.15fr 1fr;
    gap: 16px;
  }
  .row3 {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    gap: 16px;
  }
  .card {
    padding: 16px 18px;
    min-width: 0;
  }
  .card p {
    margin: 0 0 10px;
  }
  .pr {
    display: flex;
    align-items: center;
    gap: 14px;
    width: 100%;
    padding: 8px 0;
    border: 0;
    background: none;
    text-align: left;
    cursor: pointer;
  }
  .pr + .pr {
    border-top: 1px solid var(--line);
  }
  .pth {
    width: 76px;
    height: 76px;
    border-radius: var(--r-sm);
    background: var(--bg-2);
    display: grid;
    place-items: center;
    overflow: hidden;
    color: var(--faint);
    flex: none;
  }
  .pth img {
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  .pinfo {
    display: flex;
    flex-direction: column;
    gap: 4px;
    min-width: 0;
  }
  .pinfo strong {
    font-size: 15px;
  }
  .minis {
    display: grid;
    grid-template-columns: repeat(3, 14px);
    gap: 4px;
  }
  .ms {
    width: 14px;
    height: 14px;
    border-radius: 50%;
    box-shadow: inset 0 0 0 1px rgb(127 127 127 / 0.4);
  }
  .ms.empty {
    box-shadow: inset 0 0 0 1px var(--line-2);
  }
  .ms.act {
    outline: 2px solid var(--accent);
    outline-offset: 1px;
  }
  .next {
    display: grid;
    grid-template-columns: repeat(4, 1fr);
    gap: 10px;
  }
  .nx {
    display: flex;
    flex-direction: column;
    gap: 4px;
    border: 0;
    background: none;
    padding: 0;
    cursor: pointer;
    text-align: left;
    min-width: 0;
  }
  .nimg {
    position: relative;
    aspect-ratio: 1;
    border-radius: var(--r-sm);
    background: var(--bg-2);
    border: 1px solid var(--line);
    overflow: hidden;
  }
  .pos {
    position: absolute;
    top: 5px;
    left: 6px;
    font-family: var(--font-display);
    font-weight: 700;
    font-size: 15px;
    color: var(--muted);
  }
  .lows,
  .mats {
    list-style: none;
    margin: 0;
    padding: 0;
  }
  .lows button,
  .mats button {
    display: flex;
    align-items: center;
    gap: 12px;
    width: 100%;
    padding: 6px 0;
    border: 0;
    background: none;
    text-align: left;
    cursor: pointer;
  }
  .lows li {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .lows .buy {
    width: 32px;
    height: 32px;
    flex: none;
    justify-content: center;
    padding: 0;
    border-radius: var(--r-sm);
    color: var(--muted);
  }
  .lows .buy:hover {
    background: var(--hover);
    color: var(--accent-text);
  }
  .warnc {
    color: var(--warn);
    font-weight: 650;
  }
  .chart {
    display: flex;
    align-items: flex-end;
    gap: 3px;
    height: 120px;
    padding-top: 6px;
  }
  .col {
    flex: 1;
    height: 100%;
    display: flex;
    align-items: flex-end;
  }
  .col i {
    display: block;
    width: 100%;
    min-height: 2px;
    border-radius: 3px 3px 0 0;
    background: var(--accent);
    opacity: 0.85;
  }
  .col:hover i {
    opacity: 1;
  }
  .axis {
    display: flex;
    justify-content: space-between;
    margin-top: 6px;
  }
  .mn {
    width: 74px;
    flex: none;
    font-weight: 600;
  }
  .mats .bar {
    height: 8px;
  }
  .soonc {
    color: var(--warn);
    white-space: nowrap;
  }
</style>
