const {chromium}=require('playwright-core'),{spawn}=require('node:child_process'),{createInterface}=require('node:readline');
const path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const ctx=await browser.newContext({offline:true,viewport:{width:960,height:520}});
 const editor=await ctx.newPage(),other=await ctx.newPage();
 const html='<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\';style-src \'unsafe-inline\'"><style>body{margin:80px;background:#f6fafb;color:#18384c;font:22px Segoe UI}input{padding:12px;font:20px Consolas;width:710px}</style>';
 await other.setContent(html+'<h2>Other tab</h2><p>Glass 18 &nbsp; | &nbsp; Copper 42</p>');
 const child=spawn(path.resolve(process.argv[2]),['--inline-browser'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const exit=new Promise(resolve=>child.once('exit',resolve)),watch=setTimeout(()=>child.kill(),320000);
 let active,base,external,suffix=' | preserve text';
 try{
  for await(const line of createInterface({input:child.stdout})){
   const x=JSON.parse(line);let reply='ok';
   if(x.op==='record'){console.log(line);continue;}
   if(x.op==='init'){
    active=editor;await active.bringToFront();
    await editor.setContent(html+'<h2>Work log</h2><input spellcheck="false"><p>Local data</p><button>Other control</button>');
    base='Batch '+String(100+x.i)+' ';external=null;
    await editor.evaluate(({base,suffix})=>{
     const f=document.querySelector('input');f.value=base+'X'+suffix;f.focus();f.setSelectionRange(base.length+1,base.length+1);
    },{base,suffix});
   }else if(x.op==='leave'){
    await editor.keyboard.press('Backspace');
    active=other;await active.bringToFront();
   }else if(x.op==='return'){
    active=editor;await editor.bringToFront();
    await editor.evaluate(({base,suffix})=>{
     const f=document.querySelector('input');
     if(f!==document.activeElement||f.value!==base+suffix||f.selectionStart!==base.length)throw Error('Return field changed');
     window.stats={held:new Set(),down:[],max:0,overlaps:0};
     document.addEventListener('keydown',e=>{
      if(e.repeat)throw Error('Repeated key');stats.held.add(e.code);stats.down.push(performance.now());
      stats.max=Math.max(stats.max,stats.held.size);if(stats.held.size>1)stats.overlaps++;
     });
     document.addEventListener('keyup',e=>stats.held.delete(e.code));
    },{base,suffix});
   }else if(x.op==='capture')reply=(await active.screenshot()).toString('base64');
   else if(x.op==='down'||x.op==='up'){
    assert(/^(?:[a-z]|Space)$/.test(x.key));
    await editor.keyboard[x.op](x.key);
   }else if(x.op==='read')reply=JSON.stringify(await editor.locator('input').evaluate(f=>
      [f===document.activeElement,f.value.slice(0,f.selectionStart),f.value.slice(f.selectionStart,f.selectionEnd),f.value.slice(f.selectionEnd)]));
   else if(x.op==='change'){
    external=await editor.locator('input').evaluate((f,t)=>{
     const n=f.selectionStart;
     if(t==='prefix'){f.value='Q'+f.value.slice(1);f.setSelectionRange(n,n);}
     else if(t==='suffix'||t==='late'||t==='review-text'){f.value+='!';f.setSelectionRange(n,n);}
     else if(t==='selection')f.setSelectionRange(n-1,n);
     else if(t==='focus'||t==='held-focus')document.querySelector('button').focus();
     else if(['before','held','caret','review-caret'].includes(t))f.setSelectionRange(n-1,n-1);
     else throw Error('Unknown mutation');
     return f.value;
    },x.fault);
   }else if(x.op==='end')reply=JSON.stringify(await editor.locator('input').evaluate((f,{expected,at,normal})=>{
    const times=stats.down;
    return {intact:f.value===expected&&(!normal||(document.activeElement===f&&f.selectionStart===at&&f.selectionEnd===at)),
     count:times.length,held:stats.held.size,max:stats.max,overlaps:stats.overlaps,
     gaps:times.slice(1).map((t,i)=>Math.round((t-times[i])*10)/10)};
   },{expected:external??base+x.text.slice(0,x.sent)+suffix,at:base.length+x.sent,normal:external===null}));
   else throw Error('Unknown request');
   child.stdin.write(reply+'\n');
  }
  process.exitCode=await exit??2;
 }finally{clearTimeout(watch);child.kill();await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=2});
