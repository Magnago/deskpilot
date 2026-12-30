// Local headless pages only. The browser never drives a desktop program.
// The C# host receives the active image. The other page is not planner input.
const {chromium}=require('playwright-core'),{spawn}=require('node:child_process'),{createInterface}=require('node:readline');
const path=require('node:path'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const ctx=await browser.newContext({offline:true,viewport:{width:960,height:520}});
 const pages=[await ctx.newPage(),await ctx.newPage()];
 const child=spawn(path.resolve(process.argv[2]),['--reference-route',process.argv[3]||'all'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const exit=new Promise(resolve=>child.once('exit',resolve)),watch=setTimeout(()=>child.kill(),420000);
 let active=-1;
 try{
  for await(const line of createInterface({input:child.stdout})){
   const x=JSON.parse(line);let answer='ok';
   if(x.op==='record'){console.log(line);continue;}
   if(x.op==='init'){
    for(let i=0;i<2;i++){
     const p=pages[i];
     await p.setContent('<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\';style-src \'unsafe-inline\'">'+
      '<style>*{box-sizing:border-box}body{margin:45px 84px;font:23px Segoe UI;background:#f3f7fb;color:#263b50}header{font-size:16px;color:#376791}h1{font-size:29px;margin:21px 0}table{border-collapse:collapse;width:100%;background:white}td,th{text-align:right;padding:13px 28px;border-bottom:1px solid #b8c6dd}th{background:#dde8f2;font-size:19px}td:first-child,th:first-child{text-align:left}footer{margin-top:22px;font-size:16px}</style>'+
      '<header>DeskPilot · Robot study</header><h1>Local stock · '+(i?'East':'West')+' · Window '+(i+1)+'</h1><table><thead><tr><th>Material</th><th>On hand</th><th>Reserved</th></tr></thead><tbody></tbody></table><footer>Counts in individual units</footer>');
     await p.evaluate(({x,i})=>{
      let rows=['Copper','Tin','Glass','Zinc'].map((name,n)=>[name,String(17+6*n+i),String(8+3*n+i)]);
      const k=rows.findIndex(r=>r[0]===x.label);
      rows[k][x.column]=String(x.values[i]);
      for(let j=0;j<4;j++){
       const n=(j+x.sample+i*2)%4,tr=document.querySelector('tbody').insertRow();
       rows[n].forEach((s,c)=>{const td=tr.insertCell();td.textContent=s;if(n===k&&c===x.column)td.id='subject';});
      }
     },{x,i});
    }
    if(x.ticking)for(const p of pages)await p.evaluate(()=>{
     const c=document.createElement('div');c.id='wall';
     c.style.cssText='position:absolute;right:65px;top:25px;font:16px Arial;color:#123047';
     c.textContent='Clock   14:25:11';document.body.appendChild(c);
    });
    active=x.slot-1;await pages[active].bringToFront();
   }else if(x.op==='capture'){
    assert.equal(x.slot-1,active);
    answer=(await pages[active].screenshot()).toString('base64');
   }else if(x.op==='tick'){
    assert.equal(x.slot-1,active);
    await pages[active].locator('#wall').evaluate((el,n)=>{el.textContent='Clock   14:25:'+String(n).padStart(2,'0')},x.seconds);
   }else if(x.op==='change'){
    const p=pages[x.slot-1];
    await p.locator('#subject').evaluate((el,n)=>{el.textContent=String(n)},x.value);
   }else if(x.op==='switch'){
    assert([1,2].includes(x.slot));active=x.slot-1;await pages[active].bringToFront();
   }else throw Error('Unexpected operation');
   child.stdin.write(answer+'\n');
  }
  process.exitCode=await exit??2;
 }finally{clearTimeout(watch);child.kill();await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=2});
