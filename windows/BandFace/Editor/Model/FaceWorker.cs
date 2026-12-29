// SPDX-License-Identifier: LicenseRef-BandFace
// Один довгоживучий STA-потік із чергою для всього, що малює й збирає поза потоком інтерфейсу: збирання .bin, мініатюри
// карток, розмір карток (як одна черга FacePreviews в iOS). Потік саме STA: малювання йде засобами WPF (FaceRenderer,
// RenderTargetBitmap, текст). Завдання працюють лише на КОПІЯХ проєкту (FaceProject.CopyForWorker); живий проєкт у фоні не чіпається.
// Результат малювання заморожений (Freeze) і безпечно переходить у потік інтерфейсу.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BandFace.Creator
{
    /// <summary>Вид роботи; менший номер — раніше</summary>
    enum WorkClass
    {
        /// <summary>Користувач чекає: встановлення, «Зберегти .bin», розмір у Інспекторі</summary>
        Compile = 0,
        /// <summary>Мініатюра картки</summary>
        Thumb = 1,
        /// <summary>Вага картки</summary>
        Size = 2,
    }

    /// <summary>Квиток запиту: його можна скасувати (картку прибрали, список перебудували), а ранг міняти, поки запит стоїть у черзі
    /// (картка, що на екрані, — менший ранг; прихована — від Hidden)</summary>
    sealed class WorkTicket
    {
        /// <summary>Ранги від цього значення — картки поза видимою областю</summary>
        public const int Hidden = 1000000;
        volatile bool cancelled;
        volatile int rank;
        public bool Cancelled => cancelled;
        public void Cancel() => cancelled = true;
        public int Rank { get => rank; set => rank = value; }
    }

    static class FaceWorker
    {
        sealed class Job
        {
            public WorkClass Class;
            public WorkTicket Ticket;
            public long Seq;
            public Action Run;
            public Action Cancel;
        }

        static readonly List<Job> jobs = new List<Job>();
        static readonly object gate = new object();
        static Thread worker;
        static long seq;

        /// <summary>Потік, у якому працюють завдання (для перевірок: має бути один і той самий)</summary>
        internal static Thread Worker { get { lock (gate) return worker; } }

        /// <summary>Виконати work у потоці черги. Скасований до початку квиток — завдання не виконується (Task скасовано).</summary>
        public static Task<T> Run<T>(Func<T> work, WorkClass cls = WorkClass.Compile, WorkTicket ticket = null)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var job = new Job
            {
                Class = cls,
                Ticket = ticket,
                Run = () =>
                {
                    try { done.SetResult(work()); }
                    catch (Exception ex) { done.SetException(ex); }
                },
                Cancel = () => done.TrySetCanceled(),
            };
            lock (gate)
            {
                if (worker == null)
                {
                    worker = new Thread(Loop)
                    {
                        IsBackground = true,        // не тримає процес після закриття вікна
                        Name = "BandFace worker",
                    };
                    try { worker.SetApartmentState(ApartmentState.STA); }
                    catch (PlatformNotSupportedException) { }   // не Windows (перевірки поза WPF)
                    worker.Start();
                }
                job.Seq = ++seq;
                jobs.Add(job);
                Monitor.Pulse(gate);
            }
            return done.Task;
        }

        static int Band(Job j) => j.Class == WorkClass.Compile ? 0 : (j.Ticket != null && j.Ticket.Rank >= WorkTicket.Hidden ? 2 : 1);

        /// <summary>Порядок: спершу те, чого чекає користувач; далі картки, що на екрані (за порядком у списку, мініатюра перед вагою),
        /// решта — теж за порядком</summary>
        static int Compare(Job a, Job b)
        {
            int ba = Band(a), bb = Band(b);
            if (ba != bb) return ba.CompareTo(bb);
            if (ba == 0) return a.Seq.CompareTo(b.Seq);
            int ra = a.Ticket?.Rank ?? 0, rb = b.Ticket?.Rank ?? 0;
            if (ra != rb) return ra.CompareTo(rb);
            if (a.Class != b.Class) return ((int)a.Class).CompareTo((int)b.Class);
            return a.Seq.CompareTo(b.Seq);
        }

        static void Loop()
        {
            while (true)
            {
                Job job = null;
                List<Job> dropped = null;
                lock (gate)
                {
                    while (true)
                    {
                        // скасовані запити не виконуються
                        for (int i = jobs.Count - 1; i >= 0; i--)
                            if (jobs[i].Ticket != null && jobs[i].Ticket.Cancelled)
                            {
                                if (dropped == null) dropped = new List<Job>();
                                dropped.Add(jobs[i]);
                                jobs.RemoveAt(i);
                            }
                        if (jobs.Count > 0 || dropped != null) break;
                        Monitor.Wait(gate);
                    }
                    if (jobs.Count > 0)
                    {
                        int best = 0;
                        for (int i = 1; i < jobs.Count; i++) if (Compare(jobs[i], jobs[best]) < 0) best = i;
                        job = jobs[best];
                        jobs.RemoveAt(best);
                    }
                }
                if (dropped != null) foreach (var d in dropped) d.Cancel();
                job?.Run();
            }
        }
    }

    /// <summary>Порядок обробки карток: що на екрані — першим, решта — за порядком у списку</summary>
    static class WorkOrder
    {
        /// <summary>Ранг запиту: номер у списку; для прихованих — з великим зсувом (див. WorkTicket.Hidden)</summary>
        public static int Rank(bool visible, int index) => visible ? index : WorkTicket.Hidden + index;

        /// <summary>Спершу елементи у видимій області (у порядку списку), далі решта (теж у порядку списку)</summary>
        public static List<T> VisibleFirst<T>(IList<T> items, Func<T, bool> visible)
        {
            var vis = new List<T>(); var rest = new List<T>();
            foreach (var it in items) (visible(it) ? vis : rest).Add(it);
            vis.AddRange(rest);
            return vis;
        }
    }
}
