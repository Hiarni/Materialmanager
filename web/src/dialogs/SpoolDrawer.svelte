<script lang="ts">
  import { app } from '../lib/state.svelte'
  // Doppelklick legt sonst zwei Kopien an
  let duplicating = $state(false)
  import Drawer from '../lib/components/Drawer.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import MountBadge from '../lib/components/MountBadge.svelte'
  import { call } from '../lib/api'
  import { shopUrlFor } from '../lib/filaments'
  import { grams, pct, spoolTitle, date, relative, money, pricePerKg, meters, num, lowLimit, dryState, typedNumber } from '../lib/util'
  import { t, tn, logText } from '../lib/i18n.svelte'
  import { isConsumption } from '../lib/insights'

  let { id }: { id: string } = $props()

  const s = $derived(app.spoolsById.get(id))
  const slot = $derived(s ? app.slotOf(s.id) : null)
  const usage = $derived(app.data.usage.filter((u) => u.spoolId === id).sort((a, b) => b.at.localeCompare(a.at)))
  const used30 = $derived(Math.max(0, usage.filter((u) => isConsumption(u) && Date.now() - new Date(u.at).getTime() < 30 * 86400000).reduce((a, u) => a + u.grams, 0)))
  const prints = $derived(usage.filter((u) => u.kind === 'print').length)
  const mat = $derived(s ? app.info?.catalog.materials.find((m) => m.name.toLowerCase() === s.material.toLowerCase()) : undefined)
  const density = $derived(s?.density ?? mat?.density ?? 1.24)
  const value = $derived(s && s.price != null ? (s.price * s.remaining) / s.netWeight : null)
  // Dieselbe Prognose wie die Spalte „Leer in“ der Spulenliste
  const daysLeft = $derived.by(() => { const d = s ? app.forecastOf(s)?.days : null; return d != null ? Math.round(d) : null })

  const kindLabel: Record<string, string> = { print: t('Druck'), manual: t('Von Hand'), weigh: t('Gewogen'), rfid: t('AMS (RFID)') }
  const dry = $derived(s && app.data.settings.dryReminder ? dryState(s, app.data.settings) : null)

  // Ein Verlauf aus Buchungen, Trocknungen und Ereignissen (Ort, Zustand), neueste zuerst
  type Row = { at: string; kind: 'usage' | 'dry' | 'event'; label: string; text: string; grams?: number; id?: string }
  let filter = $state<'all' | 'usage' | 'dry' | 'event'>('all')
  const rows = $derived.by(() => {
    if (!s) return [] as Row[]
    const r: Row[] = usage.map((u) => ({ at: u.at, kind: 'usage', label: kindLabel[u.kind] ?? u.kind, text: u.note ? logText(u.note) : '–', grams: u.grams, id: u.id }))
    for (const d of s.dryings ?? [])
      r.push({ at: d.at, kind: 'dry', label: t('Getrocknet'), text: [d.temp ? `${d.temp} °C` : '', d.hours ? `${num(d.hours, 1)} h` : '', d.note].filter(Boolean).join(', ') || '–' })
    for (const e of s.log ?? []) r.push({ at: e.at, kind: 'event', label: t('Bestand'), text: logText(e.text) })
    return r.filter((x) => filter === 'all' || x.kind === filter).sort((a, b) => b.at.localeCompare(a.at))
  })

  async function undoDry(at: string) {
    const ok = await app.confirm(t('Trocknen entfernen?'), t('Der Eintrag verschwindet aus dem Verlauf.'), t('Entfernen'), true)
    if (ok && s) await app.run('spools.dryDelete', { id: s.id, at })
  }

  async function consume() {
    if (!s) return
    const v = await app.prompt(t('Verbrauch buchen'), t('Wie viel Gramm wurden verbraucht?'), '', t('Buchen'))
    if (v == null) return
    const g = typedNumber(v)
    if (!isFinite(g) || g === 0) return app.toast(t('Bitte eine Zahl eingeben'), 'warn')
    await app.run('spools.consume', { id: s.id, grams: g, note: 'Von Hand gebucht' }, t('{g} gebucht', { g: grams(g) }))
  }

  async function undo(uid: string) {
    const ok = await app.confirm(t('Buchung zurücknehmen?'), t('Die Menge wird der Spule wieder gutgeschrieben. Wurde sie danach gewogen, bleibt der gewogene Rest.'), t('Zurücknehmen'))
    if (ok) await app.run('usage.delete', { id: uid, revert: true })
  }

  async function remove() {
    if (!s) return
    const ok = await app.confirm(t('Spule löschen?'), t('Die Spule und ihr Verbrauchsverlauf werden entfernt. Leere Spulen besser archivieren, dann bleibt die Statistik erhalten.'), t('Löschen'), true)
    if (!ok) return
    await app.run('spools.delete', { ids: [s.id] }, t('Spule gelöscht'))
    app.spoolDrawer = null
  }
</script>

{#if s}
  <Drawer onclose={() => (app.spoolDrawer = null)} width={460}>
    {#snippet header()}
      <div class="no faint small num">{t('Spule #{n}', { n: s.number })}</div>
    {/snippet}

    <div class="hero">
      <SpoolGraphic colors={s.colors} pct={pct(s)} size={150} variant={s.variant} active={!!slot} refill={s.mount === 'refill' && app.data.settings.refillHighlight !== false} />
      <div class="ht">
        <h2>{s.colorName ? t(s.colorName) : t('Ohne Farbname')}</h2>
        <span class="muted">{[s.brand, spoolTitle(s)].filter(Boolean).join(' ')}</span>
        <div class="big">
          <span class="display-num">{grams(s.remaining)}</span>
          <span class="muted small num">{t('von {g}', { g: grams(s.netWeight) })}, ≈ {num(meters(s.remaining, s.diameter, density))} m</span>
        </div>
        <div class="badges">
          {#if slot}<span class="badge accent"><Icon name="link" size={11} /> {slot.printer}: {slot.slot}</span>{/if}
          {#if s.location && !slot}<span class="badge"><Icon name="pin" size={11} /> {s.location}</span>{/if}
          <MountBadge mount={s.mount} always={s.mount === 'refill'} />
          {#if s.status === 'empty'}<span class="badge bad">{t('leer')}</span>{#if s.keptIn}<span class="badge refill" title={t('Zählt unter „Leere Refill-Spulen“ mit')}><Icon name="refill" size={11} /> {t('gezählt')}</span>{/if}{/if}
          {#if s.status === 'archived'}<span class="badge">{t('archiviert')}</span>{/if}
          {#if s.status === 'active' && s.remaining < lowLimit(s, app.data.settings)}<span class="badge warn">{t('wird knapp')}</span>{/if}
          {#if dry?.due}<span class="badge warn" title={t('Seit {n} Tagen offen oder nicht getrocknet', { n: dry.days })}><Icon name="drop" size={11} /> {t('trocknen')}</span>{/if}
        </div>
      </div>
    </div>

    <div class="actions">
      <button class="btn primary" onclick={() => app.editSpool(s.id)}><Icon name="edit" size={16} /> {t('Bearbeiten')}</button>
      <button class="btn" onclick={() => (app.weighDialog = s.id)}><Icon name="scale" size={16} /> {t('Wiegen')}</button>
      <button class="btn" onclick={consume}><Icon name="minus" size={16} /> {t('Verbrauch')}</button>
      <button class="btn icon" title={t('Getrocknet eintragen')} onclick={() => (app.dryDialog = s.id)}><Icon name="drop" size={16} /></button>
      <button class="btn icon" title={t('Auf die Einkaufsliste')} onclick={() => s && app.toShopping(s.id)}><Icon name="cart" size={16} /></button>
      <button class="btn icon" title={t('Nachkaufen: {shop} öffnen', { shop: shopUrlFor(s).label })} onclick={() => s && call('app.openUrl', { url: shopUrlFor(s).url })}><Icon name="external" size={16} /></button>
      <button class="btn icon" title={t('Etikett drucken')} onclick={() => (app.labelSpools = [s.id])}><Icon name="qr" size={16} /></button>
    </div>

    <div class="stats">
      <div><span class="display-num">{grams(used30)}</span><span class="muted small">{t('in 30 Tagen')}</span></div>
      <div><span class="display-num">{prints}</span><span class="muted small">{t('Drucke')}</span></div>
      <div><span class="display-num">{daysLeft != null ? (daysLeft > 365 ? t('> 1 J') : t('{n} T', { n: daysLeft })) : '–'}</span><span class="muted small">{t('reicht noch')}</span></div>
    </div>

    <h3 class="sub">{t('Angaben')}</h3>
    <dl class="kv">
      <dt>{t('Durchmesser')}</dt><dd>{num(s.diameter, 2)} mm</dd>
      <dt>{t('Gekauft als')}</dt><dd>{s.mount === 'refill' ? t('Refill ohne Spule') : t('Mit Spule')}</dd>
      <dt>{t('Leere Spule')}</dt><dd>{grams(s.spoolWeight)}</dd>
      {#if s.nozzleMin || s.nozzleMax || mat}<dt>{t('Düse')}</dt><dd>{s.nozzleMin ?? mat?.nozzleMin}–{s.nozzleMax ?? mat?.nozzleMax} °C</dd>{/if}
      {#if s.bedTemp || mat}<dt>{t('Druckbett')}</dt><dd>{s.bedTemp ? s.bedTemp + ' °C' : `${mat?.bedMin}–${mat?.bedMax} °C`}</dd>{/if}
      {#if s.price != null}<dt>{t('Preis')}</dt><dd>{money(s.price, app.data.settings.currency)} ({money(pricePerKg(s), app.data.settings.currency)}/kg), {t('Restwert {v}', { v: money(value, app.data.settings.currency) })}</dd>{/if}
      {#if s.purchaseDate}<dt>{t('Gekauft')}</dt><dd>{date(s.purchaseDate)}{#if s.shop}{' '}{t('bei {shop}', { shop: s.shop })}{/if}</dd>{/if}
      {#if s.openedAt}<dt>{t('Geöffnet')}</dt><dd>{date(s.openedAt)}</dd>{/if}
      {#if s.driedAt}<dt>{t('Getrocknet')}</dt><dd>{date(s.driedAt)}{s.dryings?.length ? ` (${s.dryings.length}×)` : ''}</dd>{/if}
      {#if dry}<dt>{t('Feuchte')}</dt><dd class:warn-text={dry.due}>{tn(dry.days, '{n} Tag', '{n} Tage')} {dry.sinceDry ? t('seit dem Trocknen') : t('offen')}{dry.due ? t(', Trocknen empfohlen') : t(', Trocknen ab {n} Tagen', { n: dry.limit })}</dd>{/if}
      <dt>{t('Warngrenze')}</dt><dd>{grams(lowLimit(s, app.data.settings))}{s.lowStock != null ? ` (${t('eigene')})` : ''}</dd>
      {#if s.lot}<dt>{t('Charge')}</dt><dd>{s.lot}</dd>{/if}
      {#if s.tags.length}<dt>{t('Schlagwörter')}</dt><dd>{s.tags.join(', ')}</dd>{/if}
      <dt>{t('Zuletzt benutzt')}</dt><dd>{relative(s.lastUsedAt)}</dd>
      {#if s.checkedAt}<dt>{t('Inventur')}</dt><dd>{date(s.checkedAt)}</dd>{/if}
    </dl>
    {#if s.notes}<p class="notes">{s.notes}</p>{/if}

    <div class="sub-row">
      <h3 class="sub">{t('Verlauf')}</h3>
      <div class="seg mini">
        <button class:on={filter === 'all'} onclick={() => (filter = 'all')}>{t('Alles')}</button>
        <button class:on={filter === 'usage'} onclick={() => (filter = 'usage')}>{t('Verbrauch')}</button>
        <button class:on={filter === 'dry'} onclick={() => (filter = 'dry')}>{t('Trocknen')}</button>
        <button class:on={filter === 'event'} onclick={() => (filter = 'event')}>{t('Bestand')}</button>
      </div>
    </div>
    {#if rows.length === 0}
      <p class="muted small">{filter === 'dry' ? t('Noch nie getrocknet. Mit dem Tropfen oben eintragen.') : t('Noch nichts passiert. Verbrauch kommt automatisch von Drucken oder von Hand über „Verbrauch“.')}</p>
    {:else}
      <ul class="log">
        {#each rows.slice(0, 80) as r, i (r.kind + r.at + (r.id ?? r.text) + '#' + i)}
          <li>
            <span class="k" class:dryk={r.kind === 'dry'}>{r.label}</span>
            <span class="grow ellipsis" title={r.text}>{r.text}<br /><span class="faint small">{date(r.at, true)}</span></span>
            {#if r.grams != null}<span class="num g" class:plus={r.grams < 0}>{r.grams > 0 ? '−' : '+'}{grams(Math.abs(r.grams), 1)}</span>{/if}
            {#if r.kind === 'usage' && r.id}
              <button class="btn ghost icon sm" title={t('Zurücknehmen')} onclick={() => undo(r.id!)}><Icon name="refresh" size={14} /></button>
            {:else if r.kind === 'dry'}
              <button class="btn ghost icon sm" title={t('Eintrag entfernen')} onclick={() => undoDry(r.at)}><Icon name="close" size={14} /></button>
            {/if}
          </li>
        {/each}
      </ul>
    {/if}

    {#snippet footer()}
      <button class="btn sm" disabled={duplicating} onclick={async () => { duplicating = true; try { await app.run('spools.duplicate', { id: s.id, count: 1 }, t('Spule dupliziert')) } finally { duplicating = false } }}><Icon name="copy" size={15} /> {t('Duplizieren')}</button>
      {#if s.status === 'empty' && !s.keptIn}
        <button class="btn sm" title={t('Zählt bei den leeren Spulen mit und archiviert die Spule')} onclick={() => s && app.keepEmpty(s.id)}><Icon name="refill" size={15} /> {t('Leere Spule aufheben')}</button>
      {/if}
      {#if s.status === 'archived'}
        <button class="btn sm" onclick={() => app.run('spools.status', { ids: [s.id], status: 'active' }, t('Zurück im Bestand'))}><Icon name="inbox" size={15} /> {t('Zurück in den Bestand')}</button>
      {:else}
        <button class="btn sm" onclick={() => app.run('spools.status', { ids: [s.id], status: 'archived' }, t('Spule archiviert'))}><Icon name="archive" size={15} /> {t('Archivieren')}</button>
      {/if}
      <span class="grow"></span>
      <button class="btn sm danger" onclick={remove}><Icon name="trash" size={15} /> {t('Löschen')}</button>
    {/snippet}
  </Drawer>
{/if}

<style>
  .hero {
    display: flex;
    gap: 18px;
    align-items: center;
    margin: 4px 0 16px;
  }
  .ht {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
  }
  .big {
    display: flex;
    flex-direction: column;
    margin-top: 10px;
  }
  .big .display-num {
    font-size: 32px;
    line-height: 1;
  }
  .badges {
    display: flex;
    gap: 5px;
    flex-wrap: wrap;
    margin-top: 10px;
  }
  .actions {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
    margin-bottom: 18px;
  }
  .stats {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    border: 1px solid var(--line);
    border-radius: var(--r-md);
    margin-bottom: 20px;
  }
  .stats > div {
    display: flex;
    flex-direction: column;
    padding: 12px 14px;
  }
  .stats > div + div {
    border-left: 1px solid var(--line);
  }
  .stats .display-num {
    font-size: 19px;
  }
  .sub {
    margin: 18px 0 10px;
  }
  .notes {
    white-space: pre-line;
    color: var(--text-2);
    background: var(--bg-2);
    border-radius: var(--r-sm);
    padding: 10px 12px;
    margin: 12px 0 0;
  }
  .sub-row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 10px;
  }
  .seg.mini button {
    padding: 3px 8px;
    font-size: 12px;
  }
  .dryk {
    color: var(--accent-text);
  }
  .warn-text {
    color: var(--warn);
  }
  .log {
    list-style: none;
    margin: 0;
    padding: 0;
  }
  .log li {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 8px 0;
    border-bottom: 1px solid var(--line);
  }
  .k {
    width: 78px;
    flex: none;
    font-size: 12px;
    color: var(--muted);
    font-weight: 600;
  }
  .g {
    font-weight: 650;
  }
  .g.plus {
    color: var(--ok);
  }
  .log li .btn {
    opacity: 0;
  }
  .log li:hover .btn {
    opacity: 1;
  }
</style>
