<script lang="ts">
  // Pfadleiste: zeigt einen Ordner, öffnet ihn im Explorer und lässt ihn ändern
  import { app } from '../state.svelte'
  import Icon from './Icon.svelte'
  import { t } from '../i18n.svelte'

  interface Props {
    label: string
    path: string
    /** Wird gezeigt, wenn path leer ist (z. B. der Windows-Download-Ordner). */
    fallback?: string
    onchange: (path: string) => void
    /** Zurück auf den Standard (leer); nur anbieten, wenn path gesetzt ist. */
    onreset?: () => void
  }
  let { label, path, fallback = '', onchange, onreset }: Props = $props()
  const shown = $derived(path || fallback)

  async function pick() {
    const p = await app.run<string | null>('dialog.folder', { title: t('{label} wählen', { label }), start: shown })
    if (p) onchange(p)
  }
</script>

<div class="fb" title={shown}>
  <Icon name="folder" size={15} />
  <span class="lab muted small">{label}</span>
  <span class="path ellipsis">{shown || t('nicht gesetzt')}</span>
  {#if shown}<button class="btn ghost sm" onclick={() => app.run('files.reveal', { path: shown })} title={t('Im Explorer öffnen')}><Icon name="external" size={14} /></button>{/if}
  <button class="btn ghost sm" onclick={pick}>{t('Ändern')}</button>
  {#if onreset && path}<button class="btn ghost sm" onclick={onreset} title={t('Zurück auf den Standardordner')}>{t('Standard')}</button>{/if}
</div>

<style>
  .fb {
    display: flex;
    align-items: center;
    gap: 8px;
    min-width: 0;
    max-width: 100%;
    height: 36px;
    padding: 0 4px 0 12px;
    border-radius: 10px;
    border: 1px solid var(--line);
    background: var(--panel);
    color: var(--muted);
  }
  .lab {
    white-space: nowrap;
  }
  .path {
    min-width: 0;
    max-width: 520px;
    color: var(--text);
    font-size: 13px;
  }
</style>
