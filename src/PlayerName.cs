using System.Text;

namespace QuasiTrade
{
    /// <summary>Makes a Steam name safe to show. Players can put anything in theirs.</summary>
    public static class PlayerName
    {
        public const int MaxLength = 28;

        public static string Clean(string name)
        {
            var result = new StringBuilder();
            foreach (char c in name ?? "")
            {
                if (result.Length == MaxLength)
                {
                    // Don't cut a two-part character, such as an emoji, in half.
                    if (char.IsHighSurrogate(result[result.Length - 1])) result.Length--;
                    result.Append("...");
                    break;
                }
                if (char.IsControl(c)) continue;
                // The game's text treats <...> as formatting, which could hide or resize text.
                result.Append(c == '<' ? '(' : c == '>' ? ')' : c);
            }
            string clean = result.ToString().Trim();
            return clean.Length == 0 ? "Unnamed player" : clean;
        }
    }
}
