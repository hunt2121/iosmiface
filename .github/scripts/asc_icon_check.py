# Діагностика: яку збірку прив'язано до версії App Store і яку іконку Apple зберегла для збірок.
import os, time, io, subprocess, jwt, requests
from PIL import Image, ImageChops, ImageStat

API = "https://api.appstoreconnect.apple.com/v1"
now = int(time.time())
tok = jwt.encode({"iss": os.environ["ASC_ISSUER_ID"], "iat": now, "exp": now + 1200, "aud": "appstoreconnect-v1"},
                 os.environ["ASC_KEY_P8"], algorithm="ES256", headers={"kid": os.environ["ASC_KEY_ID"], "typ": "JWT"})
H = {"Authorization": f"Bearer {tok}"}
g = lambda p: requests.get(API + p, headers=H, timeout=60).json()

app_id = g(f"/apps?filter[bundleId]={os.environ['BUNDLE_ID']}")["data"][0]["id"]
for v in g(f"/apps/{app_id}/appStoreVersions?filter[platform]=IOS&limit=10")["data"]:
    b = g(f"/appStoreVersions/{v['id']}/build").get("data")
    print("версія", v["attributes"]["versionString"], v["attributes"]["appStoreState"], "збірка:", b and b["attributes"]["version"])

def blob(sha):
    return Image.open(io.BytesIO(subprocess.check_output(["git", "show", f"{sha}:Sources/Assets.xcassets/AppIcon.appiconset/icon-light.png"]))).convert("RGB").resize((128, 128))
new, old = blob("53aea6d"), blob("53aea6d~1")
d = lambda a, b: sum(ImageStat.Stat(ImageChops.difference(a, b)).mean)
for b in g(f"/builds?filter[app]={app_id}&sort=-uploadedDate&limit=4")["data"]:
    a = b["attributes"]; tok_ = a.get("iconAssetToken") or {}
    url = (tok_.get("templateUrl") or "").replace("{w}", "256").replace("{h}", "256").replace("{f}", "png")
    msg = ""
    if url:
        r = requests.get(url, timeout=60)
        if r.ok:
            im = Image.open(io.BytesIO(r.content)).convert("RGB").resize((128, 128))
            msg = f"різниця з новою {d(im,new):.1f}, зі старою {d(im,old):.1f}"
        else:
            msg = f"іконка {r.status_code}"
    print("збірка", a["version"], a["uploadedDate"], a["processingState"], msg)

# Переприв'язка (REBIND=1): відв'язати збірку від чернетки версії й прив'язати найновішу оброблену знову
if os.environ.get("REBIND") == "1":
    HJ = dict(H, **{"Content-Type": "application/json"})
    ver = next(v for v in g(f"/apps/{app_id}/appStoreVersions?filter[platform]=IOS&limit=10")["data"]
               if v["attributes"]["appStoreState"] == "PREPARE_FOR_SUBMISSION")
    b = g(f"/builds?filter[app]={app_id}&filter[processingState]=VALID&sort=-uploadedDate&limit=1")["data"][0]
    r = requests.patch(f"{API}/appStoreVersions/{ver['id']}/relationships/build", headers=HJ, json={"data": None}, timeout=60)
    print("відв'язано:", r.status_code)
    time.sleep(10)
    for _ in range(3):
        r = requests.patch(f"{API}/appStoreVersions/{ver['id']}/relationships/build", headers=HJ,
                           json={"data": {"type": "builds", "id": b["id"]}}, timeout=60)
        print("прив'язано знову збірку", b["attributes"]["version"], ":", r.status_code)
        if r.status_code < 400:
            break
        time.sleep(20)
