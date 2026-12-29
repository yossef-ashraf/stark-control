const http=require('node:http')
const port=Number(process.env.PORT)
const server=http.createServer((req,res)=>{
  if(req.url==='/redirect'){
    res.writeHead(302,{Location:'/destination','Set-Cookie':'fixture=1; Path=/; HttpOnly'})
    return res.end()
  }
  if(req.url==='/origin') return res.end(req.headers.origin || '')
  res.end("Stark fixture "+port)
})
server.on('upgrade',(req,socket)=>{
  const accept=require('node:crypto').createHash('sha1')
    .update(req.headers['sec-websocket-key']+'258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64')
  socket.on('error',()=>socket.destroy())
  socket.write('HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: '+accept+'\r\n\r\n')
  socket.end(Buffer.from([0x81,2,79,75,0x88,0]))
})
server.listen(port,'127.0.0.1',()=>console.log('ready',port))
