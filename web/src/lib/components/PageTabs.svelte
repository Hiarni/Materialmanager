<script lang="ts">
  // Reiter unter einem Eintrag der Seitenleiste: „Druckdateien“ (Archiv, Warteschlange, Downloads) und „Drucker“ (Drucker, Düsen)
  import { app, type Page } from '../state.svelte'

  interface Props {
    group: 'prints' | 'printer'
  }
  let { group }: Props = $props()

  const queueCount = $derived(app.roots.find((r) => r.kind === 'queue')?.count ?? 0)
  const spares = $derived(app.data.nozzles.filter((n) => n.state === 'new' || n.state === 'used').length)

  const tabs = $derived<{ id: Page; label: string; count?: number | null; fresh?: boolean }[]>(
    group === 'prints'
      ? [
          { id: 'files', label: 'Archiv' },
          { id: 'queue', label: 'Warteschlange', count: queueCount || null },
          { id: 'downloads', label: 'Downloads', count: app.newDownloads || null, fresh: app.newDownloads > 0 },
        ]
      : [
          { id: 'printers', label: app.data.printers.length > 1 ? 'Drucker' : 'Status' },
          { id: 'nozzles', label: 'Düsen', count: spares || null },
        ],
  )
</script>

<h1 class="tt">{group === 'prints' ? 'Druckdateien' : 'Drucker'}</h1>
<nav class="tabs" aria-label={group === 'prints' ? 'Druckdateien' : 'Drucker'}>
  {#each tabs as t (t.id)}
    <button class:on={app.page === t.id} onclick={() => app.go(t.id)} aria-current={app.page === t.id ? 'page' : undefined}>
      {t.label}
      {#if t.count}<span class="n num" class:fresh={t.fresh}>{t.count}</span>{/if}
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
