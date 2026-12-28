namespace Materialmanager.Util;

/// <summary>Die Handy-Seite als eine Datei: ohne fremde Schriften oder Skripte, damit sie im Heimnetz ohne Internet läuft.</summary>
public static class WebRemotePage
{
    /// <param name="digits">PIN nur aus Ziffern: am Handy gleich der Ziffernblock, sonst die ganze Tastatur.</param>
    public static string Html(string lang, bool digits = true)
    {
        var en = lang == "en";
        string T(string de, string e) => en ? e : de;
        return Template
            .Replace("{{lang}}", en ? "en" : "de")
            .Replace("{{pinMode}}", digits ? "numeric" : "text")
            .Replace("{{pinTitle}}", T("PIN eingeben", "Enter PIN"))
            .Replace("{{pinHint}}", T("Die PIN steht im Materialmanager unter Einstellungen → Handy im Heimnetz.", "The PIN is in Materialmanager under Settings → Phone in home network."))
            .Replace("{{login}}", T("Anmelden", "Sign in"))
            .Replace("{{tabPrinters}}", T("Drucker", "Printers"))
            .Replace("{{tabSpools}}", T("Spulen", "Spools"))
            .Replace("{{logout}}", T("Abmelden", "Sign out"))
            .Replace("{{STR}}", System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["offline"] = T("nicht verbunden", "not connected"),
                ["idle"] = T("bereit", "ready"),
                ["RUNNING"] = T("druckt", "printing"),
                ["PAUSE"] = T("pausiert", "paused"),
                ["PREPARE"] = T("bereitet vor", "preparing"),
                ["BUSY"] = T("beschäftigt", "busy"),
                ["SLICING"] = T("bereitet vor", "preparing"),
                ["FINISH"] = T("fertig", "finished"),
                ["FAILED"] = T("fehlgeschlagen", "failed"),
                ["left"] = T("noch", "left"),
                ["done"] = T("fertig um", "done at"),
                ["layer"] = T("Schicht", "Layer"),
                ["nozzle"] = T("Düse", "Nozzle"),
                ["bed"] = T("Bett", "Bed"),
                ["chamber"] = T("Kammer", "Chamber"),
                ["pause"] = T("Pause", "Pause"),
                ["resume"] = T("Fortsetzen", "Resume"),
                ["stop"] = T("Abbrechen", "Cancel"),
                ["light"] = T("Licht", "Light"),
                ["on"] = T("an", "on"),
                ["off"] = T("aus", "off"),
                ["stopAsk"] = T("Druck wirklich abbrechen? Das lässt sich nicht rückgängig machen.", "Really cancel the print? This can't be undone."),
                ["ams"] = T("Filament", "Filament"),
                ["empty"] = T("leer", "empty"),
                ["recent"] = T("Letzte Drucke", "Recent prints"),
                ["finished"] = T("fertig", "finished"),
                ["failed"] = T("fehlgeschlagen", "failed"),
                ["cancelled"] = T("abgebrochen", "cancelled"),
                ["open"] = T("Ende offen", "end unknown"),
                ["queue"] = T("in der Warteschlange", "in the queue"),
                ["wrongPin"] = T("Falsche PIN.", "Wrong PIN."),
                ["refused"] = T("Anmeldung abgelehnt. Bitte die Seite neu laden.", "Login refused. Please reload the page."),
                ["locked"] = T("Zu viele Versuche. Bitte in {s} s erneut.", "Too many attempts. Try again in {s} s."),
                ["noPrinter"] = T("Kein Drucker eingerichtet.", "No printer set up."),
                ["lost"] = T("Keine Verbindung zum PC.", "No connection to the PC."),
                ["rec"] = T("Aufnahme läuft", "Recording"),
                ["find"] = T("Nummer, Farbe oder Marke", "Number, color or brand"),
                ["all"] = T("Alle", "All"),
                ["none"] = T("Keine Spule gefunden.", "No spool found."),
                ["gone"] = T("Spule #{n} gibt es nicht (mehr).", "Spool #{n} does not exist (anymore)."),
                ["back"] = T("Alle Spulen", "All spools"),
                ["of"] = T("von {g}", "of {g}"),
                ["loaded"] = T("steckt im Drucker", "in the printer"),
                ["noPlace"] = T("ohne Ort", "no location"),
                ["weigh"] = T("Wiegen", "Weigh"),
                ["gross"] = T("Gewicht auf der Waage", "Weight on the scale"),
                ["tare"] = T("davon leere Spule", "of which empty spool"),
                ["rest"] = T("Rest {g}", "{g} left"),
                ["less"] = T("{g} weniger als eingetragen", "{g} less than recorded"),
                ["more"] = T("{g} mehr als eingetragen", "{g} more than recorded"),
                ["saveRest"] = T("Restmenge speichern", "Save remaining amount"),
                ["place"] = T("Ort", "Location"),
                ["otherPlace"] = T("Anderer Ort", "Other location"),
                ["askPlace"] = T("Wo liegt die Spule jetzt?", "Where is the spool now?"),
                ["isEmpty"] = T("Spule ist leer", "Spool is empty"),
                ["emptyAsk"] = T("Spule wirklich als leer eintragen?", "Really mark the spool as empty?"),
                ["saved"] = T("Gespeichert", "Saved"),
                ["archived"] = T("Liegt laut Bestand im Archiv.", "Archived according to your stock."),
                ["readOnly"] = T("Ändern ist in den Einstellungen am PC ausgeschaltet.", "Changes are turned off in the settings on the PC."),
                ["stock"] = T("Inventur", "Stocktake"),
                ["stockAll"] = T("Inventur: ganzer Bestand", "Stocktake: all spools"),
                ["stockAt"] = T("Inventur: {l}", "Stocktake: {l}"),
                ["stockStart"] = T("Inventur starten", "Start stocktake"),
                ["stockAsk"] = T("Inventur für „{l}“ starten?", "Start a stocktake for “{l}”?"),
                ["stockCount"] = T("{a} von {b} gefunden", "{a} of {b} found"),
                ["stockEnd"] = T("Alles durch? Auswerten und beenden am PC unter Spulen, Inventur.", "All done? Review and finish on the PC under Spools, Stocktake."),
                ["found"] = T("Gefunden", "Found"),
                ["here"] = T("Ist da", "It's here"),
            }));
    }

    private const string Template = """
<!DOCTYPE html>
<html lang="{{lang}}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<meta name="theme-color" content="#161A21">
<link rel="manifest" href="/manifest.json">
<title>Materialmanager</title>
<style>
:root{--bg:#161A21;--p1:#1D222B;--p2:#252B36;--line:#313846;--text:#E8ECF2;--muted:#9AA4B4;--amber:#F2A33A;--ok:#5BC48A;--bad:#E8655A;--warn:#E9B949}
*{box-sizing:border-box}
html,body{margin:0;background:var(--bg);color:var(--text);font:15px/1.45 "Segoe UI Variable Text","Segoe UI",system-ui,-apple-system,Roboto,sans-serif;-webkit-tap-highlight-color:transparent}
main{max-width:560px;margin:0 auto;padding:calc(14px + env(safe-area-inset-top)) 14px calc(88px + env(safe-area-inset-bottom))}
header{display:flex;align-items:center;gap:10px;margin-bottom:14px}
.logo{width:30px;height:30px;border-radius:9px;background:var(--amber);display:grid;place-items:center;color:#161A21;font-weight:800}
h1{font-size:17px;margin:0;font-weight:650;letter-spacing:-.01em;flex:1}
.card{background:var(--p1);border:1px solid var(--line);border-radius:16px;padding:14px;margin-bottom:12px}
.top{display:flex;align-items:baseline;gap:8px}
.top h2{font-size:16px;margin:0;flex:1}
.state{font-size:13px;color:var(--muted)}
.state.RUNNING{color:var(--amber)}.state.PAUSE{color:var(--warn)}.state.FAILED,.state.offline{color:var(--bad)}.state.FINISH{color:var(--ok)}
.file{color:var(--muted);font-size:13px;margin:4px 0 10px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.bar{height:10px;border-radius:6px;background:var(--p2);overflow:hidden}
.bar i{display:block;height:100%;background:var(--amber);border-radius:6px;transition:width .6s}
.big{display:flex;align-items:baseline;gap:10px;margin:10px 0 2px}
.big b{font-size:30px;font-variant-numeric:tabular-nums;letter-spacing:-.02em}
.big span{color:var(--muted);font-size:13px}
.temps{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin-top:12px}
.temps div{background:var(--p2);border-radius:10px;padding:8px 10px}
.temps small{display:block;color:var(--muted);font-size:11px}
.temps b{font-variant-numeric:tabular-nums}
.cam{margin-top:12px;border-radius:12px;overflow:hidden;background:#0d1015;aspect-ratio:16/9;position:relative}
.cam img{width:100%;height:100%;object-fit:cover;display:block}
.rec{position:absolute;left:8px;top:8px;background:rgba(0,0,0,.55);color:#fff;font-size:12px;border-radius:20px;padding:2px 9px 2px 7px}
.rec:before{content:"";display:inline-block;width:8px;height:8px;border-radius:50%;background:var(--bad);margin-right:6px;vertical-align:middle}
.btns{display:flex;gap:8px;margin-top:12px;flex-wrap:wrap}
button{font:inherit;border:1px solid var(--line);background:var(--p2);color:var(--text);border-radius:11px;padding:11px 14px;min-height:44px;flex:1;cursor:pointer}
button.primary{background:var(--amber);border-color:var(--amber);color:#161A21;font-weight:650}
button.danger{color:var(--bad)}
button:focus-visible,input:focus-visible{outline:2px solid var(--amber);outline-offset:2px}
button:disabled{opacity:.5}
.slots{display:flex;gap:8px;flex-wrap:wrap;margin-top:12px}
.slot{display:flex;align-items:center;gap:7px;background:var(--p2);border-radius:20px;padding:4px 10px 4px 5px;font-size:12px}
.slot.active{outline:1px solid var(--amber)}
.dot{width:16px;height:16px;border-radius:50%;border:1px solid rgba(255,255,255,.18)}
.hms{margin-top:10px;padding:9px 11px;border-radius:10px;background:rgba(232,101,90,.12);color:#F3B1AA;font-size:13px}
.jobs{list-style:none;margin:0;padding:0}
.jobs li{display:flex;gap:10px;padding:8px 0;border-top:1px solid var(--line);font-size:14px}
.jobs li:first-child{border-top:0}
.jobs span{flex:1;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.jobs em{font-style:normal;font-size:12px;color:var(--muted)}
.jobs em.finished{color:var(--ok)}.jobs em.failed{color:var(--bad)}
h3{font-size:13px;color:var(--muted);font-weight:600;margin:0 0 6px}
#login{max-width:340px;margin:18vh auto 0;text-align:center}
#login input{width:100%;font:inherit;font-size:24px;letter-spacing:.35em;text-align:center;padding:12px;border-radius:12px;border:1px solid var(--line);background:var(--p1);color:var(--text);margin:14px 0 10px}
#login p{color:var(--muted);font-size:13px}
.err{color:var(--bad);min-height:20px;font-size:13px}
.ghost{flex:none;white-space:nowrap;background:none;border:0;color:var(--muted);padding:6px;min-height:0}
.foot{color:var(--muted);font-size:12px;text-align:center;margin-top:6px}
.tabs{position:fixed;left:0;right:0;bottom:0;display:flex;gap:6px;justify-content:center;background:var(--bg);border-top:1px solid var(--line);padding:8px 14px calc(8px + env(safe-area-inset-bottom));z-index:5}
.tabs button{flex:1;max-width:270px;background:none;border-color:transparent;color:var(--muted);font-weight:600}
.tabs button[aria-current]{background:var(--p2);color:var(--text)}
input.f{width:100%;font:inherit;font-size:16px;padding:12px 14px;border-radius:12px;border:1px solid var(--line);background:var(--p1);color:var(--text)}
input.f::placeholder{color:var(--muted)}
.chips{display:flex;gap:7px;overflow-x:auto;margin:10px -14px 12px;padding:0 14px;scrollbar-width:none}
.chips::-webkit-scrollbar{display:none}
.chips.wrap{flex-wrap:wrap;margin:8px 0 0;padding:0}
.chips button{flex:none;min-height:40px;padding:7px 13px;border-radius:20px;font-size:14px;color:var(--muted)}
.chips button[aria-pressed=true]{color:#161A21;background:var(--amber);border-color:var(--amber);font-weight:600}
.list{list-style:none;margin:0;padding:0}
.list li{display:flex;align-items:center;border-bottom:1px solid var(--line)}
.row{display:flex;align-items:center;gap:12px;text-align:left;background:none;border:0;border-radius:0;padding:11px 0;min-width:0}
.disc{flex:none;width:42px;height:42px;border-radius:50%;box-shadow:inset 0 0 0 1px rgba(255,255,255,.18);-webkit-mask:radial-gradient(circle,transparent 24%,#000 26%);mask:radial-gradient(circle,transparent 24%,#000 26%)}
.row .n{flex:1;min-width:0}
.row b,.row small{display:block;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.row b{font-weight:600}
.row small{color:var(--muted);font-size:13px}
.row .g{text-align:right;font-variant-numeric:tabular-nums;font-weight:600;white-space:nowrap}
.low{color:var(--warn)}
.tick{flex:none;width:48px;min-height:48px;padding:0;margin-left:10px;border-radius:14px;font-size:20px;line-height:1;color:transparent}
.tick[aria-pressed=true]{background:var(--ok);border-color:var(--ok);color:#10261A}
.done .row{opacity:.55}
.sp{display:flex;align-items:center;gap:16px}
.sp .disc{width:84px;height:84px}
.sp h2{margin:0;font-size:21px;letter-spacing:-.01em;line-height:1.2}
.sp p{margin:3px 0 0;color:var(--muted);font-size:14px}
.two{display:grid;grid-template-columns:3fr 2fr;gap:10px}
.two label{font-size:13px;color:var(--muted)}
.two input{margin-top:5px;font-size:20px;font-variant-numeric:tabular-nums}
.res{min-height:24px;margin:10px 0;font-variant-numeric:tabular-nums}
.res b{font-size:17px}
.res span{color:var(--muted);font-size:13px}
.wide{width:100%}
.msg{position:fixed;left:50%;bottom:calc(84px + env(safe-area-inset-bottom));transform:translateX(-50%);background:var(--ok);color:#10261A;font-weight:600;padding:10px 18px;border-radius:22px;z-index:6;max-width:90vw}
.msg.badm{background:var(--bad);color:#2A0C09}
[hidden]{display:none!important}
@media (prefers-reduced-motion:reduce){.bar i{transition:none}}
</style>
</head>
<body>
<main>
  <section id="login" hidden>
    <div class="logo" style="margin:0 auto;width:44px;height:44px;font-size:20px">M</div>
    <h1 style="margin-top:12px">{{pinTitle}}</h1>
    <form id="lf"><input id="pin" type="password" inputmode="{{pinMode}}" autocomplete="current-password" maxlength="32" aria-label="PIN" autofocus>
    <div class="err" id="lerr"></div>
    <button class="primary" type="submit" style="width:100%">{{login}}</button></form>
    <p>{{pinHint}}</p>
  </section>
  <section id="app" hidden>
    <header><div class="logo">M</div><h1>Materialmanager</h1><button class="ghost" id="out">{{logout}}</button></header>
    <div id="vPrinters">
      <div id="printers"></div>
      <div class="card" id="recent" hidden><h3></h3><ul class="jobs"></ul></div>
      <div class="foot" id="foot"></div>
    </div>
    <div id="vSpools" hidden>
      <div id="list"><input class="f" id="q" type="search" autocomplete="off" enterkeyhint="search"><div class="chips" id="places"></div><div id="stock" style="margin-top:12px"></div><ul class="list" id="rows"></ul></div>
      <div id="one" hidden></div>
    </div>
    <nav class="tabs"><button data-tab="printers">{{tabPrinters}}</button><button data-tab="spools">{{tabSpools}}</button></nav>
    <div class="msg" id="msg" role="status" hidden></div>
  </section>
</main>
<script>
const S={{STR}};
const $=s=>document.querySelector(s);
const esc=t=>String(t??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
let data=null,timer=null,camTimer=null,busy=false;
async function api(path,body){
  const r=await fetch(path,{method:body?'POST':'GET',headers:body?{'Content-Type':'application/json'}:{},body:body?JSON.stringify(body):undefined,credentials:'same-origin'});
  if(r.status===401){show(false);throw new Error('login')}
  if(r.status===204)return null;
  const j=await r.json().catch(()=>null);
  if(!r.ok)throw new Error(j&&j.error||r.status);
  return j;
}
function show(app){$('#login').hidden=app;$('#app').hidden=!app;if(app){route();load();clearInterval(timer);timer=setInterval(()=>{load();refresh()},3000)}else{clearInterval(timer);clearInterval(camTimer);camTimer=null;$('#pin').focus()}}
$('#lf').onsubmit=async e=>{
  e.preventDefault();$('#lerr').textContent='';
  const r=await fetch('/api/login',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({pin:$('#pin').value})});
  if(r.status===204){$('#pin').value='';show(true);return}
  const j=await r.json().catch(()=>({}));
  $('#lerr').textContent=j.error==='locked'?S.locked.replace('{s}',j.seconds):j.error==='origin'?S.refused:S.wrongPin;
};
$('#out').onclick=async()=>{await fetch('/api/logout',{method:'POST'});show(false)};
const hm=m=>`${Math.floor(m/60)}:${String(m%60).padStart(2,'0')} h`;
const t=v=>v==null?'–':Math.round(v)+' °C';
function render(){
  const box=$('#printers');
  if(!data.printers.length){box.innerHTML=`<div class="card">${S.noPrinter}</div>`;return}
  box.innerHTML=data.printers.map(p=>{
    const st=p.link!=='online'?'offline':(S[p.stage]?p.stage:p.stage==='OFFLINE'?'offline':'idle');
    const active=['RUNNING','PAUSE','PREPARE','SLICING'].includes(p.stage)&&p.link==='online';
    const end=new Date(Date.now()+p.remainingMin*60000).toLocaleTimeString([], {hour:'2-digit',minute:'2-digit'});
    const slots=p.trays.filter(x=>!x.empty).map(x=>`<span class="slot ${x.active?'active':''}"><i class="dot" style="background:${esc(x.color||'#888')}"></i>${esc(x.spool?('#'+x.spool.number+' '+(x.spool.colorName||x.type)):x.type)}${x.spool?` · ${Math.round(x.spool.remaining)} g`:''}</span>`).join('');
    const err=(p.error?[{text:p.error}]:[]).concat(p.hms||[]).slice(0,3).map(h=>`<div class="hms">${esc(h.text||h.code)}</div>`).join('');
    return `<div class="card" data-id="${esc(p.id)}">
      <div class="top"><h2>${esc(p.name)}</h2><span class="state ${st}">${esc(S[st])}</span></div>
      ${active?`<div class="file">${esc(p.file)}</div><div class="bar"><i style="width:${p.percent}%"></i></div>
      <div class="big"><b>${p.percent} %</b><span>${S.left} ${hm(p.remainingMin)} · ${S.done} ${end}${p.totalLayers?` · ${S.layer} ${p.layer}/${p.totalLayers}`:''}</span></div>`:''}
      ${err}
      <div class="temps"><div><small>${S.nozzle}</small><b>${t(p.nozzle)}</b></div><div><small>${S.bed}</small><b>${t(p.bed)}</b></div><div><small>${S.chamber}</small><b>${t(p.chamber)}</b></div></div>
      ${data.camera&&p.cameraEnabled&&p.link==='online'?`<div class="cam"><img alt="" data-cam="${esc(p.id)}">${p.recording?`<span class="rec">${S.rec}</span>`:''}</div>`:''}
      ${slots?`<div class="slots">${slots}</div>`:''}
      ${data.control&&p.control&&p.link==='online'?`<div class="btns">
        ${p.stage==='RUNNING'?`<button data-cmd="pause">${S.pause}</button>`:''}
        ${p.stage==='PAUSE'?`<button class="primary" data-cmd="resume">${S.resume}</button>`:''}
        ${active?`<button class="danger" data-cmd="stop" data-file="${esc(p.file)}">${S.stop}</button>`:''}
        ${p.light==null?'':`<button data-cmd="${p.light?'light-off':'light-on'}">${S.light} ${p.light?S.off:S.on}</button>`}</div>`:''}
    </div>`}).join('');
  box.querySelectorAll('button[data-cmd]').forEach(b=>b.onclick=()=>cmd(b.closest('.card').dataset.id,b.dataset.cmd,b));
  refreshCams();
  const r=$('#recent');
  r.hidden=!data.jobs.length;
  r.querySelector('h3').textContent=S.recent;
  r.querySelector('ul').innerHTML=data.jobs.map(j=>`<li><span>${esc(j.name)}</span><em class="${esc(j.result)}">${esc(S[j.result]||j.result)}</em></li>`).join('');
  $('#foot').textContent=data.queue?`${data.queue} ${S.queue}`:'';
}
async function cmd(id,c,b){
  if(c==='stop'&&!confirm(S.stopAsk))return;
  b.disabled=true;
  try{await api('/api/cmd',{id,cmd:c,file:b.dataset.file});setTimeout(load,800)}catch(e){alert(e.message)}finally{b.disabled=false}
}
const camCache={};
function refreshCams(){document.querySelectorAll('img[data-cam]').forEach(i=>{if(camCache[i.dataset.cam])i.src=camCache[i.dataset.cam]})}
let camBusy=false;
async function pullCams(){
  if(camBusy||document.hidden||!data)return;
  if(tab!=='printers')return;
  camBusy=true;
  try{for(const p of data.printers){
    if(!data.camera||!p.cameraEnabled||p.link!=='online')continue;
    try{const r=await fetch('/api/snap?id='+encodeURIComponent(p.id)+'&t='+Date.now());if(!r.ok)continue;
      const u=URL.createObjectURL(await r.blob());if(camCache[p.id])URL.revokeObjectURL(camCache[p.id]);camCache[p.id]=u;refreshCams()}catch{}
  }}finally{camBusy=false}
}
async function load(){
  if(busy||document.hidden||tab!=='printers')return;busy=true;
  try{data=await api('/api/status');render();if(!camTimer){pullCams();camTimer=setInterval(pullCams,4000)}}
  catch(e){if(e.message!=='login')$('#foot').textContent=S.lost}
  finally{busy=false}
}
// ---- Spulen
let tab='printers',stock=null,place='',open=null;
const g=v=>Math.round(v).toLocaleString('{{lang}}')+' g';
const col=c=>/^#[0-9a-f]{3,8}$/i.test(c||'')?c:'#888';
const disc=s=>{const c=(s.colors.length?s.colors:['#888']).map(col),n=c.length;return `<i class="disc" style="background:${n>1?`conic-gradient(${c.map((x,i)=>`${x} ${i*360/n}deg ${(i+1)*360/n}deg`).join(',')})`:c[0]}"></i>`};
const kind=s=>[s.material,s.variant].filter(Boolean).join(' ');
const isLow=s=>s.remaining<(s.lowStock??stock.low);
const same=(a,b)=>a.trim().toLowerCase()===b.trim().toLowerCase();
let msgTimer=null;
function say(text,bad){const m=$('#msg');m.textContent=text;m.className='msg'+(bad?' badm':'');m.hidden=false;clearTimeout(msgTimer);msgTimer=setTimeout(()=>m.hidden=true,bad?4500:1600)}
function setTab(x){tab=x;$('#vPrinters').hidden=x!=='printers';$('#vSpools').hidden=x!=='spools';document.querySelectorAll('.tabs button').forEach(b=>b.dataset.tab===x?b.setAttribute('aria-current','page'):b.removeAttribute('aria-current'))}
// Adresse und Ansicht gehören zusammen: der QR-Code öffnet /s/12, „Zurück“ am Handy führt zur Liste
function route(){
  const m=/^\/s\/(\d+)$/.exec(location.pathname);
  open=m?+m[1]:null;
  setTab(m||location.hash==='#spulen'?'spools':'printers');
  if(tab==='spools')loadSpools();else load();
}
function go(url){if(url!==location.pathname+location.hash)history.pushState(null,'',url);route();scrollTo(0,0)}
addEventListener('popstate',route);
document.querySelectorAll('.tabs button').forEach(b=>b.onclick=()=>go(b.dataset.tab==='spools'?'/#spulen':'/'));
async function loadSpools(){
  if(stock)renderSpools();
  try{stock=await api('/api/spools');renderSpools()}catch(e){if(e.message!=='login')say(S.lost,true)}
}
// Am PC oder an einem zweiten Handy geändert: nachladen, aber nie unter einer Eingabe weg
async function refresh(){
  if(document.hidden||tab!=='spools')return;
  if(!stock)return loadSpools();
  if($('#gr')?.value||/^(INPUT|SELECT)$/.test(document.activeElement?.tagName))return;
  const was=JSON.stringify(stock);
  try{const n=await api('/api/spools');if(tab==='spools'&&JSON.stringify(stock)===was&&JSON.stringify(n)!==was&&!$('#gr')?.value){stock=n;renderSpools()}}catch{}
}
function renderSpools(){
  const s=open&&stock.spools.find(x=>x.number===open);
  if(open&&!s)say(S.gone.replace('{n}',open),true);
  $('#list').hidden=!!s;$('#one').hidden=!s;
  if(s)renderOne(s);else renderList();
}
function renderList(){
  const st=stock.stocktake;
  $('#q').placeholder=S.find;
  if(st&&st.location)place=st.location;
  $('#places').hidden=!!(st&&st.location)||!stock.locations.length;
  $('#places').innerHTML=['',...stock.locations].map(l=>`<button aria-pressed="${same(l,place)}" data-l="${esc(l)}">${esc(l||S.all)}</button>`).join('');
  $('#places').querySelectorAll('button').forEach(b=>b.onclick=()=>{place=b.dataset.l;renderList()});
  const words=$('#q').value.toLowerCase().split(/\s+/).filter(Boolean);
  const num=/^#?\d+$/.test($('#q').value.trim())?+$('#q').value.trim().replace('#',''):null;
  const shelf=stock.spools.filter(s=>s.status!=='archived');
  const at=shelf.filter(s=>!place||same(s.location,place)||(st&&st.found.includes(s.id)));
  // Eine eingetippte Nummer gilt überall, auch wenn die Spule laut Bestand woanders liegt
  const hits=(num!=null?stock.spools.filter(s=>s.status!=='archived'||s.number===num):at).filter(s=>num!=null?String(s.number).startsWith(num):words.every(w=>`#${s.number} ${s.brand} ${kind(s)} ${s.colorName} ${s.location}`.toLowerCase().includes(w)))
    .filter(s=>st&&num==null?s.status==='active'&&!s.loaded||st.found.includes(s.id):true)
    .sort((a,b)=>num!=null?(b.number===num)-(a.number===num)||a.number-b.number:st?st.found.includes(a.id)-st.found.includes(b.id)||a.number-b.number:(a.status==='empty')-(b.status==='empty')||a.number-b.number);
  const box=$('#stock');
  if(st){
    // Ganzer Bestand: gezählt wird alles, auch wenn gerade nur ein Ort gezeigt wird
    const want=(st.location?at:shelf).filter(s=>s.status==='active'&&!s.loaded||st.found.includes(s.id)),have=want.filter(s=>st.found.includes(s.id)).length;
    box.innerHTML=`<div class="card"><div class="top"><h2>${esc(st.location?S.stockAt.replace('{l}',st.location):S.stockAll)}</h2><span class="state">${S.stockCount.replace('{a}',have).replace('{b}',want.length)}</span></div><div class="bar" style="margin-top:10px"><i style="width:${want.length?have/want.length*100:0}%;background:var(--ok)"></i></div>${have===want.length&&have?`<p class="file" style="white-space:normal;margin:10px 0 0">${S.stockEnd}</p>`:''}</div>`;
  }else box.innerHTML=stock.can&&!$('#q').value?`<div class="btns" style="margin:0 0 8px"><button id="sst">${place?S.stockAt.replace('{l}',esc(place)):S.stockAll}</button></div>`:'';
  const sst=$('#sst');if(sst)sst.onclick=()=>{if(confirm(S.stockAsk.replace('{l}',place||S.all)))act({action:'stocktake',location:place})};
  $('#rows').innerHTML=hits.map(s=>{const f=st&&st.found.includes(s.id);return `<li class="${f?'done':''}"><button class="row" data-n="${s.number}">${disc(s)}<span class="n"><b>#${s.number} ${esc(s.colorName||kind(s))}</b><small>${esc([s.brand,kind(s)].filter(Boolean).join(' '))}${place&&same(s.location,place)?'':', '+esc(s.location||S.noPlace)}</small></span><span class="g ${isLow(s)?'low':''}">${s.status==='empty'?S.empty:g(s.remaining)}</span></button>${st&&stock.can?`<button class="tick" aria-pressed="${!!f}" aria-label="${esc(S.found)} #${s.number}" data-id="${esc(s.id)}">✓</button>`:''}</li>`}).join('')||`<li class="file" style="padding:18px 0">${S.none}</li>`;
  $('#rows').querySelectorAll('.row').forEach(b=>b.onclick=()=>go('/s/'+b.dataset.n));
  $('#rows').querySelectorAll('.tick').forEach(b=>b.onclick=()=>act({action:b.getAttribute('aria-pressed')==='true'?'uncheck':'check',id:b.dataset.id},b));
}
$('#q').oninput=()=>stock&&renderList();
async function act(body,b){
  if(b)b.disabled=true;
  try{stock=await api('/api/spool',body);renderSpools();if(body.action!=='check'&&body.action!=='uncheck')say(S.saved);return true}
  catch(e){if(e.message!=='login'){say(e.message,true);refresh()}return false}
  finally{if(b)b.disabled=false}
}
function renderOne(s){
  const st=stock.stocktake,f=st&&st.found.includes(s.id),pct=Math.max(0,Math.min(100,s.remaining/s.netWeight*100));
  $('#one').innerHTML=`<button class="ghost" id="bk" style="min-height:44px;padding-left:0">‹ ${S.back}</button>
  <div class="card"><div class="sp">${disc(s)}<div style="min-width:0"><h2>${esc(s.colorName||kind(s))}</h2><p>#${s.number}, ${esc([s.brand,kind(s)].filter(Boolean).join(' '))}</p><p>${esc(s.loaded?S.loaded:s.location||S.noPlace)}</p></div></div>
    <div class="big"><b class="${isLow(s)?'low':''}">${g(s.remaining)}</b><span>${S.of.replace('{g}',g(s.netWeight))}</span></div>
    <div class="bar"><i style="width:${pct}%;background:${isLow(s)?'var(--warn)':'var(--amber)'}"></i></div>
    ${st&&stock.can?`<div class="btns"><button id="fnd" class="${f?'':'primary'}">${f?'✓ '+S.found:S.here}</button></div>`:''}</div>
  ${!stock.can?`<p class="foot">${S.readOnly}</p>`:s.status==='archived'?`<p class="foot">${S.archived}</p>`:`<form class="card" id="wf"><h3>${S.weigh}</h3><div class="two"><label>${S.gross}<input class="f" id="gr" type="text" inputmode="decimal" autocomplete="off"></label><label>${S.tare}<input class="f" id="ta" type="text" inputmode="decimal" autocomplete="off" value="${Math.round(s.spoolWeight*10)/10}"></label></div>
    <div class="res" id="res"></div><button class="primary wide" id="sv" disabled>${S.saveRest}</button></form>
  <div class="card"><h3>${S.place}</h3><div class="chips wrap" id="mv">${stock.locations.map(l=>`<button aria-pressed="${same(l,s.location)}" data-l="${esc(l)}">${esc(l)}</button>`).join('')}<button id="ot">${S.otherPlace} …</button></div></div>
  ${s.status==='active'?`<button class="danger wide" id="em">${S.isEmpty}</button>`:''}`}`;
  $('#bk').onclick=()=>go('/#spulen');
  if($('#fnd'))$('#fnd').onclick=e=>act({action:f?'uncheck':'check',id:s.id},e.target);
  if(!stock.can||s.status==='archived')return;
  const val=i=>{const v=$(i).value.trim().replace(',','.');return v&&isFinite(v)?+v:null};
  const calc=()=>{
    const a=val('#gr'),t=val('#ta')??s.spoolWeight,ok=a!=null&&a>=0&&t>=0;$('#sv').disabled=!ok;
    if(!ok){$('#res').innerHTML='';return}
    const r=Math.max(0,a-t),d=Math.round(s.remaining)-Math.round(r);
    $('#res').innerHTML=`<b>${S.rest.replace('{g}',g(r))}</b> ${Math.abs(d)>=1?`<span>${(d>0?S.less:S.more).replace('{g}',g(Math.abs(d)))}</span>`:''}`;
  };
  $('#gr').oninput=$('#ta').oninput=calc;
  $('#wf').onsubmit=async e=>{e.preventDefault();if(val('#gr')==null)return;$('#sv').disabled=true;document.activeElement.blur();if(!await act({action:'weigh',id:s.id,gross:val('#gr'),tare:val('#ta')}))calc()};
  $('#mv').querySelectorAll('[data-l]').forEach(b=>b.onclick=()=>act({action:'move',id:s.id,location:b.dataset.l},b));
  $('#ot').onclick=()=>{const l=prompt(S.askPlace,s.location);if(l!=null)act({action:'move',id:s.id,location:l})};
  if($('#em'))$('#em').onclick=e=>{if(confirm(S.emptyAsk))act({action:'empty',id:s.id},e.target)};
}
document.addEventListener('visibilitychange',()=>{
  if(document.hidden||$('#app').hidden)return;
  if(tab==='printers')load();else refresh();
});
fetch('/api/status').then(r=>show(r.ok)).catch(()=>show(false));
</script>
</body>
</html>
""";
}
