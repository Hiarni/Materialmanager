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
            .Replace("{{logout}}", T("Abmelden", "Sign out"))
            .Replace("{{STR}}", System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["offline"] = T("nicht verbunden", "not connected"),
                ["idle"] = T("bereit", "ready"),
                ["RUNNING"] = T("druckt", "printing"),
                ["PAUSE"] = T("pausiert", "paused"),
                ["PREPARE"] = T("bereitet vor", "preparing"),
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
main{max-width:560px;margin:0 auto;padding:calc(14px + env(safe-area-inset-top)) 14px calc(24px + env(safe-area-inset-bottom))}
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
.ghost{flex:0;background:none;border:0;color:var(--muted);padding:6px;min-height:0}
.foot{color:var(--muted);font-size:12px;text-align:center;margin-top:6px}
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
    <div id="printers"></div>
    <div class="card" id="recent" hidden><h3></h3><ul class="jobs"></ul></div>
    <div class="foot" id="foot"></div>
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
function show(app){$('#login').hidden=app;$('#app').hidden=!app;if(app){load();clearInterval(timer);timer=setInterval(load,3000)}else{clearInterval(timer);clearInterval(camTimer);camTimer=null;$('#pin').focus()}}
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
    const st=p.link!=='online'?'offline':(S[p.stage]?p.stage:'idle');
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
      ${data.control&&p.link==='online'?`<div class="btns">
        ${p.stage==='RUNNING'?`<button data-cmd="pause">${S.pause}</button>`:''}
        ${p.stage==='PAUSE'?`<button class="primary" data-cmd="resume">${S.resume}</button>`:''}
        ${active?`<button class="danger" data-cmd="stop">${S.stop}</button>`:''}
        <button data-cmd="${p.light?'light-off':'light-on'}">${S.light} ${p.light?S.off:S.on}</button></div>`:''}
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
  try{await api('/api/cmd',{id,cmd:c});setTimeout(load,800)}catch(e){alert(e.message)}finally{b.disabled=false}
}
const camCache={};
function refreshCams(){document.querySelectorAll('img[data-cam]').forEach(i=>{if(camCache[i.dataset.cam])i.src=camCache[i.dataset.cam]})}
let camBusy=false;
async function pullCams(){
  if(camBusy||document.hidden||!data)return;
  camBusy=true;
  try{for(const p of data.printers){
    if(!data.camera||!p.cameraEnabled||p.link!=='online')continue;
    try{const r=await fetch('/api/snap?id='+encodeURIComponent(p.id)+'&t='+Date.now());if(!r.ok)continue;
      const u=URL.createObjectURL(await r.blob());if(camCache[p.id])URL.revokeObjectURL(camCache[p.id]);camCache[p.id]=u;refreshCams()}catch{}
  }}finally{camBusy=false}
}
async function load(){
  if(busy||document.hidden)return;busy=true;
  try{data=await api('/api/status');render();if(!camTimer){pullCams();camTimer=setInterval(pullCams,4000)}}
  catch(e){if(e.message!=='login')$('#foot').textContent=S.lost}
  finally{busy=false}
}
document.addEventListener('visibilitychange',()=>{if(!document.hidden)load()});
fetch('/api/status').then(r=>show(r.ok)).catch(()=>show(false));
</script>
</body>
</html>
""";
}
