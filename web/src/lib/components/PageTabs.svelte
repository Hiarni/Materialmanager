<script lang="ts">
  // Reiter unter einem Eintrag der Seitenleiste: „Druckdateien“ (Archiv, Warteschlange, Downloads) und „Drucker“ (Drucker, Düsen)
  import { app, type Page } from '../state.svelte'
  import { t } from '../i18n.svelte'

  interface Props {
    group: 'prints' | 'printer' | 'spools'
  }
  let { group }: Props = $props()

  const queueCount = $derived(app.roots.find((r) => r.kind === 'queue')?.count ?? 0)
  const spares = $derived(app.data.nozzles.filter((n) => n.state === 'new' || n.state === 'used').length)
  const openItems = $derived((app.data.shopping ?? []).filter((x) => x.status !== 'bought').reduce((a, x) => a + x.quantity, 0))
  const empties = $derived((app.data.emptySpools ?? []).reduce((a, x) => a + x.count, 0))
  const title = $derived(group === 'prints' ? t('Druckdateien') : group === 'spools' ? t('Spulen') : t('Drucker'))

  const tabs = $derived<{ id: Page; label: string; count?: number | null; fresh?: boolean }[]>(
    group === 'spools'
      ? [
          { id: 'spools', label: t('Bestand') },
          { id: 'shopping', label: t('Einkaufsliste'), count: openItems || null },
          { id: 'emptyspools', label: t('Leere Spulen'), count: empties || null },
        ]
      : group === 'prints'
      ? [
          { id: 'files', label: t('Archiv') },
          { id: 'queue', label: t('Warteschlange'), count: queueCount || null },
          { id: 'downloads', label: t('Downloads'), count: app.newDownloads || null, fresh: app.newDownloads > 0 },
        ]
      : [
          { id: 'printers', label: app.data.printers.length > 1 ? t('Drucker') : t('Status') },
          { id: 'nozzles', label: t('Düsen'), count: spares || null },
        ],
  )
</script>

<h1 class="tt">{title}</h1>
<nav class="tabs" aria-label={title}>
  {#each tabs as tab (tab.id)}
    <button class:on={app.page === tab.id} onclick={() => app.go(tab.id)} aria-current={app.page === tab.id ? 'page' : undefined}>
      {tab.label}
      {#if tab.count}<span class="n num" class:fresh={tab.fresh}>{tab.count}</span>{/if}
    </button>
  {/each}
</nav>

<style>
  h1.tt {
    margin-right: 6px;
  }
  .tabs {
    display: flex;
    gap: 2px;
    padding: 3px;
    border-radius: 11px;
    background: var(--raised);
    border: 1px solid var(--line);
  }
  .tabs button {
    display: inline-flex;
    align-items: center;
    gap: 7px;
    height: 30px;
    padding: 0 13px;
    border: 0;
    border-radius: 8px;
    background: transparent;
    cursor: pointer;
    font-weight: 600;
    font-size: 13.5px;
    color: var(--muted);
    transition: background 0.12s, color 0.12s;
  }
  .tabs button:hover {
    color: var(--text);
  }
  .tabs button.on {
    background: var(--panel);
    color: var(--text);
    box-shadow: 0 1px 2px rgb(0 0 0 / 0.18), 0 0 0 1px var(--line-2) inset;
  }
  .n {
    min-width: 18px;
    padding: 0 5px;
    border-radius: 9px;
    font-size: 11.5px;
    line-height: 18px;
    text-align: center;
    background: var(--hover);
    color: var(--muted);
  }
  .on .n {
    background: var(--accent-soft);
    color: var(--accent);
  }
  .n.fresh {
    background: var(--accent);
    color: var(--accent-ink);
  }
</style>
