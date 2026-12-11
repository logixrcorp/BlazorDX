using System.Reflection;
using System.Text.RegularExpressions;
using BlazorDX.Documents;
using BlazorDX.Htmx;
using BlazorDX.Integrations.PowerBI;
using BlazorDX.Integrations.Reporting;
using Bunit;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// The code samples the demo site shows: each page's CodeBlock and the /docs/{slug} usage examples.
/// /reports showed <c>ReportFormat.Html</c>, which does not exist; /excel fed its read-only viewer
/// formulas; /htmx/doc gave an Excel viewer a URL where it needs bytes (DX-32).
/// </summary>
public sealed class DemoSampleTests : AsyncBunitContext
{
    private static readonly string Demo = Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), "samples", "BlazorDX.Demo");

    // The public types of every BlazorDX assembly a sample can name.
    private static readonly Type[] Library = [.. new[] { typeof(DxDataGrid<>), typeof(DxSpreadsheetViewer), typeof(DxHtmxDocumentViewer), typeof(DxReportViewer), typeof(DxPowerBiReport) }
        .Select(t => t.Assembly)
        .SelectMany(a => a.GetReferencedAssemblies().Where(n => n.Name!.StartsWith("BlazorDX.", StringComparison.Ordinal)).Select(Assembly.Load).Append(a))
        .Distinct()
        .SelectMany(a => a.GetExportedTypes())];

    private static readonly byte[] Xlsx = XlsxWorkbookWriter.Write(new Workbook([new Worksheet("Sheet1", [["Qty", "Total"], ["2", "=A2*3"]], 2)]));

    [Fact]
    public void Each_sample_names_real_components_parameters_and_members()
    {
        List<string> faults = [];
        (string Where, string Code)[] samples = [.. Samples()];
        Assert.True(samples.Length > 90, $"found {samples.Length} samples");
        foreach ((string where, string code) in samples)
        {
            foreach (Match use in Regex.Matches(code, @"(?m)^\s*@?using (BlazorDX[\w.]*)"))
            {
                if (!Library.Any(t => t.Namespace == use.Groups[1].Value))
                {
                    faults.Add($"{where}: no namespace {use.Groups[1].Value}");
                }
            }

            HashSet<int> read = [];
            foreach (Match tag in Tag.Matches(code))
            {
                read.Add(tag.Index);
                Type? component = Find(tag.Groups[1].Value).FirstOrDefault(typeof(IComponent).IsAssignableFrom);
                if (component is null)
                {
                    faults.Add($"{where}: no component {tag.Groups[1].Value}");
                    continue;
                }

                foreach (Match attribute in Attribute.Matches(tag.Groups[2].Value))
                {
                    string name = attribute.Groups[1].Value.Split(':')[0];
                    bool bind = name.StartsWith("@bind-", StringComparison.Ordinal);
                    name = bind ? name["@bind-".Length..] : name;
                    bool known = name.StartsWith('@') || name == "..." // the guide elides attributes as "..."
                        || component.GetGenericArguments().Any(a => a.Name == name)
                        || (IsParameter(component, name) && (!bind || IsParameter(component, name + "Changed")))
                        || (char.IsLower(name[0]) && component.GetProperties().Any(p => p.GetCustomAttribute<ParameterAttribute>()?.CaptureUnmatchedValues == true));
                    if (!known)
                    {
                        faults.Add($"{where}: {component.Name} has no parameter {attribute.Groups[1].Value}");
                    }
                }

                if (tag.Groups[3].Length > 0)
                {
                    continue;
                }

                // Between its tags: a child named like a RenderFragment parameter fills it; anything else is
                // ChildContent, which Razor passes by name and the renderer refuses at run time when it is missing.
                int start = tag.Index + tag.Length;
                (List<(string Name, int Start, int End)> children, int close) = Body(code, start);
                if (close < 0 || !code[close..].StartsWith($"</{tag.Groups[1].Value}>", StringComparison.Ordinal))
                {
                    faults.Add($"{where}: {component.Name} is not closed");
                    continue;
                }

                string content = code[start..close];
                foreach ((string name, int from, int to) in Enumerable.Reverse(children))
                {
                    if (IsFragment(component, name))
                    {
                        content = content.Remove(from - start, to - from);
                    }
                    else if (char.IsUpper(name[0]) && !Find(name).Any(typeof(IComponent).IsAssignableFrom))
                    {
                        faults.Add($"{where}: {component.Name} has no RenderFragment {name}");
                    }
                }

                if (Regex.Replace(content, @"@\*.*?\*@", "", RegexOptions.Singleline).Trim().Length > 0 && !IsParameter(component, "ChildContent"))
                {
                    faults.Add($"{where}: {component.Name} takes no child content");
                }
            }

            // A tag the pattern cannot read would go unchecked. A generic argument such as <DxX.Entry> is not a tag.
            foreach (Match open in Regex.Matches(code, @"<Dx\w+(?![\w.])"))
            {
                if (!read.Contains(open.Index))
                {
                    faults.Add($"{where}: cannot read the tag {open.Value}");
                }
            }

            foreach (Match member in Regex.Matches(code, @"\b([A-Z]\w*)\.([A-Z]\w*)\b"))
            {
                Type[] types = Find(member.Groups[1].Value);
                if (types.Length > 0 && !types.Any(t => t.GetMember(member.Groups[2].Value, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).Length > 0))
                {
                    faults.Add($"{where}: no {member.Value}");
                }
            }
        }

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults)); // Assert.Empty cuts each fault short
    }

    [Fact]
    public void The_excel_samples_read_only_viewer_shows_saved_values_and_the_editable_one_formulas()
    {
        string usage = Sample("Excel.razor");
        MatchCollection viewers = Regex.Matches(usage, """<DxSpreadsheetViewer Workbook="(\w+)"( Editable="true")? />""");
        Assert.Equal(2, viewers.Count);
        foreach (Match viewer in viewers)
        {
            string reader = Regex.Match(usage, $@"Workbook {viewer.Groups[1].Value} = XlsxReader\.(\w+)\(bytes\)").Groups[1].Value;
            Workbook workbook = (Workbook)typeof(XlsxReader).GetMethod(reader, [typeof(byte[])])!.Invoke(null, [Xlsx])!;
            Assert.Equal(viewer.Groups[2].Success ? "=A2*3" : "6", workbook.Sheets[0].Rows[1][1]);
        }
    }

    [Fact]
    public void The_htmx_sample_renders_its_workbook()
    {
        Match tag = Regex.Match(Sample("HtmxDoc.razor"), """<DxHtmxDocumentViewer((?:\s+\w+="[^"]*")*)\s*/>""");
        Assert.True(tag.Success);
        IRenderedComponent<DxHtmxDocumentViewer> viewer = Render<DxHtmxDocumentViewer>(b =>
        {
            b.OpenComponent<DxHtmxDocumentViewer>(0);
            foreach (Match attribute in Regex.Matches(tag.Groups[1].Value, """(\w+)="([^"]*)"""))
            {
                // A string is a literal, an enum names its member, anything else is a variable: the workbook's bytes.
                Type type = typeof(DxHtmxDocumentViewer).GetProperty(attribute.Groups[1].Value)!.PropertyType;
                b.AddAttribute(1, attribute.Groups[1].Value, type == typeof(string) ? attribute.Groups[2].Value
                    : type.IsEnum ? Enum.Parse(type, attribute.Groups[2].Value.Split('.')[^1])
                    : Xlsx);
            }

            b.CloseComponent();
        });

        Assert.Empty(viewer.FindAll(".dx-htmxdoc-empty"));
        Assert.Equal(["2", "6"], viewer.FindAll("tbody td").Select(c => c.TextContent).ToArray());
    }

    // Balanced ( ) and [ ] around C# that may hold strings.
    private const string Balanced = """(?>"[^"]*"|[^"()\[\]]+|[(\[](?<d>)|[)\]](?<-d>))*(?(d)(?!))""";

    // An attribute's value. Quotes nest only inside the brackets of an @ expression, @(...) or @Loc("..."): Razor ends
    // any other value at its next quote, so Tags="[new("A", "/a")]" does not compile.
    private const string Value = $"""(?:="(?:[^"@]|@\({Balanced}\)|(?>@\w+(?:\.\w+|\({Balanced}\)|\[{Balanced}\])*))*"|='[^']*')?""";
    private static readonly Regex Tag = new($"""<(Dx\w+)((?:\s+[@\w:.-]+{Value})*)\s*(/?)>""");
    private static readonly Regex Attribute = new($"""\s+([@\w:.-]+){Value}""");
    private static readonly Regex Element = new($"""<(/?)([A-Za-z][\w.]*)(?:\s+[@\w:.-]+{Value})*\s*(/?)>""");

    private static Type[] Find(string name) => [.. Library.Where(t => t.Name.Split('`')[0] == name)];

    private static bool IsParameter(Type component, string name) =>
        component.GetProperty(name)?.GetCustomAttribute<ParameterAttribute>() is not null;

    private static bool IsFragment(Type component, string name) =>
        IsParameter(component, name) && component.GetProperty(name)!.PropertyType is var type
        && (type == typeof(RenderFragment) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(RenderFragment<>)));

    // The elements directly inside the one whose open tag ends at start, and where its closing tag starts (-1: none).
    private static (List<(string Name, int Start, int End)> Children, int Close) Body(string code, int start)
    {
        List<(string Name, int Start, int End)> children = [];
        int depth = 0;
        foreach (Match element in Element.Matches(code, start))
        {
            if (element.Groups[1].Length > 0)
            {
                if (depth == 0)
                {
                    return (children, element.Index);
                }

                if (--depth == 0)
                {
                    children[^1] = children[^1] with { End = element.Index + element.Length };
                }
            }
            else
            {
                if (depth == 0)
                {
                    children.Add((element.Groups[2].Value, element.Index, element.Index + element.Length));
                }

                depth += element.Groups[3].Length == 0 ? 1 : 0;
            }
        }

        return (children, -1);
    }

    private static string Sample(string page) => Samples().Single(s => s.Where == page).Code;

    // The CodeBlock code on each page (a raw string constant or an inline literal), ComponentCatalog's examples
    // and the fenced code of blazordx-llms.md, the guide /docs offers for download.
    private static IEnumerable<(string Where, string Code)> Samples()
    {
        foreach (string page in Directory.EnumerateFiles(Demo, "*.razor", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]")))
        {
            string text = File.ReadAllText(page);
            if (!text.Contains("<CodeBlock", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match literal in Regex.Matches(text, """Code='@\("((?:[^"\\]|\\.)*)"\)'"""))
            {
                yield return (Path.GetFileName(page), Regex.Unescape(literal.Groups[1].Value));
            }

            foreach (Match constant in Regex.Matches(text, """"string \w+ = """(.*?)""";"""", RegexOptions.Singleline))
            {
                yield return (Path.GetFileName(page), constant.Groups[1].Value);
            }
        }

        string catalog = File.ReadAllText(Path.Combine(Demo, "BlazorDX.Demo.Client", "Docs", "ComponentCatalog.cs"));
        foreach (Match example in Regex.Matches(catalog, """"\["(\w+)"\] = """(.*?)""",?"""", RegexOptions.Singleline))
        {
            yield return ($"/docs/{example.Groups[1].Value}", example.Groups[2].Value);
        }

        string guide = File.ReadAllText(Path.Combine(Demo, "BlazorDX.Demo", "wwwroot", "blazordx-llms.md"));
        foreach (Match fence in Regex.Matches(guide, "```\\w*\\r?\\n(.*?)```", RegexOptions.Singleline))
        {
            yield return ($"blazordx-llms.md:{guide[..fence.Index].Count(c => c == '\n') + 1}", fence.Groups[1].Value);
        }
    }
}
