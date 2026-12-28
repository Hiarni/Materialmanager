// Attrappe für die Entwicklung im Browser (ohne WebView2). Liefert Beispieldaten,
// damit sich die Oberfläche ohne Windows-App und ohne Drucker ansehen lässt.
import type { AppInfo, AppState, DownloadsInfo, FileEntry, Nozzle, Listing, ModelInfo, PrinterStatus, PrintJob, RootInfo, Spool, TrayState, UpdateInfo, UsageEntry } from './types'

type Dispatch = (ev: string, data: any) => void

const DAY = 86400000
const iso = (msAgo: number) => new Date(Date.now() - msAgo).toISOString()
let idc = 1
const id = () => 'm' + (idc++).toString(16).padStart(6, '0')

function modelSvg(color: string, shape: number): string {
  const c = color
  const shapes = [
    // Vase
    `<path d="M70 40 Q60 90 78 130 L122 130 Q140 90 130 40 Z" fill="${c}"/><ellipse cx="100" cy="40" rx="30" ry="8" fill="${c}" opacity=".7"/><path d="M84 52 Q76 90 88 122" stroke="#fff" stroke-opacity=".25" stroke-width="5" fill="none"/>`,
    // Box mit Deckel
    `<path d="M50 70 L100 48 L150 70 L150 120 L100 142 L50 120 Z" fill="${c}"/><path d="M50 70 L100 92 L150 70 L100 48 Z" fill="#fff" fill-opacity=".25"/><path d="M100 92 L100 142" stroke="#000" stroke-opacity=".2" stroke-width="2"/>`,
    // Zahnrad
    `<g transform="translate(100 92)"><circle r="40" fill="${c}"/>${Array.from({ length: 10 }, (_, i) => `<rect x="-7" y="-52" width="14" height="16" rx="2" fill="${c}" transform="rotate(${i * 36})"/>`).join('')}<circle r="14" fill="#1b2029"/></g>`,
    // Figur
    `<circle cx="100" cy="52" r="20" fill="${c}"/><path d="M72 140 Q70 90 100 78 Q130 90 128 140 Z" fill="${c}"/><circle cx="93" cy="48" r="3" fill="#000" opacity=".5"/><circle cx="107" cy="48" r="3" fill="#000" opacity=".5"/>`,
    // Halterung
    `<path d="M45 120 L155 120 L155 132 L45 132 Z" fill="${c}"/><path d="M60 120 L60 60 Q60 48 72 48 L84 48 L84 120 Z" fill="${c}" opacity=".85"/><path d="M116 120 L116 80 L140 80 L140 120 Z" fill="${c}" opacity=".7"/>`,
    // Gewindeteil
    `<rect x="78" y="40" width="44" height="100" rx="6" fill="${c}"/>${Array.from({ length: 8 }, (_, i) => `<path d="M78 ${50 + i * 11} L122 ${56 + i * 11}" stroke="#000" stroke-opacity=".22" stroke-width="3"/>`).join('')}<rect x="62" y="30" width="76" height="16" rx="4" fill="${c}"/>`,
  ]
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 170"><defs><radialGradient id="g" cx=".5" cy=".9" r=".6"><stop offset="0" stop-color="#000" stop-opacity=".35"/><stop offset="1" stop-color="#000" stop-opacity="0"/></radialGradient></defs><ellipse cx="100" cy="146" rx="70" ry="12" fill="url(#g)"/>${shapes[shape % shapes.length]}</svg>`
  return 'data:image/svg+xml,' + encodeURIComponent(svg) + '#'
}

// ---------------------------------------------------------------- Spulen

const SPOOLS: [string, string, string, string, string[], number, number, string][] = [
  // Marke, Material, Variante, Farbname, Farben, Netto, Rest, Ort
  ['Bambu Lab', 'PLA', 'Basic', 'Schwarz', ['#161616'], 1000, 640, 'AMS'],
  ['Bambu Lab', 'PLA', 'Basic', 'Jade-Weiß', ['#F2F1EC'], 1000, 820, 'AMS'],
  ['Bambu Lab', 'PLA', 'Matte', 'Ziegelrot', ['#B5452F'], 1000, 155, 'AMS'],
  ['Bambu Lab', 'PLA', 'Matte', 'Ozeanblau', ['#1F4E8C'], 1000, 905, 'AMS'],
  ['Bambu Lab', 'PETG', 'HF', 'Orange', ['#F47A20'], 1000, 470, 'AMS'],
  ['Bambu Lab', 'PLA', 'Silk+', 'Gold', ['#D8A94A'], 1000, 310, 'AMS'],
  ['Bambu Lab', 'PLA', 'Basic Gradient', 'Arktis', ['#7FD3E6', '#3A6FD8', '#9B6AD9'], 1000, 720, 'AMS'],
  ['Bambu Lab', 'PETG-CF', '', 'Schwarz', ['#202224'], 1000, 980, 'AMS'],
  ['Bambu Lab', 'TPU', '95A HF', 'Grau', ['#8E9089'], 1000, 610, 'AMS'],
  ['SUNLU', 'PLA', 'Meta', 'Mintgrün', ['#91E3B5'], 1000, 1000, 'Trockenbox 1'],
  ['SUNLU', 'PETG', '', 'Transparent', ['#E8EEF2'], 1000, 85, 'Trockenbox 1'],
  ['Polymaker', 'PLA', 'PolyTerra', 'Sand', ['#D4B98C'], 1000, 540, 'Regal oben'],
  ['Polymaker', 'ASA', '', 'Weiß', ['#F4F4F2'], 1000, 760, 'Trockenbox 2'],
  ['eSUN', 'PLA+', '', 'Hellgrau', ['#C8C8C8'], 1000, 120, 'Regal oben'],
  ['eSUN', 'PLA+', '', 'Feuerrot', ['#D3261C'], 1000, 930, 'Regal oben'],
  ['ELEGOO', 'PLA', '', 'Violett', ['#5E43B7'], 1000, 430, 'Regal unten'],
  ['Prusament', 'PETG', '', 'Jet Black', ['#121212'], 1000, 255, 'Regal unten'],
  ['Prusament', 'PLA', 'Blend', 'Lipstick Red', ['#C21E3A'], 1000, 690, 'Regal unten'],
  ['Geeetech', 'PLA', 'Silk', 'Kupfer-Bronze', ['#B87333', '#847D48'], 1000, 40, 'Regal unten'],
  ['Extrudr', 'PETG', '', 'Petrol', ['#1F6F78'], 1100, 880, 'Trockenbox 2'],
  ['Bambu Lab', 'PLA', 'Basic', 'Pink', ['#F55A74'], 1000, 1000, 'Regal oben'],
  ['Bambu Lab', 'PLA', 'Basic', 'Jade-Weiß', ['#F2F1EC'], 1000, 60, 'Regal unten'],
  ['Bambu Lab', 'PA6-CF', '', 'Schwarz', ['#1A1A1A'], 500, 0, 'Archiv'],
  ['Bambu Lab', 'PLA', 'Matte', 'Terrakotta', ['#B5583A'], 1000, 0, 'Regal unten'],
  ['Polymaker', 'PLA', 'PolyLite', 'Blau', ['#2C5BD6'], 1000, 0, 'Regal unten'],
]

function makeSpools(): Spool[] {
  return SPOOLS.map(([brand, material, variant, colorName, colors, net, rem, loc], i) => ({
    id: 'sp' + i, number: i + 1, brand, material, variant, colorName, colors, diameter: 1.75, netWeight: net,
    spoolWeight: brand === 'Bambu Lab' ? 250 : brand === 'SUNLU' ? 165 : 220, remaining: rem,
    // Ein paar Bambu-Spulen als Refill auf Mehrwegspule
    mount: (brand === 'Bambu Lab' && (i === 1 || i === 4) ? 'refill' : 'spool') as 'spool' | 'refill',
    price: brand === 'Prusament' ? 29.99 : brand === 'Bambu Lab' ? (material.includes('CF') ? 34.99 : i === 21 ? 16.99 : i === 20 ? 18.49 : 19.99) : 17.49,
    purchaseDate: iso((40 + i * 9) * DAY).slice(0, 10), shop: brand === 'Bambu Lab' ? 'Bambu Lab Store' : 'Amazon', shopUrl: '',
    location: loc, lot: '', nozzleMin: null, nozzleMax: null, bedTemp: null, density: null,
    notes: i === 2 ? 'Für die Ziegelhäuser. Leicht spröde, trocknen!' : '', status: rem > 0 ? 'active' : loc === 'Archiv' ? 'archived' : 'empty', keptIn: rem <= 0 && loc !== 'Archiv' && brand === 'Bambu Lab' ? 'es1' : null,
    favorite: i === 0 || i === 6, rfidUuid: brand === 'Bambu Lab' ? 'RF' + i : null, trayInfoIdx: null,
    openedAt: iso((30 + i) * DAY), driedAt: null, tags: [], createdAt: iso((40 + i * 9) * DAY), updatedAt: iso(i * DAY),
    lastUsedAt: i < 9 ? iso(i * 0.7 * DAY) : null,
    pa: i < 5 ? [{ printerId: 'pr1', nozzle: '0.4', k: [0.02, 0.022, 0.035, 0.018, 0.04][i], caliIdx: i < 3 ? i + 1 : null, at: iso((i + 2) * DAY), source: (i === 3 ? 'manual' : 'printer') as 'manual' | 'printer' }] : [],
  }))
}

// ---------------------------------------------------------------- Dateien

const MODELS: [string, string, number, number, number][] = [
  // Name, Ordner, Form, Gramm, Minuten
  ['Spiralvase Welle.3mf', '3d Druck', 0, 64, 142],
  ['Gridfinity Box 2x3.3mf', '3d Druck', 1, 38, 71],
  ['Zahnrad Satz M2.3mf', 'CNC', 2, 22, 48],
  ['Drache v2.3mf', '3d Druck', 3, 118, 395],
  ['Wandhalter Akkuschrauber.3mf', '3d Druck', 4, 86, 210],
  ['Spindel-Adapter ER11.3mf', 'CNC', 5, 31, 66],
  ['Kabelclips 10er.3mf', '3d Druck', 4, 12, 25],
  ['Fräsen-Absaugung Schuh.3mf', 'CNC', 1, 154, 460],
  ['Topfuntersetzer Hexagon.stl', '3d Druck', 2, 0, 0],
  ['Figur Ritter.3mf', '3d Druck', 3, 74, 260],
]
/** Mit „?drucker=mehr“ in der Adresse: zwei Drucker anderer Hersteller und eine G-Code-Datei dazu. */
/** ?nur=lesen: der Bambu-Drucker wird nur mitgelesen */
const READONLY = typeof location !== 'undefined' && location.search.includes('nur=lesen')
const MORE = typeof location !== 'undefined' && location.search.includes('drucker=mehr')
if (MORE) MODELS.push(['Lüfterhalter.gcode', '3d Druck', 4, 41, 96])
const DOWNLOADS = ['Spiralvase Welle.3mf', 'Wandhalter Akkuschrauber.3mf', 'Figur Ritter.3mf', 'Topfuntersetzer Hexagon.stl']
const DLDIR = 'C:\\Users\\Benutzer\\Downloads'
const QUEUE = ['Drache v2.3mf', 'Gridfinity Box 2x3.3mf', 'Fräsen-Absaugung Schuh.3mf', 'Kabelclips 10er.3mf']
if (MORE) QUEUE.unshift('Lüfterhalter.gcode')
const LIB = 'C:\\Users\\Benutzer\\Documents\\3D-Druck'
const QDIR = LIB + '\\Warteschlange'
const ADIR = LIB + '\\Archiv'
const COLORS = ['#F47A20', '#1F4E8C', '#D8A94A', '#B5452F', '#91E3B5', '#8E9089', '#F2F1EC', '#5E43B7', '#3A6FD8', '#C21E3A']

function info(name: string, i: number): ModelInfo | null {
  const m = MODELS.find((x) => x[0] === name)!
  if (name.endsWith('.stl')) return null
  const [, , , g, min] = m
  const multi = i % 3 === 0
  const fil = (multi ? [0, 1] : [0]).map((k) => ({
    id: k + 1, type: k ? 'PLA' : i % 4 === 2 ? 'PETG' : 'PLA', color: COLORS[(i + k * 3) % COLORS.length],
    grams: multi ? (k ? g * 0.3 : g * 0.7) : g, meters: g / 3, trayInfoIdx: null,
  }))
  return {
    kind: name.endsWith('.gcode') ? 'gcode' : '3mf', title: name.replace('.3mf', ''), designer: i % 2 ? 'Eigenes Modell' : 'MakerWorld', application: 'BambuStudio-02.04.00.70',
    printerModel: 'Bambu Lab H3C', nozzle: '0.4', layerHeight: '0.2', sliced: true, printSec: min * 60, grams: g, hasThumb: true,
    plates: [
      { index: 1, name: null, thumb: true, sliced: true, printSec: min * 60, grams: g, objects: 1 + (i % 4), filaments: fil },
      ...(i % 4 === 1 ? [{ index: 2, name: 'Deckel', thumb: true, sliced: true, printSec: 1800, grams: 9, objects: 1, filaments: fil.slice(0, 1) }] : []),
    ],
    filaments: fil, error: null,
  }
}

function entry(name: string, dir: string, location: FileEntry['location']): FileEntry {
  const i = MODELS.findIndex((x) => x[0] === name)
  const ext = name.split('.').pop()!
  return {
    path: dir + '\\' + name, name, ext, kind: ext, isDir: false, size: 380000 + i * 91000,
    modified: iso(i * 2.3 * DAY), count: null, thumb: modelSvg(COLORS[i % COLORS.length], MODELS[i][2]),
    needsRender: false, location, info: info(name, i),
    note: i === 3 ? { path: '', tags: ['Geschenk'], project: 'Weihnachten', note: 'Für Leon, in Grün drucken', favorite: true, printed: 2, lastPrinted: iso(12 * DAY) }
      : i % 4 === 1 ? { path: '', tags: ['Werkstatt'], project: 'Werkstatt-Ordnung', note: '', favorite: false, printed: 1, lastPrinted: iso(20 * DAY) } : null,
  }
}

function folder(name: string, dir: string, count: number): FileEntry {
  return { path: dir + '\\' + name, name, ext: '', kind: 'folder', isDir: true, size: 0, modified: iso(DAY), count, thumb: null, needsRender: false, location: 'library', info: null, note: null }
}

// ---------------------------------------------------------------- Düsen

function makeNozzles(): Nozzle[] {
  const rows: [Nozzle['kind'], number, string, string, Nozzle['state'], string, number, string][] = [
    // Bauart, Durchmesser, Material, Fluss, Zustand, Position, Stunden, Ablage
    ['hotend', 0.4, 'Gehärteter Stahl', 'Standard', 'installed', 'links', 212, ''],
    ['hotend', 0.4, 'Gehärteter Stahl', 'Hochfluss', 'installed', 'rechts', 96, ''],
    ['hotend', 0.4, 'Gehärteter Stahl', 'Standard', 'new', '', 0, 'Ersatzteilbox'],
    ['hotend', 0.6, 'Gehärteter Stahl', 'Hochfluss', 'new', '', 0, 'Ersatzteilbox'],
    ['hotend', 0.2, 'Edelstahl', 'Standard', 'used', '', 38.5, 'Ersatzteilbox'],
    ['hotend', 0.8, 'Gehärteter Stahl', 'Standard', 'used', '', 61, 'Schublade Werkbank'],
    ['nozzle', 0.4, 'Edelstahl', 'Standard', 'retired', '', 640, 'Schrott'],
  ]
  return rows.map(([kind, diameter, material, flow, state, position, hours, location], i) => ({
    id: 'nz' + i, number: i + 1, kind, brand: 'Bambu Lab', diameter, material, flow, fits: 'H3C', state,
    printerId: state === 'installed' ? 'pr1' : null, position, installedAt: state === 'installed' ? iso(DAY * (20 + i * 9)) : null,
    hours, price: kind === 'hotend' ? (flow === 'Hochfluss' ? 34.99 : 25.99) : 8.99, purchaseDate: iso(DAY * (60 + i * 15)).slice(0, 10),
    shopUrl: '', location, notes: i === 4 ? 'Für feine Details, nicht für CF' : '', createdAt: iso(DAY * 90), updatedAt: iso(DAY * 3),
    log: [{ at: iso(DAY * 90), text: 'Angelegt' }, ...(state === 'installed' ? [{ at: iso(DAY * 20), text: `Eingebaut in H3C Werkstatt (${position})` }] : [])],
  }))
}

// ---------------------------------------------------------------- Drucker

function trays(): TrayState[] {
  const sp = makeSpools()
  return Array.from({ length: 9 }, (_, t) => {
    const s = sp[t]
    const empty = t === 7 && false
    return {
      slot: `ams:0:${t}`, amsId: 0, trayId: t, empty, type: s.material, subBrand: s.variant, color: s.colors[0], colors: s.colors,
      remain: Math.round((s.remaining / s.netWeight) * 100), uuid: s.rfidUuid, tagUid: null, infoIdx: null, nozzleMin: 190, nozzleMax: 230,
      weight: 1000, diameter: 1.75, rfid: s.brand === 'Bambu Lab', active: t === 4, spoolId: s.id,
      k: [0.02, 0.022, 0.035, 0.02, 0.04, 0.02, 0.02, 0.02, 0.02][t], caliIdx: t < 3 ? t + 1 : -1,
    }
  })
}

function printer(pct: number): PrinterStatus {
  const t = trays()
  return {
    id: 'pr1', name: 'H3C Werkstatt', model: 'H3C', kind: 'bambu', link: 'online',
    caps: READONLY ? { control: false, light: false, speed: 'none', skip: false, ams: true, startOptions: false, files: ['.3mf'] } : { control: true, light: true, speed: 'levels', skip: true, ams: true, startOptions: true, files: ['.3mf'] }, linkError: null, lastSeen: new Date().toISOString(), stage: 'RUNNING',
    percent: Math.round(pct), remainingMin: Math.max(1, Math.round(395 * (1 - pct / 100))), layer: Math.round(pct * 3.1), totalLayers: 310,
    file: 'Drache v2', gcodeFile: 'Metadata/plate_1.gcode', nozzle: 219.6, nozzleTarget: 220, bed: 64.8, bedTarget: 65, chamber: 38,
    nozzles: [{ id: 0, temp: 219.6, target: 220, diameter: '0.4' }], speedLevel: 2, light: true, partFan: 80, wifi: '-48dBm',
    firmware: '01.00.02.00',
    ams: [
      { id: 0, name: 'AMS 3H', humidity: 18, humidityLevel: 4, temp: 27.5, dryRemainingMin: null, trays: t.slice(0, 9) },
    ],
    external: [{ ...t[0], slot: 'ext:254:0', amsId: 254, trayId: 0, empty: true, type: '', color: '#000000', colors: [], spoolId: null, active: false, rfid: false, remain: 0 }],
    activeSlot: 'ams:0:4', printError: 0, cameraKind: 'rtsp', cameraEnabled: true,
    hms: [
      { code: '0700-2000-0002-0003', url: 'https://wiki.bambulab.com/', text: 'Das Trockenmittel im AMS ist feucht. Bitte tauschen oder trocknen.', severity: 'common' },
      { code: '0500-0300-0002-0002', url: 'https://wiki.bambulab.com/', text: 'Die Kamera des Werkzeugkopfs ist verschmutzt, die Erkennung der ersten Schicht ist ungenauer.', severity: 'info' },
    ],
    nozzleDiameter: '0.4', nozzleType: 'hardened_steel', skippedObjects: [], recording: true, recordingSince: iso(pct * 4.6 * 60000), recordingManual: false,
  }
}

const spot = (n: number, s?: Spool): TrayState => ({
  slot: `ext:${n}`, amsId: 255, trayId: n, manual: true, empty: !s, type: s?.material ?? '', subBrand: s?.variant ?? '', color: s?.colors[0] ?? '', colors: s?.colors ?? [],
  remain: -1, uuid: null, tagUid: null, infoIdx: null, nozzleMin: null, nozzleMax: null, weight: null, diameter: 1.75, rfid: false, active: false, spoolId: s?.id ?? null,
})
function others(pct: number): PrinterStatus[] {
  if (!MORE) return []
  const sp = makeSpools()
  const base = { ...printer(pct), ams: [], hms: [], chamber: null, recording: false, recordingSince: null, wifi: null, nozzles: [], light: null }
  return [
    { ...base, id: 'pr2', name: 'Voron 2.4', model: 'Voron 2.4', kind: 'moonraker', caps: { control: true, light: true, speed: 'percent', skip: true, ams: false, startOptions: false, files: ['.gcode'] }, light: true, speedPercent: 110, speedLevel: 0,
      file: 'Wandhalter.gcode', gcodeFile: 'Wandhalter.gcode', chamber: 47, external: [{ ...spot(0, sp[5]), active: true }], activeSlot: 'ext:0', cameraKind: 'http', firmware: 'v0.12.0-316' },
    { ...base, id: 'pr3', name: 'Prusa XL', model: 'Prusa XL', kind: 'prusalink', caps: { control: true, light: false, speed: 'none', skip: false, ams: false, startOptions: false, files: ['.gcode', '.bgcode'] }, stage: 'IDLE', percent: 0,
      file: '', gcodeFile: '', speedLevel: 0, external: [spot(0, sp[2]), spot(1, sp[7]), spot(2), spot(3), spot(4)], activeSlot: null, cameraKind: 'none', cameraEnabled: false, firmware: '6.4.0' },
  ]
}

// ---------------------------------------------------------------- Aufträge und Verbrauch

function history(spools: Spool[]): { jobs: PrintJob[]; usage: UsageEntry[] } {
  const jobs: PrintJob[] = []
  const usage: UsageEntry[] = []
  for (let k = 0; k < 38; k++) {
    const m = MODELS[(k * 7) % MODELS.length]
    if (m[0].endsWith('.stl')) continue
    const ago = k * 2.6 * DAY + (k % 3) * 3600000
    const result: PrintJob['result'] = k % 11 === 5 ? 'failed' : k % 13 === 7 ? 'cancelled' : 'finished'
    const s = spools[(k * 5) % 9]
    const g = result === 'finished' ? m[3] : Math.round(m[3] * 0.4)
    const j: PrintJob = {
      id: id(), name: m[0].replace(/\.3mf$/, ''), filePath: ADIR + '\\' + m[0], printerId: MORE && k % 4 === 3 ? 'pr2' : 'pr1', test: k === 5, startedAt: iso(ago + m[4] * 60000),
      endedAt: iso(ago), durationSec: result === 'finished' ? m[4] * 60 : m[4] * 24, result, plate: 1,
      thumb: modelSvg(s.colors[0], m[2]), filaments: [{ index: 1, type: s.material, color: s.colors[0], grams: g, spoolId: s.id, slot: 'ams:0:' + ((k * 5) % 9) }],
      booked: k > 1, note: '',
      photo: k < 14, firstLayerPhoto: k % 4 === 1, timelapse: k % 3 === 0 && k < 14 ? 'Zeitraffer.mp4' : null,
      failReason: result === 'failed' ? (k % 2 ? 'adhesion' : 'filament') : null, nozzles: ['nz1', 'nz2'],
      errorCode: result === 'failed' ? '0300-1A00-0001-0001' : null,
      errorText: result === 'failed' ? (k % 2 ? 'Die erste Schicht haftet nicht: Druckplatte reinigen und Kleber prüfen.' : 'Filament im AMS-Fach 3 ist gerissen oder verheddert.') : null,
    }
    jobs.push(j)
    if (j.booked) usage.push({ id: id(), spoolId: s.id, at: j.endedAt!, grams: g, kind: 'print', jobId: j.id, note: j.name })
  }
  usage.push({ id: id(), spoolId: 'sp11', at: iso(5 * DAY), grams: 22, kind: 'weigh', jobId: null, note: 'Gewogen: 250 g brutto' })
  usage.push({ id: id(), spoolId: 'sp13', at: iso(9 * DAY), grams: 40, kind: 'manual', jobId: null, note: 'Testwürfel und Kalibrierung' })
  // laufender Druck
  jobs.unshift({
    id: id(), name: 'Drache v2', filePath: QDIR + '\\Drache v2.3mf', printerId: 'pr1', startedAt: iso(3.6 * 3600000), endedAt: null,
    durationSec: null, result: 'running', plate: 1, thumb: modelSvg('#F47A20', 3),
    filaments: [{ index: 1, type: 'PETG', color: '#F47A20', grams: 118, spoolId: 'sp4', slot: 'ams:0:4' }], booked: false, note: '',
  })
  return { jobs, usage }
}

// ---------------------------------------------------------------- Attrappe

export function createMock(dispatch: Dispatch) {
  const spools = makeSpools()
  const { jobs, usage } = history(spools)
  const state: AppState = {
    settings: {
      theme: 'dark', accent: '#F2A33A', density: 'comfortable', currency: 'EUR', lowStockGrams: 200, defaultNetWeight: 1000, defaultSpoolWeight: 250,
      brandSpoolWeights: { 'Bambu Lab': 250, SUNLU: 165, Polymaker: 220, eSUN: 224 }, locations: ['AMS', 'Trockenbox 1', 'Trockenbox 2', 'Regal oben', 'Regal unten', 'Archiv'],
      libraries: [{ id: 'lib1', name: '3D-Druck', path: LIB }], queueFolder: QDIR, downloadsFolder: '', notifyDownloads: true, archiveFolder: ADIR, archiveByMonth: true, queueMode: 'move',
      queueOrder: QUEUE.map((n) => QDIR + '\\' + n), usageBooking: 'ask', useRfidRemain: false, autoCreateRfidSpools: false, archiveAfterPrint: true,
      confirmDelete: true, slicerPath: '', ffmpegPath: '', ffmpegMode: 'auto', fileView: 'grid', spoolView: 'shelf', thumbSize: 180,
      spoolBrowse: 'brands', spoolCardSize: 184, nozzleView: 'cards', uiZoom: 1, rowHeight: 'normal', tables: {}, printBedLeveling: true,
      printFlowCali: true, printVibrationCali: true, printTimelapse: false, windowBounds: null, windowMaximized: false, onboarded: true,
      sidebarCollapsed: false, trayIcon: true, minimizeToTray: false, closeToTray: false, autostart: false, startMinimized: true, notifyPrintDone: true, notifyPrintError: true, notifyLowStock: true, notifyUpdate: true, updateMode: 'notify', updateCheckedAt: null, notifyMaintenance: true, quietHours: false, quietFrom: '22:00', quietTo: '07:00', dryReminder: true, dryDaysLow: 90, dryDaysMid: 30, dryDaysHigh: 7, energyPrice: 0, printWatts: 150, scannerInput: true,
      nozzleCheck: 'warn', pushDiscord: '', pushNtfy: '', pushTelegramToken: '', pushTelegramChat: '', pushEvents: ['done', 'failed', 'almost', 'firstlayer', 'low', 'maint'], pushPhoto: true, pushQuiet: true,
      almostDoneMinutes: 10, notifyAlmostDone: false, jobPhoto: true, firstLayerPhoto: false, photoKeepDays: 365, fetchTimelapse: true, timelapseFolder: '', deleteTimelapseOnPrinter: false,
      kMode: 'select', kLearn: true, coolNotify: true, coolTemp: 30, coolLightOff: false, taskbarProgress: true,
      planGapMin: 10, planWarnQuiet: true, showFileCost: true, forecastDays: 90, forecastWarnDays: 21, forecastToCart: true,
      webEnabled: true, webPort: 8787, webPin: '482915', webControl: true, webCamera: true, labelPhone: true, webLanOnly: true, language: (localStorage.getItem('mm-lang') === 'en' ? 'en' : 'de') as 'de' | 'en',
      recordVideo: true, recordFolder: '', recordKeepDays: 30, recordMaxGb: 20, recordTailSec: 15, hmsOnline: true, hmsCheckedAt: null, queueInsert: 'bottom', requeueTop: true, duplicateCheck: true, backupFolder: '', backupFolderError: '', backupKeepDays: 14,
    },
    spools, usage, jobs,
    brands: [
      { name: 'Bambu Lab', url: '', notes: '', favorite: true, sorts: [{ material: 'PLA', variant: 'Silk+' }] },
      ...['SUNLU', 'Polymaker', 'eSUN', 'ELEGOO', 'Prusament', 'Geeetech', 'Extrudr'].map((name) => ({ name, url: '', notes: '', sorts: [] })),
      { name: 'Fiberlogy', url: 'https://fiberlogy.com/en/', notes: 'Noch nichts im Regal, nur gemerkt', sorts: [{ material: 'PETG', variant: 'Easy PET-G' }] },
    ],
    nozzles: makeNozzles(),
    shopping: [
      { id: 'sh1', brand: 'Bambu Lab', material: 'PLA', variant: 'Matte', colorName: 'Charcoal', colors: ['#2B2B2D'], mount: 'refill', netWeight: 1000, diameter: 1.75, quantity: 2, price: 15.99, shop: 'Bambu Lab Store', shopUrl: 'https://eu.store.bambulab.com/', article: '11101', priority: 'high', status: 'open', notes: '', fromSpoolId: null, createdAt: iso(DAY), orderedAt: null, boughtAt: null },
      { id: 'sh2', brand: 'Bambu Lab', material: 'PETG', variant: 'HF', colorName: 'Blue', colors: ['#1F4E8C'], mount: 'refill', netWeight: 1000, diameter: 1.75, quantity: 1, price: 17.99, shop: 'Bambu Lab Store', shopUrl: 'https://eu.store.bambulab.com/', article: '', priority: 'normal', status: 'open', notes: 'Für die Gartenhaus-Teile', fromSpoolId: null, createdAt: iso(DAY * 2), orderedAt: null, boughtAt: null },
      { id: 'sh3', brand: 'Bambu Lab', material: 'PLA', variant: 'Silk+', colorName: 'Gold', colors: ['#D8A94A'], mount: 'spool', netWeight: 1000, diameter: 1.75, quantity: 1, price: 24.99, shop: 'Bambu Lab Store', shopUrl: '', article: '', priority: 'low', status: 'ordered', notes: '', fromSpoolId: null, createdAt: iso(DAY * 5), orderedAt: iso(DAY), boughtAt: null },
      { id: 'sh4', brand: 'Polymaker', material: 'PLA', variant: 'PolyTerra', colorName: 'Forest Green', colors: ['#3E6B48'], mount: 'spool', netWeight: 1000, diameter: 1.75, quantity: 3, price: 19.49, shop: 'Amazon', shopUrl: '', article: '', priority: 'normal', status: 'open', notes: '', fromSpoolId: null, createdAt: iso(DAY * 3), orderedAt: null, boughtAt: null },
      { id: 'sh5', brand: 'SUNLU', material: 'PETG', variant: '', colorName: 'Transparent', colors: ['#DDE6EA'], mount: 'spool', netWeight: 1000, diameter: 1.75, quantity: 1, price: null, shop: 'Amazon', shopUrl: '', article: '', priority: 'normal', status: 'open', notes: '', fromSpoolId: null, createdAt: iso(DAY * 4), orderedAt: null, boughtAt: null },
    ],
    emptySpools: [
      { id: 'es1', name: 'Bambu Lab Mehrwegspule', brand: 'Bambu Lab', kind: 'plastic', weight: 250, reusable: true, count: 2, location: 'Regal unten', notes: '', updatedAt: iso(DAY) },
      { id: 'es4', name: 'SUNLU Spule', brand: 'SUNLU', kind: 'plastic', weight: 165, reusable: true, count: 1, location: 'Regal unten', notes: '', updatedAt: iso(DAY * 2) },
      { id: 'es5', name: 'Bambu Lab Hochtemperatur-Spule', brand: 'Bambu Lab', kind: 'plastic', weight: 216, reusable: true, count: 1, location: '', notes: '', updatedAt: iso(DAY * 4) },
      { id: 'es2', name: 'Pappspule', brand: 'SUNLU', kind: 'cardboard', weight: 140, reusable: false, count: 4, location: 'Keller', notes: 'Zum Basteln', updatedAt: iso(DAY * 6) },
      { id: 'es3', name: 'Kunststoffspule', brand: 'Polymaker', kind: 'plastic', weight: 220, reusable: false, count: 1, location: '', notes: '', updatedAt: iso(DAY * 9) },
    ],
    fileProjects: MODELS.map((m, i) => ({ path: ADIR + '\\' + m[0], project: i === 3 ? 'Weihnachten' : i % 4 === 1 ? 'Werkstatt-Ordnung' : i % 5 === 2 ? 'Gartenhaus' : '' })).filter((x) => x.project),
    scheduled: [
      { id: 'sc1', path: QDIR + '\\' + QUEUE[1], printerId: 'pr1', plate: 1, slots: [], bedLeveling: true, flowCali: true, vibrationCali: true, timelapse: false, at: new Date(Date.now() + 9 * 3600000).toISOString().slice(0, 16) + ':00', state: 'waiting', error: null, createdAt: iso(DAY * 2) },
      { id: 'sc2', path: QDIR + '\\' + QUEUE[2], printerId: 'pr1', plate: 1, slots: [], bedLeveling: true, flowCali: true, vibrationCali: true, timelapse: false, at: new Date(Date.now() + 11 * 3600000).toISOString().slice(0, 16) + ':00', state: 'waiting', error: null, createdAt: iso(DAY * 2), clearedAt: iso(0) },
    ],
    videos: jobs.filter((j) => j.result !== 'running').slice(0, 9).map((j, i) => ({
      id: 'v' + i, path: 'C:\\Videos\\' + j.name + '.mp4', printerId: 'pr1', jobId: j.id, manual: false, part: 1,
      startedAt: j.startedAt, endedAt: j.endedAt, size: Math.round((j.durationSec ?? 3600) * 210_000),
    })).concat([{ id: 'vrun', path: 'C:\\Videos\\Drache v2.mp4', printerId: 'pr1', jobId: jobs[0].id, manual: false, part: 1, startedAt: jobs[0].startedAt, endedAt: null, size: 2_900_000_000 }]),
    printers: [{ id: 'pr1', name: 'H3C Werkstatt', model: 'H3C', host: '192.168.1.60', serial: '31B8BP000000000', accessCode: '12345678', kind: 'bambu', camera: 'auto', enabled: true, readOnly: READONLY },
      ...(MORE ? [
        { id: 'pr2', name: 'Voron 2.4', model: 'Voron 2.4', host: '192.168.1.61', serial: '', accessCode: '', kind: 'moonraker' as const, camera: 'auto' as const, enabled: true },
        { id: 'pr3', name: 'Prusa XL', model: 'Prusa XL', host: '192.168.1.62', serial: '', accessCode: 'x', kind: 'prusalink' as const, user: 'maker', camera: 'auto' as const, slots: 5, enabled: true },
      ] : [])],
    slotLinks: Array.from({ length: 9 }, (_, t) => ({ printerId: 'pr1', slot: `ams:0:${t}`, spoolId: 'sp' + t, fingerprint: '' })),
    maintenance: [
      { id: 'mt1', printerId: 'pr1', name: 'Druckplatte reinigen', everyHours: 50, everyDays: null, doneAt: iso(DAY * 12), hoursSince: 54.5, daysSince: 12, ratio: 1.09, due: true,
        log: [{ id: 'l1', at: iso(DAY * 61), hours: 212, note: '' }, { id: 'l2', at: iso(DAY * 36), hours: 268, note: 'Isopropanol, PETG' }, { id: 'l3', at: iso(DAY * 12), hours: 331, note: '' }] },
      { id: 'mt2', printerId: 'pr1', name: 'Düse prüfen und reinigen', everyHours: 200, everyDays: null, doneAt: iso(DAY * 30), hoursSince: 121, daysSince: 30, ratio: 0.605, due: false,
        log: [{ id: 'l4', at: iso(DAY * 30), hours: 264, note: '0.4 mm' }] },
      { id: 'mt3', printerId: 'pr1', name: 'Trockenmittel im AMS prüfen', everyHours: null, everyDays: 30, doneAt: iso(DAY * 9), hoursSince: 40, daysSince: 9, ratio: 0.3, due: false },
    ],
  }
  // Ein paar Spulen sind schon länger offen, damit „Trocknen empfohlen“ sichtbar wird
  for (const s of state.spools.slice(0, 4)) s.openedAt = iso(DAY * (40 + s.number * 3)).slice(0, 10)

  let pct = 47
  let upd: UpdateInfo = { current: '0.2.0', state: 'current', latest: null, news: [], signed: false, canInstall: false,
    checkedAt: new Date(Date.now() - 3600_000).toISOString(), error: null, got: 0, total: 0, page: 'https://github.com/',
    ffmpeg: { current: '9.1-essentials_build', source: 'bundled', state: 'current', latest: null, error: null, got: 0, total: 0 } }
  const ffInstalled = [{ path: 'C:\\Users\\Benutzer\\AppData\\Local\\Microsoft\\WinGet\\Packages\\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\\ffmpeg-8.0.1-full_build\\bin\\ffmpeg.exe', version: '8.0.1-full_build-www.gyan.dev', source: 'system' as const }]
  const ffOwn = { path: 'C:\\Users\\Benutzer\\AppData\\Local\\Materialmanager\\ffmpeg\\9.1-essentials_build\\ffmpeg.exe', version: '9.1-essentials_build', source: 'bundled' as const }
  setInterval(() => {
    pct = Math.min(99, pct + 0.2)
    dispatch('printer.status', printer(pct))
    for (const p of others(pct)) dispatch('printer.status', p)
  }, 2500)

  const info: AppInfo = {
    version: '0.2.0', dataFile: 'C:\\Users\\Benutzer\\AppData\\Roaming\\Materialmanager\\daten.json', dataFolder: 'C:\\Users\\Benutzer\\AppData\\Roaming\\Materialmanager',
    backups: 'C:\\Users\\Benutzer\\AppData\\Roaming\\Materialmanager\\Sicherungen',
    recordDir: 'C:\\Users\\Benutzer\\Videos\\Materialmanager Aufnahmen', timelapseDir: 'C:\\Users\\Benutzer\\Videos\\Materialmanager Zeitraffer',
    hms: { count: 2423, version: 20261201 }, slicer: 'C:\\Program Files\\Bambu Studio\\bambu-studio.exe', ffmpeg: null,
    catalog: {
      materials: [
        ['PLA', 'PLA', 1.24, 190, 230, 35, 65, 'GFL99', 50, 8], ['PLA+', 'PLA', 1.24, 200, 230, 50, 65, 'GFL99', 50, 8],
        ['PETG', 'PETG', 1.27, 230, 260, 70, 80, 'GFG99', 65, 8], ['PETG-CF', 'PETG', 1.3, 240, 270, 70, 80, 'GFG99', 65, 8],
        ['ABS', 'ABS', 1.04, 240, 270, 90, 100, 'GFB99', 80, 8], ['ASA', 'ASA', 1.07, 240, 270, 90, 100, 'GFB98', 80, 8],
        ['TPU', 'TPU', 1.21, 220, 240, 30, 35, 'GFU99', 70, 8], ['PA6-CF', 'PA', 1.12, 260, 290, 90, 100, 'GFN99', 80, 12],
        ['PC', 'PC', 1.2, 260, 290, 100, 110, 'GFC99', 80, 8], ['PVA', 'PVA', 1.23, 210, 230, 45, 60, 'GFS99', 50, 8],
      ].map(([name, family, density, nozzleMin, nozzleMax, bedMin, bedMax, genericIdx, dryTemp, dryHours]) => ({
        name, family, density, nozzleMin, nozzleMax, bedMin, bedMax, genericIdx, dryTemp, dryHours, note: '',
      })) as AppInfo['catalog']['materials'],
    },
  }

  const roots = (): RootInfo[] => [
    { id: 'lib1', name: '3D-Druck', path: LIB, kind: 'library', exists: true, count: MODELS.length },
    { id: 'queue', name: 'Warteschlange', path: QDIR, kind: 'queue', exists: true, count: QUEUE.length },
    { id: 'archive', name: 'Gedruckt', path: ADIR, kind: 'archive', exists: true, count: 14 },
  ]

  function list(path: string): Listing {
    const p = path || LIB
    const rel = p.slice(LIB.length).replace(/^\\/, '')
    const crumbs = [{ name: '3D-Druck', path: LIB }, ...(rel ? rel.split('\\').map((n, i, a) => ({ name: n, path: LIB + '\\' + a.slice(0, i + 1).join('\\') })) : [])]
    if (p === QDIR) return { path: p, folders: [], files: QUEUE.map((n) => entry(n, QDIR, 'queue')), crumbs, location: 'queue' }
    if (p === ADIR) return { path: p, folders: [folder('2026-12', ADIR, 9), folder('2026-11', ADIR, 5)], files: [], crumbs, location: 'archive' }
    if (p.startsWith(ADIR)) return { path: p, folders: [], files: MODELS.slice(0, 6).map((m) => entry(m[0], p, 'archive')), crumbs, location: 'archive' }
    if (rel === '') {
      return {
        path: p, crumbs, location: 'library',
        folders: [folder('3d Druck', LIB, 7), folder('CNC', LIB, 3), folder('Warteschlange', LIB, QUEUE.length), folder('Archiv', LIB, 14)],
        files: [entry('Topfuntersetzer Hexagon.stl', LIB, 'library'), entry('Figur Ritter.3mf', LIB, 'library')],
      }
    }
    return { path: p, crumbs, location: 'library', folders: [], files: MODELS.filter((m) => m[1] === rel).map((m) => entry(m[0], p, 'library')) }
  }

  const CHECK: [string, string, 'ok' | 'warn' | 'bad' | 'skip', string][] = [
    ['net', 'Netzwerk', 'ok', 'Status (8883) offen, Speicher (990) offen, Kamera (322) offen'],
    ['mqtt', 'Statusmeldungen', 'ok', 'Der Drucker meldet sich.'],
    ['fields', 'Angaben zum Druck', 'ok', 'Zustand RUNNING, Firmware 01.00.02.00'],
    ['cmd', 'Befehle', 'ok', 'Der Drucker nimmt Befehle an.'],
    ['ams', 'AMS', 'ok', 'AMS 3H: 9 Fächer, 9 belegt, 9 mit RFID'],
    ['nozzles', 'Düsen', 'warn', 'Düse 1: 0.4 mm, hardened_steel; Düse 2: Größe unbekannt'],
    ['ftp', 'Speicher', 'ok', 'Lesbar, 14 Einträge, Ordner für Zeitraffer vorhanden'],
    ['cam', 'Kamera', 'ok', 'Bild empfangen (212 KB)'],
  ]
  let logging = false
  const handlers: Record<string, (p: any) => any> = {
    'printer.check': async (p) => {
      const all = CHECK.map(([id, title, state, text]) => ({ id, title, state, text }))
      for (const step of all) {
        await new Promise((r) => setTimeout(r, 350))
        dispatch('check.step', { id: p.id, step })
      }
      return all
    },
    'printer.checkSave': () => 'C:\\Users\\Benutzer\\Desktop\\Druckertest.zip',
    'printer.checkReveal': () => null,
    'printer.log': (p) => ({ active: (logging = !!p.on), exists: true, size: 1_840_000, at: iso(0) }),
    'printer.logInfo': () => ({ active: logging, exists: logging, size: 1_840_000, at: iso(0) }),
    'state.get': () => structuredClone(state),
    'app.info': () => info,
    'printers.status': () => [printer(pct), ...others(pct)],
    'files.roots': roots,
    'files.list': (p) => list(p.path),
    'files.search': (p) => MODELS.filter((m) => m[0].toLowerCase().includes(String(p.query).toLowerCase())).map((m) => entry(m[0], LIB + '\\' + m[1], 'library')),
    'files.details': (p) => {
      const name = String(p.path).split('\\').pop()!
      const e = entry(name, String(p.path).replace(/\\[^\\]+$/, ''), 'library')
      return { entry: e, info: e.info, jobs: jobs.filter((j) => j.name === name.replace(/\.3mf$/, '')).slice(0, 5), plateUrl: e.thumb }
    },
    'queue.list': () => QUEUE.map((n) => entry(n, QDIR, 'queue')),
    'downloads.list': (): DownloadsInfo => ({ folder: DLDIR, system: DLDIR, files: DOWNLOADS.map((n, i) => ({ ...entry(n, DLDIR, 'downloads'), modified: iso(3600000 * (i * 7 + 1)) })) }),
    'downloads.take': (p) => {
      for (const x of p.paths) {
        const i = DOWNLOADS.findIndex((n) => DLDIR + '\\' + n === x)
        if (i >= 0) DOWNLOADS.splice(i, 1)
      }
      setTimeout(() => dispatch('files.changed', [DLDIR]), 10)
      return p.paths
    },
    'brands.save': (p) => {
      const i = state.brands.findIndex((b) => b.name.toLowerCase() === String(p.oldName ?? '').toLowerCase())
      if (i >= 0) {
        for (const s of state.spools) if (s.brand === state.brands[i].name) s.brand = p.brand.name
        state.brands[i] = p.brand
      } else state.brands.push(p.brand)
      setTimeout(() => dispatch('store.changed', null), 10)
      return p.brand
    },
    'brands.favorite': (p) => {
      const b = state.brands.find((x) => x.name.toLowerCase() === String(p.name).toLowerCase())!
      b.favorite = p.favorite
      setTimeout(() => dispatch('store.changed', null), 10)
      return b
    },
    'brands.delete': (p) => {
      state.brands = state.brands.filter((b) => b.name !== p.name)
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'nozzles.save': (p) => {
      const n: Nozzle = p.nozzle
      const i = state.nozzles.findIndex((x) => x.id === n.id)
      if (i >= 0) state.nozzles[i] = n
      else for (let k = 0; k < (p.count || 1); k++) state.nozzles.push({ ...n, id: n.id + k, number: Math.max(0, ...state.nozzles.map((x) => x.number)) + 1 })
      setTimeout(() => dispatch('store.changed', null), 10)
      return [n]
    },
    'nozzles.install': (p) => {
      for (const x of state.nozzles) if (x.state === 'installed' && x.printerId === p.printerId && x.position.toLowerCase() === String(p.position).toLowerCase()) Object.assign(x, { state: 'used', printerId: null, installedAt: null })
      const n = state.nozzles.find((x) => x.id === p.id)!
      Object.assign(n, { state: 'installed', printerId: p.printerId, position: p.position, installedAt: new Date().toISOString() })
      setTimeout(() => dispatch('store.changed', null), 10)
      return n
    },
    'nozzles.remove': (p) => {
      const n = state.nozzles.find((x) => x.id === p.id)!
      Object.assign(n, { state: p.state, printerId: null, installedAt: null })
      setTimeout(() => dispatch('store.changed', null), 10)
      return n
    },
    'shopping.save': (p) => {
      const list = state.shopping ?? (state.shopping = [])
      const i = list.findIndex((x) => x.id === p.item.id)
      if (i >= 0) list[i] = p.item
      else list.push(p.item)
      setTimeout(() => dispatch('store.changed', null), 10)
      return p.item
    },
    'shopping.delete': (p) => {
      state.shopping = (state.shopping ?? []).filter((x) => !p.ids.includes(x.id))
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'shopping.status': (p) => {
      for (const x of state.shopping ?? []) if (p.ids.includes(x.id)) x.status = p.status
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'shopping.fromSpool': (p) => {
      const sp = state.spools.find((x) => x.id === p.id)!
      const item = { id: 'sh' + Date.now(), brand: sp.brand, material: sp.material, variant: sp.variant, colorName: sp.colorName, colors: [...sp.colors], mount: sp.mount ?? 'spool', netWeight: sp.netWeight, diameter: sp.diameter, quantity: 1, price: sp.price, shop: sp.shop, shopUrl: sp.shopUrl, article: '', priority: 'normal' as const, status: 'open' as const, notes: '', fromSpoolId: sp.id, createdAt: new Date().toISOString(), orderedAt: null, boughtAt: null }
      ;(state.shopping ?? (state.shopping = [])).push(item)
      setTimeout(() => dispatch('store.changed', null), 10)
      return item
    },
    'shopping.buy': (p) => {
      const x = (state.shopping ?? []).find((i) => i.id === p.id)!
      x.status = 'bought'
      x.boughtAt = new Date().toISOString()
      setTimeout(() => dispatch('store.changed', null), 10)
      return []
    },
    'emptySpools.save': (p) => {
      const list = state.emptySpools ?? (state.emptySpools = [])
      const i = list.findIndex((x) => x.id === p.item.id)
      if (i >= 0) list[i] = p.item
      else list.push(p.item)
      setTimeout(() => dispatch('store.changed', null), 10)
      return p.item
    },
    'emptySpools.delete': (p) => {
      state.emptySpools = (state.emptySpools ?? []).filter((x) => !p.ids.includes(x.id))
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'emptySpools.adjust': (p) => {
      const e = (state.emptySpools ?? []).find((x) => x.id === p.id)!
      e.count = Math.max(0, e.count + p.delta)
      setTimeout(() => dispatch('store.changed', null), 10)
      return e
    },
    'emptySpools.addBrand': (p) => {
      const e = { id: Math.random().toString(16).slice(2, 14), name: p.brand + ' Spule', brand: p.brand, kind: 'plastic' as const, weight: p.weight, reusable: true, count: 1, location: '', notes: '', updatedAt: new Date().toISOString() }
      ;(state.emptySpools ??= []).push(e)
      setTimeout(() => dispatch('store.changed', null), 10)
      return e
    },
    'emptySpools.keepFrom': () => null,
    'stocktake.start': (p) => { state.stocktake = { startedAt: new Date().toISOString(), location: p.location, items: [] }; setTimeout(() => dispatch('store.changed', null), 10); return state.stocktake },
    'stocktake.check': (p) => {
      const st = state.stocktake!, s = state.spools.find((x) => x.id === p.id)!
      let i = st.items.find((x) => x.spoolId === p.id)
      if (!i) st.items.push((i = { spoolId: p.id, at: '', weighed: false, before: s.remaining, after: 0, from: null }))
      if (p.gross != null) { s.remaining = Math.max(0, p.gross - s.spoolWeight); i.weighed = true }
      if (st.location && s.location !== st.location) { i.from = s.location; s.location = st.location }
      i.after = s.remaining
      i.at = new Date().toISOString()
      setTimeout(() => dispatch('store.changed', null), 10)
      return i
    },
    'stocktake.uncheck': (p) => { state.stocktake!.items = state.stocktake!.items.filter((x) => x.spoolId !== p.id); setTimeout(() => dispatch('store.changed', null), 10); return null },
    'stocktake.finish': (p) => { for (const s of state.spools) if (p.archive.includes(s.id)) s.status = 'archived'; state.stocktake = null; setTimeout(() => dispatch('store.changed', null), 10); return null },
    'nozzles.delete': (p) => {
      state.nozzles = state.nozzles.filter((x) => !p.ids.includes(x.id))
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'printer.files': () => [
      { path: '/cache', name: 'cache', isDir: true, size: 0, modified: null },
      { path: '/timelapse', name: 'timelapse', isDir: true, size: 0, modified: null },
      { path: '/Drache v2.3mf', name: 'Drache v2.3mf', isDir: false, size: 4200000, modified: iso(3600000 * 4) },
      { path: '/Gridfinity Box 2x3.3mf', name: 'Gridfinity Box 2x3.3mf', isDir: false, size: 820000, modified: iso(DAY * 3) },
    ],
    'settings.save': (p) => {
      const { changed: _changed, ...settings } = p
      state.settings = settings
      return null
    },
    'spools.save': (p: Spool) => {
      const i = state.spools.findIndex((s) => s.id === p.id)
      if (i >= 0) state.spools[i] = p
      else state.spools.push({ ...p, number: Math.max(0, ...state.spools.map((s) => s.number)) + 1 })
      if (p.brand.trim() && !state.brands.some((b) => b.name.toLowerCase() === p.brand.trim().toLowerCase())) state.brands.push({ name: p.brand.trim(), url: '', notes: '', sorts: [] })
      setTimeout(() => dispatch('store.changed', null), 10)
      return p
    },
    'spools.dry': (p) => {
      const s = state.spools.find((x) => x.id === p.id)!
      s.dryings = [...(s.dryings ?? []), { at: new Date().toISOString().slice(0, 19), temp: p.temp, hours: p.hours, note: p.note }]
      s.driedAt = new Date().toISOString().slice(0, 10)
      setTimeout(() => dispatch('store.changed', null), 10)
      return s
    },
    'jobs.ended': (p) => {
      const j = state.jobs.find((x) => x.id === p.id)
      if (j) Object.assign(j, { endOpen: false, result: p.finished ? 'finished' : 'cancelled' })
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'jobs.rate': (p) => {
      const j = state.jobs.find((x) => x.id === p.id)
      if (j) j.rating = p.rating
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'jobs.reason': (p) => {
      const j = state.jobs.find((x) => x.id === p.id)!
      j.failReason = p.reason || null
      if (p.reason && j.result === 'finished') j.rating = 'bad'
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'jobs.test': (p) => {
      const j = state.jobs.find((x) => x.id === p.id)
      if (j) j.test = p.test
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'printers.find': () => new Promise((r) => setTimeout(() => r([
      { ip: '192.168.1.60', serial: '31B8BP000000000', name: 'H3C Werkstatt' },
      { ip: '192.168.1.74', serial: '01P00A000000000', name: 'P1S Keller' },
    ]), 600)),
    'maint.note': (p) => {
      const e = state.maintenance!.find((x) => x.id === p.id)?.log?.find((x) => x.id === p.entry)
      if (e) e.note = p.note
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'maint.undo': (p) => {
      const m = state.maintenance!.find((x) => x.id === p.id)
      if (m) m.log = m.log?.filter((x) => x.id !== p.entry)
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'maint.done': (p) => {
      const m = state.maintenance!.find((x) => x.id === p.id)!
      m.log = [...(m.log ?? []), { id: id(), at: new Date().toISOString(), hours: 385, note: '' }]
      Object.assign(m, { doneAt: new Date().toISOString(), hoursSince: 0, daysSince: 0, ratio: 0, due: false })
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'spools.delete': (p) => {
      state.spools = state.spools.filter((s) => !p.ids.includes(s.id))
      setTimeout(() => dispatch('store.changed', null), 10)
      return null
    },
    'update.status': () => upd,
    'update.check': async () => {
      upd = { ...upd, state: 'checking' }
      dispatch('update.changed', upd)
      await new Promise((r) => setTimeout(r, 900))
      upd = { ...upd, state: 'available', latest: '0.3.0', checkedAt: new Date().toISOString(), signed: true,
        news: ['Trocknungsprotokoll je Spule mit Erinnerung', 'Etiketten mit QR-Code direkt aus der Spulenliste', 'Kosten je Druck inklusive Strom'] }
      return upd
    },
    'update.install': () => ({ restarting: false, openedPage: true }),
    'ffmpeg.status': () => {
      const mode = state.settings.ffmpegMode
      const active = mode === 'custom' ? (ffInstalled.find((f) => f.path === state.settings.ffmpegPath) ?? null) : ffOwn
      return { mode, customPath: state.settings.ffmpegPath, active, own: ffOwn, installed: ffInstalled }
    },
    'ffmpeg.check': () => upd,
    'ffmpeg.install': () => upd,
    'app.changelog': () => [
      { version: '0.2.0', points: ['Programm-Update mit Changelog in den Einstellungen: Automatisch, Nur Hinweis oder Aus', 'Symbol im Infobereich mit Druckstatus, dazu Schließen und Minimieren in den Infobereich', 'Start mit Windows, auf Wunsch still im Hintergrund', 'Seitenleiste lässt sich einklappen und bleibt so'], fixes: [] },
      { version: '0.1.0', points: ['Erste Version: Spulen, Filament-Katalog mit Shop-Links, Dateien mit Vorschau, Warteschlange und Archiv, Drucker im LAN, Verlauf und Statistik'], fixes: [] },
    ],
    'window.reset': () => null,
    'app.quit': () => null,
    'autostart.state': () => ({ on: state.settings.autostart }),
    'dialog.folder': () => null,
    'dialog.file': () => null,
    'data.saveText': () => null,
    'data.readText': () => null,
    'push.test': () => ({ errors: [] }),
    'web.status': () => ({ running: state.settings.webEnabled, port: state.settings.webPort, urls: [`http://192.168.1.42:${state.settings.webPort}`], error: null }),
    'web.newPin': () => String(100000 + Math.floor(Math.random() * 900000)),
    'printer.applyK': () => null,
    'printer.learnK': () => 0.02,
    'printer.objects': () => ({ plate: 1, objects: ['Drache Körper', 'Flügel links', 'Flügel rechts', 'Schwanz', 'Sockel'].map((name, i) => ({ id: 100 + i * 17, name, skipped: false })) }),
    'printer.skip': () => null,
    'files.collections': () => ({ projects: [{ name: 'Weihnachten', count: 1 }, { name: 'Werkstatt-Ordnung', count: 3 }], tags: [{ name: 'Werkstatt', count: 3 }, { name: 'Geschenk', count: 1 }] }),
    'files.inCollection': (p) => MODELS.filter((_, i) => (p.project === 'Weihnachten' || p.tag === 'Geschenk' ? i === 3 : i % 4 === 1)).map((m) => entry(m[0], LIB + '\\' + m[1], 'library')),
    'files.notes': () => null,
    'files.renameCollection': () => null,
    'hms.refresh': () => ({ count: 2423 }),
    'backup.now': () => [info.backups],
    'record.cleanup': () => 0,
    'files.duplicates': () => [],
    'camera.photo': () => 'C:\\Users\\Benutzer\\Pictures\\Materialmanager\\H3C Werkstatt.jpg',
    'schedule.add': (p) => {
      const sp = { ...p, id: id(), state: 'waiting', error: null, createdAt: new Date().toISOString() }
      state.scheduled = [...(state.scheduled ?? []), sp]
      dispatch('store.changed', null)
      return sp
    },
    'schedule.plateClear': (p) => {
      state.scheduled = (state.scheduled ?? []).map((x) => (x.id === p.id ? { ...x, clearedAt: new Date().toISOString() } : x))
      dispatch('store.changed', null)
      return null
    },
    'schedule.remove': (p) => {
      state.scheduled = (state.scheduled ?? []).filter((x) => x.id !== p.id)
      dispatch('store.changed', null)
      return null
    },
    'data.exportJson': () => null,
  }

  return async (method: string, params: any) => {
    await new Promise((r) => setTimeout(r, 60))
    const h = handlers[method]
    if (h) return h(params)
    console.info('[Attrappe] ohne Wirkung:', method, params)
    return null
  }
}
