<script lang="ts" module>
  export interface MenuItem {
    label?: string
    icon?: string
    danger?: boolean
    disabled?: boolean
    hint?: string
    sep?: boolean
    run?: () => void
  }
</script>

<script lang="ts">
  import Icon from './Icon.svelte'

  interface Props {
    x: number
    y: number
    items: MenuItem[]
    onclose: () => void
  }
  let { x, y, items, onclose }: Props = $props()
  let el = $state<HTMLDivElement>()
  let pos = $state({ x: 0, y: 0 })

  $effect(() => {
    pos = { x, y }
    requestAnimationFrame(() => {
      if (!el) return
      const r = el.getBoundingClientRect()
      pos = {
        x: Math.min(x, window.innerWidth - r.width - 8),
        y: y + r.height > window.innerHeight - 8 ? Math.max(8, y - r.height) : y,
      }
    })
  })
</script>

<svelte:window onkeydown={(e) => e.key === 'Escape' && onclose()} onblur={onclose} />

<!-- svelte-ignore a11y_no_static_element_interactions -->
<div class="catcher" onmousedown={onclose} oncontextmenu={(e) => { e.preventDefault(); onclose() }}></div>
<div class="menu" bind:this={el} style:left="{pos.x}px" style:top="{pos.y}px" role="menu">
  {#each items as it}
    {#if it.sep}
      <div class="sep"></div>
    {:else}
      <button
        class:danger={it.danger}
        disabled={it.disabled}
        role="menuitem"
        onclick={() => {
          onclose()
          it.run?.()
        }}
      >
        <span class="ic">{#if it.icon}<Icon name={it.icon} size={16} />{/if}</span>
        <span class="grow">{it.label}</span>
        {#if it.hint}<span class="kbd">{it.hint}</span>{/if}
      </button>
    {/if}
  {/each}
</div>

<style>
  .catcher {
    position: fixed;
    inset: 0;
    z-index: 150;
  }
  .menu {
    position: fixed;
    z-index: 151;
    min-width: 220px;
    padding: 5px;
    background: var(--raised);
    border: 1px solid var(--line-2);
    border-radius: var(--r-md);
    box-shadow: var(--shadow);
    animation: pop 0.1s ease-out;
  }
  button {
    display: flex;
    align-items: center;
    gap: 10px;
    width: 100%;
    height: 32px;
    padding: 0 10px 0 8px;
    border: 0;
    border-radius: 6px;
    background: none;
    text-align: left;
    cursor: pointer;
  }
  button:hover:not(:disabled) {
    background: var(--hover);
  }
  button:disabled {
    opacity: 0.4;
    cursor: default;
  }
  button.danger {
    color: var(--bad);
  }
  .ic {
    width: 18px;
    color: var(--muted);
  }
  button.danger .ic {
    color: var(--bad);
  }
  .sep {
    height: 1px;
    background: var(--line);
    margin: 4px 6px;
  }
  @keyframes pop {
    from {
      opacity: 0;
      transform: scale(0.97);
    }
  }
</style>
