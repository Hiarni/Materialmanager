export interface Spool {
  id: string
  number: number
  brand: string
  material: string
  variant: string
  colorName: string
  colors: string[]
  diameter: number
  netWeight: number
  spoolWeight: number
  /** spool: mit eigener Spule gekauft; refill: ohne Spule, auf eine Mehrwegspule gesetzt */
  mount?: 'spool' | 'refill'
  /** Id der leeren Mehrwegspule, auf der das Refill sitzt */
  emptyFrom?: string | null
  keptIn?: string | null
  remaining: number
  price: number | null
  purchaseDate: string | null
  shop: string
  shopUrl: string
  location: string
  lot: string
  nozzleMin: number | null
  nozzleMax: number | null
  bedTemp: number | null
  density: number | null
  notes: string
  status: 'active' | 'empty' | 'archived'
  favorite: boolean
  rfidUuid: string | null
  trayInfoIdx: string | null
  openedAt: string | null
  driedAt: string | null
  tags: string[]
  createdAt: string
  updatedAt: string
  lastUsedAt: string | null
  checkedAt?: string | null
  lowStock?: number | null
  dryings?: DryEntry[]
  pa?: PaEntry[]
  flowRatio?: number | null
  log?: { at: string; text: string }[]
}

export interface PaEntry {
  printerId: string
  nozzle: string
  /** Zwei Düsen: 0 = rechts, 1 = links; ohne Angabe für beide */
  extruder?: number | null
  k: number
  caliIdx: number | null
  at: string
  source: 'printer' | 'manual'
}

export interface DryEntry {
  at: string
  temp: number | null
  hours: number | null
  note: string
}

export interface MaintView {
  id: string
  printerId: string
  name: string
  everyHours: number | null
  everyDays: number | null
  doneAt: string
  hoursSince: number
  daysSince: number
  ratio: number
  due: boolean
  /** Wann erledigt, das Neueste zuletzt */
  log?: { id: string; at: string; hours: number; note: string }[]
}

export interface UsageEntry {
  id: string
  spoolId: string
  at: string
  grams: number
  kind: 'print' | 'manual' | 'weigh' | 'rfid'
  jobId: string | null
  note: string
}

export interface JobFilament {
  index: number
  type: string
  color: string
  grams: number
  spoolId: string | null
  slot: string | null
}

export interface PrintJob {
  id: string
  name: string
  filePath: string | null
  printerId: string | null
  startedAt: string
  endedAt: string | null
  /** Wann das Programm das Ende bemerkt hat (nach Schlaf später als endedAt) */
  endSeenAt?: string | null
  durationSec: number | null
  result: 'running' | 'finished' | 'failed' | 'cancelled'
  plate: number
  thumb: string | null
  filaments: JobFilament[]
  booked: boolean
  /** Während des Drucks lief eine andere Spule als eingeplant */
  spoolSwitched?: boolean
  startedByApp?: boolean
  /** Verbrauchsliste stammt aus der wirklich gedruckten Datei */
  fileFetched?: boolean
  /** Ende nicht gesehen (Drucker war aus): true = der Nutzer muss sagen, ob er fertig wurde */
  endOpen?: boolean | null
  /** Letzte Meldung des Druckers zu diesem Druck */
  seenAt?: string | null
  seenRemainingMin?: number | null
  percent?: number | null
  /** Druckdatei nicht zu bekommen: Verbrauch von Hand eintragen */
  usageUnknown?: boolean
  note: string
  rating?: 'good' | 'bad' | null
  /** Kürzel aus failures.ts oder eigener Text */
  failReason?: string | null
  /** Testdruck: zählt nicht in der Erfolgsquote */
  test?: boolean
  /** Düsen, die beim Start im Drucker steckten */
  nozzles?: string[]
  photo?: boolean
  firstLayerPhoto?: boolean
  timelapse?: string | null
  errorCode?: string | null
  errorText?: string | null
}

export interface ScheduledPrint {
  id: string
  path: string
  printerId: string
  plate: number
  slots: (string | null)[]
  bedLeveling: boolean
  flowCali: boolean
  vibrationCali: boolean
  timelapse: boolean
  at: string
  state: 'waiting' | 'started' | 'failed'
  error: string | null
  createdAt: string
  clearedAt?: string | null
}

export interface VideoFile {
  id: string
  path: string
  printerId: string
  jobId: string | null
  manual: boolean
  part: number
  startedAt: string
  endedAt: string | null
  size: number
}

export type PushEvent = 'done' | 'failed' | 'almost' | 'firstlayer' | 'started' | 'low' | 'maint' | 'download' | 'update' | 'scheduled' | 'cooled'

/** Womit das Programm den Drucker anspricht; moonraker = Klipper. */
export type PrinterKind = 'bambu' | 'moonraker' | 'prusalink' | 'octoprint'

export interface PrinterConfig {
  id: string
  name: string
  model: string
  host: string
  serial: string
  /** Zugangscode, Passwort (PrusaLink) oder API-Schlüssel */
  accessCode: string
  kind?: PrinterKind
  /** Benutzer für PrusaLink */
  user?: string
  camera: 'auto' | 'rtsp' | 'jpeg' | 'url' | 'off'
  cameraUrl?: string
  /** Spulenplätze bei Druckern, die keine melden; 0 = einer je Düse */
  slots?: number
  enabled: boolean
  /** Nur mitlesen (Bambu Lab): das Programm schickt keine Befehle */
  readOnly?: boolean
}

/** Im Netz gefundener Drucker */
export interface FoundPrinter {
  ip: string
  serial: string
  name: string
}

export interface SlotLink {
  printerId: string
  slot: string
  spoolId: string
  fingerprint: string
}

export interface LibraryFolder {
  id: string
  name: string
  path: string
}

export interface BrandSort {
  material: string
  variant: string
}

export interface BrandInfo {
  name: string
  url: string
  notes: string
  favorite?: boolean
  sorts: BrandSort[]
}

export type NozzleState = 'new' | 'used' | 'installed' | 'retired'

export interface Nozzle {
  id: string
  number: number
  kind: 'hotend' | 'nozzle'
  brand: string
  diameter: number
  material: string
  flow: string
  fits: string
  state: NozzleState
  printerId: string | null
  position: string
  installedAt: string | null
  hours: number
  price: number | null
  purchaseDate: string | null
  shopUrl: string
  location: string
  notes: string
  createdAt: string
  updatedAt: string
  log: { at: string; text: string }[]
}

export interface TableLayout {
  columns: string[]
  widths: Record<string, number>
  sort: string | null
  desc: boolean
}

export interface Settings {
  theme: 'dark' | 'light' | 'warm' | 'system'
  accent: string
  density: 'comfortable' | 'compact'
  currency: string
  lowStockGrams: number
  defaultNetWeight: number
  defaultSpoolWeight: number
  brandSpoolWeights: Record<string, number>
  locations: string[]
  libraries: LibraryFolder[]
  queueFolder: string
  downloadsFolder: string
  notifyDownloads: boolean
  archiveFolder: string
  archiveByMonth: boolean
  queueMode: 'move' | 'copy'
  queueOrder: string[]
  usageBooking: 'ask' | 'auto' | 'off'
  useRfidRemain: boolean
  autoCreateRfidSpools: boolean
  archiveAfterPrint: boolean
  confirmDelete: boolean
  slicerPath: string
  ffmpegPath: string
  ffmpegMode: 'auto' | 'bundled' | 'custom'
  fileView: 'grid' | 'list'
  spoolView: 'shelf' | 'table'
  thumbSize: number
  spoolBrowse: 'brands' | 'all'
  spoolCardSize: number
  nozzleView: 'cards' | 'table'
  shoppingView?: 'list' | 'table'
  shoppingGroup?: 'none' | 'shop' | 'brand' | 'priority' | 'material'
  shoppingSort?: 'priority' | 'added' | 'name' | 'price'
  shoppingSuggest?: boolean
  shoppingKeepBought?: boolean
  refillSpoolCheck?: boolean
  refillHighlight?: boolean
  mountBadgeSpool?: boolean
  refillUsesEmpty?: boolean
  countEmptySpools?: boolean
  emptySpoolView?: 'cards' | 'table'
  uiZoom: number
  rowHeight: 'compact' | 'normal' | 'roomy'
  tables: Record<string, TableLayout>
  printBedLeveling: boolean
  printFlowCali: boolean
  printVibrationCali: boolean
  printTimelapse: boolean
  windowBounds: number[] | null
  windowMaximized: boolean
  onboarded: boolean
  sidebarCollapsed: boolean
  trayIcon: boolean
  minimizeToTray: boolean
  closeToTray: boolean
  autostart: boolean
  startMinimized: boolean
  notifyPrintDone: boolean
  notifyPrintError: boolean
  notifyLowStock: boolean
  notifyUpdate: boolean
  updateMode: 'auto' | 'notify' | 'off'
  updateCheckedAt: string | null
  notifyMaintenance: boolean
  quietHours: boolean
  quietFrom: string
  quietTo: string
  dryReminder: boolean
  dryDaysLow: number
  dryDaysMid: number
  dryDaysHigh: number
  energyPrice: number
  printWatts: number
  scannerInput: boolean
  nozzleCheck: 'warn' | 'block' | 'off'
  pushDiscord: string
  pushNtfy: string
  pushTelegramToken: string
  pushTelegramChat: string
  pushEvents: PushEvent[]
  pushPhoto: boolean
  pushQuiet: boolean
  almostDoneMinutes: number
  notifyAlmostDone: boolean
  jobPhoto: boolean
  firstLayerPhoto: boolean
  photoKeepDays: number
  fetchTimelapse: boolean
  timelapseFolder: string
  deleteTimelapseOnPrinter: boolean
  recordVideo: boolean
  recordFolder: string
  recordKeepDays: number
  recordMaxGb: number
  recordTailSec: number
  hmsOnline: boolean
  hmsCheckedAt: string | null
  queueInsert: 'bottom' | 'top'
  requeueTop: boolean
  duplicateCheck: boolean
  backupFolder: string
  backupFolderError: string
  backupKeepDays: number
  kMode: 'select' | 'set' | 'off'
  kLearn: boolean
  coolNotify: boolean
  coolTemp: number
  coolLightOff: boolean
  taskbarProgress: boolean
  planGapMin: number
  planWarnQuiet: boolean
  showFileCost: boolean
  forecastDays: number
  forecastWarnDays: number
  forecastToCart: boolean
  webEnabled: boolean
  webPort: number
  webPin: string
  webControl: boolean
  webCamera: boolean
  labelPhone: boolean
  webLanOnly: boolean
  language: 'de' | 'en'
}

export interface UpdateInfo {
  current: string
  state: 'idle' | 'checking' | 'current' | 'available' | 'downloading' | 'ready' | 'error'
  latest: string | null
  news: string[]
  signed: boolean
  canInstall: boolean
  checkedAt: string | null
  error: string | null
  got: number
  total: number
  page: string
  ffmpeg?: {
    current: string | null
    source: 'bundled' | 'update' | null
    state: 'idle' | 'checking' | 'current' | 'available' | 'downloading' | 'error'
    latest: string | null
    error: string | null
    got: number
    total: number
  }
}

export interface FfmpegEntry {
  path: string
  version: string
  source: 'bundled' | 'update' | 'system' | 'custom'
}

export interface FfmpegStatus {
  mode: 'auto' | 'bundled' | 'custom'
  customPath: string
  active: FfmpegEntry | null
  own: FfmpegEntry | null
  installed: FfmpegEntry[]
}

export interface ChangelogEntry {
  version: string
  points: string[]
  fixes: string[]
}

export interface StocktakeItem {
  spoolId: string
  at: string
  weighed: boolean
  before: number
  after: number
  /** Lag laut Bestand woanders. */
  from: string | null
}

export interface Stocktake {
  startedAt: string
  location: string
  items: StocktakeItem[]
}

export interface AppState {
  settings: Settings
  spools: Spool[]
  usage: UsageEntry[]
  jobs: PrintJob[]
  printers: PrinterConfig[]
  slotLinks: SlotLink[]
  maintenance?: MaintView[]
  brands: BrandInfo[]
  nozzles: Nozzle[]
  shopping?: ShoppingItem[]
  emptySpools?: EmptySpool[]
  stocktake?: Stocktake | null
  scheduled?: ScheduledPrint[]
  /** Je Drucker, wann zuletzt ein Druckende bemerkt wurde (auch wenn der Eintrag im Verlauf gelöscht ist). */
  lastEndAt?: Record<string, string>
  videos?: VideoFile[]
  fileProjects?: { path: string; project: string }[]
}

export interface MaterialInfo {
  name: string
  family: string
  density: number
  nozzleMin: number
  nozzleMax: number
  bedMin: number
  bedMax: number
  genericIdx: string
  dryTemp: number
  dryHours: number
  note: string
}

export interface AppInfo {
  version: string
  dataFile: string
  dataFolder: string
  backups: string
  slicer: string | null
  ffmpeg: string | null
  catalog: { materials: MaterialInfo[] }
  photos?: string
  timelapseDir?: string
  recordDir?: string
  hms?: { count: number; version: number | null }
}

export interface FilamentUse {
  id: number
  type: string
  color: string
  grams: number
  meters: number
  trayInfoIdx: string | null
}

export interface PlateInfo {
  index: number
  name: string | null
  thumb: boolean
  sliced: boolean
  printSec: number | null
  grams: number | null
  objects: number
  filaments: FilamentUse[]
}

export interface ModelInfo {
  kind: string
  title: string | null
  designer: string | null
  application: string | null
  printerModel: string | null
  nozzle: string | null
  layerHeight: string | null
  sliced: boolean
  printSec: number | null
  grams: number | null
  hasThumb: boolean
  plates: PlateInfo[]
  filaments: FilamentUse[]
  error: string | null
}

export interface FileNote {
  path: string
  tags: string[]
  note: string
  favorite: boolean
  project?: string
  printed: number
  lastPrinted: string | null
}

export interface FileEntry {
  path: string
  name: string
  ext: string
  kind: string
  isDir: boolean
  size: number
  modified: string
  count: number | null
  thumb: string | null
  needsRender: boolean
  location: 'library' | 'queue' | 'archive' | 'downloads' | null
  info: ModelInfo | null
  note: FileNote | null
  duplicate?: string | null
}

export interface DownloadsInfo {
  folder: string
  system: string
  files: FileEntry[]
}

export interface RootInfo {
  id: string
  name: string
  path: string
  kind: 'library' | 'queue' | 'archive'
  exists: boolean
  count: number
}

export interface Listing {
  path: string
  folders: FileEntry[]
  files: FileEntry[]
  crumbs: { name: string; path: string }[]
  location: string
}

export interface TrayState {
  extruder?: number | null
  slot: string
  amsId: number
  trayId: number
  empty: boolean
  type: string
  subBrand: string
  color: string
  colors: string[]
  remain: number
  uuid: string | null
  tagUid: string | null
  infoIdx: string | null
  nozzleMin: number | null
  nozzleMax: number | null
  weight: number | null
  diameter: number | null
  rfid: boolean
  active: boolean
  /** Der Drucker meldet das Fach nicht selbst: es gilt die Spule, die man hier zuordnet. */
  manual?: boolean
  spoolId: string | null
  k?: number | null
  caliIdx?: number | null
}

export interface AmsState {
  id: number
  name: string
  humidity: number | null
  humidityLevel: number | null
  temp: number | null
  dryRemainingMin: number | null
  trays: TrayState[]
}

/** Was ein Drucker über seine Verbindung kann. */
export interface PrinterCaps {
  /** Nimmt Befehle an; false = nur mitlesen */
  control: boolean
  light: boolean
  speed: 'levels' | 'percent' | 'none'
  skip: boolean
  /** Meldet, was in seinen Fächern liegt */
  ams: boolean
  startOptions: boolean
  files: string[]
}

export interface PrinterStatus {
  id: string
  name: string
  model: string
  kind?: PrinterKind
  caps: PrinterCaps
  link: 'off' | 'connecting' | 'online' | 'error'
  linkError: string | null
  lastSeen: string | null
  stage: string
  percent: number
  remainingMin: number
  layer: number
  totalLayers: number
  file: string
  gcodeFile: string
  nozzle: number | null
  nozzleTarget: number | null
  bed: number | null
  bedTarget: number | null
  chamber: number | null
  nozzles: { id: number; temp: number | null; target: number | null; diameter: string | null; type?: string | null }[]
  nozzleDiameter?: string | null
  nozzleType?: string | null
  speedLevel: number
  speedPercent?: number | null
  light: boolean | null
  partFan: number | null
  wifi: string | null
  firmware: string | null
  ams: AmsState[]
  external: TrayState[]
  activeSlot: string | null
  hms: { code: string; url: string; text?: string | null; severity?: 'fatal' | 'serious' | 'common' | 'info' | 'unknown' }[]
  printError: number
  printErrorCode?: string | null
  printErrorText?: string | null
  skippedObjects?: number[]
  recording?: boolean
  recordingSince?: string | null
  recordingManual?: boolean
  /** Schreibt das Programm gerade die Meldungen mit (Druckertest)? */
  logging?: boolean
  loggingSince?: string | null
  cameraKind: string
  cameraEnabled: boolean
}

/** Ein Schritt des Druckertests. */
export interface CheckStep {
  id: string
  title: string
  state: 'ok' | 'warn' | 'bad' | 'skip'
  text: string
}

export interface RemoteFile {
  path: string
  name: string
  isDir: boolean
  size: number
  modified: string | null
}

export interface ShoppingItem {
  id: string
  brand: string
  material: string
  variant: string
  colorName: string
  colors: string[]
  mount: 'spool' | 'refill'
  netWeight: number
  diameter: number
  quantity: number
  /** Preis je Stück */
  price: number | null
  shop: string
  shopUrl: string
  article: string
  priority: 'high' | 'normal' | 'low'
  status: 'open' | 'ordered' | 'bought'
  notes: string
  fromSpoolId: string | null
  createdAt: string
  orderedAt: string | null
  boughtAt: string | null
}

export interface EmptySpool {
  id: string
  name: string
  brand: string
  kind: 'plastic' | 'cardboard' | 'other'
  /** Leergewicht in Gramm */
  weight: number
  /** passt für Refills (Mehrwegspule) */
  reusable: boolean
  count: number
  location: string
  notes: string
  updatedAt: string
}
