// node test_browser_sessions.cjs <installed audion-browser.cjs> <isolated test directory> [visible]
'use strict';
const assert=require('node:assert/strict');
const fs=require('node:fs/promises');
const http=require('node:http');
const {spawn}=require('node:child_process');
const {once}=require('node:events');
const {createInterface}=require('node:readline');
const path=require('node:path');
const [worker,dir,mode='headless']=process.argv.slice(2);
async function test(){
  assert.ok(path.isAbsolute(worker)&&path.isAbsolute(dir));
  const root=await fs.mkdtemp(path.join(dir,'browser-test-'));
  const server=http.createServer((req,res)=>{
    if(req.url==='/file'){
      res.writeHead(200,{'Content-Disposition':'attachment; filename="test.txt"'});res.end('Audion test');return;
    }
    res.writeHead(200,{'Content-Type':'text/html; charset=utf-8'});
    if(req.url==='/two'){res.end('<title>Two</title>Next');return;}
    res.end('<title>One</title><label>City<input id="city"></label>'+
      '<label>Category<select id="cat"><option>One</option><option>Two</option></select></label>'+
      '<label>Opt<input type="checkbox" id="opt"></label><label>Secret<input type="password"></label>'+
      '<button onclick="show.textContent=city.value+cat.value+opt.checked">Show</button><div id="show"></div>'+
      '<a href="/two">Next</a> <a href="/file" download>File</a><div style="height:1800px"></div>');
  });
  server.listen(0,'127.0.0.1');await once(server,'listening');
  const url='http://127.0.0.1:'+server.address().port+'/';
  const p=spawn(process.execPath,[worker,'--session'],{windowsHide:true,stdio:['pipe','pipe','inherit'],
    env:{...process.env,PI_CODING_AGENT_DIR:path.join(root,'profile')}});
  const lines=createInterface({input:p.stdout})[Symbol.asyncIterator]();
  async function send(action,options={},error){
    p.stdin.write(JSON.stringify({action,...options})+'\n');
    const line=await lines.next();
    assert.equal(line.done,false);
    const reply=JSON.parse(line.value);
    if(error){assert.match(reply.error,error);return;}
    assert.equal(reply.error,undefined);
    return reply.result;
  }
  try{
    await send('read',{},/No active/);
    await send('start',{url:'file:///test'},/HTTP/);
    const opened=await send('start',{url,mode});
    assert.equal(opened.mode,mode);
    await send('start',{url,mode},/Close/);
    await send('navigate',{url:'https://example.invalid/'},/origin/);
    await send('fill',{target:'Secret',value:'test'},/Sensitive/);
    await send('fill',{target:'City',value:'Bishkek'});
    await send('select',{target:'Category',value:'Two'});
    await send('check',{target:'Opt'});
    await send('newTab',{url:url+'two'});
    assert.equal((await send('tabs')).tabs.length,2);
    await send('switch',{tab:1});
    const result=await send('click',{target:'Show',waitFor:'BishkekTwotrue',screenshot:true});
    assert.match(result.text,/BishkekTwotrue/);
    assert.ok(result.jpeg.startsWith('/9j/'));
    await send('closeTab',{tab:2});
    await send('scroll',{pixels:320});
    await send('press',{value:'PageUp'});
    await send('click',{target:'Next'});
    assert.equal((await send('back')).title,'One');
    assert.equal((await send('forward')).title,'Two');
    await send('navigate',{url});
    const file=(await send('download',{target:'File'})).download;
    assert.equal(path.dirname(file.file),path.join(root,'Browser Downloads'));
    assert.equal(await fs.readFile(file.file,'utf8'),'Audion test');
    assert.equal((await send('close')).closed,true);
    await send('read',{},/No active/);
    assert.equal((await send(undefined,{url,click:'Next'})).title,'Two');
    await send('read',{},/No active/);
    console.log(mode+' PASS · sessions, forms, tabs, screenshot, navigation, download, old URL, errors');
  } finally{
    p.stdin.end();
    server.close();
    if(p.exitCode===null) await once(p,'exit');
  }
}
test().catch(err=>{console.error(err);process.exitCode=1;});
