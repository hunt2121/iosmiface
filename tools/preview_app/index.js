// Сторінка міні-застосунку «превʼю на браслеті»: картинка з телефона на весь екран.
// Поки вантажиться — кільце точно по центру екрана: на тлі ground.jpg, а якщо картинка вже була — на ній, затемненій.
// Значок і назва (title.png) — лише коли застосунок відкрили на браслеті вручну. Хто відкрив, браслет не каже, тож дивимось,
// чи озвався телефон: після запуску він пише одразу (S або P0 раз на 0,5 с), а мовчить довше за MANUAL мс — відкрили вручну.
// Телефон → браслет (текст):
//   S<n>:<ключ>                    показати збережену картинку (немає — відповідь m<n>)
//   I<n>:<ext>:<байтів>[:<ключ>]   початок картинки; з ключем вона зберігається на наступні рази
//   D<зсув>:<base64>               частина; новий I скасовує незавершену картинку
//   K (раз на 3 с)                 телефон ще на сторінці циферблата; X — закритися; P<n>:… — перевірка розміру
//   H<с>                           лишатися відкритим без зв'язку стільки секунд (Band 11 у Windows: канал між командами закритий)
// Браслет → телефон: hello, c<n> (показано), m<n>, e<n>:<помилка>, p<n>:<отримано>,
//   h<с> (прийнято), d<n>:<байтів>:<мс прийому>:<мс розбору>, w<n>:<мс запису>.
// Екран не гасне, доки застосунок відкритий; телефон мовчить SILENCE мс — застосунок закривається сам.
// Браслет повідомив, що телефон відключився, — за LOST мс, якщо телефон за цей час не озветься.
// Застосунок спільний для iOS і Windows, спосіб роботи задає той, хто надіслав картинку. Кожна картинка (S, I) починає зі звичайного:
//   зі зв'язком (iOS, Band 10 у Windows) — програма нагадує про себе K, замовкла або зв'язок зник — застосунок закривається;
//   без зв'язку (Band 11 у Windows) — після картинки йде H: розрив не закриває застосунок, він чекає наступної картинки або X,
//   але не довше за названі секунди. K вертає звичайний режим.
export default function (g, e2, m3, exp, a5) {
  var req = g.$app_require$ || $app_require$, later = g.setTimeout
  function use(name, fails) {
    try { var m = req('@app-module/' + name); return m && m.__esModule ? m.default : m } catch (x) { fails.push(name); return null }
  }
  var style = [
    [[[0, 'page']], { width: '100%', height: '100%', backgroundColor: '#000000' }],
    [[[0, 'pic']], { width: '100%', height: '100%', objectFit: 'contain' }],
    // 224, а не 212: браслет читає рядки такої картинки кроком 224 (кратно 16), і вужча розсипається на смуги; зайві 12 px — за екраном
    [[[0, 'ground']], { width: '224px', height: '520px', objectFit: 'cover' }],
    [[[0, 'title']], { width: '160px', height: '200px' }],
    [[[0, 'mid']], { width: '100%', height: '100%', flexDirection: 'column', justifyContent: 'center', alignItems: 'center' }],
    [[[0, 'dim']], { backgroundColor: 'rgba(0,0,0,0.45)' }],
    [[[0, 'plate']], { width: '68px', height: '68px', borderRadius: '34px', backgroundColor: 'rgba(0,0,0,0.6)' }],
    [[[0, 'ring']], { width: '68px', height: '68px', color: '#ffffff', layerColor: 'rgba(255,255,255,0.3)', strokeWidth: '5px',
      startAngle: '0deg', totalAngle: '360deg', radius: '22px' }],
    [[[0, 'note']], { fontSize: '26px', color: '#8a8a8e', textAlign: 'center' }]
  ]
  var table = new Uint8Array(128), abc = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
  for (var i = 0; i < 64; i++) table[abc.charCodeAt(i)] = i

  function decode(s, from, out, at) {
    var end = s.length
    while (end > from && s.charCodeAt(end - 1) === 61) end--
    for (var i = from; i < end; i += 4) {
      var v = (table[s.charCodeAt(i)] << 18) | (table[s.charCodeAt(i + 1)] << 12)
      if (i + 2 < end) v |= table[s.charCodeAt(i + 2)] << 6
      if (i + 3 < end) v |= table[s.charCodeAt(i + 3)]
      out[at++] = v >> 16
      if (i + 2 < end) out[at++] = (v >> 8) & 255
      if (i + 3 < end) out[at++] = v & 255
    }
    return at
  }

  var DIR = 'internal://files/', KEEP = 40, GROUND = '/common/ground.jpg', TITLE = '/common/title.png', SILENCE = 11000, MANUAL = 1200, LOST = 4000, none = function () {}

  function vm(mod) {
    var fails = [], file = use('system.file', fails), link = use('system.interconnect', fails), light = use('system.brightness', fails)
    Object.defineProperty(mod.exports, '__esModule', { value: true })
    mod.exports.default = {
      private: { src: '', ground: true, title: false, shown: false, busy: false, percent: 0, note: '' },
      onInit() {
        this.got = null; this.n = 0; this.temp = ''; this.old = ''; this.back = ''; this.due = false; this.called = false; this.gone = false; this.tick = 0; this.hold = 0
        this.heard = Date.now()
        if (!link || !file) { this.note = 'no ' + fails.join(' '); return }
        try {
          var c = this.conn = link.instance()
          c.onmessage = r => {
            this.heard = Date.now()
            try { this.take(r && r.data !== undefined ? r.data : r) } catch (x) { this.say('e' + this.n + ':' + x) }
          }
          c.onopen = () => this.say('hello')
          c.onclose = () => { if (!this.hold) this.heard = Math.min(this.heard, Date.now() - SILENCE + LOST) }
          this.say('hello')
        } catch (x) { this.note = '' + x }
        this.watch()
        later(() => { if (!this.called) this.title = true }, MANUAL)
        later(() => this.tidy(), 5000)
      },
      onShow() { this.on = true; this.awake(true) },
      onHide() { this.on = false; this.awake(false) },
      onDestroy() { this.gone = true; this.awake(false); this.drop(this.temp) },
      awake(on) { if (light) try { light.setKeepScreenOn({ keepScreenOn: on, success: none, fail: none }) } catch (x) {} },
      watch() {
        if (this.gone) return
        if (Date.now() - this.heard > (this.hold || SILENCE)) return this.quit()
        // повторюємо: сторінка, яку закриває повторний запуск, скасовує прохання вже після того, як ми попросили
        if (this.on && ++this.tick % 3 === 0) this.awake(true)
        later(() => this.watch(), 1000)
      },
      quit() {
        this.gone = true
        this.awake(false)
        this.$app.exit()
      },
      say(t) { try { this.conn.send({ data: { t: t }, success: none, fail: none }) } catch (x) {} },
      take(d) {
        if (typeof d !== 'string') d = d && d.t !== undefined ? d.t : JSON.stringify(d)
        if (d[0] === '{') d = JSON.parse(d).t
        var k = d[0], p = d.indexOf(':')
        if (!this.called && 'SIPD'.indexOf(k) >= 0) { this.called = true; this.title = false; this.busy = true }
        if (k === 'D') return this.part(d, p)
        if (k === 'K') { this.hold = 0; return }
        if (k === 'H') { this.hold = d.slice(1) * 1000; return this.say('h' + d.slice(1)) }
        if (k === 'X') return this.quit()
        if (k === 'P') return this.say('p' + d.slice(1, p) + ':' + d.length)
        var h = d.slice(1).split(':')
        this.n = h[0]
        this.got = null
        this.hold = 0
        if (k === 'S') {
          var n = this.n, uri = DIR + 'c_' + h[1]
          file.access({ uri: uri, success: () => { if (this.n === n) this.show(uri) }, fail: () => this.say('m' + n) })
        } else if (k === 'I') {
          this.percent = 0
          this.busy = true
          this.got = { name: h[3] ? 'c_' + h[3] : 'p' + Date.now() + '.' + h[1], temp: !h[3], size: +h[2],
            buf: new Uint8Array(+h[2]), have: 0, seen: {}, start: Date.now(), work: 0 }
        }
      },
      part(d, p) {
        var q = this.got, at = d.slice(1, p)
        if (!q || q.seen[at]) return
        q.seen[at] = 1
        var t = Date.now()
        q.have += decode(d, p + 1, q.buf, +at) - at
        q.work += Date.now() - t
        var done = Math.floor(q.have * 100 / q.size)
        if (done - this.percent > 9 || done === 100) this.percent = done   // кожна зміна перемальовує екран
        if (q.have < q.size) return
        this.got = null
        var n = this.n, uri = DIR + q.name, w = Date.now()
        this.say('d' + n + ':' + q.have + ':' + (w - q.start) + ':' + q.work)
        file.writeArrayBuffer({
          uri: uri, buffer: q.buf,
          success: () => {
            this.say('w' + n + ':' + (Date.now() - w))
            if (this.n !== n) { if (q.temp) this.drop(uri); return }
            this.show(uri)
            if (q.temp) this.temp = uri
          },
          fail: (x, code) => this.say('e' + n + ':write ' + code)
        })
      },
      show(uri) {
        if (this.shown && this.src === uri) { this.say('c' + this.n); return this.settle() }
        this.old = this.temp; this.temp = ''
        this.back = this.src
        this.due = true
        this.src = uri; this.shown = true
      },
      // «завантажено» приходить і для картинки, до якої повернулись: на неї не відповідаємо
      done() {
        if (!this.due) return
        this.due = false; this.ground = false
        this.say('c' + this.n)
        this.drop(this.old); this.old = ''
        this.settle()
      },
      settle() { this.percent = 0; this.busy = false },
      // пошкоджений збережений файл прибираємо й повертаємо попередню картинку: телефон надішле його знову
      bad() {
        if (!this.src) return
        this.due = false
        this.drop(this.src)
        this.temp = this.old; this.old = ''
        this.src = this.back; this.shown = !!this.src; this.back = ''; this.busy = this.ground = !this.shown
        this.say('e' + this.n + ':image')
      },
      drop(uri) { if (uri) try { file.delete({ uri: uri, success: none, fail: none }) } catch (x) {} },
      // зайві збережені картинки — найдавніші; тимчасові з минулих разів і анімації версії 1.3.0 — усі
      tidy() {
        if (this.gone) return
        try {
          file.list({ uri: DIR, success: r => {
            var saved = []
            ;(r && r.fileList || []).forEach(f => {
              var name = f.uri.split('/').pop()
              if (name.indexOf('c_') === 0 && !/\.gif$/.test(name)) saved.push(f)
              else if (/^(p\d+\.|c_)/.test(name) && f.uri !== this.src && f.uri !== this.temp) this.drop(f.uri)
            })
            saved.sort((a, b) => (b.lastModifiedTime || 0) - (a.lastModifiedTime || 0)).slice(KEEP)
              .forEach(f => { if (f.uri !== this.src) this.drop(f.uri) })
          }, fail: none })
        } catch (x) {}
      }
    }
    var c = mod.exports.default
    c.data = Object.assign({}, c.private)
    c._descriptor = {}
    for (var k in c.private) c._descriptor[k] = { access: 'private' }
  }

  function template(t) {
    var e = t || this
    var el = function (tag, opts, kids) { return aiot.__ce__(tag, { __vm__: e, __opts__: opts }, kids || []) }
    var when = function (test, kids) { return aiot.__ci__({ __vm__: e, __opts__: { shown: test } }, kids) }
    var wait = function (ground) {
      return when(function () { return e.busy && e.ground === ground }, function () {
        return [el('div', { classList: ground ? ['mid'] : ['mid', 'dim'] }, [
          el('div', { classList: ['plate'] }, [el('progress', { classList: ['ring'], type: 'arc', percent: function () { return e.percent } })])
        ])]
      })
    }
    return el('stack', { classList: ['page'] }, [
      when(function () { return e.ground }, function () { return [el('image', { classList: ['ground'], src: GROUND })] }),
      el('image', { classList: ['pic'], src: function () { return e.src },
        events: { complete: function (x) { return e.done(x) }, error: function (x) { return e.bad(x) } } }),
      when(function () { return e.title }, function () {
        return [el('div', { classList: ['mid'] }, [el('image', { classList: ['title'], src: TITLE })])]
      }),
      wait(true), wait(false),
      when(function () { return !!e.note }, function () {
        return [el('div', { classList: ['mid'] }, [el('text', { classList: ['note'], value: function () { return e.note } })])]
      })
    ])
  }

  exp.entry = function (t) {
    vm({ exports: t })
    t.default.template = template
    t.default.style = style
  }
}
