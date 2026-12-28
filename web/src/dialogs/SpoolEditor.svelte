<script lang="ts">
  import PriceHint from '../lib/components/PriceHint.svelte'
  import { app, brandWeight } from '../lib/state.svelte'
  import { call } from '../lib/api'
  import Modal from '../lib/components/Modal.svelte'
  import Icon from '../lib/components/Icon.svelte'
  import { isBambu } from '../lib/printers'
  import SpoolGraphic from '../lib/components/SpoolGraphic.svelte'
  import BrandPicker from '../lib/components/BrandPicker.svelte'
  import { emptyFor, ownSpelling } from '../lib/brands'
  import FilamentPicker from '../lib/components/FilamentPicker.svelte'
  import { shopUrlFor, VARIANTS, type CatalogEntry } from '../lib/filaments'
  import type { Spool } from '../lib/types'
  import { NAMED_COLORS, colorName, grams, meters, date, localIso } from '../lib/util'
  import { nozzleOf, normNozzle } from '../lib/insights'
  import { exportStudioProfile } from '../lib/fileActions.svelte'
  import { t } from '../lib/i18n.svelte'

  const ed = app.spoolEditor!
  let s = $state<Spool>($state.snapshot(ed.spool) as Spool)
  let count = $state(1)
  let nameTouched = $state(!!ed.spool.colorName)
  let weighMode = $state(false)
  let gross = $state<number | null>(null)
  let typedWeight: number | null = null   // Leergewicht von Hand eingetippt: gilt für die Marke, auch wenn es der Standardwert ist
  let typedGross = $state(false)   // vorbelegt ist nicht gewogen: erst was man selbst einträgt, auch dieselbe Zahl
  let restBefore = 0   // Restmenge, aus der es vorbelegt wurde
  let ownWeight: number | null = null   // Leergewicht vor dem Wechsel auf Refill
  let tags = $state(ed.spool.tags.join(', '))
  let activeColor = $state(0)
  let saving = $state(false)
  let tab = $state<'basis' | 'details'>('basis')
  let picking = $state(ed.isNew && !ed.spool.brand && !ed.spool.colorName)

  function pick(e: CatalogEntry) {
    s.brand = ownSpelling(e.brand)
    s.material = e.material
    s.variant = e.variant
    s.colorName = e.colorName
    s.colors = [...e.colors]
    // Beim Bearbeiten nur Marke, Material und Farbe: Nettogewicht und Rest einer angebrochenen Spule bleiben
    if (ed.isNew) {
      s.netWeight = e.netWeight
      s.remaining = e.netWeight
      s.spoolWeight = brandWeight(e.brand) ?? e.spoolWeight
    }
    // Ein Refill sitzt auf einer Mehrwegspule: deren Gewicht gilt, nicht das aus der Liste
    if (s.mount === 'refill') {
      if (ed.isNew) ownWeight = s.spoolWeight   // für „Doch mit Spule“ gilt das neue Filament
      setRefill()
    }
    // Gewogen: der Rest folgt der Waage (bei gleichem Leergewicht meldet sich der Effekt unten nicht).
    // Nur vorbelegt: das Brutto folgt dem neuen Filament
    if (weighMode && !typedGross) prefill()
    else {
      // Feld danach geleert: es gilt der Rest des neuen Filaments, nicht der des vorigen
      if (ed.isNew) restBefore = e.netWeight
      fromGross()
    }
    nameTouched = true
    activeColor = 0
    picking = false
  }

  const catalog = $derived(app.info?.catalog)
  const mat = $derived(catalog?.materials.find((m) => m.name.toLowerCase() === s.material.trim().toLowerCase())
    // Der längste passende Name: „PETG-CF Pro“ ist PETG-CF, nicht PETG
    ?? catalog?.materials.filter((m) => s.material.toUpperCase().replace(/[\s-]/g, '').startsWith(m.name.toUpperCase().replace(/[\s-]/g, ''))).sort((a, b) => b.name.length - a.name.length)[0])
  const variants = $derived([...new Set([...VARIANTS, ...app.data.spools.map((x) => x.variant).filter(Boolean)])])
  const locations = $derived([...new Set([...app.data.settings.locations, ...app.data.spools.map((x) => x.location).filter(Boolean)])])

  $effect(() => {
    if (!nameTouched) s.colorName = colorName(s.colors[0])
  })

  const grossNow = () => Math.round((s.remaining + s.spoolWeight) * 10) / 10
  function prefill() {
    restBefore = s.remaining
    gross = grossNow()
  }
  /** Gewogen: der Rest folgt aus Brutto minus Leergewicht. Nur vorbelegt: der Rest bleibt, das Brutto folgt dem Leergewicht. */
  function fromGross() {
    if (!weighMode) return
    // Feld geleert: ohne Waagenwert gilt der Rest von vorher, nicht der einer halb gelöschten Zahl
    if (gross == null) { s.remaining = restBefore; return }
    if (typedGross) s.remaining = Math.max(0, Math.round((gross - s.spoolWeight) * 10) / 10)
    else {
      s.remaining = restBefore
      gross = grossNow()
    }
  }
  $effect(fromGross)

  function toggleWeigh() {
    weighMode = !weighMode
    typedGross = false
    if (weighMode) prefill()
    else gross = null
  }

  // Neue Spule: solange sie voll ist, geht die Restmenge mit
  function setNet(v: number) {
    if (ed.isNew && !weighMode && s.remaining === s.netWeight) s.remaining = v
    s.netWeight = v
  }

  function brandChanged() {
    // Ein Refill sitzt auf einer Mehrwegspule: deren Gewicht gilt, nicht das der Marke
    if (s.mount === 'refill') return setRefill()
    const w = brandWeight(s.brand)
    if (w && ed.isNew) s.spoolWeight = w
  }

  function setColor(hex: string) {
    s.colors[activeColor] = hex.toUpperCase()
  }

  function addColor() {
    if (s.colors.length >= 6) return
    s.colors.push(s.colors[s.colors.length - 1])
    activeColor = s.colors.length - 1
  }

  function removeColor(i: number) {
    if (s.colors.length <= 1) return
    s.colors.splice(i, 1)
    activeColor = Math.min(activeColor, s.colors.length - 1)
  }

  // Ein geleertes Zahlenfeld ist null: so ließe sich nicht speichern
  // Refill: das Leergewicht ist das der Mehrwegspule, auf die es kommt (erste passende leere Spule, sonst bleibt es)
  function setRefill() {
    if (s.mount !== 'refill') ownWeight = s.spoolWeight
    s.mount = 'refill'
    // Wie Shopping.TakeEmpty: vorhandene zuerst, darunter die eigene Marke
    const all = app.data.emptySpools ?? []
    const reuse = emptyFor(all, s.brand) ?? emptyFor(all, s.brand, false)
    if (reuse && ed.isNew) s.spoolWeight = reuse.weight
  }

  /** Doch mit Spule: wieder das Gewicht der Marke oder das von vorher, nicht das der Mehrwegspule. */
  function setSpool() {
    if (s.mount === 'refill' && ed.isNew && ownWeight != null && typedWeight !== s.spoolWeight) s.spoolWeight = brandWeight(s.brand) ?? ownWeight
    ownWeight = null
    s.mount = 'spool'
  }

  // Wie Inventory.TakeEmptyFor: nur ein volles Refill, das neu ist oder eben erst eines wird, nimmt eine leere Mehrwegspule
  const takesEmpty = $derived((ed.isNew || ((ed.spool.mount ?? 'spool') !== 'refill' && s.status !== 'archived')) && app.data.settings.refillUsesEmpty !== false && s.mount === 'refill' && s.remaining >= s.netWeight
    && !!emptyFor(app.data.emptySpools ?? [], s.brand))

  const valid = $derived(s.material.trim().length > 0 && s.netWeight > 0 && s.spoolWeight != null && s.remaining != null)

  // ---- K-Werte je Drucker und Düse
  if (!s.pa) s.pa = []
  const printerName = (id: string) => app.data.printers.find((p) => p.id === id)?.name ?? t('Gelöschter Drucker')
  function addK() {
    if (!app.data.printers.length) return app.toast(t('Erst einen Drucker einrichten'), 'info')
    // Erster Drucker, der für seine eingesetzte Düse noch keinen Wert hat; sonst eine leere Zeile zum Ausfüllen
    const free = app.data.printers.find((p) => !s.pa!.some((e) => e.printerId === p.id && normNozzle(e.nozzle) === normNozzle(nozzleOf(app.printers[p.id]))))
    const p = free ?? app.data.printers[0]
    s.pa!.push({ printerId: p.id, nozzle: free ? nozzleOf(app.printers[p.id]) : '', k: 0.02, caliIdx: null, at: localIso(), source: 'manual' })
  }

  /** K-Liste aufräumen: Düse vereinheitlichen, leere Werte weg; bei doppeltem Drucker/Düse gilt der neueste Wert
   *  (ältere Daten können „0.4“ und „0.40“ nebeneinander haben, das darf das Speichern nicht blockieren). */
  function cleanK(): string | null {
    const out: NonNullable<typeof s.pa> = []
    for (const e of s.pa ?? []) {
      const nozzle = normNozzle(e.nozzle)
      if (e.k == null || !Number.isFinite(+e.k)) continue
      if (!nozzle) return t('Bitte bei jedem K-Wert die Düse angeben, z. B. 0.4.')
      const same = out.findIndex((x) => x.printerId === e.printerId && x.nozzle === nozzle && (x.extruder ?? null) === (e.extruder ?? null))
      if (same >= 0) {
        if ((e.at ?? '') >= (out[same].at ?? '')) out[same] = { ...e, nozzle, k: +e.k }
        continue
      }
      out.push({ ...e, nozzle, k: +e.k })
    }
    s.pa = out
    return null
  }

  async function save() {
    if (!valid || saving) return
    saving = true
    try {
      s.tags = tags.split(',').map((t) => t.trim()).filter(Boolean)
      const kProblem = cleanK()
      if (kProblem) { app.toast(kProblem, 'bad'); return }
      // baseRemaining und opened: Stand beim Öffnen. Unverändert = was das Programm inzwischen geändert hat behalten
      // (Verbrauch, Ort „AMS“, gelernter K-Wert …)
      // Temperaturen sind ganze Grad: 215,5 ergäbe sonst einen rohen Fehler beim Speichern
      const int = (v: number | null | undefined) => (v == null || !Number.isFinite(+v) ? null : Math.round(+v))
      const saved = await call<Spool>('spools.save', { ...$state.snapshot(s), location: ed.tray && s.location === 'AMS' ? '' : s.location, nozzleMin: int(s.nozzleMin), nozzleMax: int(s.nozzleMax), bedTemp: int(s.bedTemp), baseRemaining: ed.isNew ? null : ed.spool.remaining, opened: ed.isNew ? null : $state.snapshot(ed.spool), useEmpty: ed.isNew && app.data.settings.refillUsesEmpty !== false, weighed: weighMode && gross != null && typedGross, weightTyped: typedWeight != null && typedWeight === s.spoolWeight })
      if (ed.isNew && count > 1) await call('spools.duplicate', { id: saved.id, count: count - 1, asEntered: true })
      app.toast(ed.isNew ? (count > 1 ? t('{n} Spulen angelegt', { n: count }) : t('Spule angelegt')) : t('Gespeichert'), 'ok')
      app.spoolEditor = null
      // Aus einem Fach heraus angelegt: gleich dort zuordnen. Erst das setzt den Ort „AMS“, weitere Spulen liegen nicht darin
      if (ed.tray) await app.run('printer.linkTray', { id: ed.tray.printerId, slot: ed.tray.slot, spoolId: saved.id, push: false })
    } catch (e) {
      app.error(e)
    } finally {
      saving = false
    }
  }

  const length = $derived(meters(s.remaining, s.diameter, s.density ?? mat?.density ?? 1.24))
</script>

<Modal title={ed.isNew ? t('Spule anlegen') : t('Spule #{n} bearbeiten', { n: s.number })} width={760} onclose={() => (app.spoolEditor = null)}>
  {#if picking}
    <FilamentPicker onpick={pick} onskip={() => (picking = false)} />
  {:else}
  <form id="spool-form" class="layout" onsubmit={(e) => { e.preventDefault(); save() }}>
    <div class="preview">
      <SpoolGraphic colors={s.colors} pct={s.netWeight ? s.remaining / s.netWeight : 0} size={170} variant={s.variant} refill={s.mount === 'refill' && app.data.settings.refillHighlight !== false} />
      <strong class="pname">{s.colorName ? t(s.colorName) : t('Farbe')}</strong>
      <span class="muted small">{[s.brand, s.material, s.variant].filter(Boolean).join(' ') || t('Material')}</span>
      <span class="muted small num">{grams(s.remaining)} ≈ {Math.round(length)} m</span>

      <div class="colors">
        {#each s.colors as c, i}
          <span class="cslot" class:on={activeColor === i}>
            <button type="button" class="cbtn" style:background={c} onclick={() => (activeColor = i)} aria-label={t('Farbe {n}', { n: i + 1 })}></button>
            {#if s.colors.length > 1}
              <button type="button" class="cx" onclick={() => removeColor(i)} aria-label={t('Farbe entfernen')}><Icon name="close" size={10} stroke={2.4} /></button>
            {/if}
          </span>
        {/each}
        {#if s.colors.length < 6}
          <button type="button" class="cadd" onclick={addColor} title={t('Weitere Farbe (mehrfarbiges Filament)')}><Icon name="plus" size={14} /></button>
        {/if}
      </div>
      <div class="hexrow">
        <input type="color" value={s.colors[activeColor]} oninput={(e) => setColor((e.target as HTMLInputElement).value)} aria-label={t('Farbe wählen')} />
        <input class="input hex num" value={s.colors[activeColor]} onchange={(e) => {
          let v = (e.target as HTMLInputElement).value.trim()
          if (!v.startsWith('#')) v = '#' + v
          if (/^#[0-9a-f]{6}$/i.test(v)) setColor(v)
        }} aria-label={t('Hex-Wert')} />
      </div>
      <div class="palette">
        {#each NAMED_COLORS as [n, h]}
          <button type="button" class="pal" style:background={h} title={t(n)} aria-label={t(n)} onclick={() => setColor(h)}></button>
        {/each}
      </div>
    </div>

    <div class="fields">
      <div class="row between">
        <div class="seg tabs">
          <button type="button" class:on={tab === 'basis'} onclick={() => (tab = 'basis')}>{t('Grunddaten')}</button>
          <button type="button" class:on={tab === 'details'} onclick={() => (tab = 'details')}>{t('Einkauf und Druck')}</button>
        </div>
        <button type="button" class="linkbtn" onclick={() => (picking = true)}><Icon name="list" size={14} /> {t('Aus der Filament-Liste')}</button>
      </div>

      {#if tab === 'basis'}
        <div class="grid2">
          <label class="field">
            <span>{t('Material')}</span>
            <input class="input" list="mm-materials" bind:value={s.material} required />
          </label>
          <label class="field">
            <span>{t('Variante')}</span>
            <input class="input" list="mm-variants" bind:value={s.variant} placeholder={t('z. B. Matte, Silk, HF')} />
          </label>
          <div class="field">
            <span>{t('Marke')}</span>
            <BrandPicker bind:value={s.brand} onchange={brandChanged} placeholder={t('z. B. Bambu Lab')} />
          </div>
          <label class="field">
            <span>{t('Farbname')}</span>
            <input class="input" bind:value={s.colorName} oninput={() => (nameTouched = true)} />
          </label>
          <label class="field">
            <span>{t('Filament netto')}</span>
            <div class="input-group"><input class="input num" type="number" min="1" step="any" bind:value={() => s.netWeight, setNet} /><span class="unit">g</span></div>
          </label>
          <label class="field">
            <span>{t('Leere Spule')}</span>
            <div class="input-group"><input class="input num" type="number" min="0" step="any" bind:value={s.spoolWeight} oninput={(e) => (typedWeight = +e.currentTarget.value)} /><span class="unit">g</span></div>
          </label>
          <div class="field span2">
            <span>{t('Gekauft als')}</span>
            <div class="seg mount-seg" role="group" aria-label={t('Gekauft als')}>
              <button type="button" class:on={(s.mount ?? 'spool') === 'spool'} onclick={setSpool}><Icon name="spool" size={15} /> {t('Mit Spule')}</button>
              <button type="button" class="refill-opt" class:on={s.mount === 'refill'} onclick={setRefill}><Icon name="refill" size={15} /> {t('Refill ohne Spule')}</button>
            </div>
            {#if s.mount === 'refill'}<small>{t('Sitzt auf einer Mehrwegspule; als Leergewicht gilt deren Gewicht.')}{takesEmpty ? ' ' + t('Eine leere Mehrwegspule wird dabei abgezogen.') : ''}</small>{/if}
          </div>

          <div class="field span2">
            <span class="row between">
              <span>{weighMode ? t('Gewicht auf der Waage (mit Spule)') : t('Restmenge')}</span>
              <button type="button" class="linkbtn" onclick={toggleWeigh}>
                <Icon name="scale" size={14} /> {weighMode ? t('Restmenge direkt eingeben') : t('Lieber wiegen')}
              </button>
            </span>
            {#if weighMode}
              <div class="input-group"><input class="input num" type="number" min="0" step="any" bind:value={gross} oninput={() => (typedGross = true)} /><span class="unit">g</span></div>
              <small>{t('Restmenge = {rest} (Waage minus {spool} Leerspule)', { rest: grams(s.remaining), spool: grams(s.spoolWeight) })}</small>
            {:else}
              <div class="rest">
                <input type="range" min="0" max={s.netWeight} step="1" bind:value={s.remaining} aria-label={t('Restmenge')} />
                <div class="input-group w"><input class="input num" type="number" min="0" step="any" bind:value={s.remaining} /><span class="unit">g</span></div>
              </div>
            {/if}
          </div>

          <label class="field">
            <span>{t('Ort')}</span>
            <input class="input" list="mm-locations" bind:value={s.location} placeholder={t('z. B. Regal oben, Trockenbox')} />
          </label>
          <label class="field">
            <span>{t('Durchmesser')}</span>
            <select class="input" bind:value={s.diameter}>
              <option value={1.75}>{t('1,75 mm')}</option>
              <option value={2.85}>{t('2,85 mm')}</option>
            </select>
          </label>
          {#if ed.isNew}
            <label class="field">
              <span>{t('Anzahl gleicher Spulen')}</span>
              <input class="input num" type="number" min="1" max="50" bind:value={count} />
            </label>
          {/if}
        </div>
      {:else}
        <div class="grid2">
          <label class="field">
            <span>{t('Preis je Spule')}</span>
            <div class="input-group"><input class="input num" type="number" min="0" step="0.01" bind:value={s.price} /><span class="unit">{app.data.settings.currency === 'EUR' ? '€' : app.data.settings.currency}</span></div>
          </label>
          <label class="field">
            <span>{t('Gekauft am')}</span>
            <input class="input" type="date" bind:value={s.purchaseDate} />
          </label>
          <label class="field">
            <span>{t('Shop')}</span>
            <input class="input" bind:value={s.shop} />
          </label>
          <PriceHint want={s} price={s.price} netWeight={s.netWeight} except={s.id} />
          <label class="field span2">
            <span>{t('Shop-Link zum Nachkaufen')}</span>
            <input class="input" type="url" bind:value={s.shopUrl} placeholder={shopUrlFor({ ...s, shopUrl: '' }).url} />
            <small>{t('Leer lassen, dann sucht der Knopf „Nachkaufen“ im Shop der Marke.')}</small>
          </label>
          <label class="field">
            <span>{t('Charge')}</span>
            <input class="input" bind:value={s.lot} />
          </label>
          <label class="field">
            <span>{t('Düse min.')}</span>
            <div class="input-group"><input class="input num" type="number" bind:value={s.nozzleMin} placeholder={mat ? String(mat.nozzleMin) : ''} /><span class="unit">°C</span></div>
          </label>
          <label class="field">
            <span>{t('Düse max.')}</span>
            <div class="input-group"><input class="input num" type="number" bind:value={s.nozzleMax} placeholder={mat ? String(mat.nozzleMax) : ''} /><span class="unit">°C</span></div>
          </label>
          <label class="field">
            <span>{t('Druckbett')}</span>
            <div class="input-group"><input class="input num" type="number" bind:value={s.bedTemp} placeholder={mat ? `${mat.bedMin}–${mat.bedMax}` : ''} /><span class="unit">°C</span></div>
          </label>
          <label class="field">
            <span>{t('Dichte')}</span>
            <div class="input-group"><input class="input num" type="number" step="any" bind:value={s.density} placeholder={mat ? String(mat.density) : t('1,24')} /><span class="unit">g/cm³</span></div>
          </label>
          <label class="field">
            <span>{t('Flussrate')}</span>
            <div class="input-group"><input class="input num" type="number" step="any" min="0.8" max="1.2" bind:value={s.flowRatio} placeholder={t('0,98')} /><span class="unit">×</span></div>
            <small>{t('Für das Profil in Bambu Studio.')}</small>
          </label>
          <div class="field span2 kfield">
            <span>{t('K-Wert (Druckausgleich)')} <small class="faint">{t('je Drucker und Düse')}</small></span>
            {#if s.pa?.length}
              <ul class="klist">
                {#each s.pa as e, i (i)}
                  {@const sides = e.extruder != null || (isBambu(app.printers[e.printerId]) && (app.printers[e.printerId]?.nozzles.length ?? 0) > 1)}
                  <li class:sides>
                    {#if app.data.printers.length > 1}
                      <select class="input" bind:value={e.printerId}>{#each app.data.printers as p}<option value={p.id}>{p.name}</option>{/each}</select>
                    {:else}<span class="grow ellipsis">{printerName(e.printerId)}</span>{/if}
                    <div class="input-group n"><input class="input num" bind:value={e.nozzle} aria-label={t('Düse')} /><span class="unit">mm</span></div>
                    {#if sides}
                      <select class="input side" aria-label={t('Seite')} value={e.extruder ?? ''} onchange={(ev) => (e.extruder = ev.currentTarget.value === '' ? null : +ev.currentTarget.value)}>
                        <option value="">{t('beide')}</option><option value={1}>{t('links')}</option><option value={0}>{t('rechts')}</option>
                      </select>
                    {/if}
                    <div class="input-group k"><span class="unit">K</span><input class="input num" type="number" step="any" min="0" max="2" bind:value={e.k} oninput={() => { e.source = 'manual'; e.caliIdx = null; e.at = localIso() }} /></div>
                    <span class="faint small src" title={date(e.at, true)}>{e.source === 'manual' ? t('von Hand') : e.caliIdx != null ? t('Profil {n}', { n: e.caliIdx }) : t('gelernt')}</span>
                    <button type="button" class="btn icon sm ghost" title={t('Entfernen')} onclick={() => s.pa!.splice(i, 1)}><Icon name="close" size={14} /></button>
                  </li>
                {/each}
              </ul>
            {:else}
              <small>{t('Noch keiner. Kalibriert der Drucker ein Fach mit dieser Spule, merkt sie sich den Wert von selbst.')}</small>
            {/if}
            <button type="button" class="btn sm ghost addk" onclick={addK}><Icon name="plus" size={14} /> {t('Wert eintragen')}</button>
          </div>
          <label class="field">
            <span>{t('Geöffnet am')}</span>
            <input class="input" type="date" bind:value={s.openedAt} />
          </label>
          <label class="field">
            <span>{t('Zuletzt getrocknet')}</span>
            <input class="input" type="date" bind:value={s.driedAt} />
          </label>
          <label class="field">
            <span>{t('Eigene Warngrenze')}</span>
            <div class="input-group"><input class="input num" type="number" min="0" step="any" bind:value={s.lowStock} placeholder={String(app.data.settings.lowStockGrams)} /><span class="unit">g</span></div>
            <small>{t('Leer lassen für die allgemeine Grenze.')}</small>
          </label>
          <label class="field span2">
            <span>{t('Schlagwörter')}</span>
            <input class="input" bind:value={tags} placeholder={t('mit Komma trennen, z. B. Geschenk, Projekt Lampe')} />
          </label>
          <label class="field span2">
            <span>{t('Notizen')}</span>
            <textarea class="input" bind:value={s.notes} rows="3"></textarea>
          </label>
          {#if mat?.note}
            <p class="hint span2"><Icon name="info" size={15} /> {mat.name}: {mat.note}. {t('Trocknen bei {temp} °C für {h} Std.', { temp: mat.dryTemp, h: mat.dryHours })}</p>
          {/if}
          {#if s.rfidUuid}
            <p class="hint span2"><Icon name="link" size={15} /> {t('Bambu-RFID:')} <span class="num">{s.rfidUuid}</span></p>
          {/if}
        </div>
      {/if}
    </div>
  </form>
  {/if}

  <datalist id="mm-materials">{#each catalog?.materials ?? [] as m}<option value={m.name}></option>{/each}</datalist>
  <datalist id="mm-variants">{#each variants as v}<option value={v}></option>{/each}</datalist>
  <datalist id="mm-locations">{#each locations as l}<option value={l}></option>{/each}</datalist>

  {#snippet footer()}
    {#if !ed.isNew && !picking}
      <button class="btn ghost" title={t('Filamentprofil für Bambu Studio oder OrcaSlicer speichern')} onclick={() => exportStudioProfile($state.snapshot(s) as Spool)}><Icon name="export" size={16} /> {t('Für Bambu Studio')}</button>
      <span class="grow"></span>
    {/if}
    <button class="btn ghost" onclick={() => (app.spoolEditor = null)}>{t('Abbrechen')}</button>
    {#if !picking}
    <button class="btn primary" type="submit" form="spool-form" disabled={!valid || saving}>
      {ed.isNew ? (count > 1 ? t('{n} Spulen anlegen', { n: count }) : t('Spule anlegen')) : t('Speichern')}
    </button>
    {/if}
  {/snippet}
</Modal>

<style>
  .klist {
    list-style: none;
    margin: 4px 0 0;
    padding: 0;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .klist li {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .klist select {
    flex: 1;
    min-width: 0;
  }
  /* Mit Seitenwahl reicht der Platz nicht: Drucker in die Zeile darüber */
  .klist li.sides {
    flex-wrap: wrap;
  }
  .klist li.sides > :first-child {
    flex: 1 0 100%;
    max-width: none;
  }
  .klist .side {
    width: 92px;
    flex: none;
  }
  .klist .n {
    width: 92px;
  }
  .klist .k {
    width: 120px;
  }
  .klist .src {
    width: 64px;
  }
  .addk {
    align-self: flex-start;
    margin-top: 6px;
  }
  .kfield {
    display: flex;
    flex-direction: column;
  }
  .layout {
    display: grid;
    grid-template-columns: 230px 1fr;
    gap: 26px;
  }
  .preview {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 3px;
    text-align: center;
    padding: 10px 14px 14px;
    border-radius: var(--r-md);
    background: var(--bg-2);
    border: 1px solid var(--line);
    align-self: start;
  }
  .pname {
    font-family: var(--font-display);
    font-size: 17px;
    margin-top: 10px;
  }
  .colors {
    display: flex;
    gap: 7px;
    margin: 14px 0 8px;
    flex-wrap: wrap;
    justify-content: center;
  }
  .cslot {
    position: relative;
  }
  .cbtn {
    width: 30px;
    height: 30px;
    border-radius: 50%;
    border: 2px solid var(--line-2);
    cursor: pointer;
  }
  .cslot.on .cbtn {
    border-color: var(--accent);
    box-shadow: 0 0 0 2px var(--accent-soft);
  }
  .cx {
    position: absolute;
    top: -5px;
    right: -5px;
    width: 16px;
    height: 16px;
    border-radius: 50%;
    border: 0;
    display: grid;
    place-items: center;
    background: var(--raised);
    color: var(--muted);
    cursor: pointer;
    box-shadow: 0 0 0 1px var(--line-2);
  }
  .cadd {
    width: 30px;
    height: 30px;
    border-radius: 50%;
    border: 1.5px dashed var(--line-2);
    background: none;
    color: var(--muted);
    cursor: pointer;
    display: grid;
    place-items: center;
  }
  .hexrow {
    display: flex;
    gap: 6px;
    width: 100%;
  }
  .hexrow input[type='color'] {
    width: 38px;
    height: 36px;
    padding: 0;
    border: 1px solid var(--line-2);
    border-radius: var(--r-sm);
    background: none;
    cursor: pointer;
  }
  .hex {
    text-transform: uppercase;
  }
  .palette {
    display: grid;
    grid-template-columns: repeat(7, 1fr);
    gap: 5px;
    margin-top: 10px;
    width: 100%;
  }
  .pal {
    aspect-ratio: 1;
    border-radius: 50%;
    border: 1px solid rgb(127 127 127 / 0.35);
    cursor: pointer;
  }
  .pal:hover {
    transform: scale(1.15);
  }
  .fields {
    display: flex;
    flex-direction: column;
    gap: 16px;
    min-width: 0;
  }
  .tabs {
    align-self: flex-start;
  }
  .between {
    justify-content: space-between;
  }
  .linkbtn {
    border: 0;
    background: none;
    color: var(--accent);
    cursor: pointer;
    display: inline-flex;
    align-items: center;
    gap: 5px;
    font-size: 12.5px;
    font-weight: 600;
  }
  .rest {
    display: flex;
    align-items: center;
    gap: 12px;
  }
  .rest input[type='range'] {
    flex: 1;
    accent-color: var(--accent);
  }
  .w {
    width: 120px;
    flex: none;
  }
  .hint {
    display: flex;
    gap: 8px;
    align-items: flex-start;
    margin: 0;
    color: var(--muted);
    font-size: 13px;
  }
  .mount-seg button {
    display: inline-flex;
    align-items: center;
    gap: 6px;
  }
  .mount-seg .refill-opt.on {
    background: var(--refill);
    color: var(--refill-ink);
  }
</style>
