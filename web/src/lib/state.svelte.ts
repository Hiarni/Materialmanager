import { call, on, inApp } from './api'
import { dryState, lowLimit, today } from './util'
import { forecasts, sortKey } from './insights'
import { setLang, t } from './i18n.svelte'
import type { BrandInfo, PrintJob, AppInfo, AppState, EmptySpool, Nozzle, ShoppingItem, PrinterStatus, RootInfo, Settings, Spool, UpdateInfo } from './types'

export type Page = 'home' | 'spools' | 'shopping' | 'emptyspools' | 'files' | 'queue' | 'downloads' | 'printers' | 'nozzles' | 'history' | 'settings'

/** Seiten, die unter einem Eintrag der Seitenleiste als Reiter liegen. */
export const PRINT_PAGES: Page[] = ['files', 'queue', 'downloads']
export const SPOOL_PAGES: Page[] = ['spools', 'shopping']

export interface Toast {
  id: number
  kind: 'ok' | 'info' | 'warn' | 'bad'
  text: string
  action?: { label: string; run: () => void }
}

interface ConfirmReq {
  title: string
  text: string
  ok: string
  danger?: boolean
  resolve: (v: boolean) => void
}

interface PromptReq {
  title: string
  label: string
  value: string
  ok: string
  select?: [number, number]
  /** Leeres Feld ist eine gültige Antwort („leer lassen entfernt …“). */
  allowEmpty?: boolean
  resolve: (v: string | null) => void
}

const emptyState: AppState = {
  settings: {
    kMode: 'select', kLearn: true, coolNotify: true, coolTemp: 30, coolLightOff: false, taskbarProgress: true,
    planGapMin: 10, planWarnQuiet: true, showFileCost: true, forecastDays: 90, forecastWarnDays: 21, forecastToCart: true,
    webEnabled: false, webPort: 8787, webPin: '', webControl: true, webCamera: true, labelPhone: true, webLanOnly: true, language: 'de',
    theme: 'dark', accent: '#F2A33A', density: 'comfortable', currency: 'EUR', lowStockGrams: 200,
    defaultNetWeight: 1000, defaultSpoolWeight: 250, brandSpoolWeights: {}, locations: [], libraries: [],
    queueFolder: '', downloadsFolder: '', notifyDownloads: true, archiveFolder: '', archiveByMonth: true, queueMode: 'move', queueOrder: [], backupFolderError: '', usageBooking: 'ask',
    useRfidRemain: false, autoCreateRfidSpools: false, archiveAfterPrint: false, confirmDelete: true, slicerPath: '',
    ffmpegPath: '', ffmpegMode: 'auto', fileView: 'grid', spoolView: 'shelf', thumbSize: 180, spoolBrowse: 'brands', spoolCardSize: 184, nozzleView: 'cards', uiZoom: 1, rowHeight: 'normal', tables: {},
    printBedLeveling: true, printFlowCali: true,
    printVibrationCali: true, printTimelapse: false, windowBounds: null, windowMaximized: false, onboarded: false,
    sidebarCollapsed: false, trayIcon: true, minimizeToTray: false, closeToTray: false, autostart: false, startMinimized: true, notifyPrintDone: true, notifyPrintError: true, notifyLowStock: true, notifyUpdate: true, updateMode: 'notify', updateCheckedAt: null, notifyMaintenance: true, quietHours: false, quietFrom: '22:00', quietTo: '07:00', dryReminder: true, dryDaysLow: 90, dryDaysMid: 30, dryDaysHigh: 7, energyPrice: 0, printWatts: 150, scannerInput: true,
    nozzleCheck: 'warn', pushDiscord: '', pushNtfy: '', pushTelegramToken: '', pushTelegramChat: '', pushEvents: ['done', 'failed', 'almost', 'firstlayer', 'low', 'maint'], pushPhoto: true, pushQuiet: true,
    almostDoneMinutes: 10, notifyAlmostDone: false, jobPhoto: true, firstLayerPhoto: false, photoKeepDays: 365, fetchTimelapse: true, timelapseFolder: '', deleteTimelapseOnPrinter: false,
    recordVideo: false, recordFolder: '', recordKeepDays: 30, recordMaxGb: 20, recordTailSec: 15, hmsOnline: true, hmsCheckedAt: null, queueInsert: 'bottom', requeueTop: true, duplicateCheck: true, backupFolder: '', backupKeepDays: 14,
  },
  spools: [], usage: [], jobs: [], printers: [], slotLinks: [], brands: [], nozzles: [], shopping: [], emptySpools: [],
}

class AppStore {
  ready = $state(false)
  page = $state<Page>('home')
  data = $state<AppState>(emptyState)
  info = $state<AppInfo | null>(null)
  update = $state<UpdateInfo | null>(null)
  printers = $state<Record<string, PrinterStatus>>({})
  roots = $state<RootInfo[]>([])
  filesVersion = $state(0)
  changedDirs = $state<string[]>([])
  toasts = $state<Toast[]>([])
  confirmReq = $state<ConfirmReq | null>(null)
  promptReq = $state<PromptReq | null>(null)

  // Dialoge
  /** `tray`: Fach, aus dem heraus die Spule angelegt wird; sie wird ihm nach dem Speichern zugeordnet. */
  spoolEditor = $state<{ spool: Spool; isNew: boolean; count: number; tray?: { printerId: string; slot: string } } | null>(null)
  spoolDrawer = $state<string | null>(null)
  printDialog = $state<{ path: string; printerId?: string } | null>(null)
  bookDialog = $state<{ jobId?: string; path?: string } | null>(null)
  weighDialog = $state<string | null>(null)
  stocktakeOpen = $state(false)
  dryDialog = $state<string | null>(null)
  labelSpools = $state<string[] | null>(null)
  fileDrawer = $state<string | null>(null)
  /** Abschnitt der Einstellungen, zu dem beim Öffnen gesprungen wird (Befehlssuche). */
  settingsJump = $state<string | null>(null)
  palette = $state(false)
  filesPath = $state<string | null>(null)
  spoolFilter = $state<{ material?: string; location?: string; low?: boolean } | null>(null)
  printerTab = $state<string | null>(null)
  /** Zuletzt offener Reiter unter „Druckdateien“ und „Drucker“. */
  lastPrints = $state<Page>('files')
  lastSpools = $state<Page>('spools')
  shoppingEditor = $state<{ item: ShoppingItem; isNew: boolean } | null>(null)
  filesColl: { kind: 'project' | 'tag'; name: string } | null = null
  /** Reiter „Leere Refill-Spulen“ im Bestand öffnen (Einkaufsliste, Suche). */
  showEmpties = $state(false)
  brandDialog = $state<{ brand: BrandInfo | null; name?: string; onsaved?: (name: string) => void } | null>(null)
  emptyEditor = $state<{ item: EmptySpool; isNew: boolean } | null>(null)
  /** Spulen: geöffnete Marke und Sorte (Schlüssel „Material|Variante“). */
  spoolBrand = $state<string | null>(null)
  spoolSort = $state<string | null>(null)
  nozzleEditor = $state<{ nozzle: Nozzle; isNew: boolean; count: number } | null>(null)
  newDownloads = $state(0)

  settings = $derived(this.data.settings)
  spoolsById = $derived(new Map(this.data.spools.map((s) => [s.id, s])))
  activeSpools = $derived(this.data.spools.filter((s) => s.status === 'active'))
  lowStock = $derived(this.activeSpools.filter((s) => s.remaining < lowLimit(s, this.data.settings)))
  /** Nachkauf-Prognose je Sorte (Marke, Material, Variante, Farbe). */
  forecast = $derived(forecasts(this.data.spools, this.data.usage, this.data.settings.forecastDays))
  /** Sorten, die nach dem bisherigen Verbrauch bald leer sind, aber noch nicht unter der Warngrenze liegen. */
  soonEmpty = $derived(
    [...this.forecast.values()]
      .filter((f) => f.days != null && f.days <= this.data.settings.forecastWarnDays)
      .filter((f) => !f.spools.some((s) => this.lowStock.includes(s)))
      .sort((a, b) => (a.days ?? 0) - (b.days ?? 0)),
  )
  forecastOf(s: Spool) {
    return this.forecast.get(sortKey(s)) ?? null
  }
  /** Projekt je Dateipfad (klein geschrieben). */
  projects = $derived(new Map((this.data.fileProjects ?? []).map((x) => [x.path.toLowerCase(), x.project])))
  dryDue = $derived(this.data.settings.dryReminder ? this.activeSpools.filter((s) => dryState(s, this.data.settings)?.due) : [])
  maintDue = $derived((this.data.maintenance ?? []).filter((m) => m.due))
  totalGrams = $derived(this.activeSpools.reduce((a, s) => a + s.remaining, 0))
  printerList = $derived(this.data.printers.map((p) => this.printers[p.id]).filter(Boolean) as PrinterStatus[])
  pendingReviews = $derived(this.data.jobs.filter(waitsForBooking))

  /** Fach eines Druckers, in dem eine Spule steckt. */
  slotOf(spoolId: string): { printer: string; slot: string } | null {
    const l = this.data.slotLinks.find((x) => x.spoolId === spoolId)
    if (!l) return null
    const p = this.data.printers.find((x) => x.id === l.printerId)
    return { printer: p?.name ?? '', slot: slotName(l.slot) }
  }

  async init() {
    // Nur in der Browser-Vorschau: ?page=spools öffnet eine Seite direkt (für Screenshots)
    if (!inApp) {
      const q = new URLSearchParams(location.search)
      const p = q.get('page') as Page | null
      if (p) this.go(p)
      if (q.get('brand')) this.spoolBrand = q.get('brand')
      if (q.get('sort')) this.spoolSort = q.get('sort')
    }
    on('store.changed', () => this.reload())
    on('files.changed', (dirs: string[]) => {
      this.changedDirs = dirs
      this.filesVersion++
      this.loadRoots()
    })
    on('printer.status', (st: PrinterStatus) => {
      this.printers[st.id] = st
    })
    on('toast', (m: { kind: Toast['kind']; text: string }) => this.toast(m.text, m.kind === ('error' as any) ? 'bad' : m.kind))
    on('update.changed', (u: UpdateInfo) => (this.update = u))
    on('app.navigate', (p: Page) => this.go(p))
    on('downloads.added', (d: { name: string }) => {
      if (this.page !== 'downloads') this.newDownloads++
      // Die Zahl am Reiter kommt immer, die Meldung nur, wenn sie in den Einstellungen an ist
      if (this.data.settings.notifyDownloads)
        this.toast(t('Neue Druckdatei: {name}', { name: d.name }), 'info', this.page === 'downloads' ? undefined : { label: t('Ansehen'), run: () => this.go('downloads') })
    })
    on('job.review', async (d: { id: string; settled?: boolean; ask?: boolean }) => {
      // Erst den Stand nach dem Druckende holen (Ergebnis, nur der gedruckte Anteil): das Fenster merkt sich ihn beim Öffnen
      await this.reload().catch(() => {})
      // Schon offen mit den vorläufigen Mengen, inzwischen kam die gedruckte Datei: mit den richtigen neu aufbauen
      const j = this.data.jobs.find((x) => x.id === d.id)
      const open = this.bookDialog?.jobId === d.id
      // Der Drucker hat das Ende selbst geklärt: ein offenes Fenster neu aufbauen, von sich aus keins öffnen (außer es war schon gebucht)
      if (d.settled && this.data.settings.usageBooking === 'off') {
        if (open) this.bookDialog = null
      } else if (this.bookDialog ? open && (j?.fileFetched || d.settled) && !j?.booked : !d.settled || d.ask) this.bookDialog = { jobId: d.id }
    })
    on('job.started', (d: { name: string; printer: string }) => this.toast(t('{printer} druckt jetzt „{name}“', { printer: d.printer, name: d.name }), 'info'))
    on('job.ended', (d: { name: string; result: string; printer: string; open?: boolean }) => {
      // Ende nicht gesehen: dazu öffnet sich die Nachfrage
      if (d.open) return
      const text = d.result === 'finished' ? t('„{name}“ ist fertig', { name: d.name }) : d.result === 'failed' ? t('„{name}“ ist fehlgeschlagen', { name: d.name }) : t('„{name}“ wurde abgebrochen', { name: d.name })
      // Die Meldung von Windows kommt vom Programm selbst (Symbol im Infobereich)
      this.toast(text, d.result === 'finished' ? 'ok' : 'warn')
    })

    const [state, info, printers] = await Promise.all([
      call<AppState>('state.get'),
      call<AppInfo>('app.info'),
      call<PrinterStatus[]>('printers.status'),
    ])
    this.data = state
    setLang(state.settings.language)
    this.info = info
    for (const p of printers) this.printers[p.id] = p
    await this.loadRoots()
    call<UpdateInfo>('update.status').then((u) => (this.update = u)).catch(() => {})
    this.ready = true
  }

  private reloadSeq = 0
  private appliedSeq = 0
  private saveChain: Promise<unknown> = Promise.resolve()
  private pendingSaves = 0
  private settingsRev = 0

  async reload() {
    // Keine Antwort übernehmen, die älter ist als eine schon übernommene: sie setzte sonst Einstellungen zurück.
    // Eine ältere, die zuerst ankommt, gilt (wer auf reload() wartet, hat danach jedenfalls den Stand von jetzt).
    const my = ++this.reloadSeq
    const rev = this.settingsRev
    const d = await call<AppState>('state.get')
    if (my <= this.appliedSeq) return
    this.appliedSeq = my
    this.apply(d, rev)
  }

  private settingsStale = false

  private apply(d: AppState, rev = this.settingsRev) {
    // Inzwischen etwas umgestellt oder noch nicht gespeichert: die eigenen Einstellungen behalten
    // und nach dem Speichern einmal nachladen (Werte, die nur das Programm setzt, z. B. Fehler des Sicherungsordners)
    if (this.pendingSaves > 0 || rev !== this.settingsRev) {
      this.data = { ...d, settings: this.data.settings }
      this.settingsStale = true
    } else this.data = d
  }

  async loadRoots() {
    try {
      this.roots = await call<RootInfo[]>('files.roots')
    } catch {}
  }

  async saveSettings(patch: Partial<Settings>) {
    const next = { ...$state.snapshot(this.data.settings), ...patch } as Settings
    const langChanged = patch.language != null && patch.language !== this.data.settings.language
    this.data.settings = next
    this.settingsRev++
    this.pendingSaves++
    // Nacheinander speichern: im Hintergrund parallel könnte der ältere Stand zuletzt geschrieben werden
    // Mit den geänderten Feldern: was das Programm selbst ergänzt (Lagerorte, Leergewichte), überschreibt sonst ein älterer Stand
    const run = this.saveChain.then(() => call('settings.save', { ...next, changed: Object.keys(patch) }))
    this.saveChain = run.catch(() => {})
    try {
      await run
    } catch (e) {
      // Abgelehnt: den gespeicherten Stand zurückholen, sonst schickte jedes weitere Speichern denselben falschen Stand
      this.settingsStale = true
      throw e
    } finally {
      this.pendingSaves--
      if (this.pendingSaves === 0 && this.settingsStale) {
        this.settingsStale = false
        this.reload().catch(() => {})
      }
    }
    // Neue Sprache: einmal neu laden, damit auch fest gebaute Listen und Menüs umschalten
    if (langChanged) {
      setLang(next.language)
      location.reload()
    }
  }

  toast(text: string, kind: Toast['kind'] = 'info', action?: Toast['action']) {
    const id = Date.now() + Math.random()
    this.toasts.push({ id, kind, text, action })
    setTimeout(() => this.dismiss(id), kind === 'bad' ? 8000 : action ? 7000 : 4200)
  }

  dismiss(id: number) {
    this.toasts = this.toasts.filter((x) => x.id !== id)
  }

  error(e: unknown) {
    this.toast(e instanceof Error ? e.message : String(e), 'bad')
  }

  /** Ruft eine Funktion der App auf und zeigt Fehler als Meldung. */
  async run<T>(method: string, params: any = {}, okText?: string): Promise<T | undefined> {
    try {
      const r = await call<T>(method, params)
      if (okText) this.toast(okText, 'ok')
      return r
    } catch (e) {
      this.error(e)
      return undefined
    }
  }

  confirm(title: string, text: string, ok = t('OK'), danger = false): Promise<boolean> {
    return new Promise((resolve) => {
      this.confirmReq = { title, text, ok, danger, resolve }
    })
  }

  prompt(title: string, label: string, value = '', ok = t('Speichern'), select?: [number, number], allowEmpty = false): Promise<string | null> {
    return new Promise((resolve) => {
      this.promptReq = { title, label, value, ok, select, allowEmpty, resolve }
    })
  }

  go(page: Page) {
    // Die leeren Spulen sind ein Reiter im Bestand, kein eigener Platz mehr
    if (page === 'emptyspools') {
      this.showEmpties = true
      page = 'spools'
    }
    if (PRINT_PAGES.includes(page)) this.lastPrints = page
    if (SPOOL_PAGES.includes(page)) this.lastSpools = page
    if (page === 'downloads') this.newDownloads = 0
    this.page = page
  }

  /** Neuer Eintrag auf der Einkaufsliste, auf Wunsch nach dem Vorbild einer Spule (Nachkaufen) */
  newShopping(base?: Partial<ShoppingItem>) {
    this.shoppingEditor = {
      isNew: true,
      item: {
        id: Math.random().toString(16).slice(2, 14), brand: '', material: 'PLA', variant: '', colorName: '', colors: ['#FFFFFF'], mount: 'spool',
        netWeight: this.data.settings.defaultNetWeight || 1000, diameter: 1.75, quantity: 1, price: null, shop: '', shopUrl: '', article: '',
        priority: 'normal', status: 'open', notes: '', fromSpoolId: null, createdAt: new Date().toISOString(), orderedAt: null, boughtAt: null,
        ...base,
      },
    }
  }

  editShopping(id: string) {
    const x = this.data.shopping?.find((i) => i.id === id)
    if (x) this.shoppingEditor = { isNew: false, item: x }
  }

  /** Spule aus dem Bestand nachkaufen: steht sie schon offen auf der Liste, erhöht sich nur die Menge */
  // Laufende Aufrufe je Spule: ein Doppelklick soll nicht Menge 2 oder zwei leere Spulen ergeben
  private spoolBusy = new Set<string>()

  private async once(key: string, f: () => Promise<unknown>) {
    if (this.spoolBusy.has(key)) return
    this.spoolBusy.add(key)
    try {
      await f()
      // Erst mit dem neuen Stand wieder frei: die Brücke antwortet schneller, als die Oberfläche neu lädt
      await this.reload().catch(() => {})
    } finally {
      this.spoolBusy.delete(key)
    }
  }

  toShopping(spoolId: string) {
    return this.once('cart:' + spoolId, () => this.run('shopping.fromSpool', { id: spoolId, quantity: 1 }, t('Auf die Einkaufsliste gesetzt')))
  }

  keepEmpty(spoolId: string) {
    return this.once('keep:' + spoolId, () => this.run('emptySpools.keepFrom', { id: spoolId }, t('Leere Spule aufgehoben')))
  }

  /** Erste leere Spule einer Marke von Hand zählen (Doppelklick zählt einmal). */
  countEmpty(brand: string, weight: number) {
    return this.once('empty:' + brand, () => this.run('emptySpools.addBrand', { brand, weight }))
  }

  setFavorite(name: string, favorite: boolean) {
    return this.run('brands.favorite', { name, favorite })
  }

  newEmptySpool(base?: Partial<EmptySpool>) {
    this.emptyEditor = {
      isNew: true,
      item: { id: Math.random().toString(16).slice(2, 14), name: '', brand: '', kind: 'plastic', weight: 250, reusable: true, count: 1, location: '', notes: '', updatedAt: new Date().toISOString(), ...base },
    }
  }

  newNozzle(base?: Partial<Nozzle>) {
    this.nozzleEditor = {
      isNew: true,
      count: 1,
      nozzle: {
        id: Math.random().toString(16).slice(2, 14), number: 0, kind: 'hotend', brand: 'Bambu Lab', diameter: 0.4, material: 'Gehärteter Stahl',
        flow: 'Standard', fits: this.data.printers[0]?.model ?? '', state: 'new', printerId: null, position: '', installedAt: null, hours: 0,
        price: null, purchaseDate: today(), shopUrl: '', location: '', notes: '',
        createdAt: '', updatedAt: '', log: [], ...base,
      },
    }
  }

  openSpool(id: string) {
    this.spoolDrawer = id
  }

  newSpool(base?: Partial<Spool>, tray?: { printerId: string; slot: string }) {
    const s = this.data.settings
    this.spoolEditor = {
      tray,
      isNew: true,
      count: 1,
      spool: {
        id: Math.random().toString(16).slice(2, 14), number: 0, brand: '', material: 'PLA', variant: '', colorName: '',
        colors: ['#FFFFFF'], diameter: 1.75, netWeight: s.defaultNetWeight, spoolWeight: s.defaultSpoolWeight,
        remaining: s.defaultNetWeight, price: null, purchaseDate: today(), shop: '', shopUrl: '', location: s.locations[0] ?? '',
        lot: '', nozzleMin: null, nozzleMax: null, bedTemp: null, density: null, notes: '', status: 'active', favorite: false,
        rfidUuid: null, trayInfoIdx: null, openedAt: null, driedAt: null, tags: [], createdAt: '', updatedAt: '', lastUsedAt: null,
        ...base,
      },
    }
  }

  editSpool(id: string) {
    const sp = this.spoolsById.get(id)
    if (sp) this.spoolEditor = { isNew: false, count: 1, spool: $state.snapshot(sp) as Spool }
  }
}

/** Leergewicht einer Marke, Groß/klein egal (wie im Programm selbst): „bambu lab“ findet „Bambu Lab“. */
/** Beendet und noch nicht gebucht, mit bekannten Mengen oder ausdrücklich zum Eintragen von Hand. */
export function waitsForBooking(j: PrintJob): boolean {
  return !j.booked && j.result !== 'running' && (j.endOpen === true || j.filaments.some((f) => f.grams > 0) || (!!j.usageUnknown && !j.filaments.length))
}

export function brandWeight(brand: string | null | undefined): number | null {
  const b = (brand ?? '').trim().toLowerCase()
  if (!b) return null
  const hit = Object.entries(app.data.settings.brandSpoolWeights).find(([k]) => k.toLowerCase() === b)
  return hit ? hit[1] : null
}

export function slotName(slot: string): string {
  // Unter 100: Platz eines Druckers, der seine Fächer nicht selbst meldet
  if (slot.startsWith('ext:')) return Number(slot.slice(4)) < 100 ? t('Platz {n}', { n: Number(slot.slice(4)) + 1 }) : t('Externe Spule')
  const [, ams, tray] = slot.split(':')
  const a = Number(ams)
  if (a >= 128) return `AMS HT ${a - 127}`
  return t('AMS {a}, Fach {n}', { a: a + 1, n: Number(tray) + 1 })
}

export const app = new AppStore()
