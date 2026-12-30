// Offline rendering only. The driver uses the page rectangle as independent
// ground truth. The library receives only the proposed selection and pixels.
const {chromium}=require('playwright-core'),{spawn}=require('node:child_process');
const {once}=require('node:events'),path=require('node:path');
(async()=>{
 const browser=await chromium.launch({channel:'chrome',headless:true,args:['--disable-background-networking','--disable-sync','--no-first-run']});
 const child=spawn(path.resolve(process.argv[2]),['--browser-edges'],{windowsHide:true,stdio:['pipe','inherit','inherit']});
 const exit=once(child,'exit'),timeout=setTimeout(()=>child.kill(),90000);
 try{
  for(const scale of [1,1.25,1.5,2]){
   const page=await browser.newPage({offline:true,viewport:{width:888,height:560},deviceScaleFactor:scale});
   for(const label of ['light','dark','stroke','rounded','shadow','gradient']){
    const css={light:'',dark:'background:#273d50;color:white',stroke:'border:1px solid #233040',
      rounded:'border-radius:14px',shadow:'box-shadow:0 0 9px #426393',gradient:'background:linear-gradient(50deg,white,#acdfee)'}[label];
    await page.setContent(`<!doctype html><meta charset="utf-8">
    <meta http-equiv="Content-Security-Policy" content="default-src 'none';style-src 'unsafe-inline'">
    <style>body{margin:0;background:#d9eaef;font:18px 'Segoe UI';color:#213948}
    section{position:absolute;left:80px;top:92px;width:448px;height:288px;background:white;padding:24px;box-sizing:border-box;${css}}
    hr{height:14px;border:none;background:#14776d;margin:12px 0 20px}
    aside{position:absolute;left:572px;top:80px;width:180px;padding:34px;background:#f4dfbe}</style>
    <section><strong>Material checks</strong><p>Glass &nbsp; 49</p><hr><p>Copper &nbsp; 23</p><hr style="width:48%"></section>
    <aside>Pending shipment<br>12 items</aside>`);
    const box=await page.locator('section').evaluate((el)=>{const b=el.getBoundingClientRect();return [b.left,b.top,b.right,b.bottom].map(v=>Math.round(v*devicePixelRatio))});
    const png=(await page.screenshot()).toString('base64');
    if(!child.stdin.write(JSON.stringify({label,box,png})+'\n'))await once(child.stdin,'drain');
   }
   await page.close();
  }
  child.stdin.end();
  process.exitCode=(await exit)[0]??2;
 }finally{clearTimeout(timeout);child.kill();await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=2})
