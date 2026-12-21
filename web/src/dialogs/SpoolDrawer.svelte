<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Drawer from '../lib/components/Drawer.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import { call } from '../lib/api'
  import { shopUrlFor } from '../lib/filaments'
  import { grams, pct, spoolTitle, date, relative, money, pricePerKg, meters, num, lowLimit, dryState } from '../lib/util'

  let { id }: { id: string } = $props()

  const s = $derived(app.spoolsById.get(id))
  const slot = $derived(s ? app.slotOf(s.id) : null)
  const usage = $derived(app.data.usage.filter((u) => u.spoolId === id).sort((a, b) => b.at.localeCompare(a.at)))
  const used30 = $derived(usage.filter((u) => u.kind !== 'weigh' && Date.now() - new Date(u.at).getTime() < 30 * 86400000).reduce((a, u) => a + Math.max(0, u.grams), 0))
  const prints = $derived(usage.filter((u) => u.kind === 'print').length)
  const mat = $derived(s ? app.info?.catalog.materials.find((m) => m.name.toLowerCase() === s.material.toLowerCase()) : undefined)
  const density = $derived(s?.density ?? mat?.density ?? 1.24)
  const value = $derived(s && s.price != null ? (s.price * s.remaining) / s.netWeight : null)
  const daysLeft = $derived(used30 > 0 && s ? Math.round(s.remaining / (used30 / 30)) : null)

  const kindLabel: Record<string, string> = { print: 'Druck', manual: 'Von Hand', weigh: 'Gewogen', rfid: 'AMS (RFID)' }
  const dry = $derived(s && app.data.settings.dryReminder ? dryState(s, app.data.settings) : null)

  // Ein Verlauf aus Buchungen, Trocknungen und Ereignissen (Ort, Zustand), neueste zuerst
  type Row = { at: string; kind: 'usage' | 'dry' | 'event'; label: string; text: string; grams?: number; id?: string }
  let filter = $state<'all' | 'usage' | 'dry' | 'event'>('all')
  const rows = $derived.by(() => {
    if (!s) return [] as Row[]
    const r: Row[] = usage.map((u) => ({ at: u.at, kind: 'usage', label: kindLabel[u.kind] ?? u.kind, text: u.note || '–', grams: u.grams, id: u.id }))
    for (const d of s.dryings ?? [])
      r.push({ at: d.at, kind: 'dry', label: 'Getrocknet', text: [d.temp ? `${d.temp} °C` : '', d.hours ? `${num(d.hours, 1)} h` : '', d.note].filter(Boolean).join(', ') || '–' })
    for (const e of s.log ?? []) r.push({ at: e.at, kind: 'event', label: 'Bestand', text: e.text })
    return r.filter((x) => filter === 'all' || x.kind === filter).sort((a, b) => b.at.localeCompare(a.at))
  })

  async function undoDry(at: string) {
    const ok = await app.confirm('Trocknen entfernen?', 'Der Eintrag verschwindet aus dem Verlauf.', 'Entfernen', true)
    if (ok && s) await app.run('spools.dryDelete', { id: s.id, at })
  }

  async function consume() {
    if (!s) return
    const v = await app.prompt('Verbrauch buchen', 'Wie viel Gramm wurden verbraucht?', '', 'Buchen')
    if (v == null) return
    const g = Number(v.replace(',', '.'))
    if (!isFinite(g) || g === 0) return app.toast('Bitte eine Zahl eingeben', 'warn')
    await app.run('spools.consume', { id: s.id, grams: g, note: 'Von Hand gebucht' }, `${grams(g)} gebucht`)
  }

  async function undo(uid: string) {
    const ok = await app.confirm('Buchung zurücknehmen?', 'Die Menge wird der Spule wieder gutgeschrieben.', 'Zurücknehmen')
    if (ok) await app.run('usage.delete', { id: uid, revert: true })
  }

  async function remove() {
    if (!s) return
    const ok = await app.confirm('Spule löschen?', 'Die Spule und ihr Verbrauchsverlauf werden entfernt. Leere Spulen besser archivieren, dann bleibt die Statistik erhalten.', 'Löschen', true)
    if (!ok) return
    await app.run('spools.delete', { ids: [s.id] }, 'Spule gelöscht')
    app.spoolDrawer = null
  }
</script>

{#if s}
  <Drawer onclose={() => (app.spoolDrawer = null)} width={460}>
    {#snippet header()}
      <div class="no faint small num">Spule #{s.number}</div>
    {/snippet}

    <div class="hero">
      <SpoolGraphic colors={s.colors} pct={pct(s)} size={150} variant={s.variant} active={!!slot} />
      <div class="ht">
        <h2>{s.colorName || 'Ohne Farbname'}</h2>
        <span class="muted">{[s.brand, spoolTitle(s)].filter(Boolean).join(' ')}</span>
        <div class="big">
          <span class="display-num">{grams(s.remaining)}</span>
          <span class="muted small num">von {grams(s.netWeight)}, ≈ {num(meters(s.remaining, s.diameter, density))} m</span>
        </div>
        <div class="badges">
          {#if slot}<span class="badge accent"><Icon name="link" size={11} /> {slot.printer}: {slot.slot}</span>{/if}
          {#if s.location && !slot}<span class="badge"><Icon name="pin" size={11} /> {s.location}</span>{/if}
          {#if s.status === 'empty'}<span class="badge bad">leer</span>{/if}
          {#if s.status === 'archived'}<span class="badge">archiviert</span>{/if}
          {#if s.status === 'active' && s.remaining < lowLimit(s, app.data.settings)}<span class="badge warn">wird knapp</span>{/if}
          {#if dry?.due}<span class="badge warn" title="Seit {dry.days} Tagen offen oder nicht getrocknet"><Icon name="drop" size={11} /> trocknen</span>{/if}
        </div>
      </div>
    </div>

    <div class="actions">
      <button class="btn primary" onclick={() => app.editSpool(s.id)}><Icon name="edit" size={16} /> Bearbeiten</button>
      <button class="btn" onclick={() => (app.weighDialog = s.id)}><Icon name="scale" size={16} /> Wiegen</button>
      <button class="btn" onclick={consume}><Icon name="minus" size={16} /> Verbrauch</button>
      <button class="btn icon" title="Getrocknet eintragen" onclick={() => (app.dryDialog = s.id)}><Icon name="drop" size={16} /></button>
      <button class="btn icon" title="Nachkaufen: {shopUrlFor(s).label} öffnen" onclick={() => s && call('app.openUrl', { url: shopUrlFor(s).url })}><Icon name="cart" size={16} /></button>
      <button class="btn icon" title="Etikett drucken" onclick={() => (app.labelSpools = [s.id])}><Icon name="qr" size={16} /></button>
    </div>

    <div class="stats">
      <div><span class="display-num">{grams(used30)}</span><span class="muted small">in 30 Tagen</span></div>
      <div><span class="display-num">{prints}</span><span class="muted small">Drucke</span></div>
      <div><span class="display-num">{daysLeft != null ? (daysLeft > 365 ? '> 1 J' : daysLeft + ' T') : '–'}</span><span class="muted small">reicht noch</span></div>
    </div>

    <h3 class="sub">Angaben</h3>
    <dl class="kv">
      <dt>Durchmesser</dt><dd>{num(s.diameter, 2)} mm</dd>
      <dt>Leere Spule</dt><dd>{grams(s.spoolWeight)}</dd>
      {#if s.nozzleMin || s.nozzleMax || mat}<dt>Düse</dt><dd>{s.nozzleMin ?? mat?.nozzleMin}–{s.nozzleMax ?? mat?.nozzleMax} °C</dd>{/if}
      {#if s.bedTemp || mat}<dt>Druckbett</dt><dd>{s.bedTemp ? s.bedTemp + ' °C' : `${mat?.bedMin}–${mat?.bedMax} °C`}</dd>{/if}
      {#if s.price != null}<dt>Preis</dt><dd>{money(s.price, app.data.settings.currency)} ({money(pricePerKg(s), app.data.settings.currency)}/kg), Restwert {money(value, app.data.settings.currency)}</dd>{/if}
      {#if s.purchaseDate}<dt>Gekauft</dt><dd>{date(s.purchaseDate)}{s.shop ? ' bei ' + s.shop : ''}</dd>{/if}
      {#if s.openedAt}<dt>Geöffnet</dt><dd>{date(s.openedAt)}</dd>{/if}
      {#if s.driedAt}<dt>Getrocknet</dt><dd>{date(s.driedAt)}{s.dryings?.length ? ` (${s.dryings.length}×)` : ''}</dd>{/if}
      {#if dry}<dt>Feuchte</dt><dd class:warn-text={dry.due}>{dry.days === 1 ? '1 Tag' : `${dry.days} Tage`} {dry.sinceDry ? 'seit dem Trocknen' : 'offen'}{dry.due ? ', Trocknen empfohlen' : `, Trocknen ab ${dry.limit} Tagen`}</dd>{/if}
      <dt>Warngrenze</dt><dd>{grams(lowLimit(s, app.data.settings))}{s.lowStock != null ? ' (eigene)' : ''}</dd>
      {#if s.lot}<dt>Charge</dt><dd>{s.lot}</dd>{/if}
      {#if s.tags.length}<dt>Schlagwörter</dt><dd>{s.tags.join(', ')}</dd>{/if}
      <dt>Zuletzt benutzt</dt><dd>{relative(s.lastUsedAt)}</dd>
    </dl>
    {#if s.notes}<p class="notes">{s.notes}</p>{/if}

    <div class="sub-row">
      <h3 class="sub">Verlauf</h3>
      <div class="seg mini">
        <button class:on={filter === 'all'} onclick={() => (filter = 'all')}>Alles</button>
        <button class:on={filter === 'usage'} onclick={() => (filter = 'usage')}>Verbrauch</button>
        <button class:on={filter === 'dry'} onclick={() => (filter = 'dry')}>Trocknen</button>
        <button class:on={filter === 'event'} onclick={() => (filter = 'event')}>Bestand</button>
      </div>
    </div>
    {#if rows.length === 0}
      <p class="muted small">{filter === 'dry' ? 'Noch nie getrocknet. Mit dem Tropfen oben eintragen.' : 'Noch nichts passiert. Verbrauch kommt automatisch von Drucken oder von Hand über „Verbrauch“.'}</p>
    {:else}
      <ul class="log">
        {#each rows.slice(0, 80) as r (r.kind + r.at + (r.id ?? r.text))}
          <li>
            <span class="k" class:dryk={r.kind === 'dry'}>{r.label}</span>
            <span class="grow ellipsis" title={r.text}>{r.text}<br /><span class="faint small">{date(r.at, true)}</span></span>
            {#if r.grams != null}<span class="num g" class:plus={r.grams < 0}>{r.grams > 0 ? '−' : '+'}{grams(Math.abs(r.grams), 1)}</span>{/if}
            {#if r.kind === 'usage' && r.id}
              <button class="btn ghost icon sm" title="Zurücknehmen" onclick={() => undo(r.id!)}><Icon name="refresh" size={14} /></button>
            {:else if r.kind === 'dry'}
              <button class="btn ghost icon sm" title="Eintrag entfernen" onclick={() => undoDry(r.at)}><Icon name="close" size={14} /></button>
            {/if}
          </li>
        {/each}
      </ul>
    {/if}

    {#snippet footer()}
      <button class="btn sm" onclick={() => app.run('spools.duplicate', { id: s.id, count: 1 }, 'Spule dupliziert')}><Icon name="copy" size={15} /> Duplizieren</button>
      {#if s.status === 'archived'}
        <button class="btn sm" onclick={() => app.run('spools.status', { ids: [s.id], status: 'active' }, 'Zurück im Bestand')}><Icon name="inbox" size={15} /> Zurück in den Bestand</button>
      {:else}
        <button class="btn sm" onclick={() => app.run('spools.status', { ids: [s.id], status: 'archived' }, 'Spule archiviert')}><Icon name="archive" size={15} /> Archivieren</button>
      {/if}
      <span class="grow"></span>
      <button class="btn sm danger" onclick={remove}><Icon name="trash" size={15} /> Löschen</button>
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
    color: var(--accent);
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
