const {chromium}=require('playwright'),fs=require('fs');const A=process.argv[2]+'/BandFace.icon/Assets/';
(async()=>{const b=await chromium.launch();const p=await b.newPage({viewport:{width:1632,height:1632}});
for(const f of fs.readdirSync(A)){const s=fs.readFileSync(A+f,'utf8').replace('width="1024" height="1024"','width="1632" height="1632"');
await p.setContent('<body style="margin:0">'+s);await p.screenshot({path:process.argv[3]+'/'+f.replace('.svg','.png'),omitBackground:true});}await b.close()})()
