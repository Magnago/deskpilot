const {chromium}=require('playwright-core'),{spawn}=require('node:child_process'),{createInterface}=require('node:readline');
const path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const ctx=await browser.newContext({offline:true,viewport:{width:960,height:560}});
 const p=await ctx.newPage();
 const mode={main:'--compare-main',other:'--compare-other',near:'--compare-near',browser:'--compare-browser'}[process.argv[3]];
 assert(mode);
 const child=spawn(path.resolve(process.argv[2]),[mode],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const exit=new Promise(resolve=>child.once('exit',resolve)),watch=setTimeout(()=>child.kill(),365000);
 let config,extent,events,offset,positions,seen,codes,frames,packets;
 try{
  for await(const line of createInterface({input:child.stdout})){
   const x=JSON.parse(line);
   let response;
   if(x.op==='result'){console.log(JSON.stringify({...x,version:browser.version()}));continue;}
   if(x.op==='start'){
    config=x;frames=[];packets=[];events=0;positions=[];seen=new Set();
    await p.setViewportSize({width:960,height:x.h});
    let v=x.seed;const used=new Set();
    codes=Array.from({length:80},()=>{do{v=(v*48271)%2147483647}while(used.has(v%9000));used.add(v%9000);return String(1000+v%9000)});
    assert.equal(new Set(codes).size,80);
    const title=x.alternate?'Estações de coleta · Robô DeskPilot':'Sampling stations · DeskPilot robot';
    await p.setContent('<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\'; style-src \'unsafe-inline\'">'+
      '<style>body{margin:0;font:21px Segoe UI;color:#1c394b}header{position:sticky;top:0;background:#51305e;color:white;height:'+x.header+'px;padding:0 36px;align-items:center;display:flex}section{display:grid;grid-template-columns:202px 1fr 210px;align-items:center;padding:0 36px;height:40px;font-variant-numeric:tabular-nums}section:nth-child(even){background:#f4edf4}b{color:#006a54}</style><header>'+title+'</header>'+
      codes.map((code,i)=>'<section><span>'+(x.alternate?'Estação ':'Station ')+String(i+1).padStart(2,'0')+'</span><span>'+(x.alternate?'Setor ':'Sector ')+String.fromCharCode(65+i%7)+' · '+(x.alternate?'Turno ':'Shift ')+(1+i%3)+'</span><b>'+(x.alternate?'Leitura ':'Reading ')+code+'</b></section>').join(''));
    extent=x.header+80*40-x.h;
    offset=await p.evaluate(a=>{
     window.events=0;
     window.addEventListener('wheel',e=>{window.events++;if(!a.step)e.preventDefault()},{passive:false});
     window.scrollTo(0,a.up?document.documentElement.scrollHeight:0);
     return window.scrollY;
    },x);
    assert.equal(offset,x.up?extent:0);
   }else if(x.op==='tick'){
    assert(Math.abs(x.delta)===1&&Number.isInteger(x.x)&&Number.isInteger(x.y));
    const expected=Math.min(extent,Math.max(0,offset-config.step*x.delta));
    await p.mouse.move(x.x,x.y);
    await p.mouse.wheel(0,-x.delta*(config.step||100));
    await p.waitForFunction(q=>window.events===q.events&&window.scrollY===q.expected,{events:++events,expected},{timeout:2500});
    offset=await p.evaluate(()=>window.scrollY);
    assert.equal(offset,expected);
   }else if(x.op==='capture'){
    const full=await p.evaluate(()=>Array.from(document.querySelectorAll('section')).flatMap((el,i)=>{
       const b=el.getBoundingClientRect();
       return b.top>=document.querySelector('header').getBoundingClientRect().bottom&&b.bottom<=innerHeight?[i+1]:[];
    }));
    frames.push({offset,full});
    response=(await p.screenshot()).toString('base64');
   }else if(x.op==='position'){
    assert.equal(offset,await p.evaluate(()=>window.scrollY));
   }else if(x.op==='shown'){
    assert.equal(frames[x.shown.at(-1)].offset,offset);
    packets.push(x.shown.map(id=>frames[id].offset));
    for(const id of x.shown){
      const frame=frames[id];
      if(positions.at(-1)!==frame.offset)positions.push(frame.offset);
      for(const i of frame.full)seen.add(i);
    }
    response='ok';
   }else if(x.op==='finish'){
    const low=Math.min(...seen),high=Math.max(...seen),missing=[];
    for(let i=low;i<=high;i++)if(!seen.has(i))missing.push(i);
    const a=codes[x.first-1],b=codes[x.row-1],winner=a>b?x.first:x.row;
    const expected=[a,b,String(winner).padStart(2,'0')].join(' ');
    const correct=expected===x.answer;
    response=JSON.stringify({offsets:positions,packets,events,low,high,missing,expected,correct,first:x.first,full:seen.has(x.row)&&seen.has(x.first)});
   }else throw Error('unexpected operation');
   child.stdin.write((response??JSON.stringify([100*offset/extent,100*config.h/(extent+config.h)]))+'\n');
  }
  process.exitCode=await exit??2;
 }finally{clearTimeout(watch);child.kill();await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=2})
