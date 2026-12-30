// Run from the evidence folder after npm ci --ignore-scripts.
// Only a disposable headless Chrome instance and the test program are used.
const {chromium}=require('playwright-core'), {PNG}=require('pngjs');
const {spawn}=require('node:child_process'), {createInterface}=require('node:readline');
const {createHash}=require('node:crypto'), assert=require('node:assert/strict');
const path=require('node:path');
const passage=process.argv[3]==='passage',width=passage?1200:800, height=40;
function hash(png,y=0){
  assert.equal(png.width,width,"capture geometry "+png.width+"x"+png.height);
  return createHash('sha256').update(png.data.subarray(y*width*4,(y+height)*width*4)).digest('hex');
}
const html=`<!doctype html><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
<style>*{margin:0;padding:0}input{display:block;width:${width}px;height:40px;box-sizing:border-box;
background:white;border:none;outline:none;color:black;font:20px Consolas,monospace;letter-spacing:0;
caret-color:transparent;padding-left:8px}</style><input spellcheck="false" autocomplete="off">`;
async function run(browser){
  const context=await browser.newContext({viewport:{width,height:200},deviceScaleFactor:1,offline:true});
  const reference=await browser.newPage({offline:true,deviceScaleFactor:1}),page=await context.newPage();
  const session=await context.newCDPSession(page);
  let refs, frames, inputs, text, intent, seed, releases, checks, captured, referenceCode;
  const cache=new Map();
  async function prefixes(sample){
    if(cache.has(sample))return cache.get(sample);
    await reference.setViewportSize({width,height:height*(sample.length+1)});
    await reference.setContent(html);
    await reference.evaluate(s=>{
      const original=document.querySelector('input');
      for(let i=1;i<=s.length;i++){
        const copy=original.cloneNode();
        copy.value=s.slice(0,i);
        document.body.append(copy);
      }
    },sample);
    const png=PNG.sync.read(await reference.screenshot());
    const table=Array.from({length:sample.length+1},(_,i)=>hash(png,i*height));
    cache.set(sample,table);
    return table;
  }
  session.on('Page.screencastFrame',ev=>{
    session.send('Page.screencastFrameAck',{sessionId:ev.sessionId}).catch(()=>{});
    if(captured)captured.push([ev.metadata.timestamp,ev.data]);
  });
  const sessionModes=['receipt','resume','lookup','follow','session','confirm','confirm-fresh','session-fresh','confirm-fault','confirm-late'];
  const child=spawn(path.resolve(process.argv[2]),[(sessionModes.includes(process.argv[3])||['cadence','cadence-fresh','variable','unseen','passage'].includes(process.argv[3]))?'--frame-'+process.argv[3]:process.argv[3]==='links'?'--frame-links':process.argv[3]==='fresh'?'--frame-fresh':process.argv[3]==='extra'?'--frame-extra':process.argv[3]==='search'?'--frame-search':'--frame-typing'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
  const finished=new Promise((resolve,reject)=>{child.on('exit',resolve);child.on('error',reject)});
  const lines=createInterface({input:child.stdout});
  const watchdog=setTimeout(()=>child.kill(),180000);
  try{
    for await(const line of lines){
      const event=JSON.parse(line);
      if(event.op==='start'){
        ({text,intent,seed}=event);
        referenceCode=event.reference;
        assert.equal(!!referenceCode,process.argv[3]==='follow');
        if(referenceCode)assert.match(referenceCode,/^[A-Z]{2}[0-9]{3}$/);
        assert.match(text,passage?/^[a-z ]{56,90}$/:/^[a-z ]{1,55}$/);
        refs=await prefixes(text);
        await page.bringToFront();
        await page.setContent(html);
        await page.evaluate(()=>{
          const field=document.querySelector('input');
          window.presses=[];window.edits=[];window.ups=0;window.released=[];
          field.addEventListener('keydown',()=>presses.push(performance.now()));
          field.addEventListener('keyup',()=>{window.ups++;released.push(performance.now())});
          field.addEventListener('input',()=>edits.push(performance.now()));
          window.original=field;field.focus();
        });
        frames=[];inputs=0;releases=0;checks=0;captured=[];
        await session.send('Page.startScreencast',{format:'png',everyNthFrame:1});
      }else if(event.op==='sample'){
        assert(sessionModes.includes(process.argv[3]));
        if(referenceCode)assert.equal(await page.locator('output').count(),inputs===text.length?1:0);
        if(event.mutation){
          assert.equal(process.argv[3],'confirm-late');
          await page.evaluate(f=>{
            const field=window.original;
            if(f==='replace'){
              const next=field.cloneNode();next.value=field.value;field.replaceWith(next);next.focus();
              next.setSelectionRange(next.value.length,next.value.length);
            }else if(f==='blur')field.blur();
            else if(f==='space')field.value+=' ';
            else if(f==='repaint')document.body.style.background='#eeeeee';
            else throw new Error('Unknown mutation');
          },event.mutation);
        }
        const sample=await page.screenshot({type:'png'});
        child.stdin.write(sample.toString('base64')+'\n');
        continue;
      }else if(event.op==='down'){
        assert.equal(event.c,text[inputs++]);
        await page.keyboard.down(event.c);
        continue;
      }else if(event.op==='up'){
        releases++;
        await page.keyboard.up(event.c);
        continue;
      }else if(event.op==='check'){
        assert.equal(event.count,checks++);
        assert.equal(inputs,event.count);
        assert(await page.evaluate(s=>{
          const e=document.querySelector('input');
          return e===window.original&&document.activeElement===e&&!e.disabled&&e.value===s&&e.selectionStart===s.length&&e.selectionEnd===s.length;
        },text.slice(0,inputs)));
        if(referenceCode&&inputs===text.length)await page.evaluate(code=>{
          const label=document.createElement('output');
          label.style.cssText='display:block;padding:16px;font:24px Consolas,monospace';
          label.textContent='Reference: '+code;
          document.body.append(label);
        },referenceCode);
      }else if(event.op==='boundary'){
        assert.equal(process.argv[3],'resume');
        assert.equal(inputs,event.count);assert.equal(inputs,releases);
        assert(await page.evaluate(s=>{
          const e=document.querySelector('input');
          return e===window.original&&document.activeElement===e&&!e.disabled&&!e.readOnly&&
            e.value===s&&e.selectionStart===s.length&&e.selectionEnd===s.length;
        },text.slice(0,inputs)));
      }else if(event.op==='proof'){
        assert(['receipt','lookup'].includes(process.argv[3])||sessionModes.includes(process.argv[3])&&process.argv[3].startsWith('confirm'));
        if(event.fault)assert.equal(process.argv[3],'confirm-fault');
        const exact=await page.evaluate(([s,fault])=>{
          const field=window.original;
          if(fault==='replace'){
            const next=field.cloneNode();next.value=s;field.replaceWith(next);next.focus();next.setSelectionRange(s.length,s.length);
          }else if(fault==='blur')field.blur();
          else if(fault==='space')field.value+=' ';
          else if(fault==='repaint')document.body.style.background='#eeeeee';
          const e=document.querySelector('input');
          return e===field&&document.activeElement===e&&!e.disabled&&!e.readOnly&&
            e.value===s&&e.selectionStart===s.length&&e.selectionEnd===s.length;
        },[text,event.fault]);
        if(process.argv[3]!=='confirm-late')assert.equal(exact,!event.fault||event.fault==='repaint');
        child.stdin.write(exact?'ok\n':'changed\n');
        continue;
      }else if(event.op==='done'){
        assert.equal(inputs,text.length);assert.equal(checks,inputs+1);assert.equal(releases,inputs);
        await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>requestAnimationFrame(()=>r())))));
        const dom=await page.evaluate(()=>({presses,edits,ups,released,origin:performance.timeOrigin}));
        assert.equal(dom.ups,inputs);assert.equal(dom.edits.length,inputs);assert.equal(dom.presses.length,inputs);
        await session.send('Page.stopScreencast');
        const images=captured;captured=null;
        let previous=0;
        for(const [stamp,b64] of images){
          const png=PNG.sync.read(Buffer.from(b64,'base64'));
          if(png.width!==width||png.height!==200){
            frames.push([stamp,null,png.width,png.height]);continue;
          }
          const digest=hash(png);
          const match=refs.flatMap((v,i)=>v===digest?[i]:[]);
          if(!match.length){frames.push([stamp,null]);continue;}
          // A trailing blank can be visually identical to the preceding prefix.
          const n=match[0];
          if(n>previous){frames.push([stamp,n]);previous=n;}
        }
        const final=hash(PNG.sync.read(await page.screenshot()));
        assert.equal(final,refs.at(-1));
        console.log(JSON.stringify({seed,intent,version:browser.version(),inputs,checks,releases,
          budgetAvailable:event.budgetAvailable,costs:event.costs,waits:event.waits,extraCheckMs:event.delay,prep:event.prep,plan:event.plan,sessionTiming:event.sessionTiming,precise:event.precise,phraseTimerAvailable:event.phraseTimerAvailable,timing:event.timing,dom,frames,changes:refs.flatMap((v,i)=>i&&refs[i-1]!==v?[i]:[]),
          finalPixels:true}));
      }else throw Error('Unexpected event');
      child.stdin.write('ok\n');
    }
    assert.equal(await finished,0);
  }finally{clearTimeout(watchdog);if(child.exitCode===null)child.kill();}
}
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true,args:['--force-device-scale-factor=1','--disable-background-networking','--disable-sync','--no-first-run']});
  try{await run(browser)}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
