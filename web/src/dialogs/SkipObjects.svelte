<script lang="ts">
  import { app } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { isBambu } from '../lib/printers'
  import { t, tn } from '../lib/i18n.svelte'

  let { printerId, onclose }: { printerId: string; onclose: () => void } = $props()

  interface Obj { id: number; name: string; skipped: boolean }
  let objects = $state<Obj[] | null>(null)
  let plate = $state(1)
  let error = $state('')
  let picked = $state<number[]>([])
  let busy = $state(false)
  let filter = $state('')

  const skippedNow = $derived(new Set(app.printers[printerId]?.skippedObjects ?? []))
  const shown = $derived((objects ?? []).filter((o) => !filter.trim() || o.name.toLowerCase().includes(filter.trim().toLowerCase())))
  const left = $derived((objects ?? []).filter((o) => !o.skipped && !skippedNow.has(o.id)).length)

  $effect(() => {
    printerId
    load()
  })

  // Druck, zu dem die Liste gehört
  let file = ''

  async function load() {
    error = ''
    file = app.printers[printerId]?.file ?? ''
    try {
      const r = await call<{ plate: number; objects: Obj[] }>('printer.objects', { id: printerId })
      objects = r.objects
      plate = r.plate
    } catch (e: any) {
      error = e?.message ?? String(e)
    }
  }

  function toggle(id: number) {
    picked = picked.includes(id) ? picked.filter((x) => x !== id) : [...picked, id]
  }

  async function skip() {
    if (!picked.length) return
    if (picked.length >= left) return app.toast(t('Mindestens ein Objekt muss weiterlaufen. Sonst den Druck abbrechen.'), 'warn')
    const names = (objects ?? []).filter((o) => picked.includes(o.id)).map((o) => o.name || t('Objekt {id}', { id: o.id }))
    const ok = await app.confirm(
      tn(picked.length, 'Objekt überspringen?', '{n} Objekte überspringen?'),
      t('{names} wird ab der nächsten Schicht nicht mehr gedruckt. Das lässt sich nicht zurücknehmen.', { names: names.join(', ') }),
      t('Überspringen'),
      true,
    )
    if (!ok) return
    busy = true
    try {
      await call('printer.skip', { id: printerId, objects: picked, names: (objects ?? []).filter((o) => picked.includes(o.id)).map((o) => o.name), file })
      app.toast(tn(picked.length, 'Objekt wird übersprungen', '{n} Objekte werden übersprungen'), 'ok')
      onclose()
    } catch (e) {
      app.error(e)
    } finally {
      busy = false
    }
  }
</script>

<Modal title={t('Objekte überspringen')} subtitle={t('Misslingt ein Teil auf der Platte, druckt der Rest einfach weiter.')} width={520} {onclose}>
  {#if error}
    <div class="msg bad"><Icon name="alert" size={16} /><span>{error}</span></div>
    <p class="muted small">{t('Die App braucht die 3MF-Datei des laufenden Drucks, entweder auf dem PC (aus Warteschlange oder Archiv gestartet) oder auf der Speicherkarte des Druckers.')}</p>
  {:else if !objects}
    <p class="muted">{t('Liest die Objekte aus der Datei …')}</p>
  {:else if objects.length < 2}
    <p class="muted">{t('Auf Platte {plate} liegt nur ein Objekt. Überspringen geht erst ab zwei Objekten.', { plate })}</p>
  {:else}
    {#if objects.length > 8}
      <div class="search" style="margin-bottom:10px">
        <Icon name="search" size={16} />
        <input class="input" placeholder={t('Objekt suchen')} bind:value={filter} style="width:100%" />
      </div>
    {/if}
    <ul class="objs">
      {#each shown as o (o.id)}
        {@const done = o.skipped || skippedNow.has(o.id)}
        <li>
          <label class="obj" class:done class:on={picked.includes(o.id)}>
            <input type="checkbox" disabled={done} checked={done || picked.includes(o.id)} onchange={() => toggle(o.id)} />
            <span class="grow ellipsis">{o.name || t('Objekt {id}', { id: o.id })}</span>
            {#if done}<span class="badge">{t('übersprungen')}</span>{:else}<span class="faint small num">{t('ID {id}', { id: o.id })}</span>{/if}
          </label>
        </li>
      {/each}
    </ul>
    <p class="faint small foot">{isBambu(app.printers[printerId]) ? t('Platte {plate}, {n} Objekte, {left} laufen noch. Die Namen stammen aus Bambu Studio.', { plate, n: objects.length, left }) : t('{n} Objekte, {left} laufen noch. Die Namen stammen aus dem Slicer.', { n: objects.length, left })}</p>
  {/if}
  {#snippet footer()}
    <span class="grow"></span>
    <button class="btn ghost" onclick={onclose}>{t('Abbrechen')}</button>
    <button class="btn danger" disabled={!picked.length || busy} onclick={skip}><Icon name="skip" size={16} /> {picked.length > 1 ? t('{n} überspringen', { n: picked.length }) : t('Überspringen')}</button>
  {/snippet}
</Modal>

<style>
  .objs {
    list-style: none;
    margin: 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 3px;
    max-height: 380px;
    overflow: auto;
  }
  .obj {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 9px 12px;
    border: 1px solid transparent;
    border-radius: var(--r-sm);
    cursor: pointer;
  }
  .obj:hover {
    background: var(--hover);
  }
  .obj.on {
    border-color: var(--bad);
    background: color-mix(in srgb, var(--bad) 10%, transparent);
  }
  .obj.done {
    opacity: 0.55;
    cursor: default;
    text-decoration: line-through;
  }
  .foot {
    margin: 10px 0 0;
  }
  .msg {
    display: flex;
    gap: 8px;
    align-items: flex-start;
    color: var(--bad);
    margin-bottom: 8px;
  }
</style>
