using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BlazorDX.Demo.Client.Docs;
using BlazorDX.Demo.Client.Pages;
using BlazorDX.Primitives.Forms;

namespace BlazorDX.Demo;

/// <summary>
/// The docs over MCP (DX-46): /mcp's read-only tools give an assistant what the docs pages show, built
/// from the same component catalog, XML doc comments and context guide (blazordx-llms.md), so the two
/// cannot disagree.
/// </summary>
/// <param name="guide">The text of blazordx-llms.md.</param>
/// <param name="apiDocs">Member id to summary, from <see cref="ApiDocs"/>.</param>
internal sealed class DocsMcp(string guide, IReadOnlyDictionary<string, string> apiDocs)
{
    private const string Site = "https://blazordx.com";
    private const int MaxInput = 200;

    /// <summary>One heading of the context guide: its level (1 to 3), its text and the line it starts on.</summary>
    private sealed record Section(int Level, string Heading, int Line);

    /// <summary>One thing search_docs can find: what to show, what it matches on, and where it is.</summary>
    private sealed record Hit(string Kind, string Title, string Text, string Pointer);

    private readonly string[] lines = guide.Split('\n');
    private List<Section>? sections;
    private List<Hit>? index;

    /// <summary>Adds the docs tools and the guide resource to <paramref name="server"/>.</summary>
    public McpToolServer AddTo(McpToolServer server) => server
        .Add(new Tool(
            "search_docs",
            "Search the BlazorDX docs: components (with their parameters) and sections of the context guide. " +
            "Use keywords or component names, e.g. \"datagrid filter\", \"DxForm validation\", \"dark mode\". " +
            "Then call get_component or read_guide for the full text.",
            Schema("query", "Keywords or a component name."),
            args => Search(Arg(args, "query"))))
        .Add(new Tool(
            "get_component",
            "One BlazorDX component: summary, every parameter (type, default, description), a code example, " +
            "its section of the context guide, and its docs and live demo URLs. Accepts the component name " +
            "(DxDataGrid, DxDataGrid<TRow>, DataGrid) or its docs slug (datagrid).",
            Schema("name", "Component name or docs slug."),
            args => Component(Arg(args, "name"))))
        .Add(new Tool(
            "read_guide",
            "Read a section of the BlazorDX context guide, with its subsections. Read \"Hard rules\" and \"Setup\" " +
            "before writing BlazorDX code. Without a section, lists the headings.",
            Schema("section", "Heading, or part of one, e.g. \"Hard rules\", \"Setup\", \"[GridRow]\".", required: false),
            args => Read(Arg(args, "section"))))
        .Add(new TextAiResource(
            "blazordx://guide/blazordx-llms.md",
            "BlazorDX context guide",
            "The whole context guide: hard rules, setup, the source generators, exact usage of the key components, the catalog, patterns and gotchas.",
            _ => Task.FromResult(guide),
            "text/markdown"));

    private AiToolResult Search(string query)
    {
        if (Invalid(query, "query") is { } error)
        {
            return error;
        }

        List<Hit> all = index ??= BuildIndex();
        string[] terms = [.. Terms(query).Distinct()];

        // ponytail: substring match weighted by how rare each term is; a real index (BM25, stemming) if hits read poorly.
        Dictionary<string, double> weight = terms.ToDictionary(
            t => t,
            t => Math.Log((all.Count + 1.0) / (1 + all.Count(h => Contains(h.Text, t)))));
        var ranked = all
            .Select(h => (Hit: h, Score: terms.Sum(t => (Contains(h.Title, t) ? 3 : Contains(h.Text, t) ? 1 : 0) * weight[t])))
            .Where(r => r.Score > 0)
            .OrderByDescending(r => r.Score)
            .Take(10)
            .ToList();
        if (ranked.Count == 0)
        {
            return new AiToolResult(false, $"Nothing matches \"{query}\". Try a component name or other keywords.");
        }

        StringBuilder sb = new();
        foreach (var (hit, _) in ranked)
        {
            sb.Append("- ").Append(hit.Kind).Append(": ").Append(hit.Title).Append(" -> ").AppendLine(hit.Pointer);
        }

        return new AiToolResult(false, sb.ToString());
    }

    private AiToolResult Component(string name)
    {
        if (Invalid(name, "name") is { } error)
        {
            return error;
        }

        string key = Normalize(name);
        DocEntry? entry = ComponentCatalog.Entries.FirstOrDefault(e => Normalize(e.Slug) == key || Normalize(e.Name) == key);
        if (entry is null)
        {
            return new AiToolResult(true, $"No component named \"{name}\". Call search_docs to find it.");
        }

        string baseName = entry.Name.Split('<')[0];
        StringBuilder sb = new();
        sb.Append("# ").AppendLine(entry.Name).AppendLine().AppendLine(entry.Summary).AppendLine()
          .Append("Category: ").AppendLine(entry.Category)
          .Append("Docs: ").Append(Site).Append("/docs/").AppendLine(entry.Slug);
        if (entry.DemoRoute is not null)
        {
            sb.Append("Live demo: ").Append(Site).AppendLine(entry.DemoRoute);
        }

        string example = ComponentCatalog.ExampleFor(entry.Slug);
        if (example.Length > 0)
        {
            sb.AppendLine().AppendLine("## Example").AppendLine("```razor").AppendLine(example.TrimEnd()).AppendLine("```");
        }

        if (ComponentCatalog.ResolveType(entry) is { } type)
        {
            sb.AppendLine().AppendLine("## Parameters").AppendLine("| Parameter | Type | Default | Description |").AppendLine("|---|---|---|---|");
            foreach (ApiRow row in ApiReference.For(type, apiDocs))
            {
                sb.Append("| ").Append(row.Name).Append(" | ").Append(Cell(row.Type)).Append(" | ").Append(Cell(row.Default))
                  .Append(" | ").Append(Cell(row.Description)).AppendLine(" |");
            }
        }

        Regex named = new($@"\b{Regex.Escape(baseName)}\b");
        foreach (Section section in Sections().Where(s => s.Level > 1 && named.IsMatch(s.Heading)))
        {
            sb.AppendLine().AppendLine("## From the context guide").AppendLine(SectionText(section));
        }

        return new AiToolResult(false, sb.ToString());
    }

    private AiToolResult Read(string section)
    {
        if (section.Length == 0)
        {
            return new AiToolResult(false, string.Join('\n', Sections().Select(s => new string(' ', 2 * (s.Level - 1)) + "- " + s.Heading)));
        }

        if (Invalid(section, "section") is { } error)
        {
            return error;
        }

        Section? match = Sections().FirstOrDefault(s => Contains(s.Heading, section));
        return match is null
            ? new AiToolResult(true, $"No guide section matches \"{section}\". Call read_guide with no section for the list.")
            : new AiToolResult(false, SectionText(match));
    }

    // The guide's headings, outside its code blocks (a "# comment" in a bash sample is not a heading).
    private List<Section> Sections()
    {
        if (sections is not null)
        {
            return sections;
        }

        List<Section> found = [];
        bool inCode = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inCode = !inCode;
            }
            else if (!inCode && Regex.Match(line, "^(#{1,3}) (.+)$") is { Success: true } m)
            {
                found.Add(new Section(m.Groups[1].Length, m.Groups[2].Value.Trim(), i));
            }
        }

        return sections = found;
    }

    // A section and its subsections: up to the next heading at its level or above.
    private string SectionText(Section section) => Body(section, s => s.Level <= section.Level);

    private string Body(Section section, Func<Section, bool> ends)
    {
        int end = Sections().FirstOrDefault(s => s.Line > section.Line && ends(s))?.Line ?? lines.Length;
        return string.Join('\n', lines[section.Line..end]).Trim();
    }

    private List<Hit> BuildIndex()
    {
        List<Hit> hits = [];
        foreach (DocEntry e in ComponentCatalog.Entries)
        {
            string parameters = ComponentCatalog.ResolveType(e) is { } type
                ? string.Join(' ', ApiReference.For(type, apiDocs).Select(r => r.Name + " " + r.Description))
                : string.Empty;
            hits.Add(new Hit("component", $"{e.Name}: {e.Summary}", $"{e.Name} {e.Slug} {e.Category} {e.Summary} {parameters}",
                $"get_component(\"{e.Slug}\"), {Site}/docs/{e.Slug}"));
        }

        foreach (Section s in Sections().Where(s => s.Level > 1))
        {
            // Matched on its own text only, so a chapter heading does not outrank the subsection that has the answer.
            hits.Add(new Hit("guide section", s.Heading, Body(s, _ => true), $"read_guide(\"{s.Heading}\")"));
        }

        foreach (DocsGuide.Guide g in DocsGuide.Guides)
        {
            hits.Add(new Hit("docs page", $"{g.Title}: {g.Description}", $"{g.Title} {g.Description}", $"{Site}/docs/guide/{g.Slug}"));
        }

        return hits;
    }

    private static AiToolResult? Invalid(string value, string name) =>
        value.Length == 0 ? new AiToolResult(true, $"\"{name}\" is required.")
        : value.Length > MaxInput ? new AiToolResult(true, $"\"{name}\" is longer than {MaxInput} characters.")
        : null;

    private static IEnumerable<string> Terms(string query) =>
        Regex.Split(query.ToLowerInvariant(), "[^a-z0-9]+").Where(t => t.Length > 1);

    private static bool Contains(string text, string term) => text.Contains(term, StringComparison.OrdinalIgnoreCase);

    // "DxDataGrid<TRow>", "DataGrid" and "datagrid" are one component.
    private static string Normalize(string name)
    {
        string n = name.Split('<')[0].Trim().ToLowerInvariant();
        return n.StartsWith("dx", StringComparison.Ordinal) ? n[2..] : n;
    }

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

    private static string Arg(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()!.Trim()
            : string.Empty;

    private static string Schema(string name, string description, bool required = true) =>
        "{\"type\":\"object\",\"properties\":{\"" + name + "\":{\"type\":\"string\",\"maxLength\":" + MaxInput +
        ",\"description\":\"" + JsonEncodedText.Encode(description) + "\"}}" + (required ? ",\"required\":[\"" + name + "\"]" : "") + "}";

    /// <summary>A read-only tool whose arguments arrive parsed.</summary>
    private sealed class Tool(string name, string description, string schema, Func<JsonElement, AiToolResult> run) : IAiTool
    {
        public string Name => name;

        public string? Description => description;

        public string InputSchemaJson => schema;

        public bool IsReadOnly => true;

        public Task<AiToolResult> InvokeAsync(string argumentsJson, CancellationToken cancellationToken)
        {
            using JsonDocument args = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            return Task.FromResult(run(args.RootElement));
        }
    }
}
