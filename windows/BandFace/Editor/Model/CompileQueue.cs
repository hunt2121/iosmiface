// SPDX-License-Identifier: MIT
// Одна довгоживуча черга для збирання .bin поза потоком інтерфейсу. Збирання малює превʼю засобами WPF (FaceRenderer,
// RenderTargetBitmap, текст), тому потік має бути STA, а не з пулу (Task.Run). Завдання виконуються по черзі
// і лише на КОПІЯХ проєкту (FaceProject.CopyForCompile): живий проєкт у фоні не чіпається.

using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace BandFace.Creator
{
    static class CompileQueue
    {
        static readonly BlockingCollection<Action> jobs = new BlockingCollection<Action>();
        static readonly object gate = new object();
        static Thread worker;

        /// <summary>Виконати work у потоці збирання; результат (або помилка) повертається завданням</summary>
        public static Task<T> Run<T>(Func<T> work)
        {
            Start();
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            jobs.Add(() =>
            {
                try { done.SetResult(work()); }
                catch (Exception ex) { done.SetException(ex); }
            });
            return done.Task;
        }

        static void Start()
        {
            lock (gate)
            {
                if (worker != null) return;
                worker = new Thread(() => { foreach (var job in jobs.GetConsumingEnumerable()) job(); })
                {
                    IsBackground = true,        // не тримає процес після закриття вікна
                    Name = "BandFace compile",
                };
                try { worker.SetApartmentState(ApartmentState.STA); }
                catch (PlatformNotSupportedException) { }   // не Windows (перевірки поза WPF): там WPF-малювання й так недоступне
                worker.Start();
            }
        }
    }
}
