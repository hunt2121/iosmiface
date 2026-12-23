// Сторінка міні-застосунку «превʼю на браслеті»: чорний екран, картинка з телефона на весь екран.
// Телефон → браслет (текст): «P<n>:…» перевірка розміру; «I<n>:<ext>:<байтів>» початок картинки;
// «D<зсув>:<base64>» частина. Браслет → телефон: hello, p<n>:<отримано>, d<n>:<байтів>:<мс прийому>:<мс розбору>,
// w<n>:<мс запису>, c<n> (показано), e<n>:<помилка>.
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

  function vm(mod) {
    var fails = [], file = use('system.file', fails), link = use('system.interconnect', fails), light = use('system.brightness', fails)
    Object.defineProperty(mod.exports, '__esModule', { value: true })
    mod.exports.default = {
      private: { src: '', shown: false, note: 'BandFace' },
      onInit() {
        this.got = null; this.last = ''; this.n = 0
        if (light) try { light.setKeepScreenOn({ keepScreenOn: true }) } catch (x) {}
        if (!link || !file) { this.note = 'no ' + fails.join(' '); return }
        try {
          var c = this.conn = link.instance()
          c.onopen = () => { this.note = 'BandFace ·'; this.say('hello') }
          c.onmessage = r => { try { this.take(r && r.data !== undefined ? r.data : r) } catch (x) { this.say('e' + this.n + ':' + x) } }
          c.onerror = r => { this.note = 'error ' + (r && r.code) }
          later(() => this.say('hello'), 300)
        } catch (x) { this.note = '' + x }
      },
      onShow() {},
      say(t) { try { this.conn.send({ data: { t: t }, success() {}, fail() {} }) } catch (x) { this.note = 'send ' + x } },
      take(d) {
        if (typeof d !== 'string') d = d && d.t !== undefined ? d.t : JSON.stringify(d)
        if (d[0] === '{') d = JSON.parse(d).t
        var k = d[0], p = d.indexOf(':')
        if (k === 'P') return this.say('p' + d.slice(1, p) + ':' + d.length)
        if (k === 'I') {
          var h = d.slice(1).split(':')
          this.n = h[0]
          this.got = { ext: h[1], size: +h[2], buf: new Uint8Array(+h[2]), have: 0, start: Date.now(), work: 0 }
          return
        }
        if (k !== 'D' || !this.got) return
        var q = this.got, t = Date.now(), at = +d.slice(1, p)
        q.have += decode(d, p + 1, q.buf, at) - at
        q.work += Date.now() - t
        if (q.have < q.size) return
        this.got = null
        this.say('d' + this.n + ':' + q.have + ':' + (Date.now() - q.start) + ':' + q.work)
        var uri = 'internal://files/p' + Date.now() + '.' + q.ext, w = Date.now(), n = this.n
        file.writeArrayBuffer({
          uri: uri, buffer: q.buf,
          success: () => { this.say('w' + n + ':' + (Date.now() - w)); this.old = this.last; this.last = uri; this.src = uri; this.shown = true },
          fail: (x, code) => this.say('e' + n + ':write ' + code)
        })
      },
      done() {
        this.say('c' + this.n)
        if (this.old) { try { file.delete({ uri: this.old, success() {}, fail() {} }) } catch (x) {} this.old = '' }
      },
      bad() { this.say('e' + this.n + ':image') },
      onDestroy() { if (this.last) try { file.delete({ uri: this.last, success() {}, fail() {} }) } catch (x) {} }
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
