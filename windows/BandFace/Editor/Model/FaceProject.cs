// SPDX-License-Identifier: LicenseRef-BandFace
// Проєкт циферблата — звичайна тека: manifest.xml (дерево XNode без втрат), files/ (картинки) і прихований
// .bandface.json (шрифти, кольори, назви — параметри редактора). Тека лежить там, де вибрав користувач;
// зміни у файлах ззовні (інший редактор, заміна PNG у Провіднику) підхоплюються автоматично.
// Будь-який розпакований .bin стає проєктом і після редагування збирається назад тим самим компілятором.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using BandFace.Faces;

namespace BandFace.Creator
{
    public sealed class FaceProject
    {
        public readonly string Id;
        public string Folder { get; private set; }
        /// <summary>Прихований файл налаштувань редактора в теці проєкту</summary>
        public const string MetaFile = ".bandface.json";
        /// <summary>Стара назва (до прихованого файла) — читається й замінюється при збереженні</summary>
        const string OldMetaFile = "editor.json";
        public XNode Root { get; private set; }
        /// <summary>Усі файли проєкту, крім manifest.xml і editor.json (шлях → вміст).
        /// Проєкт з диска (Load) спершу читає лише маніфест і налаштування; files/ підвантажується при першому зверненні сюди.</summary>
        public Dictionary<string, byte[]> Files
        {
            get { EnsureFiles(); return files; }
            private set { lock (filesGate) { files = value; filesPending = false; } }
        }
        Dictionary<string, byte[]> files;
        volatile bool filesPending;
        readonly object filesGate = new object();
        /// <summary>Копія для фонового потоку: де читати файли, якщо вони ще не прочитані в живого проєкту; така копія нічого не записує на диск</summary>
        readonly string loadFrom;
        public ProjectMeta Meta;
        /// <summary>Лічильник змін — для перемальовування й ключів превʼю</summary>
        public int Revision { get; private set; }
        public event Action Changed;
        /// <summary>Останнє збереження на диск не вдалося (редактор показує попередження)</summary>
        public bool SaveFailed { get; private set; }

        sealed class Snapshot { public byte[] Xml; public Dictionary<string, byte[]> Files; public ProjectMeta Meta; }
        readonly List<Snapshot> undo = new List<Snapshot>(), redo = new List<Snapshot>();
        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;

        /// <summary>Розпаковані картинки проєкту, спільні для всіх рендерів</summary>
        public ImageCache Images { get; private set; } = new ImageCache();
        /// <summary>Тимчасовий проєкт (превʼю XML) бере розпаковані картинки цього проєкту: файли ті самі, декодувати їх удруге не треба</summary>
        public void ShareImages(FaceProject from) { Images = from.Images; }
        readonly HashSet<string> dirty = new HashSet<string>(), removed = new HashSet<string>();
        bool fullSave = true;

        public FaceProject(string id, string folder, XNode root, Dictionary<string, byte[]> files, ProjectMeta meta)
        {
            Id = id; Folder = folder; Root = root; this.files = files; Meta = meta;
            WidgetSlots.NormalizeNumberAlign(this);
        }

        /// <summary>Проєкт з диска: файли ще не прочитано (див. Files). На диску все збережено.</summary>
        FaceProject(string folder, XNode root, ProjectMeta meta)
        {
            Id = Path.GetFileName(folder); Folder = folder; Root = root; Meta = meta;
            files = new Dictionary<string, byte[]>();
            filesPending = true;
            WidgetSlots.NormalizeNumberAlign(this);   // тихо: число у віджеті з розкладкою — «ліворуч», як вимагає браслет
            MarkSaved();
        }

        /// <summary>Копія для фонового потоку, файли якої прочитає сам фоновий потік (живий проєкт їх ще не читав)</summary>
        FaceProject(string id, XNode root, ProjectMeta meta, string loadFrom)
        {
            Id = id; Root = root; Meta = meta; this.loadFrom = loadFrom;
            files = new Dictionary<string, byte[]>();
            filesPending = true;
            MarkSaved();
        }

        /// <summary>Файли ще не прочитано з диска</summary>
        public bool FilesPending => filesPending;

        /// <summary>Прочитати files/, якщо ще не прочитано (безпечно викликати повторно). Усе, що змінює маніфест після читання файлів,
        /// відбувається тут, а не посеред малювання чи збирання.</summary>
        public void EnsureLoaded() => EnsureFiles();

        void EnsureFiles()
        {
            if (!filesPending) return;
            lock (filesGate)
            {
                if (!filesPending) return;
                var src = loadFrom ?? Folder;
                // теку могли перенести чи видалити: порожній список файлів дав би хибне збирання, тож це помилка
                if (!System.IO.File.Exists(Path.Combine(src, "manifest.xml"))) throw new FileNotFoundException("manifest.xml", src);
                var read = ReadFiles(src);
                files = read;
                filesPending = false;
                AodDim.MarkFromOrder(this);   // шари вище за приглушення (з .bin або старих проєктів) лишаються над ним; потребує файлів
                MarkSaved();
            }
        }

        // MARK: Доступ до маніфесту

        public XNode Resources
        {
            get
            {
                var r = Root.First("Resources");
                if (r != null) return r;
                r = new XNode("Resources");
                Root.Kids.Insert(0, r);
                return r;
            }
        }
        public List<XNode> Themes => Root.All("Theme");
        public XNode Theme(int i) { var t = Themes; return i >= 0 && i < t.Count ? t[i] : null; }
        public List<XNode> Layouts(int theme) => Theme(theme)?.All("Layout") ?? new List<XNode>();

        public string Name => Root.Str("name") ?? "";

        /// <summary>Новий маніфест цілком (режим XML) — лише всередині Edit, щоб можна було скасувати</summary>
        public void SetRoot(XNode root) { Root = root; Images.Clear(); }
        public string DisplayName => Name.Length == 0 ? S.Get("untitled") : Name;

        public XNode Resource(string name) => name == null ? null : Resources.Elements.FirstOrDefault(e => e.Str("name") == name);
        /// <summary>Ресурс за посиланням «@ім'я»</summary>
        public XNode ResourceRef(string r) => r == null || r.Length < 2 ? null : Resource(r.Substring(1));

        /// <summary>Елемент шару: для обгортки «дія при натисканні» — те, що всередині</summary>
        public XNode ElementOf(XNode layout)
        {
            var r = ResourceRef(layout.Str("ref"));
            if (r == null) return null;
            return ElementFactory.TapInner(this, r) ?? r;
        }

        public string UniqueName(string b)
        {
            var used = new HashSet<string>(Resources.Elements.Select(e => e.Str("name")).Where(n => n != null));
            if (!used.Contains(b)) return b;
            int i = 2;
            while (used.Contains(b + i)) i++;
            return b + i;
        }

        public byte[] File(string path) => path != null && Files.TryGetValue(MemoryStorage.Normalize(path), out var d) ? d : null;

        // MARK: Зміни (з відкатом)

        Snapshot Snap() => new Snapshot { Xml = Xml.Print(Root), Files = new Dictionary<string, byte[]>(Files), Meta = Meta.Copy() };

        /// <summary>Будь-яка зміна проходить тут: знімок для «Скасувати», зміна, збереження.</summary>
        /// <summary>Віджет, елемент усередині якого зараз редагують (ставить редактор)</summary>
        public XNode InnerWidget;

        public void Edit(Action<FaceProject> change)
        {
            undo.Add(Snap());
            if (undo.Count > 60) undo.RemoveAt(0);
            redo.Clear();
            change(this);
            // редагується елемент усередині віджета — віджет (і слот) підлаштовується під нього
            if (InnerWidget != null && Resources.Kids.Contains(InnerWidget)) WidgetSlots.Refit(this, InnerWidget);
            AodDim.KeepOnTop(this);
            NumberBadge.Sync(this);
            Meta.Modified = DateTime.UtcNow;
            Meta.Edited = true;
            Revision++;
            Save();
            Changed?.Invoke();
        }

        public void Undo()
        {
            if (undo.Count == 0) return;
            var s = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            redo.Add(Snap());
            Restore(s);
        }

        public void Redo()
        {
            if (redo.Count == 0) return;
            var s = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1);
            undo.Add(Snap());
            Restore(s);
        }

        void Restore(Snapshot s)
        {
            var r = Xml.Parse(s.Xml);
            if (r == null) return;
            // на диск пишеться лише різниця (знімки ділять незмінені масиви), а не всі файли
            var before = Files;
            Root = r; Files = s.Files; Meta = s.Meta;
            foreach (var kv in s.Files)
                if (!before.TryGetValue(kv.Key, out var old) || !ReferenceEquals(old, kv.Value)) { dirty.Add(kv.Key); removed.Remove(kv.Key); }
            foreach (var k in before.Keys)
                if (!s.Files.ContainsKey(k)) { removed.Add(k); dirty.Remove(k); }
            Images.Clear();
            Revision++;
            Save();
            Changed?.Invoke();
        }

        /// <summary>Файли вже на диску (щойно прочитаний проєкт)</summary>
        public void MarkSaved() { fullSave = false; dirty.Clear(); removed.Clear(); }

        public void SetFile(string path, byte[] data)
        {
            var k = MemoryStorage.Normalize(path);
            Files[k] = data; Images.Remove(k); dirty.Add(k); removed.Remove(k);
        }

        public void RemoveFile(string path)
        {
            var k = MemoryStorage.Normalize(path);
            Files.Remove(k); Images.Remove(k); dirty.Remove(k); removed.Add(k);
        }

        // MARK: Збереження

        static string Disk(string root, string rel) => Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>manifest.xml так, як він лежить на диску (рядки через CRLF)</summary>
        byte[] ManifestBytes()
        {
            var xml = new List<byte>();
            foreach (var c in Xml.Print(Root)) { if (c == 0x0A) xml.Add(0x0D); xml.Add(c); }
            return xml.ToArray();
        }

        /// <summary>Прихований файл не можна перезаписати напряму — знімаємо атрибут, пишемо, ставимо знову</summary>
        static void WriteHidden(string path, string text)
        {
            if (System.IO.File.Exists(path)) System.IO.File.SetAttributes(path, FileAttributes.Normal);
            System.IO.File.WriteAllText(path, text, new UTF8Encoding(false));
            System.IO.File.SetAttributes(path, FileAttributes.Hidden);
        }

        public void Save()
        {
            if (Folder == null) return;   // копія для фонового потоку (Folder = null) нічого не записує
            try
            {
                Directory.CreateDirectory(Folder);
                System.IO.File.WriteAllBytes(Path.Combine(Folder, "manifest.xml"), ManifestBytes());
                WriteHidden(Path.Combine(Folder, MetaFile), Meta.ToJson());
                var old = Path.Combine(Folder, OldMetaFile);
                if (System.IO.File.Exists(old)) System.IO.File.Delete(old);
                var filesDir = Path.Combine(Folder, "files");
                // лише змінені файли; повністю — після відкату й при першому збереженні
                if (fullSave && Directory.Exists(filesDir)) Directory.Delete(filesDir, true);
                foreach (var p in removed) { var f = Disk(filesDir, p); if (System.IO.File.Exists(f)) System.IO.File.Delete(f); }
                // не прочитані файли (проєкт лише в списку) нічого записувати: нічого не змінювалося
                foreach (var kv in filesPending ? new Dictionary<string, byte[]>() : files)
                {
                    if (!fullSave && !dirty.Contains(kv.Key)) continue;
                    var f = Disk(filesDir, kv.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    System.IO.File.WriteAllBytes(f, kv.Value);
                }
                fullSave = false; dirty.Clear(); removed.Clear();
                SaveFailed = false;
            }
            // не записане лишається позначеним і запишеться наступного разу
            catch (Exception) { SaveFailed = true; }
        }

        public static FaceProject Load(string folder)
        {
            try
            {
                var mf = Path.Combine(folder, "manifest.xml");
                if (!System.IO.File.Exists(mf)) return null;
                var root = Xml.Parse(System.IO.File.ReadAllBytes(mf));
                if (root == null) return null;
                // лише маніфест і налаштування: картинки читаються, коли проєкт справді потрібен (EnsureFiles)
                return new FaceProject(folder, root, ReadMeta(folder));
            }
            catch (Exception) { return null; }
        }

        static ProjectMeta ReadMeta(string folder)
        {
            foreach (var n in new[] { MetaFile, OldMetaFile })
            {
                var f = Path.Combine(folder, n);
                if (System.IO.File.Exists(f)) return ProjectMeta.FromJson(System.IO.File.ReadAllText(f));
            }
            return new ProjectMeta();
        }

        static Dictionary<string, byte[]> ReadFiles(string folder)
        {
            var files = new Dictionary<string, byte[]>();
            var filesDir = Path.Combine(folder, "files");
            if (Directory.Exists(filesDir))
                foreach (var f in Directory.GetFiles(filesDir, "*", SearchOption.AllDirectories))
                {
                    var rel = f.Substring(filesDir.Length).TrimStart(Path.DirectorySeparatorChar, '/');
                    files[MemoryStorage.Normalize(rel)] = System.IO.File.ReadAllBytes(f);
                }
            return files;
        }

        /// <summary>Тека в нашому форматі (manifest.xml + files/ або файл налаштувань), а не просто розпакований .bin</summary>
        public static bool IsProjectFolder(string folder)
            => System.IO.File.Exists(Path.Combine(folder, "manifest.xml"))
               && (Directory.Exists(Path.Combine(folder, "files")) || System.IO.File.Exists(Path.Combine(folder, MetaFile))
                   || System.IO.File.Exists(Path.Combine(folder, OldMetaFile)));

        /// <summary>Файли в теці змінили ззовні (не цей редактор): перечитати. true — щось змінилося.
        /// Як звичайна зміна: її можна скасувати.</summary>
        public bool ReloadFromDisk()
        {
            if (Folder == null) return false;
            try
            {
                var mf = Path.Combine(Folder, "manifest.xml");
                if (!System.IO.File.Exists(mf)) return false;
                var bytes = System.IO.File.ReadAllBytes(mf);
                var files = ReadFiles(Folder);
                var metaPath = Path.Combine(Folder, MetaFile);
                var metaText = System.IO.File.Exists(metaPath) ? System.IO.File.ReadAllText(metaPath) : null;
                bool sameXml = bytes.SequenceEqual(ManifestBytes());
                bool sameFiles = files.Count == Files.Count && files.All(kv => Files.TryGetValue(kv.Key, out var d) && d.SequenceEqual(kv.Value));
                bool sameMeta = metaText == null || metaText == Meta.ToJson();
                if (sameXml && sameFiles && sameMeta) return false;
                var root = sameXml ? Root : Xml.Parse(bytes);
                // XML ще дописується або з помилкою — чекаємо наступної зміни
                if (root == null) return false;
                undo.Add(Snap());
                if (undo.Count > 60) undo.RemoveAt(0);
                redo.Clear();
                Root = root; Files = files;
                if (!sameMeta) Meta = ProjectMeta.FromJson(metaText);
                Images.Clear();
                MarkSaved();
                Revision++;
                Changed?.Invoke();
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Перенести теку проєкту в іншу (нової ще не існує)</summary>
        public void MoveTo(string target)
        {
            if (Folder == null || string.Equals(Path.GetFullPath(Folder).TrimEnd('\\'), Path.GetFullPath(target).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
            try { Directory.Move(Folder, target); }
            catch (IOException)
            {
                // інший диск: копія, потім видалення старої теки
                CopyDir(Folder, target);
                Directory.Delete(Folder, true);
            }
            Folder = target;
        }

        public static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) { var t = Path.Combine(dst, Path.GetFileName(f)); System.IO.File.Copy(f, t); System.IO.File.SetAttributes(t, System.IO.File.GetAttributes(f)); }
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        /// <summary>Розпаковує .bin у дерево маніфесту й файли (без запису на диск).</summary>
        public static Tuple<XNode, Dictionary<string, byte[]>> Unpack(byte[] data)
        {
            var mem = new MemoryStorage();
            WatchfaceCompiler.Unpack(data, mem);
            if (!mem.Files.TryGetValue("manifest.xml", out var xml)) throw new FaceCompilerException("manifest.xml");
            mem.Files.Remove("manifest.xml");
            var root = Xml.Parse(xml) ?? throw new FaceCompilerException("manifest.xml");
            return Tuple.Create(root, mem.Files);
        }

        // MARK: Збирання

        public MemoryStorage Storage()
        {
            var all = new Dictionary<string, byte[]>(Files) { ["manifest.xml"] = Xml.Print(Root) };
            return new MemoryStorage(all);
        }

        /// <summary>Звіт про перетворення картинок у палітру під час останнього збирання</summary>
        public string LastColorReport { get; private set; } = "";

        /// <summary>Незалежна копія для роботи у фоновому потоці (збирання, мініатюра): власні дерево маніфесту, налаштування, словник файлів
        /// і кеш картинок (байти файлів лише читаються й не змінюються на місці, тож їх не дублюємо). Викликати з потоку інтерфейсу.
        /// Якщо файли живого проєкту ще не прочитано, їх прочитає сама копія вже у фоновому потоці (з диска, де вони й є).
        /// Стан редактора, що впливає на превʼю (який віджет слота показано), переноситься в копію.</summary>
        public FaceProject CopyForWorker()
        {
            var c = filesPending && Folder != null
                ? new FaceProject(Id, Root.Copy(), Meta.Copy(), Folder)
                : new FaceProject(Id, null, Root.Copy(), new Dictionary<string, byte[]>(Files), Meta.Copy());
            WidgetSlots.CopyShown(this, c);
            return c;
        }

        /// <summary>Те саме, що Compile(), але збирання йде в потоці збирання на копії проєкту; живий проєкт не чіпається
        /// (кольорові таблиці тем синхронізуються лише в копії). Викликати з потоку інтерфейсу.</summary>
        public Task<Tuple<byte[], List<string>>> CompileAsync()
        {
            var copy = CopyForWorker();
            return FaceWorker.Run(() => copy.Compile(), WorkClass.Compile);
        }

        /// <summary>Збирає .bin. Повертає дані й попередження компілятора. Після змін превʼю для браслета малюється заново.</summary>
        public Tuple<byte[], List<string>> Compile()
        {
            EnsureLoaded();   // файли — до будь-яких змін маніфесту
            var log = new FaceCompilerLog();
            ColorVariants.SyncThemes(this);
            // превʼю — одне, у першій нормальній темі (134×328, indexed8, RLE); лишаємо наявне, якщо воно за спекою,
            // інакше малюємо заново; у решти тем і в AOD превʼю немає
            bool needsPreview = Meta.Edited || !PreviewIsSpec();
            // кольорові варіанти — з копіями незмінних картинок, як у exe: без них браслет перезавантажується
            var st = needsPreview ? StorageWithFreshPreviews() : Storage();
            if (ColorVariants.IsEnabled(this)) AddBackgroundFill(st);
            CropBackgrounds(st);
            // Band 10 без умов: слот-умова лишає свій другий («інакше») варіант
            if (((Num.ToInt(Root.Raw("hdr4")) ?? 0) & 0xFFFF) < 3) ConditionalElement.FlattenForBand10(st);
            else SunEvent.Expand(st, this);
            // Band 10/11 знає лише indexed8: картинки інших форматів (фото, циферблати від інших браслетів) — у 256 кольорів (Б-1)
            var fix = Band10.FixImagesReport(st);
            LastColorReport = fix.ToString();             // звіт збирання: скільки ресурсів у палітру, чи було округлення (макс. відхилення каналу)
            log.Info(LastColorReport);
            var data = WatchfaceCompiler.Build(st, null, log);
            return Tuple.Create(data, log.Warnings.ToList());
        }

        /// <summary>Циферблат із вибором кольору: браслет злегка підфарбовує фон теми вибраним кольором, тож найнижчим
        /// шаром кладемо непрозору картинку кольору фону (якщо такого шару ще немає). Проєкт не змінюється.</summary>
        void AddBackgroundFill(MemoryStorage st)
        {
            var root = Xml.Parse(st.Files["manifest.xml"]);
            if (root == null) return;
            var res = root.First("Resources");
            if (res == null) { res = new XNode("Resources"); root.Kids.Insert(0, res); }
            var used = new HashSet<string>(res.Elements.Select(e => e.Str("name")).Where(n => n != null));
            var themes = root.All("Theme");
            for (int t = 0; t < themes.Count; t++)
            {
                var theme = themes[t];
                var first = theme.All("Layout").FirstOrDefault();
                if (first != null && CoversScreen(first, res, st)) continue;
                var fill = AssetFactory.Fill(Meta.Device.Width, Meta.Device.Height, theme.Str("bgColor") ?? "#000000");
                var name = "bgfill_" + t;
                int i = 2;
                while (used.Contains(name)) name = "bgfill_" + t + "_" + i++;
                used.Add(name);
                st.Files[name + ".png"] = fill.Png();
                var e = new XNode("Image");
                e.Set("name", name).Set("src", name + ".png").Set("compressMethod", "RLEReversed").Set("format", fill.BestFormat()).Set("recolorEnable", false);
                res.Kids.Add(e);
                var l = new XNode("Layout");
                l.Set("ref", "@" + name).Set("x", 0).Set("y", 0);
                int idx = theme.Kids.FindIndex(k => k.Tag == "Layout");
                theme.Kids.Insert(idx < 0 ? theme.Kids.Count : idx, l);
            }
            st.Files["manifest.xml"] = Xml.Print(root);
        }

        /// <summary>Фонові картинки (ресурси «background…»), що виходять за екран: у циферблат — лише частина в межах екрана
        /// (менший файл; у редакторі картинку видно цілою, її можна рухати без втрат). Проєкт не змінюється.</summary>
        void CropBackgrounds(MemoryStorage st)
        {
            var root = Xml.Parse(st.Files["manifest.xml"]);
            var res = root?.First("Resources");
            if (res == null) return;
            int W = Meta.Device.Width, H = Meta.Device.Height;
            var used = new HashSet<string>(res.Elements.Select(e => e.Str("name")).Where(n => n != null));
            bool changed = false;
            foreach (var theme in root.All("Theme"))
                foreach (var l in theme.All("Layout").ToList())
                {
                    var r = l.Str("ref");
                    if (r == null || r.Length < 2 || !r.Substring(1).StartsWith("background", StringComparison.Ordinal)) continue;
                    var img = res.Elements.FirstOrDefault(e => e.Tag == "Image" && e.Str("name") == r.Substring(1));
                    var src = img?.Str("src");
                    var d = src == null ? null : st.Read(src);
                    var png = d == null ? null : Faces.Png.Decode(d);
                    if (png == null) continue;
                    int x = l.Int("x"), y = l.Int("y");
                    int x0 = Math.Max(0, x), y0 = Math.Max(0, y), x1 = Math.Min(W, x + png.W), y1 = Math.Min(H, y + png.H);
                    if (x0 == x && y0 == y && x1 == x + png.W && y1 == y + png.H) continue;   // уся в межах екрана
                    changed = true;
                    if (x1 <= x0 || y1 <= y0) { theme.Kids.Remove(l); continue; }        // зовсім за екраном
                    int cw = x1 - x0, ch = y1 - y0;
                    var px = new byte[cw * ch * 4];
                    for (int row = 0; row < ch; row++)
                        Buffer.BlockCopy(png.Px, ((y0 - y + row) * png.W + (x0 - x)) * 4, px, row * cw * 4, cw * 4);
                    var cropped = new Faces.RgbaImage(cw, ch, px);
                    var name = r.Substring(1) + "_screen";
                    int i = 2;
                    while (used.Contains(name)) name = r.Substring(1) + "_screen" + i++;
                    used.Add(name);
                    st.Files[name + ".png"] = cropped.Png();
                    var e = img.Copy();
                    e.Set("name", name).Set("src", name + ".png").Set("format", cropped.BestFormat());
                    res.Kids.Add(e);
                    l.Set("ref", "@" + name).Set("x", x0).Set("y", y0);
                }
            if (changed) st.Files["manifest.xml"] = Xml.Print(root);
        }

        /// <summary>Шар — непрозора картинка на весь екран у точці 0,0</summary>
        bool CoversScreen(XNode layout, XNode res, MemoryStorage st)
        {
            var r = layout.Str("ref");
            if (layout.Int("x") != 0 || layout.Int("y") != 0 || r == null || r.Length < 2) return false;
            var name = r.Substring(1);
            var img = res.Elements.FirstOrDefault(e => e.Tag == "Image" && e.Str("name") == name);
            var src = img?.Str("src");
            var d = src == null ? null : st.Read(src);
            var png = d == null ? null : Faces.Png.Decode(d);
            if (png == null || png.W < Meta.Device.Width || png.H < Meta.Device.Height) return false;
            for (int i = 3; i < png.Px.Length; i += 4) if (png.Px[i] < 255) return false;
            return true;
        }

        /// <summary>Розмір превʼю, яке браслет показує у списку циферблатів (як в офіційних циферблатах)</summary>
        public const int PreviewW = 134, PreviewH = 328;

        int FirstNormalTheme { get { for (int i = 0; i < Themes.Count; i++) if (!this.IsAod(i)) return i; return 0; } }

        /// <summary>Превʼю першої нормальної теми є і відповідає специфікації: 134×328, indexed8, RLEReversed</summary>
        bool PreviewIsSpec()
        {
            if (Themes.Count == 0) return true;
            var r = Themes[FirstNormalTheme].Str("preview");
            if (r == null || r.Length < 2) return false;
            var name = r.Substring(1);
            var res = Root.First("Resources");
            var img = res?.Elements.FirstOrDefault(e => e.Tag == "Image" && e.Str("name") == name);
            if (img == null || img.Str("format") != "indexed8" || img.Str("compressMethod") != "RLEReversed") return false;
            var src = img.Str("src");
            if (src == null || !Files.TryGetValue(MemoryStorage.Normalize(src), out var png)) return false;
            var d = Png.Decode(png);
            return d != null && d.W == PreviewW && d.H == PreviewH;
        }

        /// <summary>Сховище для збирання, де в першої нормальної теми нове превʼю — зменшений кадр цієї теми. Проєкт не змінюється.</summary>
        public MemoryStorage StorageWithFreshPreviews()
        {
            var root = Root.Copy();
            var all = new Dictionary<string, byte[]>(Files);
            var res = root.First("Resources");
            if (res == null) { res = new XNode("Resources"); root.Kids.Insert(0, res); }
            var used = new HashSet<string>(res.Elements.Select(e => e.Str("name")).Where(n => n != null));
            var renderer = new FaceRenderer(this);
            var themes = root.All("Theme");
            int inserted = 0;
            for (int t = 0; t < themes.Count; t++)
            {
                var theme = themes[t];
                // превʼю лише в першої нормальної теми; в інших і в AOD його немає
                if (t != FirstNormalTheme) { theme.Remove("preview"); continue; }
                var oldRef = theme.Str("preview");
                var old = oldRef != null && oldRef.Length > 1 ? oldRef.Substring(1) : null;
                var frame = renderer.Render(t, 1).Image;
                var small = Imaging.Render(PreviewW, PreviewH, dc => dc.DrawImage(frame, new System.Windows.Rect(0, 0, PreviewW, PreviewH))).Quantized();
                var name = "preview_" + t;
                int i = 2;
                while (used.Contains(name)) name = "preview_" + t + "_" + i++;
                used.Add(name);
                all[name + ".png"] = small.Png();
                var e = new XNode("Image");
                e.Set("name", name).Set("src", name + ".png").Set("compressMethod", "RLEReversed").Set("format", small.BestFormat()).Set("recolorEnable", false);
                res.Kids.Insert(inserted, e);
                inserted++;
                theme.Set("preview", "@" + name);
                // старе превʼю більше не потрібне, якщо на нього не посилається ні шар, ні інша тема
                if (old != null && References(old, root) == 0)
                {
                    int idx = res.Kids.FindIndex(k => !k.IsComment && k.Str("name") == old);
                    if (idx >= 0)
                    {
                        var src = res.Kids[idx].Str("src");
                        if (src != null) all.Remove(MemoryStorage.Normalize(src));
                        foreach (var img in res.Kids[idx].All("Image")) { var s = img.Str("src"); if (s != null) all.Remove(MemoryStorage.Normalize(s)); }
                        res.Kids.RemoveAt(idx);
                        if (idx < inserted) inserted--;
                    }
                }
            }
            all["manifest.xml"] = Xml.Print(root);
            return new MemoryStorage(all);
        }

        /// <summary>Скільки разів у маніфесті є «@name»</summary>
        static int References(string name, XNode node)
        {
            var r = Bytes.Utf8("@" + name);
            int n = node.Attrs.Count(a => Bytes.Same(a.Value, r));
            foreach (var k in node.Kids) if (!k.IsComment) n += References(name, k);
            return n;
        }
    }

    /// <summary>Розпаковані картинки проєкту (потокобезпечно: мініатюри малюються у фоні)</summary>
    public sealed class ImageCache
    {
        readonly Dictionary<string, BitmapSource> map = new Dictionary<string, BitmapSource>();
        readonly object gate = new object();

        public BitmapSource Get(string key, Func<BitmapSource> make)
        {
            lock (gate) { if (map.TryGetValue(key, out var c)) return c; }
            var img = make();
            if (img == null) return null;
            lock (gate) map[key] = img;
            return img;
        }
        public void Remove(string key) { lock (gate) map.Remove(key); }
        public void Clear() { lock (gate) map.Clear(); }
    }
}
