<script lang="ts">
  // Meldungen sowie Bestätigen- und Eingabe-Dialoge für die ganze App
  import { app } from '../state.svelte'
  import Icon from './Icon.svelte'
  import Modal from './Modal.svelte'
  import { t } from '../i18n.svelte'

  let promptValue = $state('')
  let promptInput = $state<HTMLInputElement>()

  $effect(() => {
    if (app.promptReq) {
      promptValue = app.promptReq.value
      const sel = app.promptReq.select
      setTimeout(() => {
        promptInput?.focus()
        if (sel) promptInput?.setSelectionRange(sel[0], sel[1])
        else promptInput?.select()
      }, 30)
    }
  })

  function answerConfirm(v: boolean) {
    const r = app.confirmReq
    app.confirmReq = null
    r?.resolve(v)
  }

  function answerPrompt(v: string | null) {
    const r = app.promptReq
    app.promptReq = null
    r?.resolve(v)
  }

  const icons = { ok: 'check', info: 'info', warn: 'alert', bad: 'alert' }
</script>

<div class="toasts" aria-live="polite">
  {#each app.toasts as toast (toast.id)}
    <div class="toast {toast.kind}">
      <Icon name={icons[toast.kind]} size={17} />
      <span class="grow">{toast.text}</span>
      {#if toast.action}
        <button class="btn sm ghost" onclick={() => { toast.action?.run(); app.dismiss(toast.id) }}>{toast.action.label}</button>
      {/if}
      <button class="x" onclick={() => app.dismiss(toast.id)} aria-label={t('Schließen')}><Icon name="close" size={14} /></button>
    </div>
  {/each}
</div>

{#if app.confirmReq}
  {@const c = app.confirmReq}
  <Modal title={c.title} width={460} onclose={() => answerConfirm(false)}>
    <p class="text">{c.text}</p>
    {#snippet footer()}
      <button class="btn ghost" onclick={() => answerConfirm(false)}>{t('Abbrechen')}</button>
      <button class="btn {c.danger ? 'danger solid' : 'primary'}" onclick={() => answerConfirm(true)}>{c.ok}</button>
    {/snippet}
  </Modal>
{/if}

{#if app.promptReq}
  {@const p = app.promptReq}
  <Modal title={p.title} width={460} onclose={() => answerPrompt(null)}>
    <form id="prompt-form" onsubmit={(e) => { e.preventDefault(); if (promptValue.trim() || p.allowEmpty) answerPrompt(promptValue.trim()) }}>
      <label class="field">
        <span>{p.label}</span>
        <input class="input" bind:value={promptValue} bind:this={promptInput} />
      </label>
    </form>
    {#snippet footer()}
      <button class="btn ghost" onclick={() => answerPrompt(null)}>{t('Abbrechen')}</button>
      <button class="btn primary" type="submit" form="prompt-form" disabled={!promptValue.trim() && !p.allowEmpty}>{p.ok}</button>
    {/snippet}
  </Modal>
{/if}

<style>
  .toasts {
    position: fixed;
    right: 20px;
    bottom: 20px;
    z-index: 200;
    display: flex;
    flex-direction: column;
    gap: 8px;
    width: min(420px, calc(100vw - 40px));
  }
  .toast {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 11px 10px 11px 14px;
    border-radius: var(--r-md);
    background: var(--raised);
    border: 1px solid var(--line-2);
    box-shadow: var(--shadow);
    animation: up 0.2s var(--ease);
    font-weight: 520;
  }
  .toast.ok :global(.icon) {
    color: var(--ok);
  }
  .toast.info :global(.icon) {
    color: var(--info);
  }
  .toast.warn :global(.icon) {
    color: var(--warn);
  }
  .toast.bad {
    border-color: color-mix(in oklab, var(--bad) 50%, var(--line-2));
  }
  .toast.bad :global(.icon) {
    color: var(--bad);
  }
  .x {
    border: 0;
    background: none;
    color: var(--muted);
    cursor: pointer;
    padding: 4px;
    border-radius: 5px;
  }
  .x:hover {
    background: var(--hover);
  }
  .text {
    margin: 0;
    color: var(--text-2);
    white-space: pre-line;
  }
  @keyframes up {
    from {
      opacity: 0;
      transform: translateY(10px);
    }
  }
</style>
