/** Spulennummer aus einem gescannten Etikett: „MM#12 …“ oder die Adresse der Handy-Seite („http://192.168.1.5:8787/s/12“).
 *  Ein Scanner mit US-Tastenbelegung liefert auf deutschem Windows andere Zeichen („MM§12“, „httpÖ--192.168.1.5Ö8787-s-12“). */
export function scannedNumber(text: string): number | null {
  const m = /^\s*MM\W?(\d{1,6})\b/i.exec(text) ?? /^\s*http.+[^a-z0-9]s[^a-z0-9](\d{1,6})\s*$/i.exec(text)
  return m ? Number(m[1]) : null
}
