#!/usr/bin/env python3
"""Header (21:9, 3840×1646) для сторінки продукту App Store.
Два циферблати по боках (ARCH і BAND 01 мовою сторінки: src/faces/<циферблат>-<мова>.png), заголовок по центру в безпечній зоні Apple.
17 мов; шрифти ja/zh/ko/ar — див. tools/appstore_text.py. PNG без прозорості. Використання: python3 appstore/product-page/product_page_header.py [вихідна_тека]"""
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import os, sys
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),"..","..","tools"))
from appstore_text import Font
import appstore_layers as L
HERE=os.path.dirname(os.path.abspath(__file__)); SRC=os.path.join(HERE,"src"); PSD=None
if "--psd" in sys.argv: i=sys.argv.index("--psd"); PSD=sys.argv[i+1]; del sys.argv[i:i+2]; os.makedirs(PSD,exist_ok=True)   # --psd <тека>: ще й вихідні файли з шарами
OUT=sys.argv[1] if len(sys.argv)>1 else HERE
F="/usr/share/fonts/opentype/inter/InterDisplay-{}.otf"
def bgfill(W,H,k=3):
    W,H=W*k,H*k
    bg=Image.new("RGB",(W,H),(0,0,0)); d=ImageDraw.Draw(bg,"RGBA"); s=H/1646
    rings=[(.93,.2,300,100,8),(.93,.2,480,40,6),(.5,1.0,330,70,7),(.5,1.0,520,34,6),(.30,.86,46,96,8),(.70,.1,40,96,8),(.04,.2,130,90,7),(.62,.78,56,90,8)]
    for fx,fy,r,al,wd in rings:
        r*=s; cx,cy=W*fx,H*fy; d.ellipse((cx-r,cy-r,cx+r,cy+r),outline=(255,255,255,al),width=max(2,int(wd*s)))
    fills=[(.30,.15,170,34),(.74,.9,230,30),(.5,-.02,200,28),(.99,.72,200,30),(.04,.55,110,30)]
    for fx,fy,r,al in fills:
        r*=s; cx,cy=W*fx,H*fy; d.ellipse((cx-r,cy-r,cx+r,cy+r),fill=(255,255,255,al))
    dots=[(.965,.1,46,(251,191,36)),(.67,.18,30,(244,90,160)),(.35,.88,36,(96,165,250)),(.58,.9,26,(45,212,191)),(.25,.1,26,(139,92,246)),(.05,.78,30,(251,191,36)),(.965,.62,24,(244,90,160)),(.42,.08,20,(45,212,191))]
    for fx,fy,r,c in dots:
        r*=s; cx,cy=W*fx,H*fy; d.ellipse((cx-r,cy-r,cx+r,cy+r),fill=c)
    return bg.resize((W//k,H//k),Image.LANCZOS)
def rmask(size,rad,ss=4):
    m=Image.new("L",(size[0]*ss,size[1]*ss),0)
    ImageDraw.Draw(m).rounded_rectangle((0,0,size[0]*ss-1,size[1]*ss-1),radius=rad*ss,fill=255)
    return m.resize(size,Image.LANCZOS)
def glow(bg,name,x,y,w,h,rad,col=(255,255,255),a=40):
    g=Image.new("RGBA",bg.size,(0,0,0,0)); ImageDraw.Draw(g).rounded_rectangle((x-20,y-20,x+w+20,y+h+20),radius=rad+20,fill=col+(a,))
    g=g.filter(ImageFilter.GaussianBlur(60*bg.size[1]//1646)); L.put(bg,name+": сяйво",g)
def face(img,h,ring=10,k=.34):
    w=int(img.width*h/img.height); im=img.resize((w,h),Image.LANCZOS).convert("RGB")
    m=rmask((w,h),w//2-2 if False else int(w*k))
    out=Image.new("RGBA",(w,h),(0,0,0,0)); out.paste(im,(0,0),m)
    return out
def stadium(img,h,rw=11,cut=7,w=None):
    w=w or int(img.width*h/img.height); SS=8
    iw,ih=w-2*rw,h-2*rw
    im0=img.convert("RGB").crop((cut,cut,img.width-cut,img.height-cut)).resize((iw,ih),Image.LANCZOS)
    big=Image.new("RGBA",(w*SS,h*SS),(0,0,0,0)); d=ImageDraw.Draw(big)
    d.rounded_rectangle((0,0,w*SS-1,h*SS-1),radius=w*SS//2,fill=(79,79,79,255))
    d.rounded_rectangle((rw*SS,rw*SS,(w-rw)*SS-1,(h-rw)*SS-1),radius=iw*SS//2,fill=(0,0,0,255))
    ring=big.resize((w,h),Image.BOX)
    im=Image.new("RGB",(w,h),(0,0,0)); im.paste(im0,(rw,rw))
    m=Image.new("L",(w*SS,h*SS),0); ImageDraw.Draw(m).rounded_rectangle((rw*SS,rw*SS,(w-rw)*SS-1,(h-rw)*SS-1),radius=iw*SS//2,fill=255)
    m=m.resize((w,h),Image.BOX)
    out=Image.new("RGBA",(w,h),(0,0,0,0))
    out.alpha_composite(ring)           # кільце + чорний круг
    out.paste(im,(0,0),m)               # вміст усередині
    # зовнішня форма: альфа = зовнішній контур
    o=Image.new("L",(w*SS,h*SS),0); ImageDraw.Draw(o).rounded_rectangle((0,0,w*SS-1,h*SS-1),radius=w*SS//2,fill=255)
    out.putalpha(o.resize((w,h),Image.BOX)); return out
def put(bg,name,im,cx,cy):
    x=int(cx-im.width/2); y=int(cy-im.height/2); glow(bg,name,x,y,im.width,im.height,int(im.width*.34)); L.put(bg,name,im,x,y)
def text(bg,safe,title,sub,tsz,lang):
    d=ImageDraw.Draw(bg); sx,sy,sw,sh=safe
    ft=Font(lang,"Bold",tsz); fs=Font(lang,"Medium",int(tsz*.42)); cx=sx+sw/2; cy=sy+sh/2
    m=ImageDraw.Draw(Image.new("L",(10,10))); tb=ft.draw(m,0,0,title,0); sb=fs.draw(m,0,0,sub,0)
    if tb[2]-tb[0]>sw: print("заголовок ширший за безпечну зону",lang,tb[2]-tb[0])
    gap=tsz*.35; tot=(tb[3]-tb[1])+gap+(sb[3]-sb[1]); y=cy-tot/2-tb[1]
    for name,f,t,by,c in (("Заголовок",ft,title,y,(255,255,255)),("Підзаголовок",fs,sub,y+tb[3]+gap-sb[1],(170,170,178))):
        f.draw(d,cx-f.length(t)/2,by,t,c); L.text(bg.size,name,c,lambda d,v: f.draw(d,cx-f.length(t)/2,by,t,v))

T={"en":("Watch faces","in one tap"),"uk":("Циферблати","в один дотик"),"ru":("Циферблаты","в одно касание"),
   "ja":("文字盤を","ワンタップで"),"fr":("Cadrans","en un geste"),"de":("Zifferblätter","mit einem Tipp"),"pl":("Tarcze","jednym dotknięciem"),
   "zh":("表盘","一键安装"),"es":("Esferas","con un toque"),"pt":("Mostradores","com um toque"),"it":("Quadranti","con un tocco"),
   "tr":("Saat yüzleri","tek dokunuşla"),"ko":("워치 페이스","탭 한 번으로"),"vi":("Mặt đồng hồ","chỉ một chạm"),"id":("Tampilan jam","sekali ketuk"),
   "cs":("Ciferníky","jedním klepnutím"),"ar":("واجهات الساعة","بلمسة واحدة")}
ONLY=sys.argv[2:]   # лише ці мови
# (ім'я, W, H, безпечна зона, розмір заголовка, висота циферблатів)
SIZES=[("header",3840,1646,(1097,493,1646,661),230,1155)]
for lang,(t1,t2) in T.items():
    if ONLY and lang not in ONLY: continue
    for name,W,H,safe,tsz,fh in SIZES:
        if PSD: L.start()
        bg=bgfill(W,H); L.add("Кола",bg.convert("RGBA"))
        # циферблати потрібною мовою: намальовані превʼю 424×1040 (лише картинки)
        rw=round(11*fh/1155); w=round((fh-2*rw)*424/1040)+2*rw
        for n,x in (("arch",.14),("band01",.86)):
            im=Image.open(os.path.join(SRC,"faces",f"{n}-{lang}.png")).convert("RGBA"); k=Image.new("RGBA",im.size,(0,0,0,255)); k.alpha_composite(im)
            put(bg,{"arch":"ARCH","band01":"BAND 01"}[n],stadium(k,fh,rw=rw,cut=0,w=w),W*x,H/2)
        text(bg,safe,t1,t2,tsz,lang)
        f=os.path.join(OUT,f"{name}-{lang}-{W}x{H}.png"); bg.save(f); print(f)
        if PSD: print(lang,"відмінність .psd від PNG:",L.save(os.path.join(PSD,f"{name}-{lang}.psd"),bg))
