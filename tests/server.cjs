const http=require('node:http')
const port=Number(process.env.PORT)
http.createServer((req,res)=>res.end("Stark fixture "+port)).listen(port,'127.0.0.1',()=>console.log('ready',port))
