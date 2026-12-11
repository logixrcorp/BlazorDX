using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BlazorDX.Primitives.Forms;
using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// One property per DataAnnotations rule the generator reads, and some it does not read, so the generated
/// <c>Validate()</c> can be checked against <see cref="Validator"/> on the same model and input (IN-02, IN-05).
/// </summary>
[DxFormModel(Name = "annotation_parity")]
public sealed class AnnotationParity
{
    [Required(ErrorMessage = "Bitte einen Titel angeben.")]
    [StringLength(20, MinimumLength = 5)]
    public string? Title { get; set; } = "Valid title";

    [StringLength(10, MinimumLength = 3, ErrorMessage = "{0} needs {2} to {1} characters.")]
    public string? Code { get; set; }

    [MinLength(4)]
    public string? Pin { get; set; }

    [MaxLength(6, ErrorMessage = "{0} takes at most {1}.")]
    public string? Tag { get; set; }

    [RegularExpression("[0-9]{5}")]
    public string? Zip { get; set; }

    [RegularExpression("[a-z0-9]+", ErrorMessage = "{0} must match {1}.")]
    public string? Slug { get; set; }

    // RegularExpressionAttribute takes the first match, so "ab" fails: "a" matches and is not the whole value.
    [RegularExpression("a|ab")]
    public string? Choice { get; set; }

    [EmailAddress]
    [StringLength(100)]
    public string? Email { get; set; }

    [Range(1, 20, ErrorMessage = "{0} takes {1} to {2}.")]
    public int Seats { get; set; } = 5;

    // Backtracks exponentially on "aaa...a!": only a match timeout ends it.
    [RegularExpression("^(a+)+$")]
    public string? Runaway { get; set; }

    // Attributes the generator does not read: DataAnnotations checks them itself.
    [Url]
    [Display(Name = "Home page")]
    public string? Website { get; set; }

    [Phone]
    [StringLength(20)]
    public string? Mobile { get; set; }

    [CreditCard]
    [MaxLength(19)]
    public string? Card { get; set; }

    [StringLength(20)]
    public string? Nickname { get; set; }

    [Compare(nameof(Nickname))]
    [StringLength(20)]
    public string? NicknameAgain { get; set; }

    [AllowedValues("red", "green")]
    [Display(Name = "Colour")]
    public string? Colour { get; set; } = "red";

    [Even]
    [Range(0, 100)]
    public int Count { get; set; }

    [Range(typeof(decimal), "0", "9.99", ParseLimitsInInvariantCulture = true)]
    public decimal Price { get; set; }
}

/// <summary>A custom rule the generator cannot know.</summary>
public sealed class EvenAttribute() : ValidationAttribute("{0} must be even.")
{
    public override bool IsValid(object? value) => value is not int n || n % 2 == 0;
}

public sealed class DataAnnotationsParityTests
{
    private static readonly AnnotationParityFormModel Model = new();

    private static AnnotationParity With(string property, object? value)
    {
        AnnotationParity model = new();
        PropertyInfo info = typeof(AnnotationParity).GetProperty(property)!;
        info.SetValue(model, value is null ? null : Convert.ChangeType(value, info.PropertyType, CultureInfo.InvariantCulture));
        return model;
    }

    private static List<ValidationResult> Annotations(AnnotationParity model)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void The_default_model_is_valid_both_ways()
    {
        Assert.Empty(Annotations(new AnnotationParity()));
        Assert.Empty(Model.Validate(new AnnotationParity()));
    }

    /// <summary>
    /// The generated check and DataAnnotations fail the same fields. Two differences are deliberate and left
    /// out: the generated email shape is stricter than <see cref="EmailAddressAttribute"/> ("a@b" fails it),
    /// and a blank optional email passes, where <see cref="EmailAddressAttribute"/> fails an empty string.
    /// </summary>
    [Theory]
    [InlineData("Title", "abc")]               // below MinimumLength
    [InlineData("Title", "")]                  // [Required]
    [InlineData("Title", "123456789012345678901")]
    [InlineData("Title", "12345")]
    [InlineData("Code", "")]                   // MinimumLength fails an empty string too
    [InlineData("Code", null)]
    [InlineData("Code", "ab")]
    [InlineData("Code", "abc")]
    [InlineData("Pin", "abc")]                 // [MinLength]
    [InlineData("Pin", "abcd")]
    [InlineData("Tag", "abcdefg")]             // [MaxLength]
    [InlineData("Zip", "abc12345xyz")]         // contains the pattern, is not the pattern
    [InlineData("Zip", "12345\n")]             // $ matches before a final newline; a full match does not
    [InlineData("Zip", "12345")]
    [InlineData("Slug", "../etc/passwd")]
    [InlineData("Slug", "a;DROP TABLE x")]
    [InlineData("Slug", "abc123")]
    [InlineData("Choice", "ab")]
    [InlineData("Choice", "a")]
    [InlineData("Email", "not-an-email")]
    [InlineData("Email", "lead@team.io")]
    [InlineData("Seats", 0)]
    [InlineData("Seats", 21)]
    [InlineData("Seats", 20)]
    [InlineData("Website", "not a url")]       // the rest: attributes the generator does not read
    [InlineData("Website", "https://example.com")]
    [InlineData("Mobile", "call me")]
    [InlineData("Mobile", "+1 402 555 0100")]
    [InlineData("Card", "4111 1111 1111 1112")]
    [InlineData("Card", "4111 1111 1111 1111")]
    [InlineData("NicknameAgain", "Other")]
    [InlineData("Colour", "blue")]
    [InlineData("Count", 3)]
    [InlineData("Count", 4)]
    [InlineData("Count", 101)]
    [InlineData("Price", "10")]
    [InlineData("Price", "9.99")]
    public void Validate_fails_the_fields_DataAnnotations_fails(string property, object? value)
    {
        AnnotationParity model = With(property, value);

        string[] generated = Model.Validate(model).Select(e => e.Field).Distinct().Order().ToArray();
        string[] annotations = Annotations(model).SelectMany(r => r.MemberNames).Distinct().Order().ToArray();

        Assert.Equal(annotations, generated);
    }

    /// <summary>
    /// A custom <c>ErrorMessage</c> is kept, with its placeholders filled as DataAnnotations fills them, and an
    /// attribute the generator does not read gives DataAnnotations' own message.
    /// </summary>
    [Theory]
    [InlineData("Title", "")]
    [InlineData("Code", "ab")]
    [InlineData("Code", "abcdefghijk")]
    [InlineData("Tag", "abcdefg")]
    [InlineData("Slug", "a/b")]
    [InlineData("Seats", 0)]
    [InlineData("Seats", 21)]
    [InlineData("Website", "not a url")]
    [InlineData("NicknameAgain", "Other")]
    [InlineData("Count", 3)]
    [InlineData("Price", "10")]
    public void A_custom_ErrorMessage_reads_as_DataAnnotations_writes_it(string property, object? value)
    {
        AnnotationParity model = With(property, value);

        string expected = Assert.Single(Annotations(model)).ErrorMessage!;

        Assert.Equal(expected, Assert.Single(Model.Validate(model)).Message);
    }

    [Fact]
    public void Tool_arguments_go_through_the_same_checks()
    {
        IReadOnlyList<FormValidationError> errors = FormTool.ApplyArguments(Model, new AnnotationParity(),
            """{ "Code": "ab", "Zip": "x12345y", "Slug": "a;DROP TABLE x" }""");

        Assert.Equal(new[] { "Code", "Slug", "Zip" }, errors.Select(e => e.Field).Order().ToArray());
    }

    [Fact]
    public void Tool_arguments_meet_the_attributes_the_generator_does_not_read()
    {
        IReadOnlyList<FormValidationError> errors = FormTool.ApplyArguments(Model, new AnnotationParity(),
            """{ "Website": "javascript:alert(1)", "Colour": "blue", "Count": 3, "Price": 10 }""");

        Assert.Equal(new[] { "Colour", "Count", "Price", "Website" }, errors.Select(e => e.Field).Order().ToArray());
    }

    /// <summary>
    /// The email pattern backtracks quadratically on "a@" and a run of dots (IN-05). A field already over
    /// its maximum length reports that alone and never reaches the pattern.
    /// </summary>
    [Fact]
    public void An_email_over_its_maximum_length_reports_only_the_length()
    {
        AnnotationParity model = new() { Email = "a@" + new string('.', 40_000) + " " };

        FormValidationError error = Assert.Single(Model.Validate(model));

        Assert.Equal("Email must be 100 characters or fewer.", error.Message);
    }

    /// <summary>A pattern that runs past its match timeout fails the field, rather than holding the thread.</summary>
    [Fact]
    public async Task A_pattern_past_its_match_timeout_fails_the_field()
    {
        AnnotationParity model = new() { Runaway = new string('a', 40) + "!" };

        Task<IReadOnlyList<FormValidationError>> run = Task.Run(() => Model.Validate(model));

        Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30))));
        Assert.Equal("Runaway", Assert.Single(await run).Field);
    }
}
