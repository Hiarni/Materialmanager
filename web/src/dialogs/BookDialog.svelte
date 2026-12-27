<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import type { FileEntry, JobFilament, ModelInfo, PrintJob } from '../lib/types'
  import { matchStock } from '../lib/match'
  import { grams, duration, fileStem, pct, spoolTitle, localIso } from '../lib/util'
  import { t } from '../lib/i18n.svelte'

  const req = app.bookDialog!
  let job = $state<PrintJob | null>(req.jobId ? ($state.snapshot(app.data.jobs.find((j) => j.id === req.jobId)) as PrintJob) ?? null : null)
  let info = $state<ModelInfo | null>(null)
  let entry = $state<FileEntry | null>(null)
  let plate = $state(1)
  let copies = $state(1)
  let result = $state<'finished' | 'failed'>('finished')
  let printedPct = $state(100)
  let rows = $state<JobFilament[]>(job?.filaments.map((f) => ({ ...f })) ?? [])
  let archiveAfter = $state(true)
  let busy = $state(false)
  let readError = $state('')

  // Nach einem Stromausfall fortgesetzt: gebucht wird erst am Ende
  $effect(() => {
    if (job && job.result !== 'running' && app.data.jobs.find((j) => j.id === job!.id)?.result === 'running') {
      app.toast(t('Der Druck läuft wieder. Gebucht wird, wenn er fertig ist.'), 'info')
      app.bookDialog = null
    }
  })

  const spools = $derived(app.data.spools.filter((s) => s.status !== 'archived').sort((a, b) => a.material.localeCompare(b.material) || a.colorName.localeCompare(b.colorName)))

  if (req.path) {
    call<{ entry: FileEntry; info: ModelInfo }>('files.details', { path: req.path }).then((d) => {
      entry = d.entry
      info = d.info
      archiveAfter = d.entry.location === 'queue'
      plate = (d.info.plates.find((p) => p.sliced) ?? d.info.plates[0])?.index ?? 1
      fill()
    }).catch((e) => { readError = e?.message ?? String(e) })
  }

  function fill() {
    const p = info?.plates.find((x) => x.index === plate)
    const needs = (p?.filaments ?? []).filter((f) => f.grams > 0)
    const m = matchStock(needs, app.data.spools)
    rows = needs.map((f, i) => ({
      index: f.id,
      type: f.type,
      color: f.color,
      grams: Math.round(f.grams * 10) / 10,
      spoolId: m[i].close ? m[i].spool?.id ?? null : null,
      slot: null,
    }))
  }

  // Leeres Feld, 0 oder 2,5 Kopien und Prozent über 100 nicht so buchen, wie getippt
  const n = $derived(Math.min(99, Math.max(1, Math.round(Number(copies) || 1))))
  const share = $derived(Math.min(100, Math.max(0, Number(printedPct) || 0)))
  const factor = $derived((req.path ? n : 1) * (result === 'failed' && req.path ? share / 100 : 1))
  // Nur, was auch abgezogen wird: Zeilen ohne Spule bucht niemand
  const total = $derived(rows.reduce((a, r) => a + (r.spoolId ? r.grams * factor : 0), 0))
  const unassigned = $derived(rows.filter((r) => !r.spoolId && r.grams > 0).length)

  function addRow() {
    rows.push({ index: rows.length + 1, type: '', color: '#888888', grams: 0, spoolId: null, slot: null })
  }

  // Druck schon angelegt, nur das Archivieren ging schief: beim nächsten Klick nicht noch einmal buchen
  let added = false
  let bookedTotal = 0

  async function book() {
    busy = true
    try {
      const filaments = rows.map((r) => ({ ...r, grams: Math.round(r.grams * factor * 10) / 10 }))
      if (job) {
        await call('jobs.book', { id: job.id, filaments })
      } else if (req.path && entry) {
        const now = new Date()
        const sec = Math.round((info?.plates.find((p) => p.index === plate)?.printSec ?? 0) * factor)
        if (!added) await call('jobs.add', {
          name: fileStem(entry.name) + (n > 1 ? ` (${n}×)` : ''),
          filePath: req.path,
          printerId: null,
          startedAt: localIso(new Date(now.getTime() - sec * 1000)),
          endedAt: localIso(now),
          durationSec: sec || null,
          result,
          plate,
          thumb: null,
          filaments,
          booked: false,
          note: 'Von Hand erfasst',
        })
        if (!added) bookedTotal = total
        added = true
        if (archiveAfter && entry.location !== 'archive') {
          await call('queue.archive', { path: req.path })
          // Das Seitenfenster zeigte sonst weiter den alten Platz der Datei
          if (app.fileDrawer === req.path) app.fileDrawer = null
        }
      }
      const g = added ? bookedTotal : total
      app.toast(g > 0 ? t('{g} gebucht', { g: grams(g) }) : t('Druck erfasst'), 'ok')
      app.bookDialog = null
    } catch (e) {
      app.error(e)
    } finally {
      busy = false
    }
  }

  async function skip() {
    if (job) await app.run('jobs.skip', { id: job.id })
    app.bookDialog = null
  }

  const title = $derived(job ? t('Verbrauch buchen: {name}', { name: job.name }) : entry ? t('Gedruckt: {name}', { name: fileStem(entry.name) }) : t('Verbrauch buchen'))
</script>

<Modal {title} subtitle={job ? t('{result} nach {d}. Prüfe Mengen und Spulen, dann buchen.', { result: job.result === 'finished' ? t('Fertig') : job.result === 'failed' ? t('Fehlgeschlagen') : t('Abgebrochen'), d: duration(job.durationSec) }) : t('Der Verbrauch wird von den gewählten Spulen abgezogen.')} width={680} onclose={() => (app.bookDialog = null)}>
  {#if req.path && info}
    <div class="opts">
      {#if info.plates.filter((p) => p.sliced).length > 1}
        <label class="field">
          <span>{t('Platte')}</span>
          <select class="input" bind:value={plate} onchange={fill}>
            {#each info.plates.filter((p) => p.sliced) as p}<option value={p.index}>{t('Platte {n}', { n: p.index })}{p.name ? `: ${p.name}` : ''} ({grams(p.grams)})</option>{/each}
          </select>
        </label>
      {/if}
      <label class="field">
        <span>{t('Wie oft gedruckt')}</span>
        <input class="input num" type="number" min="1" max="99" bind:value={copies} />
      </label>
      <label class="field">
        <span>{t('Ergebnis')}</span>
        <select class="input" bind:value={result}>
          <option value="finished">{t('Fertig')}</option>
          <option value="failed">{t('Abgebrochen oder misslungen')}</option>
        </select>
      </label>
      {#if result === 'failed'}
        <label class="field">
          <span>{t('Gedruckt bis')}</span>
          <div class="input-group"><input class="input num" type="number" min="0" max="100" bind:value={printedPct} /><span class="unit">%</span></div>
        </label>
      {/if}
    </div>
  {:else if req.path && readError}
    <div class="empty"><Icon name="alert" size={26} /><p>{t('Die Datei ist nicht lesbar: {error}', { error: readError })}</p></div>
  {:else if req.path}
    <p class="muted">{t('Datei wird gelesen …')}</p>
  {/if}

  {#if job?.spoolSwitched}
    <p class="muted">{t('Während des Drucks wurde die Spule gewechselt. Teile die Menge auf die Spulen auf.')}</p>
  {/if}
  {#if job && !job.startedByApp && !job.fileFetched && job.filaments.some((f) => f.grams > 0)}
    <p class="muted">{t('Die gedruckte Datei ließ sich nicht vom Drucker laden. Die Mengen stammen aus der gleichnamigen Datei auf dem PC, bitte prüfen.')}</p>
  {/if}
  {#if rows.length === 0 && (job || info)}
    <div class="empty small-empty">
      <p>{t('Für diesen Druck sind keine Filamentmengen bekannt (Datei nicht geslict oder nicht gefunden). Trage die Menge selbst ein.')}</p>
      <button class="btn" onclick={addRow}><Icon name="plus" size={16} /> {t('Spule hinzufügen')}</button>
    </div>
  {:else}
    <ul class="rows">
      {#each rows as r, i}
        {@const sp = r.spoolId ? app.spoolsById.get(r.spoolId) : null}
        <li>
          {#if sp}<SpoolGraphic colors={sp.colors} pct={pct(sp)} size={40} variant={sp.variant} />{:else}<span class="need" style:background={r.color}></span>{/if}
          <div class="grow col">
            <span class="small muted">{r.type || t('Filament')} {rows.length > 1 ? `(${t('Nr. {n}', { n: r.index })})` : ''}</span>
            <select class="input" bind:value={r.spoolId}>
              <option value={null}>{t('Nicht buchen')}</option>
              {#each spools as s}
                <option value={s.id}>#{s.number} {t(s.colorName)} – {[s.brand, spoolTitle(s)].filter(Boolean).join(' ')} ({grams(s.remaining)})</option>
              {/each}
            </select>
          </div>
          <div class="input-group gw">
            <input class="input num" type="number" min="0" step="0.1" bind:value={r.grams} aria-label={t('Gramm')} />
            <span class="unit">g</span>
          </div>
          {#if factor !== 1}<span class="muted small num x">= {grams(r.grams * factor, 1)}</span>{/if}
          <button class="btn ghost icon sm" title={t('Zeile entfernen')} onclick={() => rows.splice(i, 1)}><Icon name="close" size={14} /></button>
        </li>
      {/each}
    </ul>
    <button class="btn sm ghost add" onclick={addRow}><Icon name="plus" size={15} /> {t('Weitere Spule')}</button>
  {/if}

  {#if req.path && entry?.location !== 'archive'}
    <label class="check arch"><input type="checkbox" bind:checked={archiveAfter} /> <span>{t('Datei danach ins Archiv legen')}</span></label>
  {/if}

  {#snippet footer()}
    {#if unassigned}<span class="muted small hint"><Icon name="info" size={14} /> {t('{n} ohne Spule werden nicht gebucht', { n: unassigned })}</span>{/if}
    <span class="grow"></span>
    {#if job}<button class="btn ghost" onclick={skip}>{t('Nicht buchen')}</button>{/if}
    <button class="btn ghost" onclick={() => (app.bookDialog = null)}>{t('Später')}</button>
    <button class="btn primary" disabled={busy || (job ? total <= 0 : !entry)} onclick={book}>{total > 0 ? t('{g} buchen', { g: grams(total, 1) }) : t('Druck erfassen')}</button>
  {/snippet}
</Modal>

<style>
  .opts {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
    gap: 12px;
    margin-bottom: 16px;
  }
  .rows {
    list-style: none;
    padding: 0;
    margin: 0;
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .rows li {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .col {
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .need {
    width: 40px;
    height: 40px;
    border-radius: 50%;
    flex: none;
    box-shadow: inset 0 0 0 1px rgb(127 127 127 / 0.4);
  }
  .gw {
    width: 110px;
    flex: none;
    align-self: flex-end;
  }
  .x {
    width: 70px;
    align-self: flex-end;
    padding-bottom: 9px;
  }
  .add {
    margin-top: 10px;
  }
  .arch {
    margin-top: 16px;
  }
  .hint {
    display: inline-flex;
    gap: 6px;
    align-items: center;
  }
  .small-empty {
    padding: 20px;
  }
</style>
