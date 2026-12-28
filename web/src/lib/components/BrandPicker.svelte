<script lang="ts">
  // Markenfeld: zeigt beim Öffnen immer alle Marken (Favoriten oben), Tippen filtert, unten „Hersteller anlegen“
  import { tick } from 'svelte'
  import { app } from '../state.svelte'
  import Icon from './Icon.svelte'
  import { allBrands, isFavorite, sameBrand } from '../brands'
  import { t } from '../i18n.svelte'

  interface Props {
    value: string
    onchange?: () => void
    placeholder?: string
    label?: string
    small?: boolean
  }
  let { value = $bindable(), onchange, placeholder = '', label = t('Marke'), small = false }: Props = $props()

  const uid = $props.id()
  let input: HTMLInputElement
  let pop = $state<HTMLDivElement>()
  let open = $state(false)
  let typed = $state(false)   // erst Tippen filtert: beim Öffnen steht die ganze Liste da
  let idx = $state(-1)
  let before = ''

  const all = $derived(allBrands())
  const list = $derived.by(() => {
    const q = value.trim().toLowerCase()
    return typed && q ? all.filter((n) => n.toLowerCase().includes(q)) : all
  })
  const known = $derived(all.some((n) => sameBrand(n, value)))
  const favs = $derived(list.filter(isFavorite).length)

  function place() {
    if (!pop) return
    const r = input.getBoundingClientRect()
    const below = innerHeight - r.bottom - 14
    const up = below < 220 && r.top > below
    pop.style.left = `${r.left}px`
    pop.style.width = `${Math.max(r.width, 230)}px`
    pop.style.maxHeight = `${Math.min(340, up ? r.top - 14 : below)}px`
    pop.style.top = up ? 'auto' : `${r.bottom + 5}px`
    pop.style.bottom = up ? `${innerHeight - r.top + 5}px` : 'auto'
  }

  async function show() {
    if (open) return
    open = true
    typed = false
    idx = all.findIndex((n) => sameBrand(n, value))
    await tick()
    // In der obersten Ebene: sonst schnitte der Dialog die Liste an seinem Rand ab
    pop?.showPopover()
    place()
    scroll()
  }
  const scroll = () => pop?.querySelector('.on')?.scrollIntoView({ block: 'nearest' })

  function close() {
    open = false
    typed = false
  }

  function commit() {
    // Von Hand getippt: die vorhandene Schreibweise übernehmen, damit „sunlu“ keine zweite Marke wird
    const hit = all.find((n) => sameBrand(n, value))
    value = hit ?? value.trim()
    if (value !== before) onchange?.()
    before = value
  }

  function choose(name: string) {
    value = name
    close()
    commit()
  }

  function create() {
    const name = known ? '' : value.trim()
    close()
    app.brandDialog = { brand: null, name, onsaved: (n) => { choose(n); input?.focus() } }
  }

  async function key(e: KeyboardEvent) {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault()
      if (!open) return show()
      const n = list.length + 1
      idx = (idx + (e.key === 'ArrowDown' ? 1 : -1) + n) % n
      await tick()
      scroll()
    } else if (e.key === 'Enter' && open) {
      e.preventDefault()
      if (idx === list.length) create()
      else if (idx >= 0) choose(list[idx])
      else { close(); commit() }
    } else if (e.key === 'Escape' && open) {
      // Nur die Liste schließen, nicht das Fenster
      e.stopPropagation()
      close()
    }
  }
</script>

<svelte:window onresize={close} onscrollcapture={(e) => { if (open && !pop?.contains(e.target as Node)) place() }} />

<div class="bp" class:small>
  <input
    class="input" class:sm={small} type="text" bind:this={input} bind:value {placeholder} autocomplete="off"
    role="combobox" aria-expanded={open} aria-controls="{uid}-list" aria-autocomplete="list" aria-label={label}
    onfocus={() => (before = value)} onclick={show} oninput={() => { typed = true; idx = value.trim() ? 0 : -1; if (!open) show().then(() => { typed = true; idx = value.trim() ? 0 : -1 }) }}
    onkeydown={key} onblur={() => { close(); commit() }}
  />
  <button type="button" class="chev" tabindex="-1" aria-label={t('Alle Marken')} onmousedown={(e) => { e.preventDefault(); if (open) close(); else { input.focus(); show() } }}><Icon name="down" size={15} /></button>
  {#if open}
    <!-- Mausdruck abfangen: sonst verliert das Feld den Fokus und die Liste schließt vor dem Klick -->
    <div class="pop" id="{uid}-list" popover="manual" bind:this={pop} role="listbox" aria-label={label} tabindex="-1" onmousedown={(e) => e.preventDefault()}>
      <div class="opts">
        {#each list as n, i (n)}
          <button type="button" tabindex="-1" class="opt" class:on={i === idx} class:sel={sameBrand(n, value)} class:last={i === favs - 1 && favs < list.length} role="option" aria-selected={sameBrand(n, value)} onclick={() => choose(n)}>
            <span class="st">{#if isFavorite(n)}<Icon name="star" size={14} fill />{/if}</span>
            <span class="grow ellipsis">{n}</span>
            {#if sameBrand(n, value)}<Icon name="check" size={14} />{/if}
          </button>
        {:else}
          <p class="none faint small">{t('Diese Marke steht noch nicht in der Liste.')}</p>
        {/each}
      </div>
      <button type="button" tabindex="-1" class="opt new" class:on={idx === list.length} onclick={create}>
        <Icon name="plus" size={15} />
        <span class="grow">{!known && value.trim() ? t('„{name}“ als Hersteller anlegen', { name: value.trim() }) : t('Hersteller anlegen')}</span>
      </button>
    </div>
  {/if}
</div>

<style>
  .bp {
    position: relative;
    display: block;
  }
  .bp .input {
    width: 100%;
    padding-right: 32px;
  }
  .chev {
    position: absolute;
    right: 3px;
    top: 0;
    bottom: 0;
    width: 28px;
    display: grid;
    place-items: center;
    border: 0;
    background: none;
    color: var(--muted);
    cursor: pointer;
  }
  .chev:hover {
    color: var(--text);
  }
  .pop {
    position: fixed;
    inset: auto;
    margin: 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    overflow: hidden;
    border: 1px solid var(--line-2);
    border-radius: var(--r-md);
    background: var(--raised);
    color: var(--text);
    box-shadow: var(--shadow);
  }
  .opts {
    overflow: auto;
    padding: 5px;
    min-height: 0;
  }
  .opt {
    display: flex;
    align-items: center;
    gap: 8px;
    width: 100%;
    min-height: 32px;
    padding: 0 10px 0 6px;
    border: 0;
    border-radius: var(--r-sm);
    background: none;
    color: inherit;
    font: inherit;
    font-weight: 540;
    text-align: left;
    cursor: pointer;
  }
  .opt:hover,
  .opt.on {
    background: var(--hover);
  }
  .opt.sel {
    color: var(--accent-text);
  }
  /* Trennlinie zwischen Favoriten und dem Alphabet */
  .opt.last {
    margin-bottom: 11px;
    position: relative;
  }
  .opt.last::after {
    content: '';
    position: absolute;
    left: 6px;
    right: 6px;
    bottom: -6px;
    border-top: 1px solid var(--line);
  }
  .st {
    width: 16px;
    flex: none;
    display: grid;
    place-items: center;
    color: var(--accent-text);
  }
  .none {
    margin: 0;
    padding: 9px 10px;
  }
  .new {
    flex: none;
    min-height: 40px;
    padding: 7px 10px 7px 11px;
    line-height: 1.3;
    overflow-wrap: anywhere;
    border-top: 1px solid var(--line);
    border-radius: 0;
    color: var(--accent-text);
    font-weight: 620;
  }
</style>
