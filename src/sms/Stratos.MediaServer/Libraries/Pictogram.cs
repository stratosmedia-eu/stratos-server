// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SkiaSharp;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Libraries;

/// <summary>
/// The pictogram of a library's default picture (LIB-08): one simple drawing per media type, and for video one per content
/// (films, series, home videos; a generic video glyph when the content is unknown). Drawn with Skia rectangles, circles, paths
/// and strokes only, so no font is needed: the server image has none.
/// </summary>
internal static class Pictogram
{
    /// <summary>Draws the pictogram of a media type into <paramref name="area"/>.</summary>
    /// <param name="canvas">The canvas to draw on.</param>
    /// <param name="mediaType">The media type.</param>
    /// <param name="content">The content of a video library; <c>null</c> otherwise.</param>
    /// <param name="area">The square the pictogram fills (its unit square is mapped onto it).</param>
    /// <param name="ink">The drawing colour.</param>
    /// <param name="accent">The colour of the cut-outs (the background).</param>
    public static void Draw(SKCanvas canvas, MediaType mediaType, LibraryContent? content, SKRect area, SKColor ink, SKColor accent)
    {
        using var fill = new SKPaint { Color = ink, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var cut = new SKPaint { Color = accent, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var line = new SKPaint { Color = ink, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeWidth = area.Width * 0.08f };
        var box = new Box(area);
        switch (mediaType)
        {
            case MediaType.Video when content == LibraryContent.Films:
                Film(canvas, box, fill, cut);
                break;
            case MediaType.Video when content == LibraryContent.Series:
                Television(canvas, box, fill, cut);
                break;
            case MediaType.Video when content == LibraryContent.HomeVideos:
                Camera(canvas, box, fill, cut);
                break;
            case MediaType.Music:
                Note(canvas, box, fill);
                break;
            case MediaType.Audiobook:
                Headphones(canvas, box, fill, line);
                break;
            case MediaType.Podcast:
                Microphone(canvas, box, fill, line);
                break;
            case MediaType.Ebook:
                Book(canvas, box, fill, cut);
                break;
            case MediaType.Comic:
                Bubble(canvas, box, fill, cut);
                break;
            case MediaType.Photo:
                Photo(canvas, box, fill, cut);
                break;
            default:
                Play(canvas, box, fill, cut);
                break;
        }
    }

    // A film frame: a body with sprocket holes along the top and the bottom, and a screen.
    private static void Film(SKCanvas canvas, Box box, SKPaint fill, SKPaint cut)
    {
        Rounded(canvas, box.R(0.08f, 0.2f, 0.92f, 0.8f), box, fill);
        for (var i = 0; i < 4; i++)
        {
            var x = 0.16f + i * 0.2f;
            canvas.DrawRect(box.R(x, 0.25f, x + 0.08f, 0.31f), cut);
            canvas.DrawRect(box.R(x, 0.69f, x + 0.08f, 0.75f), cut);
        }

        canvas.DrawRect(box.R(0.24f, 0.36f, 0.76f, 0.64f), cut);
    }

    // A television: a screen with a stand and a base.
    private static void Television(SKCanvas canvas, Box box, SKPaint fill, SKPaint cut)
    {
        Rounded(canvas, box.R(0.1f, 0.18f, 0.9f, 0.7f), box, fill);
        canvas.DrawRect(box.R(0.18f, 0.26f, 0.82f, 0.62f), cut);
        canvas.DrawRect(box.R(0.44f, 0.7f, 0.56f, 0.8f), fill);
        canvas.DrawRect(box.R(0.3f, 0.8f, 0.7f, 0.85f), fill);
    }

    // A camera: a body with a top bump and a lens.
    private static void Camera(SKCanvas canvas, Box box, SKPaint fill, SKPaint cut)
    {
        canvas.DrawRect(box.R(0.3f, 0.25f, 0.56f, 0.36f), fill);
        Rounded(canvas, box.R(0.12f, 0.34f, 0.88f, 0.74f), box, fill);
        canvas.DrawCircle(box.X(0.5f), box.Y(0.54f), box.Size(0.17f), fill);
        canvas.DrawCircle(box.X(0.5f), box.Y(0.54f), box.Size(0.09f), cut);
    }

    // The generic video glyph: a rounded screen with a play triangle.
    private static void Play(SKCanvas canvas, Box box, SKPaint fill, SKPaint cut)
    {
        Rounded(canvas, box.R(0.14f, 0.18f, 0.86f, 0.82f), box, fill);
        using var path = new SKPath();
        path.MoveTo(box.P(0.42f, 0.36f));
        path.LineTo(box.P(0.42f, 0.64f));
        path.LineTo(box.P(0.64f, 0.5f));
        path.Close();
        canvas.DrawPath(path, cut);
    }

    // A musical note: two heads, two stems and a beam.
    private static void Note(SKCanvas canvas, Box box, SKPaint fill)
    {
        canvas.DrawOval(box.R(0.2f, 0.6f, 0.48f, 0.82f), fill);
        canvas.DrawOval(box.R(0.52f, 0.5f, 0.8f, 0.72f), fill);
        canvas.DrawRect(box.R(0.44f, 0.2f, 0.5f, 0.7f), fill);
        canvas.DrawRect(box.R(0.76f, 0.1f, 0.82f, 0.6f), fill);
        using var beam = new SKPath();
        beam.MoveTo(box.P(0.44f, 0.2f));
        beam.LineTo(box.P(0.82f, 0.1f));
        beam.LineTo(box.P(0.82f, 0.2f));
        beam.LineTo(box.P(0.44f, 0.3f));
        beam.Close();
        canvas.DrawPath(beam, fill);
    }

    // Headphones: a band over the top and two ear cups.
    private static void Headphones(SKCanvas canvas, Box box, SKPaint fill, SKPaint line)
    {
        using var band = new SKPath();
        band.AddArc(box.R(0.2f, 0.2f, 0.8f, 0.8f), 180, 180);
        canvas.DrawPath(band, line);
        Rounded(canvas, box.R(0.14f, 0.5f, 0.32f, 0.8f), box, fill);
        Rounded(canvas, box.R(0.68f, 0.5f, 0.86f, 0.8f), box, fill);
    }

    // A microphone: a capsule, a holder, a stem and a base.
    private static void Microphone(SKCanvas canvas, Box box, SKPaint fill, SKPaint line)
    {
        canvas.DrawRoundRect(box.R(0.36f, 0.12f, 0.64f, 0.6f), box.Size(0.14f), box.Size(0.14f), fill);
        using var holder = new SKPath();
        holder.AddArc(box.R(0.24f, 0.3f, 0.76f, 0.8f), 0, 180);
        canvas.DrawPath(holder, line);
        canvas.DrawLine(box.P(0.5f, 0.8f), box.P(0.5f, 0.9f), line);
        canvas.DrawLine(box.P(0.36f, 0.9f), box.P(0.64f, 0.9f), line);
    }

    // An open book: two pages with a gap for the spine.
    private static void Book(SKCanvas canvas, Box box, SKPaint fill, SKPaint cut)
    {
        canvas.DrawPath(Page(box, 0.1f), fill);
        canvas.DrawPath(Page(box, 0.9f), fill);
        canvas.DrawRect(box.R(0.48f, 0.3f, 0.52f, 0.86f), cut);
    }

    // A speech bubble with a tail and three dots.
    private static void Bubble(SKCanvas canvas, Box box, SKPaint fill, SKPaint cut)
    {
        Rounded(canvas, box.R(0.12f, 0.16f, 0.88f, 0.7f), box, fill);
        using var tail = new SKPath();
        tail.MoveTo(box.P(0.28f, 0.64f));
        tail.LineTo(box.P(0.28f, 0.88f));
        tail.LineTo(box.P(0.5f, 0.68f));
        tail.Close();
        canvas.DrawPath(tail, fill);
        foreach (var x in new[] { 0.32f, 0.5f, 0.68f })
        {
            canvas.DrawCircle(box.X(x), box.Y(0.43f), box.Size(0.05f), cut);
        }
    }

    // A picture frame with a mountain and a sun.
    private static void Photo(SKCanvas canvas, Box box, SKPaint fill, SKPaint cut)
    {
        Rounded(canvas, box.R(0.12f, 0.2f, 0.88f, 0.8f), box, fill);
        using var hills = new SKPath();
        hills.MoveTo(box.P(0.2f, 0.7f));
        hills.LineTo(box.P(0.42f, 0.42f));
        hills.LineTo(box.P(0.56f, 0.58f));
        hills.LineTo(box.P(0.66f, 0.48f));
        hills.LineTo(box.P(0.8f, 0.7f));
        hills.Close();
        canvas.DrawPath(hills, cut);
        canvas.DrawCircle(box.X(0.7f), box.Y(0.36f), box.Size(0.07f), cut);
    }

    // One page of an open book: it runs from the spine (x = 0.5) out to the given outer edge.
    private static SKPath Page(Box box, float outer)
    {
        var path = new SKPath();
        path.MoveTo(box.P(0.5f, 0.3f));
        path.LineTo(box.P(outer, 0.22f));
        path.LineTo(box.P(outer, 0.78f));
        path.LineTo(box.P(0.5f, 0.86f));
        path.Close();
        return path;
    }

    private static void Rounded(SKCanvas canvas, SKRect rect, Box box, SKPaint paint) =>
        canvas.DrawRoundRect(rect, box.Size(0.06f), box.Size(0.06f), paint);

    // Maps the unit square onto the area.
    private sealed class Box(SKRect area)
    {
        public SKRect R(float left, float top, float right, float bottom) => new(X(left), Y(top), X(right), Y(bottom));

        public SKPoint P(float u, float v) => new(X(u), Y(v));

        public float X(float u) => area.Left + (u * area.Width);

        public float Y(float v) => area.Top + (v * area.Height);

        public float Size(float u) => u * area.Width;
    }
}
