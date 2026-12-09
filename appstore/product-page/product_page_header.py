#!/usr/bin/env python3
"""Header (21:9, 3840×1646) і універсальна картинка (16:9, 5244×2950) для сторінки продукту App Store.
Два циферблати по боках (ARCH зі знімка src/arch-uk.jpg, Band 01 з src/band01-*.png), заголовок по центру в безпечній зоні Apple.
Мови: uk, ru, en. PNG без прозорості. Використання: python3 appstore/product-page/product_page_header.py
Підпис дати ARCH і «НА СВЯЗИ» в Band 01 для ru/en домальовані шрифтом Inter."""
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import os, sys
HERE=os.path.dirname(os.path.abspath(__file__)); SRC=os.path.join(HERE,"src")
F="/usr/share/fonts/opentype/inter/InterDisplay-{}.otf"
def bgfill(W,H):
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
    return bg
def rmask(size,rad,ss=4):
    m=Image.new("L",(size[0]*ss,size[1]*ss),0)
    ImageDraw.Draw(m).rounded_rectangle((0,0,size[0]*ss-1,size[1]*ss-1),radius=rad*ss,fill=255)
    return m.resize(size,Image.LANCZOS)
def glow(bg,x,y,w,h,rad,col=(255,255,255),a=40):
    g=Image.new("RGBA",bg.size,(0,0,0,0)); ImageDraw.Draw(g).rounded_rectangle((x-20,y-20,x+w+20,y+h+20),radius=rad+20,fill=col+(a,))
    g=g.filter(ImageFilter.GaussianBlur(60*bg.size[1]//1646)); bg.paste(g,(0,0),g)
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
def put(bg,im,cx,cy):
    x=int(cx-im.width/2); y=int(cy-im.height/2); glow(bg,x,y,im.width,im.height,int(im.width*.34)); bg.paste(im,(x,y),im)
def text(bg,safe,title,sub,tsz):
    d=ImageDraw.Draw(bg); sx,sy,sw,sh=safe
    ft=ImageFont.truetype(F.format("Bold"),tsz); fs=ImageFont.truetype(F.format("Medium"),int(tsz*.42))
    cx=sx+sw/2; cy=sy+sh/2
    tb=d.textbbox((0,0),title,font=ft,anchor="ls"); sb=d.textbbox((0,0),sub,font=fs,anchor="ls")
    gap=tsz*.35; tot=(tb[3]-tb[1])+gap+(sb[3]-sb[1]); y=cy-tot/2-tb[1]
    d.text((cx,y),title,font=ft,fill=(255,255,255),anchor="ms")
    d.text((cx,y+tb[3]+gap-sb[1]),sub,font=fs,fill=(170,170,178),anchor="ms")

T={"en":("Watch faces","in one tap"),"uk":("Циферблати","в один дотик"),"ru":("Циферблаты","в одно касание")}
# (ім'я, W, H, безпечна зона, розмір заголовка, висота циферблатів)
SIZES=[("header",3840,1646,(1097,493,1646,661),230,1155),("universal",5244,2950,(1921,660,1402,962),220,1500)]
for lang,(t1,t2) in T.items():
    for name,W,H,safe,tsz,fh in SIZES:
        bg=bgfill(W,H)
        arch=Image.open(os.path.join(SRC,"arch-uk.jpg")).convert("RGB")
        if lang=="en":
            d=ImageDraw.Draw(arch); d.rectangle((134,166,282,202),fill=(0,0,0))
            f=ImageFont.truetype(F.format("SemiBold"),31); d.text((208,185),"SA 30.05",font=f,fill=(255,255,255),anchor="mm")
        arch=arch.crop((55,78,361,804))
        band=Image.open(os.path.join(SRC,"band01-en.png" if lang=="en" else "band01-uk.png")).convert("RGB")
        if lang=="ru":
            d=ImageDraw.Draw(band); d.rectangle((395,188,628,232),fill=(0,0,0))
            f=ImageFont.truetype(F.format("Bold"),34); d.text((511,211),"НА СВЯЗИ",font=f,fill=(128,128,132),anchor="mm")
        band=band.crop((329,69,695,955) if lang=="en" else (331,71,692,953))
        rw=round(11*fh/1155)
        put(bg,stadium(arch,fh,rw=rw,cut=9),W*.14,H/2)
        put(bg,stadium(band,fh,rw=rw,cut=5,w=int(arch.width*fh/arch.height)),W*.86,H/2)
        text(bg,safe,t1,t2,tsz)
        f=os.path.join(HERE,f"{name}-{lang}-{W}x{H}.png"); bg.save(f); print(f)
