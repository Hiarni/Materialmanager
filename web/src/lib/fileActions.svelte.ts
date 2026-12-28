import { printable, slicerName } from './printers'
import { app } from './state.svelte'
import { call } from './api'
import type { FileEntry, Spool } from './types'
import type { MenuItem } from './components/ContextMenu.svelte'
import { fileStem } from './util'
import { t, tn } from './i18n.svelte'

export const picker = $state<{ open: boolean; paths: string[]; copy: boolean; done?: () => void }>({ open: false, paths: [], copy: false })

export async function enqueue(paths: string[]) {
  const r = await app.run<string[]>('queue.add', { paths })
  if (r) app.toast(tn(r.length, 'Datei in der Warteschlange', '{n} Dateien in der Warteschlange'), 'ok', { label: t('Anzeigen'), run: () => app.go('queue') })
}

/**
 * Nach dem Übernehmen von außen (Ablegen, Downloads): gibt es die Datei schon mit gleichem Inhalt?
 * Dann ein Hinweis mit „Neue Kopie entfernen“; die vorhandene Datei bleibt immer.
 */
export async function reportDuplicates(paths: string[]) {
  if (!app.data.settings.duplicateCheck || !paths.length) return
  let dups: { path: string; existing: string }[] = []
  try {
    dups = await call('files.duplicates', { paths })
  } catch {
    return
  }
  if (!dups.length) return
  const where = (p: string) => {
    const s = app.data.settings
    const low = p.toLowerCase()
    if (s.archiveFolder && low.startsWith(s.archiveFolder.toLowerCase())) return t('im Archiv')
    if (s.queueFolder && low.startsWith(s.queueFolder.toLowerCase())) return t('in der Warteschlange')
    return t('in der Bibliothek')
  }
  const first = dups[0]
  const name = (p: string) => p.split(/[\\/]/).pop() ?? p
  const vars = { name: fileStem(name(first.path)), where: where(first.existing), other: name(first.existing) }
  const text = dups.length === 1
    ? name(first.existing) !== name(first.path)
      ? t('„{name}“ gibt es schon {where} als „{other}“.', vars)
      : t('„{name}“ gibt es schon {where}.', vars)
    : t('{n} Dateien gibt es schon mit gleichem Inhalt.', { n: dups.length })
  app.toast(text, 'warn', {
    label: dups.length === 1 ? t('Neue Kopie entfernen') : t('Neue Kopien entfernen'),
    run: async () => {
      const paths = dups.map((d) => d.path)
      const net = await onNetwork(paths)
      if (net && !(await confirmPermanent(paths.length))) return
      await app.run('files.delete', { paths }, net ? (paths.length === 1 ? t('Kopie gelöscht') : t('Kopien gelöscht')) : paths.length === 1 ? t('Kopie im Papierkorb') : t('Kopien im Papierkorb'))
      app.filesVersion++
    },
  })
}

export async function archive(path: string) {
  const r = await app.run<string>('queue.archive', { path })
  if (r) app.toast(t('Ins Archiv gelegt'), 'ok')
  return r
}

export async function rename(e: FileEntry) {
  const stemLen = e.isDir ? e.name.length : e.name.length - (e.ext.length ? e.ext.length + 1 : 0)
  const name = await app.prompt(t('Umbenennen'), t('Neuer Name'), e.name, t('Umbenennen'), [0, Math.max(0, stemLen)])
  if (!name || name === e.name) return null
  return app.run<string>('files.rename', { path: e.path, name })
}

/** Liegt etwas auf einem Netzlaufwerk, USB-Stick oder einer SD-Karte? Dort gibt es keinen Papierkorb. */
async function onNetwork(paths: string[]) {
  return call<boolean>('files.onNetwork', { paths }).catch(() => false)
}

function confirmPermanent(n: number) {
  return app.confirm(
    n > 1 ? t('{n} Einträge endgültig löschen?', { n }) : t('Endgültig löschen?'),
    t('Die Dateien liegen auf einem Netzlaufwerk oder Wechseldatenträger. Dort gibt es keinen Papierkorb, sie lassen sich nicht wiederherstellen.'),
    t('Endgültig löschen'),
    true,
  )
}

export async function remove(paths: string[]) {
  // Auf dem NAS immer nachfragen, auch wenn Rückfragen abgeschaltet sind: dort ist Löschen endgültig
  if (await onNetwork(paths)) {
    if (!(await confirmPermanent(paths.length))) return false
  } else if (app.data.settings.confirmDelete) {
    const ok = await app.confirm(
      paths.length > 1 ? t('{n} Einträge löschen?', { n: paths.length }) : t('Löschen?'),
      t('Die Dateien landen im Papierkorb von Windows und lassen sich dort wiederherstellen.'),
      t('In den Papierkorb'),
      true,
    )
    if (!ok) return false
  }
  const r = await app.run('files.delete', { paths })
  return r !== undefined
}

export async function newFolder(parent: string) {
  const name = await app.prompt(t('Neuer Ordner'), t('Name des Ordners'), t('Neuer Ordner'), t('Anlegen'))
  if (name) await app.run('files.mkdir', { parent, name })
}

export function moveTo(paths: string[], copy = false, done?: () => void) {
  picker.open = true
  picker.paths = paths
  picker.copy = copy
  picker.done = done
}

export function canPrint(e: FileEntry) {
  return printable(e, app.data.printers)
}

export function startPrint(path: string) {
  if (app.data.printers.length === 0) {
    app.toast(t('Noch kein Drucker eingerichtet'), 'warn', { label: t('Einrichten'), run: () => app.go('printers') })
    return
  }
  app.printDialog = { path }
}

export function fileMenu(e: FileEntry, selection: string[], opts: { onOpen?: () => void; onChanged?: () => void } = {}): MenuItem[] {
  const many = selection.length > 1
  const items: MenuItem[] = []
  if (e.isDir) {
    items.push({ label: t('Öffnen'), icon: 'folder', run: opts.onOpen })
  } else {
    items.push({ label: t('Details'), icon: 'eye', run: opts.onOpen, disabled: many })
    if (canPrint(e)) items.push({ label: t('Drucken …'), icon: 'print', run: () => startPrint(e.path), disabled: many })
    if (e.kind === '3mf' || e.kind === 'stl' || e.kind === 'obj' || e.kind === 'step')
      items.push({ label: t('In {slicer} öffnen', { slicer: slicerName(app.data.settings.slicerPath) }), icon: 'external', run: () => app.run('files.slicer', { path: e.path }), disabled: many })
    else items.push({ label: t('Mit Standardprogramm öffnen'), icon: 'external', run: () => app.run('files.open', { path: e.path }), disabled: many })
    items.push({ sep: true })
    if (e.location !== 'queue') items.push({ label: many ? t('{n} in die Warteschlange', { n: selection.length }) : t('In die Warteschlange'), icon: 'queue', run: () => enqueue(selection) })
    if (e.location === 'queue') items.push({ label: t('Gedruckt: Verbrauch buchen …'), icon: 'check', run: () => (app.bookDialog = { path: e.path }), disabled: many })
    if (e.location !== 'archive') items.push({ label: t('Ins Archiv'), icon: 'archive', run: async () => { for (const p of selection) await archive(p); opts.onChanged?.() } })
  }
  items.push({ sep: true })
  items.push({ label: t('Umbenennen'), icon: 'edit', hint: 'F2', run: async () => { await rename(e); opts.onChanged?.() }, disabled: many })
  items.push({ label: t('Verschieben nach …'), icon: 'folder', run: () => moveTo(selection, false, opts.onChanged) })
  items.push({ label: t('Kopieren nach …'), icon: 'copy', run: () => moveTo(selection, true, opts.onChanged) })
  items.push({ label: t('Im Explorer zeigen'), icon: 'external', run: () => app.run('files.reveal', { path: e.path }), disabled: many })
  if (!e.isDir) {
    const fav = !!e.note?.favorite
    items.push({ label: fav ? t('Favorit entfernen') : t('Als Favorit merken'), icon: 'star', run: async () => { await app.run('files.note', { path: e.path, favorite: !fav }); opts.onChanged?.() }, disabled: many })
    items.push({ label: many ? t('Projekt für {n} festlegen …', { n: selection.length }) : e.note?.project ? t('Projekt: {name} …', { name: e.note.project }) : t('Zu Projekt hinzufügen …'), icon: 'folder2', run: async () => {
      const n = await app.prompt(t('Projekt'), t('Name des Projekts; leer lassen nimmt die Datei aus dem Projekt'), e.note?.project ?? '', t('Speichern'), undefined, true)
      if (n == null) return
      await app.run('files.notes', { paths: selection, project: n.trim() }, n.trim() ? t('Im Projekt „{name}“', { name: n.trim() }) : t('Aus dem Projekt genommen'))
      opts.onChanged?.()
    } })
    items.push({ label: many ? t('Schlagwort für {n} …', { n: selection.length }) : t('Schlagwort hinzufügen …'), icon: 'tag', run: async () => {
      const n = await app.prompt(t('Schlagwort hinzufügen'), t('z. B. Geschenk, Ersatzteil, Gridfinity'), '')
      if (!n?.trim()) return
      await app.run('files.notes', { paths: selection, addTag: n.trim() }, t('#{tag} hinzugefügt', { tag: n.trim() }))
      opts.onChanged?.()
    } })
  }
  items.push({ sep: true })
  items.push({ label: many ? t('{n} löschen', { n: selection.length }) : t('Löschen'), icon: 'trash', danger: true, hint: 'Entf', run: async () => { if (await remove(selection)) opts.onChanged?.() } })
  return items
}

export function displayName(e: FileEntry) {
  return e.isDir ? e.name : fileStem(e.name)
}

/** Filamentprofil einer Spule für Bambu Studio / OrcaSlicer speichern. */
export async function exportStudioProfile(s: Spool) {
  const { studioProfile, profileFileName } = await import('./studio')
  const { nozzleOf, savedK } = await import('./insights')
  const mat = app.info?.catalog.materials.find((m) => m.name.toLowerCase() === s.material.trim().toLowerCase())
  const p = app.data.printers[0]
  const k = p ? savedK(s, p.id, nozzleOf(app.printers[p.id]))?.k ?? null : null
  const json = JSON.stringify(studioProfile(s, mat, { k }), null, 4)
  const saved = await app.run<string | null>('data.saveText', { title: t('Filamentprofil speichern'), filter: t('Bambu-Studio-Profil') + '|*.json', name: profileFileName(s), content: json, bom: false })
  if (saved !== undefined && saved !== null)
    app.toast(t('Profil gespeichert. In Bambu Studio: Datei → Importieren → Konfiguration importieren.'), 'ok')
}
