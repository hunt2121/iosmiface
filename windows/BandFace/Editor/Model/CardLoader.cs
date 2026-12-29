// SPDX-License-Identifier: LicenseRef-BandFace
// Мініатюри й вага карток списку циферблатів поза потоком інтерфейсу (одна черга FaceWorker, як FacePreviews в iOS).
// Знімок проєкту береться в потоці інтерфейсу; малювання й збирання йдуть на копії; результат (заморожений) повертається
// у потік інтерфейсу. Застарілий результат (картку прибрали, список перебудували, проєкт змінили) не показується.
// Усі методи викликаються лише з потоку інтерфейсу (продовження повертаються в нього через SynchronizationContext).

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace BandFace.Creator
{
    sealed class CardLoader
    {
        readonly List<WorkTicket> live = new List<WorkTicket>();
        readonly object gate = new object();

        /// <summary>Скільки запитів ще не завершено (для перевірок: після завершення має бути 0)</summary>
        public int Pending { get { lock (gate) return live.Count; } }

        /// <summary>Скасувати всі запити (список перебудовується): чергу це звільняє, готові результати відкидаються</summary>
        public void CancelAll()
        {
            lock (gate) { foreach (var t in live) t.Cancel(); live.Clear(); }
        }

        WorkTicket NewTicket(int rank)
        {
            var t = new WorkTicket { Rank = rank };
            lock (gate) live.Add(t);
            return t;
        }

        void Done(WorkTicket t) { lock (gate) live.Remove(t); }

        /// <summary>Мініатюра картки: з диска (кеш), інакше малюється на копії проєкту. onThumb — у потоці інтерфейсу.
        /// Помилка малювання не падає і нічого не показує: картка лишається такою, як при невдалому рендері.</summary>
        public WorkTicket Thumb(FaceProject p, string diskKey, double scale, int rank, Action<BitmapSource> onThumb)
        {
            var t = NewTicket(rank);
            RunThumb(p, diskKey, scale, t, onThumb);
            return t;
        }

        async void RunThumb(FaceProject p, string diskKey, double scale, WorkTicket t, Action<BitmapSource> onThumb)
        {
            try
            {
                long rev = p.Revision, mod = p.Meta.Modified.Ticks;
                string id = p.Id;
                // знімок потрібен лише коли мініатюри ще немає на диску
                var snap = CardCache.HasThumb(id, diskKey) ? null : p.CopyForWorker();
                var bmp = await FaceWorker.Run(() => ThumbWork(id, diskKey, scale, snap), WorkClass.Thumb, t);
                if (bmp == null && snap == null && !Stale(p, t, rev, mod))
                {
                    // мініатюра зникла з диска між перевіркою й читанням — малюємо
                    snap = p.CopyForWorker();
                    bmp = await FaceWorker.Run(() => ThumbWork(id, diskKey, scale, snap), WorkClass.Thumb, t);
                }
                if (bmp == null || Stale(p, t, rev, mod)) return;
                onThumb(bmp);
            }
            catch (OperationCanceledException) { }
            catch (Exception) { }
            finally { Done(t); }
        }

        static bool Stale(FaceProject p, WorkTicket t, long rev, long mod) => t.Cancelled || p.Revision != rev || p.Meta.Modified.Ticks != mod;

        /// <summary>Те, що виконує потік черги: готова мініатюра з диска або нова, намальована на копії (і збережена в кеш)</summary>
        static BitmapSource ThumbWork(string id, string diskKey, double scale, FaceProject snap)
        {
            var cached = CardCache.LoadThumb(id, diskKey);
            if (cached != null) return cached;
            if (snap == null) return null;
            var bmp = new FaceRenderer(snap).Render(0, scale).Image;   // заморожена
            CardCache.SaveThumb(id, diskKey, bmp);
            return bmp;
        }

        /// <summary>Вага картки: з кешу на диску, інакше збирається на копії проєкту. onSize — у потоці інтерфейсу.</summary>
        public WorkTicket Size(FaceProject p, string sizeKey, int rank, Action<int> onSize)
        {
            var t = NewTicket(rank);
            RunSize(p, sizeKey, t, onSize);
            return t;
        }

        async void RunSize(FaceProject p, string sizeKey, WorkTicket t, Action<int> onSize)
        {
            try
            {
                if (CardCache.TryGetSize(sizeKey, out var cachedSize)) { onSize(cachedSize); return; }
                long rev = p.Revision, mod = p.Meta.Modified.Ticks;
                var snap = p.CopyForWorker();
                int n = await FaceWorker.Run(() => snap.Compile().Item1.Length, WorkClass.Size, t);
                if (Stale(p, t, rev, mod)) return;
                CardCache.SetSize(sizeKey, n);
                onSize(n);
            }
            catch (OperationCanceledException) { }
            catch (Exception) { }
            finally { Done(t); }
        }
    }
}
