<script lang="ts">
  import Icon from './Icon.svelte'
  import type { FileEntry } from '../types'

  let { entry, rendering = false }: { entry: FileEntry; rendering?: boolean } = $props()

  const icon: Record<string, string> = { '3mf': 'cube', stl: 'cube', obj: 'cube', step: 'box', gcode: 'layers', cad: 'box', folder: 'folder', image: 'eye', zip: 'archive' }
  let broken = $state(false)
</script>

{#if entry.thumb && !broken}
  <img src={entry.thumb} alt="" loading="lazy" draggable="false" onerror={() => (broken = true)} />
{:else}
  <div class="ph" class:rendering>
    <Icon name={icon[entry.kind] ?? 'file'} size={34} stroke={1.3} />
    <span class="ext">{entry.ext.toUpperCase()}</span>
  </div>
{/if}

<style>
  img {
    width: 100%;
    height: 100%;
    object-fit: contain;
    display: block;
  }
  .ph {
    width: 100%;
    height: 100%;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 6px;
    color: var(--faint);
  }
  .ext {
    font-size: 11px;
    font-weight: 700;
    letter-spacing: 0.04em;
  }
  .rendering {
    animation: breathe 1.2s ease-in-out infinite;
  }
  @keyframes breathe {
    50% {
      opacity: 0.45;
    }
  }
</style>
