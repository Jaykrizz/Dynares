using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using DynaRes.Application.Exports;
using DynaRes.Application.Templates;

namespace DynaRes.Infrastructure.Exports;

public sealed class DocxExporter : IResumeExporter
{
    private const int BulletNumberingId = 1;

    public ExportFormat Format => ExportFormat.Docx;

    public byte[] Export(ResumeDocument document, string title)
    {
        using var stream = new MemoryStream();
        using (var package = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            package.PackageProperties.Title = ExportText.Clean(title);
            package.PackageProperties.Creator = "DynaRes";
            var main = package.AddMainDocumentPart();
            var writer = new Writer(document, main);
            main.AddNewPart<StyleDefinitionsPart>().Styles = writer.Styles();
            main.AddNewPart<NumberingDefinitionsPart>().Numbering = writer.Numbering();
            var settings = new Settings();
            EmbedFont(main, settings, document.Style.Font);
            settings.Append(new Compatibility(new CompatibilitySetting
            {
                Name = CompatSettingNameValues.CompatibilityMode,
                Uri = "http://schemas.microsoft.com/office/word",
                Val = "15",
            }));
            main.AddNewPart<DocumentSettingsPart>().Settings = settings;
            main.Document = new Document(writer.Body());
        }

        return stream.ToArray();
    }

    /// <summary>Records the font and, for fonts most computers lack, embeds it so Word shows the chosen style.</summary>
    private static void EmbedFont(MainDocumentPart main, Settings settings, string fontKey)
    {
        var font = TemplateCatalog.Data.Fonts[fontKey];
        var table = main.AddNewPart<FontTablePart>();
        var entry = new Font(
            new FontFamily
            {
                Val = font.Category switch
                {
                    "Serif" => FontFamilyValues.Roman,
                    "Monospace" => FontFamilyValues.Modern,
                    _ => FontFamilyValues.Swiss,
                },
            },
            new Pitch { Val = font.Category == "Monospace" ? FontPitchValues.Fixed : FontPitchValues.Variable })
        {
            Name = font.DocumentFont,
        };

        if (font.EmbedInDocx)
        {
            var (regularId, regularKey) = AddFontPart(table, ResumeFonts.Bytes(fontKey, false));
            var (boldId, boldKey) = AddFontPart(table, ResumeFonts.Bytes(fontKey, true));
            entry.Append(new EmbedRegularFont { Id = regularId, FontKey = regularKey }, new EmbedBoldFont { Id = boldId, FontKey = boldKey });
            settings.Append(new EmbedTrueTypeFonts());
        }

        table.Fonts = new Fonts(entry);
    }

    private static (string Id, string Key) AddFontPart(FontTablePart table, byte[] data)
    {
        var guid = Guid.NewGuid().ToString("D").ToUpperInvariant();
        // Word obfuscates the first 32 bytes with the GUID's bytes in reverse order.
        var key = Convert.FromHexString(guid.Replace("-", "", StringComparison.Ordinal));
        Array.Reverse(key);
        for (var i = 0; i < 32; i++)
        {
            data[i] ^= key[i % 16];
        }

        var part = table.AddFontPart(FontPartType.FontOdttf);
        using var stream = new MemoryStream(data);
        part.FeedData(stream);
        return (table.GetIdOfPart(part), $"{{{guid}}}");
    }

    private sealed class Writer(ResumeDocument doc, MainDocumentPart main)
    {
        private readonly ResolvedStyle _style = doc.Style;
        private readonly TemplateLayout _layout = doc.Layout;
        private readonly string _font = TemplateCatalog.Data.Fonts[doc.Style.Font].DocumentFont;
        private readonly string _text = TemplateCatalog.Data.TextColor;
        private readonly string _muted = TemplateCatalog.Data.MutedColor;
        private readonly DynaRes.Application.Templates.PageSize _page = TemplateCatalog.Data.PageSizes[doc.Style.PageSize];

        private int ContentWidth => Twips(_page.WidthMm) - 2 * Twips(_style.MarginMm);

        private static int Twips(double mm) => (int)Math.Round(mm / 25.4 * 1440);

        private static string Pt(double points) => ((int)Math.Round(points * 20)).ToString();

        private static string Hex(string color) => color.TrimStart('#');

        private static string HalfPoints(double points) => ((int)Math.Round(points * 2)).ToString();

        public Styles Styles() => new(
            new DocDefaults(
                new RunPropertiesDefault(new RunPropertiesBaseStyle(
                    new RunFonts { Ascii = _font, HighAnsi = _font, ComplexScript = _font, EastAsia = _font },
                    new Color { Val = Hex(_text) },
                    new FontSize { Val = HalfPoints(_style.FontSize) },
                    new FontSizeComplexScript { Val = HalfPoints(_style.FontSize) })),
                new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(
                    new SpacingBetweenLines
                    {
                        Before = "0",
                        After = "0",
                        Line = ((int)Math.Round(_style.LineHeight * 240)).ToString(),
                        LineRule = LineSpacingRuleValues.Auto,
                    }))),
            new Style(new StyleName { Val = "Normal" }, new PrimaryStyle())
            {
                Type = StyleValues.Paragraph,
                StyleId = "Normal",
                Default = true,
            },
            HeadingStyle("Title", "Title", null),
            HeadingStyle("Heading1", "heading 1", 0),
            HeadingStyle("Heading2", "heading 2", 1));

        private static Style HeadingStyle(string id, string name, int? outline)
        {
            var style = new Style(new StyleName { Val = name }, new BasedOn { Val = "Normal" }, new NextParagraphStyle { Val = "Normal" }, new PrimaryStyle())
            {
                Type = StyleValues.Paragraph,
                StyleId = id,
            };
            var props = new StyleParagraphProperties(new KeepNext());
            if (outline is { } level)
            {
                props.Append(new OutlineLevel { Val = level });
            }

            style.Append(props);
            return style;
        }

        public Numbering Numbering()
        {
            var indent = (int)Math.Round(_style.FontSize * 1.1 * 20);
            var hang = (int)Math.Round(_style.FontSize * 0.9 * 20);
            var level = new Level(
                new StartNumberingValue { Val = 1 },
                new NumberingFormat { Val = NumberFormatValues.Bullet },
                new LevelText { Val = "•" },
                new LevelJustification { Val = LevelJustificationValues.Left },
                new PreviousParagraphProperties(new Indentation { Left = indent.ToString(), Hanging = hang.ToString() }),
                new NumberingSymbolRunProperties(new RunFonts { Ascii = _font, HighAnsi = _font, Hint = FontTypeHintValues.Default }))
            {
                LevelIndex = 0,
            };
            return new Numbering(
                new AbstractNum(new MultiLevelType { Val = MultiLevelValues.SingleLevel }, level) { AbstractNumberId = 0 },
                new NumberingInstance(new AbstractNumId { Val = 0 }) { NumberID = BulletNumberingId });
        }

        public Body Body()
        {
            var body = new Body();
            var blocks = doc.Blocks;
            for (var i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                var previous = i > 0 ? blocks[i - 1] : null;
                var next = i + 1 < blocks.Count ? blocks[i + 1] : null;
                var headerEnd = ExportText.IsHeader(block) && (next is null || !ExportText.IsHeader(next));
                foreach (var paragraph in Render(block, previous, next))
                {
                    if (headerEnd && _layout.HeaderRule)
                    {
                        AddRule(paragraph, _style.AccentColor, 12, (int)Math.Round(_style.FontSize * 0.8));
                    }

                    ApplyLineHeight(paragraph);
                    body.Append(paragraph);
                }
            }

            if (blocks.Count == 0)
            {
                body.Append(new Paragraph());
            }

            var margin = Twips(_style.MarginMm);
            body.Append(new SectionProperties(
                new DocumentFormat.OpenXml.Wordprocessing.PageSize { Width = (uint)Twips(_page.WidthMm), Height = (uint)Twips(_page.HeightMm) },
                new PageMargin { Top = margin, Bottom = margin, Left = (uint)margin, Right = (uint)margin, Header = 0, Footer = 0, Gutter = 0 }));
            return body;
        }

        private IEnumerable<Paragraph> Render(DocumentBlock b, DocumentBlock? previous, DocumentBlock? next)
        {
            var em = _style.FontSize;
            var headerAlign = _layout.HeaderAlign == "center" ? JustificationValues.Center : JustificationValues.Left;
            var text = ExportText.Clean(b.Text);

            switch (b.Kind)
            {
                case BlockKinds.Name:
                    yield return Para("Title", 0, headerAlign, keepNext: true,
                        Run(text, bold: true, color: _style.AccentColor, size: em * _layout.NameScale));
                    break;
                case BlockKinds.Headline:
                    yield return Para(null, em * 0.2, headerAlign, keepNext: true, Run(text, color: _muted, size: em * 1.15));
                    break;
                case BlockKinds.Contact:
                    yield return Para(null, em * 0.4, headerAlign, keepNext: false,
                        Run(string.Join(ExportText.ContactSeparator, b.Items!.Select(ExportText.Clean)), color: _muted));
                    break;
                case BlockKinds.Heading:
                {
                    var color = ExportText.HeadingColor(doc);
                    var p = Para("Heading1", _style.SectionSpacing, null, keepNext: true,
                        Run(ExportText.Heading(doc, b), bold: true, color: color, size: em * _layout.HeadingScale));
                    p.ParagraphProperties!.SpacingBetweenLines!.After = Pt(em * 0.4);
                    if (_layout.HeadingRule)
                    {
                        AddRule(p, color, 6, 1);
                    }

                    yield return p;
                    break;
                }
                case BlockKinds.Entry:
                    foreach (var p in Entry(b, previous?.Kind == BlockKinds.Heading ? 0 : em * 0.55, next))
                    {
                        yield return p;
                    }

                    break;
                case BlockKinds.Bullet:
                {
                    var p = Para(null, em * 0.15, null, keepNext: false, Run(text));
                    p.ParagraphProperties!.AddChild(new NumberingProperties(new NumberingLevelReference { Val = 0 }, new NumberingId { Val = BulletNumberingId }));
                    yield return p;
                    break;
                }
                case BlockKinds.Tags:
                    yield return Para(null, em * 0.25, null, keepNext: false,
                        Run(string.Join(_layout.TagStyle == "chips" ? "  ·  " : ", ", b.Items!.Select(ExportText.Clean))));
                    break;
                case BlockKinds.Field:
                {
                    var p = Para(null, em * 0.25, null, keepNext: false);
                    if (b.Secondary is not null)
                    {
                        p.Append(Run(ExportText.Clean(b.Secondary) + ":", bold: true), Run(" "));
                    }

                    p.Append(Run(text));
                    yield return p;
                    break;
                }
                default:
                    yield return Para(null, em * 0.25, null, keepNext: false, Run(text));
                    break;
            }
        }

        private IEnumerable<Paragraph> Entry(DocumentBlock b, double before, DocumentBlock? next)
        {
            var title = ExportText.Clean(b.Text);
            var secondary = ExportText.Clean(b.Secondary);
            var meta = ExportText.Clean(b.Meta);
            var url = ExportText.Clean(b.Url);
            var hasFollow = next is not null && next.SectionId == b.SectionId && next.Kind is not (BlockKinds.Entry or BlockKinds.Heading);
            var stacked = _layout.EntryLayout == "stacked" && secondary.Length > 0;

            var p = Para("Heading2", before, null, keepNext: hasFollow || stacked || url.Length > 0);
            if (title.Length > 0)
            {
                p.Append(Run(title, bold: true));
            }

            if (secondary.Length > 0 && !stacked)
            {
                p.Append(Run(title.Length > 0 ? ", " + secondary : secondary));
            }

            if (meta.Length > 0)
            {
                p.ParagraphProperties!.AddChild(new Tabs(new TabStop { Val = TabStopValues.Right, Position = ContentWidth }));
                var tab = Run("");
                tab.RemoveAllChildren<Text>();
                tab.Append(new TabChar());
                p.Append(tab, Run(meta, color: _muted));
            }

            yield return p;

            if (stacked)
            {
                yield return Para(null, 0, null, keepNext: hasFollow || url.Length > 0, Run(secondary, bold: true, color: _style.AccentColor));
            }

            if (url.Length > 0)
            {
                var link = Para(null, 0, null, keepNext: hasFollow);
                var run = Run(url, color: _style.AccentColor);
                if (ExportText.WebLink(url) is { } uri)
                {
                    var rel = main.AddHyperlinkRelationship(uri, true);
                    link.Append(new Hyperlink(run) { Id = rel.Id });
                }
                else
                {
                    link.Append(run);
                }

                yield return link;
            }
        }

        private Paragraph Para(string? style, double before, JustificationValues? align, bool keepNext, params OpenXmlElement[] content)
        {
            var props = new ParagraphProperties();
            if (style is not null)
            {
                props.Append(new ParagraphStyleId { Val = style });
            }

            if (keepNext)
            {
                props.Append(new KeepNext());
            }

            props.Append(new WidowControl());
            props.Append(new SpacingBetweenLines { Before = Pt(before) });
            if (align is { } a)
            {
                props.Append(new Justification { Val = a });
            }

            var p = new Paragraph(props);
            p.Append(content);
            return p;
        }

        private void ApplyLineHeight(Paragraph p)
        {
            var largest = p.Descendants<FontSize>()
                .Select(f => double.Parse(f.Val!.Value!) / 2)
                .DefaultIfEmpty(_style.FontSize)
                .Max();
            var spacing = p.ParagraphProperties!.SpacingBetweenLines!;
            spacing.Line = Pt(largest * Math.Max(_style.LineHeight, 1.15));
            spacing.LineRule = LineSpacingRuleValues.Exact;
        }

        private static void AddRule(Paragraph p, string color, uint size, int space) =>
            p.ParagraphProperties!.AddChild(new ParagraphBorders(new BottomBorder
            {
                Val = BorderValues.Single,
                Size = size,
                Space = (uint)Math.Clamp(space, 0, 31),
                Color = Hex(color),
            }));

        private static Run Run(string text, bool bold = false, string? color = null, double? size = null)
        {
            var props = new RunProperties();
            if (bold)
            {
                props.Append(new Bold(), new BoldComplexScript());
            }

            if (color is not null)
            {
                props.Append(new Color { Val = Hex(color) });
            }

            if (size is { } s)
            {
                props.Append(new FontSize { Val = HalfPoints(s) }, new FontSizeComplexScript { Val = HalfPoints(s) });
            }

            return new Run(props, new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        }
    }
}
