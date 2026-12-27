<script lang="ts">
  import type { Snippet } from 'svelte'
  import Icon from './Icon.svelte'
  import { t } from '../i18n.svelte'

  interface Props {
    title: string
    subtitle?: string
    width?: number
    onclose: () => void
    children: Snippet
    footer?: Snippet
  }
  let { title, subtitle = '', width = 560, onclose, children, footer }: Props = $props()

  let box: HTMLDivElement
  $effect(() => {
    // Ohne Eingabefeld und Hauptknopf (z. B. Löschen bestätigen) den Dialog selbst: sonst bleibt der Fokus
    // auf dem Knopf dahinter, Esc schließt nichts und Enter öffnet die Nachfrage ein zweites Mal
    const first = box?.querySelector<HTMLElement>('[autofocus], input, select, textarea, button.primary')
    // Ein Dialog über einem anderen gibt den Fokus an diesen zurück, sonst bliebe Esc dort ohne Wirkung
    const before = document.activeElement as HTMLElement | null
    ;(first ?? box)?.focus()
    return () => { if (before?.isConnected && before.closest('.modal')) before.focus() }
  })

  function key(e: KeyboardEvent) {
    if (e.key === 'Escape') {
      e.stopPropagation()
      onclose()
    }
  }
</script>

<!-- svelte-ignore a11y_no_static_element_interactions -->
<div class="backdrop" onmousedown={(e) => e.target === e.currentTarget && onclose()} onkeydown={key}>
  <div class="modal" style:width="{width}px" bind:this={box} role="dialog" aria-modal="true" aria-label={title} tabindex="-1">
    <header>
      <div class="grow">
        <h2>{title}</h2>
        {#if subtitle}<p class="muted small">{subtitle}</p>{/if}
      </div>
      <button class="btn ghost icon sm" onclick={onclose} aria-label={t('Schließen')}><Icon name="close" size={16} /></button>
    </header>
    <div class="body">
      {@render children()}
    </div>
    {#if footer}
      <footer>{@render footer()}</footer>
    {/if}
  </div>
</div>

<style>
  .backdrop {
    position: fixed;
    inset: 0;
    z-index: 100;
    background: rgb(8 10 14 / 0.55);
    display: grid;
    place-items: center;
    padding: 24px;
    animation: fade 0.14s ease-out;
  }
  .modal {
    max-width: 100%;
    max-height: calc(100vh - 48px);
    display: flex;
    flex-direction: column;
    background: var(--panel);
    border: 1px solid var(--line-2);
    border-radius: var(--r-lg);
    box-shadow: var(--shadow);
    animation: rise 0.18s var(--ease);
  }
  header {
    display: flex;
    align-items: flex-start;
    gap: 12px;
    padding: 18px 18px 12px 22px;
  }
  header p {
    margin: 4px 0 0;
  }
  .body {
    padding: 4px 22px 18px;
    overflow: auto;
  }
  footer {
    display: flex;
    justify-content: flex-end;
    align-items: center;
    gap: 8px;
    padding: 14px 22px;
    border-top: 1px solid var(--line);
  }
  @keyframes fade {
    from {
      opacity: 0;
    }
  }
  @keyframes rise {
    from {
      opacity: 0;
      transform: translateY(8px) scale(0.985);
    }
  }
</style>
