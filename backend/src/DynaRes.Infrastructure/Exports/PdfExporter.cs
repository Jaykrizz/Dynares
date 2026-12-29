using System.Text;
using DynaRes.Application.Exports;
using DynaRes.Application.Templates;
using SkiaSharp;

namespace DynaRes.Infrastructure.Exports;

public sealed class PdfExporter : IResumeExporter
{
    public ExportFormat Format => ExportFormat.Pdf;

    public byte[] Export(ResumeDocument document, string title)
    {
        using var layout = new Layout(document);
        var pages = layout.Paginate();

        using var stream = new MemoryStream();
        var metadata = new SKDocumentPdfMetadata
        {
            Title = ExportText.Clean(title),
            Creator = "DynaRes",
            Producer = "DynaRes",
            RasterDpi = 72,
        };
        using (var pdf = SKDocument.CreatePdf(stream, metadata))
        {
            foreach (var page in pages)
            {
                var canvas = pdf.BeginPage(layout.PageWidth, layout.PageHeight);
                canvas.Clear(SKColors.White);
                foreach (var (row, y) in page)
                {
                    row.Draw(canvas, layout.Margin, y);
                }

                pdf.EndPage();
            }

            pdf.Close();
        }

        return stream.ToArray();
    }

    private sealed record Span(string Text, SKFont Font, SKColor Color, bool Bold, string? Link = null);

    private sealed record Piece(string Text, SKFont Font, SKColor Color, float X, float Width, string? Link);

    private sealed class Row
    {
        public float Height { get; set; }
        public List<Action<SKCanvas, float, float>> Ops { get; } = [];

        public void Draw(SKCanvas canvas, float x, float y)
        {
            foreach (var op in Ops)
            {
                op(canvas, x, y);
            }
        }
    }

    private sealed class Block
    {
        public float Before { get; set; }
        public bool KeepWithNext { get; set; }
        public bool Splittable { get; set; }
        public List<Row> Rows { get; } = [];
        public float Height => Rows.Sum(r => r.Height);
    }

    private sealed class Layout : IDisposable
    {
        private const float PtPerMm = 72f / 25.4f;

        private readonly ResumeDocument _doc;
        private readonly ResolvedStyle _style;
        private readonly TemplateLayout _layout;
        private readonly Dictionary<(SKTypeface, float), SKFont> _fonts = [];
        private readonly float _em;
        private readonly float _width;
        private readonly float _innerHeight;
        private readonly SKColor _text = SKColor.Parse(TemplateCatalog.Data.TextColor);
        private readonly SKColor _muted = SKColor.Parse(TemplateCatalog.Data.MutedColor);
        private readonly SKColor _accent;
        private readonly SKColor _heading;

        public float PageWidth { get; }
        public float PageHeight { get; }
        public float Margin { get; }

        public Layout(ResumeDocument doc)
        {
            _doc = doc;
            _style = doc.Style;
            _layout = doc.Layout;
            var page = TemplateCatalog.Data.PageSizes[_style.PageSize];
            PageWidth = (float)page.WidthMm * PtPerMm;
            PageHeight = (float)page.HeightMm * PtPerMm;
            Margin = (float)_style.MarginMm * PtPerMm;
            _width = PageWidth - 2 * Margin;
            _innerHeight = PageHeight - 2 * Margin;
            _em = (float)_style.FontSize;
            _accent = SKColor.Parse(_style.AccentColor);
            _heading = SKColor.Parse(ExportText.HeadingColor(doc));
        }

        public void Dispose()
        {
            foreach (var font in _fonts.Values)
            {
                font.Dispose();
            }
        }

        public List<List<(Row Row, float Y)>> Paginate()
        {
            var blocks = BuildBlocks();
            var pages = new List<List<(Row, float)>> { new() };
            var used = 0f;

            void NewPage()
            {
                pages.Add([]);
                used = 0;
            }

            for (var i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                var before = used > 0 ? block.Before : 0;
                var room = _innerHeight - used;
                var height = before + block.Height;

                if (used > 0)
                {
                    if (height <= room)
                    {
                        if (block.KeepWithNext)
                        {
                            var group = height;
                            for (var j = i + 1; j < blocks.Count; j++)
                            {
                                var next = blocks[j];
                                var nextHeight = next.Before + next.Height;
                                group += next.Splittable ? Math.Min(nextHeight, _innerHeight * 0.2f) : nextHeight;
                                if (!next.KeepWithNext)
                                {
                                    break;
                                }
                            }

                            if (group > room && group <= _innerHeight)
                            {
                                NewPage();
                                before = 0;
                            }
                        }
                    }
                    else if (!block.Splittable || room <= _innerHeight * 0.15f)
                    {
                        NewPage();
                        before = 0;
                    }
                }

                used += before;
                foreach (var row in block.Rows)
                {
                    if (used > 0 && used + row.Height > _innerHeight)
                    {
                        NewPage();
                    }

                    pages[^1].Add((row, Margin + used));
                    used += row.Height;
                }
            }

            return pages;
        }

        private List<Block> BuildBlocks()
        {
            var result = new List<Block>();
            var source = _doc.Blocks;
            for (var i = 0; i < source.Count; i++)
            {
                var b = source[i];
                var previous = i > 0 ? source[i - 1] : null;
                var next = i + 1 < source.Count ? source[i + 1] : null;
                var block = Build(b, previous, next);
                if (_layout.HeaderRule && ExportText.IsHeader(b) && (next is null || !ExportText.IsHeader(next)))
                {
                    block.Rows.Add(Rule(_accent, 1.5f, _em * 0.8f, 0));
                }

                if (block.Rows.Count > 0)
                {
                    result.Add(block);
                }
            }

            return result;
        }

        private Block Build(DocumentBlock b, DocumentBlock? previous, DocumentBlock? next)
        {
            var center = _layout.HeaderAlign == "center";
            var text = ExportText.Clean(b.Text);
            switch (b.Kind)
            {
                case BlockKinds.Name:
                    return TextBlock(0, [S(text, true, _accent, _em * (float)_layout.NameScale)], center: center, keep: true, lineHeight: 1.15f);
                case BlockKinds.Headline:
                    return TextBlock(_em * 0.2f, [S(text, false, _muted, _em * 1.15f)], center: center, keep: true);
                case BlockKinds.Contact:
                    return TextBlock(_em * 0.4f, [S(string.Join(ExportText.ContactSeparator, b.Items!.Select(ExportText.Clean)), false, _muted)], center: center, split: true);
                case BlockKinds.Heading:
                {
                    var size = _em * (float)_layout.HeadingScale;
                    var block = TextBlock((float)_style.SectionSpacing, [S(ExportText.Heading(_doc, b), true, _heading, size)], keep: true);
                    block.Rows.Add(_layout.HeadingRule ? Rule(_heading, 0.75f, size * 0.15f, _em * 0.4f) : new Row { Height = _em * 0.4f });
                    return block;
                }
                case BlockKinds.Entry:
                    return Entry(b, previous?.Kind == BlockKinds.Heading ? 0 : _em * 0.55f, next);
                case BlockKinds.Bullet:
                {
                    var indent = _em * 1.1f;
                    var block = TextBlock(_em * 0.15f, [S(text)], indent: indent, split: true);
                    var bullet = S("•");
                    var font = bullet.Font;
                    var baseline = Baseline(font, LineHeight(font));
                    block.Rows[0].Ops.Insert(0, (c, x, y) => DrawText(c, "•", x + _em * 0.2f, y + baseline, font, _text));
                    return block;
                }
                case BlockKinds.Tags:
                    return _layout.TagStyle == "chips"
                        ? Chips(b.Items!.Select(ExportText.Clean).ToList())
                        : TextBlock(_em * 0.25f, [S(string.Join(", ", b.Items!.Select(ExportText.Clean)))], split: true);
                case BlockKinds.Field:
                {
                    var spans = new List<Span>();
                    if (b.Secondary is not null)
                    {
                        spans.Add(S(ExportText.Clean(b.Secondary) + ":", true));
                        spans.Add(S(" "));
                    }

                    spans.Add(S(text));
                    return TextBlock(_em * 0.25f, spans, split: true);
                }
                default:
                    return TextBlock(_em * 0.25f, [S(text)], split: true);
            }
        }

        private Block Entry(DocumentBlock b, float before, DocumentBlock? next)
        {
            var title = ExportText.Clean(b.Text);
            var secondary = ExportText.Clean(b.Secondary);
            var meta = ExportText.Clean(b.Meta);
            var url = ExportText.Clean(b.Url);
            var stacked = _layout.EntryLayout == "stacked";
            var block = new Block { Before = before, KeepWithNext = next is not null };

            var main = new List<Span>();
            if (title.Length > 0)
            {
                main.Add(S(title, true));
            }

            if (secondary.Length > 0 && !stacked)
            {
                main.Add(S(title.Length > 0 ? ", " + secondary : secondary));
            }

            var metaSpan = meta.Length > 0 ? S(meta, false, _muted) : null;
            var metaWidth = metaSpan is null ? 0 : Measure(metaSpan, meta);
            var sideBySide = metaSpan is not null && metaWidth < _width * 0.45f;
            var mainWidth = sideBySide ? _width - metaWidth - _em : _width;

            var rows = Lines(main, mainWidth, 0, false, null);
            if (stacked && secondary.Length > 0)
            {
                rows.AddRange(Lines([S(secondary, true, _accent)], mainWidth, 0, false, null));
            }

            if (sideBySide)
            {
                if (rows.Count == 0)
                {
                    rows.Add(new Row { Height = LineHeight(metaSpan!.Font) });
                }

                var pieces = Pieces(metaSpan!, meta, 0);
                var lineHeight = LineHeight(metaSpan!.Font);
                var baseline = Baseline(metaSpan.Font, lineHeight);
                rows[0].Ops.Add((c, x, y) => DrawPieces(c, pieces, x + _width - metaWidth, y, baseline, lineHeight));
            }
            else if (metaSpan is not null)
            {
                rows.AddRange(Lines([metaSpan], _width, 0, false, null));
            }

            if (url.Length > 0)
            {
                rows.AddRange(Lines([S(url, false, _accent) with { Link = ExportText.WebLink(url)?.AbsoluteUri }], _width, 0, false, null));
            }

            block.Rows.AddRange(rows);
            return block;
        }

        private Block Chips(List<string> items)
        {
            var block = new Block { Before = _em * 0.25f, Splittable = true };
            var padX = _em * 0.5f;
            var gap = _em * 0.3f;
            var font = Font(false, _em);
            var lineHeight = LineHeight(font);
            var baseline = Baseline(font, lineHeight);
            Row? row = null;
            var x = 0f;
            foreach (var item in items)
            {
                var span = S(item);
                var width = Measure(span, item) + 2 * padX;
                if (width > _width)
                {
                    block.Rows.AddRange(Lines([span], _width, 0, false, null));
                    row = null;
                    continue;
                }

                if (row is null || x + width > _width)
                {
                    row = new Row { Height = lineHeight + gap };
                    block.Rows.Add(row);
                    x = 0;
                }

                var left = x;
                var pieces = Pieces(span, item, padX);
                row.Ops.Add((c, ox, oy) =>
                {
                    using var paint = new SKPaint { Color = _accent, Style = SKPaintStyle.Stroke, StrokeWidth = 0.75f, IsAntialias = true };
                    c.DrawRoundRect(new SKRect(ox + left, oy, ox + left + width, oy + lineHeight), _em * 0.3f, _em * 0.3f, paint);
                    DrawPieces(c, pieces, ox + left, oy, baseline, lineHeight);
                });
                x += width + gap;
            }

            return block;
        }

        private Block TextBlock(float before, List<Span> spans, float indent = 0, bool center = false, bool keep = false, bool split = false, float? lineHeight = null)
        {
            var block = new Block { Before = before, KeepWithNext = keep, Splittable = split };
            block.Rows.AddRange(Lines(spans, _width - indent, indent, center, lineHeight));
            return block;
        }

        private List<Row> Lines(List<Span> spans, float width, float indent, bool center, float? lineFactor)
        {
            var rows = new List<Row>();
            if (spans.Count == 0)
            {
                return rows;
            }

            var largest = spans.MaxBy(s => s.Font.Size)!.Font;
            var lineHeight = lineFactor is { } f ? largest.Size * f : LineHeight(largest);
            var baseline = Baseline(largest, lineHeight);

            var current = new List<Piece>();
            var x = 0f;

            void Flush()
            {
                if (current.Count == 0)
                {
                    return;
                }

                var pieces = Merge(current);
                var lineWidth = pieces[^1].X + pieces[^1].Width;
                var offset = indent + (center ? Math.Max(0, (width - lineWidth) / 2) : 0);
                var row = new Row { Height = lineHeight };
                row.Ops.Add((c, ox, oy) => DrawPieces(c, pieces, ox + offset, oy, baseline, lineHeight));
                rows.Add(row);
                current = [];
                x = 0;
            }

            foreach (var (span, token, space) in Tokens(spans))
            {
                var w = Measure(span, token);
                if (space)
                {
                    if (current.Count > 0)
                    {
                        current.AddRange(Pieces(span, token, x));
                        x += w;
                    }

                    continue;
                }

                if (x + w > width && current.Count > 0)
                {
                    TrimTrailingSpaces(current);
                    Flush();
                }

                if (w <= width)
                {
                    current.AddRange(Pieces(span, token, x));
                    x += w;
                    continue;
                }

                // A single word wider than the line, such as a long URL.
                var rest = token;
                while (rest.Length > 0)
                {
                    var take = Fit(span, rest, width - x);
                    if (take == 0)
                    {
                        Flush();
                        take = Math.Max(1, Fit(span, rest, width));
                    }

                    var part = rest[..take];
                    current.AddRange(Pieces(span, part, x));
                    x += Measure(span, part);
                    rest = rest[take..];
                    if (rest.Length > 0)
                    {
                        Flush();
                    }
                }
            }

            TrimTrailingSpaces(current);
            Flush();
            return rows;
        }

        private static void TrimTrailingSpaces(List<Piece> pieces)
        {
            while (pieces.Count > 0 && string.IsNullOrWhiteSpace(pieces[^1].Text))
            {
                pieces.RemoveAt(pieces.Count - 1);
            }
        }

        private static List<Piece> Merge(List<Piece> pieces)
        {
            var merged = new List<Piece>();
            foreach (var piece in pieces)
            {
                if (merged.Count > 0 && merged[^1] is var last && last.Font == piece.Font && last.Color == piece.Color && last.Link == piece.Link)
                {
                    merged[^1] = last with { Text = last.Text + piece.Text, Width = last.Width + piece.Width };
                }
                else
                {
                    merged.Add(piece);
                }
            }

            return merged;
        }

        private static IEnumerable<(Span Span, string Token, bool Space)> Tokens(List<Span> spans)
        {
            foreach (var span in spans)
            {
                var text = span.Text;
                var start = 0;
                while (start < text.Length)
                {
                    var space = text[start] == ' ';
                    var end = start + 1;
                    while (end < text.Length && (text[end] == ' ') == space)
                    {
                        end++;
                    }

                    yield return (span, text[start..end], space);
                    start = end;
                }
            }
        }

        private int Fit(Span span, string text, float width)
        {
            var lo = 0;
            var hi = text.Length;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (Measure(span, text[..mid]) <= width)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            if (lo > 0 && lo < text.Length && char.IsHighSurrogate(text[lo - 1]))
            {
                lo--;
            }

            return lo;
        }

        private Row Rule(SKColor color, float thickness, float above, float below)
        {
            var row = new Row { Height = above + thickness + below };
            row.Ops.Add((c, x, y) =>
            {
                using var paint = new SKPaint { Color = color, StrokeWidth = thickness, IsAntialias = true };
                var ly = y + above + thickness / 2;
                c.DrawLine(x, ly, x + _width, ly, paint);
            });
            return row;
        }

        private Span S(string text, bool bold = false, SKColor? color = null, float? size = null) =>
            new(text, Font(bold, size ?? _em), color ?? _text, bold);

        private SKFont Font(bool bold, float size) => Font(ResumeFonts.Get(_style.Font, bold), size);

        private SKFont Font(SKTypeface typeface, float size)
        {
            if (!_fonts.TryGetValue((typeface, size), out var font))
            {
                font = new SKFont(typeface, size) { Subpixel = true, LinearMetrics = true };
                _fonts[(typeface, size)] = font;
            }

            return font;
        }

        private float LineHeight(SKFont font) => font.Size * (float)_style.LineHeight;

        private static float Baseline(SKFont font, float lineHeight)
        {
            var m = font.Metrics;
            var glyphHeight = m.Descent - m.Ascent;
            return (lineHeight - glyphHeight) / 2 - m.Ascent;
        }

        private float Measure(Span span, string text) => Pieces(span, text, 0).Sum(p => p.Width);

        /// <summary>Splits text into runs, using the fallback font for characters the main font lacks.</summary>
        private List<Piece> Pieces(Span span, string text, float x)
        {
            var pieces = new List<Piece>();
            var primary = span.Font;
            if (primary.ContainsGlyphs(text))
            {
                pieces.Add(new Piece(text, primary, span.Color, x, primary.MeasureText(text), span.Link));
                return pieces;
            }

            var fallback = Font(ResumeFonts.Fallback(span.Bold), primary.Size);
            var buffer = new StringBuilder();
            SKFont? current = null;
            foreach (var rune in text.EnumerateRunes())
            {
                var font = primary.ContainsGlyph(rune.Value) || !fallback.ContainsGlyph(rune.Value) ? primary : fallback;
                if (current is not null && font != current)
                {
                    Add();
                }

                current = font;
                buffer.Append(rune.ToString());
            }

            if (current is not null)
            {
                Add();
            }

            return pieces;

            void Add()
            {
                var s = buffer.ToString();
                var w = current!.MeasureText(s);
                pieces.Add(new Piece(s, current, span.Color, x, w, span.Link));
                x += w;
                buffer.Clear();
            }
        }

        private static void DrawPieces(SKCanvas canvas, List<Piece> pieces, float x, float y, float baseline, float lineHeight)
        {
            foreach (var p in pieces)
            {
                DrawText(canvas, p.Text, x + p.X, y + baseline, p.Font, p.Color);
                if (p.Link is not null)
                {
                    canvas.DrawUrlAnnotation(new SKRect(x + p.X, y, x + p.X + p.Width, y + lineHeight), p.Link);
                }
            }
        }

        private static void DrawText(SKCanvas canvas, string text, float x, float y, SKFont font, SKColor color)
        {
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
        }
    }
}
