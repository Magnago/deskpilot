// Synthetic, offline Chrome fixture for ReadingStudy. No desktop events.
const assert=require('node:assert/strict'),{chromium}=require('playwright-core');
const {spawn}=require('node:child_process'),{createInterface}=require('node:readline'),path=require('node:path');
const planner=process.argv[3]==='planner';
const html='<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\'; style-src \'unsafe-inline\'"><style>body{margin:0;background:white;color:#152d43;font:24px Consolas,monospace}main{display:grid;grid-template-columns:repeat(4,240px)}section{height:192px;display:grid;place-content:center;line-height:36px}strong{color:#24705e}#pane{width:760px;overflow:auto;overscroll-behavior:contain;scroll-behavior:auto}article{height:3200px;line-height:32px}</style>';
async function run(browser){
  const ctx=await browser.newContext({offline:true,viewport:{width:960,height:576},deviceScaleFactor:1});
  const page=await ctx.newPage();
  const child=spawn(path.resolve(process.argv[2]),[planner?'--reading-planner':'--reading-browser'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
  const finished=new Promise(resolve=>child.once('exit',resolve));
  const watchdog=setTimeout(()=>child.kill(),200000);
  const write=data=>child.stdin.write(data+'\n');
  let first,top,step,height,events,amount,pageMode=false;
  try{
    await page.setContent(html+'<main></main>');
    for await(const line of createInterface({input:child.stdout})){
      const x=JSON.parse(line);
      if(x.op==='image'){
        assert(!pageMode);
        await page.evaluate(({zone,change})=>{
          document.querySelector('main').innerHTML=Array.from({length:12},(_,i)=>{
            const code=String(i+1).padStart(2,'0');
            return '<section>Item '+code+'<strong>$ 1'+code+'.'+(change&&zone===i+1?'70':'10')+'</strong></section>';
          }).join('');
        },x);
        write((await page.screenshot()).toString('base64'));
      }else if(x.op==='start'){
        pageMode=true;
        step=x.step;height=x.height;
        await page.setContent(html+'<div id="pane" style="height:'+height+'px"><article>'+
          Array.from({length:100},(_,i)=>'Record '+i+' — campus reading exercise').join('<br>')+'</article></div>');
        top=first=await page.evaluate(({step,direction})=>{
          const pane=document.getElementById('pane');
          window.events=0;
          pane.addEventListener('wheel',e=>{window.events++;if(!step)e.preventDefault()},{passive:false});
          if(pane.scrollHeight!==3200)throw Error('Unknown scroll extent');
          pane.scrollTop=direction<0?352:1920;
          return pane.scrollTop;
        },x);
        events=amount=0;
        await page.mouse.move(328,176);
        write(100*top/(3200-height));
      }else if(x.op==='tick'){
        amount+=Math.abs(x.amount);
        const target=top-step*x.amount;
        await page.mouse.wheel(0,-x.amount*(step||100));
        await page.waitForFunction(({events,target})=>window.events===events&&document.getElementById('pane').scrollTop===target,
          {events:++events,target},{timeout:2000});
        top=await page.locator('#pane').evaluate(el=>el.scrollTop);
        write(100*top/(3200-height));
      }else if(x.op==='wheel'){
        assert.equal(amount,x.sent);assert.equal(height,x.height);assert.equal(step,x.step);
        assert.equal(events,x.sent);
        assert.equal(top-first,step===0?0:-x.direction*step*amount);
        const travel=Math.abs(top-first);
        const sharedLines=Math.max(0,Math.floor(Math.min(first+height,top+height)/32)-Math.ceil(Math.max(first,top)/32));
        console.log(JSON.stringify({...x,events,travel,sharedLines,overlap:Math.max(0,height-travel),gap:Math.max(0,travel-height)}));
      }else if(['region','result'].includes(x.op)){
        console.log(JSON.stringify({...x,version:browser.version()}));
      }else throw Error("Unexpected study command");
    }
    assert.equal(await finished,0);
  }finally{clearTimeout(watchdog);if(child.exitCode===null)child.kill();}
}
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
  try{await run(browser)}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
