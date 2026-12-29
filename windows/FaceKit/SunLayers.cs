// SPDX-License-Identifier: LicenseRef-BandFace
// «Схід і захід»: одна умова з точністю до хвилини задовга для браслета (перевірено: понад ~30 гілок не надійно),
// тому вона розрізана на короткі частини, які малюються одна поверх одної (перевірено на Band 11, тест 14).
// Нижній шар показує захід; кожна частина, коли її умова вірна, малює поверх свій блок.

using System;
using System.Collections.Generic;
using System.Linq;

namespace BandFace.Faces
{
    public static class SunLayers
    {
        public const int MaxBranches = 30;

        public sealed class Layer
        {
            /// <summary>true — частина показує схід, false — захід</summary>
            public bool Rise;
            /// <summary>Гілки (АБО) з листками (І): (джерело, операція, значення)</summary>
            public List<Tuple<string, string, int>[]> Branches;
        }

        public static List<Layer> Build()
        {
            const string H = "timeHour", M = "timeMinute";
            const string Rh = "weatherCurrentSunRiseHour", Rm = "weatherCurrentSunRiseMinute";
            const string Sh = "weatherCurrentSunSetHour", Sm = "weatherCurrentSunSetMinute";
            Func<string, string, int, Tuple<string, string, int>> L = Tuple.Create;
            var res = new List<Layer>();
            Action<bool, IEnumerable<Tuple<string, string, int>[]>> add = (rise, br) =>
            {
                var all = br.ToList();
                for (int i = 0; i < all.Count; i += MaxBranches)
                    res.Add(new Layer { Rise = rise, Branches = all.Skip(i).Take(MaxBranches).ToList() });
            };
            var morning = Enumerable.Range(2, 10).ToList();   // година сходу 2…11
            var evening = Enumerable.Range(13, 11).ToList();  // година заходу 13…23
            // ранок: хвилина менша за хвилину сходу — схід; години після сходу — захід; години до сходу — схід
            add(true, Enumerable.Range(1, 59).Select(m => new[] { L(M, "<", m), L(Rm, ">=", m), L(H, "<", 13) }));
            add(false, morning.Select(h => new[] { L(Rh, "==", h), L(H, ">=", h + 1) }));
            add(true, morning.Select(h => new[] { L(Rh, "==", h), L(H, "<", h) }));
            // вечір: хвилина не менша за хвилину заходу (від 13-ї) — схід; години до заходу — захід; після — схід
            add(true, Enumerable.Range(0, 60).Select(m => new[] { L(M, ">=", m), L(Sm, "<", m + 1), L(H, ">=", 13) }));
            add(false, evening.Select(h => new[] { L(Sh, "==", h), L(H, "<", h), L(H, ">=", 13) }));
            add(true, evening.Select(h => new[] { L(Sh, "==", h), L(H, ">=", h + 1) }));
            return res;
        }
    }
}
