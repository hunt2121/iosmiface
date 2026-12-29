import numpy as np,os
from PIL import Image,ImageDraw,ImageFilter
# Значок Android з вихідних файлів iOS (tools/icon_glass у гілці main).
# node icon-masks.js <тека icon_glass> <тека масок> && python3 icon.py <тека icon_glass> <тека масок>
import sys
H=os.path.dirname(os.path.abspath(__file__));R=H+'/../app/src/main/res/';F=sys.argv[1]+'/final/';M=sys.argv[2]+'/'
m={n:np.asarray(Image.open(M+f'{n}.png').convert('RGBA'))[...,3]/255. for n in ('g0-0','g2-0','g3-0','g3-1',*(f'g4-{i}' for i in range(8)))}
shape=np.maximum.reduce([v for k,v in m.items() if k!='g0-0'])
def save(a,night,name):
    c=np.zeros((2448,2448,4),np.uint8);c[408:2040,408:2040]=a;im=Image.fromarray(c)
    # зменшення з урахуванням прозорості
    p=np.asarray(im).astype(float);p[...,:3]*=p[...,3:]/255
    ch=[Image.fromarray(p[...,i].astype(np.float32)) for i in range(4)]
    for d,k in dict(mdpi=1,hdpi=1.5,xhdpi=2,xxhdpi=3,xxxhdpi=4).items():
        n=int(108*k);q=np.stack([np.asarray(x.resize((n,n),Image.LANCZOS)) for x in ch],-1).clip(0,255);al=q[...,3:]
        q[...,:3]=np.where(al>0,q[...,:3]*255/np.maximum(al,1e-3),0).clip(0,255)
        o=R+f'mipmap-{night}{d}/';os.makedirs(o,exist_ok=True);Image.fromarray(q.round().astype(np.uint8)).save(o+name+'.webp',lossless=True,quality=100,method=6)
for t,night in (('light',''),('dark','night-')):
    im=np.asarray(Image.open(F+f'Windows-{t}.png').convert('RGB')).astype(float)
    bg=np.median(im[:,2:14],1)
    print(t,bg[0],bg[816],bg[-1])
    a=(1-(im/bg[:,None]).min(-1)).clip(0,1);a[a<1.5/255]=0
    out=np.zeros((*a.shape,4));out[...,3]=a*255;k=shape>0;out[k,:3]=im[k];out[k,3]=255
    save(out.round().astype(np.uint8),night,'ic_launcher_front')
# одноколірний: корпус із прорізаними цифрами, капсули й ремінці світліші
side=np.maximum.reduce([m[f'g4-{i}'] for i in range(8)]);sun=np.maximum(m['g4-2'],m['g4-6'])
strap=np.maximum(m['g3-0'],m['g3-1']);gap=np.asarray(Image.fromarray((m['g2-0']*255).astype(np.uint8)).filter(ImageFilter.MaxFilter(37)))/255.
low=np.maximum(m['g4-0'],m['g4-4'])*.25
al=np.maximum(np.maximum(side*(.45+low)*(1-sun)+sun*side*1.0,strap*.7)*(1-gap),m['g2-0']*(1-m['g0-0']))
mono=np.zeros((*al.shape,4),np.uint8);mono[...,:3]=255;mono[...,3]=(al*255).round();save(mono,'','ic_launcher_mono')
