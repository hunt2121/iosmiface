import numpy as np
exec(open('bg4.py').read().split("G=base.copy()")[0])
JB='/usr/share/fonts/truetype/jetbrains-mono/JetBrainsMono-ExtraBold.ttf'
PAD=400
def draw(items,fill=None,size=420,gap=90,sw=5,reps=(-1,0,1),crop=True,stroke=None):
    """fill: RGBA-заливка літер (L-маска повертається окремо)"""
    fi=ImageFont.truetype(IB,size); h=-fi.getbbox('0',anchor='ls')[1]
    fj=ImageFont.truetype(JB,size); hj=-fj.getbbox('1',anchor='ls')[1]; fj=ImageFont.truetype(JB,round(size*h/hj))
    cell=max(fi.getlength(c) for c in '0123456789')
    def adv(c): return cell*0.45 if c==':' else cell
    ov=Image.new('L',(1024*3,1024+2*PAD),0); d=ImageDraw.Draw(ov)
    for t,y,dx in items:
        w=sum(adv(c) for c in t)
        for k in reps:
            x=1536+dx+k*(w+gap)-w/2
            for c in t:
                f=fj if c=='1' else fi; a=adv(c)
                d.text((x+a/2,y+PAD+h/2),c,font=f,fill=255,stroke_width=sw if stroke else 0,anchor='ms'); x+=a
    return ov.crop((1024,PAD,2048,PAD+1024)) if crop else ov
rows=[('03:30',138),('09:55',520),('20:27',902)]
fixed=[]
for t,y in rows:
    b=np.asarray(draw([(t,y,0)],reps=(0,),crop=False,stroke=1)); yy,xx=np.where(b>0)
    fixed.append((t,y-10,512-((xx.min()+xx.max())/2-1024)))
fill_mask=draw(fixed)                 # внутрішність літер
outer=draw(fixed,stroke=1)            # з обводкою
ring=ImageChops.subtract(outer,fill_mask)
cap=m.rounded_mask((1024,1024),m.CAPSULE,(m.CAPSULE[2]-m.CAPSULE[0])/2)
st=Image.new('L',(1024,1024),0); ImageDraw.Draw(st).rectangle((400,0,627,1023),fill=255)
protect=ImageChops.lighter(cap,st)
def gradient(stops,angle=0):
    """stops: [(t,(r,g,b))], t∈0..1 вздовж напрямку angle (градуси, 0 = зверху вниз)"""
    yy,xx=np.mgrid[0:1024,0:1024].astype(np.float32); import math
    a=math.radians(angle); t=((xx-512)*math.sin(a)+(yy-512)*math.cos(a))/1448+0.5
    t=t.clip(0,1); out=np.zeros((1024,1024,3),np.float32)
    ts=[s[0] for s in stops]
    for ch in range(3): out[...,ch]=np.interp(t,ts,[s[1][ch] for s in stops])
    return Image.fromarray(out.clip(0,255).astype(np.uint8),'RGB')
def build(basei,stops,fill_a,ring_col,ring_a,angle=0):
    G=basei.convert('RGB').copy()
    fm=fill_mask.point(lambda v:int(v*fill_a))
    G.paste(gradient(stops,angle),(0,0),fm)
    rm=ring.point(lambda v:int(v*ring_a))
    G.paste(Image.new('RGB',(1024,1024),ring_col),(0,0),rm)
    G.paste(basei,(0,0),protect)
    return G
bl=Image.open(m.ICONS+'/icon-light.png').convert('RGB')
V=[
 ('Синій→фіолет',[(0,(60,140,255)),(1,(180,90,255))],.55),
 ('Захід',[(0,(255,200,60)),(.5,(255,110,90)),(1,(190,70,200))],.55),
 ('М\'ята→блакить',[(0,(80,230,170)),(1,(60,150,255))],.55),
 ('Жовтий (акцент)',[(0,(255,214,10)),(1,(255,140,0))],.6),
 ('Райдуга м\'яко',[(0,(255,90,120)),(.33,(255,190,60)),(.66,(80,220,150)),(1,(80,150,255))],.5),
 ('Сірий вертикальний',[(0,(255,255,255)),(1,(120,120,130))],.28),
]
darks=[];lights=[]
for n,stops,a in V:
    darks.append((n,build(base,stops,a,(255,255,255),.2,angle=20)))
    lights.append((n,build(bl,stops,a*.9,(0,0,0),.18,angle=20)))
f=ImageFont.truetype('/usr/share/fonts/opentype/inter/Inter-SemiBold.otf',22); cw=300; gap=24
def sheet(items,name):
    c=Image.new('RGB',(3*cw+4*gap,2*(cw+52)+gap),(236,237,243)); d=ImageDraw.Draw(c)
    for i,(n,im) in enumerate(items):
        x=gap+(i%3)*(cw+gap); y=gap+(i//3)*(cw+52)
        im=im.resize((cw,cw),Image.LANCZOS); mk=Image.new('L',(cw*4,cw*4),0); ImageDraw.Draw(mk).rounded_rectangle((0,0,cw*4-1,cw*4-1),radius=int(cw*4*.2237),fill=255); mk=mk.resize((cw,cw),Image.LANCZOS)
        c.paste(im,(x,y),mk); d.text((x+4,y+cw+10),n,font=f,fill=(30,30,40))
    c.save(name)
sheet(darks,'grad_dark.png'); sheet(lights,'grad_light.png')
for i,(n,im) in enumerate(darks): im.save(f'grad_d{i+1}.png')
for i,(n,im) in enumerate(lights): im.save(f'grad_l{i+1}.png')
