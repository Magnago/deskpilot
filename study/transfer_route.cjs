// Two fields, no OS clipboard. Clipboard shortcuts are interpreted in the
// fixture only. Real Chrome focus, pointer, navigation and selection APIs.
const {chromium}=require('playwright-core'),{spawn}=require('node:child_process'),{createInterface}=require('node:readline');
const path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const ctx=await browser.newContext({offline:true,viewport:{width:960,height:520}});
 const p=await ctx.newPage();
 const child=spawn(path.resolve(process.argv[2]),[process.argv[3]==='plain'?'--text-route-plain':process.argv[3]==='retry'?'--text-route-retry':process.argv[3]==='changes'?'--text-route-changes':process.argv[3]==='extra'?'--text-route-extra':'--text-route'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const exit=new Promise(resolve=>child.once('exit',resolve)),watch=setTimeout(()=>child.kill(),310000);
 const keys={left:'ArrowLeft',right:'ArrowRight',home:'Home',end:'End',tab:'Tab','shift+tab':'Shift+Tab','ctrl+a':'Control+a'};
 try{
  for await(const line of createInterface({input:child.stdout})){
   const x=JSON.parse(line);let answer='ok';
   if(x.op==='record'){console.log(line);continue;}
   if(x.op==='init'){
    await p.setContent('<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\';style-src \'unsafe-inline\'">'+
      '<style>*{box-sizing:border-box}body{margin:46px 74px;background:#f4f8fb;color:#203b55;font:22px Segoe UI}h2{margin-bottom:10px}main{display:grid;gap:20px;padding-top:14px}input{display:block;width:790px;padding:14px 19px;font:23px Segoe UI;background:white;border:1px solid #7995ad}input:focus{outline:3px solid #156dc2}footer{position:absolute;bottom:35px;color:#457063}</style>'+
      '<h2>DeskPilot · Robot test</h2><main></main><footer>Local draft · No submission</footer>');
    await p.evaluate(a=>{
      const fields=a.flip?['destination','source']:['source','destination'];
      for(const name of fields){
       const label=document.createElement('label'),f=document.createElement('input');
       f.id=name;f.spellcheck=false;label.textContent=name==='source'?(a.from||'Source'):(a.to||'Destination');label.append(f);document.querySelector('main').append(label);
      }
      const source=document.querySelector('#source'),dest=document.querySelector('#destination');
      source.value=a.left+a.value+a.right;dest.value=a.initial;source.focus();source.setSelectionRange(a.left.length,a.left.length+a.value.length);
      window.fixture={payload:null,copies:0,cuts:0,pastes:0,held:new Set(),fault:a.fault};
      document.addEventListener('keydown',e=>fixture.held.add(e.code));
      document.addEventListener('keyup',e=>fixture.held.delete(e.code));
    },x);
   }else if(x.op==='capture'){
    answer=(await p.screenshot()).toString('base64');
   }else if(x.op==='interrupt')await p.evaluate(()=>{
    const s=window.fixture,src=document.getElementById('source'),dest=document.getElementById('destination');
    if(s.fault==='repeat-shift'){
     const len=src.selectionEnd-src.selectionStart,second=src.selectionEnd+1;
     src.setSelectionRange(second,second+len);s.injected=true;
    }
    if(s.fault==='source-change'){src.setRangeText('X',0,1,'preserve');s.injected=true}
    if(s.fault==='focus-change'){dest.focus();s.injected=true}
    if(s.fault==='covered'){dest.disabled=true;s.injected=true}
   });
   else if(x.op==='destination')answer=JSON.stringify(await p.evaluate(a=>{
    const n=document.elementFromPoint(a.x,a.y);
    return n?.tagName==='INPUT'&&!n.disabled&&!n.readOnly?[n.id,n.value]:[];
   },x));
   else if(x.op==='bounds')answer=JSON.stringify(await p.evaluate(id=>{
    const r=document.getElementById(id).getBoundingClientRect();
    return [r.x,r.y,r.width,r.height];
   },x.id));
   else if(x.op==='source')answer=JSON.stringify(await p.evaluate(()=>{
    window.fixture.readingPair=true;
    return document.getElementById('source').value;
   }));
   else if(x.op==='range')answer=JSON.stringify(await p.evaluate(()=>{
    const f=document.activeElement;
    const reading=f.tagName==='INPUT'?[f.id,f.value.slice(0,f.selectionStart),f.value.slice(f.selectionStart,f.selectionEnd),f.value.slice(f.selectionEnd)]:[];
    // Finish sampling both fields before introducing the change. The next
    // observation must catch it after the model reviews the earlier view.
    const s=window.fixture;
    if(s.readingPair&&!s.changed&&s.pastes){
     s.changed=true;
     if(s.fault==='late-source')document.getElementById('source').value+='!';
     if(s.fault==='late-caret')document.getElementById('destination').setSelectionRange(0,0);
    }
    return reading;
   }));
   else if(x.op==='click'){
    if(await p.evaluate(a=>document.elementFromPoint(a.x,a.y)?.tagName==='INPUT',x))await p.mouse.click(x.x,x.y,{clickCount:x.twice?2:1});
    else answer='outside';
   }else if(x.op==='key'||x.op==='omitted'){
    // Inject the same fault between placement and paste even when there
    // was no need for Chrome to receive a positioning key.
    if(x.op==='key'){const key=keys[x.value];assert(key);await p.keyboard.press(key);}
    await p.evaluate(()=>{
     const f=document.activeElement,s=window.fixture;
     if(f.id!=='destination'||s.injected)return;
     if(s.fault==='dest-change'){f.setRangeText('Z',0,1,'preserve');s.injected=true}
     if(s.fault==='lost-selection'){f.setSelectionRange(1,1);s.injected=true}
    });
   }else if(x.op==='command')answer=await p.evaluate(k=>{
    const f=document.activeElement,s=window.fixture;
    if(f.tagName!=='INPUT')return 'outside';
    const selected=f.value.slice(f.selectionStart,f.selectionEnd);
    if(k==='ctrl+c'||k==='ctrl+x'){
     if(!selected.length||s.copies+s.cuts)return 'invalid';
     s.payload=selected;
     if(k==='ctrl+x'){s.cuts++;f.setRangeText('',f.selectionStart,f.selectionEnd,'end');}
     else s.copies++;
    }else if(k==='ctrl+v'&&s.payload!==null&&!s.pastes){
     s.pastes++;
     const value=s.fault==='wrong'?'Unrelated':s.fault==='duplicate'?s.payload+s.payload:s.payload;
     f.setRangeText(value,f.selectionStart,f.selectionEnd,'end');
    }else return 'invalid';
    return 'ok';
   },x.value);
   else if(x.op==='end')answer=JSON.stringify(await p.evaluate(a=>{
    const s=window.fixture,source=document.querySelector('#source'),dest=document.querySelector('#destination');
    return {source:source.value===a.source,destination:dest.value===a.destination,held:s.held.size,injected:!!s.injected,cuts:s.cuts,copies:s.copies,pastes:s.pastes};
   },x));
   else throw Error('unexpected operation');
   child.stdin.write(answer+'\n');
  }
  process.exitCode=await exit??2;
 }finally{clearTimeout(watch);child.kill();await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=2});
