<script lang="ts">
  import { shade, isLight } from '../util'

  interface Props {
    colors: string[]
    pct?: number
    size?: number
    variant?: string
    active?: boolean
    empty?: boolean
    unknown?: boolean
    /** Refill: nur der Filamentwickel, ohne Flansch und Nabe (sofort als „ohne Spule“ erkennbar) */
    refill?: boolean
  }
  let { colors, pct = 1, size = 96, variant = '', active = false, empty = false, unknown = false, refill = false }: Props = $props()

  const uid = Math.random().toString(36).slice(2, 9)
  const HUB = 17
  const MAX = 43

  // Volumen ist proportional zur Ringfläche: r² - hub²
  const radius = $derived(Math.sqrt(HUB * HUB + Math.max(0, Math.min(1, pct)) * (MAX * MAX - HUB * HUB)))
  const list = $derived((colors?.length ? colors : ['#888888']).slice(0, 6))
  const v = $derived(variant.toLowerCase())
  const silk = $derived(/silk|seide|glanz|metal|galaxy|sparkle/.test(v))
  const matte = $derived(/matt|matte/.test(v))
  const translucent = $derived(/transl|transp|klar|clear/.test(v))
  const base = $derived(list[0])

  function sector(r1: number, r2: number, a0: number, a1: number) {
    const p = (r: number, a: number) => `${50 + r * Math.cos(a)} ${50 + r * Math.sin(a)}`
    const large = a1 - a0 > Math.PI ? 1 : 0
    return `M${p(r2, a0)} A${r2} ${r2} 0 ${large} 1 ${p(r2, a1)} L${p(r1, a1)} A${r1} ${r1} 0 ${large} 0 ${p(r1, a0)} Z`
  }

  // Ring statt Scheibe: beim Refill bleibt die Mitte offen (keine Nabe, die sie verdeckt)
  function annulus(r1: number, r2: number) {
    return `M${50 - r2} 50a${r2} ${r2} 0 1 0 ${2 * r2} 0a${r2} ${r2} 0 1 0 ${-2 * r2} 0ZM${50 - r1} 50a${r1} ${r1} 0 1 1 ${2 * r1} 0a${r1} ${r1} 0 1 1 ${-2 * r1} 0Z`
  }

  const rings = $derived.by(() => {
    const out: number[] = []
    for (let r = HUB + 2.2; r < radius - 0.6; r += 2.4) out.push(r)
    return out
  })
</script>

<svg width={size} height={size} viewBox="0 0 100 100" class="spool" class:active class:unknown aria-hidden="true">
  <defs>
    <radialGradient id="sheen-{uid}" cx="38%" cy="30%" r="75%">
      <stop offset="0" stop-color="#fff" stop-opacity={silk ? 0.55 : matte ? 0.06 : 0.22} />
      <stop offset="0.45" stop-color="#fff" stop-opacity="0" />
      <stop offset="1" stop-color="#000" stop-opacity={matte ? 0.12 : 0.25} />
    </radialGradient>
    <radialGradient id="flange-{uid}" cx="50%" cy="40%" r="65%">
      <stop offset="0" stop-color="var(--flange)" />
      <stop offset="1" stop-color="var(--flange-2)" />
    </radialGradient>
  </defs>

  {#if refill}
    <!-- Refill: gestrichelter Umriss in der Refill-Farbe, wo sonst der Flansch wäre -->
    <circle cx="50" cy="50" r="48" fill="none" stroke="var(--refill)" stroke-width="2" stroke-dasharray="5 4" stroke-linecap="round" />
  {:else}
    <!-- Flansch -->
    <circle cx="50" cy="50" r="48" fill="url(#flange-{uid})" />
    <circle cx="50" cy="50" r="47.3" fill="none" stroke="rgb(255 255 255 / 0.06)" stroke-width="0.8" />
    <circle cx="50" cy="50" r={MAX + 0.7} fill="none" stroke="rgb(0 0 0 / 0.18)" stroke-width="0.6" />
  {/if}

  {#if !empty && !unknown && pct > 0.003}
    <!-- aufgewickeltes Filament -->
    {#if list.length === 1 && refill}
      <path d={annulus(HUB, radius)} fill={base} fill-rule="evenodd" opacity={translucent ? 0.72 : 1} />
    {:else if list.length === 1}
      <circle cx="50" cy="50" r={radius} fill={base} opacity={translucent ? 0.72 : 1} />
    {:else}
      {#each list as c, i}
        <path d={sector(HUB, radius, (i / list.length) * Math.PI * 2 - Math.PI / 2, ((i + 1) / list.length) * Math.PI * 2 - Math.PI / 2 + 0.002)} fill={c} />
      {/each}
    {/if}
    {#each rings as r}
      <circle cx="50" cy="50" r={r} fill="none" stroke={isLight(base) ? shade(base, -0.18) : shade(base, 0.12)} stroke-opacity="0.45" stroke-width="0.45" />
    {/each}
    {#if refill}<path d={annulus(HUB, radius)} fill="url(#sheen-{uid})" fill-rule="evenodd" />
    {:else}<circle cx="50" cy="50" r={radius} fill="url(#sheen-{uid})" />{/if}
    <circle cx="50" cy="50" r={radius} fill="none" stroke="rgb(0 0 0 / 0.25)" stroke-width="0.5" />
  {:else if unknown}
    <circle cx="50" cy="50" r={MAX - 4} fill="none" stroke="var(--faint)" stroke-width="1.2" stroke-dasharray="2.5 3" />
  {/if}

  {#if refill}
    <circle cx="50" cy="50" r={HUB} fill="none" stroke="var(--refill)" stroke-width="1.2" stroke-dasharray="3 3" />
  {:else}
  <!-- Nabe -->
  <circle cx="50" cy="50" r={HUB} fill="var(--flange)" />
  <circle cx="50" cy="50" r={HUB} fill="none" stroke="rgb(0 0 0 / 0.25)" stroke-width="0.6" />
  {#each [0, 1, 2] as k}
    <circle cx={50 + 11 * Math.cos((k * 2 * Math.PI) / 3 - Math.PI / 2)} cy={50 + 11 * Math.sin((k * 2 * Math.PI) / 3 - Math.PI / 2)} r="2.6" fill="var(--hub)" />
  {/each}
  <circle cx="50" cy="50" r="5.2" fill="var(--hub)" />
  {/if}

  {#if active}
    <circle cx="50" cy="50" r="48" fill="none" stroke="var(--accent)" stroke-width="2.2" class="pulse" />
  {/if}
</svg>

<style>
  .spool {
    display: block;
    flex: none;
    overflow: visible;
  }
  .pulse {
    animation: pulse 1.8s ease-in-out infinite;
    transform-origin: 50% 50%;
  }
  @keyframes pulse {
    0%,
    100% {
      opacity: 1;
    }
    50% {
      opacity: 0.35;
    }
  }
</style>
