const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const html = require('node:fs').readFileSync(__dirname+'/site/index.html','utf8');
const script = html.match(/<script>([\s\S]+?)<\/script>/)[1];

async function load(day,status) {
  const nodes = {};
  const document = {addEventListener(){},querySelector(id){
    return nodes[id] ||= {setAttribute(){},focus(){}};
  }};
  const feed = {status,date:'2026-12-20',checked:'16:30',list:[null],
    tomorrow:[{date:'2026-12-21',menu:'',dinner:'굴국밥',slide:2,post:'https://www.instagram.com/donto_gasan/p/sample/'}]};
  class Clock extends Date {static now(){return Date.parse(day+'T00:00:00+09:00')}}
  vm.runInNewContext(script,{document,Date:Clock,localStorage:{gasanStars:'[0]'},setInterval(){},
    fetch:async()=>({ok:true,json:async()=>feed})});
  await new Promise(resolve=>setImmediate(resolve));
  return nodes;
}

test('tomorrow dinner only, no lunch arrow, restored favorite',async()=>{
  const ui = await load('2026-12-20');
  assert.equal(ui['#count'].textContent,1);
  assert.doesNotMatch(ui['#list'].innerHTML,/data-turn|굴국밥/);
  ui['#dinner'].onclick();
  assert.match(ui['#list'].innerHTML,/내일 메뉴/);
  ui['#list'].onclick({target:{closest:()=>({dataset:{turn:'0',side:'right'}})}});
  assert.match(ui['#list'].innerHTML,/굴국밥/);
  assert.match(ui['#list'].innerHTML,/img_index=2/);
});
test('KST midnight rollover and expiry',async()=>{
  for(const day of ['2026-12-21','2026-12-22']){
    const ui=await load(day);
    ui['#dinner'].onclick();
    assert.equal(ui['#list'].innerHTML.includes('굴국밥'),day==='2026-12-21');
  }
});

test('dated post and connection failures stay on the correct day',async()=>{
 const status={'2026-12-20':{_Bxebxon:{menu:'posted',post:'https://pf.kakao.com/_Bxebxon/123'},_gdqxdn:{menu:'connection'}}};
 const ui=await load('2026-12-20',status);
 assert.match(ui['#list'].innerHTML,/오늘 게시물 확인/);
 assert.ok(ui['#list'].innerHTML.includes('https://pf.kakao.com/_Bxebxon/123'));
 assert.match(ui['#list'].innerHTML,/채널 연결 실패/);
 assert.doesNotMatch((await load('2026-12-21',status))['#list'].innerHTML,/오늘 게시물 확인|채널 연결 실패/);
});
