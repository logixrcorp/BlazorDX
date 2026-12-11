using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace BlazorDX.Documents;

/// <summary>
/// A tiny, dependency-free reader for the Office Open XML word-processing (.docx)
/// format — the sibling of <see cref="XlsxReader"/>. It opens the ZIP package by
/// hand with <see cref="ZipArchive"/> and parses <c>word/document.xml</c> (and, when
/// needed, <c>word/styles.xml</c>) with a streaming <see cref="XmlReader"/> — no
/// third-party library, no reflection, AOT- and trim-safe, so it runs unchanged in
/// the browser WebAssembly runtime.
/// </summary>
/// <remarks>
/// <para>
/// The reader produces the immutable <see cref="WordDocument"/> model the Word viewer
/// consumes, in document (reading) order. It maps the common WordprocessingML body
/// constructs:
/// </para>
/// <list type="bullet">
///   <item><description><c>&lt;w:p&gt;</c> paragraphs with their alignment, line spacing and
///   left indent, and <c>&lt;w:r&gt;&lt;w:t&gt;</c> runs with their bold, italic, underline,
///   strike, color, highlight or shading, font, size and superscript or subscript.</description></item>
///   <item><description>Headings from <c>&lt;w:pStyle w:val="Heading1..6"&gt;</c> (or
///   <c>Title</c> → level 1). Non-standard style ids are resolved through
///   <c>word/styles.xml</c> via the style's <c>&lt;w:name&gt;</c> or
///   <c>&lt;w:outlineLvl&gt;</c>.</description></item>
///   <item><description>Lists from <c>&lt;w:numPr&gt;</c>: a paragraph carrying a numbering
///   reference becomes a list item at its <c>&lt;w:ilvl&gt;</c> nesting level. Numbered vs.
///   bulleted is a best-effort guess (see below).</description></item>
///   <item><description>Tables <c>&lt;w:tbl&gt;</c>/<c>&lt;w:tr&gt;</c>/<c>&lt;w:tc&gt;</c>;
///   the first row is treated as the header row, a cell's <c>&lt;w:gridSpan&gt;</c> spans its
///   columns (64 at most), and its shading is kept. A document holding more than a million table
///   cells is rejected with <see cref="InvalidDataException"/>.</description></item>
///   <item><description>Images: a paragraph holding a <c>&lt;w:drawing&gt;</c> becomes an image
///   block with the picture's bytes, size and alt text (<c>docPr</c>'s <c>descr</c>).</description></item>
///   <item><description>Hyperlinks: the runs inside <c>&lt;w:hyperlink r:id&gt;</c> carry the
///   external URL its relationship names.</description></item>
/// </list>
/// <para>
/// <b>Not interpreted (best-effort, degrade gracefully):</b> footnotes/endnotes, comments,
/// and fields; a hyperlink to a bookmark in the document (<c>w:anchor</c>) renders as its
/// plain text; the numbered-vs-bulleted decision reads <c>w:numId</c> heuristically (a
/// <c>numId</c> of <c>0</c>/absent is treated as bulleted) rather than resolving
/// <c>word/numbering.xml</c>; vertically merged cells (<c>w:vMerge</c>) are read as
/// individual cells; inside a table cell, headings and lists degrade to text and images are
/// skipped.
/// Anything unrecognized degrades to a plain paragraph.
/// </para>
/// </remarks>
public static partial class DocxReader
{
    private const string WordprocessingMl =
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    // The relationships namespace — the r:id on <w:hyperlink> lives here, and the rels
    // part lists each Relationship's package-relationships namespace.
    private const string RelationshipsNs =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // Defensive cap on a single decompressed part. A .docx is attacker-controlled
    // (uploaded by an untrusted user), so a maliciously crafted "zip bomb" entry —
    // tiny compressed, enormous when inflated — must fail cleanly rather than exhaust
    // memory. 64 MiB is far above any legitimate single OOXML part.
    private const long MaxPartBytes = 64L * 1024 * 1024;

    // Aggregate cap across all decompressed image media parts. Each part is bounded individually,
    // but a document with many media parts still sums up; this bounds the total cleanly.
    private const long MaxTotalImageBytes = 128L * 1024 * 1024;

    // A Word table has at most 63 columns; WordHtml.FromHtml clamps colspan to 64, and so does this.
    private const int MaxGridSpan = 64;

    // Cap on table cells across the whole document, the covered cells of a span included. A span
    // costs a few bytes of XML however many cells it covers, and a part is up to 64 MiB, so without
    // it a few-KB file still expanded to gigabytes of cells.
    private const int MaxTableCells = 1_000_000;

    private static readonly XmlReaderSettings ReaderSettings = new()
    {
        // Trim-/AOT-safe and untrusting: no DTD processing, no external entity
        // resolution, no schema validation. Pure streaming reads. DtdProcessing.Prohibit
        // + XmlResolver = null together defeat XXE and the "billion laughs" entity-
        // expansion attack; MaxCharactersInDocument bounds the streamed character count.
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = MaxPartBytes,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CloseInput = true,
    };

    // Opens a zip entry for reading, first rejecting any entry whose declared
    // uncompressed length exceeds <see cref="MaxPartBytes"/>. ZipArchiveEntry.Length is
    // read from the local/central directory header without inflating the data, so this
    // check is cheap and happens before a single decompressed byte is buffered.
    private static Stream OpenChecked(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxPartBytes)
        {
            throw new InvalidDataException(
                $"docx part '{entry.FullName}' exceeds the {MaxPartBytes}-byte size limit and was rejected.");
        }

        // The declared Length above is a cheap early-out, but a crafted zip can understate it and
        // inflate further; the wrapper bounds the bytes actually read (the true zip-bomb guard).
        return new LengthLimitingStream(entry.Open(), MaxPartBytes, entry.FullName);
    }

    /// <summary>
    /// Parses a <c>.docx</c> byte stream into a <see cref="WordDocument"/>: the body
    /// blocks in document (reading) order.
    /// </summary>
    /// <param name="bytes">The raw bytes of a <c>.docx</c> file.</param>
    /// <returns>The parsed document.</returns>
    public static WordDocument Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        using MemoryStream stream = new(bytes, writable: false);
        return Read(stream);
    }

    /// <summary>
    /// Parses a <c>.docx</c> stream into a <see cref="WordDocument"/>. The stream is
    /// read as a ZIP package; the caller owns its lifetime.
    /// </summary>
    /// <param name="stream">A seekable stream positioned at the start of a <c>.docx</c> file.</param>
    /// <returns>The parsed document.</returns>
    public static WordDocument Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using ZipArchive zip = new(stream, ZipArchiveMode.Read, leaveOpen: true);

        // styleId -> heading level (1-6), resolved from word/styles.xml. Lets us map
        // non-standard heading style ids (e.g. "Ttulo1") via name/outlineLvl.
        IReadOnlyDictionary<string, int> headingStyles = ReadHeadingStyles(zip);
        // rId -> external target, so <w:hyperlink r:id> runs can carry their URL.
        IReadOnlyDictionary<string, string> linkRels = ReadHyperlinkRels(zip);
        // rId -> decoded image bytes, so <w:drawing> blips become WordImage blocks.
        IReadOnlyDictionary<string, ImagePart> imageParts = ReadImageParts(zip);

        ZipArchiveEntry? document = zip.GetEntry("word/document.xml");
        if (document is null)
        {
            return new WordDocument([]);
        }

        using Stream content = OpenChecked(document);
        using XmlReader reader = XmlReader.Create(content, ReaderSettings);

        List<WordBlock> blocks = [];
        // Pending list run: consecutive list-item paragraphs of the same kind are
        // coalesced into one WordList so they render as a single <ul>/<ol>.
        bool listOrdered = false;
        List<IReadOnlyList<WordRun>>? listItems = null;
        List<int>? listLevels = null;
        int tableCells = 0;

        void FlushList()
        {
            if (listItems is { Count: > 0 })
            {
                bool nested = listLevels is not null && listLevels.Exists(l => l > 0);
                blocks.Add(new WordList(listOrdered, listItems, nested ? listLevels : null));
            }

            listItems = null;
            listLevels = null;
        }

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != WordprocessingMl)
            {
                continue;
            }

            if (reader.LocalName == "p")
            {
                ParagraphContent para = ReadParagraph(reader, headingStyles, linkRels, imageParts);

                if (para.ListKind is { } kind)
                {
                    // Same-kind run continues; a kind switch closes the previous list.
                    if (listItems is not null && listOrdered != kind.Ordered)
                    {
                        FlushList();
                    }

                    listOrdered = kind.Ordered;
                    listItems ??= [];
                    listLevels ??= [];
                    listItems.Add(para.Runs);
                    listLevels.Add(kind.Level);
                    continue;
                }

                FlushList();

                if (para.Image is { } image)
                {
                    blocks.Add(image); // a paragraph that holds a drawing becomes an image block
                }
                else if (para.HeadingLevel is { } level)
                {
                    blocks.Add(new WordHeading(level, para.Runs, para.Alignment,
                        para.LineSpacing, para.IndentLevel));
                }
                else
                {
                    blocks.Add(new WordParagraph(para.Runs, para.Alignment,
                        para.LineSpacing, para.IndentLevel));
                }
            }
            else if (reader.LocalName == "tbl")
            {
                FlushList();
                blocks.Add(ReadTable(reader, linkRels, ref tableCells));
            }
        }

        FlushList();
        return new WordDocument(blocks);
    }

    private readonly record struct ListKind(bool Ordered, int Level);

    private sealed record ParagraphContent(
        IReadOnlyList<WordRun> Runs,
        int? HeadingLevel,
        ListKind? ListKind,
        WordAlignment Alignment = WordAlignment.Start,
        WordImage? Image = null,
        double? LineSpacing = null,
        int IndentLevel = 0);

    // Reads one <w:p>: its paragraph properties (<w:pPr>: style, numbering) then its
    // runs (and any embedded image). The reader is positioned on the <w:p> start element;
    // on return it sits on the matching </w:p> end element.
    private static ParagraphContent ReadParagraph(
        XmlReader reader,
        IReadOnlyDictionary<string, int> headingStyles,
        IReadOnlyDictionary<string, string> linkRels,
        IReadOnlyDictionary<string, ImagePart> imageParts)
    {
        if (reader.IsEmptyElement)
        {
            return new ParagraphContent([], null, null);
        }

        int paraDepth = reader.Depth;
        List<WordRun> runs = [];
        List<WordImage> images = [];
        int? headingLevel = null;
        ListKind? listKind = null;
        WordAlignment alignment = WordAlignment.Start;
        double? lineSpacing = null;
        int indentLevel = 0;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == paraDepth
                && reader.LocalName == "p")
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != WordprocessingMl)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "pPr":
                    ParagraphProperties pp = ReadParagraphProperties(reader, headingStyles);
                    headingLevel = pp.HeadingLevel;
                    listKind = pp.ListKind;
                    alignment = pp.Alignment;
                    lineSpacing = pp.LineSpacing;
                    indentLevel = pp.IndentLevel;
                    break;
                case "r":
                    AppendRun(reader, runs, imageParts, images);
                    break;
                case "hyperlink":
                    // Capture r:id BEFORE descending into the runs, then tag the runs the
                    // hyperlink contained with their resolved external URL.
                    string? rid = reader.GetAttribute("id", RelationshipsNs);
                    int from = runs.Count;
                    ReadRunsWithin(reader, "hyperlink", runs, imageParts, images);
                    if (rid is not null && linkRels.TryGetValue(rid, out string? url))
                    {
                        for (int k = from; k < runs.Count; k++)
                        {
                            runs[k] = runs[k] with { Href = url };
                        }
                    }

                    break;
            }
        }

        return new ParagraphContent(CoalesceRuns(runs), headingLevel, listKind, alignment,
            images.Count > 0 ? images[0] : null, lineSpacing, indentLevel);
    }

    // Reads <w:pPr>: heading level (<w:pStyle>), list item (<w:numPr>), and alignment
    // (<w:jc>). Returns (headingLevel?, listKind?, alignment).
    private static ParagraphProperties ReadParagraphProperties(
        XmlReader reader, IReadOnlyDictionary<string, int> headingStyles)
    {
        if (reader.IsEmptyElement)
        {
            return new ParagraphProperties(null, null, WordAlignment.Start, null, 0);
        }

        int pprDepth = reader.Depth;
        int? headingLevel = null;
        bool isList = false;
        int numId = -1;
        int ilvl = 0;
        WordAlignment alignment = WordAlignment.Start;
        double? lineSpacing = null;
        int indentLevel = 0;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == pprDepth
                && reader.LocalName == "pPr")
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != WordprocessingMl)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "pStyle":
                    string? styleId = reader.GetAttribute("val", WordprocessingMl);
                    headingLevel = HeadingLevelForStyle(styleId, headingStyles);
                    break;
                case "numPr":
                    isList = true;
                    break;
                case "numId" when isList:
                    // <w:numId w:val="N"> inside <w:numPr>; best-effort ordered guess.
                    if (int.TryParse(reader.GetAttribute("val", WordprocessingMl),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                    {
                        numId = parsed;
                    }

                    break;
                case "ilvl" when isList:
                    // <w:ilvl w:val="N"> inside <w:numPr>: the 0-based nesting level.
                    if (int.TryParse(reader.GetAttribute("val", WordprocessingMl),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int lvl) && lvl > 0)
                    {
                        ilvl = lvl;
                    }

                    break;
                case "jc":
                    alignment = ParseJustification(reader.GetAttribute("val", WordprocessingMl));
                    break;
                case "spacing":
                    // w:line is in 240ths of a line under lineRule="auto" (the common case).
                    if (int.TryParse(reader.GetAttribute("line", WordprocessingMl),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int line) && line > 0)
                    {
                        lineSpacing = Math.Round(line / 240.0, 2);
                    }

                    break;
                case "ind":
                    // w:left is in twips (1/20 pt); 720 twips = 0.5 inch = one indent step.
                    if (int.TryParse(reader.GetAttribute("left", WordprocessingMl),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int left) && left > 0)
                    {
                        indentLevel = (int)Math.Round(left / 720.0);
                    }

                    break;
            }
        }

        if (isList)
        {
            // Heuristic without resolving numbering.xml: numId 0 (or absent) is the
            // "no numbering" sentinel Word uses for bullets in many documents; any
            // positive id is treated as ordered. Headings never coexist with lists here.
            bool ordered = numId > 0;
            return new ParagraphProperties(null, new ListKind(ordered, ilvl), alignment, null, 0);
        }

        return new ParagraphProperties(headingLevel, null, alignment, lineSpacing, indentLevel);
    }

    private readonly record struct ParagraphProperties(
        int? HeadingLevel, ListKind? ListKind, WordAlignment Alignment, double? LineSpacing, int IndentLevel);

    private static WordAlignment ParseJustification(string? val) => val?.ToLowerInvariant() switch
    {
        "center" => WordAlignment.Center,
        "end" or "right" => WordAlignment.End,
        "both" or "distribute" or "justify" => WordAlignment.Justify,
        _ => WordAlignment.Start,
    };

    // Maps a paragraph style id to a heading level (1-6), or null if it is not a
    // heading. Recognizes the conventional "Heading1".."Heading6" / "Title" ids first,
    // then falls back to the styles.xml-derived map for localized/custom ids.
    private static int? HeadingLevelForStyle(string? styleId, IReadOnlyDictionary<string, int> headingStyles)
    {
        if (string.IsNullOrEmpty(styleId))
        {
            return null;
        }

        if (styleId.Equals("Title", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (styleId.StartsWith("Heading", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(styleId.AsSpan("Heading".Length), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int level)
            && level is >= 1 and <= 6)
        {
            return level;
        }

        return headingStyles.TryGetValue(styleId, out int mapped) ? mapped : null;
    }

    // Reads one <w:r>: appends a WordRun carrying its concatenated <w:t> text plus
    // run formatting from <w:rPr>, and surfaces any embedded <w:drawing> image.
    private static void AppendRun(
        XmlReader reader, List<WordRun> runs,
        IReadOnlyDictionary<string, ImagePart> imageParts, List<WordImage> images)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int runDepth = reader.Depth;
        RunFormat fmt = default;
        System.Text.StringBuilder? text = null;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == runDepth
                && reader.LocalName == "r")
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            // <w:drawing> is in the Wordprocessing namespace; its blip/extent children are not.
            if (reader.LocalName == "drawing" && reader.NamespaceURI == WordprocessingMl)
            {
                WordImage? img = ReadDrawing(reader, imageParts);
                if (img is not null)
                {
                    images.Add(img);
                }

                continue;
            }

            if (reader.NamespaceURI != WordprocessingMl)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "rPr":
                    fmt = ReadRunProperties(reader);
                    break;
                case "t":
                    (text ??= new System.Text.StringBuilder()).Append(ReadElementText(reader));
                    break;
                case "tab":
                    (text ??= new System.Text.StringBuilder()).Append('\t');
                    break;
                case "br":
                case "cr":
                    (text ??= new System.Text.StringBuilder()).Append('\n');
                    break;
            }
        }

        if (text is { Length: > 0 })
        {
            runs.Add(new WordRun(text.ToString(), fmt.Bold, fmt.Italic, fmt.Underline, fmt.Strike,
                Href: null, fmt.Color, fmt.Highlight, fmt.FontFamily, fmt.FontSizePoints, fmt.VerticalAlign));
        }
    }

    private readonly record struct ImagePart(byte[] Data, string ContentType);

    private const int EmuPerPixel = 9525;

    // Scans a <w:drawing> subtree for the blip's r:embed (-> image bytes), the extent
    // (-> px size), and the docPr description (-> alt text). The reader is on <w:drawing>.
    private static WordImage? ReadDrawing(XmlReader reader, IReadOnlyDictionary<string, ImagePart> imageParts)
    {
        if (reader.IsEmptyElement)
        {
            return null;
        }

        int depth = reader.Depth;
        string? rid = null;
        string? alt = null;
        int width = 0;
        int height = 0;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == depth && reader.LocalName == "drawing")
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "blip":
                    rid ??= reader.GetAttribute("embed", RelationshipsNs);
                    break;
                case "extent":
                    width = EmuToPx(reader.GetAttribute("cx"));
                    height = EmuToPx(reader.GetAttribute("cy"));
                    break;
                case "docPr":
                    alt ??= reader.GetAttribute("descr");
                    break;
            }
        }

        if (rid is not null && imageParts.TryGetValue(rid, out ImagePart part))
        {
            return new WordImage(part.Data, part.ContentType,
                string.IsNullOrEmpty(alt) ? null : alt, width, height);
        }

        return null;
    }

    private static int EmuToPx(string? emu) =>
        long.TryParse(emu, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) && v > 0
            ? (int)(v / EmuPerPixel)
            : 0;

    private readonly record struct RunFormat(
        bool Bold, bool Italic, bool Underline, bool Strike, string? Color, string? Highlight,
        string? FontFamily, double? FontSizePoints, WordVerticalAlign VerticalAlign);

    // Reads <w:rPr>: bold/italic/strike toggles, the w:u underline style, w:color (text),
    // and the highlight from w:shd's fill or a named w:highlight.
    private static RunFormat ReadRunProperties(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return default;
        }

        int rprDepth = reader.Depth;
        bool bold = false;
        bool italic = false;
        bool underline = false;
        bool strike = false;
        string? color = null;
        string? highlight = null;
        string? fontFamily = null;
        double? fontSizePoints = null;
        WordVerticalAlign vertAlign = WordVerticalAlign.Baseline;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == rprDepth
                && reader.LocalName == "rPr")
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != WordprocessingMl)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "b":
                    bold = IsToggleOn(reader.GetAttribute("val", WordprocessingMl));
                    break;
                case "i":
                    italic = IsToggleOn(reader.GetAttribute("val", WordprocessingMl));
                    break;
                case "u":
                    string? style = reader.GetAttribute("val", WordprocessingMl);
                    underline = style is not null
                        && !style.Equals("none", StringComparison.OrdinalIgnoreCase);
                    break;
                case "strike":
                    strike = IsToggleOn(reader.GetAttribute("val", WordprocessingMl));
                    break;
                case "color":
                    color = HexColor(reader.GetAttribute("val", WordprocessingMl));
                    break;
                case "shd":
                    highlight = HexColor(reader.GetAttribute("fill", WordprocessingMl)) ?? highlight;
                    break;
                case "highlight":
                    highlight = NamedHighlight(reader.GetAttribute("val", WordprocessingMl)) ?? highlight;
                    break;
                case "rFonts":
                    string? ascii = reader.GetAttribute("ascii", WordprocessingMl)
                        ?? reader.GetAttribute("hAnsi", WordprocessingMl);
                    if (!string.IsNullOrWhiteSpace(ascii) && IsFontName(ascii))
                    {
                        fontFamily = ascii;
                    }

                    break;
                case "sz":
                    if (int.TryParse(reader.GetAttribute("val", WordprocessingMl), out int half) && half > 0)
                    {
                        fontSizePoints = half / 2.0; // OOXML w:sz is half-points
                    }

                    break;
                case "vertAlign":
                    vertAlign = reader.GetAttribute("val", WordprocessingMl) switch
                    {
                        "superscript" => WordVerticalAlign.Superscript,
                        "subscript" => WordVerticalAlign.Subscript,
                        _ => WordVerticalAlign.Baseline,
                    };
                    break;
            }
        }

        return new RunFormat(bold, italic, underline, strike, color, highlight,
            fontFamily, fontSizePoints, vertAlign);
    }

    // A font name lands in a style attribute as CSS (WordHtml.ToHtml, DxWordViewer), so a name with any character
    // a font name does not use is dropped: 'x;background-image:url(...)' would add a declaration (DI-08).
    private static bool IsFontName(string name) =>
        name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or ',' or '.' or '\'' or '"');

    // An OOXML RRGGBB value -> "#rrggbb"; "auto"/"none"/empty -> null.
    private static string? HexColor(string? val)
    {
        if (string.IsNullOrEmpty(val)
            || val.Equals("auto", StringComparison.OrdinalIgnoreCase)
            || val.Equals("none", StringComparison.OrdinalIgnoreCase)
            || val.Length != 6)
        {
            return null;
        }

        foreach (char c in val)
        {
            if (!Uri.IsHexDigit(c))
            {
                return null;
            }
        }

        return "#" + val.ToLowerInvariant();
    }

    // The common named w:highlight values -> hex. Unknown names map to null.
    private static string? NamedHighlight(string? name) => name?.ToLowerInvariant() switch
    {
        "yellow" => "#ffff00",
        "green" => "#00ff00",
        "cyan" => "#00ffff",
        "magenta" => "#ff00ff",
        "blue" => "#0000ff",
        "red" => "#ff0000",
        "darkblue" => "#000080",
        "darkcyan" => "#008080",
        "darkgreen" => "#008000",
        "darkmagenta" => "#800080",
        "darkred" => "#800000",
        "darkyellow" => "#808000",
        "darkgray" => "#808080",
        "lightgray" => "#c0c0c0",
        "black" => "#000000",
        _ => null,
    };

    // An OOXML on/off toggle: absent attribute means "on"; explicit false/0/off mean off.
    private static bool IsToggleOn(string? val) =>
        val is null
        || !(val.Equals("false", StringComparison.OrdinalIgnoreCase)
             || val == "0"
             || val.Equals("off", StringComparison.OrdinalIgnoreCase));

    // Reads runs nested directly inside a container (e.g. <w:hyperlink>) into the
    // supplied list. The reader is positioned on the container start element.
    private static void ReadRunsWithin(
        XmlReader reader, string containerName, List<WordRun> runs,
        IReadOnlyDictionary<string, ImagePart> imageParts, List<WordImage> images)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == depth
                && reader.LocalName == containerName)
            {
                break;
            }

            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "r"
                && reader.NamespaceURI == WordprocessingMl)
            {
                AppendRun(reader, runs, imageParts, images);
            }
        }
    }

    // Reads one <w:tbl> into a WordTable of rows of cells. The reader is on the <w:tbl>
    // start element; on return it sits on the matching </w:tbl>. tableCells counts the whole
    // document's cells, against MaxTableCells.
    private static WordTable ReadTable(XmlReader reader, IReadOnlyDictionary<string, string> linkRels, ref int tableCells)
    {
        if (reader.IsEmptyElement)
        {
            return new WordTable([]);
        }

        int tableDepth = reader.Depth;
        List<WordTableRow> rows = [];

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == tableDepth
                && reader.LocalName == "tbl")
            {
                break;
            }

            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "tr"
                && reader.NamespaceURI == WordprocessingMl)
            {
                rows.Add(ReadTableRow(reader, linkRels, ref tableCells));
            }
        }

        return new WordTable(rows);
    }

    // Reads one <w:tr> into a row of cells.
    private static WordTableRow ReadTableRow(XmlReader reader, IReadOnlyDictionary<string, string> linkRels, ref int tableCells)
    {
        if (reader.IsEmptyElement)
        {
            return new WordTableRow([]);
        }

        int rowDepth = reader.Depth;
        List<WordTableCell> cells = [];

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == rowDepth
                && reader.LocalName == "tr")
            {
                break;
            }

            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "tc"
                && reader.NamespaceURI == WordprocessingMl)
            {
                WordTableCell cell = ReadTableCell(reader, linkRels);
                tableCells += cell.ColSpan;
                if (tableCells > MaxTableCells)
                {
                    throw new InvalidDataException(
                        $"docx tables exceed the {MaxTableCells}-cell limit and were rejected.");
                }

                cells.Add(cell);

                // A gridSpan-N cell maps to one anchor + N-1 covered cells, keeping rows rectangular.
                for (int s = 1; s < cell.ColSpan; s++)
                {
                    cells.Add(new WordTableCell([], null, 0));
                }
            }
        }

        return new WordTableRow(cells);
    }

    // Reads one <w:tc>: gathers the runs of every paragraph it contains, joining
    // paragraph boundaries with a newline so multi-paragraph cells keep their breaks.
    private static WordTableCell ReadTableCell(XmlReader reader, IReadOnlyDictionary<string, string> linkRels)
    {
        if (reader.IsEmptyElement)
        {
            return new WordTableCell([]);
        }

        int cellDepth = reader.Depth;
        List<WordRun> runs = [];
        string? shading = null;
        int colSpan = 1;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement
                && reader.Depth == cellDepth
                && reader.LocalName == "tc")
            {
                break;
            }

            // The cell's own <w:tcPr> (direct child) carries shading + grid span; run-level
            // <w:shd> inside paragraphs is a separate highlight and is read elsewhere.
            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "tcPr"
                && reader.Depth == cellDepth + 1
                && reader.NamespaceURI == WordprocessingMl)
            {
                (string? fill, int span) = ReadCellProperties(reader);
                shading = fill ?? shading;
                colSpan = span;
                continue;
            }

            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "p"
                && reader.NamespaceURI == WordprocessingMl)
            {
                if (runs.Count > 0)
                {
                    runs.Add(new WordRun("\n"));
                }

                // Nested tables inside cells are not interpreted in v1; only paragraph
                // runs are gathered (headings/lists inside cells degrade to text).
                ParagraphContent para = ReadParagraph(reader, EmptyHeadingStyles, linkRels, EmptyImageParts);
                runs.AddRange(para.Runs);
            }
        }

        return new WordTableCell(CoalesceRuns(runs), shading, colSpan);
    }

    // Reads a cell's <w:tcPr>, returning its shading fill (#RRGGBB or null) and grid span
    // (1 to MaxGridSpan). Positioned on the tcPr start element; consumes through its end.
    private static (string? Shading, int ColSpan) ReadCellProperties(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return (null, 1);
        }

        int depth = reader.Depth;
        string? fill = null;
        int colSpan = 1;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth && reader.LocalName == "tcPr")
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != WordprocessingMl)
            {
                continue;
            }

            if (reader.LocalName == "shd")
            {
                fill = HexColor(reader.GetAttribute("fill", WordprocessingMl)) ?? fill;
            }
            else if (reader.LocalName == "gridSpan"
                && int.TryParse(reader.GetAttribute("val", WordprocessingMl),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out int span) && span > 1)
            {
                colSpan = Math.Min(span, MaxGridSpan);
            }
        }

        return (fill, colSpan);
    }

}
