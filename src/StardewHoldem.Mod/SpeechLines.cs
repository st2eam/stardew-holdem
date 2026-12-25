namespace StardewHoldem;

internal static class SpeechLines
{
    // A translator can suggest a preferred break for text without spaces.
    // Wide seats still get a single continuous line when it fits.
    internal static string[] Wrap(string text, float available, Func<string,float> measure)
    {
        int hint = text.IndexOf('\n');
        string single = hint < 0 ? text : text.Replace("\n","");
        if (measure(single) <= available) return new[] { single };
        if (hint > 0 && hint < single.Length)
            return new[] { single[..hint], single[hint..] };

        const string closing = "，。、！？：；…,.?!:;)]}」』）»ーっゃゅょッャュョ";
        const string opening = "([{「『（«¿¡";
        float best = float.MaxValue;
        int split = -1;
        for (int i=1; i<single.Length; i++)
        {
            // Keep Korean syllable blocks, apostrophes and Latin/Cyrillic words together.
            if (char.IsWhiteSpace(single[i]) || char.IsLowSurrogate(single[i])) continue;
            if (!char.IsWhiteSpace(single[i-1]) && !Cjk(single[i-1]) && !Cjk(single[i])) continue;
            string left = single[..i].TrimEnd(), right = single[i..];
            if (left.Length == 0 || closing.Contains(right[0]) || opening.Contains(left[^1])) continue;
            float cost = Math.Max(measure(left),measure(right));
            if (cost >= best) continue;
            best = cost;
            split = i;
        }
        return split < 0 ? new[] { single } : new[] { single[..split].TrimEnd(), single[split..] };
    }

    private static bool Cjk(char c) => c is >= '\u3000' and <= '\u9fff' or >= '\uff01' and <= '\uff60';
}
