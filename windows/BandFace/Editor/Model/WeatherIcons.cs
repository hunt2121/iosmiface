// SPDX-License-Identifier: LicenseRef-BandFace
// Значки погоди за кодом (weatherCurrentWeather): повний список кодів, типові значки (Editor/Weather/wx_<код>.png),
// вмикання, вимикання й заміна. У циферблат ідуть лише ввімкнені; свої картинки (і вимкнених теж) лежать
// у проєкті (weather.json + weather/*.png) — компілятор їх не бере, бо на них немає посилань.
// Той самий формат — в iOS (Editor/Model/WeatherIcons.swift).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using BandFace.Faces;

namespace BandFace.Creator
{
    static class WeatherIcons
    {
        public const string Source = "weatherCurrentWeather";
        const string StateFile = "weather.json";
        /// <summary>Сторона типового значка, поки своїх картинок немає</summary>
        public const int DefaultSide = 48;
        /// <summary>Через 99 браслет показує всі невідомі коди — увімкнений не вимикається</summary>
        public const int Fallback = 99;

        public static readonly int[] Codes = Enumerable.Range(0, 34).Concat(new[] { 49, 53, 54, 55, 56, 57, 58, 99, 301 }).ToArray();
        /// <summary>Увімкнені в новому елементі (коди зі справжніх циферблатів Xiaomi для Band 11)</summary>
        public static readonly int[] DefaultOn = { 0, 1, 2, 4, 5, 6, 7, 8, 9, 13, 15, 16, 18, 19, 20, 29, 53, 99 };

        public static string Name(int code) => S.Has("wx" + code) ? S.Get("wx" + code) : S.Get("wxCode", code);

        public static bool IsWeather(XNode res) => res.Tag == "DataItemImageValues" && res.Str("source") == Source;

        static readonly Dictionary<int, RgbaImage> defaults = new Dictionary<int, RgbaImage>();

        public static RgbaImage DefaultImage(int code)
        {
            if (defaults.TryGetValue(code, out var img)) return img;
            try
            {
                var n = Array.IndexOf(Codes, code) < 0 ? Fallback : code;
                var info = Application.GetResourceStream(new Uri("pack://application:,,,/Editor/Weather/wx_" + n + ".png"));
                using (var ms = new System.IO.MemoryStream()) { info.Stream.CopyTo(ms); img = Imaging.Decode(ms.ToArray()); }
            }
            catch (Exception) { img = new RgbaImage(DefaultSide, DefaultSide, new byte[DefaultSide * DefaultSide * 4]); }
            return defaults[code] = img;
        }

        // ---------- Стан ----------

        /// <summary>За назвою набору картинок елемента (копія елемента бере той самий набір — і той самий стан)</summary>
        sealed class State
        {
            /// <summary>свої картинки: код → файл у проєкті</summary>
            public Dictionary<string, object> Own = new Dictionary<string, object>();
            /// <summary>відбиток кадру, записаного в набір: інший кадр — його замінили деінде, і це своя картинка</summary>
            public Dictionary<string, object> Wrote = new Dictionary<string, object>();
        }

        static Dictionary<string, object> States(FaceProject p)
        {
            var d = p.File(StateFile);
            if (d == null) return new Dictionary<string, object>();
            try { return Json.Parse(Encoding.UTF8.GetString(d)) as Dictionary<string, object> ?? new Dictionary<string, object>(); }
            catch (Exception) { return new Dictionary<string, object>(); }
        }

        static State StateOf(Dictionary<string, object> all, string r)
        {
            var st = new State();
            if (r != null && r.Length > 1 && all.TryGetValue(r.Substring(1), out var o) && o is Dictionary<string, object> d)
            {
                if (d.TryGetValue("own", out var a) && a is Dictionary<string, object> own) st.Own = own;
                if (d.TryGetValue("wrote", out var b) && b is Dictionary<string, object> wrote) st.Wrote = wrote;
            }
            return st;
        }

        static string Stamp(byte[] d)
        {
            ulong h = 0xcbf29ce484222325UL;
            foreach (var b in d) h = unchecked((h ^ b) * 0x100000001b3UL);
            return h.ToString("x");
        }

        /// <summary>Увімкнені коди з їхніми кадрами (без Param браслет бере кадр за номером)</summary>
        static Dictionary<int, byte[]> Frames(FaceProject p, XNode res)
        {
            var o = new Dictionary<int, byte[]>();
            var arr = p.ResourceRef(res.Str("ref"));
            if (arr == null) return o;
            var imgs = arr.All("Image");
            var codes = res.All("Param").Select(x => x.Int("value")).ToList();
            if (codes.Count == 0) codes = Enumerable.Range(0, imgs.Count).ToList();
            for (int i = 0; i < codes.Count && i < imgs.Count; i++)
            {
                var d = p.File(imgs[i].Str("src"));
                if (d != null) o[codes[i]] = d;
            }
            return o;
        }

        /// <summary>Увімкнені коди та свої картинки (вимкнених теж)</summary>
        public static (HashSet<int> On, Dictionary<int, byte[]> Own) Read(FaceProject p, XNode res)
        {
            var st = StateOf(States(p), res.Str("ref"));
            var own = new Dictionary<int, byte[]>();
            foreach (var kv in st.Own)
                if (int.TryParse(kv.Key, out var c) && kv.Value is string path && p.File(path) is byte[] d) own[c] = d;
            var fr = Frames(p, res);
            foreach (var kv in fr)
                if (!(st.Wrote.TryGetValue(kv.Key.ToString(), out var w) && w as string == Stamp(kv.Value))) own[kv.Key] = kv.Value;
            return (new HashSet<int>(fr.Keys), own);
        }

        // ---------- Зміни (викликати всередині project.Edit) ----------

        public static void Toggle(FaceProject p, XNode res, int code)
        {
            var (on, own) = Read(p, res);
            if (on.Contains(code))
            {
                if (code == Fallback || on.Count < 2) return;
                on.Remove(code);
            }
            else on.Add(code);
            Rebuild(p, res, on, own);
        }

        /// <summary>Своя картинка для коду; null — повернути типовий значок</summary>
        public static void SetImage(FaceProject p, XNode res, int code, RgbaImage image)
        {
            var (on, own) = Read(p, res);
            if (image == null) own.Remove(code); else own[code] = image.Png();
            Rebuild(p, res, on, own);
        }

        public static void Add(FaceProject p, HashSet<int> on, Dictionary<int, byte[]> own, int theme, int cx, int cy)
        {
            var name = p.UniqueName(Source + "Icons");
            var e = new XNode("DataItemImageValues");
            e.Set("name", name).Set("source", Source).Set("renderRule", "alwaysShow").Set("rotation", 0);
            p.Resources.Kids.Add(e);
            Rebuild(p, e, on, own);
            var size = FrameSize(p, e);
            ElementFactory.AddLayout(p, name, theme, cx - size.W / 2, cy - size.H / 2);
        }

        static (int W, int H) FrameSize(FaceProject p, XNode res)
        {
            var d = Frames(p, res).Values.FirstOrDefault();
            if (d == null) return (0, 0);
            var i = Imaging.Decode(d);
            return (i.W, i.H);
        }

        static RgbaImage Place(RgbaImage img, int w, int h, int dw, int dh)
        {
            var bmp = img.ToBitmap();
            return Imaging.Render(w, h, dc => dc.DrawImage(bmp, new Rect((w - dw) / 2, (h - dh) / 2, dw, dh)));
        }

        /// <summary>Новий набір картинок із увімкнених кодів. Розмір клітинки — найбільша своя картинка (інакше типовий);
        /// свої не стискаються (менші стають по центру), типові значки підганяються під клітинку.</summary>
        static void Rebuild(FaceProject p, XNode res, HashSet<int> on, Dictionary<int, byte[]> own)
        {
            var codes = on.OrderBy(c => c).ToList();
            var decoded = own.ToDictionary(kv => kv.Key, kv => Imaging.Decode(kv.Value));
            var mine = codes.Where(decoded.ContainsKey).Select(c => decoded[c]).ToList();
            int w = mine.Count > 0 ? mine.Max(i => i.W) : DefaultSide, h = mine.Count > 0 ? mine.Max(i => i.H) : DefaultSide;
            var list = new List<RgbaImage>();
            foreach (var c in codes)
            {
                if (decoded.TryGetValue(c, out var i)) list.Add(i.W == w && i.H == h ? i : Place(i, w, h, i.W, i.H));
                else
                {
                    int s = Math.Min(w, h);
                    list.Add(Place(DefaultImage(c), w, h, s, s));
                }
            }
            var old = res.Str("ref");
            var before = FrameSize(p, res);
            var all = States(p);
            var st = StateOf(all, old);
            // свої картинки — окремими файлами (зокрема вимкнених кодів)
            st.Own = new Dictionary<string, object>();
            foreach (var kv in own)
            {
                var path = "weather/" + Stamp(kv.Value) + ".png";
                if (p.File(path) == null) p.SetFile(path, kv.Value);
                st.Own[kv.Key.ToString()] = path;
            }
            var arr = ElementFactory.AddFrames(p, list, "weather");
            st.Wrote = new Dictionary<string, object>();
            for (int k = 0; k < codes.Count; k++)
                st.Wrote[codes[k].ToString()] = Stamp(list[k].Png());
            res.Set("ref", "@" + arr);
            if (old != null) ElementFactory.Collect(p, old);
            res.Kids.RemoveAll(k => k.Tag == "Param");
            foreach (var c in codes) res.Add("Param").Set("value", c);
            all[arr] = new Dictionary<string, object> { ["own"] = st.Own, ["wrote"] = st.Wrote };
            p.SetFile(StateFile, Encoding.UTF8.GetBytes(Json.Write(all)));
            // розмір змінився — елемент лишається з тим самим центром
            if (before.W > 0 && before != (w, h))
            {
                var name = res.Str("name");
                for (int t = 0; p.Theme(t) != null; t++)
                    foreach (var l in p.Layouts(t).Where(l => l.Str("ref") == "@" + name))
                        l.Set("x", l.Int("x") + (before.W - w) / 2).Set("y", l.Int("y") + (before.H - h) / 2);
            }
        }
    }
}
