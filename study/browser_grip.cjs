// Disposable offline Chrome context. Only the synthetic page receives mouse events.
const {chromium}=require('playwright-core');
const {spawn}=require('node:child_process');
const {createInterface}=require('node:readline');
const path=require('node:path'),assert=require('node:assert/strict');
async function trial(browser){
 const context=await browser.newContext({viewport:{width:780,height:350},offline:true});
 let page;
 const child=spawn(path.resolve(process.argv[2]),['--browser-grip'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const finished=new Promise((resolve,reject)=>{child.on('exit',resolve);child.on('error',reject)});
 const watchdog=setTimeout(()=>child.kill(),90000);
 let completed=0;
 try{
  for await(const line of createInterface({input:child.stdout})){
   const {op,x,y,scenario,robot,status,samples,checks}=JSON.parse(line);
   if(op==='begin'){
    if(page)await page.close();
    page=await context.newPage();
    await page.setContent(`<!doctype html><meta charset="UTF-8">
      <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
      <style>body{font:18px Segoe UI;background:#f1f6fa;color:#143354;user-select:none}
      div{position:absolute;display:grid;place-items:center;border-radius:10px}
      #source{left:32px;top:100px;width:126px;height:80px;background:#164868;color:white}
      #other{top:248px;left:32px;background:#e8daaa;padding:10px}
      #folder{left:545px;top:160px;width:162px;height:120px;background:#b8e6d5}
      </style><div id="source">Report</div><div id="other">Notes</div><div id="folder">Reviewed</div>`);
    await page.evaluate(kind=>{
      const origin=document.querySelector('#source'),other=document.querySelector('#other'),folder=document.querySelector('#folder');
      const log=window.record={moves:[],downs:0,ups:0,escapes:0,drops:0,stale:0,held:false,interrupted:false};
      let id=-1;
      window.replaceFolder=()=>{
        const replacement=folder.cloneNode(true);
        replacement.textContent='Replacement';
        folder.replaceWith(replacement);
      };
      window.check=()=>[origin.hasPointerCapture(id)?'origin':other.hasPointerCapture(id)?'other':'none',
        folder.isConnected?'original':'changed'].join(' ');
      document.onkeydown=e=>{if(e.key==='Escape'){log.escapes++;log.interrupted=true}};
      origin.onpointerdown=e=>{
        log.downs++;id=e.pointerId;log.held=true;log.start=performance.now();
        origin.setPointerCapture(id);
      };
      document.onpointermove=e=>{
        if(!log.held)return;
        log.moves.push([Math.round(performance.now()-log.start),e.clientX,e.clientY]);
        if(log.interrupted)log.stale++;
        if(e.clientX>=300&&!log.changedAt){
          if(kind==='mid')window.replaceFolder();
          if(kind==='lost'){origin.releasePointerCapture(id);log.interrupted=true}
          if(kind==='transfer'){other.setPointerCapture(id);log.interrupted=true}
          if(['mid','lost','transfer'].includes(kind))log.changedAt=log.moves.length;
        }
        if(kind==='last'&&e.clientX===626&&e.clientY===220&&folder.isConnected){
          window.replaceFolder();log.changedAt=log.moves.length;
        }
      };
      document.onpointerup=e=>{
        log.ups++;log.held=false;log.ms=Math.round(performance.now()-log.start);
        if(e.target===origin&&!log.interrupted&&document.elementFromPoint(e.clientX,e.clientY)?.id==='folder'){
          log.drops++;document.querySelector('#folder').append(origin);
        }
      };
    },scenario);
    // Wait for the new document's layout to reach the compositor before
    // starting the trial. There is no fixture delay during the drag.
    await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve()))));
    assert.equal(await page.evaluate(()=>document.elementFromPoint(95,140)?.id),'source');
   }else if(op==='approach'){
    await page.mouse.move(x,y);
    if(scenario==='approach')await page.evaluate(()=>window.replaceFolder());
   }else if(op==='down')await page.mouse.down();
   else if(op==='move')await page.mouse.move(x,y);
   else if(op==='cancel')await page.keyboard.press('Escape');
   else if(op==='up')await page.mouse.up();
   else if(op==='result'){
     const result=await page.evaluate(()=>({...window.record,inside:document.querySelector('#source').parentElement.id==='folder',
       intact:document.querySelector('#other').textContent==='Notes',owner:window.check().split(' ')[0]}));
     const expected=scenario==='clean'||scenario==='repeat';
     assert.equal(result.downs,scenario==='approach'?0:1);
     assert.equal(result.ups,result.downs);assert.equal(result.held,false);assert.equal(result.owner,'none');
     assert.equal(result.drops,+expected);assert.equal(result.inside,expected);assert(result.intact);
     assert.equal(result.escapes,+['mid','last'].includes(scenario));assert.equal(result.stale,0);
     assert.equal(result.moves.length,samples);
     if(scenario==='lost'||scenario==='transfer')assert.equal(samples,result.changedAt);
     if(expected)assert.deepEqual(result.moves.at(-1).slice(1),[626,220]);
     console.log(JSON.stringify({version:browser.version(),scenario,robot,status,samples,checks,...result}));
     completed++;child.stdin.write('ok\n');continue;
   }else assert.equal(op,'probe');
   const state=await page.evaluate(()=>window.check());
   child.stdin.write(state+'\n');
  }
  assert.equal(await finished,0);assert.equal(completed,14);
 }finally{clearTimeout(watchdog);if(child.exitCode===null)child.kill()}
}
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 try{await trial(browser)}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
