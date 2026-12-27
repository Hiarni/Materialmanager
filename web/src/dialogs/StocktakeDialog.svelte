<script lang="ts">
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { grams, spoolTitle } from '../lib/util'
  import { scannedNumber } from '../lib/scan'
  import { stocktakeView } from '../lib/insights'
  import type { Spool } from '../lib/types'
  import { t, tn } from '../lib/i18n.svelte'

  const st = $derived(app.data.stocktake ?? null)
  const view = $derived(stocktakeView(app.data))
  const loaded = $derived(new Set(app.data.slotLinks.map((l) => l.spoolId)))
  // Orte mit Spulen im Regal; im Drucker steckende zählen nicht, die sieht das Programm
  const places = $derived.by(() => {
    const m = new Map<string, number>()
    for (const s of app.activeSpools) if (s.location && !loaded.has(s.id)) m.set(s.location, (m.get(s.location) ?? 0) + 1)
    return [...m].sort((a, b) => a[0].localeCompare(b[0]))
  })
  const total = $derived(app.activeSpools.filter((s) => !loaded.has(s.id)).length)

  let place = $state(app.spoolFilter?.location ?? '')
  let entry = $state('')
  let last = $state<Spool | null>(null)
  let gross = $state<Record<string, number | null>>({})
  let result = $state(false)
  let gone = $state<Set<string>>(new Set())
  let field = $state<HTMLInputElement>()

  const close = () => (app.stocktakeOpen = false)
  const check = (id: string, g?: number | null) => app.run('stocktake.check', { id, gross: g ?? null })

  async function enter() {
    const n = scannedNumber(entry) ?? (/^\s*#?(\d{1,6})\s*$/.exec(entry) ? Number(entry.replace(/\D/g, '')) : null)
    const s = n == null ? null : app.data.spools.find((x) => x.number === n)
    entry = ''
    if (!s) return app.toast(n == null ? t('Bitte eine Nummer eingeben, z. B. 12') : t('Spule #{n} gibt es nicht (mehr)', { n }), 'warn')
    if (await check(s.id)) last = s
  }

  async function weigh(s: Spool) {
    const g = gross[s.id]
    if (g == null) return
    if (await check(s.id, g)) {
      gross[s.id] = null
      last = s
      field?.focus()
    }
  }

  async function finish() {
    const archive = view.missing.filter((s) => gone.has(s.id)).map((s) => s.id)
    const done = await app.run('stocktake.finish', { archive })
    if (done === undefined) return
    app.toast(archive.length ? tn(archive.length, 'Inventur beendet, {n} Spule ins Archiv', 'Inventur beendet, {n} Spulen ins Archiv') : t('Inventur beendet'), 'ok')
    close()
  }

  async function cancel() {
    if (await app.confirm(t('Inventur verwerfen?'), t('Die Haken gehen verloren. Gewogene Restmengen und geänderte Orte bleiben.'), t('Verwerfen'), true))
      if ((await app.run('stocktake.finish', { archive: [] })) !== undefined) close()
  }
</script>

{#snippet name(s: Spool)}
  <span class="dot" style:background={s.colors.length > 1 ? `linear-gradient(135deg, ${s.colors.join(', ')})` : s.colors[0]}></span>
  <span class="nm"><strong class="ellipsis">#{s.number} {s.colorName ? t(s.colorName) : spoolTitle(s)}</strong><span class="muted small ellipsis">{s.brand} {spoolTitle(s)}</span></span>
{/snippet}

<Modal
  title={t('Inventur')}
  subtitle={!st ? t('Regal für Regal prüfen, was wirklich da ist') : st.location || t('Ganzer Bestand')}
  width={680}
  onclose={close}
>
  {#if !st}
    <p class="lead">{t('Welchen Ort nimmst du dir vor?')}</p>
    <div class="places">
      <button class="place" class:on={place === ''} onclick={() => (place = '')}><Icon name="spool" size={18} /><span class="grow">{t('Ganzer Bestand')}</span><span class="num faint">{total}</span></button>
      {#each places as [p, n]}
        <button class="place" class:on={place === p} onclick={() => (place = p)}><Icon name="pin" size={18} /><span class="grow ellipsis">{p}</span><span class="num faint">{n}</span></button>
      {/each}
    </div>
    <p class="muted small">{t('Spulen abhaken oder gleich wiegen, hier oder am Handy. Am Ende siehst du, was fehlt und wo die Restmenge nicht gestimmt hat. Du kannst jederzeit unterbrechen.')}</p>
  {:else if !result}
    <div class="prog">
      <div class="bar"><i style:width="{view.expected ? (view.found.length / view.expected) * 100 : 0}%"></i></div>
      <span class="num">{t('{a} von {b} gefunden', { a: view.found.length, b: view.expected })}</span>
    </div>
    <form class="scan" onsubmit={(e) => { e.preventDefault(); enter() }}>
      <Icon name="qr" size={18} />
      <input class="input" bind:this={field} bind:value={entry} placeholder={t('Nummer eintippen oder Etikett scannen, dann Enter')} aria-label={t('Nummer eintippen oder Etikett scannen, dann Enter')} autofocus />
      <button class="btn" disabled={!entry.trim()}>{t('Ist da')}</button>
    </form>
    {#if last}<p class="last"><Icon name="check" size={15} /> {t('#{n} abgehakt', { n: last.number })}</p>{/if}
    <ul class="rows">
      {#each view.missing as s (s.id)}
        <li>
          {@render name(s)}
          <span class="num soll">{grams(s.remaining)}</span>
          <form class="input-group g" onsubmit={(e) => { e.preventDefault(); weigh(s) }}>
            <input class="input num" type="number" min="0" step="any" placeholder={t('Waage')} title={t('Gewicht mit Spule; Enter speichert und hakt ab')} bind:value={gross[s.id]} /><span class="unit">g</span>
          </form>
          <button class="btn icon" title={t('Ist da')} aria-label={t('Ist da')} onclick={async () => { await (gross[s.id] != null ? weigh(s) : check(s.id)); field?.focus() }}><Icon name="check" size={17} /></button>
        </li>
      {:else}
        <li class="all"><Icon name="check" size={18} /> {t('Alles gefunden.')}</li>
      {/each}
    </ul>
    {#if view.found.length}
      <h3>{t('Gefunden')}</h3>
      <ul class="rows done">
        {#each view.found as f (f.spool.id)}
          <li>
            {@render name(f.spool)}
            <span class="muted small">{[f.item.weighed ? t('gewogen') : '', f.item.from != null ? t('lag bei {p}', { p: f.item.from || t('ohne Ort') }) : ''].filter(Boolean).join(', ')}</span>
            <span class="num soll">{grams(f.spool.remaining)}</span>
            <button class="btn ghost icon" title={t('Haken zurücknehmen')} aria-label={t('Haken zurücknehmen')} onclick={async () => { await app.run('stocktake.uncheck', { id: f.spool.id }); field?.focus() }}><Icon name="close" size={15} /></button>
          </li>
        {/each}
      </ul>
    {/if}
  {:else}
    <h3>{t('Nicht gefunden')} <span class="faint num">{view.missing.length}</span></h3>
    {#if view.missing.length}
      <div class="hint"><span class="muted small grow">{t('Angehakte Spulen kommen ins Archiv, die anderen bleiben im Bestand.')}</span>
        <button class="btn sm" onclick={() => (gone = new Set(gone.size < view.missing.length ? view.missing.map((s) => s.id) : []))}>{gone.size < view.missing.length ? t('Alle anhaken') : t('Keine anhaken')}</button></div>
      <ul class="rows">
        {#each view.missing as s (s.id)}
          <li>
            <label class="pick">
              <input type="checkbox" checked={gone.has(s.id)} onchange={() => { const k = new Set(gone); if (!k.delete(s.id)) k.add(s.id); gone = k }} />
              {@render name(s)}
              <span class="num soll">{grams(s.remaining)}</span>
            </label>
          </li>
        {/each}
      </ul>
    {:else}<p class="good">{t('Alles gefunden.')}</p>{/if}

    <h3>{t('Restmenge stimmte nicht')} <span class="faint num">{view.off.length}</span></h3>
    {#if view.off.length}
      <ul class="rows">
        {#each view.off as f (f.spool.id)}
          {@const d = f.item.after - f.item.before}
          <li>
            {@render name(f.spool)}
            <span class="muted num">{grams(f.item.before)} → {grams(f.item.after)}</span>
            <strong class="num diff" class:less={d < 0}>{d > 0 ? '+' : '−'}{grams(Math.abs(d))}</strong>
          </li>
        {/each}
      </ul>
    {:else}
      <p class="muted small">{view.weighed ? t('Bei den gewogenen Spulen passt alles.') : t('Es wurde keine Spule gewogen.')}</p>
    {/if}
    {#if view.moved}<p class="muted small">{tn(view.moved, '{n} Spule lag woanders und ist jetzt hier eingetragen.', '{n} Spulen lagen woanders und sind jetzt hier eingetragen.')}</p>{/if}
  {/if}

  {#snippet footer()}
    {#if !st}
      <button class="btn ghost" onclick={close}>{t('Abbrechen')}</button>
      <button class="btn primary" onclick={() => app.run('stocktake.start', { location: place })}>{t('Inventur starten')}</button>
    {:else if !result}
      <button class="btn ghost danger" onclick={cancel}>{t('Verwerfen')}</button>
      <span class="grow"></span>
      <button class="btn" onclick={close}>{t('Später weiter')}</button>
      <button class="btn primary" disabled={!view.found.length} onclick={() => (result = true)}>{t('Auswerten')}</button>
    {:else}
      <button class="btn ghost" onclick={() => (result = false)}>{t('Zurück')}</button>
      <span class="grow"></span>
      <button class="btn primary" onclick={finish}>{t('Inventur beenden')}</button>
    {/if}
  {/snippet}
</Modal>

<style>
  .lead {
    margin: 0 0 12px;
    font-weight: 600;
  }
  .places {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 8px;
    margin-bottom: 14px;
  }
  .place {
    display: flex;
    align-items: center;
    gap: 10px;
    min-width: 0;
    padding: 12px 14px;
    text-align: left;
    color: var(--text);
    background: var(--bg-2);
    border: 1px solid var(--line);
    border-radius: var(--r-md);
  }
  .place:hover {
    border-color: var(--line-2);
  }
  .place.on {
    border-color: var(--accent);
    box-shadow: inset 0 0 0 1px var(--accent);
  }
  .prog {
    display: flex;
    align-items: center;
    gap: 14px;
    margin-bottom: 14px;
  }
  .bar {
    flex: 1;
    height: 8px;
    border-radius: 5px;
    background: var(--bg-2);
    overflow: hidden;
  }
  .bar i {
    display: block;
    height: 100%;
    background: var(--ok);
    transition: width 0.3s;
  }
  .scan {
    display: flex;
    align-items: center;
    gap: 10px;
    color: var(--muted);
  }
  .scan .input {
    flex: 1;
    height: 42px;
  }
  .last {
    display: flex;
    align-items: center;
    gap: 7px;
    margin: 9px 0 0;
    color: var(--ok);
  }
  .hint {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  h3 {
    margin: 20px 0 4px;
    font-size: 14px;
  }
  .rows {
    list-style: none;
    margin: 8px 0 0;
    padding: 0;
  }
  .rows li,
  .pick {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .rows li {
    padding: 8px 0;
    border-bottom: 1px solid var(--line);
  }
  .pick {
    flex: 1;
    min-width: 0;
    cursor: pointer;
  }
  .dot {
    flex: none;
    width: 22px;
    height: 22px;
    border-radius: 50%;
    border: 1px solid var(--line-2);
  }
  .nm {
    flex: 1;
    min-width: 0;
    display: flex;
    flex-direction: column;
  }
  .soll {
    min-width: 62px;
    text-align: right;
  }
  .g {
    width: 118px;
    flex: none;
  }
  .g .input {
    min-width: 0;
  }
  .done .dot,
  .done .nm {
    opacity: 0.65;
  }
  .all,
  .good {
    color: var(--ok);
  }
  .diff {
    min-width: 66px;
    text-align: right;
    color: var(--ok);
  }
  .diff.less {
    color: var(--warn);
  }
  @media (prefers-reduced-motion: reduce) {
    .bar i {
      transition: none;
    }
  }
</style>
