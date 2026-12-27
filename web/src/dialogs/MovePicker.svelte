<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { picker } from '../lib/fileActions.svelte'
  import type { Listing } from '../lib/types'
  import { t, tn } from '../lib/i18n.svelte'

  let { onmoved }: { onmoved?: () => void } = $props()
  let path = $state<string | null>(null)
  let listing = $state<Listing | null>(null)

  $effect(() => {
    // Nur die Liste des zuletzt gewählten Ordners zeigen, eine langsamere ältere gehört nicht mehr dazu
    const p = path
    if (p) call<Listing>('files.list', { path: p }).then((l) => { if (p === path) listing = l }).catch((e) => {
      app.error(e)
      // Nicht erreichbar (NAS aus): zurück zum Ordner davor, sonst bliebe die Ansicht leer
      if (p === path) path = listing?.path ?? null
    })
    else listing = null
  })

  function close() {
    picker.open = false
  }

  // Kopieren auf dem NAS dauert: ein zweiter Klick legte sonst „X (2)“ an
  let busy = $state(false)

  async function confirm() {
    if (!path || busy) return
    busy = true
    // Währenddessen geschlossen und für andere Dateien wieder geöffnet: das neue Fenster bleibt offen
    const { paths, done } = picker
    const r = await app.run(picker.copy ? 'files.copy' : 'files.move', { paths, target: path }, picker.copy ? t('Kopiert') : t('Verschoben'))
    busy = false
    if (r !== undefined) {
      done?.()
      onmoved?.()
      if (picker.paths === paths) close()
    }
  }

  async function mk() {
    if (!path) return
    const name = await app.prompt(t('Neuer Ordner'), t('Name des Ordners'), t('Neuer Ordner'), t('Anlegen'))
    if (!name) return
    const p = await app.run<string>('files.mkdir', { parent: path, name })
    if (p) path = p
  }
</script>

<Modal title={picker.copy ? t('Kopieren nach') : t('Verschieben nach')} subtitle={tn(picker.paths.length, '{n} Eintrag', '{n} Einträge')} width={520} onclose={close}>
  <div class="box">
    {#if !path}
      {#each app.roots as r}
        <button class="item" onclick={() => (path = r.path)}><Icon name={r.kind === 'queue' ? 'queue' : r.kind === 'archive' ? 'archive' : 'folder'} size={17} /> <span class="grow">{t(r.name)}</span><Icon name="right" size={14} /></button>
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
        <p class="muted small pad">{t('Keine Unterordner.')}</p>
      {/each}
    {/if}
  </div>
  {#snippet footer()}
    {#if path}<button class="btn ghost" onclick={mk}><Icon name="folderPlus" size={16} /> {t('Neuer Ordner')}</button>{/if}
    <span class="grow"></span>
    <button class="btn ghost" onclick={close}>{t('Abbrechen')}</button>
    <button class="btn primary" disabled={!path || busy} onclick={confirm}>{picker.copy ? t('Hierher kopieren') : t('Hierher verschieben')}</button>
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
