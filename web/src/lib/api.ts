// Verbindung zur Windows-App (WebView2). Ohne WebView2 (Entwicklung im Browser) greift eine Attrappe.

import { t } from './i18n.svelte'

type Handler = (data: any) => void

// ?mock=1 nimmt auch in der App die Beispieldaten (nur für Screenshots der Vorschau)
const webview: any = new URLSearchParams(location.search).has('mock') ? null : (window as any).chrome?.webview
export const inApp = !!webview

// Je Seitenaufbau eigene Nummern: eine späte Antwort von vor dem Neuladen beantwortete sonst einen neuen Aufruf
const run = Math.random().toString(36).slice(2, 10)
let seq = 0
const pending = new Map<string, { resolve: (v: any) => void; reject: (e: Error) => void }>()
const listeners = new Map<string, Set<Handler>>()

function dispatch(ev: string, data: any) {
  listeners.get(ev)?.forEach((h) => {
    try {
      h(data)
    } catch (e) {
      console.error(e)
    }
  })
}

if (webview) {
  webview.addEventListener('message', (e: MessageEvent) => {
    const m = e.data
    if (m && m.id && pending.has(m.id)) {
      const p = pending.get(m.id)!
      pending.delete(m.id)
      if (m.ok) p.resolve(m.result)
      else p.reject(new Error(m.error || t('Unbekannter Fehler')))
    } else if (m && m.event) {
      dispatch(m.event, m.data)
    }
  })
}

let mock: ((method: string, params: any) => Promise<any>) | null = null
async function mockCall(method: string, params: any) {
  if (!mock) {
    const mod = await import('./mock')
    // Gleichzeitige erste Aufrufe: nur eine Attrappe, jede hätte sonst eigene Nummern
    mock ??= mod.createMock(dispatch)
  }
  return mock(method, params)
}

export function call<T = any>(method: string, params: any = {}): Promise<T> {
  if (!webview) return mockCall(method, params)
  const id = `${run}:${++seq}`
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve, reject })
    webview.postMessage({ id, method, params })
  })
}

/** Dateien aus einem Drop an die App geben (WebView2 liefert dort die echten Pfade). */
export function callWithFiles<T = any>(method: string, params: any, files: File[]): Promise<T> {
  if (!webview) return mockCall(method, { ...params, files: files.map((f) => f.name) })
  const id = `${run}:${++seq}`
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve, reject })
    webview.postMessageWithAdditionalObjects({ id, method, params }, files)
  })
}

export function on(ev: string, h: Handler): () => void {
  if (!listeners.has(ev)) listeners.set(ev, new Set())
  listeners.get(ev)!.add(h)
  return () => listeners.get(ev)?.delete(h)
}

/**
 * Adresse für Fotos und Videos, die die App ausliefert (photo/…, video?…).
 * In der Browser-Vorschau gibt es diese Dateien nicht: dort ein gezeichnetes Kamerabild.
 */
export function mediaUrl(path: string): string {
  if (webview) return 'https://app.local/' + path
  const hue = [...path].reduce((a, c) => a + c.charCodeAt(0), 0) % 360
  const first = path.includes('-first')
  const part = first
    ? `<rect x="250" y="250" width="140" height="70" rx="6" fill="hsl(${hue} 70% 55%)" opacity=".85"/>`
    : `<path d="M250 330 L270 190 Q320 150 370 190 L390 330 Z" fill="hsl(${hue} 70% 55%)"/>`
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 640 360"><defs><radialGradient id="g" cx=".5" cy=".3" r=".9"><stop offset="0" stop-color="#4a4f57"/><stop offset="1" stop-color="#111316"/></radialGradient></defs><rect width="640" height="360" fill="url(#g)"/><path d="M60 360 L170 250 L470 250 L580 360 Z" fill="#2b2f35"/><path d="M60 360 L170 250 L470 250 L580 360" stroke="#6b717a" stroke-width="2" fill="none"/>${part}<rect x="300" y="0" width="40" height="70" fill="#1a1c20"/><rect x="292" y="62" width="56" height="34" rx="4" fill="#2a2d33"/></svg>`
  return 'data:image/svg+xml,' + encodeURIComponent(svg)
}
