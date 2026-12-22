<script lang="ts">
  // Spule oder Refill auf einen Blick: Refills (ohne Spule) bekommen ein gefülltes Abzeichen in eigener Farbe
  import { app } from '../state.svelte'
  import Icon from './Icon.svelte'
  import { t } from '../i18n.svelte'

  interface Props {
    mount: 'spool' | 'refill' | undefined
    /** Immer zeigen, auch wenn die Einstellungen es für Spulen ausblenden */
    always?: boolean
  }
  let { mount, always = false }: Props = $props()
  const s = $derived(app.data.settings)
</script>

{#if mount === 'refill' && (always || s.refillHighlight !== false)}
  <span class="badge refill" title={t('Refill: ohne Spule gekauft, braucht eine Mehrwegspule')}><Icon name="refill" size={12} stroke={2.2} /> {t('Refill')}</span>
{:else if mount === 'refill'}
  <span class="badge mount">{t('Refill')}</span>
{:else if always || s.mountBadgeSpool}
  <span class="badge mount" title={t('Mit eigener Spule gekauft')}><Icon name="spool" size={12} /> {t('Spule')}</span>
{/if}
