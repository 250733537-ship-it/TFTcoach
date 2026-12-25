const {spawnSync}=require("child_process")
const req=[["initialize",{protocolVersion:"2025-06-18",capabilities:{},clientInfo:{name:"test",version:"1"}}],["notifications/initialized",{}],["tools/list",{}],...["tft_version","tft_teams","tft_heroes","tft_items"].map((name,i)=>["tools/call",{name,arguments:{query:["","艾希","艾希","无尽之刃"][i]}}])]
const r=spawnSync("./TFTBridge.exe",["--mcp"],{encoding:"utf8",input:req.map(([method,params],id)=>JSON.stringify({jsonrpc:"2.0",id:id===1?undefined:id,method,params})).join("\n")+"\n"})
const rows=r.stdout.trim().split("\n").map(x=>JSON.parse(x))
if(r.status||rows.length!==6||rows.some(x=>x.error)||rows[1].result.tools.length!==4)throw Error(r.stderr+" "+r.stdout.slice(0,180))
console.log(rows[0].result,rows[1].result.tools.map(x=>x.name))
for(let x of rows.slice(2)){let y=JSON.parse(x.result.content[0].text); console.log(y.Patch,y.Time, y.rows[0]?.Name||y.rows);if(y.rows.length===0)throw Error('empty')}
