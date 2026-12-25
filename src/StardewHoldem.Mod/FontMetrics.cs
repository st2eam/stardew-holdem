using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework.Graphics;

namespace StardewHoldem;

internal static class FontMetrics
{
    // The same Korean glyphs use a 44px line height on the host and 28px on screen two.
    // Measure visible rows from the texture instead of relying on that nominal line height.
    private static readonly ConditionalWeakTable<SpriteFont,Dictionary<char,SpriteFont.Glyph>> Glyphs = new();

    internal static (float Center, int Height) Ink(SpriteFont font, string text)
    {
        var glyphs = Glyphs.GetValue(font, static f => f.GetGlyphs());
        int top = int.MaxValue, bottom = int.MinValue;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c)) continue;
            if (!glyphs.TryGetValue(c,out var glyph) &&
                (font.DefaultCharacter is not char fallback || !glyphs.TryGetValue(fallback,out glyph))) continue;
            top = Math.Min(top,glyph.Cropping.Y);
            bottom = Math.Max(bottom,glyph.Cropping.Y+glyph.BoundsInTexture.Height);
        }
        return bottom <= top ? (font.LineSpacing*.5f,font.LineSpacing) : ((top+bottom)*.5f,bottom-top);
    }
}
