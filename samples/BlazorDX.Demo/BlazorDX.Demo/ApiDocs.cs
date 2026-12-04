using System.Text;
using System.Xml.Linq;

namespace BlazorDX.Demo;

/// <summary>
/// Reads the libraries' XML doc comments for the docs pages' parameter tables. It runs on the server, which
/// renders those pages, so the descriptions are in the HTML and the WebAssembly client parses no XML.
/// </summary>
/// <remarks>
/// The files are the ones each library stages as <c>_content/&lt;lib&gt;/api-docs.xml</c>. The build and publish
/// copy them next to the app's assemblies as <c>&lt;lib&gt;.xml</c>, which is where this looks, so it reads
/// the same text under <c>dotnet run</c> and in the container.
/// </remarks>
public static class ApiDocs
{
    /// <summary>Member id (<c>P:BlazorDX.Components.DxDialog.Open</c>) to its summary as plain text.</summary>
    /// <param name="directory">The folder holding <c>BlazorDX.Components.xml</c> and <c>BlazorDX.Primitives.xml</c>.</param>
    /// <returns>Every member that has a summary; a missing file adds nothing, so its rows render blank.</returns>
    public static Dictionary<string, string> Load(string directory)
    {
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        foreach (string lib in new[] { "BlazorDX.Components", "BlazorDX.Primitives" })
        {
            string path = Path.Combine(directory, lib + ".xml");
            if (!File.Exists(path))
            {
                continue;
            }

            foreach (XElement member in XDocument.Load(path).Descendants("member"))
            {
                string? name = member.Attribute("name")?.Value;
                XElement? summary = member.Element("summary");
                if (name is not null && summary is not null)
                {
                    map[name] = Flatten(summary);
                }
            }
        }

        return map;
    }

    // A <summary> as plain text. <see cref>, <paramref> and <see langword> become their short names, which
    // XElement.Value would drop (they carry their text in an attribute), leaving a hole in the sentence.
    private static string Flatten(XElement summary)
    {
        StringBuilder sb = new();
        foreach (XNode node in summary.Nodes())
        {
            sb.Append(node switch
            {
                XText text => text.Value,
                XElement el when el.Name == "see" || el.Name == "seealso" =>
                    ShortName(el.Attribute("cref")?.Value) ?? el.Attribute("langword")?.Value ?? el.Value,
                XElement el when el.Name == "paramref" || el.Name == "typeparamref" => el.Attribute("name")?.Value,
                XElement el => el.Value,
                _ => null,
            });
        }

        return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    // "P:BlazorDX.Components.DxButton.Text" -> "Text": drops the id prefix, a method's parameter list and a
    // generic arity ("DataGridPrimitive`1" -> "DataGridPrimitive"), and keeps the last dotted segment.
    private static string? ShortName(string? cref)
    {
        if (string.IsNullOrEmpty(cref))
        {
            return null;
        }

        string id = cref.Length > 1 && cref[1] == ':' ? cref[2..] : cref;
        int paren = id.IndexOf('(', StringComparison.Ordinal);
        if (paren >= 0)
        {
            id = id[..paren];
        }

        id = id[(id.LastIndexOf('.') + 1)..];
        int tick = id.IndexOf('`', StringComparison.Ordinal);
        return tick >= 0 ? id[..tick] : id;
    }
}
