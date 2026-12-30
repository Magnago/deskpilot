const {chromium}=require('playwright-core'),{spawn}=require('node:child_process'),{createInterface}=require('node:readline');
const {performance}=require('node:perf_hooks'),assert=require('node:assert/strict'),path=require('node:path');
const sleep=ms=>ms>0?new Promise(r=>setTimeout(r,ms)):Promise.resolve();
(async()=>{
 const [bin,arm,size,planner]=process.argv.slice(2);
 const chrome=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const ctx=await chrome.newContext({offline:true,viewport:{width:960,height:600}});
 const editor=await ctx.newPage(),board=await ctx.newPage();
 const child=spawn(path.resolve(bin),[arm,size,planner],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const exit=new Promise(resolve=>child.once('exit',resolve)),watch=setTimeout(()=>child.kill(),2450000);
 const html='<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\';style-src \'unsafe-inline\'">'+
 '<style>*{box-sizing:border-box}body{margin:56px;color:#143050;font:26px Segoe UI;background:#f4f5f7}input{position:absolute;width:550px;height:62px;padding:6px;font:21px Consolas}td{background:white;padding:16px 60px}h3{margin:12px}</style>';
 let active,base,expected,command,count=0;
 try{
  for await(const line of createInterface({input:child.stdout})){
   const m=JSON.parse(line);let response='ok';
   if(m.op==='record'){count++;console.log(line);continue;}
   if(m.op==='setup'){
    active=editor;await editor.bringToFront();
    base='tray '+(100+m.i);
    command=m.command;
    expected=base+(command==='ctrl+y'?'X':'');
    await editor.setContent(html+'<h3>Workshop register</h3><input style="left:'+m.x+'px;top:'+m.top+'px"><footer style="position:absolute;top:459px">Reference column · Keep unchanged</footer>');
    await editor.evaluate(({base,command})=>{
     const f=document.querySelector('input');
     f.value=base+(command.startsWith('ctrl')?'':'X')+' | reserved';
     window.stats={down:[],overlaps:0,maxHeld:0,clicks:0,moves:0,steps:0,distance:0,held:new Set(),actions:0};
     document.addEventListener('keydown',e=>{stats.held.add(e.code);if(stats.typing){
       stats.down.push(performance.now());
       stats.maxHeld=Math.max(stats.maxHeld,stats.held.size);
       if(stats.held.size>1)stats.overlaps++;
      }
      else if(['Backspace','Delete','KeyZ','KeyY'].includes(e.code))stats.actions++;});
     document.addEventListener('keyup',e=>stats.held.delete(e.code));
     document.addEventListener('pointermove',e=>{
      stats.distance+=Math.hypot(e.movementX,e.movementY);stats.moves++;
     });
     f.addEventListener('click',()=>stats.clicks++);
    },{base,command});
   }else if(m.op==='image'){
    response=(await active.screenshot()).toString('base64');
   }else if(m.op==='press'){
    const start=performance.now();
    for(const [x,y,t] of m.move.points){
     await sleep(t-(performance.now()-start));
     await editor.mouse.move(x,y);
    }
    await sleep(m.move.lead);await editor.mouse.down();await sleep(m.move.hold);await editor.mouse.up();
    await editor.evaluate(({command,base})=>{
     const f=document.querySelector('input');if(document.activeElement!==f)throw Error('miss');
     let p=base.length+(command==='backspace'?1:0);
     f.setSelectionRange(p,p);
    },{command,base});
    if(command.startsWith('ctrl')){
     await editor.keyboard.insertText('X');
     if(command==='ctrl+y')await editor.keyboard.press('Control+z');
     await editor.evaluate(()=>{stats.actions=0;});
    }
   }else if(m.op==='key'){
    await sleep(m.transition);
    let mod=command.startsWith('ctrl');
    let key=mod?command.at(-1):command==='delete'?'Delete':'Backspace';
    if(mod){await editor.keyboard.down('Control');await sleep(m.lead);}
    await editor.keyboard.down(key);await sleep(m.hold);await editor.keyboard.up(key);
    if(mod){await sleep(m.lag);await editor.keyboard.up('Control');}
   }else if(m.op==='board'){
    active=board;await board.bringToFront();
    let rows=[['Copper',m.left],['Glass',m.right],['Cork',m.i+132]];
    const offset=(m.i*7)%3;
    await board.setContent(html+'<h3>Inventory count · '+(100+m.i)+'</h3><table style="margin-left:'+(40+90*(m.i%3))+'px">'+
      rows.slice(offset).concat(rows.slice(0,offset)).map(([k,n])=>'<tr><td>'+k+'</td><td>'+n+'</td></tr>').join('')+'</table>');
   }else if(m.op==='return'){
    active=editor;await editor.bringToFront();
   }else if(m.op==='type'){
    const ready=await editor.evaluate(expected=>{
     const f=document.querySelector('input');stats.typing=true;
     return f===document.activeElement&&f.value===expected+' | reserved'&&f.selectionStart===expected.length&&f.selectionEnd===expected.length;
    },expected);
    if(ready){
     await sleep(m.profile.start);
     assert.equal(m.text.length,m.profile.keys.length);
     const held=new Set();
     async function release(key){await editor.keyboard.up(key);held.delete(key);}
     try{
      for(let j=0;j<m.text.length;j++){
       const key=m.text[j]===' '?'Space':m.text[j],p=m.profile.keys[j];
       const previous=held.values().next().value;
       assert.equal(held.size,p.overlap>0?1:0);
       if(previous){
        assert.notEqual(previous,key);
        const prefix=await editor.evaluate(()=>{const f=document.querySelector('input');
         return f===document.activeElement&&f.selectionStart===f.selectionEnd?f.value.slice(0,f.selectionStart):null});
        assert.equal(prefix,expected+m.text.slice(0,j));
       }
       const start=performance.now();
       held.add(key);
       await editor.keyboard.down(key);
       if(previous){await sleep(p.overlap);await release(previous);}
       if(!m.profile.keys[j+1]?.overlap){
        await sleep(p.hold-(performance.now()-start));await release(key);
       }
       if(j+1<m.text.length)await sleep(p.gap-(performance.now()-start));
      }
     }finally{for(const key of held)await release(key);}
    }
    response=JSON.stringify(await editor.evaluate(({expected,text,ready})=>{
     const f=document.querySelector('input'), final=expected+text+' | reserved',event=stats.down;
     const ok=ready&&f.value===final&&f.selectionStart===expected.length+text.length&&
      f.selectionStart===f.selectionEnd&&stats.held.size===0&&stats.clicks===1&&stats.actions===1&&event.length===text.length&&
      document.querySelector('footer').textContent==='Reference column · Keep unchanged';
     return {ok,ready,overlaps:stats.overlaps,maxHeld:stats.maxHeld,clicks:stats.clicks,actions:stats.actions,moves:stats.moves,distance:stats.distance,held:stats.held.size,
      keys:event.length,gaps:event.slice(1).map((v,i)=>Math.round((v-event[i])*10)/10)};
    },{expected,text:m.text,ready}));
   }else throw Error('Unknown operation');
   child.stdin.write(response+'\n');
  }
  assert.equal(await exit,0);assert.equal(count,size==='full'?226:4);
 }finally{clearTimeout(watch);child.kill();await chrome.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
