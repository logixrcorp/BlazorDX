using System.Text.RegularExpressions;
using BlazorDX.Compute;
using BlazorDX.Interop;
using BlazorDX.Primitives.Grid;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>The row type from the quick start on blazordx.com and /docs (DocsHome.Row).</summary>
[GridRow]
public sealed class Person
{
    [GridColumn("Name", Order = 0)] public string Name { get; set; } = "";
    [GridColumn("Age", Order = 1)] public int Age { get; set; }
}

/// <summary>
/// The quick start on / and /docs as a test: the builder.Services calls are read from
/// DocsHome.Register, which both pages render, and the grid is a copy of DocsHome.Usage's. It
/// ended in a grid that throws while the docs called AddBlazorDXInterop, which registers no
/// IGridCompute.
/// </summary>
public sealed class QuickStartTests : AsyncBunitContext
{
    [Fact]
    public void The_documented_registration_renders_the_documented_grid()
    {
        string demo = Path.Combine(AuditChecklistDriftTests.RepositoryRoot(), "samples", "BlazorDX.Demo");
        string home = File.ReadAllText(Path.Combine(demo, "BlazorDX.Demo", "Components", "Pages", "Home.razor"));
        Assert.Contains("DocsHome.Register", home);

        string register = File.ReadAllText(Path.Combine(demo, "BlazorDX.Demo.Client", "Pages", "DocsHome.razor"));
        register = register[register.IndexOf("string Register = ", StringComparison.Ordinal)..];
        register = register[..register.IndexOf("\"\"\";", StringComparison.Ordinal)];
        MatchCollection calls = Regex.Matches(register, @"builder\.Services\.(\w+(?:<\w+>)?)\(\);");
        Assert.NotEmpty(calls);
        foreach (Match call in calls)
        {
            _ = call.Groups[1].Value switch
            {
                "AddBlazorDXCompute" => Services.AddBlazorDXCompute(),
                "AddBlazorDXInterop" => Services.AddBlazorDXInterop(),
                "AddScoped<ToastService>" => Services.AddScoped<ToastService>(),
                string other => throw new InvalidOperationException($"Teach this test the quick start's {other} call."),
            };
        }

        IRenderedComponent<DxDataGrid<Person>> grid = Render<DxDataGrid<Person>>(parameters => parameters
            .Add(g => g.Items, [new Person { Name = "Ada", Age = 36 }, new Person { Name = "Alan", Age = 41 }])
            .Add(g => g.Accessor, new PersonGridAccessor())
            .Add(g => g.Selectable, true)
            .Add(g => g.Filterable, true)
            .Add(g => g.ShowExport, true)
            .Add(g => g.KeyboardNavigation, true));

        Assert.Contains("role=\"grid\"", grid.Markup);
        Assert.Contains("Alan", grid.Markup);
    }
}
