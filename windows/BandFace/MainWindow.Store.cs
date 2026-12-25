using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using BandFace.Protocol;
using BandFace.Store;

namespace BandFace
{
    /// <summary>Вкладка «Магазин»: те, що магазину потрібно від головного вікна (браслет, встановлення, вибір, видалення)</summary>
    public partial class MainWindow : IStoreHost
    {
        StoreView StoreTab;

        /// <summary>Сторінка магазину — поруч з іншими сторінками вкладок</summary>
        void InitStore()
        {
            StoreTab = new StoreView { Host = this, Visibility = Visibility.Collapsed };
            PagesHost.Children.Add(StoreTab);
            NavStore.IsEnabled = true;
            StoreChip.Visibility = Visibility.Collapsed;
            NavStore.ToolTip = null;
        }

        int? _lastBand;   // остання відома модель Smart Band (0 — ще не підключали)

        int? IStoreHost.BandModel
        {
            get
            {
                var m = Regex.Match(_ble.ConnectedName ?? "", @"Band\s*(\d+)", RegexOptions.IgnoreCase);
                if (m.Success && int.TryParse(m.Groups[1].Value, out var n))
                {
                    if (_lastBand != n) { _lastBand = n; Storage.SaveText("lastBand", n.ToString()); }   // остання відома модель
                    return n;
                }
                if (_lastBand == null) _lastBand = int.TryParse(Storage.LoadText("lastBand"), out var last) && last > 0 ? last : 0;
                return _lastBand > 0 ? _lastBand : (int?)null;
            }
        }

        bool IStoreHost.CanOperate => _ble.IsConnected && !_connecting && KeyValid;
        bool IStoreHost.Busy => _busy;
        string IStoreHost.ActiveId => _activeId;
        IReadOnlyCollection<string> IStoreHost.InstalledIds => _installedIds;

        /// <summary>Встановлення з магазину тим самим шляхом, що й з вкладки «Циферблати»;
        /// циферблат з тим самим ID на браслеті замінюється (оновлення)</summary>
        async Task<string> IStoreHost.InstallAsync(FaceFile face, string name, Action<Creator.InstallUpdate> report)
        {
            if (_busy) return S.Get("errConnect");
            if (!LoadFace(face.Data, name + ".bin")) return S.Get("errFace");
            Creator.InstallUpdate last = null;
            _replaceExisting = true;
            try { await InstallAsync(u => { last = u; report?.Invoke(u); }, name); }
            finally { _replaceExisting = false; }
            if (last?.State == Creator.InstallUpdate.Kind.Done) return null;
            if (last?.State == Creator.InstallUpdate.Kind.Cancelled) return "";
            return last?.Error ?? S.Get("errConnect");
        }

        Task<string> IStoreHost.ActivateAsync(string faceId) => BandFaceActionAsync(faceId, false);
        Task<string> IStoreHost.DeleteAsync(string faceId) => BandFaceActionAsync(faceId, true);

        void IStoreHost.EditCopy(byte[] bin, string name)
        {
            NavEditor.IsChecked = true;
            EditorTab.OpenCopy(bin, name);
        }

        /// <summary>Вибрати або видалити циферблат. Позначка «на екрані» переходить одразу; браслет не перемкнувся — повертаємо</summary>
        async Task<string> BandFaceActionAsync(string id, bool delete)
        {
            var key = Bytes.ParseHex(KeyBox.Text);
            if (key == null || key.Length != 16) return S.Get("keyInvalid");
            if (!_ble.IsConnected || _connecting) return S.Get("errConnect");
            if (_busy) return S.Get("errConnect");
            _busy = true;
            _bandActions++;
            var before = _activeId;
            if (!delete) SetActiveId(id); else StoreTab?.BandChanged();
            bool ok = false;
            try
            {
                if (!delete) await _live.PauseAsync();
                var list = await _link.RunAsync(key, async (session, reused) =>
                {
                    int wait = _link.Timeout(reused);
                    if (delete)
                    {
                        try { await session.CommandAsync(Command.DeleteWatchface(id), wait); } catch (BandException) { }
                    }
                    else
                    {
                        var res = (await session.CommandAsync(Command.ActivateWatchface(id), wait)).Root.VarintAt(6, 4);
                        if (!res.HasValue || res.Value == 1) return null;   // підтверджено — список не перечитуємо
                    }
                    return WatchfaceEntry.List(await session.CommandAsync(Command.WatchfaceListRequest(), wait));
                });
                if (list != null) ApplyFaces(list);
                else { _lastFaceSync = DateTime.Now; EditorTab.SetActiveFace(id); }
                ok = true;
                return null;
            }
            catch (Exception ex)
            {
                AddLog("store: " + ex.Message);
                if (!delete) SetActiveId(before);
                return Describe(ex);
            }
            finally
            {
                _busy = false;
                RefreshBand();
                if (!delete && !ok) _live.Resume();
                if (ok) _ = AfterActionAsync(!delete);   // після видалення список уже прочитано
            }
        }
    }
}
