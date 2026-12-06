#!/usr/bin/env python3
"""Інструмент для .rpk (швидкі застосунки Xiaomi Smart Band 10/11): перегляд, перевірка підпису, перепідпис.

  rpk_tool.py info   app.rpk
  rpk_tool.py verify app.rpk
  rpk_tool.py sign   app.rpk out.rpk --key key.pem --cert cert.pem [--min-api 1] [--min-platform 1200]
                     [--minify] [--drop common/cards/]

Ключ: openssl req -newkey rsa:2048 -nodes -keyout key.pem -x509 -days 3650 -out cert.pem -subj "/CN=BandFace"
--minify потребує Node.js і terser (npm i terser; шукається в node_modules/.bin або через npx).
Формат підпису розібрано з робочих пакетів і перевірено на них (див. RPK.md); браслет приймає самопідписаний ключ.
"""
import struct,zipfile,hashlib,zlib,io,json,subprocess,sys,os,argparse,tempfile
S=lambda b:hashlib.sha256(b).digest()
P=struct.pack
def chunked(parts,cs=1<<20):
    ds=[S(b'\xa5'+P('<I',len(p[o:o+cs]))+p[o:o+cs]) for p in parts for o in range(0,len(p),cs)]
    return S(b'\x5a'+P('<I',len(ds))+b''.join(ds))
def sign(data,key):
    with tempfile.TemporaryDirectory() as t:
        d=os.path.join(t,'d'); s=os.path.join(t,'s'); open(d,'wb').write(data)
        subprocess.run(['openssl','dgst','-sha256','-sign',key,'-out',s,d],check=True); return open(s,'rb').read()
def build(src,dst,key,cert_pem,edit=None):
    z=zipfile.ZipFile(src); files={}
    order=[n for n in z.namelist() if not n.endswith('/') and n!='META-INF/CERT']
    for n in order: files[n]=z.read(n)
    if edit: edit(files)
    order=[n for n in order if n in files]
    dig={n:hashlib.sha256(files[n]).hexdigest() for n in order}
    h=json.dumps({"algorithm":"SHA-256","digests":dig},separators=(',',':')).encode()
    cb=io.BytesIO(); c=zipfile.ZipFile(cb,'w',zipfile.ZIP_DEFLATED); c.writestr('hash.json',h); c.close()
    files['META-INF/CERT']=cb.getvalue()
    names=['META-INF/CERT']+order
    out=io.BytesIO(); zo=zipfile.ZipFile(out,'w',zipfile.ZIP_DEFLATED)
    for n in names:
        zi=zipfile.ZipInfo(n,(2026,1,1,0,0,0)); zi.compress_type=zipfile.ZIP_DEFLATED; zo.writestr(zi,files[n])
    zo.close(); raw=out.getvalue()
    e=raw.rfind(b'PK\x05\x06'); cdoff=struct.unpack('<I',raw[e+16:e+20])[0]
    entries,cd,eocd=raw[:cdoff],raw[cdoff:e],raw[e:]
    der=subprocess.run(['openssl','x509','-in',cert_pem,'-outform','der'],capture_output=True).stdout
    spki=subprocess.run(['openssl','x509','-in',cert_pem,'-pubkey','-noout'],capture_output=True,text=True).stdout
    spki=subprocess.run(['openssl','pkey','-pubin','-outform','der'],input=spki.encode(),capture_output=True).stdout
    blk=len(entries)
    e2=bytearray(eocd); struct.pack_into('<I',e2,16,blk)
    digest=chunked([entries,cd,bytes(e2)])
    # pair 0x01000201: per-file digests
    ent=b''.join(P('<I',zlib.crc32(n.encode()))+P('<H',32)+S(files[n]) for n in names)
    body=P('<I',0x103)+ent
    s2=sign(body,key); rec2=P('<III',len(s2)+8,0x103,len(s2))+s2
    v2=P('<II',0,len(body))+body+rec2
    v2=P('<I',len(v2)-4)+v2[4:]
    # pair 0x01000101
    digs=P('<I',44)+P('<I',40)+P('<II',0x103,32)+digest
    certs=P('<I',len(der)+4)+P('<I',len(der))+der
    signed=digs+certs+P('<I',0)
    s1=sign(signed,key); rec1=P('<I',len(s1)+12)+P('<III',len(s1)+8,0x103,len(s1))+s1
    v1=P('<I',len(signed))+signed+rec1+P('<I',len(spki))+spki
    v1=P('<I',len(v1)+4)+P('<I',len(v1))+v1
    pairs=b''
    for pid,val in ((0x01000101,v1),(0x01000201,v2)): pairs+=P('<QI',len(val)+4,pid)+val
    size=len(pairs)+24
    block=P('<Q',size)+pairs+P('<Q',size)+b'RPK Sig Block 42'
    e3=bytearray(eocd); struct.pack_into('<I',e3,16,blk+len(block))
    open(dst,'wb').write(entries+block+cd+bytes(e3))


def verify(path):
    d=open(path,'rb').read(); i=d.index(b'RPK Sig Block 42'); size=struct.unpack('<Q',d[i-8:i])[0]; pos=i+16-size; blk=pos-8
    assert struct.unpack('<Q',d[blk:blk+8])[0]==size
    pairs={}; p=pos
    while p<i-8:
        l=struct.unpack('<Q',d[p:p+8])[0]; pairs[struct.unpack('<I',d[p+8:p+12])[0]]=d[p+12:p+8+l]; p+=8+l
    assert p==i-8
    e=d.rfind(b'PK\x05\x06'); cdoff=struct.unpack('<I',d[e+16:e+20])[0]; assert cdoff==blk+size+8,(cdoff,blk+size+8)
    cd=d[cdoff:e]; e2=bytearray(d[e:]); struct.pack_into('<I',e2,16,blk)
    v=pairs[0x01000101]; sl=struct.unpack('<I',v[8:12])[0]; signed=v[12:12+sl]
    assert struct.unpack('<I',v[0:4])[0]==len(v)-4 and struct.unpack('<I',v[4:8])[0]==len(v)-8
    dg=signed[16:48]; ok1=chunked([d[:blk],cd,bytes(e2)])==dg
    o=12+sl; sig=v[o+16:o+16+256]; spki=v[o+272+4:]
    T=tempfile.mkdtemp(); f=lambda n:os.path.join(T,n)
    open(f('p'),'wb').write(spki); open(f('sd'),'wb').write(signed); open(f('sg'),'wb').write(sig)
    subprocess.run(['openssl','pkey','-pubin','-inform','DER','-in',f('p'),'-out',f('pp.pem')],capture_output=True)
    r1=subprocess.run(['openssl','dgst','-sha256','-verify',f('pp.pem'),'-signature',f('sg'),f('sd')],capture_output=True,text=True).stdout.strip()
    v2=pairs[0x01000201]; bl=struct.unpack('<I',v2[4:8])[0]; body=v2[8:8+bl]; sig2=v2[8+bl+12:8+bl+12+256]
    open(f('sd'),'wb').write(body); open(f('sg'),'wb').write(sig2)
    r2=subprocess.run(['openssl','dgst','-sha256','-verify',f('pp.pem'),'-signature',f('sg'),f('sd')],capture_output=True,text=True).stdout.strip()
    z=zipfile.ZipFile(path); names=[n for n in z.namelist() if not n.endswith('/')]
    ent=body[4:]; ok3=True; k=0
    for n in names:
        c=struct.unpack('<I',ent[k:k+4])[0]; ok3&=(c==zlib.crc32(n.encode()) and ent[k+6:k+38]==S(z.read(n))); k+=38
    ok3&=(k==len(ent))
    import io,json; h=json.loads(zipfile.ZipFile(io.BytesIO(z.read('META-INF/CERT'))).read('hash.json'))['digests']
    ok4=all(hashlib.sha256(z.read(n)).hexdigest()==h[n] for n in names if n!='META-INF/CERT') and len(h)==len(names)-1
    return dict(chunk_digest=ok1,sig1=r1,sig2=r2,entries=ok3,hashjson=ok4,zip_test=z.testzip())


def info(path):
    z=zipfile.ZipFile(path); m=json.loads(z.read('manifest.json'))
    names=[n for n in z.namelist() if not n.endswith('/')]
    js=sorted(((z.getinfo(n).file_size,n) for n in names if n.endswith('.js')),reverse=True)
    print('package    ',m.get('package')); print('name       ',m.get('name'))
    print('version    ',m.get('versionName'),'(code',str(m.get('versionCode'))+')')
    print('minPlatform',m.get('minPlatformVersion'),' minAPI',m.get('minAPILevel'),' simulation',m.get('simulationVersion'))
    print('features   ',', '.join(f['name'] for f in m.get('features',[])))
    print('files      ',len(names),' size',os.path.getsize(path),'bytes; JS total',sum(s for s,_ in js))
    print('largest JS ',js[:3])
    if js and js[0][0]>200*1024: print('УВАГА: JS-файл понад 200 КБ — на Band 10 такий пакет перезавантажував браслет; стисніть код (--minify)')
    d=open(path,'rb').read(); print('signature  ','є' if b'RPK Sig Block 42' in d else 'немає')

def minify(code):
    t=os.path.join('node_modules','.bin','terser')
    cmd=[t] if os.path.exists(t) else ['npx','--yes','terser']
    r=subprocess.run(cmd+['--module','--compress','--mangle'],input=code,capture_output=True)
    if r.returncode: raise SystemExit('terser: '+r.stderr.decode()[:300])
    return r.stdout

def main():
    a=argparse.ArgumentParser(); s=a.add_subparsers(dest='cmd',required=True)
    for c in ('info','verify'): s.add_parser(c).add_argument('rpk')
    g=s.add_parser('sign'); g.add_argument('rpk'); g.add_argument('out'); g.add_argument('--key',required=True); g.add_argument('--cert',required=True)
    g.add_argument('--min-api',type=int); g.add_argument('--min-platform',type=int); g.add_argument('--minify',action='store_true'); g.add_argument('--drop',action='append',default=[])
    o=a.parse_args()
    if o.cmd=='info': info(o.rpk)
    elif o.cmd=='verify': print(verify(o.rpk))
    else:
        def edit(files):
            for f in ('manifest.json','manifest-watch.json'):
                if f in files and (o.min_api or o.min_platform):
                    m=json.loads(files[f])
                    if o.min_api: m['minAPILevel']=o.min_api
                    if o.min_platform: m['minPlatformVersion']=o.min_platform; m.setdefault('simulationVersion','default')
                    files[f]=json.dumps(m,ensure_ascii=False,indent=2).encode()
            for n in list(files):
                if any(n.startswith(p) for p in o.drop): del files[n]
            if o.minify:
                for n in [n for n in files if n.endswith('.js')]: files[n]=minify(files[n])
        build(o.rpk,o.out,o.key,o.cert,edit); print(verify(o.out))

if __name__=='__main__': main()
