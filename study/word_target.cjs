const {chromium}=require('playwright-core'),{spawn}=require('node:child_process'),{createInterface}=require('node:readline');
const path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const ctx=await browser.newContext({offline:true,viewport:{width:960,height:520}});
 const p=await ctx.newPage(),input=p.locator('input');
 const flag=process.argv[3]==='boundary'?'--word-browser-boundary':process.argv[3]==='fresh'?'--word-browser-fresh':process.argv[3]==='race'?'--word-browser-race':process.argv[3]==='held'?'--word-browser-held':process.argv[3]==='new'?'--word-browser-new':process.argv[3]==='extra'?'--word-browser-extra':'--word-browser';
 const child=spawn(path.resolve(process.argv[2]),[flag],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const exit=new Promise(resolve=>child.once('exit',resolve)),watch=setTimeout(()=>child.kill(),310000);
 const keys={left:'ArrowLeft',right:'ArrowRight',up:'ArrowUp',down:'ArrowDown',home:'Home',end:'End',ctrl:'Control',shift:'Shift'};
 try{
  for await(const line of createInterface({input:child.stdout})){
   const x=JSON.parse(line); let response='ok';
   if(x.op==='record'){console.log(line);continue;}
   if(x.op==='init'){
    await p.setContent('<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\';style-src \'unsafe-inline\'">'+
      '<style>*{box-sizing:border-box}body{color:#253840;background:#f4f6f8;margin:60px;font:22px Segoe UI}input{position:absolute;width:800px;border:1px solid #476270;padding:20px;height:78px;left:'+(53+x.variant*24)+'px;top:'+(175+38*x.variant)+'px;font:25px '+['Consolas','Segoe UI','Georgia'][x.variant]+'}input:focus{outline:2px solid #335bc9}footer{position:absolute;top:406px}</style>'+
      '<h2>Document review</h2><label for="line">Current line</label><input id="line" spellcheck="false"><footer>Local exercise · Draft</footer>');
    await input.fill(x.initial);await input.press('End');
    await p.evaluate(()=>{
      window.held=new Set();window.insertions=0;
      document.addEventListener('keydown',e=>held.add(e.code));document.addEventListener('keyup',e=>held.delete(e.code));
      document.querySelector('input').addEventListener('input',()=>insertions++);
    });
   }else if(x.op==='capture')response=(await p.screenshot()).toString('base64');
   else if(x.op==='key'){
    const names=x.value.split('+').map(k=>keys[k]);assert(names.every(Boolean));
    await p.keyboard.press(names.join('+'));
   }else if(x.op==='range')response=JSON.stringify(await input.evaluate(f=>[f===document.activeElement,f.value.slice(0,f.selectionStart),
      f.value.slice(f.selectionStart,f.selectionEnd),f.value.slice(f.selectionEnd)]));
   else if(x.op==='pointer'){
    const box=await input.boundingBox(),inside=(u,v)=>u>=box.x&&v>=box.y&&u<box.x+box.width&&v<box.y+box.height;
    if(!inside(x.x,x.y)||x.kind==='drag'&&!inside(x.x2,x.y2))response='outside';
    else if(x.kind==='move')await p.mouse.move(x.x,x.y);
    else if(x.kind==='drag'){
     await p.mouse.move(x.x,x.y);await p.mouse.down();
     try{await p.mouse.move(x.x2,x.y2,{steps:10});}finally{await p.mouse.up();}
    }else if(x.kind==='click')await p.mouse.click(x.x,x.y);
    else if(x.kind==='doubleClick')await p.mouse.dblclick(x.x,x.y);
    else throw Error('Unexpected pointer command');
   }else if(x.op==='insert'){
    assert.equal(x.symbol.length,1);
    await p.keyboard.insertText(x.symbol);
   }else if(x.op==='fault'){
    assert(['suffix','caret'].includes(x.faultKind));
    await input.evaluate((f,kind)=>{
     const at=f.selectionStart;
     if(kind==='suffix'){f.value+='!';f.setSelectionRange(at,at);}
     else f.setSelectionRange(at-1,at-1);
    },x.faultKind);
   }else if(x.op==='end')response=JSON.stringify(await input.evaluate((f,t)=>({exact:f.value===t,held:held.size,insertions}),x.expected));
   else throw Error('Unknown operation');
   child.stdin.write(response+'\n');
  }
  process.exitCode=await exit??2;
 }finally{clearTimeout(watch);child.kill();await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=2;});
