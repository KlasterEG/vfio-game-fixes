// Rebuild the static, GitHub-safe charts. No npm dependencies, network or game files.
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { strict as assert } from 'node:assert';
const source = name => readFileSync(new URL(name, import.meta.url), 'utf8').replace(/^\uFEFF/, '').trim();
const output = new URL('./charts/', import.meta.url);
mkdirSync(output, {recursive:true});

function rows(file) {
  // These specific CSVs only contain single-line fields without embedded commas.
  const split = line => line.split(',').map(x => x.replace(/^"(.*)"$/, '$1'));
  const [header, ...data] = source(file).split(/\r?\n/).map(split);
  return data.map(r => {
    assert.equal(r.length, header.length, file);
    return Object.fromEntries(header.map((k, i) => [k, r[i]]));
  });
}
const sum = a => a.reduce((x,y) => x + y, 0);
const trials = rows('Summary.csv');
const bins = rows('Summary-seconds.csv');
const events = rows('Z07_long.csv');
const z = Object.fromEntries(source('Z07_long.csv.txt').split(/\s+/).map(item => item.split('=')));
const history = rows('early-modes.csv');
const series = bins.filter(x => x.tag === 'Z07_long').map(x => +x.frames);
const stock = rows('stock-vsync.csv').filter(x => x.setting === 'Off' && x.trial === 'after');
const stockSeconds = 40.0006; // Full timer interval from the archived capture, including leading and trailing idle time.
const stockFrames = sum(stock.map(x => +x.frames_in_update));
const early = type => {
  const block = history.filter(x => x.treatment === type);
  assert(block.length && block.every(x => x.valid === 'True' && +x.cancelled === 0));
  const seconds = sum(block.map(x => +x.seconds)), frames = sum(block.map(x => +x.counted_frames));
  return { seconds, frames, fps: frames / seconds };
};
const direct = early('direct'), fast = early('fast');
const avg = +z.frames / +z.sec;
assert.equal(stockFrames, 93);
assert.equal(trials.length, 7);
assert.equal(+z.frames, 4762);
assert.equal(+z.policy, 39);
assert.equal(series.length, 80);
assert.equal(sum(series), +z.frames);
assert.equal(+events.at(-1).frame - +events[0].frame, +z.frames);
assert.equal(series.filter(v => v >= 60).length, 39);
assert.equal(+avg.toFixed(4), +z.fps);
assert.equal(+z.relayed, +z.completed);
assert.equal(+z.backgroundPolls + +z.cancelled + +z.poolErrors + +z.lateErrors, 0);
for (const r of trials) {
  const frames = bins.filter(x => x.tag === r.tag).map(x => +x.frames);
  assert.equal(+r.seconds_total, frames.length);
  assert.equal(+r.min_sec, Math.min(...frames));
  assert.equal(+r.max_sec, Math.max(...frames));
  assert.equal(+r.seconds_ge60, frames.filter(x => x >= 60).length);
}
// Check every Z07 bar against raw counter changes. Frame time is estimated at the midpoint of the poll gap.
const reconstructed = Array(80).fill(0);
for (let i=1; i<events.length; ++i) {
  const r = events[i];
  const k = Math.floor((+r.elapsed_ms - +r.query_gap_ms / 2) / 1000);
  if (k >= 0 && k < reconstructed.length) reconstructed[k] += +r.frame - +events[i-1].frame;
}
assert.deepEqual(reconstructed, series);

const ink='#f1f6fc', sub='#abc0d5', grid='#2a3a53', aqua='#5ee5c2', violet='#a99dfb', sky='#77bafc', gold='#ffc078';
const esc = s => String(s).replaceAll('&', '&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
const rect = (x,y,w,h,fill,r=0,a=1) => `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}" fill="${fill}" opacity="${a}"/>`;
const dot = (x,y,r,fill) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${fill}"/>`;
const line = (x,y,X,Y,color=grid,w=1,dash='') => `<path d="M${x} ${y}L${X} ${Y}" fill="none" stroke="${color}" stroke-width="${w}"${dash ? ' stroke-dasharray="'+dash+'"' : ''}/>`;
const txt = (x,y,value,size=19,fill=ink,weight=400,anchor='start',spacing=0) =>
  `<text x="${x}" y="${y}" font-size="${size}" fill="${fill}" font-weight="${weight}" text-anchor="${anchor}" letter-spacing="${spacing}">${esc(value)}</text>`;
const W=1080;
function render(lang) {
  const ru=lang==='ru', t=(en,rus) => ru?rus:en;
  const f=(v,n=2) => (+v).toFixed(n).replace('.',ru?',':'.');
  const sec=t('s','с'),ms=t('ms','мс');
  function card(name,num,title,desc,H,parts) {
    const svg=[
      `<svg xmlns="http://www.w3.org/2000/svg" width="1080" height="${H}" viewBox="0 0 1080 ${H}" role="img" aria-labelledby="title description" xml:lang="${lang}">`,
      `<title id="title">${esc(title)}</title><desc id="description">${esc(desc)}</desc>`,
      '<defs><linearGradient id="bg" x1="0" x2="1" y1="0" y2="1"><stop stop-color="#0e1d32"/><stop offset="1" stop-color="#101525"/></linearGradient></defs>',
      rect(0,0,W,H,'url(#bg)',22),
      '<g font-family="Segoe UI, Arial, sans-serif">',
      rect(37,31,9,9,aqua,2),rect(51,26,9,14,aqua,2),rect(65,20,9,20,aqua,2),
      txt(90,40,'SCRAPSCRAP   /   W5700',16,aqua,700,'start',1.8),
      txt(1040,40,'D3D11   /   '+num+'   /   03',16,sub,600,'end',1.5),
      txt(38,89,title,34,ink,700,'start',-0.65),
      ...parts, '</g></svg>'
    ].join('\n')+'\n';
    writeFileSync(new URL(name+'.'+lang+'.svg',output),svg);
  }
  {
    const items=[
      [t('Original game','Игра без модуля'),t('VSync off','VSync выкл.'),stockFrames/stockSeconds,stockSeconds,sky],
      [t('Direct writes','Прямая запись'),t('Early control','Ранний тест'),direct.fps,direct.seconds,'#92a7c7'],
      [t('RAM staging','Запись через ОЗУ'),t('Early module','Ранний модуль'),fast.fps,fast.seconds,violet],
      [t('Profile 39','Профиль 39'),'Z07 / Z2',avg,+z.sec,aqua]
    ];
    const x=330, width=578, d=[];
    for(const n of [0,15,30,45,60]) {
      const px=x+n/60*width;
      d.push(line(px,144,px,389),txt(px,131,n,17,sub,500,'middle'));
    }
    d.push(txt(1039,131,'FPS',17,sub,600,'end',1));
    items.forEach(([label,detail,value,duration,c],i)=>{
      const y=171+i*63;
      d.push(txt(38,y-1,label,21,ink,600),txt(38,y+22,detail+'   ·   '+Math.round(duration)+' '+sec,17,sub),
             rect(x,y-9,width,20,'#1d2b42',5),rect(x,y-9,width*value/60,20,c,5),
             txt(1040,y+10,f(value),30,c,700,'end',-.4));
    });
    d.push(line(38,409,1042,409),txt(38,442,t('Historical runs with different settings and launch flags. All rates use the full sampling window.',
      'Исторические замеры с разными настройками и параметрами запуска. Учитывается весь интервал.'),18,sub));
    card('overview','01',t('Frame submissions in the main menu','Подача кадров в главном меню'),
      items.map(([name,,fps]) => name+' '+f(fps)+' FPS').join('. '),468,d);
  }
  {
    const d=[],L=87,R=1038,step=(R-L)/series.length,base=344;
    const y=n => base-(n-50)*9.6;
    const header=[
      [t('Average','Среднее'),f(avg)+' FPS',aqua],
      [t('One-second range','За одну секунду'),Math.min(...series)+'–'+Math.max(...series)+' FPS',ink],
      [t('Seconds at 60+ FPS','Секунд с 60+ FPS'),series.filter(v=>v>=60).length+' / '+series.length,ink],
      [t('Frames submitted','Подано кадров'),String(z.frames).replace(/(\d)(\d{3})/,'$1 $2'),ink]
    ];
    header.forEach(([label,value,c],i)=>{
      const x=38+257*i;
      if(i) d.push(line(x-24,112,x-24,170));
      d.push(txt(x,125,label,17,sub,500),txt(x,165,value,33,c,700,'start',-.6));
    });
    for(const n of [50,55,60,65]){
      d.push(line(L,y(n),R,y(n),n===60?'#8297ac':grid,1,n===60?'5 5':''),
             txt(L-17,y(n)+6,n,17,sub,500,'end'));
    }
    const mid=i => L+step*(i+.5);
    for(let i=1;i<series.length;i++) d.push(line(mid(i-1),y(series[i-1]),mid(i),y(series[i]),'#7891aa',2.2));
    series.forEach((v,i)=>{
      d.push(dot(mid(i),y(v),5.4,'#0f1b30'),dot(mid(i),y(v),4,v>=60?aqua:gold));
    });
    for(const n of [0,10,20,30,40,50,60,70,80]){
      d.push(txt(L+n*step,base+29,n+(n===80?' '+sec:''),17,sub,500,'middle'));
    }
    d.push(dot(52,407,6,aqua),txt(68,414,'≥ 60 FPS',18,ink,500),
      dot(199,407,6,gold),txt(215,414,'< 60 FPS',18,ink,500),
      txt(1040,414,t('One point per second, aligned to the start of capture.','Одна точка на каждую секунду от начала замера.'),18,sub,400,'end'),
      line(38,437,1042,437),
      txt(38,476,t('Frame intervals','Интервалы между кадрами'),20,ink,600));
    [50,95,99].forEach((p,i)=>{
      let x=415+218*i;
      d.push(txt(x,476,'P'+p,17,sub,600),txt(x+50,476,f(z['p'+p+'ms'])+' '+ms,22,ink,600));
    });
    card('timeline','02',t('Profile 39 over 80 seconds','Профиль 39 за 80 секунд'),
      header.map(h=>h[0]+' '+h[1]).join('. '),505,d);
  }
  {
    const d=[],L=275,R=748, scale=n=>L+(n-30)/36*(R-L);
    d.push(txt(38,130,t('Run','Замер'),17,sub,600),txt(146,130,t('Profile','Профиль'),17,sub,600),
      txt(885,130,t('Mean FPS','Ср. FPS'),17,sub,600,'end'),txt(1039,130,'P95, '+ms,17,sub,600,'end'));
    d.push(rect(25,433,1029,45,'#163841',8));
    for (const n of [30,36,42,48,54,60,66]) {
      d.push(txt(scale(n),130,n,16,sub,500,'middle'),line(scale(n),144,scale(n),476,n===60?'#678397':grid,1,n===60?'5 5':''));
    }
    trials.forEach((r,i)=>{
      const y=166+i*48, pick=r.tag==='Z07_long',c=pick?aqua:sky;
      const a=scale(+r.min_sec),b=scale(+r.max_sec),v=+r.frames / +r.seconds;
      d.push(txt(38,y+7,r.tag.slice(0,3),20,pick?aqua:ink,700),
        txt(91,y+6,Math.round(+r.seconds)+' '+sec,16,sub,400),
        txt(184,y+7,r.policy,19,ink,500,'middle'),
        line(a,y,b,y,c,4),line(a,y-7,a,y+7,c,2),line(b,y-7,b,y+7,c,2),
        dot(scale(v),y,10,'#101d2e'),dot(scale(v),y,6.6,c),
        txt(885,y+7,f(v),21,c,700,'end'),txt(1039,y+7,f(r.p95_ms),20,ink,500,'end'));
    });
    d.push(line(38,496,1042,496),line(39,528,85,528,sky,4),dot(62,528,10,'#101d2e'),dot(62,528,6.6,sky),
      txt(105,535,t('Line = minimum to maximum FPS per second. Dot = average for the full run.',
          'Линия показывает разброс FPS по секундам. Точка отмечает среднее за весь замер.'),18,sub));
    card('profiles','03',t('Seven runs in one menu session','Семь замеров в одном сеансе'),
      t('Frame rate and P95 interval by profile. Z07 is the longest run.','Разброс FPS и P95 по профилям. Z07 — самый длинный замер.'),563,d);
  }
}
render('en');
render('ru');
console.log('Verified 7 captures, 80 one-second bins and '+events.length+' counter samples. Wrote 6 SVGs.');
