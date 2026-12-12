using System.Collections.Generic;

namespace BandFace.Faces
{
    /// <summary>Ваги тексту браслета (DataItemText), які Band 10 реально розрізняє.
    /// Перевірено на браслеті 12.12.2026 (test-fonts-all, BAND_TESTS.md).</summary>
    public static class BandFontRules
    {
        /// <summary>Ваги для вибору: у misans справжніх накреслень два (звичайне й demibold); misanslatin і notosans ваг не розрізняють.</summary>
        public static string[] WorkingWeights(string fontId)
        {
            switch ((fontId ?? "misans").ToLowerInvariant())
            {
                case "misans": return new[] { "regular", "demibold" };
                case "misanslatin":
                case "notosans": return new[] { "regular" };
                default: return System.Linq.Enumerable.ToArray(FaceCatalog.FontWeights);
            }
        }

        /// <summary>Як браслет насправді малює вагу. Broken: misans + semibold — браслет губить шрифт
        /// (малий розмір ≈18 px, кирилиця порожніми рамками). Збережена вага файла не змінюється.</summary>
        public static (string Weight, bool Broken) Effective(string fontId, string weight)
        {
            var w = (weight ?? "regular").ToLowerInvariant();
            switch ((fontId ?? "misans").ToLowerInvariant())
            {
                case "misans":
                    if (w == "demibold") return ("demibold", false);
                    if (w == "semibold") return ("regular", true);
                    return ("regular", false);
                case "misanslatin":
                case "notosans": return ("regular", false);
                default: return (w, false);
            }
        }
    }
}
