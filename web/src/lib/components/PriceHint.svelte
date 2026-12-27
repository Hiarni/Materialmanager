<script lang="ts">
  import { app } from '../state.svelte'
  import { judgePrice, priceHistory, type Wanted } from '../prices'
  import { date, money } from '../util'
  import { t, tn } from '../i18n.svelte'

  interface Props {
    want: Wanted
    price: number | null | undefined
    netWeight: number
    /** Diese Spule selbst zählt nicht als früherer Einkauf. */
    except?: string
  }
  let { want, price, netWeight, except }: Props = $props()

  const h = $derived(priceHistory(want, app.data.spools, except))
  const j = $derived(judgePrice(price, netWeight, h))
  const cur = $derived(app.data.settings.currency)
  let open = $state(false)
  const text = $derived(
    !j ? '' : j.verdict === 'best' ? t('Günstiger als je zuvor') : j.verdict === 'good' ? t('{p} % günstiger als sonst', { p: -j.pct }) : j.verdict === 'high' ? t('{p} % teurer als sonst', { p: j.pct }) : t('Üblicher Preis'),
  )
</script>

{#if h}
  <div class="ph">
    <div class="line">
      {#if j}<strong class={j.verdict}>{text}</strong>{/if}
      <span class="muted">{t('Zuletzt {p}/kg', { p: money(h.last.perKg, cur) })}{h.last.shop ? ` (${h.last.shop})` : ''}{h.purchases.length > 1 ? t(', am günstigsten {p}/kg', { p: money(h.low.perKg, cur) }) : ''}</span>
      <button type="button" class="lnk" aria-expanded={open} onclick={() => (open = !open)}>{open ? t('Preise ausblenden') : tn(h.purchases.length, '{n} Einkauf ansehen', '{n} Einkäufe ansehen')}</button>
    </div>
    {#if open}
      {#if h.shops.length > 1}
        <ul class="shops">
          {#each h.shops as s (s.shop)}<li><strong>{s.shop || t('Ohne Shop')}</strong> <span class="num">{t('zuletzt {p}/kg', { p: money(s.last.perKg, cur) })}</span></li>{/each}
        </ul>
      {/if}
      <table>
        <tbody>
          {#each h.purchases.slice(0, 12) as p}
            <tr class:low={p === h.low && h.purchases.length > 1}><td>{date(p.date)}</td><td class="sh">{p.shop || t('Ohne Shop')}</td><td class="num">{tn(p.count, '{n} Spule', '{n} Spulen')}</td><td class="num r">{money(p.perKg, cur)}/kg</td></tr>
          {/each}
        </tbody>
      </table>
    {/if}
  </div>
{/if}

<style>
  .ph {
    grid-column: 1 / -1;
    padding: 9px 12px;
    border-radius: var(--r-sm);
    background: var(--bg-2);
    border: 1px solid var(--line);
    font-size: 13px;
  }
  .line {
    display: flex;
    flex-wrap: wrap;
    gap: 2px 12px;
    align-items: baseline;
  }
  .best,
  .good {
    color: var(--ok);
  }
  .high {
    color: var(--warn);
  }
  .lnk {
    margin-left: auto;
    padding: 0;
    border: 0;
    background: none;
    color: var(--muted);
    text-decoration: underline;
    text-underline-offset: 3px;
  }
  .lnk:hover {
    color: var(--text);
  }
  .shops {
    display: flex;
    flex-wrap: wrap;
    gap: 4px 18px;
    margin: 9px 0 0;
    padding: 0;
    list-style: none;
  }
  table {
    width: 100%;
    margin-top: 8px;
    border-collapse: collapse;
  }
  td {
    padding: 5px 10px 5px 0;
    border-top: 1px solid var(--line);
  }
  td:last-child {
    padding-right: 0;
  }
  .sh {
    width: 50%;
  }
  .r {
    text-align: right;
  }
  .low .r {
    color: var(--ok);
    font-weight: 600;
  }
</style>
