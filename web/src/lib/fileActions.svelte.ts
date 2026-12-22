import { app } from './state.svelte'
import { call } from './api'
import type { FileEntry, Spool } from './types'
import type { MenuItem } from './components/ContextMenu.svelte'
import { fileStem } from './util'

export const picker = $state<{ open: boolean; paths: string[]; copy: boolean; done?: () => void }>({ open: false, paths: [], copy: false })

export async function enqueue(paths: string[]) {
  const r = await app.run<string[]>('queue.add', { paths })
  if (r) app.toast(`${r.length === 1 ? 'Datei' : r.length + ' Dateien'} in der Warteschlange`, 'ok', { label: 'Anzeigen', run: () => app.go('queue') })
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
    if (s.archiveFolder && low.startsWith(s.archiveFolder.toLowerCase())) return 'im Archiv'
    if (s.queueFolder && low.startsWith(s.queueFolder.toLowerCase())) return 'in der Warteschlange'
    return 'in der Bibliothek'
  }
  const first = dups[0]
  const name = (p: string) => p.split(/[\\/]/).pop() ?? p
  const text = dups.length === 1
    ? `„${fileStem(name(first.path))}“ gibt es schon ${where(first.existing)}${name(first.existing) !== name(first.path) ? ` als „${name(first.existing)}“` : ''}.`
    : `${dups.length} Dateien gibt es schon mit gleichem Inhalt.`
  app.toast(text, 'warn', {
    label: dups.length === 1 ? 'Neue Kopie entfernen' : 'Neue Kopien entfernen',
    run: async () => {
      await app.run('files.delete', { paths: dups.map((d) => d.path) }, dups.length === 1 ? 'Kopie im Papierkorb' : 'Kopien im Papierkorb')
      app.filesVersion++
    },
  })
}

export async function archive(path: string) {
  const r = await app.run<string>('queue.archive', { path })
  if (r) app.toast('Ins Archiv gelegt', 'ok')
  return r
}

export async function rename(e: FileEntry) {
  const stemLen = e.isDir ? e.name.length : e.name.length - (e.ext.length ? e.ext.length + 1 : 0)
  const name = await app.prompt('Umbenennen', 'Neuer Name', e.name, 'Umbenennen', [0, Math.max(0, stemLen)])
  if (!name || name === e.name) return null
  return app.run<string>('files.rename', { path: e.path, name })
}

export async function remove(paths: string[]) {
  if (app.data.settings.confirmDelete) {
    const ok = await app.confirm(
      paths.length > 1 ? `${paths.length} Einträge löschen?` : 'Löschen?',
      'Die Dateien landen im Papierkorb von Windows und lassen sich dort wiederherstellen.',
      'In den Papierkorb',
      true,
    )
    if (!ok) return false
  }
  const r = await app.run('files.delete', { paths })
  return r !== undefined
}

export async function newFolder(parent: string) {
  const name = await app.prompt('Neuer Ordner', 'Name des Ordners', 'Neuer Ordner', 'Anlegen')
  if (name) await app.run('files.mkdir', { parent, name })
}

export function moveTo(paths: string[], copy = false, done?: () => void) {
  picker.open = true
  picker.paths = paths
  picker.copy = copy
  picker.done = done
}

export function canPrint(e: FileEntry) {
  return e.kind === '3mf' && !!e.info?.sliced
}

export function startPrint(path: string) {
  if (app.data.printers.length === 0) {
    app.toast('Noch kein Drucker eingerichtet', 'warn', { label: 'Einrichten', run: () => app.go('printers') })
    return
  }
  app.printDialog = { path }
}

export function fileMenu(e: FileEntry, selection: string[], opts: { onOpen?: () => void; onChanged?: () => void } = {}): MenuItem[] {
  const many = selection.length > 1
  const items: MenuItem[] = []
  if (e.isDir) {
    items.push({ label: 'Öffnen', icon: 'folder', run: opts.onOpen })
  } else {
    items.push({ label: 'Details', icon: 'eye', run: opts.onOpen, disabled: many })
    if (canPrint(e)) items.push({ label: 'Drucken …', icon: 'print', run: () => startPrint(e.path), disabled: many })
    if (e.kind === '3mf' || e.kind === 'stl' || e.kind === 'obj' || e.kind === 'step')
      items.push({ label: 'In Bambu Studio öffnen', icon: 'external', run: () => app.run('files.slicer', { path: e.path }), disabled: many })
    else items.push({ label: 'Mit Standardprogramm öffnen', icon: 'external', run: () => app.run('files.open', { path: e.path }), disabled: many })
    items.push({ sep: true })
    if (e.location !== 'queue') items.push({ label: many ? `${selection.length} in die Warteschlange` : 'In die Warteschlange', icon: 'queue', run: () => enqueue(selection) })
    if (e.location === 'queue') items.push({ label: 'Gedruckt: Verbrauch buchen …', icon: 'check', run: () => (app.bookDialog = { path: e.path }), disabled: many })
    if (e.location !== 'archive') items.push({ label: 'Ins Archiv', icon: 'archive', run: async () => { for (const p of selection) await archive(p); opts.onChanged?.() } })
  }
  items.push({ sep: true })
  items.push({ label: 'Umbenennen', icon: 'edit', hint: 'F2', run: async () => { await rename(e); opts.onChanged?.() }, disabled: many })
  items.push({ label: 'Verschieben nach …', icon: 'folder', run: () => moveTo(selection, false, opts.onChanged) })
  items.push({ label: 'Kopieren nach …', icon: 'copy', run: () => moveTo(selection, true, opts.onChanged) })
  items.push({ label: 'Im Explorer zeigen', icon: 'external', run: () => app.run('files.reveal', { path: e.path }), disabled: many })
  if (!e.isDir) {
    const fav = !!e.note?.favorite
    items.push({ label: fav ? 'Favorit entfernen' : 'Als Favorit merken', icon: 'star', run: async () => { await call('files.note', { path: e.path, favorite: !fav }); opts.onChanged?.() }, disabled: many })
    items.push({ label: many ? `Projekt für ${selection.length} festlegen …` : e.note?.project ? `Projekt: ${e.note.project} …` : 'Zu Projekt hinzufügen …', icon: 'folder2', run: async () => {
      const n = await app.prompt('Projekt', 'Name des Projekts; leer lassen nimmt die Datei aus dem Projekt', e.note?.project ?? '')
      if (n == null) return
      await app.run('files.notes', { paths: selection, project: n.trim() }, n.trim() ? `Im Projekt „${n.trim()}“` : 'Aus dem Projekt genommen')
      opts.onChanged?.()
    } })
    items.push({ label: many ? `Schlagwort für ${selection.length} …` : 'Schlagwort hinzufügen …', icon: 'tag', run: async () => {
      const n = await app.prompt('Schlagwort hinzufügen', 'z. B. Geschenk, Ersatzteil, Gridfinity', '')
      if (!n?.trim()) return
      await app.run('files.notes', { paths: selection, addTag: n.trim() }, `#${n.trim()} hinzugefügt`)
      opts.onChanged?.()
    } })
  }
  items.push({ sep: true })
  items.push({ label: many ? `${selection.length} löschen` : 'Löschen', icon: 'trash', danger: true, hint: 'Entf', run: async () => { if (await remove(selection)) opts.onChanged?.() } })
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
  const saved = await app.run<string | null>('data.saveText', { title: 'Filamentprofil speichern', filter: 'Bambu-Studio-Profil|*.json', name: profileFileName(s), content: json, bom: false })
  if (saved !== undefined && saved !== null)
    app.toast('Profil gespeichert. In Bambu Studio: Datei → Importieren → Konfiguration importieren.', 'ok')
}
