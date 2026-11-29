# Метадані сторінки App Store з appstore/metadata/<мова>/*.txt (uk, en-US, ru).
# Версія: description, keywords, promotional_text, whats_new, support_url, marketing_url.
# Застосунок: name, subtitle, privacy_url. Відсутній файл — поле не чіпаємо. На перевірку НЕ подає.
import os, sys, time, glob, jwt, requests

API = "https://api.appstoreconnect.apple.com/v1"
VERSION_FIELDS = {"description": "description", "keywords": "keywords", "promotional_text": "promotionalText",
                  "whats_new": "whatsNew", "support_url": "supportUrl", "marketing_url": "marketingUrl"}
INFO_FIELDS = {"name": "name", "subtitle": "subtitle", "privacy_url": "privacyPolicyUrl"}


def token():
    now = int(time.time())
    return jwt.encode({"iss": os.environ["ASC_ISSUER_ID"], "iat": now, "exp": now + 1200, "aud": "appstoreconnect-v1"},
                      os.environ["ASC_KEY_P8"], algorithm="ES256", headers={"kid": os.environ["ASC_KEY_ID"], "typ": "JWT"})


H = {"Authorization": f"Bearer {token()}", "Content-Type": "application/json"}


def call(method, path, **kw):
    r = requests.request(method, API + path, headers=H, timeout=120, **kw)
    if r.status_code >= 400:
        errs = [e.get("detail") or e.get("title") for e in r.json().get("errors", [])] if r.content else []
        raise SystemExit(f"{method} {path.split('?')[0]} → {r.status_code}: {'; '.join(map(str, errs))}")
    return r.json() if r.content else {}


def read(folder, names):
    out = {}
    for name, key in names.items():
        p = os.path.join(folder, name + ".txt")
        if os.path.exists(p):
            v = open(p, encoding="utf-8").read().strip()
            if v:
                out[key] = v
    return out


app_id = call("GET", f"/apps?filter[bundleId]={os.environ['BUNDLE_ID']}")["data"][0]["id"]
EDITABLE = ("PREPARE_FOR_SUBMISSION", "DEVELOPER_REJECTED", "REJECTED", "METADATA_REJECTED")
ver = next((v for v in call("GET", f"/apps/{app_id}/appStoreVersions?filter[platform]=IOS&limit=20")["data"]
            if v["attributes"]["appStoreState"] in EDITABLE), None)
if not ver:
    sys.exit("Немає версії App Store, яку можна редагувати")
info = next((i for i in call("GET", f"/apps/{app_id}/appInfos")["data"]
             if i["attributes"].get("appStoreState") in EDITABLE or i["attributes"].get("state") in EDITABLE), None)

vlocs = {l["attributes"]["locale"]: l["id"] for l in call("GET", f"/appStoreVersions/{ver['id']}/appStoreVersionLocalizations")["data"]}
ilocs = {l["attributes"]["locale"]: l["id"] for l in call("GET", f"/appInfos/{info['id']}/appInfoLocalizations")["data"]} if info else {}

for folder in sorted(glob.glob("appstore/metadata/*")):
    locale = os.path.basename(folder)
    v = read(folder, VERSION_FIELDS)
    if v:
        if locale in vlocs:
            call("PATCH", f"/appStoreVersionLocalizations/{vlocs[locale]}", json={"data": {"type": "appStoreVersionLocalizations", "id": vlocs[locale], "attributes": v}})
        else:
            v["locale"] = locale
            vlocs[locale] = call("POST", "/appStoreVersionLocalizations", json={"data": {"type": "appStoreVersionLocalizations", "attributes": v,
                "relationships": {"appStoreVersion": {"data": {"type": "appStoreVersions", "id": ver["id"]}}}}})["data"]["id"]
        print(f"{locale}: версія — {', '.join(v)}")
    i = read(folder, INFO_FIELDS)
    if i and info:
        if locale in ilocs:
            call("PATCH", f"/appInfoLocalizations/{ilocs[locale]}", json={"data": {"type": "appInfoLocalizations", "id": ilocs[locale], "attributes": i}})
        else:
            i["locale"] = locale
            ilocs[locale] = call("POST", "/appInfoLocalizations", json={"data": {"type": "appInfoLocalizations", "attributes": i,
                "relationships": {"appInfo": {"data": {"type": "appInfos", "id": info["id"]}}}}})["data"]["id"]
        print(f"{locale}: застосунок — {', '.join(i)}")
