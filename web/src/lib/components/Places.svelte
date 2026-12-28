<script lang="ts">
  // Linke Liste unter „Druckdateien“: Ordner, darunter die Downloads, dazu Projekte und Schlagwörter
  import { untrack } from 'svelte'
  import { app } from '../state.svelte'
  import { call } from '../api'
  import Icon from './Icon.svelte'
  import { t } from '../i18n.svelte'

  type Kind = 'project' | 'tag'
  interface Props {
    /** Offener Ordner (Kennung) oder „downloads“, leer bei Suche und Projekt. */
    current: string
    coll?: { kind: Kind; name: string } | null
    dropTarget?: string | null
    ongo: (path: string) => void
    oncoll: (kind: Kind, name: string) => void
    ondragover?: (e: DragEvent, target: string) => void
    ondragleave?: () => void
    ondrop?: (e: DragEvent, target: string) => void
  }
  let { current, coll = null, dropTarget = null, ongo, oncoll, ondragover, ondragleave, ondrop }: Props = $props()

  type Coll = { name: string; count: number }
  let colls = $state<{ projects: Coll[]; tags: Coll[] }>({ projects: [], tags: [] })
  export async function reload() {
    try { colls = await call('files.collections') } catch { /* ohne Projekte weiter */ }
  }
  $effect(() => {
    app.filesVersion
    app.data.fileProjects
    untrack(reload)
  })

  const rootIcon: Record<string, string> = { queue: 'queue', archive: 'archive', library: 'folder' }

  async function addLibrary() {
    const p = await app.run<string | null>('dialog.folder', { title: t('Ordner zur Bibliothek hinzufügen') })
    if (!p) return
    const name = p.split('\\').filter(Boolean).pop() ?? p
    const libs = [...app.data.settings.libraries, { id: Math.random().toString(16).slice(2, 14), name, path: p }]
    await app.saveSettings({ libraries: libs })
    await app.loadRoots()
    ongo(p)
  }
</script>

<aside class="places">
  {#each app.roots as r (r.id)}
    {@const target = r.kind === 'queue' ? 'queue' : r.path}
    <button
      class="place"
      class:gap={r.kind === 'queue'}
      class:on={current === r.id}
      class:drop={dropTarget != null && (dropTarget === r.path || dropTarget === target)}
      onclick={() => ongo(r.path)}
      ondragover={(e) => ondragover?.(e, target)}
      ondragleave={() => ondragleave?.()}
      ondrop={(e) => ondrop?.(e, target)}
      title={r.path}
    >
      <Icon name={rootIcon[r.kind]} size={17} />
      <span class="grow ellipsis">{t(r.name)}</span>
      {#if !r.exists}<Icon name="alert" size={14} class="warn" />{:else}<span class="faint small num">{r.count}</span>{/if}
    </button>
  {/each}
  <button class="place" class:on={current === 'downloads'} onclick={() => app.go('downloads')} title={t('Neue Druckdateien aus dem Download-Ordner')}>
    <Icon name="download" size={17} />
    <span class="grow ellipsis">{t('Downloads')}</span>
    {#if app.newDownloads}<span class="fresh num">{app.newDownloads}</span>{/if}
  </button>
  <button class="place add" onclick={addLibrary}><Icon name="plus" size={16} /><span>{t('Ordner hinzufügen')}</span></button>
  {#if colls.projects.length}
    <h4 class="phead">{t('Projekte')}</h4>
    {#each colls.projects as p (p.name)}
      <button class="place" class:on={coll?.kind === 'project' && coll.name === p.name} onclick={() => oncoll('project', p.name)}>
        <Icon name="folder2" size={16} /><span class="grow ellipsis">{p.name}</span><span class="faint small num">{p.count}</span>
      </button>
    {/each}
  {/if}
  {#if colls.tags.length}
    <h4 class="phead">{t('Schlagwörter')}</h4>
    <div class="tagcloud">
      {#each colls.tags as tg (tg.name)}
        <button class="tagc" class:on={coll?.kind === 'tag' && coll.name === tg.name} onclick={() => oncoll('tag', tg.name)}>#{tg.name}<span class="faint">{tg.count}</span></button>
      {/each}
    </div>
  {/if}
</aside>

<style>
  .places {
    display: flex;
    flex-direction: column;
    gap: 2px;
    padding: 4px 14px 20px 0;
    overflow: auto;
  }
  .place {
    display: flex;
    align-items: center;
    gap: 10px;
    height: 36px;
    padding: 0 10px;
    border: 1px solid transparent;
    border-radius: var(--r-sm);
    background: none;
    color: var(--text-2);
    cursor: pointer;
    text-align: left;
    font-weight: 540;
  }
  .place:hover {
    background: var(--hover);
  }
  .place.on {
    background: var(--raised);
    color: var(--text);
  }
  .place.on :global(.icon) {
    color: var(--accent-text);
  }
  .place.drop {
    border-color: var(--accent);
    background: var(--accent-soft);
  }
  .place.gap {
    margin-top: 10px;
  }
  .place.add {
    color: var(--muted);
    margin-top: 6px;
  }
  .phead {
    margin: 16px 10px 4px;
    font-size: 12px;
    font-weight: 600;
    color: var(--faint);
  }
  .tagcloud {
    display: flex;
    flex-wrap: wrap;
    gap: 5px;
    padding: 2px 6px;
  }
  .tagc {
    display: inline-flex;
    gap: 5px;
    align-items: center;
    border: 1px solid var(--line);
    background: none;
    color: var(--text-2);
    border-radius: 14px;
    padding: 2px 9px;
    font-size: 12.5px;
    cursor: pointer;
  }
  .tagc:hover {
    background: var(--hover);
  }
  .tagc.on {
    border-color: var(--accent);
    color: var(--accent-text);
  }
  .places :global(.warn) {
    color: var(--warn);
  }
  .fresh {
    min-width: 18px;
    padding: 0 5px;
    border-radius: 9px;
    font-size: 11.5px;
    line-height: 18px;
    text-align: center;
    background: var(--accent);
    color: var(--accent-ink);
  }
</style>
