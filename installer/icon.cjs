const fs=require("fs"),{Resvg}=require("../.tools/icons/node_modules/@resvg/resvg-js")
const path="src/Brand/", svg=fs.readFileSync(path+"logo-mark.svg","utf8").trim()
const raster=size=>new Resvg(svg,{fitTo:{mode:"width",value:size}}).render().asPng()
fs.writeFileSync(path+"favicon.svg",svg)
fs.writeFileSync(path+"mark.png",raster(256))
const sizes=[16,20,24,32,40,48,64,128,256],head=Buffer.alloc(6+sizes.length*16)
head[2]=1;head[4]=sizes.length
let pos=head.length
const images=sizes.map((n,i)=>{const b=raster(n),j=6+i*16;head[j]=head[j+1]=n%256;head[j+4]=1;head[j+6]=32;head.writeUInt32LE(b.length,j+8);head.writeUInt32LE(pos,j+12);pos+=b.length;return b})
fs.writeFileSync(path+"Stark.ico",Buffer.concat([head,...images]))
fs.writeFileSync(".tools/mini.png",raster(16))
