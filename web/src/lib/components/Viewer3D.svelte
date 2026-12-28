<script lang="ts">
  import { onDestroy } from 'svelte'
  import * as THREE from 'three'
  import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js'
  import { loadGeometry, buildScene, frameCamera, size } from '../render3d'
  import { num } from '../util'
  import { t } from '../i18n.svelte'

  let { path, color = '#C9D1DC' }: { path: string; color?: string } = $props()

  let host: HTMLDivElement
  let phase = $state<'loading' | 'ready' | 'error'>('loading')
  let message = $state('')
  let dims = $state<{ x: number; y: number; z: number } | null>(null)
  let wire = $state(false)
  let cleanup: (() => void) | null = null
  // Reaktiv, damit „Gitternetz“ und Farbwechsel das Modell erreichen (sonst lief der Effekt nur einmal mit null)
  let mat = $state.raw<THREE.MeshStandardMaterial | null>(null)

  $effect(() => {
    const p = path
    phase = 'loading'
    cleanup?.()
    let alive = true
    loadGeometry(p)
      .then((geo) => {
        if (!alive) return geo.dispose()
        dims = size(geo)
        const w = host.clientWidth || 400
        const h = host.clientHeight || 300
        const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true })
        renderer.setPixelRatio(window.devicePixelRatio)
        renderer.setSize(w, h)
        host.appendChild(renderer.domElement)
        const built = buildScene(geo, color)
        mat = built.mat
        const grid = new THREE.GridHelper(Math.max(dims.x, dims.z, 50) * 2, 20, 0x5d6675, 0x2e3643)
        ;(grid.material as THREE.Material).transparent = true
        ;(grid.material as THREE.Material).opacity = 0.5
        built.scene.add(grid)
        const cam = new THREE.PerspectiveCamera(35, w / h, 0.1, 5000)
        const target = frameCamera(cam, geo)
        const controls = new OrbitControls(cam, renderer.domElement)
        controls.target.copy(target)
        controls.enableDamping = true
        controls.autoRotate = true
        controls.autoRotateSpeed = 1.2
        controls.addEventListener('start', () => (controls.autoRotate = false))
        let raf = 0
        const loop = () => {
          controls.update()
          renderer.render(built.scene, cam)
          raf = requestAnimationFrame(loop)
        }
        loop()
        const ro = new ResizeObserver(() => {
          const W = host.clientWidth, H = host.clientHeight
          if (!W || !H) return
          renderer.setSize(W, H)
          cam.aspect = W / H
          cam.updateProjectionMatrix()
        })
        ro.observe(host)
        phase = 'ready'
        cleanup = () => {
          cancelAnimationFrame(raf)
          ro.disconnect()
          controls.dispose()
          geo.dispose()
          built.mat.dispose()
          renderer.dispose()
          renderer.domElement.remove()
          mat = null
        }
      })
      .catch((e) => {
        phase = 'error'
        message = e?.message ?? String(e)
      })
    return () => {
      alive = false
    }
  })

  $effect(() => {
    if (mat) {
      mat.color.set(color)
      mat.wireframe = wire
    }
  })

  onDestroy(() => cleanup?.())
</script>

<div class="viewer" bind:this={host}>
  {#if phase === 'loading'}<div class="msg muted small">{t('Modell wird geladen …')}</div>{/if}
  {#if phase === 'error'}<div class="msg muted small">{message}</div>{/if}
  {#if phase === 'ready' && dims}
    <div class="dims num small">{num(dims.x, 1)} × {num(dims.y, 1)} × {num(dims.z, 1)} mm</div>
    <button class="wire small" class:on={wire} onclick={() => (wire = !wire)}>{t('Gitternetz')}</button>
  {/if}
</div>

<style>
  .viewer {
    position: relative;
    width: 100%;
    height: 100%;
    min-height: 220px;
    border-radius: var(--r-md);
    background: radial-gradient(circle at 50% 35%, var(--raised), var(--bg-2));
    overflow: hidden;
  }
  .viewer :global(canvas) {
    display: block;
    cursor: grab;
  }
  .msg {
    position: absolute;
    inset: 0;
    display: grid;
    place-items: center;
    text-align: center;
    padding: 20px;
  }
  .dims {
    position: absolute;
    left: 10px;
    bottom: 8px;
    color: var(--muted);
    pointer-events: none;
  }
  .wire {
    position: absolute;
    right: 8px;
    bottom: 6px;
    border: 1px solid var(--line-2);
    background: var(--panel);
    border-radius: 6px;
    padding: 2px 8px;
    color: var(--muted);
    cursor: pointer;
  }
  .wire.on {
    color: var(--accent-text);
    border-color: var(--accent);
  }
</style>
