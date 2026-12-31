-- Прев'ю Lua-циферблата: виконує код циферблата із замінниками lvgl і dataman та повертає список того, що намалювати.
-- IN (від застосунку): main — головний файл, "f:шлях" — вміст файлів (від картинок перші 24 байти), "v:джерело" — пробні значення,
-- index — номер вибраного кольору, lang — мова застосунку («uk», «pt-BR»). Відповідь: "NEED джерела" (бракує значень, запустити ще раз), "EMPTY" (нічого, крім
-- суцільного фону) або рядки списку:
--   B x y w h радіус колір непрозорість рамка колір_рамки непрозорість_рамки
--   I x y непрозорість кут*10 масштаб*256 вісь_x вісь_y колір сила_кольору шлях
--   T x y w розмір товщина колір непрозорість вирівнювання текст(%XX)
--   C x y w h радіус … E   — усе між ними обрізано
-- Чого замінник не вміє намалювати — помилка: тоді застосунок бере готову картинку з файла.
local IN = IN
local W, H = tonumber(IN.w), tonumber(IN.h)
local need, wanted = {}, {}
local function value(n)
    local v = IN["v:" .. n]
    if v then return tonumber(v) end
    if not wanted[n] then wanted[n] = true; need[#need + 1] = n end
    return 0
end
local floor, max, min = math.floor, math.max, math.min
local function int(v) return floor((tonumber(v) or 0) + 0.5) end

-- ------------------------------------------------------------------ файли
local function norm(p)
    p = tostring(p):gsub("^%a:", ""):gsub("\\", "/"):gsub("^/+", ""):gsub("^%./", "")
    return p
end
local function file(p) return IN["f:" .. norm(p)] end
local function reader(s)
    local at = 1
    local f = {}
    local function one(k)
        if type(k) == "string" then k = k:gsub("^%*", ""):sub(1, 1) end
        if k == "a" then local r = s:sub(at); at = #s + 1; return r end
        if at > #s then return nil end
        if type(k) == "number" then local r = s:sub(at, at + k - 1); at = at + #r; return r end
        local e = s:find("\n", at, true)
        local r = s:sub(at, e and (k == "L" and e or e - 1) or #s); at = (e or #s) + 1
        if k == "n" then return tonumber(r) end
        return r
    end
    function f:read(...)
        local a = { ... }
        if #a == 0 then a[1] = "l" end
        local r = {}
        for i = 1, #a do r[i] = one(a[i]) end
        return table.unpack(r, 1, #a)
    end
    function f:lines(k) return function() return one(k or "l") end end
    function f:seek(w, o) at = (w == "set" and 1 or w == "end" and #s + 1 or at) + (o or 0); return at - 1 end
    function f:close() return true end
    return f
end
-- База налаштувань браслета (UnQLite, сторінки по 4096 байтів), у ній лише мова: persist.locale = "uk_UA"
local REGION = { uk = "UA", en = "US", ja = "JP", zh = "CN", pt = "BR", ko = "KR", vi = "VN", cs = "CZ", ar = "EG" }
local function settings()
    local c = (IN.lang or ""):match("^%a%a") or "en"
    local key, tag = "persist.locale\0", c .. "_" .. (REGION[c] or c:upper()) .. "\0"
    local function page(s) return s .. ("\0"):rep(4096 - #s) end
    return page("unqlite" .. ("\0"):rep(12) .. string.pack(">I4", 4096))
        .. page(string.pack(">I2I8I2", 12, 0, 0) .. string.pack(">I4I4I8I2I8", 0, #key, #tag, 0, 0) .. key .. tag)
end
io = {
    open = function(p, m)
        if m and m:find("[wa+]") then return nil, "read only" end
        if tostring(p):match("/market/[^/]*/config%.json$") then
            return reader('{\n\t"theme_id":\t"1",\n\t"color_group_index":\t"' .. (IN.index or "0") .. '"\n}')
        end
        if tostring(p) == "/data/persist.db" then return reader(settings()) end
        local s = file(p)
        if not s then return nil, tostring(p) .. ": No such file or directory" end
        return reader(s)
    end,
    close = function() return true end,
    write = function() end,
}
function print() end
debug = { getinfo = function() return { source = "@/" .. IN.main, short_src = "/" .. IN.main, currentline = 0 } end, traceback = function(m) return m end }


-- ------------------------------------------------------------------ час: той самий, що й у пробних даних
local function days(y, m, d)
    y = m <= 2 and y - 1 or y
    local era = y // 400
    local yoe = y - era * 400
    local doy = (153 * ((m + 9) % 12) + 2) // 5 + d - 1
    return era * 146097 + yoe * 365 + yoe // 4 - yoe // 100 + doy - 719468
end
local function stamp(t)
    return days(int(t.year), int(t.month), int(t.day)) * 86400 + int(t.hour or 12) * 3600 + int(t.min or 0) * 60 + int(t.sec or 0)
end
local NOW = { year = value("dateYear"), month = value("dateMonth"), day = value("dateDay"),
    hour = value("timeHour24H"), min = value("timeMinute"), sec = value("timeSecond") }
if NOW.month < 1 then NOW.year, NOW.month, NOW.day = 2026, 5, 30 end
local epoch = stamp(NOW)
local function split(t)
    local z, s = t // 86400, t % 86400
    local a = z + 719468
    local era = a // 146097
    local doe = a - era * 146097
    local yoe = (doe - doe // 1460 + doe // 36524 - doe // 146096) // 365
    local doy = doe - (365 * yoe + yoe // 4 - yoe // 100)
    local mp = (5 * doy + 2) // 153
    local m = mp < 10 and mp + 3 or mp - 9
    local y = yoe + era * 400 + (m <= 2 and 1 or 0)
    return { year = y, month = m, day = doy - (153 * mp + 2) // 5 + 1, hour = s // 3600, min = s % 3600 // 60, sec = s % 60,
        wday = (z + 4) % 7 + 1, yday = z - days(y, 1, 1) + 1, isdst = false }
end
local DAY = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" }
local MONTH = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" }
os = {
    time = function(t) return t and stamp(t) or epoch end,
    clock = function() return 0 end,
    execute = function() end,
    difftime = function(a, b) return a - (b or 0) end,
    getenv = function() end,
    date = function(f, t)
        f = (f or "%Y-%m-%d %H:%M:%S"):gsub("^!", "")
        local d = split(floor(t or epoch))
        if f:sub(1, 2) == "*t" then return d end
        local two = function(v) return string.format("%02d", v) end
        local map
        map = { Y = tostring(d.year), y = two(d.year % 100), m = two(d.month), d = two(d.day), H = two(d.hour), M = two(d.min), S = two(d.sec),
            I = two((d.hour + 11) % 12 + 1), p = d.hour < 12 and "AM" or "PM", w = tostring(d.wday - 1), j = string.format("%03d", d.yday),
            a = DAY[d.wday]:sub(1, 3), A = DAY[d.wday], b = MONTH[d.month]:sub(1, 3), B = MONTH[d.month], ["%"] = "%" }
        map.X = map.H .. ":" .. map.M .. ":" .. map.S; map.T = map.X; map.x = map.m .. "/" .. map.d .. "/" .. map.y; map.F = map.Y .. "-" .. map.m .. "-" .. map.d
        return (f:gsub("%%(.)", map))
    end,
}

-- ------------------------------------------------------------------ lvgl
local CONTENT, PERCENT = 1 << 20, 1 << 21
local function names(prefix)                        -- константи: кожна назва — окремий рядок
    return setmetatable({}, { __index = function(t, k) local v = prefix .. tostring(k); rawset(t, k, v); return v end })
end
local Obj = {}
local function png(src)
    local s = file(src)
    if not s then return 0, 0 end
    if s:sub(1, 4) ~= "\x89PNG" or #s < 24 then error("картинка не PNG: " .. tostring(src), 0) end
    local w, h = string.unpack(">I4I4", s, 17)
    return w, h
end
local ALIAS = { img_recolor = "image_recolor", img_recolor_opa = "image_recolor_opa", img_opa = "image_opa", rotation = "angle", scale = "zoom", width = "w", height = "h" }
local function apply(o, t)
    for k, v in pairs(t) do
        k = ALIAS[k] or k
        if k == "flags" then if type(v) == "table" then for _, f in ipairs(v) do o.flag[f] = true end end
        elseif k == "size" and type(v) == "table" then o.p.w, o.p.h = v[1] or v.w, v[2] or v.h
        elseif k == "bg_img_src" or k == "bg_image_src" or k == "bg_grad" or k == "bg_grad_dir" or k == "transform_angle" or k == "flex" or k == "flex_flow" or k == "layout" or k == "line_color" or k == "arc_color" then
            error("не підтримується: " .. k, 0)
        else o.p[k] = v end
    end
end
local root = nil
local function create(kind, parent, t)
    local o = setmetatable({ kind = kind, p = {}, flag = {}, kids = {}, parent = parent or root or false }, Obj)
    if o.parent then table.insert(o.parent.kids, o) end
    if type(t) == "table" then apply(o, t) end
    return o
end
local timers, anims = {}, {}
local M = {}                                        -- методи об'єктів
function M:set(t) apply(self, t); return self end
function M:set_style(t) apply(self, t); return self end
M.add_style = function(self, s) if type(s) == "table" and s.style then apply(self, s.style) end; return self end
function M:set_src(s) self.p.src = s end
function M:set_text(s) self.p.text = s end
function M:set_pos(x, y) self.p.x, self.p.y = x, y end
function M:set_size(w, h) self.p.w, self.p.h = w, h end
function M:align_to(t) error("не підтримується: align_to", 0) end
function M:add_flag(f) self.flag[f] = true end
function M:clear_flag(f) self.flag[f] = nil end
function M:has_flag(f) return self.flag[f] or false end
function M:get_parent() return self.parent end
function M:get_child(i) return self.kids[(i or 0) + 1] end
function M:get_child_cnt() return #self.kids end
function M:get_img_size(src) return png(src or self.p.src) end
function M:clean() self.kids = {} end
local function remove(o)
    local l = o.parent and o.parent.kids or {}
    for i = 1, #l do if l[i] == o then table.remove(l, i); break end end
end
function M:delete() remove(self) end
function M:move_foreground() local p = self.parent; remove(self); table.insert(p.kids, self) end
function M:move_background() local p = self.parent; remove(self); table.insert(p.kids, 1, self) end
M.move_to_front, M.move_to_back = M.move_foreground, M.move_background
function M:Object(t) return create("obj", self, t) end
function M:Image(t) return create("img", self, t) end
function M:Label(t) return create("label", self, t) end
local function anim(o, t)
    local a = { t = t, on = false }
    local function to(v) if t.exec_cb then t.exec_cb(o, v) end end
    function a:start() self.on = true; self.at = (t.delay or 0) + (t.duration or t.time or 0); to(t.start_value or 0); return self end
    function a:stop() self.on = false end
    function a:delete() self.on = false end
    function a:set(n) for k, v in pairs(n) do t[k] = v end; if n.run then self:start() end end
    function a:run(ms)                               -- для прев'ю важливий лише кінець руху
        self.at = self.at - ms
        if self.at <= 0 then self.on = false; to(t.end_value or 0); if t.done_cb then t.done_cb(self, o) end end
    end
    anims[#anims + 1] = a
    if t.run then a:start() end
    return a
end
function M:Anim(t) return anim(self, t) end
local WIDGET = { Arc = 1, Line = 1, Canvas = 1, Pointer = 1, AnalogTime = 1, Led = 1, Bar = 1, Slider = 1, Meter = 1, Chart = 1, Textarea = 1, Keyboard = 1,
    Checkbox = 1, Calendar = 1, Roller = 1, Dropdown = 1, List = 1, Switch = 1, Spinner = 1, Table = 1, Span = 1, QRCode = 1, Lottie = 1, Gif = 1, Animimg = 1, Btn = 1, Button = 1 }
Obj.__index = function(_, k)
    local m = M[k]
    if m then return m end
    if WIDGET[k] then error("не підтримується: " .. k, 0) end
    return function() end                             -- події, прокручування тощо: на вигляд не впливають
end
root = create("obj", nil, { x = 0, y = 0, w = W, h = H })

local lvgl = { FLAG = names("FLAG_"), EVENT = names("EVENT_"), ALIGN = names(""), STATE = names("STATE_"), PART = names("PART_"), DIR = names("DIR_"),
    TEXT_ALIGN = names(""), LABEL = names("LABEL_"), BUILTIN_FONT = names("FONT_"), SIZE_CONTENT = CONTENT }
function lvgl.HOR_RES() return W end
function lvgl.VER_RES() return H end
function lvgl.OPA(v) return max(0, min(255, int(v * 255 / 100))) end
function lvgl.PCT(v) return PERCENT + int(v) end
function lvgl.Font(family, size, weight)
    if type(family) == "table" then family, size, weight = family.family or family.name, family.size, family.weight end
    return { size = size or 20, weight = weight or "normal" }
end
function lvgl.Style(t) return { style = t or {}, set = function(s, n) for k, v in pairs(n) do s.style[k] = v end end } end
function lvgl.Object(p, t) return create("obj", p, t) end
function lvgl.Image(p, t) return create("img", p, t) end
function lvgl.Label(p, t) return create("label", p, t) end
function lvgl.Anim(p, t) return anim(p, t) end
function lvgl.Timer(t)
    local o = { on = not t.paused, period = t.period or 1000, cb = t.cb, acc = 0, left = t.repeat_count }
    function o:pause() self.on = false end
    function o:resume() self.on = true end
    function o:delete() self.on = false; self.dead = true end
    function o:ready() self.acc = self.period end
    function o:set(n) for k, v in pairs(n) do if k == "repeat_count" then self.left = v elseif k == "period" or k == "cb" then self[k] = v end end end
    timers[#timers + 1] = o
    return o
end
lvgl.disp = setmetatable({ get_default = function() return setmetatable({ get_res = function() return W, H end, get_layer_top = function() return root end }, { __index = function() return function() end end }) end,
    get_scr_act = function() return root end, get_scr_prev = function() return root end }, { __index = function() return function() end end })
lvgl.fs = { open_file = function(p, m) return io.open(p, m) end }
setmetatable(lvgl, { __index = function(_, k)
    if WIDGET[k] then error("не підтримується: " .. tostring(k), 0) end
    return tostring(k):match("^%u[%u_]*$") and names("") or function() end
end })

-- ------------------------------------------------------------------ dataman: джерела віддають значення × 256
local subs = {}
local dataman = setmetatable({
    subscribe = function(n, o, cb) local s = { n = n, o = o, cb = cb }; subs[#subs + 1] = s; value(n); return s end,
}, { __index = function() return function() end end })

local quiet = function() return setmetatable({}, { __index = function() return function() end end }) end
local loaded = { lvgl = lvgl, dataman = dataman, topic = quiet(), activity = quiet(), animengine = quiet(), vibrator = quiet(), navigator = quiet(),
    math = math, string = string, table = table, os = os, io = io, utf8 = utf8, coroutine = coroutine }
local function chunk(p)
    local s = file(p)
    if not s then error("немає файла " .. tostring(p), 0) end
    local f, e = load(s, "=" .. tostring(p), "t")
    if not f then error(e, 0) end
    return f
end
BANDFACE = { preview = true }        -- за цим код циферблата відрізняє превʼю застосунку від меню браслета
SCRIPT_PATH = "/" .. (IN.main:match("^(.*/)") or "")
function dofile(p) return chunk(p)() end
function loadfile(p) return chunk(p) end
package = { loaded = loaded, preload = {}, path = "" }
function require(n)
    if loaded[n] == nil then
        if package.preload[n] then loaded[n] = package.preload[n](n) or true
        else
            local p = n:gsub("%.", "/") .. ".lua"
            loaded[n] = chunk(file(SCRIPT_PATH .. p) and SCRIPT_PATH .. p or p)(n) or true
        end
    end
    return loaded[n]
end

-- ------------------------------------------------------------------ виконання: 2,6 с, час стоїть (як на зразку в меню браслета)
chunk(IN.main)()
local seen = 0
local function send()
    while seen < #subs do
        seen = seen + 1
        local s = subs[seen]
        if s.cb then s.cb(s.o, value(s.n) * 256) end
    end
end
send()
local STEP = 5
for _ = 1, 2600 // STEP do
    for i = 1, #timers do
        local t = timers[i]
        if t.on and not t.dead then
            t.acc = t.acc + STEP
            if t.acc >= t.period then
                t.acc = 0
                if t.left and t.left > 0 then t.left = t.left - 1; if t.left == 0 then t.on = false end end
                if t.cb then t.cb(t) end
            end
        end
    end
    for i = 1, #anims do if anims[i].on then anims[i]:run(STEP) end end
    send()
end
if #need > 0 then return "NEED " .. table.concat(need, " ") end

-- ------------------------------------------------------------------ список для малювання
local out = {}
local function add(...) out[#out + 1] = table.concat({ ... }, " ") end
local function color(v)
    if type(v) == "string" then return tonumber((v:gsub("^#", "")), 16) or 0 end
    return int(v) & 0xFFFFFF
end
local function opa(v, d) if v == nil then return d end; if type(v) == "string" then return tonumber(v:match("%d+")) or 255 end; return max(0, min(255, int(v))) end
local function length(v, all, own)
    if v == nil or v == CONTENT then return own end
    v = int(v)
    if v > PERCENT - 10000 then return all * (v - PERCENT) // 100 end
    return v
end
local AT = { DEFAULT = { 0, 0 }, TOP_LEFT = { 0, 0 }, TOP_MID = { 1, 0 }, TOP_RIGHT = { 2, 0 }, LEFT_MID = { 0, 1 }, CENTER = { 1, 1 }, RIGHT_MID = { 2, 1 },
    BOTTOM_LEFT = { 0, 2 }, BOTTOM_MID = { 1, 2 }, BOTTOM_RIGHT = { 2, 2 } }
local function draw(o, px, py, pw, ph, alpha)
    if o.flag.FLAG_HIDDEN then return end
    local p = o.p
    local iw, ih = 0, 0
    if o.kind == "img" and p.src then iw, ih = png(p.src) end
    local w, h = length(p.w, pw, iw), length(p.h, ph, ih)
    if o.kind == "obj" then w, h = length(p.w, pw, 100), length(p.h, ph, 50) end
    local x, y = length(p.x, pw, 0), length(p.y, ph, 0)
    local a = p.align
    if type(a) == "table" then x, y, a = int(a.x_ofs) + x, int(a.y_ofs) + y, a.type end
    if a then
        local d = AT[a]
        if not d or o.kind == "label" and (p.w == nil and d[1] > 0 or p.h == nil and d[2] > 0) then
            if not d then error("не підтримується: align " .. tostring(a), 0) end
        else x, y = x + (pw - w) * d[1] // 2, y + (ph - h) * d[2] // 2 end
    end
    local tx, ty = px + x, py + y
    alpha = alpha * opa(p.opa, 255) // 255
    if alpha <= 0 then return end
    local function k(v) return v * alpha // 255 end
    local bw = int(p.border_width)
    local r = max(0, min(int(p.radius), min(w, h) // 2))
    local bg, bo = k(opa(p.bg_opa, p.bg_color and 255 or 0)), bw > 0 and k(opa(p.border_opa, 255)) or 0
    if bg > 0 or bo > 0 then add("B", tx, ty, w, h, r, color(p.bg_color), bg, bw, color(p.border_color), bo) end
    if o.kind == "img" and iw > 0 then
        local z = p.zoom == nil and 256 or int(p.zoom)
        local c = type(p.pivot) == "table" and p.pivot or {}
        add("I", tx, ty, k(opa(p.image_opa, 255)), int(p.angle), z, int(c.x or c[1] or iw // 2), int(c.y or c[2] or ih // 2),
            color(p.image_recolor), opa(p.image_recolor_opa, 0), norm(p.src))
    elseif o.kind == "label" and p.text ~= nil and tostring(p.text) ~= "" then
        local f = type(p.text_font) == "table" and p.text_font or { size = 20, weight = "normal" }
        local s = tostring(p.text):gsub("[%c%% ]", function(c) return string.format("%%%02X", c:byte()) end)
        local d = a and AT[a] or { 0, 0 }
        -- розмір напису знає лише застосунок: x, y — точка прив'язки, вирівнювання по обох осях (0 початок, 1 середина, 2 кінець)
        local fx = p.w and ({ LEFT = 0, CENTER = 1, RIGHT = 2 })[p.text_align] or p.w and 0 or d[1]
        local lx = p.w and tx + w * fx // 2 or px + (pw * d[1] // 2) + x
        local ly = p.h and ty or py + (ph * d[2] // 2) + y
        add("T", lx, ly, p.w and w or 0, int(f.size), tostring(f.weight):gsub("%s", ""), color(p.text_color), k(opa(p.text_opa, 255)), fx, p.h and 0 or d[2], s)
    end
    if #o.kids > 0 then
        local e = int(p.pad_all) + bw
        local l, t = int(p.pad_left or p.pad_hor) + e, int(p.pad_top or p.pad_ver) + e
        local rr, bb = int(p.pad_right or p.pad_hor) + e, int(p.pad_bottom or p.pad_ver) + e
        add("C", tx, ty, w, h, p.clip_corner and r or 0)
        for _, c in ipairs(o.kids) do draw(c, tx + l, ty + t, w - l - rr, h - t - bb, alpha) end
        add("E")
    end
end
draw(root, 0, 0, W, H, 255)
for _, l in ipairs(out) do
    local k = l:sub(1, 1)
    if k == "I" or k == "T" or k == "B" and l:find("B 0 0 " .. W .. " " .. H .. " ", 1, true) ~= 1 then return table.concat(out, "\n") end
end
return "EMPTY"
