<script lang="ts">
  import QRCode from 'qrcode'
  import { app } from '../lib/state.svelte'
  import Modal from '../lib/components/Modal.svelte'
  import { spoolTitle } from '../lib/util'
  import type { Spool } from '../lib/types'
  import { t } from '../lib/i18n.svelte'
  import { call } from '../lib/api'

  let { ids }: { ids: string[] } = $props()
  const spools = ids.map((i) => app.spoolsById.get(i)).filter(Boolean) as Spool[]
  let size = $state<'small' | 'large'>('small')
  let qrs = $state<Record<string, string>>({})

  // Läuft die Handy-Seite, öffnet der Code dort die Spule; sonst Nummer und Eckdaten, lesbar mit jeder QR-App
  let web = $state<string | null>(null)
  call<{ running: boolean; urls: string[] }>('web.status').then((w) => (web = w.running ? (w.urls[0] ?? null) : null)).catch(() => {})
  const phone = $derived(web != null && app.data.settings.labelPhone)

  $effect(() => {
    for (const s of spools) {
      const text = phone ? `${web}/s/${s.number}` : `MM#${s.number} ${s.brand} ${spoolTitle(s)} ${s.colorName} ${s.colors[0]}`.trim()
      QRCode.toDataURL(text, { margin: 0, width: 220, errorCorrectionLevel: 'M' }).then((u) => (qrs[s.id] = u))
    }
  })

  function print() {
    const el = document.getElementById('labels')!
    const w = window.open('', '_blank', 'width=800,height=600')
    // In WebView2 öffnet sich kein Fenster: dann über ein unsichtbares iframe drucken
    const html = `<!doctype html><html><head><meta charset="utf-8"><title>${t('Etiketten')}</title><style>
      @page { margin: 8mm }
      /* Etikettendrucker: das Blatt ist selbst das Etikett */
      @media (max-width: 100mm) { @page { margin: 0 } .labels { gap: 0 !important } }
      body { font-family: 'Segoe UI', sans-serif; margin: 0 }
      .labels { display: flex; flex-wrap: wrap; gap: 3mm }
      .label { box-sizing: border-box; display: flex; gap: 3mm; align-items: center; border: 0.3mm solid #999; border-radius: 2mm; padding: 2.5mm; break-inside: avoid }
      .small .label { width: 62mm; height: 29mm }
      .large .label { width: 89mm; height: 36mm }
      img { width: 22mm; height: 22mm }
      .large img { width: 28mm; height: 28mm }
      .t { display: flex; flex-direction: column; gap: 0.6mm; min-width: 0 }
      .n { font-size: 7pt; color: #555 }
      .c { font-size: 11pt; font-weight: 700; line-height: 1.1 }
      .m { font-size: 8pt }
      .sw { display: inline-block; width: 3mm; height: 3mm; border-radius: 50%; border: 0.2mm solid #888; vertical-align: -0.4mm; margin-right: 1mm; print-color-adjust: exact }
    </style></head><body>${el.outerHTML}</body></html>`
    if (w) {
      w.document.write(html)
      w.document.close()
      w.focus()
      w.print()
      return
    }
    const f = document.createElement('iframe')
    f.style.position = 'fixed'
    // Breite wie A4 und außerhalb des Fensters: die Regel für Etikettendrucker darf nie am schmalen iframe hängen
    f.style.width = '210mm'
    f.style.left = '-300mm'
    f.style.height = '0'
    f.style.border = '0'
    document.body.appendChild(f)
    f.contentDocument!.open()
    f.contentDocument!.write(html)
    f.contentDocument!.close()
    setTimeout(() => {
      f.contentWindow!.focus()
      f.contentWindow!.print()
      setTimeout(() => f.remove(), 1000)
    }, 250)
  }
</script>

<Modal title={spools.length > 1 ? t('{n} Etiketten', { n: spools.length }) : t('Etikett')} subtitle={t('Für Spulenseite, Trockenbox oder Regal')} width={680} onclose={() => (app.labelSpools = null)}>
  <div class="row" style="margin-bottom:14px">
    <div class="seg">
      <button class:on={size === 'small'} onclick={() => (size = 'small')}>62 × 29 mm</button>
      <button class:on={size === 'large'} onclick={() => (size = 'large')}>89 × 36 mm</button>
    </div>
    <span class="muted small">{t('Passt auf gängige Etikettendrucker (z. B. Brother DK) und auf A4.')}</span>
  </div>
  {#if web}
    <label class="phone">
      <input type="checkbox" class="toggle" checked={app.data.settings.labelPhone} onchange={(e) => app.saveSettings({ labelPhone: (e.currentTarget as HTMLInputElement).checked })} />
      <span><strong>{t('Code öffnet die Spule am Handy')}</strong><span class="muted small">{t('Führt zu {url}. Bekommt der PC vom Router eine andere Adresse, passt der Code nicht mehr; dem PC dort am besten eine feste geben.', { url: web })}</span></span>
    </label>
  {/if}
  <div class="paper">
    <div id="labels" class="labels {size}">
      {#each spools as s (s.id)}
        <div class="label">
          {#if qrs[s.id]}<img src={qrs[s.id]} alt="" />{/if}
          <div class="t">
            <span class="n">#{s.number} {s.brand}</span>
            <span class="c"><span class="sw" style:background={s.colors[0]}></span>{s.colorName ? t(s.colorName) : s.colors[0]}</span>
            <span class="m">{spoolTitle(s)} {s.diameter} mm</span>
            <span class="m">{s.nozzleMin ?? ''}{s.nozzleMin || s.nozzleMax ? '–' : ''}{s.nozzleMax ?? ''}{s.nozzleMin || s.nozzleMax ? ' °C' : ''}</span>
          </div>
        </div>
      {/each}
    </div>
  </div>
  {#snippet footer()}
    <button class="btn ghost" onclick={() => (app.labelSpools = null)}>{t('Schließen')}</button>
    <button class="btn primary" onclick={print}>{t('Drucken')}</button>
  {/snippet}
</Modal>

<style>
  .phone {
    display: flex;
    gap: 12px;
    align-items: flex-start;
    margin-bottom: 14px;
    cursor: pointer;
  }
  .phone span {
    display: flex;
    flex-direction: column;
    gap: 2px;
  }
  .paper {
    background: #fff;
    color: #111;
    border-radius: var(--r-sm);
    padding: 14px;
    max-height: 420px;
    overflow: auto;
  }
  .labels {
    display: flex;
    flex-wrap: wrap;
    gap: 10px;
  }
  .label {
    display: flex;
    gap: 10px;
    align-items: center;
    border: 1px solid #999;
    border-radius: 7px;
    padding: 9px;
  }
  .small .label {
    width: 234px;
    height: 110px;
  }
  .large .label {
    width: 336px;
    height: 136px;
  }
  img {
    width: 84px;
    height: 84px;
  }
  .large img {
    width: 106px;
    height: 106px;
  }
  .t {
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
  }
  .n {
    font-size: 10px;
    color: #555;
  }
  .c {
    font-size: 15px;
    font-weight: 700;
    line-height: 1.1;
  }
  .m {
    font-size: 11px;
  }
  .sw {
    display: inline-block;
    width: 11px;
    height: 11px;
    border-radius: 50%;
    border: 1px solid #888;
    vertical-align: -1px;
    margin-right: 4px;
  }
</style>
