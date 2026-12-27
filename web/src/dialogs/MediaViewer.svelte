<script lang="ts" module>
  export interface MediaItem {
    kind: 'photo' | 'video'
    label: string
    src: string
    note?: string
    open?: () => void
    reveal?: () => void
    remove?: () => Promise<boolean> | boolean
  }
</script>

<script lang="ts">
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { app } from '../lib/state.svelte'
  import { t } from '../lib/i18n.svelte'

  let { title, subtitle = '', items, start = 0, onclose }: { title: string; subtitle?: string; items: MediaItem[]; start?: number; onclose: () => void } = $props()

  let list = $state(items.slice())
  let idx = $state(Math.min(start, Math.max(0, items.length - 1)))
  const cur = $derived(list[idx])

  function step(d: number) {
    if (list.length > 1) idx = (idx + d + list.length) % list.length
  }

  async function remove() {
    const item = cur
    if (!item?.remove) return
    if (!(await item.remove())) return
    list.splice(list.indexOf(item), 1)
    if (!list.length) onclose()
    else idx = Math.min(idx, list.length - 1)
  }

  function key(e: KeyboardEvent) {
    if (app.confirmReq) return   // die Löschnachfrage liegt darüber
    if ((e.target as HTMLElement)?.tagName === 'VIDEO') return
    if (e.key === 'ArrowRight') step(1)
    else if (e.key === 'ArrowLeft') step(-1)
  }
</script>

<svelte:window onkeydown={key} />

<Modal {title} {subtitle} width={980} {onclose}>
  {#if list.length > 1}
    <div class="seg pick">
      {#each list as m, i}
        <button class:on={i === idx} onclick={() => (idx = i)}><Icon name={m.kind === 'video' ? 'video' : 'image'} size={14} /> {m.label}</button>
      {/each}
    </div>
  {/if}
  {#if cur}
    <div class="stage">
      {#key cur.src}
        {#if cur.kind === 'video'}
          <!-- svelte-ignore a11y_media_has_caption -->
          <video src={cur.src} controls autoplay preload="metadata"></video>
        {:else}
          <img src={cur.src} alt={cur.label} />
        {/if}
      {/key}
      {#if list.length > 1}
        <button class="nav l" onclick={() => step(-1)} aria-label={t('Vorheriges')}><Icon name="left" size={20} /></button>
        <button class="nav r" onclick={() => step(1)} aria-label={t('Nächstes')}><Icon name="right" size={20} /></button>
      {/if}
    </div>
    {#if cur.note}<p class="muted small note">{cur.note}</p>{/if}
  {/if}
  {#snippet footer()}
    {#if cur?.remove}<button class="btn ghost danger-text" onclick={remove}><Icon name="trash" size={15} /> {t('Löschen')}</button>{/if}
    <span class="grow"></span>
    {#if cur?.reveal}<button class="btn" onclick={cur.reveal}><Icon name="folder" size={15} /> {t('Im Ordner zeigen')}</button>{/if}
    {#if cur?.open}<button class="btn" onclick={cur.open}><Icon name="external" size={15} /> {t('Mit Windows öffnen')}</button>{/if}
    <button class="btn primary" onclick={onclose}>{t('Schließen')}</button>
  {/snippet}
</Modal>

<style>
  .pick {
    margin-bottom: 12px;
  }
  .stage {
    position: relative;
    background: #0b0d10;
    border-radius: var(--r-sm);
    aspect-ratio: 16 / 9;
    display: grid;
    place-items: center;
    overflow: hidden;
  }
  .stage video,
  .stage img {
    width: 100%;
    height: 100%;
    object-fit: contain;
    display: block;
  }
  .nav {
    position: absolute;
    top: 50%;
    translate: 0 -50%;
    width: 38px;
    height: 38px;
    border-radius: 50%;
    border: 0;
    display: grid;
    place-items: center;
    background: rgb(0 0 0 / 0.45);
    color: #fff;
    cursor: pointer;
    opacity: 0;
    transition: opacity 0.15s;
  }
  .stage:hover .nav,
  .nav:focus-visible {
    opacity: 1;
  }
  .nav.l {
    left: 10px;
  }
  .nav.r {
    right: 10px;
  }
  .note {
    margin: 10px 0 0;
  }
  .danger-text {
    color: var(--bad);
  }
</style>
