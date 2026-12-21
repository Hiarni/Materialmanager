<script lang="ts">
  import { app } from '../state.svelte'
  import Icon from './Icon.svelte'
  import { date, num } from '../util'
  import type { MaintView } from '../types'

  let { printerId }: { printerId: string } = $props()

  const tasks = $derived((app.data.maintenance ?? []).filter((m) => m.printerId === printerId).sort((a, b) => b.ratio - a.ratio))

  // Bearbeiten oder neu anlegen in einer Zeile
  let edit = $state<{ id: string | null; name: string; hours: number | null; days: number | null } | null>(null)

  function interval(m: MaintView) {
    const p: string[] = []
    if (m.everyHours) p.push(`alle ${num(m.everyHours)} Druckstunden`)
    if (m.everyDays) p.push(`alle ${m.everyDays} Tage`)
    return p.join(' oder ')
  }

  function left(m: MaintView) {
    if (m.due) return 'fällig'
    const p: string[] = []
    if (m.everyHours) p.push(`noch ${num(Math.max(0, m.everyHours - m.hoursSince))} h`)
    if (m.everyDays) p.push(`noch ${Math.max(0, m.everyDays - m.daysSince)} Tage`)
    return p.join(', ')
  }

  async function save() {
    if (!edit) return
    const r = await app.run('maint.save', { id: edit.id ?? '', printerId, name: edit.name, everyHours: edit.hours || null, everyDays: edit.days || null })
    if (r !== undefined) edit = null
  }

  async function remove(m: MaintView) {
    const ok = await app.confirm('Aufgabe entfernen?', `„${m.name}“ wird nicht mehr erinnert.`, 'Entfernen', true)
    if (ok) await app.run('maint.delete', { id: m.id })
  }
</script>

<div class="panel maint">
  <div class="uhead">
    <strong>Wartung</strong>
    <span class="grow"></span>
    {#if tasks.length === 0}
      <button class="btn sm ghost" onclick={() => app.run('maint.suggest', { printerId }, 'Vorschläge übernommen')}>Vorschläge übernehmen</button>
    {/if}
    <button class="btn sm" onclick={() => (edit = { id: null, name: '', hours: 100, days: null })}><Icon name="plus" size={15} /> Aufgabe</button>
  </div>

  {#if edit}
    <form class="edit" onsubmit={(e) => { e.preventDefault(); save() }}>
      <input class="input grow" bind:value={edit.name} placeholder="z. B. Düse reinigen" required />
      <div class="input-group w"><input class="input num" type="number" min="0" step="1" bind:value={edit.hours} placeholder="–" /><span class="unit">h</span></div>
      <span class="faint small">oder</span>
      <div class="input-group w"><input class="input num" type="number" min="0" step="1" bind:value={edit.days} placeholder="–" /><span class="unit">Tage</span></div>
      <button class="btn sm primary" type="submit">Speichern</button>
      <button class="btn sm ghost" type="button" onclick={() => (edit = null)}>Abbrechen</button>
    </form>
  {/if}

  {#if tasks.length === 0 && !edit}
    <p class="faint small pad">Erinnert an Pflege nach Druckstunden oder Tagen. Die Stunden kommen aus dem Druckverlauf. Die Vorschläge sind allgemeine Richtwerte, das Handbuch des Druckers hat Vorrang.</p>
  {:else}
    <ul>
      {#each tasks as m (m.id)}
        <li class:due={m.due}>
          <div class="grow info">
            <strong class="ellipsis">{m.name}</strong>
            <span class="muted small">{interval(m)}, zuletzt {date(m.doneAt)}</span>
            <div class="bar"><i style:width="{Math.min(100, m.ratio * 100)}%"></i></div>
          </div>
          <span class="state small" class:warnc={m.due}>{left(m)}</span>
          <button class="btn sm" class:primary={m.due} onclick={() => app.run('maint.done', { id: m.id }, `„${m.name}“ erledigt`)}><Icon name="check" size={14} /> Erledigt</button>
          <button class="btn icon sm ghost" title="Bearbeiten" onclick={() => (edit = { id: m.id, name: m.name, hours: m.everyHours, days: m.everyDays })}><Icon name="edit" size={14} /></button>
          <button class="btn icon sm ghost" title="Entfernen" onclick={() => remove(m)}><Icon name="trash" size={14} /></button>
        </li>
      {/each}
    </ul>
  {/if}
</div>

<style>
  .maint {
    padding: 14px 16px;
    margin-top: 16px;
  }
  .uhead {
    display: flex;
    align-items: center;
    gap: 8px;
    margin-bottom: 8px;
  }
  .edit {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 8px 0 12px;
    flex-wrap: wrap;
  }
  .edit .grow {
    min-width: 200px;
  }
  .w {
    width: 110px;
  }
  ul {
    list-style: none;
    margin: 0;
    padding: 0;
  }
  li {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 10px 0;
    border-top: 1px solid var(--line);
  }
  .info {
    display: flex;
    flex-direction: column;
    gap: 3px;
    min-width: 0;
  }
  .bar {
    height: 4px;
    max-width: 320px;
    margin-top: 3px;
  }
  li.due .bar i {
    background: var(--warn);
  }
  .state {
    width: 120px;
    text-align: right;
    color: var(--muted);
  }
  .warnc {
    color: var(--warn);
    font-weight: 650;
  }
  .pad {
    margin: 4px 0 2px;
  }
</style>
