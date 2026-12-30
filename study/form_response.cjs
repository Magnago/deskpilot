// Isolated local HTML, one actual button press per trial. No desktop access.
const {chromium}=require('playwright-core'),assert=require('node:assert/strict');
const {spawn}=require('node:child_process'),{createInterface}=require('node:readline'),path=require('node:path');
(async()=>{
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const ctx=await chrome.newContext({offline:true,viewport:{width:960,height:600}});
 const page=await ctx.newPage();
 const child=spawn(path.resolve(process.argv[2]),[process.argv[3]==='previous'?'--old-form-browser':'--form-browser'],
     {windowsHide:true,stdio:['pipe','pipe','inherit']});
 const exit=new Promise(resolve=>child.once('exit',resolve)),watch=setTimeout(()=>child.kill(),90000);
 const html='<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\';style-src \'unsafe-inline\'">'+
 '<style>body{font:24px Segoe UI;color:#102030;background:white;margin:72px}input,button{font:inherit;padding:13px;width:265px;margin:20px 20px 50px 0}button{background:#214568;color:white}output{display:block}output:not(:empty){padding:54px;background:#abcdea}</style>'+
 '<h2>Optics workshop</h2><div>Tray identifier</div><input aria-label="Tray"><button>Check in</button><output></output>';
 try{
  for await(const line of createInterface({input:child.stdout})){
   const msg=JSON.parse(line);
   if(msg.op==='result'){console.log(line);continue;}
   let result='ok';
   if(msg.op==='init'){
    await page.setContent(html);
    await page.evaluate(({delay,state})=>{
     window.count=0;
     document.querySelector('button').onclick=()=>{
      window.count++;
      const show=()=>{document.querySelector('output').textContent=state;};
      if(delay===0)show();else if(delay>0)setTimeout(show,delay);
     };
    },msg);
    await page.locator('input').fill('OB-047');
    await page.locator('button').hover();
   }else if(msg.op==='press'){
    await page.mouse.down();await page.mouse.up();
   }else if(msg.op==='motion'){
    // The wake-up signal models a compositor notification. Only the rendered
    // image goes back to the matcher. No labels or coordinates are returned.
    await page.evaluate(ms=>new Promise(resolve=>{
     const output=document.querySelector('output');
     if(output.textContent)return resolve();
     const observer=new MutationObserver(()=>{observer.disconnect();resolve();});
     observer.observe(output,{childList:true});
     setTimeout(()=>{observer.disconnect();resolve();},ms);
    }),msg.ms);
   }else if(msg.op==='view')result=(await page.screenshot()).toString('base64');
   else if(msg.op==='change')await page.locator('output').evaluate(n=>n.textContent='Rejected. Use another tray.');
   else if(msg.op==='end'){
    assert.equal(await page.evaluate(()=>window.count),1);
    assert.equal(await page.locator('input').inputValue(),'OB-047');
   }else throw Error('Unknown command');
   child.stdin.write(result+'\n');
  }
  assert.equal(await exit,0);
 }finally{clearTimeout(watch);child.kill();await chrome.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
