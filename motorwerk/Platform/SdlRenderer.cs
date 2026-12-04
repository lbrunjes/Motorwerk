using System.Numerics;
using SDL3;

namespace Motorwerk;

/// <summary>IRenderer on top of SDL_Renderer, SDL_image and SDL_ttf.</summary>
sealed class SdlRenderer(nint renderer, Font? defaultFont) : IRenderer, IDisposable
{
    public Font? DefaultFont { get; set; } = defaultFont;

    const int DebugGlyph = 8; // SDL_DEBUG_TEXT_FONT_CHARACTER_SIZE
    const int TextCacheLimit = 512;

    readonly Dictionary<(string Path, int Size), nint> fonts = [];
    readonly Dictionary<(nint Font, string Text, Color Color), (nint Texture, float W, float H)> textCache = [];
    readonly List<nint> textures = [];

    public void Clear(Color c)
    {
        SDL.SetRenderDrawColor(renderer, c.R, c.G, c.B, c.A);
        SDL.RenderClear(renderer);
    }

    public void FillRect(RectF r, Color c)
    {
        var rect = new SDL.FRect { X = r.X, Y = r.Y, W = r.W, H = r.H };
        SDL.SetRenderDrawColor(renderer, c.R, c.G, c.B, c.A);
        SDL.RenderFillRect(renderer, in rect);
    }

    public void StrokeRect(RectF r, Color c)
    {
        var rect = new SDL.FRect { X = r.X, Y = r.Y, W = r.W, H = r.H };
        SDL.SetRenderDrawColor(renderer, c.R, c.G, c.B, c.A);
        SDL.RenderRect(renderer, in rect);
    }

    public void DrawTexture(Texture t, RectF? source, RectF dest, float rotation = 0, bool flipX = false)
    {
        var dst = new SDL.FRect { X = dest.X, Y = dest.Y, W = dest.W, H = dest.H };
        var flip = flipX ? SDL.FlipMode.Horizontal : SDL.FlipMode.None;
        if (source is { } s)
        {
            var src = new SDL.FRect { X = s.X, Y = s.Y, W = s.W, H = s.H };
            SDL.RenderTextureRotated(renderer, t.Handle, in src, in dst, rotation, IntPtr.Zero, flip);
        }
        else
        {
            SDL.RenderTextureRotated(renderer, t.Handle, IntPtr.Zero, in dst, rotation, IntPtr.Zero, flip);
        }
    }

    public void DrawText(string text, Vector2 pos, Color color, float size = 16, Font? font = null)
    {
        if (text.Length == 0) return;
        var handle = OpenFont(font ?? DefaultFont, size);
        if (handle == 0)
        {
            var scale = size / DebugGlyph;
            SDL.SetRenderScale(renderer, scale, scale);
            SDL.SetRenderDrawColor(renderer, color.R, color.G, color.B, color.A);
            SDL.RenderDebugText(renderer, pos.X / scale, pos.Y / scale, text);
            SDL.SetRenderScale(renderer, 1, 1);
            return;
        }

        if (!textCache.TryGetValue((handle, text, color), out var entry))
        {
            if (textCache.Count >= TextCacheLimit)
            {
                foreach (var cached in textCache.Values) SDL.DestroyTexture(cached.Texture);
                textCache.Clear();
            }
            var surface = TTF.RenderTextBlended(handle, text, 0, new SDL.Color { R = color.R, G = color.G, B = color.B, A = color.A });
            if (surface == 0) return;
            var texture = SDL.CreateTextureFromSurface(renderer, surface);
            SDL.DestroySurface(surface);
            SDL.GetTextureSize(texture, out var w, out var h);
            textCache[(handle, text, color)] = entry = (texture, w, h);
        }
        var dst = new SDL.FRect { X = MathF.Round(pos.X), Y = MathF.Round(pos.Y), W = entry.W, H = entry.H };
        SDL.RenderTexture(renderer, entry.Texture, IntPtr.Zero, in dst);
    }

    public Vector2 MeasureText(string text, float size = 16, Font? font = null)
    {
        var handle = OpenFont(font ?? DefaultFont, size);
        if (handle == 0) return new Vector2(text.Length * size, size);
        TTF.GetStringSize(handle, text, 0, out var w, out var h);
        return new(w, h);
    }

    public Texture LoadTexture(string path)
    {
        var handle = Image.LoadTexture(renderer, path);
        if (handle == 0) throw new IOException($"Couldn't load image {path}: {SDL.GetError()}");
        SDL.SetTextureScaleMode(handle, SDL.ScaleMode.Nearest); // crisp pixel art
        SDL.GetTextureSize(handle, out var w, out var h);
        textures.Add(handle);
        return new(handle, (int)w, (int)h);
    }

    nint OpenFont(Font? font, float size)
    {
        if (font is null) return 0;
        var key = (font.Path, (int)MathF.Round(size));
        if (!fonts.TryGetValue(key, out var handle))
        {
            fonts[key] = handle = TTF.OpenFont(font.Path, key.Item2);
            if (handle == 0) Console.Error.WriteLine($"Couldn't open font {font.Path}: {SDL.GetError()}");
        }
        return handle;
    }

    public void Dispose()
    {
        foreach (var (texture, _, _) in textCache.Values) SDL.DestroyTexture(texture);
        foreach (var texture in textures) SDL.DestroyTexture(texture);
        foreach (var font in fonts.Values.Where(f => f != 0)) TTF.CloseFont(font);
        textCache.Clear();
        textures.Clear();
        fonts.Clear();
    }
}
