<script lang="ts">
  import type { Snippet } from 'svelte'
  import Icon from './Icon.svelte'
  import { t } from '../i18n.svelte'

  interface Props {
    onclose: () => void
    width?: number
    header?: Snippet
    children: Snippet
    footer?: Snippet
  }
  let { onclose, width = 440, header, children, footer }: Props = $props()

  function key(e: KeyboardEvent) {
    // Ein offener Dialog oder ein Kontextmenü schließt sich zuerst selbst
    if (e.key === 'Escape' && !document.querySelector('.backdrop, .catcher')) onclose()
  }
</script>

<svelte:window onkeydown={key} />

<aside class="drawer" style:width="{width}px">
  <div class="top">
    <div class="grow">{#if header}{@render header()}{/if}</div>
    <button class="btn ghost icon sm" onclick={onclose} aria-label={t('Schließen')}><Icon name="close" size={16} /></button>
  </div>
  <div class="content">
    {@render children()}
  </div>
  {#if footer}
    <div class="foot">{@render footer()}</div>
  {/if}
</aside>

<style>
  .drawer {
    position: absolute;
    top: 0;
    right: 0;
    bottom: 0;
    z-index: 40;
    max-width: calc(100% - 40px);
    display: flex;
    flex-direction: column;
    background: var(--panel);
    border-left: 1px solid var(--line-2);
    box-shadow: -20px 0 40px -24px rgb(0 0 0 / 0.5);
    animation: slide 0.2s var(--ease);
  }
  .top {
    display: flex;
    align-items: flex-start;
    gap: 10px;
    padding: 16px 14px 8px 20px;
  }
  .content {
    flex: 1;
    overflow: auto;
    padding: 4px 20px 20px;
  }
  .foot {
    display: flex;
    gap: 8px;
    flex-wrap: wrap;
    padding: 12px 20px;
    border-top: 1px solid var(--line);
  }
  @keyframes slide {
    from {
      transform: translateX(24px);
      opacity: 0;
    }
  }
</style>
