# Публічне тестування TestFlight через App Store Connect API:
# інформація для тестування, контакти для перевірки Apple, зовнішня група з публічним посиланням,
# вказана збірка (TARGET_BUILD) — в групу й на перевірку (Beta App Review). Повторний запуск безпечний.
# Персональні дані (контакти) — лише з секретів і в журнал не виводяться.
import os, sys, time, jwt, requests

API = "https://api.appstoreconnect.apple.com/v1"
PRIVACY = "https://bandface-store.bfapp.workers.dev/privacy"
GROUP = "Public"

DESCRIPTION = (
    "BandFace — watch faces for Xiaomi Smart Band 10 and 11: a store of ready-made faces, "
    "an editor to create your own, and installation on the band over Bluetooth.")
WHAT_TO_TEST = """New in the last two weeks

• Previews on the band: see a watch face on the band screen before you install it. Turn on “Show previews” in the Home menu. A small BandFace app will be added to the band.
• Apps: install .rpk apps on the band, see what is installed and delete what you don't need.
• Faster work with the band: install, select and delete watch faces without reconnecting every time.
• Smart Band 11 support: the store shows watch faces for your model, and the editor saves files for Band 10 and Band 11.
• “Changes by itself” (BETA): elements change with the time, the weather or your own rules. “Sunrise and sunset” is ready to use. Turn on “Test features (BETA)” in settings.
• Colors: each style has its own list of colors.
• Weather: pick conditions from a list, new icons and your own images.
• Editor: change elements inside widgets, rotate numbers.

What to check

1. Turn on previews and browse watch faces in the store, on Home and in the editor preview.
2. Install a watch face, select another one, delete one you don't need.
3. Install an .rpk app and delete it.
4. Open your own watch face in the editor, change colors and weather, and install it on the band.

If something is wrong, tell us your band model and attach a screenshot."""
# українською — для української мови в TestFlight
DESCRIPTION_UK = (
    "BandFace — циферблати для Xiaomi Smart Band 10 і 11: магазин готових циферблатів, "
    "редактор для створення власних і встановлення на браслет через Bluetooth.")
WHAT_TO_TEST_UK = """Нове за останні два тижні

• Превʼю на браслеті: перегляньте циферблат на екрані браслета до встановлення. Вмикається в меню на Головній: «Показувати превʼю». На браслет додасться маленький застосунок BandFace.
• Застосунки: встановлюйте на браслет застосунки .rpk, переглядайте встановлені й видаляйте зайві.
• Швидша робота з браслетом: встановлення, вибір і видалення циферблатів без повторного підключення щоразу.
• Підтримка Smart Band 11: магазин показує циферблати для вашої моделі, а редактор зберігає файли для Band 10 і Band 11.
• «Змінюється сам» (BETA): елементи змінюються за часом, погодою чи вашими правилами. Є готовий «Схід і захід». Увімкніть «Тестові функції (BETA)» в налаштуваннях.
• Кольори: у кожного стилю свій список кольорів.
• Погода: вибір станів зі списку, нові значки й свої картинки.
• Редактор: зміна елементів усередині віджетів, поворот чисел.

Що перевірити

1. Увімкніть превʼю й погортайте циферблати в магазині, на Головній і в перегляді редактора.
2. Встановіть циферблат, виберіть інший, видаліть зайвий.
3. Встановіть застосунок .rpk і видаліть його.
4. Відкрийте свій циферблат у редакторі, змініть кольори й погоду та встановіть на браслет.

Якщо щось не так, напишіть модель браслета й додайте знімок екрана."""
# російською — для російської мови
DESCRIPTION_RU = (
    "BandFace — циферблаты для Xiaomi Smart Band 10 и 11: магазин готовых циферблатов, "
    "редактор для создания своих и установка на браслет по Bluetooth.")
WHAT_TO_TEST_RU = """Новое за последние две недели

• Превью на браслете: посмотрите циферблат на экране браслета до установки. Включается в меню на Главной: «Показывать превью». На браслет добавится маленькое приложение BandFace.
• Приложения: устанавливайте на браслет приложения .rpk, просматривайте установленные и удаляйте лишние.
• Быстрая работа с браслетом: установка, выбор и удаление циферблатов без повторного подключения каждый раз.
• Поддержка Smart Band 11: магазин показывает циферблаты для вашей модели, а редактор сохраняет файлы для Band 10 и Band 11.
• «Меняется сам» (BETA): элементы меняются по времени, погоде или вашим правилам. Есть готовый «Восход и закат». Включите «Тестовые функции (BETA)» в настройках.
• Цвета: у каждого стиля свой список цветов.
• Погода: выбор состояний из списка, новые значки и свои картинки.
• Редактор: изменение элементов внутри виджетов, поворот чисел.

Что проверить

1. Включите превью и полистайте циферблаты в магазине, на Главной и в просмотре редактора.
2. Установите циферблат, выберите другой, удалите лишний.
3. Установите приложение .rpk и удалите его.
4. Откройте свой циферблат в редакторе, измените цвета и погоду и установите на браслет.

Если что-то не так, напишите модель браслета и приложите снимок экрана."""
LOCALES = ["en-US", "uk", "ru"]   # англійська — основна, українська й російська — окремо
TEXT = {"uk": (DESCRIPTION_UK, WHAT_TO_TEST_UK), "ru": (DESCRIPTION_RU, WHAT_TO_TEST_RU)}

REVIEW_NOTES = """BandFace installs watch faces on Xiaomi Smart Band 10/11 over Bluetooth Low Energy.

Without a band you can test:
- Store tab: browse watch faces, previews with styles and colors.
- Editor tab: open a sample face, change styles, colors, widgets, layers; take a screenshot / screenshot set.

Installing on a band requires a paired Xiaomi Smart Band and its authentication key (the user's own device key).
No account or sign-in is needed. The app collects no personal data."""


def token():
    now = int(time.time())
    return jwt.encode({"iss": os.environ["ASC_ISSUER_ID"], "iat": now, "exp": now + 1200, "aud": "appstoreconnect-v1"},
                      os.environ["ASC_KEY_P8"], algorithm="ES256", headers={"kid": os.environ["ASC_KEY_ID"], "typ": "JWT"})


H = {"Authorization": f"Bearer {token()}", "Content-Type": "application/json"}


def call(method, path, ok=(), **kw):
    r = requests.request(method, API + path, headers=H, timeout=60, **kw)
    if r.status_code in ok:
        return None
    if r.status_code >= 400:
        errs = [e.get("detail") or e.get("title") for e in r.json().get("errors", [])] if r.content else []
        raise SystemExit(f"{method} {path.split('?')[0]} → {r.status_code}: {'; '.join(map(str, errs))}")
    return r.json() if r.content else {}


env = os.environ
contact = {k: env.get(v, "").strip() for k, v in
           [("first", "TF_CONTACT_FIRST_NAME"), ("last", "TF_CONTACT_LAST_NAME"), ("phone", "TF_CONTACT_PHONE"), ("email", "TF_CONTACT_EMAIL")]}
missing = [k for k, v in contact.items() if not v]
if missing:
    sys.exit("Не задано секрети контактів: " + ", ".join(missing))

app = call("GET", f"/apps?filter[bundleId]={env['BUNDLE_ID']}")["data"][0]
app_id, primary = app["id"], app["attributes"].get("primaryLocale") or "en-US"
print("Застосунок знайдено")

# 1. Інформація для тестування (основна мова й англійська)
locs = {l["attributes"]["locale"]: l["id"] for l in call("GET", f"/apps/{app_id}/betaAppLocalizations")["data"]}
for loc in dict.fromkeys([primary] + LOCALES):
    attrs = {"description": TEXT.get(loc, (DESCRIPTION,))[0], "feedbackEmail": contact["email"], "privacyPolicyUrl": PRIVACY}
    if loc in locs:
        call("PATCH", f"/betaAppLocalizations/{locs[loc]}", json={"data": {"type": "betaAppLocalizations", "id": locs[loc], "attributes": attrs}})
    else:
        call("POST", "/betaAppLocalizations", json={"data": {"type": "betaAppLocalizations", "attributes": {**attrs, "locale": loc},
             "relationships": {"app": {"data": {"type": "apps", "id": app_id}}}}})
print("Інформацію для тестування заповнено")

# 2. Контакти й примітки для перевірки Apple
det = call("GET", f"/apps/{app_id}/betaAppReviewDetail")["data"]
call("PATCH", f"/betaAppReviewDetails/{det['id']}", json={"data": {"type": "betaAppReviewDetails", "id": det["id"], "attributes": {
    "contactFirstName": contact["first"], "contactLastName": contact["last"], "contactPhone": contact["phone"],
    "contactEmail": contact["email"], "demoAccountRequired": False, "notes": REVIEW_NOTES}}})
print("Дані для перевірки заповнено")

# 3. Зовнішня група з публічним посиланням
groups = call("GET", f"/apps/{app_id}/betaGroups?limit=200")["data"]
group = next((g for g in groups if not g["attributes"].get("isInternalGroup") and g["attributes"]["name"] == GROUP), None)
if not group:
    group = call("POST", "/betaGroups", json={"data": {"type": "betaGroups",
        "attributes": {"name": GROUP, "publicLinkEnabled": True, "publicLinkLimitEnabled": False, "feedbackEnabled": True},
        "relationships": {"app": {"data": {"type": "apps", "id": app_id}}}}})["data"]
    print(f"Створено зовнішню групу «{GROUP}»")
elif not group["attributes"].get("publicLinkEnabled"):
    call("PATCH", f"/betaGroups/{group['id']}", json={"data": {"type": "betaGroups", "id": group["id"],
         "attributes": {"publicLinkEnabled": True, "publicLinkLimitEnabled": False}}})
gid = group["id"]

# 4. Саме та збірка, яку вказано (TARGET_BUILD): ніколи не «найновіша оброблена» — інакше, поки нова ще обробляється
#    або не з'явилась у списку, у публічну бету потрапила б попередня. Чекаємо появи й обробки до ~40 хв.
target = env.get("TARGET_BUILD", "").strip()
if not target.isdigit():
    sys.exit("Не задано номер збірки (TARGET_BUILD): публічна бета бере лише ту збірку, яку вказано")
builds = []
for attempt in range(41):
    found = call("GET", f"/builds?filter[app]={app_id}&filter[version]={target}&limit=10")["data"]
    builds = [x for x in found if str(x["attributes"].get("version")) == target]
    state = builds[0]["attributes"].get("processingState") if builds else None
    if state == "VALID":
        break
    if state in ("FAILED", "INVALID"):
        sys.exit(f"Збірка {target}: Apple не прийняла її (стан {state})")
    if attempt == 40:
        sys.exit(f"Збірки {target} ще немає або вона обробляється ({state or 'не з’явилась'}) — запустіть пізніше з тим самим номером")
    print(f"Чекаємо збірку {target}: {state or 'ще не з’явилась у App Store Connect'}")
    time.sleep(60)
build = builds[0]
bid, num = build["id"], build["attributes"].get("version")
print(f"Збірка {num} готова")

# що тестувати — для кожної мови інформації (наявні — оновлюються)
have = {l["attributes"]["locale"]: l["id"] for l in call("GET", f"/builds/{bid}/betaBuildLocalizations")["data"]}
for loc in dict.fromkeys([primary] + LOCALES):
    text = TEXT.get(loc, (None, WHAT_TO_TEST))[1]
    if loc in have:
        call("PATCH", f"/betaBuildLocalizations/{have[loc]}", json={"data": {"type": "betaBuildLocalizations", "id": have[loc], "attributes": {"whatsNew": text}}})
    else:
        call("POST", "/betaBuildLocalizations", ok=(409,), json={"data": {"type": "betaBuildLocalizations",
             "attributes": {"locale": loc, "whatsNew": text}, "relationships": {"build": {"data": {"type": "builds", "id": bid}}}}})

call("POST", f"/betaGroups/{gid}/relationships/builds", json={"data": [{"type": "builds", "id": bid}]})
print(f"Збірку {num} додано в групу «{GROUP}»")

# 5. На перевірку (якщо вже подано чи затверджено — пропуск)
state = call("GET", f"/builds/{bid}/buildBetaDetail")["data"]["attributes"].get("externalBuildState")
if state in ("READY_FOR_BETA_TESTING", "IN_BETA_TESTING", "WAITING_FOR_BETA_REVIEW", "IN_BETA_REVIEW", "BETA_APPROVED"):
    print(f"Стан збірки: {state} — повторно не подається")
else:
    call("POST", "/betaAppReviewSubmissions", ok=(409,), json={"data": {"type": "betaAppReviewSubmissions",
         "relationships": {"build": {"data": {"type": "builds", "id": bid}}}}})
    print("Збірку подано на перевірку Apple (Beta App Review)")

link = call("GET", f"/betaGroups/{gid}")["data"]["attributes"].get("publicLink")
print(f"Публічне посилання: {link or 'з’явиться після затвердження збірки'}")
