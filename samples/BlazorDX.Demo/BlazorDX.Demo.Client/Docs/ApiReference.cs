using System.Reflection;
using Microsoft.AspNetCore.Components;

namespace BlazorDX.Demo.Client.Docs;

/// <summary>One <c>[Parameter]</c> of a component: its name, type, default and description.</summary>
public readonly record struct ApiRow(string Name, string Type, string Default, string Description);

/// <summary>
/// A component's parameter reference: name, type and default by reflection, and each description from the
/// libraries' XML doc comments (ApiDocs in the demo host). The docs pages' table (DxApiTable) and the
/// /mcp tool get_component both read it, on the server. Reflection happens in the docs app only; the
/// BlazorDX libraries themselves stay reflection-free.
/// </summary>
public static class ApiReference
{
    /// <summary>The component's parameters, sorted by name.</summary>
    /// <param name="componentType">The component type to document.</param>
    /// <param name="docs">Member id (<c>P:BlazorDX.Components.DxDialog.Open</c>) to its summary.</param>
    public static List<ApiRow> For(Type componentType, IReadOnlyDictionary<string, string> docs)
    {
        List<ApiRow> rows = [];
        object? instance = null;
        if (!componentType.IsGenericTypeDefinition && !componentType.ContainsGenericParameters)
        {
            try { instance = Activator.CreateInstance(componentType); }
            catch { /* no parameterless ctor; defaults shown as — */ }
        }

        foreach (PropertyInfo prop in componentType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetCustomAttribute<ParameterAttribute>() is null)
            {
                continue;
            }

            rows.Add(new ApiRow(prop.Name, FriendlyType(prop.PropertyType), DefaultOf(prop, instance), DescriptionOf(prop, docs)));
        }

        rows.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
        return rows;
    }

    private static string DescriptionOf(PropertyInfo prop, IReadOnlyDictionary<string, string> docs)
    {
        Type declaring = prop.DeclaringType!;
        if (declaring.IsGenericType && !declaring.IsGenericTypeDefinition)
        {
            declaring = declaring.GetGenericTypeDefinition();
        }

        return docs.TryGetValue($"P:{declaring.FullName}.{prop.Name}", out string? text) ? text : string.Empty;
    }

    private static string DefaultOf(PropertyInfo prop, object? instance)
    {
        if (instance is null)
        {
            return "—";
        }

        object? value = prop.GetValue(instance);
        return value switch
        {
            null => "null",
            string s => s.Length == 0 ? "\"\"" : $"\"{s}\"",
            bool b => b ? "true" : "false",
            Enum e => e.ToString(),
            int or long or double or decimal => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "—",
            _ => "—",
        };
    }

    private static readonly Dictionary<Type, string> Aliases = new()
    {
        [typeof(bool)] = "bool", [typeof(int)] = "int", [typeof(long)] = "long",
        [typeof(double)] = "double", [typeof(decimal)] = "decimal", [typeof(string)] = "string",
        [typeof(object)] = "object",
    };

    private static string FriendlyType(Type t)
    {
        Type? underlying = Nullable.GetUnderlyingType(t);
        if (underlying is not null)
        {
            return FriendlyType(underlying) + "?";
        }

        if (t.IsGenericParameter)
        {
            return t.Name;
        }

        if (t.IsGenericType)
        {
            string name = t.Name[..t.Name.IndexOf('`')];
            string args = string.Join(", ", t.GetGenericArguments().Select(FriendlyType));
            return $"{name}<{args}>";
        }

        return Aliases.TryGetValue(t, out string? alias) ? alias : t.Name;
    }
}
