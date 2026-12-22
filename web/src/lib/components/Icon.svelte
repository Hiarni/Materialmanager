<script lang="ts" module>
  // Eigene Strich-Symbole, 24er Raster
  const P: Record<string, string> = {
    sidebar: 'M4 5h16v14H4zM9.5 5v14M6 9h1.5M6 12h1.5',
    columns: 'M4 5h16v14H4zM9.5 5v14M14.5 5v14',
    dots: 'M12 5h.01M12 12h.01M12 19h.01',
    power: 'M12 3.5v8M7.2 6.6a7 7 0 1 0 9.6 0',
    home: 'M4 11.5 12 5l8 6.5V19a1 1 0 0 1-1 1h-4.5v-5h-5v5H5a1 1 0 0 1-1-1z',
    spool: 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18Zm0 5.5a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7Zm0 2.5a1 1 0 1 0 0 2 1 1 0 0 0 0-2ZM12 3v2M21 12h-2M12 21v-2M3 12h2',
    folder: 'M3.5 7.5a2 2 0 0 1 2-2h4l2 2h7a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2z',
    folderPlus: 'M3.5 7.5a2 2 0 0 1 2-2h4l2 2h7a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2zM12 11v5M9.5 13.5h5',
    queue: 'M5 6h14M5 12h14M5 18h9M17.5 16v5M15 18.5h5',
    printer: 'M5 4h14v4H5zM6 8v8M18 8v8M4 16h16v4H4zM10.5 11.5h3v2l-1.5 1.5-1.5-1.5z',
    history: 'M4 12a8 8 0 1 0 2.4-5.7M4 4v4h4M12 8v4.5l3 2',
    settings: 'M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6Zm7.4 3a7.4 7.4 0 0 0-.1-1.2l2-1.6-2-3.4-2.4 1a7.3 7.3 0 0 0-2-1.2L14.5 3h-5l-.4 2.6a7.3 7.3 0 0 0-2 1.2l-2.4-1-2 3.4 2 1.6a7.4 7.4 0 0 0 0 2.4l-2 1.6 2 3.4 2.4-1a7.3 7.3 0 0 0 2 1.2l.4 2.6h5l.4-2.6a7.3 7.3 0 0 0 2-1.2l2.4 1 2-3.4-2-1.6c.1-.4.1-.8.1-1.2Z',
    plus: 'M12 5v14M5 12h14',
    minus: 'M5 12h14',
    search: 'M10.5 4a6.5 6.5 0 1 0 0 13 6.5 6.5 0 0 0 0-13ZM15.5 15.5 20 20',
    grid: 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z',
    list: 'M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01',
    shelf: 'M3 19h18M5 19V9M19 19V9M3 9h18M8 9V5M12 9V6M16 9V4',
    close: 'M6 6l12 12M18 6 6 18',
    more: 'M5 12h.01M12 12h.01M19 12h.01',
    trash: 'M4 7h16M9 7V4.5h6V7M6.5 7l1 13h9l1-13M10 11v5.5M14 11v5.5',
    edit: 'M4 20h4L19 9l-4-4L4 16zM13.5 6.5l4 4',
    copy: 'M8 8h11v12H8zM5 16V4h11',
    archive: 'M3.5 5h17v4h-17zM5 9v10h14V9M10 13h4',
    play: 'M7 5v14l12-7z',
    video: 'M4 7h11v10H4zM15 10.5 20 7.5v9l-5-3',
    rec: 'M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10Z',
    send: 'M20 4 3.5 11l6.5 2.5L12.5 20zM10 13.5 20 4',
    phone: 'M8 3h8a1 1 0 0 1 1 1v16a1 1 0 0 1-1 1H8a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1ZM11 18h2',
    image: 'M4 5h16v14H4zM4 16l5-5 4 4 2.5-2.5L20 17M15.5 8.5h.01',
    pause: 'M7 5h3.5v14H7zM13.5 5H17v14h-3.5z',
    stop: 'M6 6h12v12H6z',
    light: 'M9 18h6M10 21h4M12 3a6 6 0 0 0-3.6 10.8c.6.5 1.1 1.3 1.1 2.2h5c0-.9.5-1.7 1.1-2.2A6 6 0 0 0 12 3Z',
    temp: 'M10 13.5V5a2 2 0 1 1 4 0v8.5a4 4 0 1 1-4 0ZM12 9v7',
    drop: 'M12 3.5s6 6.4 6 10.5a6 6 0 0 1-12 0c0-4.1 6-10.5 6-10.5Z',
    scale: 'M5 20h14l-1.5-11h-11zM9 9a3 3 0 0 1 6 0M12 13v3',
    tag: 'M3.5 12.5V4h8.5l8.5 8.5-8 8zM8 8h.01',
    star: 'M12 4l2.4 5 5.4.7-4 3.8 1 5.4-4.8-2.7-4.8 2.7 1-5.4-4-3.8 5.4-.7z',
    external: 'M14 4h6v6M20 4l-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5',
    eye: 'M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12ZM12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6Z',
    cube: 'M12 3 20 7.5v9L12 21l-8-4.5v-9zM12 12l8-4.5M12 12v9M12 12 4 7.5',
    upload: 'M12 16V4M7 9l5-5 5 5M5 20h14',
    download: 'M12 4v12M7 11l5 5 5-5M5 20h14',
    refresh: 'M20 11a8 8 0 0 0-14.6-4.5L4 8M4 4v4h4M4 13a8 8 0 0 0 14.6 4.5L20 16M20 20v-4h-4',
    check: 'M5 12.5 10 17.5 19 7',
    alert: 'M12 4 21.5 20h-19zM12 10v4.5M12 17.5h.01',
    info: 'M12 3.5a8.5 8.5 0 1 0 0 17 8.5 8.5 0 0 0 0-17ZM12 11v5.5M12 7.8h.01',
    right: 'M9 5l7 7-7 7',
    left: 'M15 5l-7 7 7 7',
    down: 'M5 9l7 7 7-7',
    up: 'M5 15l7-7 7 7',
    grip: 'M9 6h.01M15 6h.01M9 12h.01M15 12h.01M9 18h.01M15 18h.01',
    file: 'M6 3h8l5 5v13H6zM14 3v5h5',
    camera: 'M4 7.5h3.5L9 5h6l1.5 2.5H20V19H4zM12 9.5a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7Z',
    layers: 'M12 4 21 9l-9 5-9-5zM3 13.5l9 5 9-5',
    clock: 'M12 3.5a8.5 8.5 0 1 0 0 17 8.5 8.5 0 0 0 0-17ZM12 7.5V12l3 2',
    wifi: 'M3 9a13 13 0 0 1 18 0M6 12.5a8.5 8.5 0 0 1 12 0M9 16a4 4 0 0 1 6 0M12 19.5h.01',
    link: 'M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1',
    unlink: 'M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7M4 4l16 16',
    filter: 'M4 5h16l-6 7.5V19l-4 1.5v-8z',
    sort: 'M7 4v16M3.5 16.5 7 20l3.5-3.5M17 20V4M13.5 7.5 17 4l3.5 3.5',
    qr: 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h2v2h-2zM18 14h2v2h-2zM14 18h2v2h-2zM18 18h2v2h-2zM16 16h2v2h-2z',
    box: 'M4 8 12 4l8 4v8l-8 4-8-4zM4 8l8 4 8-4M12 12v8',
    flame: 'M12 21a6 6 0 0 0 6-6c0-4-3-5.5-3-9.5-2 1-4.5 3.5-4.5 6.5-1-1-1.5-2-1.5-3C7 10.5 6 12.5 6 15a6 6 0 0 0 6 6Z',
    fan: 'M12 10.5a1.5 1.5 0 1 0 0 3 1.5 1.5 0 0 0 0-3ZM12 10.5C12 6 13 3.5 15.5 4S16 9 12 10.5ZM13.5 12c4.5 0 7 1 6.5 3.5S15 15 13.5 12ZM12 13.5c0 4.5-1 7-3.5 6.5S8 15 12 13.5ZM10.5 12c-4.5 0-7-1-6.5-3.5S9 9 10.5 12Z',
    nozzle: 'M8 3h8v5H8zM9.5 8h5l-1 6h-3zM11 14h2l-.3 3h-1.4zM12 19v2',
    bed: 'M3 15h18M5 15v4M19 15v4M7 11c1-1.5 2-1.5 3 0s2 1.5 3 0 2-1.5 3 0',
    sliders: 'M5 4v6M5 14v6M12 4v10M12 18v2M19 4v2M19 10v10M3 12h4M10 16h4M17 8h4',
    print: 'M12 4v10M8 10l4 4 4-4M5 17h14v3H5z',
    inbox: 'M4 13.5 6.5 5h11l2.5 8.5V19H4zM4 13.5h5l1 2h4l1-2h5',
    bolt: 'M13 3 5 13.5h6L10 21l8-10.5h-6z',
    weight: 'M7 8h10l2 12H5zM12 8V5.5M9.5 5.5h5',
    chart: 'M4 20h16M7 16v-4M11 16V8M15 16v-6M19 16V5',
    cart: 'M3 4h2.2l2.1 10.2a1.5 1.5 0 0 0 1.5 1.2h8.4a1.5 1.5 0 0 0 1.5-1.1L20.5 8H6.1M9.5 20a1 1 0 1 0 0-.01M17 20a1 1 0 1 0 0-.01',
    euro: 'M17 6.5a6.5 6.5 0 1 0 0 11M4 10.5h9M4 13.5h9',
    calendar: 'M4 6h16v14H4zM4 10h16M8 3.5v4M16 3.5v4',
    pin: 'M12 21s-6.5-6-6.5-11a6.5 6.5 0 0 1 13 0c0 5-6.5 11-6.5 11Zm0-13.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5Z',
    hash: 'M9 4 7 20M17 4l-2 16M4 9h16M4 15h16',
  }
</script>

<script lang="ts">
  interface Props {
    name: string
    size?: number
    stroke?: number
    fill?: boolean
    class?: string
  }
  let { name, size = 18, stroke = 1.7, fill = false, class: cls = '' }: Props = $props()
</script>

<svg
  class="icon {cls}"
  width={size}
  height={size}
  viewBox="0 0 24 24"
  fill={fill ? 'currentColor' : 'none'}
  stroke="currentColor"
  stroke-width={stroke}
  stroke-linecap="round"
  stroke-linejoin="round"
  aria-hidden="true"
>
  <path d={P[name] ?? P.info} />
</svg>

<style>
  .icon {
    flex: none;
    display: block;
  }
</style>
