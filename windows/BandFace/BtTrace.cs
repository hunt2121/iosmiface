// ТИМЧАСОВО (розбір відмінностей Band 10 і Band 11): запис Bluetooth засобом Windows (wpr) кнопкою на екрані «Журнал».
// Прибрати: цей файл, Assets/bluetooth.wprp, рядок про нього в BandFace.csproj і виклик InitBtTrace() у MainWindow.xaml.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace BandFace
{
    public partial class MainWindow
    {
        enum Rec { Off, Starting, On, Saving }
        Rec _rec;
        Button _recBtn;
        string _recDir, _recBand;

        void InitBtTrace()
        {
            _recBtn = new Button { Style = (Style)FindResource("Btn"), Height = 34, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Left };
            _recBtn.Click += async (s, e) => { if (_rec == Rec.Off) await RecordAsync(); else if (_rec == Rec.On) StopRecording(); };
            var row = (StackPanel)CopyBtn.Parent;
            var box = (StackPanel)row.Parent;
            box.Children.Insert(box.Children.IndexOf(row) + 1, _recBtn);
            ShowRec(Rec.Off);
        }

        void ShowRec(Rec r)
        {
            _rec = r;
            _recBtn.Content = RecText((int)r);
            _recBtn.IsEnabled = r == Rec.Off || r == Rec.On;
        }

        string RecFile(string name) => Path.Combine(_recDir, name);

        void StopRecording()
        {
            ShowRec(Rec.Saving);
            try { File.WriteAllText(RecFile("stop"), ""); } catch (Exception) { }
        }

        /// <summary>Дозвіл адміністратора питаємо один раз: прихований помічник починає запис, чекає на «stop»
        /// (або вихід із програми, або 15 хвилин), зберігає й пакує</summary>
        async Task RecordAsync()
        {
            ShowRec(Rec.Starting);
            bool dev = _dev;
            _recBand = null;
            try
            {
                _recDir = Path.Combine(Path.GetTempPath(), "BandFace-bt-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(_recDir);
                using (var from = typeof(MainWindow).Assembly.GetManifestResourceStream("bluetooth-wprp"))
                using (var to = File.Create(RecFile("bluetooth.wprp"))) from.CopyTo(to);
                var script = Script.Replace("@DIR@", _recDir.Replace("'", "''")).Replace("@PID@", Process.GetCurrentProcess().Id.ToString());
                using (var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
                {
                    while (!p.HasExited)
                    {
                        if (_rec == Rec.Starting && File.Exists(RecFile("on")))
                        {
                            _dev = true;   // повний журнал на час запису
                            ShowRec(Rec.On);
                            AddLog("bluetooth recording: on");
                        }
                        if (_rec != Rec.Starting) _recBand = _ble.ConnectedName ?? (_connecting ? _connectingName : null) ?? _recBand;
                        if (_rec == Rec.On && File.Exists(RecFile("saving"))) ShowRec(Rec.Saving);
                        await Task.Delay(300);
                    }
                }
                if (!File.Exists(RecFile("done"))) throw new InvalidOperationException(File.Exists(RecFile("error")) ? File.ReadAllText(RecFile("error")).Trim() : "no file");
                var m = Regex.Match(_recBand ?? "", @"Band\s*(\d+)", RegexOptions.IgnoreCase);
                var zip = Path.Combine(Path.GetDirectoryName(Storage.LogPath), "bluetooth-" + (m.Success ? "band" + m.Groups[1].Value + "-" : "") + DateTime.Now.ToString("HHmmss") + ".zip");
                AddLog("bluetooth recording: saved");
                using (var a = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                {
                    AddTo(a, RecFile("bluetooth.etl"), "bluetooth.etl");
                    AddTo(a, Storage.LogPath, "log.txt");
                }
                Process.Start("explorer.exe", "/select,\"" + zip + "\"");
            }
            catch (Exception ex)
            {
                AddLog("bluetooth recording: " + ex.Message);
                // відмова на запиті Windows (1223) — це рішення людини, а не збій
                if (!(ex is System.ComponentModel.Win32Exception w && w.NativeErrorCode == 1223))
                    MessageBox.Show(this, RecText(4) + "\n\n" + ex.Message, "BandFace", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _dev = dev || DevSwitch.IsChecked == true;
                try { Directory.Delete(_recDir, true); } catch (Exception) { }
                ShowRec(Rec.Off);
            }
        }

        static void AddTo(System.IO.Compression.ZipArchive a, string path, string name)
        {
            using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var to = a.CreateEntry(name).Open()) from.CopyTo(to);
        }

        const string Script = @"
$d = '@DIR@'
$wpr = Join-Path $env:SystemRoot 'System32\wpr.exe'
& $wpr -cancel 2>&1 | Out-Null
$o = & $wpr -start ""$d\bluetooth.wprp!BluetoothStack.Light"" -filemode 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { Set-Content ""$d\error"" $o -Encoding UTF8; exit 1 }
Set-Content ""$d\on"" ''
$end = (Get-Date).AddMinutes(15)
while (-not (Test-Path ""$d\stop"") -and (Get-Date) -lt $end -and (Get-Process -Id @PID@ -ErrorAction SilentlyContinue)) { Start-Sleep -Milliseconds 300 }
if (-not (Get-Process -Id @PID@ -ErrorAction SilentlyContinue)) { & $wpr -cancel 2>&1 | Out-Null; Remove-Item $d -Recurse -Force; exit 1 }
Set-Content ""$d\saving"" ''
$o = & $wpr -stop ""$d\bluetooth.etl"" 2>&1 | Out-String
if (Test-Path ""$d\bluetooth.etl"") { Set-Content ""$d\done"" '' } else { Set-Content ""$d\error"" $o -Encoding UTF8 }
";

        static string RecText(int i)
        {
            var code = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return (RecTexts.TryGetValue(code, out var t) ? t : RecTexts["en"])[i];
        }

        // починаю/зупинити/зберігаю/не вдалося
        static readonly Dictionary<string, string[]> RecTexts = new Dictionary<string, string[]>
        {
            ["uk"] = new[] { "Записати Bluetooth", "Починаю запис…", "Зупинити запис", "Зберігаю запис…", "Запис Bluetooth не вдався" },
            ["en"] = new[] { "Record Bluetooth", "Starting…", "Stop recording", "Saving…", "Bluetooth recording failed" },
            ["ru"] = new[] { "Записать Bluetooth", "Начинаю запись…", "Остановить запись", "Сохраняю запись…", "Не удалось записать Bluetooth" },
            ["ja"] = new[] { "Bluetoothを記録", "開始中…", "記録を停止", "保存中…", "Bluetoothを記録できませんでした" },
            ["fr"] = new[] { "Enregistrer le Bluetooth", "Démarrage…", "Arrêter l’enregistrement", "Enregistrement…", "Échec de l’enregistrement Bluetooth" },
            ["de"] = new[] { "Bluetooth aufzeichnen", "Wird gestartet…", "Aufzeichnung beenden", "Wird gespeichert…", "Bluetooth-Aufzeichnung fehlgeschlagen" },
            ["pl"] = new[] { "Nagraj Bluetooth", "Uruchamianie…", "Zatrzymaj nagrywanie", "Zapisywanie…", "Nie udało się nagrać Bluetooth" },
            ["zh"] = new[] { "记录蓝牙", "正在开始…", "停止记录", "正在保存…", "蓝牙记录失败" },
            ["es"] = new[] { "Registrar Bluetooth", "Iniciando…", "Detener registro", "Guardando…", "No se pudo registrar el Bluetooth" },
            ["pt"] = new[] { "Registrar Bluetooth", "Iniciando…", "Parar registro", "Salvando…", "Não foi possível registrar o Bluetooth" },
            ["it"] = new[] { "Registra Bluetooth", "Avvio…", "Interrompi registrazione", "Salvataggio…", "Registrazione Bluetooth non riuscita" },
            ["tr"] = new[] { "Bluetooth’u kaydet", "Başlatılıyor…", "Kaydı durdur", "Kaydediliyor…", "Bluetooth kaydı başarısız oldu" },
            ["ko"] = new[] { "블루투스 기록", "시작 중…", "기록 중지", "저장 중…", "블루투스를 기록하지 못했습니다" },
            ["vi"] = new[] { "Ghi Bluetooth", "Đang bắt đầu…", "Dừng ghi", "Đang lưu…", "Không ghi được Bluetooth" },
            ["id"] = new[] { "Rekam Bluetooth", "Memulai…", "Hentikan rekaman", "Menyimpan…", "Gagal merekam Bluetooth" },
            ["cs"] = new[] { "Zaznamenat Bluetooth", "Spouštění…", "Zastavit záznam", "Ukládání…", "Záznam Bluetooth se nezdařil" },
            ["ar"] = new[] { "تسجيل البلوتوث", "جارٍ البدء…", "إيقاف التسجيل", "جارٍ الحفظ…", "تعذّر تسجيل البلوتوث" },
        };
    }
}
