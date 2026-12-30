// Offline verification of final views. Never read user tabs or desktop pixels.
const {chromium}=require('playwright-core'), assert=require('node:assert/strict');
const {spawn}=require('node:child_process'), {createInterface}=require('node:readline');
const path=require('node:path'),clocks=process.argv[3]==='clock';
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const child=spawn(path.resolve(process.argv[2]),[clocks?'--check-clock':'--review-browser'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
 const finished=new Promise((ok,fail)=>{child.on('exit',ok);child.on('error',fail)});
 const lines=createInterface({input:child.stdout})[Symbol.asyncIterator]();
 const timeout=setTimeout(()=>child.kill(),60000);
 const pageSource=`<!doctype html><meta charset="utf-8">
 <meta http-equiv="Content-Security-Policy" content="default-src 'none';style-src 'unsafe-inline'">
 <style>body{margin:40px;background:#f4f6f7;font:20px 'Segoe UI';color:#123047}
 section{display:flex;justify-content:space-between;background:white;border-bottom:1px solid #d6dbe3;padding:25px}
 #state{color:#186650}small{position:absolute;right:40px;bottom:30px}</style>
 <h2>Acoustic lab &nbsp; / &nbsp; Bench 04</h2><section>Test id <b>KA-084</b></section>
 <section>Reading <b id="value">27.16 dB</b></section><section>Status <b id="state">Ready</b></section>
 <small>Clock &nbsp; <span>08:42:11</span></small>`;
 try{
  for(const scale of [1,2]){
   const page=await browser.newPage({offline:true,viewport:{width:850,height:500},deviceScaleFactor:scale});
   const sample=async()=> (await page.screenshot({type:'png'})).toString('base64');
   for(const [scenario,expected] of Object.entries(clocks?{stable:true,digit:false,status:false,clock:true,ticking:false,both:false,late:false,back:false,jump:false,timer:false,header:true,headerValue:false}:{stable:'approved',digit:'rechecked',status:'rechecked',
      clock:'rechecked',revised:'stopped',ticking:'stopped'})){
    await page.setContent(pageSource);
    if(clocks)await page.evaluate(s=>{
      const clock=document.querySelector('small');
      if(s==='timer')clock.firstChild.nodeValue='Timer  ';
      if(s.startsWith('header')){
        clock.style.cssText='top:25px;bottom:auto;right:65px;font:16px Arial';
        document.querySelector('span').textContent='14:25:31';
      }
     },scenario);
    const shots=[await sample()];
    for(let i=0;i<2;i++){
      await page.evaluate(([scenario,i])=>{
       const put=(s,v)=>document.querySelector(s).textContent=v;
       if(scenario==='digit'||scenario==='revised')put('#value',i===1&&scenario==='revised'?'27.19 dB':'27.18 dB');
       if(scenario==='both'||scenario==='late'&&i===1||scenario==='headerValue')put('#value','27.18 dB');
       if(scenario.startsWith('header'))put('span','14:25:32');
       if(['both','late','timer'].includes(scenario))put('span','08:42:12');
       if(scenario==='back')put('span','08:42:10');
       if(scenario==='jump')put('span','08:42:49');
       if(scenario==='status')put('#state','Hold');
       if(scenario==='clock'||scenario==='ticking')put('span',i===1&&scenario==='ticking'?'08:42:13':'08:42:12');
      },[scenario,i]);
      shots.push(await sample());
    }
    child.stdin.write(JSON.stringify(shots)+'\n');
    const reply=await lines.next();
    assert(!reply.done);
    const result=JSON.parse(reply.value);
    console.log(JSON.stringify({scenario,scale,...result,version:browser.version()}));
    if(!clocks)assert.equal(result.outcome,expected);
    else if(!expected)assert.equal(result.accepted,false);
   }
   await page.close();
  }
  child.stdin.end();assert.equal(await finished,0);
 }finally{clearTimeout(timeout);if(child.exitCode===null)child.kill();await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
