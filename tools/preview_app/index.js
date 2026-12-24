// Сторінка міні-застосунку «превʼю на браслеті»: чорний екран, картинка з телефона на весь екран.
// Телефон → браслет (текст):
//   S<n>:<ключ>                    показати збережену картинку (немає — відповідь m<n>)
//   I<n>:<ext>:<байтів>[:<ключ>]   початок картинки; з ключем вона зберігається на наступні рази
//   D<зсув>:<base64>               частина; новий I скасовує незавершену картинку
//   K (раз на 3 с)                 телефон ще на сторінці циферблата; X — закритися; P<n>:… — перевірка розміру
// Браслет → телефон: hello, c<n> (показано), m<n>, e<n>:<помилка>, p<n>:<отримано>,
//   d<n>:<байтів>:<мс прийому>:<мс розбору>, w<n>:<мс запису>.
// Екран не гасне, доки застосунок відкритий; телефон мовчить SILENCE мс — застосунок закривається сам.
// Браслет повідомив, що телефон відключився, — за LOST мс, якщо телефон за цей час не озветься.
export default function (g, e2, m3, exp, a5) {
  var req = g.$app_require$ || $app_require$, later = g.setTimeout
  function use(name, fails) {
    try { var m = req('@app-module/' + name); return m && m.__esModule ? m.default : m } catch (x) { fails.push(name); return null }
  }
  var style = [
    [[[0, 'page']], { flex: 1, backgroundColor: '#000000', flexDirection: 'column', justifyContent: 'center', alignItems: 'center' }],
    [[[0, 'pic']], { width: '100%', height: '100%', objectFit: 'contain' }],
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

  var DIR = 'internal://files/', KEEP = 40, SILENCE = 12000, LOST = 4000, none = function () {}

  function vm(mod) {
    var fails = [], file = use('system.file', fails), link = use('system.interconnect', fails), light = use('system.brightness', fails)
    Object.defineProperty(mod.exports, '__esModule', { value: true })
    mod.exports.default = {
      private: { src: '', shown: false, note: 'BandFace' },
      onInit() {
        this.got = null; this.n = 0; this.temp = ''; this.old = ''; this.gone = false
        this.heard = Date.now()
        if (!link || !file) { this.note = 'no ' + fails.join(' '); return }
        try {
          var c = this.conn = link.instance()
          c.onmessage = r => {
            this.heard = Date.now()
            try { this.take(r && r.data !== undefined ? r.data : r) } catch (x) { this.say('e' + this.n + ':' + x) }
          }
          c.onopen = () => this.say('hello')
          c.onclose = () => { this.heard = Math.min(this.heard, Date.now() - SILENCE + LOST) }
          this.say('hello')
        } catch (x) { this.note = '' + x }
        this.watch()
        later(() => this.tidy(), 5000)
      },
      onShow() { this.awake(true) },
      onHide() { this.awake(false) },
      onDestroy() { this.gone = true; this.awake(false); this.drop(this.temp) },
      awake(on) { if (light) try { light.setKeepScreenOn({ keepScreenOn: on, success: none, fail: none }) } catch (x) {} },
      watch() {
        if (this.gone) return
        if (Date.now() - this.heard > SILENCE) return this.quit()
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
        if (k === 'D') return this.part(d, p)
        if (k === 'K') return
        if (k === 'X') return this.quit()
        if (k === 'P') return this.say('p' + d.slice(1, p) + ':' + d.length)
        var h = d.slice(1).split(':')
        this.n = h[0]
        this.got = null
        if (k === 'S') {
          var n = this.n, uri = DIR + 'c_' + h[1]
          file.access({ uri: uri, success: () => { if (this.n === n) this.show(uri) }, fail: () => this.say('m' + n) })
        } else if (k === 'I') {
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
        if (this.shown && this.src === uri) return this.say('c' + this.n)
        this.old = this.temp; this.temp = ''
        this.src = uri; this.shown = true
      },
      done() { this.say('c' + this.n); this.drop(this.old); this.old = '' },
      // пошкоджений збережений файл прибираємо: телефон надішле його знову
      bad() { this.drop(this.src); this.shown = false; this.src = ''; this.say('e' + this.n + ':image') },
      drop(uri) { if (uri) try { file.delete({ uri: uri, success: none, fail: none }) } catch (x) {} },
      // зайві збережені картинки — найдавніші; тимчасові, що лишилися з минулих разів, — усі
      tidy() {
        if (this.gone) return
        try {
          file.list({ uri: DIR, success: r => {
            var saved = []
            ;(r && r.fileList || []).forEach(f => {
              var name = f.uri.split('/').pop()
              if (name.indexOf('c_') === 0) saved.push(f)
              else if (/^p\d+\./.test(name) && f.uri !== this.src && f.uri !== this.temp) this.drop(f.uri)
            })
            saved.sort((a, b) => (b.lastModifiedTime || 0) - (a.lastModifiedTime || 0))
            saved.slice(KEEP).forEach(f => { if (f.uri !== this.src) this.drop(f.uri) })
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
    return aiot.__ce__('div', { __vm__: e, __opts__: { classList: ['page'] } }, [
      aiot.__ci__({ __vm__: e, __opts__: { shown: function () { return e.shown } } }, function () {
        return [aiot.__ce__('image', { __vm__: e, __opts__: { classList: ['pic'], src: function () { return e.src },
          events: { complete: function (x) { return e.done(x) }, error: function (x) { return e.bad(x) } } } }, [])]
      }),
      aiot.__ci__({ __vm__: e, __opts__: { shown: function () { return !e.shown } } }, function () {
        return [aiot.__ce__('text', { __vm__: e, __opts__: { classList: ['note'], value: function () { return e.note } } }, [])]
      })
    ])
  }

  exp.entry = function (t) {
    vm({ exports: t })
    t.default.template = template
    t.default.style = style
  }
}
