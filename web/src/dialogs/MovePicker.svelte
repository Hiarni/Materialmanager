<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { picker } from '../lib/fileActions.svelte'
  import type { Listing } from '../lib/types'

  let { onmoved }: { onmoved?: () => void } = $props()
  let path = $state<string | null>(null)
  let listing = $state<Listing | null>(null)

  $effect(() => {
    if (path) call<Listing>('files.list', { path }).then((l) => (listing = l)).catch((e) => app.error(e))
    else listing = null
  })

  function close() {
    picker.open = false
  }

  async function confirm() {
    if (!path) return
    const r = await app.run(picker.copy ? 'files.copy' : 'files.move', { paths: picker.paths, target: path }, picker.copy ? 'Kopiert' : 'Verschoben')
    if (r !== undefined) {
      picker.done?.()
      onmoved?.()
      close()
    }
  }

  async function mk() {
    if (!path) return
    const name = await app.prompt('Neuer Ordner', 'Name des Ordners', 'Neuer Ordner', 'Anlegen')
    if (!name) return
    const p = await app.run<string>('files.mkdir', { parent: path, name })
    if (p) path = p
  }
</script>

<Modal title={picker.copy ? 'Kopieren nach' : 'Verschieben nach'} subtitle="{picker.paths.length} {picker.paths.length === 1 ? 'Eintrag' : 'Einträge'}" width={520} onclose={close}>
  <div class="box">
    {#if !path}
      {#each app.roots as r}
        <button class="item" onclick={() => (path = r.path)}><Icon name={r.kind === 'queue' ? 'queue' : r.kind === 'archive' ? 'archive' : 'folder'} size={17} /> <span class="grow">{r.name}</span><Icon name="right" size={14} /></button>
      {/each}
    {:else if listing}
      <div class="crumbs">
        <button class="item up" onclick={() => (path = null)}><Icon name="home" size={15} /></button>
        {#each listing.crumbs as c, i}
          {#if i > 0}<Icon name="right" size={12} />{/if}
          <button class="crumb" onclick={() => (path = c.path)}>{c.name}</button>
        {/each}
      </div>
      {#each listing.folders as f}
        <button class="item" onclick={() => (path = f.path)}><Icon name="folder" size={17} /> <span class="grow">{f.name}</span><Icon name="right" size={14} /></button>
      {:else}
        <p class="muted small pad">Keine Unterordner.</p>
      {/each}
    {/if}
  </div>
  {#snippet footer()}
    {#if path}<button class="btn ghost" onclick={mk}><Icon name="folderPlus" size={16} /> Neuer Ordner</button>{/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={close}>Abbrechen</button>
    <button class="btn primary" disabled={!path} onclick={confirm}>{picker.copy ? 'Hierher kopieren' : 'Hierher verschieben'}</button>
  {/snippet}
</Modal>

<style>
  .box {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-height: 260px;
    max-height: 380px;
    overflow: auto;
    border: 1px solid var(--line);
    border-radius: var(--r-md);
    padding: 6px;
    background: var(--bg-2);
  }
  .item {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 8px 10px;
    border: 0;
    border-radius: 6px;
    background: none;
    cursor: pointer;
    text-align: left;
  }
  .item:hover {
    background: var(--hover);
  }
  .crumbs {
    display: flex;
    align-items: center;
    gap: 4px;
    flex-wrap: wrap;
    padding: 2px 4px 8px;
    border-bottom: 1px solid var(--line);
    margin-bottom: 4px;
    color: var(--muted);
  }
  .item.up {
    padding: 6px;
  }
  .crumb {
    border: 0;
    background: none;
    color: var(--text-2);
    cursor: pointer;
    padding: 3px 5px;
    border-radius: 5px;
  }
  .crumb:hover {
    background: var(--hover);
  }
  .pad {
    padding: 10px;
  }
</style>
