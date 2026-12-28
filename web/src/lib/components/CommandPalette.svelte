<script lang="ts">
  import { app, type Page } from '../state.svelte'
  import { call } from '../api'
  import Icon from './Icon.svelte'
  import SpoolGraphic from './SpoolGraphic.svelte'
  import type { FileEntry } from '../types'
  import { grams, pct, spoolTitle, debounce } from '../util'
  import { startPrint, canPrint } from '../fileActions.svelte'
  import { t } from '../i18n.svelte'

  let { onclose }: { onclose: () => void } = $props()

  interface Cmd {
    id: string
    group: string
    label: string
    hint?: string
    icon?: string
    spool?: { colors: string[]; pct: number; variant: string }
    keys?: string
    run: () => void
  }

  let q = $state('')
  let idx = $state(0)
  let files = $state<FileEntry[]>([])
  let input: HTMLInputElement
  let list: HTMLElement

  const pages: [Page, string, string, string?][] = [
    ['home', 'Übersicht', 'home', 'Strg+1'],
    ['spools', 'Spulen', 'spool', 'Strg+2'],
    ['shopping', 'Einkaufsliste', 'cart'],
    ['emptyspools', 'Leere Refill-Spulen', 'refill'],
    ['files', 'Archiv', 'archive', 'Strg+3'],
    ['queue', 'Warteschlange', 'queue'],
    ['downloads', 'Downloads', 'download'],
    ['printers', 'Drucker', 'printer', 'Strg+4'],
    ['history', 'Verlauf und Statistik', 'history', 'Strg+5'],
    ['nozzles', 'Düsen', 'nozzle', 'Strg+6'],
    ['settings', 'Einstellungen', 'settings', 'Strg+7'],
  ]
  const sections: [string, string, string][] = [
    ['look', 'Darstellung', 'Farbschema, Akzent, Größe, Sprache'],
    ['start', 'Start und Fenster', 'Autostart, Infobereich, Taskleiste'],
    ['lib', 'Bibliothek', 'Ordner, Warteschlange, Archiv, Downloads'],
    ['mat', 'Material', 'Warngrenze, Spulengewichte, Lagerorte'],
    ['print', 'Druck und Verbrauch', 'Buchen, K-Wert, Strompreis, Düse prüfen'],
    ['plan', 'Planung und Kosten', 'Zeitplan, Nachkauf-Prognose'],
    ['cam', 'Kamera und Aufnahmen', 'Video, Fotos, Zeitraffer'],
    ['notify', 'Hinweise', 'Ruhezeit, Teil kann runter'],
    ['push', 'Hinweise aufs Handy', 'Discord, ntfy, Telegram'],
    ['web', 'Handy im Heimnetz', 'Seite fürs Handy, PIN'],
    ['apps', 'Programme', 'Bambu Studio, ffmpeg'],
    ['data', 'Daten', 'Sicherung, Export'],
    ['update', 'Programm-Update', 'Version, Changelog'],
    ['about', 'Über Materialmanager', 'Version, Lizenz, GitHub, Fehler melden'],
  ]

  function settings(id: string) {
    app.settingsJump = id
    app.go('settings')
  }

  const base = $derived.by<Cmd[]>(() => {
    const c: Cmd[] = []
    for (const [p, label, icon, keys] of pages) c.push({ id: 'p:' + p, group: 'Gehe zu', label: t(label), icon, keys: keys ? t(keys) : undefined, run: () => app.go(p) })
    c.push(
      { id: 'a:spool', group: 'Aktion', label: t('Neue Spule anlegen'), icon: 'plus', run: () => app.newSpool() },
      { id: 'a:nozzle', group: 'Aktion', label: t('Neue Düse eintragen'), icon: 'nozzle', run: () => app.newNozzle() },
      ...([['dark', 'Dunkles Farbschema'], ['light', 'Helles Farbschema'], ['warm', 'Warmes Farbschema']] as const)
        .filter(([id]) => app.data.settings.theme !== id)
        .map(([id, label]) => ({ id: 'a:theme-' + id, group: 'Aktion', label: t(label), icon: 'sun', run: () => app.saveSettings({ theme: id }) }) as Cmd),
      { id: 'a:side', group: 'Aktion', label: t('Seitenleiste ein- oder ausklappen'), icon: 'sidebar', keys: t('Strg+B'), run: () => app.saveSettings({ sidebarCollapsed: !app.data.settings.sidebarCollapsed }) },
      { id: 'a:backup', group: 'Aktion', label: t('Jetzt sichern'), icon: 'save', run: () => app.run('backup.now', {}, t('Gesichert')) },
      { id: 'a:update', group: 'Aktion', label: t('Nach Updates suchen'), icon: 'refresh', run: () => { app.run('update.check'); settings('update') } },
      { id: 'a:gh', group: 'Aktion', label: t('Materialmanager auf GitHub öffnen'), icon: 'github', run: () => call('app.openUrl', { url: 'https://github.com/Hiarni/Materialmanager' }) },
      { id: 'a:bug', group: 'Aktion', label: t('Fehler melden'), hint: t('Issue auf GitHub'), icon: 'bug', run: () => call('app.openUrl', { url: 'https://github.com/Hiarni/Materialmanager/issues/new' }) },
      { id: 'a:quit', group: 'Aktion', label: t('Programm beenden'), icon: 'power', run: () => call('app.quit') },
    )
    for (const p of app.printerList) {
      if (p.link !== 'online' || !p.caps.control) continue
      if (p.stage === 'RUNNING') c.push({ id: 'pp:' + p.id, group: 'Drucker', label: t('{name}: Pause', { name: p.name }), icon: 'pause', run: () => app.run('printer.cmd', { id: p.id, cmd: 'pause' }) })
      if (p.stage === 'PAUSE') c.push({ id: 'pr:' + p.id, group: 'Drucker', label: t('{name}: Fortsetzen', { name: p.name }), icon: 'play', run: () => app.run('printer.cmd', { id: p.id, cmd: 'resume' }) })
      if (p.caps.light) c.push({ id: 'pl:' + p.id, group: 'Drucker', label: p.light ? t('{name}: Licht aus', { name: p.name }) : t('{name}: Licht an', { name: p.name }), icon: 'sun', run: () => app.run('printer.cmd', { id: p.id, cmd: 'light', on: !p.light }) })
    }
    for (const [id, label, hint] of sections) c.push({ id: 's:' + id, group: 'Einstellungen', label: t(label), hint: t(hint), icon: 'settings', run: () => settings(id) })
    return c
  })

  const norm = (s: string) => s.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '')

  /** Alle Wörter müssen vorkommen; Treffer am Wortanfang zählen mehr. */
  function score(text: string, words: string[]): number {
    const tx = norm(text)
    let s = 0
    for (const w of words) {
      const i = tx.indexOf(w)
      if (i < 0) return -1
      s += i === 0 ? 3 : /\s|#/.test(tx[i - 1]) ? 2 : 1
    }
    return s
  }

  const results = $derived.by<Cmd[]>(() => {
    const words = norm(q).split(/\s+/).filter(Boolean)
    if (!words.length) return base.filter((c) => c.group === 'Gehe zu' || c.group === 'Aktion' || c.group === 'Drucker')
    const out: { c: Cmd; s: number }[] = []
    for (const c of base) {
      const s = score(`${c.label} ${c.hint ?? ''}`, words)
      if (s >= 0) out.push({ c, s: s + (c.group === 'Gehe zu' ? 1 : 0) })
    }
    for (const sp of app.data.spools) {
      const text = `#${sp.number} ${sp.brand} ${spoolTitle(sp)} ${sp.colorName} ${t(sp.colorName)} ${sp.location} ${sp.tags.join(' ')}`
      const s = score(text, words)
      if (s < 0) continue
      out.push({
        s: s - (sp.status === 'active' ? 0 : 2),
        c: {
          id: 'sp:' + sp.id, group: 'Spulen', label: `#${sp.number} ${t(sp.colorName)}`,
          hint: `${[sp.brand, spoolTitle(sp)].filter(Boolean).join(' ')}, ${grams(sp.remaining)}${sp.status !== 'active' ? t(' (archiviert)') : ''}`,
          spool: { colors: sp.colors, pct: pct(sp), variant: sp.variant }, run: () => app.openSpool(sp.id),
        },
      })
    }
    for (const f of files) {
      out.push({
        s: 1,
        c: {
          id: 'f:' + f.path, group: 'Dateien', label: f.name.replace(/\.gcode\.3mf$|\.3mf$|\.b?gcode$/i, ''), icon: f.location === 'queue' ? 'queue' : 'file',
          hint: f.location === 'queue' ? t('in der Warteschlange') : f.path.split(/[\\/]/).slice(-2, -1)[0],
          run: () => { app.go(f.location === 'queue' ? 'queue' : 'files'); app.fileDrawer = f.path },
        },
      })
      if (canPrint(f) && score(f.name, words) >= 0)
        out.push({ s: 0, c: { id: 'fp:' + f.path, group: 'Dateien', label: t('{name} drucken …', { name: f.name.replace(/\.gcode\.3mf$|\.3mf$|\.b?gcode$/i, '') }), icon: 'print', run: () => startPrint(f.path) } })
    }
    const order = ['Gehe zu', 'Aktion', 'Drucker', 'Spulen', 'Dateien', 'Einstellungen']
    return out.sort((a, b) => order.indexOf(a.c.group) - order.indexOf(b.c.group) || b.s - a.s).map((x) => x.c).slice(0, 60)
  })

  const searchFiles = debounce(async (text: string) => {
    if (text.trim().length < 2) { files = []; return }
    try {
      const r = await call<FileEntry[]>('files.search', { query: text.trim(), kind: null, from: 'palette' })
      if (text === q) files = r.slice(0, 8)
    } catch { if (text === q) files = [] }
  }, 200)

  $effect(() => {
    // Alte Treffer sofort weg, sonst öffnet Enter noch die Datei der vorigen Eingabe
    files = []
    searchFiles(q)
    idx = 0
  })

  $effect(() => {
    input?.focus()
  })

  $effect(() => {
    idx
    list?.querySelector('.on')?.scrollIntoView({ block: 'nearest' })
  })

  function runAt(i: number) {
    const c = results[i]
    if (!c) return
    onclose()
    c.run()
  }

  function key(e: KeyboardEvent) {
    if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); onclose() }   // sonst schließt das Seitenfenster dahinter mit
    else if (e.key === 'ArrowDown') { e.preventDefault(); idx = Math.min(results.length - 1, idx + 1) }
    else if (e.key === 'ArrowUp') { e.preventDefault(); idx = Math.max(0, idx - 1) }
    else if (e.key === 'PageDown') { e.preventDefault(); idx = Math.min(results.length - 1, idx + 8) }
    else if (e.key === 'PageUp') { e.preventDefault(); idx = Math.max(0, idx - 8) }
    else if (e.key === 'Enter') { e.preventDefault(); runAt(idx) }
  }
</script>

<!-- Esc auch, wenn nach einem Klick ins Leere nichts den Fokus hat, und vor dem Fenster dahinter -->
<svelte:window onkeydowncapture={(e) => e.key === 'Escape' && key(e)} />

<!-- svelte-ignore a11y_no_static_element_interactions -->
<div class="cp-back" onmousedown={(e) => e.target === e.currentTarget && onclose()} onkeydown={key}>
  <div class="cp" role="dialog" aria-label={t('Befehle und Suche')}>
    <div class="cp-in">
      <Icon name="search" size={18} />
      <input bind:this={input} bind:value={q} placeholder={t('Seite, Spule, Datei oder Einstellung …')} aria-label={t('Suchen')} spellcheck="false" />
      <span class="kbd">Esc</span>
    </div>
    <ul class="cp-list" bind:this={list} role="listbox">
      {#each results as c, i (c.id)}
        {#if i === 0 || results[i - 1].group !== c.group}<li class="cp-g" role="presentation">{t(c.group)}</li>{/if}
        <li role="option" aria-selected={i === idx}>
          <button class:on={i === idx} onmouseenter={() => (idx = i)} onclick={() => runAt(i)}>
            {#if c.spool}<SpoolGraphic colors={c.spool.colors} pct={c.spool.pct} size={24} variant={c.spool.variant} />
            {:else}<span class="ic"><Icon name={c.icon ?? 'right'} size={16} /></span>{/if}
            <span class="lb ellipsis">{c.label}</span>
            {#if c.hint}<span class="ht ellipsis">{c.hint}</span>{/if}
            {#if c.keys}<span class="kbd">{c.keys}</span>{/if}
          </button>
        </li>
      {:else}
        <li class="cp-empty">{t('Nichts gefunden für „{q}“.', { q })}</li>
      {/each}
    </ul>
    <div class="cp-foot"><span class="kbd">↑</span><span class="kbd">↓</span> {t('wählen')} <span class="kbd">Enter</span> {t('ausführen')} <span class="grow"></span> <span class="kbd">{t('Strg')}</span>+<span class="kbd">K</span> {t('öffnet die Suche überall')}</div>
  </div>
</div>

<style>
  .cp-back {
    position: fixed;
    inset: 0;
    z-index: 200;
    background: rgba(8, 10, 14, 0.45);
    display: flex;
    justify-content: center;
    align-items: flex-start;
    padding-top: 12vh;
  }
  .cp {
    width: min(640px, calc(100vw - 40px));
    max-height: 70vh;
    display: flex;
    flex-direction: column;
    background: var(--panel);
    border: 1px solid var(--line);
    border-radius: 14px;
    box-shadow: 0 24px 60px rgba(0, 0, 0, 0.4);
    overflow: hidden;
  }
  .cp-in {
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 14px 16px;
    border-bottom: 1px solid var(--line);
    color: var(--muted);
  }
  .cp-in input {
    flex: 1;
    border: 0;
    outline: 0;
    background: none;
    color: var(--text);
    font: inherit;
    font-size: 16px;
  }
  .cp-list {
    list-style: none;
    margin: 0;
    padding: 6px;
    overflow: auto;
  }
  .cp-g {
    padding: 10px 10px 4px;
    font-size: 11.5px;
    font-weight: 600;
    color: var(--faint);
  }
  .cp-list button {
    width: 100%;
    display: flex;
    align-items: center;
    gap: 10px;
    padding: 7px 10px;
    border: 0;
    border-radius: 8px;
    background: none;
    color: var(--text);
    font: inherit;
    text-align: left;
    cursor: pointer;
  }
  .cp-list button.on {
    background: var(--accent-soft);
  }
  .ic {
    width: 24px;
    display: grid;
    place-items: center;
    color: var(--muted);
  }
  .on .ic {
    color: var(--accent-text);
  }
  .lb {
    flex: 0 1 auto;
    font-weight: 540;
  }
  .ht {
    flex: 1;
    color: var(--muted);
    font-size: 13px;
  }
  .cp-empty {
    padding: 18px 12px;
    color: var(--muted);
  }
  .cp-foot {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 8px 14px;
    border-top: 1px solid var(--line);
    font-size: 12px;
    color: var(--faint);
  }
  .kbd {
    font-size: 11px;
  }
</style>
