// Verbindung zur Windows-App (WebView2). Ohne WebView2 (Entwicklung im Browser) greift eine Attrappe.

type Handler = (data: any) => void

// ?mock=1 nimmt auch in der App die Beispieldaten (nur für Screenshots der Vorschau)
const webview: any = new URLSearchParams(location.search).has('mock') ? null : (window as any).chrome?.webview
export const inApp = !!webview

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
      else p.reject(new Error(m.error || 'Unbekannter Fehler'))
    } else if (m && m.event) {
      dispatch(m.event, m.data)
    }
  })
}

let mock: ((method: string, params: any) => Promise<any>) | null = null
async function mockCall(method: string, params: any) {
  if (!mock) {
    const mod = await import('./mock')
    mock = mod.createMock(dispatch)
  }
  return mock(method, params)
}

export function call<T = any>(method: string, params: any = {}): Promise<T> {
  if (!webview) return mockCall(method, params)
  const id = String(++seq)
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve, reject })
    webview.postMessage({ id, method, params })
  })
}

/** Dateien aus einem Drop an die App geben (WebView2 liefert dort die echten Pfade). */
export function callWithFiles<T = any>(method: string, params: any, files: File[]): Promise<T> {
  if (!webview) return mockCall(method, { ...params, files: files.map((f) => f.name) })
  const id = String(++seq)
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
