<script lang="ts">
  // Hotend von der Seite: Heizblock, Düsenspitze, Farbe nach Material, Hochfluss mit längerem Schmelzbereich
  interface Props {
    material: string
    flow?: string
    kind?: 'hotend' | 'nozzle'
    size?: number
    dim?: boolean
  }
  let { material, flow = 'Standard', kind = 'hotend', size = 64, dim = false }: Props = $props()

  const tone = $derived(
    /edelstahl|stainless/i.test(material) ? ['#D5DAE1', '#9EA6B1'] :
    /gehärtet|hardened/i.test(material) ? ['#5B626D', '#30353D'] :
    /wolfram|tungsten/i.test(material) ? ['#3B3F46', '#1E2126'] :
    /messing|brass/i.test(material) ? ['#E1BE63', '#A9832F'] :
    /kupfer|copper/i.test(material) ? ['#D99A6C', '#9A5B34'] : ['#8C949F', '#5B626D'],
  )
  const hf = $derived(flow === 'Hochfluss')
  const top = $derived(kind === 'hotend' ? (hf ? 38 : 34) : 14)
  const gid = `ng${Math.random().toString(36).slice(2, 8)}`
</script>

<svg viewBox="0 0 64 64" width={size} height={size} aria-hidden="true" style:opacity={dim ? 0.55 : 1}>
  <defs>
    <linearGradient id={gid} x1="0" x2="1">
      <stop offset="0" stop-color={tone[1]} />
      <stop offset="0.45" stop-color={tone[0]} />
      <stop offset="1" stop-color={tone[1]} />
    </linearGradient>
  </defs>
  {#if kind === 'hotend'}
    <!-- Kühlkörper und Gehäuse -->
    <rect x="18" y="4" width="28" height="18" rx="4" fill="#3B4452" stroke="#4E5868" />
    {#each [8, 12, 16] as y}<rect x="21" y={y} width="22" height="1.6" rx=".8" fill="#56606F" />{/each}
    <!-- Induktionsspule / Heizblock -->
    <rect x="20" y="22" width="24" height={hf ? 16 : 12} rx="3" fill="#2E3643" />
    {#each hf ? [25, 29, 33] : [25, 29] as y}<rect x="20" y={y} width="24" height="2" fill="#F2A33A" opacity=".85" />{/each}
  {/if}
  <!-- Düse -->
  <path d="M23 {top} h18 v6 l-5 {kind === 'hotend' ? 10 : 22} h-8 l-5 -{kind === 'hotend' ? 10 : 22} z" fill="url(#{gid})" />
  <path d="M27 {top + 1} v5" stroke="#fff" stroke-opacity=".35" stroke-width="1.6" stroke-linecap="round" />
  <rect x="30.2" y={top + (kind === 'hotend' ? 16 : 28)} width="3.6" height="3" rx="1" fill={tone[1]} />
</svg>
