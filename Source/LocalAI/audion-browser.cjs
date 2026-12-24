// Standalone worker. Each Pi chat owns its own process and temporary Chromium context.
'use strict';
const path = require('node:path');
const fs = require('node:fs/promises');
const {randomUUID} = require('node:crypto');
const {createInterface} = require('node:readline');
process.env.PLAYWRIGHT_BROWSERS_PATH = path.join(__dirname, 'browsers');
const {chromium} = require('playwright');

function address(value) {
  const u = new URL(value);
  if (!['http:', 'https:'].includes(u.protocol) || u.username || u.password)
    throw Error('Use an HTTP(S) URL without embedded credentials.');
  return u;
}

const timeout = 10000;
let current;
async function close() {
  const old = current;
  current = undefined;
  if (old) await old.browser.close().catch(()=>{});
  return {closed:true};
}

async function start(mode, origin) {
  if (!['visible','headless'].includes(mode)) throw Error('Use visible or headless');
  if (current) throw Error('Close the existing session first');
  const browser = await chromium.launch({headless:mode==='headless',chromiumSandbox:true,timeout:20000});
  const s = current = {browser,mode,origin,next:0,tabs:new Map()};
  browser.once('disconnected',()=>{ if (current===s) current=undefined; });
  try {
    const context = s.context = await browser.newContext({
      acceptDownloads:true,serviceWorkers:'block',viewport:{width:1280,height:800}
    });
    context.setDefaultTimeout(timeout);
    await context.route('**/*',route=>{
      const r=route.request();
      let allow=false;
      try {
        const u=address(r.url());
        if (u.origin===origin) {
          allow=['GET','HEAD','OPTIONS'].includes(r.method());
          if (!allow && s.post && r.method()==='POST') {
            s.post=false;
            allow=true;
          }
        } else if (u.protocol==='https:' && !r.isNavigationRequest() &&
                   ['stylesheet','font','image','script'].includes(r.resourceType()) && r.method()==='GET') allow=true;
      } catch {}
      return (allow ? route.continue() : route.abort()).catch(()=>{});
    });
    await context.routeWebSocket('**/*',socket=>socket.close());
    context.on('page',page=>{
      if (s.tabs.size>=8) { page.close().catch(()=>{});return; }
      const id=++s.next;
      s.tabs.set(id,page);
      page.on('close',()=>{
        s.tabs.delete(id);
        if (s.page===page) s.page=Array.from(s.tabs.values()).at(-1);
      });
      page.on('download',d=>{if(!s.downloading) d.cancel().catch(()=>{});});
      page.on('framenavigated',frame=>{
        if(frame!==page.mainFrame() || frame.url()==='about:blank') return;
        try {if(address(frame.url()).origin===origin) return;}catch{}
        page.close().catch(()=>{});
      });
    });
    s.page=await context.newPage();
    return s;
  } catch(e) {await close();throw e;}
}

function checkPage(s,page) {
  if (!page || page.isClosed()) throw Error('Tab closed. Switch tab or restart the session.');
  if(address(page.url()).origin!==s.origin) throw Error('Outside this session origin');
}

async function saveDownload(d,s) {
  if(address(d.url()).origin!==s.origin) throw Error('Unexpected download origin');
  const root=process.env.PI_CODING_AGENT_DIR;
  if (!root || !path.isAbsolute(root)) throw Error('Missing Pi profile');
  const parent=await fs.realpath(path.resolve(root,'..'));
  const dir=path.join(parent,'Browser Downloads');
  await fs.mkdir(dir,{recursive:true});
  if ((await fs.lstat(dir)).isSymbolicLink() || (await fs.realpath(dir))!==dir) throw Error('Unsafe download directory');
  const file=path.join(dir,randomUUID()+'-'+d.suggestedFilename().replace(/[^a-zA-Z0-9._-]/g,'_').slice(-100));
  const stream=await d.createReadStream();
  if (!stream) throw Error('Download failed');
  const handle=await fs.open(file,'wx');
  let bytes=0;
  try {
    for await(const part of stream) {
      bytes+=part.length;
      if(bytes>128*1024*1024) throw Error('Download exceeds 128 MiB');
      await handle.writeFile(part);
    }
    await handle.close();
    if(await d.failure()) throw Error('Download failed');
    return {file,bytes};
  } catch(e) {
    await handle.close().catch(()=>{});
    await fs.unlink(file).catch(()=>{});
    throw e;
  } finally {await d.delete().catch(()=>{});}
}

async function run(q) {
  const action=q.action || (q.url?'once':q.click?'click':'read');
  if(action==='close') return close();
  const single=action==='once';
  if(single && current) throw Error('Use navigate in this session or close it first');
  if(['start','once'].includes(action)) {
    const u=address(q.url);
    await start(q.mode||'headless',u.origin);
  }
  const s=current;
  if(!s) throw Error('No active browser. Use start with url and mode.');
  try {
    if(q.mode && q.mode!==s.mode) throw Error('Close before changing mode');
    if(action==='switch' || (action==='closeTab' && q.tab)) {
      if(!s.tabs.has(q.tab)) throw Error('Unknown tab');
      s.page=s.tabs.get(q.tab);
      await s.page.bringToFront();
    }
    if(action==='closeTab'){
      if(s.tabs.size<=1) return close();
      await s.page.close();
      await s.page.bringToFront();
    }
    if(['start','once','navigate','newTab'].includes(action)) {
      const u=address(q.url);
      if(u.origin!==s.origin) throw Error('Close and start a new session for another origin');
      if(action==='newTab'){
        if(s.tabs.size>=8) throw Error('Tab limit reached');
        s.page=await s.context.newPage();
      }
      const response=await s.page.goto(u.href,{waitUntil:'domcontentloaded',timeout:20000});
      if(response && !response.ok()) throw Error('HTTP '+response.status());
    }
    const p=s.page;
    checkPage(s,p);
    const label=()=>{const name=q.target||q.click; if(!name) throw Error('Specify target by accessible name');return name;};
    const field=()=>p.getByLabel(label(),{exact:true});
    const button=()=>{
      const named=role=>p.getByRole(role,{name:label(),exact:true});
      return named('button').or(named('link'));
    };
    let download;
    switch(action) {
      case 'start': case 'once': case 'navigate': case 'newTab':
        if(q.click) await button().click(); break;
      case 'switch': case 'closeTab': case 'tabs': case 'read': break;
      case 'click': case 'submit':
        s.post=action==='submit' && q.approved===true;
        try {await button().click();} finally {s.post=false;}
        break;
      case 'fill': {
        const f=field();
        if (await f.evaluate(el=>el.type==='password' || el.type==='file' || /password|one-time-code|cc-/.test(el.autocomplete||'')))
          throw Error('Sensitive field. Enter manually in visible mode.');
        await f.fill(q.value);break;
      }
      case 'select': {
        const name=label();
        await field().or(p.getByRole('combobox',{name,exact:true})).or(p.getByRole('listbox',{name,exact:true})).selectOption({label:q.value});
        break;
      }
      case 'check': await field().setChecked(q.checked!==false);break;
      case 'press':
        if (!['Enter','Tab','Escape','ArrowDown','ArrowUp','PageDown','PageUp'].includes(q.value)) throw Error('Unsupported key');
        await p.keyboard.press(q.value);break;
      case 'scroll': await p.evaluate(y=>window.scrollBy(0,y),Math.max(-5000,Math.min(5000,q.pixels??650)));break;
      case 'back': await p.goBack({waitUntil:'domcontentloaded'});break;
      case 'forward': await p.goForward({waitUntil:'domcontentloaded'});break;
      case 'reload': await p.reload({waitUntil:'domcontentloaded'});break;
      case 'download':
        s.downloading=true;
        try {
          const [d]=await Promise.all([p.waitForEvent('download'),button().click()]);
          download=await saveDownload(d,s);
        } finally {s.downloading=false;}
        break;
      default: throw Error('Unknown action');
    }
    if(q.waitFor) await p.getByText(q.waitFor,{exact:false}).first().waitFor({state:'visible'});
    await p.waitForLoadState('load',{timeout:2500}).catch(()=>{});
    checkPage(s,p);
    const tabs=[];
    for(const [id,t] of s.tabs) tabs.push({id,active:t===p,title:(await t.title().catch(()=>'')).slice(0,100)});
    const result={mode:s.mode,origin:s.origin,tabs,download,title:(await p.title()).slice(0,250),
      text:(await p.locator('body').innerText()).slice(0,10000),
      controls:(await p.locator('body').ariaSnapshot()).slice(0,3500)};
    if(q.screenshot || q.screenshots===true) result.jpeg=(await p.screenshot({type:'jpeg',quality:80,timeout:6000})).toString('base64');
    return result;
  } catch(e) {
    if(action==='start') await close();
    throw e;
  } finally {if(single) await close();}
}

async function main() {
  if(process.argv[2]==='--check'){
    const s=await start(process.argv[3]||'headless','about:blank');
    try {
      await s.page.setContent('<button onclick="this.textContent=42">Test</button>');
      await s.page.getByRole('button').click();
      if(await s.page.getByRole('button').innerText()!=='42') throw Error('Click failed');
      process.stdout.write(JSON.stringify({chromium:s.browser.version(),playwright:require('playwright/package.json').version}));
    } finally {await close();}
    return;
  }
  if(process.argv[2]!=='--session'){
    let payload='';
    for await(const chunk of process.stdin) payload+=chunk;
    try{process.stdout.write(JSON.stringify(await run(JSON.parse(payload))));} finally{await close();}
    return;
  }
  let timer;
  const idle=()=>{timer=setTimeout(async()=>{await close();process.exit(0);},600000);};
  idle();
  try {
    for await(const line of createInterface({input:process.stdin,crlfDelay:Infinity})){
      clearTimeout(timer);
      try {process.stdout.write(JSON.stringify({result:await run(JSON.parse(line))})+'\n');}
      catch(e) {process.stdout.write(JSON.stringify({error:String(e.message).split('\n')[0].slice(0,300)})+'\n');}
      idle();
    }
  } finally {clearTimeout(timer);await close();}
}
main().catch(e=>{process.stderr.write(String(e.message).split('\n')[0].slice(0,300));process.exitCode=1;});
