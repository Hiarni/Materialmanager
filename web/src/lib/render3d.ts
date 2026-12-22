// 3D-Hilfen: Laden von STL/OBJ/3MF (als STL von der App geliefert) und Vorschaubilder rendern
import * as THREE from 'three'
import { STLLoader } from 'three/examples/jsm/loaders/STLLoader.js'
import { OBJLoader } from 'three/examples/jsm/loaders/OBJLoader.js'
import { mergeVertices } from 'three/examples/jsm/utils/BufferGeometryUtils.js'
import { t } from './i18n.svelte'

export function modelUrl(path: string) {
  return `https://app.local/model?p=${encodeURIComponent(path)}`
}

export async function loadGeometry(path: string): Promise<THREE.BufferGeometry> {
  const res = await fetch(modelUrl(path))
  if (!res.ok) throw new Error(t('Das Modell konnte nicht geladen werden.'))
  const buf = await res.arrayBuffer()
  let geo: THREE.BufferGeometry
  if (/\.obj$/i.test(path)) {
    const text = new TextDecoder().decode(buf)
    const group = new OBJLoader().parse(text)
    const geos: THREE.BufferGeometry[] = []
    group.traverse((o) => {
      if ((o as THREE.Mesh).isMesh) {
        const g = ((o as THREE.Mesh).geometry as THREE.BufferGeometry).clone()
        g.applyMatrix4(o.matrixWorld)
        geos.push(g.index ? g.toNonIndexed() : g)
      }
    })
    geo = mergeAll(geos)
  } else {
    geo = new STLLoader().parse(buf)
  }
  if (!geo.attributes.position || geo.attributes.position.count === 0) throw new Error(t('Das Modell enthält keine Dreiecke.'))
  // 3D-Druck: Z zeigt nach oben
  geo.rotateX(-Math.PI / 2)
  if (geo.attributes.position.count < 3_000_000) {
    geo.deleteAttribute('normal')
    geo = mergeVertices(geo, 1e-4)
  }
  geo.computeVertexNormals()
  geo.computeBoundingBox()
  const box = geo.boundingBox!
  const c = new THREE.Vector3()
  box.getCenter(c)
  geo.translate(-c.x, -box.min.y, -c.z)
  geo.computeBoundingBox()
  geo.computeBoundingSphere()
  return geo
}

function mergeAll(geos: THREE.BufferGeometry[]): THREE.BufferGeometry {
  let count = 0
  for (const g of geos) count += g.attributes.position.count
  const pos = new Float32Array(count * 3)
  let o = 0
  for (const g of geos) {
    pos.set(g.attributes.position.array as Float32Array, o)
    o += g.attributes.position.count * 3
  }
  const out = new THREE.BufferGeometry()
  out.setAttribute('position', new THREE.BufferAttribute(pos, 3))
  return out
}

export function size(geo: THREE.BufferGeometry) {
  const b = geo.boundingBox!
  return { x: b.max.x - b.min.x, y: b.max.z - b.min.z, z: b.max.y - b.min.y }
}

export function buildScene(geo: THREE.BufferGeometry, color: string) {
  const scene = new THREE.Scene()
  const mat = new THREE.MeshStandardMaterial({ color: new THREE.Color(color), roughness: 0.55, metalness: 0.05 })
  const mesh = new THREE.Mesh(geo, mat)
  scene.add(mesh)
  scene.add(new THREE.HemisphereLight(0xffffff, 0x404858, 1.6))
  const key = new THREE.DirectionalLight(0xffffff, 1.6)
  key.position.set(1, 1.6, 1.2)
  scene.add(key)
  const rim = new THREE.DirectionalLight(0xffffff, 0.6)
  rim.position.set(-1.2, 0.6, -1)
  scene.add(rim)
  return { scene, mesh, mat }
}

export function frameCamera(camera: THREE.PerspectiveCamera, geo: THREE.BufferGeometry) {
  const r = geo.boundingSphere!.radius
  const b = geo.boundingBox!
  const cy = (b.max.y + b.min.y) / 2
  const dist = r / Math.sin((camera.fov * Math.PI) / 360) * 1.05
  camera.position.set(dist * 0.62, cy + dist * 0.5, dist * 0.62)
  camera.near = dist / 100
  camera.far = dist * 10
  camera.lookAt(0, cy, 0)
  camera.updateProjectionMatrix()
  return new THREE.Vector3(0, cy, 0)
}

// ------------------------------------------------------------ Vorschaubilder im Hintergrund

let renderer: THREE.WebGLRenderer | null = null
let busy: Promise<void> = Promise.resolve()

export function renderThumb(path: string, color = '#B9C2CE', px = 360): Promise<string> {
  const job = busy.then(async () => {
    const geo = await loadGeometry(path)
    if (!renderer) {
      renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true })
      renderer.setPixelRatio(1)
    }
    renderer.setSize(px, px, false)
    const { scene, mat } = buildScene(geo, color)
    const cam = new THREE.PerspectiveCamera(30, 1, 0.1, 1000)
    frameCamera(cam, geo)
    renderer.setClearColor(0x000000, 0)
    renderer.render(scene, cam)
    const url = renderer.domElement.toDataURL('image/png')
    geo.dispose()
    mat.dispose()
    return url
  })
  busy = job.then(() => {}, () => {})
  return job
}
