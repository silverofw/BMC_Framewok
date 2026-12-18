const $ = id => document.getElementById(id);
const params = new URLSearchParams(location.search);
$('src').value = params.get('src') || '';
$('out').value = params.get('out') || '';
const shots = {WS:'WS 全景',MS:'MS 中景',CU:'CU 特寫',ECU:'ECU 大特寫',OTS:'OTS 肩後',INSERT:'INSERT 道具特寫'};
const roles = {establish:'建立',setup:'鋪陳',turn:'轉折',result:'結果',reaction:'反應',closure:'收尾'};
for (const [id, items] of [['shot',shots],['role',roles]]) for (const [v,t] of Object.entries(items)) $(id).add(new Option(t,v));
let data, draft, selected=0, elapsed=0, playing=false, audioContext, source, audioStarted=0, audioOffset=0;
let audioCache, mixRequest=0, lintRequest=0, playRequest=0, loadRequest=0, timer, images=new Map(), undo=[], redo=[], loading=false, saving=false;
let building=false, library=[];
let inspectorSelection='';
const audioTracks={sfx:{mute:false,solo:false},music:{mute:false,solo:false}};
const visualTracks={picture:{hide:false,solo:false},camera:{hide:false,solo:false},fx:{hide:false,solo:false},checks:{hide:false,solo:false}};
const ctx=$('canvas').getContext('2d');
const groupMap = m => m.segments && Object.keys(m.segments).length ? m.segments : {'@beats':m.beats || []};
const key = e => JSON.stringify([e.segment,e.index]);
function list(){
 if(!data)return [];
 let t=0;
 return data.routes[$('route').value].flatMap(segment=>groupMap(draft)[segment].map((beat,index)=>{
  const entry={segment,index,beat,start:t};t+=beat.ms;return entry;
 }));
}
function duration(){return list().reduce((n,e)=>n+e.beat.ms,0);}
function chosen(){return list()[selected];}
function users(segment){return Object.entries(data.routes).filter(([,names])=>names.includes(segment)).map(([n])=>n);}
function changes(){
 const result=[], before=groupMap(data.manifest);
 for(const [segment,bs]of Object.entries(groupMap(draft)))bs.forEach((b,index)=>{
  const edit={segment,index};
  for(const f of ['ms','sfx','shot','focus','role','read','cut'])if(JSON.stringify(b[f])!==JSON.stringify(before[segment][index][f]))edit[f]=b[f];
  if(Object.keys(edit).length>2)result.push(edit);
 });return result;
}
function body(){return {src:data.src,out:data.out,revision:data.revision,route:$('route').value,edits:changes(),tracks:structuredClone(audioTracks)};}
async function request(path,payload){
 const r=await fetch(path,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(payload)});
 const d=await r.json();if(!r.ok)throw Error(d.error || 'HTTP '+r.status);return d;
}
function status(text,error=false){$('status').textContent=text;$('status').className=error?'error':'';}
function remember(){undo.push(structuredClone(draft));if(undo.length>80)undo.shift();redo=[];}
function mark(){
 const count=changes().length;$('dirty').textContent=count?'● '+count+' 拍尚未儲存':'已與檔案同步';
 $('save').disabled=saving||building||!count;$('undo').disabled=!undo.length;$('redo').disabled=!redo.length;
 $('build').disabled=building||saving||!data;$('build').textContent=count?'儲存並正式產出':'正式產出';productLabel();
}
function productLabel(){
 const changed=data&&changes().length,p=data?.product;
 $('product-status').textContent=changed?'草稿未儲存，成品尚未包含這些調整':p?.message||'';
 $('product-status').className=changed||p?.stale?'stale':'';
}
function eventTrack(s){return s.track||(/^synth:(seq|chord|slide|tri)(:|$)/.test(s.id)?'music':'sfx');}
function trackEnabled(track){const anySolo=Object.values(audioTracks).some(x=>x.solo);return !audioTracks[track].mute&&(!anySolo||audioTracks[track].solo);}
function applyTrackVisibility(){
 const anySolo=Object.values(visualTracks).some(x=>x.solo);
 for(const [track,id]of Object.entries({picture:'timeline',camera:'camera-track',fx:'fx-track',checks:'checks-track'}))$(id).classList.toggle('muted-track',visualTracks[track].hide||(anySolo&&!visualTracks[track].solo));
 for(const track of ['sfx','music'])$(track+'-track').classList.toggle('muted-track',!trackEnabled(track));
}
function renderTrackLabels(){
 $('track-labels').replaceChildren();const spacer=document.createElement('div');spacer.className='track-label-spacer';$('track-labels').append(spacer);
 for(const [track,title]of [['picture','畫面'],['camera','鏡頭'],['sfx','音效'],['music','配樂'],['fx','特效 · 唯讀'],['checks','檢查']]){
  const row=document.createElement('div');row.className='track-label '+track;const text=document.createElement('strong');text.textContent=title;row.append(text);
  const audio=track in audioTracks,settings=audio?audioTracks[track]:visualTracks[track];
  for(const [field,label]of [[audio?'mute':'hide',audio?'M':'隱'],['solo',audio?'S':'獨']]){
   const button=document.createElement('button');button.textContent=label;button.className=settings[field]?'active':'';
   button.title=audio?(field==='mute'?'靜音此軌':'獨奏此軌'):(field==='hide'?'淡化此軌標記，不改成品畫面':'獨覽此軌標記，不改成品畫面');
   button.onclick=()=>{
    const resume=playing;if(audio)stop();settings[field]=!settings[field];renderTrackLabels();applyTrackVisibility();
    if(audio&&data){audioCache=null;const attempt=playRequest;prepareAudio().then(()=>{if(resume&&attempt===playRequest)play().catch(e=>status(e.message,true));}).catch(e=>status(e.message,true));}
   };row.append(button);
  }$('track-labels').append(row);
 }applyTrackVisibility();
}
function moveSound(origin,soundIndex,absolute){
 const bs=list(),time=Math.max(0,Math.min(duration()-1,Math.round(absolute/10)*10));
 const targetIndex=bs.findIndex(e=>time<e.start+e.beat.ms),target=bs[Math.max(0,targetIndex)];
 const from=groupMap(draft)[origin.segment]?.[origin.index],event=from?.sfx?.[soundIndex];if(!event||!target)return false;
 if(from!==target.beat&&(target.beat.sfx||[]).length>=16){status('目標拍的聲音已達16筆，未移動。',true);return false;}
 remember();const moved={...event,offset_ms:time-target.start};
 if(from===target.beat)from.sfx[soundIndex]=moved;
 else{from.sfx.splice(soundIndex,1);target.beat.sfx=[...(target.beat.sfx||[]),moved];}
 selected=Math.max(0,targetIndex);invalidate();renderTimeline();renderInspector();return true;
}
function renderChecks(){
 const row=$('checks-track');row.replaceChildren();if(!data)return;const bs=list(),scale=Number($('zoom').value)/1000;
 for(const issue of latestIssues.filter(x=>x.route===$('route').value)){
  const marker=document.createElement('button');marker.className='lint-event '+issue.severity;marker.style.left=(bs[issue.index]?.start||0)*scale+'px';marker.textContent=issue.severity==='error'?'錯誤':'提醒';marker.title=issue.text;marker.onclick=()=>select(issue.index);row.append(marker);
 }
}
function renderAuxTracks(){
 if(!data)return;const bs=list(),scale=Number($('zoom').value)/1000,total=duration();
 for(const id of ['camera-track','sfx-track','music-track','fx-track','checks-track']){$(id).replaceChildren();$(id).style.width=total*scale+'px';}
 bs.forEach((e,i)=>{
  const clip=document.createElement('button');clip.className='track-clip'+(e.beat.cut?' cut':'');clip.style.left=e.start*scale+'px';clip.style.width=Math.max(2,e.beat.ms*scale)+'px';clip.textContent=(e.beat.shot||'—')+' · '+(roles[e.beat.role]||'未填')+(e.beat.cut?' ⏐硬切':'');clip.title=e.beat.read||'';clip.onclick=()=>select(i);$('camera-track').append(clip);
  const effects=data.frames[e.beat.frame]?.fx||[];
  if(effects.length){const effect=document.createElement('button');effect.className='track-clip';effect.style.left=e.start*scale+'px';effect.style.width=Math.max(2,e.beat.ms*scale)+'px';effect.textContent=effects.map(f=>typeof f==='string'?f:f.type).join('、');effect.title='已烘焙成品，唯讀：'+JSON.stringify(effects);effect.onclick=()=>select(i);$('fx-track').append(effect);}
  (e.beat.sfx||[]).forEach((s,si)=>{
   const chip=document.createElement('button'),track=eventTrack(s);chip.className='audio-event';chip.textContent=s.id;chip.title=`${s.id}\n${e.segment}[${e.index}] · offset ${s.offset_ms||0}ms · gain ${s.gain??1}`;
   const original=e.start+(s.offset_ms||0);chip.style.left=Math.max(0,original)*scale+'px';chip.onclick=()=>{if(!chip.dragged)select(i);};
   chip.onpointerdown=ev=>{
    if(ev.button!==0)return;ev.preventDefault();ev.stopPropagation();stop();const x=ev.clientX,id=ev.pointerId;let moved=false,time=original;chip.setPointerCapture(id);
    chip.onpointermove=event=>{time=Math.max(0,Math.min(total-1,original+(event.clientX-x)/scale));moved=Math.abs(event.clientX-x)>2;chip.style.left=time*scale+'px';};
    const finish=()=>{chip.onpointermove=null;chip.onpointerup=null;chip.onpointercancel=null;if(chip.hasPointerCapture(id))chip.releasePointerCapture(id);};
    chip.onpointerup=event=>{if(event.pointerId!==id)return;finish();chip.dragged=moved;if(moved)moveSound(e,si,time);else select(i);};
    chip.onpointercancel=()=>{finish();chip.style.left=Math.max(0,original)*scale+'px';};
   };$(track+'-track').append(chip);
  });
 });renderChecks();applyTrackVisibility();
}
function stop(reset=false){
 playRequest++;
 if(playing)elapsed=Math.min(duration(),Math.max(0,(audioContext.currentTime-audioStarted+audioOffset)*1000));
 playing=false;if(source){source.onended=null;try{source.stop();}catch{}source=null;}
 if(reset)elapsed=0;$('play').textContent='▶ 播放';draw();
}
function invalidate(){
 stop();audioCache=null;mixRequest++;clearTimeout(timer);mark();timer=setTimeout(()=>{check();prepareAudio();},300);
}
function update(fields){if(!chosen())return;remember();Object.assign(chosen().beat,fields);invalidate();renderTimeline();renderInspector();}
function select(index,seek=true){selected=Math.max(0,Math.min(index,list().length-1));if(seek){stop();elapsed=chosen()?.start||0;}renderTimeline();renderInspector();draw();}
function seek(ms){
 if(!data||loading)return;
 stop();elapsed=Math.max(0,Math.min(duration(),Math.round(ms)));
 const bs=list(),index=bs.findIndex(e=>elapsed<e.start+e.beat.ms),next=index<0?bs.length-1:index;
 if(next!==selected){
  selected=next;Array.from($('timeline').children).forEach((el,i)=>el.classList.toggle('selected',i===selected));renderInspector();
 }
 draw();
}
function scrubTime(clientX){
 const viewport=$('timeline-scroll');
 return (clientX-viewport.getBoundingClientRect().left+viewport.scrollLeft-14)/(Number($('zoom').value)/1000);
}
function beginScrub(event){
 if(!data||loading||event.button!==0)return;
 event.preventDefault();event.stopPropagation();
 const target=event.currentTarget,id=event.pointerId,resume=playing,route=$('route').value,current=data;
 target.setPointerCapture(id);seek(scrubTime(event.clientX));
 const finish=()=>{target.onpointermove=null;target.onpointerup=null;target.onpointercancel=null;if(target.hasPointerCapture(id))target.releasePointerCapture(id);};
 target.onpointermove=e=>{if(e.pointerId===id)seek(scrubTime(e.clientX));};
 target.onpointerup=e=>{if(e.pointerId!==id)return;seek(scrubTime(e.clientX));finish();if(resume&&data===current&&$('route').value===route)play().catch(x=>status(x.message,true));};
 target.onpointercancel=e=>{if(e.pointerId===id)finish();};
}
function renderTimeline(){
 const bs=list(),scale=Number($('zoom').value)/1000,total=duration();$('timeline').replaceChildren();$('ruler').replaceChildren();
 $('ruler').style.width=total*scale+'px';
 for(let t=0;t<=total;t+=1000){const span=document.createElement('span');span.style.left=t*scale+'px';span.textContent=(t/1000)+'s';$('ruler').append(span);}
 bs.forEach((e,i)=>{
  const el=document.createElement('div');el.className='beat'+(i===selected?' selected':'')+(users(e.segment).length>1?' shared':'');
  el.style.width=Math.max(2,e.beat.ms*scale)+'px';el.title=`第${i+1}拍 · ${e.segment}[${e.index}] · ${e.beat.frame} · ${e.beat.ms}ms\n${e.beat.read || ''}`;
  const image=document.createElement('img'), frame=data.frames[e.beat.frame];
  if(frame?.exists){image.src=frame.url;image.alt=e.beat.frame;el.append(image);}else{const x=document.createElement('div');x.className='not-ready';x.textContent='未轉換';el.append(x);}
  for(const [className,text]of [['frame',e.beat.frame],['meta',e.beat.ms+'ms']]){const x=document.createElement('div');x.className=className;x.textContent=text;el.append(x);}

  el.onclick=()=>select(i);
  const handle=document.createElement('div');handle.className='handle';handle.title='拖曳調整拍長，10ms一格';
  handle.onpointerdown=ev=>{
   ev.preventDefault();ev.stopPropagation();stop();selected=i;const x=ev.clientX,old=e.beat.ms,previous=structuredClone(draft);let moved=false;
   handle.setPointerCapture(ev.pointerId);
   handle.onpointermove=event=>{const ms=Math.max(10,Math.min(30000,Math.round((old+(event.clientX-x)/scale)/10)*10));e.beat.ms=ms;el.style.width=ms*scale+'px';$('ms').value=ms;moved=ms!==old;};
   handle.onpointerup=event=>{handle.releasePointerCapture(event.pointerId);handle.onpointermove=null;handle.onpointerup=null;if(moved){undo.push(previous);redo=[];invalidate();}renderTimeline();renderInspector();draw();};
   handle.onpointercancel=()=>{draft=previous;handle.onpointermove=null;renderTimeline();renderInspector();draw();};
  };
  handle.onclick=ev=>ev.stopPropagation();el.append(handle);$('timeline').append(el);
 });
 $('route-meta').textContent=bs.length+' 拍 · '+(total/1000).toFixed(3)+' 秒';renderAuxTracks();draw();
}
function renderInspector(){
 const e=chosen();if(!e)return;const b=e.beat;
 const identity=JSON.stringify([data.src,$('route').value,e.segment,e.index]);
 if(identity!==inspectorSelection){$('beat-inspector').scrollTop=0;inspectorSelection=identity;}
 $('beat-title').textContent='第 '+(selected+1)+' 拍';$('beat-frame').textContent=e.segment+' ['+e.index+'] · '+b.frame;
 const shared=users(e.segment);$('shared').hidden=shared.length<2;$('shared').textContent='共用段落；修改會影響：'+shared.join('、');
 $('ms').value=b.ms;$('shot').value=b.shot||'';$('role').value=b.role||'';$('cut').checked=!!b.cut;$('fx').value=b.focus?.[0]??0;$('fy').value=b.focus?.[1]??0;$('read').value=b.read||'';
 $('sounds').replaceChildren();
 (b.sfx||[]).forEach((s,i)=>{
  const row=document.createElement('div');row.className='sound';const top=document.createElement('div');top.className='sound-top';
  const input=document.createElement('input');input.value=s.id;input.setAttribute('list','sfx-ids');input.setAttribute('aria-label','音效或配樂id');input.onchange=()=>editSound(i,{id:input.value});
  const remove=document.createElement('button');remove.textContent='移除';remove.onclick=()=>update({sfx:b.sfx.filter((_,n)=>n!==i)});top.append(input,remove);
  const values=document.createElement('div');values.className='sound-values';
  for(const [field,title,value,step,min,max]of [['offset_ms','位移 ms',s.offset_ms||0,10,-10000,60000],['gain','音量倍率',s.gain??1,.05,0,4]]){
   const label=document.createElement('label');label.textContent=title;const x=document.createElement('input');x.type='number';x.value=value;x.step=step;x.min=min;x.max=max;
   x.onchange=()=>{if(x.checkValidity())editSound(i,{[field]:Number(x.value)});else x.reportValidity();};label.append(x);values.append(label);
  }
  const classification=document.createElement('select');classification.className='sound-track-select';
  for(const [v,t]of [['auto','自動分類（'+(eventTrack(s)==='music'?'配樂':'音效')+'）'],['sfx','動作音效'],['music','配樂']])classification.add(new Option(t,v));
  classification.value=s.track||'auto';classification.onchange=()=>editSound(i,{track:classification.value});
  row.append(top,classification,values);$('sounds').append(row);
 });
}
function editSound(i,fields){const ss=structuredClone(chosen().beat.sfx||[]);Object.assign(ss[i],fields);if(ss[i].track==='auto')delete ss[i].track;update({sfx:ss});}
function renderIssues(issues,extra=[]){
 $('issues').replaceChildren();$('lint-count').textContent=(issues.filter(i=>i.severity==='error').length)+' 錯誤 · '+(issues.filter(i=>i.severity==='warning').length+extra.length)+' 提醒';
 for(const issue of [...issues,...extra.map(text=>({text,severity:'warning'}))]){
  const button=document.createElement('button');button.className='issue '+issue.severity;button.textContent=issue.text;
  button.onclick=()=>{if(issue.route){stop();$('route').value=issue.route;select(issue.index);const el=$('timeline').children[issue.index];el?.scrollIntoView({block:'nearest',inline:'center'});}};$('issues').append(button);
 }
 renderChecks();
 if(!issues.length&&!extra.length){const p=document.createElement('p');p.className='muted';p.textContent='鏡頭檢查通過。';$('issues').append(p);}
}
let latestIssues=[],soundWarnings=[];
async function check(){
 if(!data)return;const n=++lintRequest;
 try{const d=await request('/api/cutscene/lint',body());if(n!==lintRequest)return;latestIssues=d.issues;renderIssues(latestIssues,soundWarnings);}catch(e){if(n===lintRequest)status(e.message,true);}
}
async function prepareAudio(){
 if(!data)return;const n=++mixRequest,payload=body(),signature=JSON.stringify(payload);$('audio-state').textContent='混音中…';
 try{
  const d=await request('/api/cutscene/mix',payload);if(n!==mixRequest)return;
  const r=await fetch(d.url);if(!r.ok)throw Error('音軌讀取失敗');const bytes=await r.arrayBuffer();if(n!==mixRequest)return;
  audioCache={bytes,signature};soundWarnings=d.warnings||[];renderIssues(latestIssues,soundWarnings);$('audio-state').textContent=d.cached?'音軌就緒 · 快取':'音軌就緒';return audioCache;
 }catch(e){if(n===mixRequest){$('audio-state').textContent='音軌未就緒';status(e.message,true);}return null;}
}
function position(){return playing?Math.min(duration(),(audioContext.currentTime-audioStarted+audioOffset)*1000):elapsed;}
function draw(){
 if(!data)return;const bs=list(),t=position(),entry=bs.find(e=>t>=e.start&&t<e.start+e.beat.ms)||bs.at(-1);
 ctx.clearRect(0,0,146,82);if(entry){const im=images.get(entry.beat.frame);$('missing').hidden=!!im;if(im){ctx.imageSmoothingEnabled=false;ctx.drawImage(im,0,0,146,82);if($('focus-toggle').checked&&entry.beat.focus){const[x,y]=entry.beat.focus;ctx.fillStyle='#ff765d';ctx.fillRect(Math.round(x)-2,Math.round(y),5,1);ctx.fillRect(Math.round(x),Math.round(y)-2,1,5);}}}
 $('clock').textContent=(Math.max(0,t)/1000).toFixed(3)+' / '+(duration()/1000).toFixed(3)+' 秒';$('playhead').style.left=(14+Math.max(0,t)*Number($('zoom').value)/1000)+'px';
 $('playhead').setAttribute('aria-valuemax',duration());$('playhead').setAttribute('aria-valuenow',Math.round(Math.max(0,t)));$('playhead').setAttribute('aria-valuetext',(Math.max(0,t)/1000).toFixed(3)+' 秒');
 if(playing){const viewport=$('timeline-scroll'),x=t*Number($('zoom').value)/1000;if(x>viewport.scrollLeft+viewport.clientWidth-40)viewport.scrollLeft=x-viewport.clientWidth+80;requestAnimationFrame(draw);}
}
async function play(fromSelection=false){
 if(!data||loading)return;
 if(playing&&!fromSelection){stop();return;}
 stop();const attempt=playRequest;if(fromSelection)elapsed=chosen()?.start||0;if(elapsed>=duration())elapsed=0;
 const missing=list().filter(e=>!images.has(e.beat.frame));if(missing.length){status('此路線有未轉換或尚未載入的幀：'+[...new Set(missing.map(e=>e.beat.frame))].join('、'),true);return;}
 audioContext ||= new AudioContext();await audioContext.resume();if(attempt!==playRequest)return;
 const signature=JSON.stringify(body());let prepared=audioCache;
 if(!prepared||prepared.signature!==signature)prepared=await prepareAudio();
 if(!prepared||prepared.signature!==JSON.stringify(body())||attempt!==playRequest)return;
 const buffer=await audioContext.decodeAudioData(prepared.bytes.slice(0));if(signature!==JSON.stringify(body())||attempt!==playRequest)return;
 source=audioContext.createBufferSource();source.buffer=buffer;source.connect(audioContext.destination);
 audioOffset=elapsed/1000;audioStarted=audioContext.currentTime;playing=true;$('play').textContent='Ⅱ 暫停';
 source.onended=()=>{playing=false;source=null;elapsed=duration();$('play').textContent='▶ 播放';draw();};source.start(0,audioOffset);draw();
}
function resize(){const box=$('stage'),scale=Math.max(1,Math.floor(Math.min((box.clientWidth-20)/146,(box.clientHeight-20)/82)));$('canvas').style.width=146*scale+'px';$('canvas').style.height=82*scale+'px';draw();}
async function load(){
 if(saving||building)return;
 if(data&&changes().length&&!confirm('捨棄尚未儲存的調整並重新載入？'))return;
 const attempt=++loadRequest;stop(true);mixRequest++;lintRequest++;audioCache=null;clearTimeout(timer);loading=true;status('載入 manifest 與像素幀…');
 try{
  const q=new URLSearchParams({src:$('src').value,out:$('out').value}),r=await fetch('/api/cutscene?'+q);const d=await r.json();if(attempt!==loadRequest)return;if(!r.ok)throw Error(d.error||'載入失敗');
  data=d;draft=structuredClone(d.manifest);images=new Map();undo=[];redo=[];selected=0;elapsed=0;
  $('route').replaceChildren();for(const name of Object.keys(data.routes))$('route').add(new Option(name,name));
  $('sfx-ids').replaceChildren();for(const id of data.sfx_ids)$('sfx-ids').append(new Option(id,id));
  for(const id of ['route','play','from','stop','add-sfx'])$(id).disabled=false;
  renderTrackLabels();mark();renderTimeline();renderInspector();resize();$('backup').textContent='';
  await Promise.all(Object.entries(data.frames).filter(([,f])=>f.exists).map(([fid,f])=>new Promise(resolve=>{const image=new Image();image.onload=()=>{if(attempt===loadRequest){images.set(fid,image);draw();}resolve();};image.onerror=resolve;image.src=f.url;})));
  if(attempt!==loadRequest)return;
  const url=new URL(location);url.search=q.toString();history.replaceState(null,'',url);status('已載入 '+Object.keys(data.routes).length+' 條路線；修改只在此分頁。');check();prepareAudio();
 }catch(e){if(attempt===loadRequest)status(e.message,true);}finally{if(attempt===loadRequest)loading=false;}
}
async function save(){
 if(!data||saving||building)return;stop();saving=true;$('save').disabled=true;$('load').disabled=true;$('animation').disabled=true;const savedDraft=structuredClone(draft),current=data;
 try{const r=await request('/api/cutscene/save',body());if(data!==current)return;data.revision=r.revision;data.manifest=savedDraft;if(r.product)data.product=r.product;if(JSON.stringify(draft)===JSON.stringify(savedDraft)){undo=[];redo=[];}mark();$('backup').textContent=r.backup?'備份：'+r.backup:'檔案沒有變更';status('已儲存；正式幀與MP4不會自動重產。');check();}catch(e){if(data===current)status(e.message,true);}finally{saving=false;$('load').disabled=false;$('animation').disabled=false;mark();}
}
async function refreshProduct(){
 const q=new URLSearchParams({src:data.src,out:data.out}),r=await fetch('/api/cutscene?'+q),fresh=await r.json();if(!r.ok)throw Error(fresh.error||'無法重載成品');
 data.product=fresh.product;data.frames=fresh.frames;images=new Map();
 await Promise.all(Object.entries(fresh.frames).filter(([,f])=>f.exists).map(([fid,f])=>new Promise(resolve=>{const image=new Image();image.onload=()=>{images.set(fid,image);resolve();};image.onerror=resolve;image.src=f.url;})));
 renderTimeline();renderInspector();mark();draw();
}
async function produce(){
 if(!data||building||loading||saving)return;
 if(changes().length){await save();if(changes().length)return;}
 stop();building=true;$('animation').disabled=true;$('load').disabled=true;$('src').disabled=true;$('out').disabled=true;mark();$('save').disabled=true;
 $('build-state').hidden=false;$('build-errors').replaceChildren();$('build-progress').value=0;
 try{
  let job=await request('/api/cutscene/build',body());
  while(true){
   $('build-label').textContent=job.state==='done'?'正式產出完成':job.state==='failed'?'正式產出失敗，保留舊成品':'背景產出中 · '+job.progress+'%';
   $('build-progress').value=job.progress;$('build-log').textContent=job.log_tail||'';$('build-errors').replaceChildren();
   for(const text of [...(job.errors||[]),...(job.camera_warnings||[]),...(job.sfx_warnings||[])]){const line=document.createElement('div');line.className='build-error';line.textContent=text;$('build-errors').append(line);}
   if(!['queued','running'].includes(job.state)){if(job.state==='done'){await refreshProduct();status('正式產出已更新，幀圖與成品狀態已重新載入。');}else status('正式產出未通過，請看錯誤與紀錄。',true);break;}
   await new Promise(resolve=>setTimeout(resolve,1000));const r=await fetch('/api/cutscene/build?id='+encodeURIComponent(job.id));job=await r.json();if(!r.ok)throw Error(job.error||'產出狀態讀取失敗');
  }
 }catch(e){status(e.message,true);$('build-label').textContent='正式產出未完成';}
 finally{building=false;$('animation').disabled=false;$('load').disabled=false;$('src').disabled=false;$('out').disabled=false;mark();}
}
async function initialize(){
 renderTrackLabels();
 try{
  const response=await fetch('/api/cutscene/catalog');const result=await response.json();if(!response.ok)throw Error(result.error||'動畫清單讀取失敗');library=result.animations;
  for(const [i,item]of library.entries())$('animation').add(new Option(item.name+(item.available?'':' · 來源待填'),String(i)));
  if(!params.has('src')&&!params.has('out')){
   const index=library.findIndex(x=>x.available);if(index>=0){$('animation').value=String(index);$('src').value=library[index].src;$('out').value=library[index].out;}
  }else{const norm=x=>x.replaceAll('\\','/').toLowerCase();const index=library.findIndex(x=>norm(x.src)===norm($('src').value)&&norm(x.out)===norm($('out').value));$('animation').value=index<0?'':String(index);}
  if($('src').value&&$('out').value)await load();else status('選擇有來源的動畫，或手填原圖與像素幀資料夾。');
 }catch(e){status(e.message+'；仍可手填來源載入。',true);}
}
$('animation').onchange=()=>{
 if(building||saving)return;
 if(data&&changes().length&&!confirm('切換動畫會捨棄尚未儲存的調整，是否繼續？')){const i=library.findIndex(x=>x.src===data.src&&x.out===data.out);$('animation').value=i<0?'':String(i);return;}
 const value=$('animation').value;if(value==='')return;const item=library[Number(value)];stop(true);loadRequest++;mixRequest++;lintRequest++;loading=false;clearTimeout(timer);data=null;draft=null;images=new Map();audioCache=null;undo=[];redo=[];latestIssues=[];
 $('src').value=item.src;$('out').value=item.out;$('timeline').replaceChildren();$('ruler').replaceChildren();for(const id of ['camera-track','sfx-track','music-track','fx-track','checks-track'])$(id).replaceChildren();
 for(const id of ['route','play','from','stop','add-sfx','save','build','undo','redo'])$(id).disabled=true;
 $('issues').replaceChildren();$('sounds').replaceChildren();$('beat-title').textContent='選取一拍';$('shared').hidden=true;$('beat-frame').textContent='';$('clock').textContent='0.000 / 0.000 秒';$('missing').hidden=true;
 ctx.clearRect(0,0,146,82);$('product-status').textContent='';$('dirty').textContent='';
 if(item.available)load();else status(item.message+'；請填入來源後按載入。',true);
};
$('build').onclick=produce;
$('load').onclick=load;$('save').onclick=save;$('play').onclick=()=>play().catch(e=>status(e.message,true));$('from').onclick=()=>play(true).catch(e=>status(e.message,true));$('stop').onclick=()=>stop(true);
$('playhead').onpointerdown=beginScrub;$('ruler').onpointerdown=beginScrub;
$('playhead').onclick=e=>e.stopPropagation();
$('playhead').onkeydown=e=>{const step=e.shiftKey?100:10;const time={ArrowLeft:position()-step,ArrowRight:position()+step,Home:0,End:duration()}[e.key];if(time!==undefined){e.preventDefault();seek(time);}};
$('route').onchange=()=>{stop(true);selected=0;audioCache=null;renderTimeline();renderInspector();prepareAudio();};$('zoom').onchange=renderTimeline;$('focus-toggle').onchange=draw;
$('ms').onchange=()=>{if($('ms').checkValidity())update({ms:Number($('ms').value)});else $('ms').reportValidity();};
for(const id of ['shot','role','read'])$(id).onchange=()=>update({[id]:$(id).value});$('cut').onchange=()=>update({cut:$('cut').checked});
for(const id of ['fx','fy'])$(id).onchange=()=>{if($(id).checkValidity())update({focus:[Number($('fx').value),Number($('fy').value)]});else $(id).reportValidity();};
$('add-sfx').onclick=()=>update({sfx:[...(chosen()?.beat.sfx||[]),{id:'synth:blip',offset_ms:0,gain:1}]});
function restore(isRedo){const from=isRedo?redo:undo,to=isRedo?undo:redo;if(!from.length)return;stop();to.push(structuredClone(draft));draft=from.pop();invalidate();renderTimeline();renderInspector();}
$('undo').onclick=()=>restore(false);$('redo').onclick=()=>restore(true);
window.addEventListener('beforeunload',e=>{if(data&&changes().length){e.preventDefault();e.returnValue='';}});
document.addEventListener('keydown',e=>{if(e.ctrlKey&&e.key.toLowerCase()==='s'){e.preventDefault();save();}else if(!['INPUT','TEXTAREA','SELECT'].includes(e.target.tagName)&&e.code==='Space'){e.preventDefault();play().catch(x=>status(x.message,true));}});
new ResizeObserver(resize).observe($('stage'));
initialize();
