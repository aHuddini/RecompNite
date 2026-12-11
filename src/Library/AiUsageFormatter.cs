using System.Collections.Generic;
using System.Linq;
using RecompNite.Catalog;
using RecompNite.Curated;

namespace RecompNite.Library
{
    public enum AiSource { NotStated, Developer, RecompLauncher, RecompNite, RecompHaven }

    public class AiUsage
    {
        public IReadOnlyList<string> Uses { get; set; } = new List<string>();
        public AiSource Source { get; set; }
        public string Note { get; set; }
        public string PillText { get; set; }
        public string Sentence { get; set; }
    }

    public static class AiUsageFormatter
    {
        public static AiUsage Describe(RlApp a, CuratedEntry c)
        {
            // the curated entry is RecompNite's own check and beats whatever the catalog says
            if (c?.Ai?.Uses != null)
            {
                var uses = c.Ai.Uses;
                return Build(uses, AiSource.RecompNite, c.Ai.Note, "checked by RecompNite");
            }

            // RecompHaven flags only substantial AI-generated code; its silence says nothing
            var haven = a?.Haven?.Ai == true;
            var ai = a?.Ai;
            if (ai?.Uses == null || ai.Uses.Count == 0)
                return haven ? Build(new List<string> { "code" }, AiSource.RecompHaven, null, "flagged by RecompHaven")
                    : new AiUsage { Source = AiSource.NotStated, PillText = "AI: not stated", Sentence = "AI use not stated" };

            var stated = string.Equals(ai.By, "developer", System.StringComparison.OrdinalIgnoreCase)
                ? Build(ai.Uses, AiSource.Developer, ai.Note, "stated by the developer")
                : Build(ai.Uses, AiSource.RecompLauncher, ai.Note, "flagged by RecompLauncher");
            if (haven && !ai.Uses.Any(u => string.Equals(u, "code", System.StringComparison.OrdinalIgnoreCase)))
                stated.Sentence += ". RecompHaven flags AI-generated code";
            return stated;
        }

        private static AiUsage Build(List<string> uses, AiSource source, string note, string by)
        {
            var list = string.Join(", ", uses);
            var none = uses.Count == 0;
            var sentence = none ? "No AI — " + by : "AI used for " + list + " — " + by;
            if (!string.IsNullOrWhiteSpace(note)) sentence += ". " + note.Trim();
            return new AiUsage
            {
                Uses = uses.ToList(),
                Source = source,
                Note = note,
                PillText = none ? "No AI" : "AI: " + list,
                Sentence = sentence
            };
        }
    }
}
