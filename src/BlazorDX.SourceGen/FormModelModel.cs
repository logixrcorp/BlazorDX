using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace BlazorDX.SourceGen;

/// <summary>One <c>[DxField]</c> property discovered on a form model.</summary>
internal sealed record FormFieldDef(
    string PropertyName,
    string Label,
    string? Description,
    string Kind,              // FormFieldKind member name
    bool Required,
    int Order,
    double? Min,
    double? Max,
    int? MaxLength,
    string? Pattern,
    string? Placeholder,
    bool IsString,
    bool IsNullableValue,
    string UnderlyingFqn,     // non-nullable type FQN, for typed parse
    ImmutableArray<string> Choices,
    bool Sensitive,           // hidden from the AI tool surface (schema + ApplyArguments)
    string? DependsOn,        // PropertyName of the controlling field; null = always active
    string? DependsOnValue,
    string DependsOnOperator, // FormFieldDependsOnOperator member name
    // Object: the nested type's FQN. Array-of-nested: the ELEMENT type's FQN. Null
    // for every scalar field. For an Array field, null in BOTH this and
    // ArrayElementKind means the element type was neither [DxFormModel]-tagged nor a
    // recognized scalar -- FormModelDiagnostics reports DX2005 for that state.
    string? NestedTypeFqn = null,
    // Array-of-scalar only: the element's own scalar Kind (FormFieldKind member name).
    string? ArrayElementKind = null,
    // The FQN of the nested/element type's OWN generated "{Type}FormModel" descriptor
    // class (e.g. "global::Ns.AddressFormModel") -- set whenever NestedTypeFqn is.
    string? NestedDescriptorFqn = null,
    // Enum only: per-choice visible text from [Display(Name = ...)] on the members. Default
    // (empty) when no member declares one, which is the common case.
    ImmutableArray<string> ChoiceLabels = default,
    // [StringLength(MinimumLength)] or [MinLength] on a string. Null = no lower bound.
    int? MinLength = null,
    // A DataAnnotations ErrorMessage, already filled in, for the check its attribute drives. Null = the
    // generator's own English text.
    string? RequiredMessage = null,
    string? MaxLengthMessage = null,
    string? MinLengthMessage = null,
    string? PatternMessage = null,
    string? RangeMessage = null,
    // Each ValidationAttribute the generator does not read, as C# that builds it: Validate() runs it through
    // DataAnnotations itself. Default (empty) when there is none.
    ImmutableArray<string> OtherRules = default);

/// <summary>Everything the form emitter needs about a <c>[DxFormModel]</c> type.</summary>
internal sealed record FormModelDef(
    string? Namespace,
    string TypeName,
    string Accessibility,
    string ToolName,
    string? ToolDescription,
    ImmutableArray<FormFieldDef> Fields,
    bool Validatable);   // implements IValidatableObject → run its cross-field Validate too

/// <summary>
/// Reads the <c>[DxFormModel]</c> / <c>[DxField]</c> attributes off a symbol — and, for
/// teams that already annotate their models, the standard
/// <c>System.ComponentModel.DataAnnotations</c> attributes (<c>[Required]</c>,
/// <c>[StringLength]</c> (with <c>MinimumLength</c>)/<c>[MaxLength]</c>/<c>[MinLength]</c>, <c>[Range]</c>,
/// <c>[RegularExpression]</c>, <c>[EmailAddress]</c>, <c>[Display]</c>/<c>[DisplayName]</c>, <c>[DataType]</c>). So an
/// existing DataAnnotations model becomes a BlazorDX form + AI tool with one class-level
/// attribute, and its fields are read and checked without reflection: a pattern must match the
/// whole value, as <c>RegularExpressionAttribute</c> requires, and an attribute's <c>ErrorMessage</c>
/// is kept. Any other validation attribute on a field (<c>[Url]</c>, <c>[Phone]</c>, <c>[Compare]</c>,
/// <c>[CreditCard]</c>, a custom one, a <c>[Range]</c> over a <c>Type</c>) is built as written and run through
/// DataAnnotations itself, after the field's own checks pass. A model implementing
/// <c>IValidatableObject</c> also gets its cross-field <c>Validate</c> run, through a
/// <c>ValidationContext</c>, which .NET marks as not trim-safe.
/// </summary>
internal static class FormModelAnalysis
{
    private const string FieldAttribute = "BlazorDX.Primitives.Forms.DxFieldAttribute";
    private const string AiHiddenAttribute = "BlazorDX.Primitives.Forms.AiHiddenAttribute";
    private const string ModelAttribute = "BlazorDX.Primitives.Forms.DxFormModelAttribute";

    private const string DaNs = "System.ComponentModel.DataAnnotations.";
    private const string RequiredAttr = DaNs + "RequiredAttribute";
    private const string StringLengthAttr = DaNs + "StringLengthAttribute";
    private const string MaxLengthAttr = DaNs + "MaxLengthAttribute";
    private const string MinLengthAttr = DaNs + "MinLengthAttribute";
    private const string RangeAttr = DaNs + "RangeAttribute";
    private const string RegexAttr = DaNs + "RegularExpressionAttribute";
    private const string EmailAttr = DaNs + "EmailAddressAttribute";
    private const string DisplayAttr = DaNs + "DisplayAttribute";
    private const string DataTypeAttr = DaNs + "DataTypeAttribute";
    private const string ValidationAttr = DaNs + "ValidationAttribute";
    private const string DisplayNameAttr = "System.ComponentModel.DisplayNameAttribute";
    private const string ValidatableInterface = "System.ComponentModel.DataAnnotations.IValidatableObject";

    // A pragmatic email shape — also flows into the AI tool's JSON-Schema "pattern".
    private const string EmailPattern = @"^[^@\s]+@[^@\s]+\.[^@\s]+$";

    public static (FormModelDef Model, ImmutableArray<Diagnostic> Diagnostics) Build(
        INamedTypeSymbol type, AttributeData modelAttribute)
    {
        string? ns = type.ContainingNamespace.IsGlobalNamespace
            ? null
            : type.ContainingNamespace.ToDisplayString();
        string accessibility = type.DeclaredAccessibility == Accessibility.Public ? "public" : "internal";

        string toolName = ReadNamedString(modelAttribute, "Name") ?? ToSnakeCase(type.Name);
        string? toolDescription = ReadNamedString(modelAttribute, "Description");
        bool validatable = type.AllInterfaces.Any(i => i.ToDisplayString() == ValidatableInterface);

        (ImmutableArray<FormFieldDef> fields0, ImmutableArray<(string PropertyName, Diagnostic Diagnostic)> shapeDiagnostics) = ReadFields(type);
        ImmutableArray<FormFieldDef> fields = fields0;

        ImmutableArray<Diagnostic>.Builder diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        HashSet<string> badShape = new();
        foreach ((string propertyName, Diagnostic diagnostic) in shapeDiagnostics)
        {
            // DX2008/DX2009: an Object/array-of-nested field referencing a type that
            // has no discovered fields, or no accessible parameterless constructor.
            diagnostics.Add(diagnostic);
            badShape.Add(propertyName);
        }

        // Validate DependsOn references (DX2001-DX2004, DX2007) and array-element
        // shape (DX2005) after the full field set is known — each rule needs to see
        // every field, not just the one being checked.
        HashSet<string> badDependsOn = new();
        foreach ((FormFieldDef field, DiagnosticDescriptor descriptor) in FormModelDiagnostics.Validate(fields))
        {
            Location location = type.GetMembers(field.PropertyName)
                .OfType<IPropertySymbol>()
                .FirstOrDefault()
                ?.Locations.FirstOrDefault() ?? Location.None;
            diagnostics.Add(Diagnostic.Create(descriptor, location, field.PropertyName, field.DependsOn));

            if (descriptor == FormModelDiagnostics.InvalidCollectionElement)
            {
                badShape.Add(field.PropertyName);
            }
            else
            {
                badDependsOn.Add(field.PropertyName);
            }
        }

        if (badShape.Count > 0)
        {
            // Best-effort: fall a malformed Object/Array field back to a plain Text
            // field so Emit() never has to special-case an invalid shape — the
            // diagnostic above is what the author sees, not a cascade of secondary
            // compiler errors from broken generated code.
            fields = fields
                .Select(f => badShape.Contains(f.PropertyName)
                    ? f with
                    {
                        Kind = "Text", NestedTypeFqn = null, ArrayElementKind = null, NestedDescriptorFqn = null,
                        UnderlyingFqn = "string", IsString = true, Choices = ImmutableArray<string>.Empty,
                    }
                    : f)
                .ToImmutableArray();
        }

        if (badDependsOn.Count > 0)
        {
            // Best-effort: strip the bad DependsOn so the emitted .g.cs stays syntactically
            // valid. The diagnostic above is what the author sees, not a cascade of
            // secondary compiler errors from broken generated code.
            fields = fields
                .Select(f => badDependsOn.Contains(f.PropertyName) ? f with { DependsOn = null } : f)
                .ToImmutableArray();
        }

        FormModelDef model = new(ns, type.Name, accessibility, toolName, toolDescription, fields, validatable);
        return (model, diagnostics.ToImmutable());
    }

    private static (ImmutableArray<FormFieldDef> Fields, ImmutableArray<(string PropertyName, Diagnostic Diagnostic)> ShapeDiagnostics) ReadFields(INamedTypeSymbol type)
    {
        ImmutableArray<FormFieldDef>.Builder builder = ImmutableArray.CreateBuilder<FormFieldDef>();
        ImmutableArray<(string PropertyName, Diagnostic Diagnostic)>.Builder shapeDiagnostics =
            ImmutableArray.CreateBuilder<(string, Diagnostic)>();
        foreach (ISymbol member in type.GetMembers())
        {
            if (member is not IPropertySymbol property || property.SetMethod is null)
            {
                continue;
            }

            AttributeData? field = Find(property, FieldAttribute);

            // A property is a form field if it carries [DxField] or any recognized
            // DataAnnotations attribute — otherwise it's left out (explicit over implicit).
            if (field is null && !HasDataAnnotations(property))
            {
                continue;
            }

            string label = FieldLabel(field) ?? DisplayName(property) ?? property.Name;
            string? description = ReadNamedString(field, "Description") ?? DisplayProp(property, "Description");
            bool required = ReadNamedBool(field, "Required") || Has(property, RequiredAttr);
            string? requiredMessage = Find(property, RequiredAttr) is { } requiredAttribute ? Message(requiredAttribute, label) : null;
            int order = ReadNamedInt(field, "Order") ?? DisplayOrder(property) ?? 0;
            bool sensitive = ReadNamedBool(field, "Sensitive") || Has(property, AiHiddenAttribute);
            string? dependsOn = ReadNamedString(field, "DependsOn");
            string? dependsOnValue = ReadNamedString(field, "DependsOnValue");
            string dependsOnOperator = ReadNamedEnumMember(field, "DependsOnOperator") ?? "Equals";

            // ---- List<T>: array of nested [DxFormModel] objects, or array of scalars ----
            // Checked before Underlying()'s Nullable<T> unwrap below: List<T> is a
            // reference type and never goes through that path.
            if (TryGetListElementType(property.Type, out ITypeSymbol? elementType))
            {
                string elementFqn = elementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                string? nestedFqn = null;
                string? arrayElementKind = null;
                ImmutableArray<string> arrayChoices = ImmutableArray<string>.Empty;

                string? nestedDescriptorFqn = null;
                if (HasAttribute(elementType, ModelAttribute))
                {
                    nestedFqn = elementFqn;
                    nestedDescriptorFqn = DescriptorFqn(elementType);
                    CheckNestedTargetShape(property, elementType, shapeDiagnostics);
                }
                else if (TryScalarKind(elementType, out string scalarKind, out ImmutableArray<string> scalarChoices))
                {
                    arrayElementKind = scalarKind;
                    arrayChoices = scalarChoices;
                }
                // else: element is neither [DxFormModel]-tagged nor a recognized scalar.
                // Both nestedFqn/arrayElementKind stay null -- FormModelDiagnostics
                // reports DX2005 for that state.

                builder.Add(new FormFieldDef(
                    property.Name, label, description, "Array", required, order,
                    null, null, null, null, null,
                    false, false, elementFqn, arrayChoices, sensitive,
                    dependsOn, dependsOnValue, dependsOnOperator,
                    NestedTypeFqn: nestedFqn, ArrayElementKind: arrayElementKind, NestedDescriptorFqn: nestedDescriptorFqn,
                    RequiredMessage: requiredMessage));
                continue;
            }

            // ---- Some other collection shape (T[]/IList<T>/etc.) -- always DX2005 ----
            if (IsOtherCollectionShape(property.Type))
            {
                builder.Add(new FormFieldDef(
                    property.Name, label, description, "Array", required, order,
                    null, null, null, null, null,
                    false, false, property.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    ImmutableArray<string>.Empty, sensitive,
                    dependsOn, dependsOnValue, dependsOnOperator,
                    NestedTypeFqn: null, ArrayElementKind: null));
                continue;
            }

            // ---- Nested [DxFormModel] object ----
            if (HasAttribute(property.Type, ModelAttribute))
            {
                string nestedFqn = property.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                CheckNestedTargetShape(property, property.Type, shapeDiagnostics);
                builder.Add(new FormFieldDef(
                    property.Name, label, description, "Object", required, order,
                    null, null, null, null, null,
                    false, false, nestedFqn, ImmutableArray<string>.Empty, sensitive,
                    dependsOn, dependsOnValue, dependsOnOperator,
                    NestedTypeFqn: nestedFqn, ArrayElementKind: null, NestedDescriptorFqn: DescriptorFqn(property.Type),
                    RequiredMessage: requiredMessage));
                continue;
            }

            // ---- Scalar (unchanged) ----
            ITypeSymbol underlying = Underlying(property.Type, out bool isNullableValue);
            bool isString = property.Type.SpecialType == SpecialType.System_String;
            bool multiline = ReadNamedBool(field, "Multiline") || IsMultilineDataType(property);
            (double? rangeMin, double? rangeMax, string? rangeMessage) = ReadRange(property, label);
            double? min = ReadNamedDouble(field, "Min");
            double? max = ReadNamedDouble(field, "Max");
            (int? maxLength, string? maxLengthMessage, int? minLength, string? minLengthMessage) = ReadLength(property, label);
            if (ReadNamedInt(field, "MaxLength") is { } dxMaxLength and > 0)
            {
                (maxLength, maxLengthMessage) = (dxMaxLength, null);
            }

            (string? pattern, string? patternMessage) = ReadNamedString(field, "Pattern") is { } dxPattern
                ? (dxPattern, null)
                : ReadPattern(property, label);

            ImmutableArray<string> choices = underlying.TypeKind == TypeKind.Enum
                ? underlying.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsConst).Select(f => f.Name).ToImmutableArray()
                : ImmutableArray<string>.Empty;
            ImmutableArray<string> choiceLabels = EnumChoiceLabels(underlying);

            builder.Add(new FormFieldDef(
                property.Name,
                label,
                description,
                Kind(underlying, isString, multiline),
                required,
                order,
                min ?? rangeMin,
                max ?? rangeMax,
                maxLength,
                pattern,
                ReadNamedString(field, "Placeholder") ?? DisplayProp(property, "Prompt"),
                isString,
                isNullableValue,
                underlying.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                choices,
                sensitive,
                dependsOn,
                dependsOnValue,
                dependsOnOperator,
                ChoiceLabels: choiceLabels,
                MinLength: minLength,
                RequiredMessage: requiredMessage,
                MaxLengthMessage: maxLengthMessage,
                MinLengthMessage: minLengthMessage,
                PatternMessage: patternMessage,
                RangeMessage: min is null && max is null ? rangeMessage : null,
                OtherRules: OtherRules(property, rangeRead: rangeMin is not null)));
        }

        builder.Sort(static (a, b) => a.Order.CompareTo(b.Order));
        return (builder.ToImmutable(), shapeDiagnostics.ToImmutable());
    }

    // DX2008/DX2009 for an Object/array-of-nested field's referenced type. Both checks
    // are flat, single-level symbol scans (never recurse into the referenced type's
    // OWN Object/Array fields), so they stay safe even across a genuine reference
    // cycle — DX2006's whole-compilation pass is what catches cycles themselves.
    private static void CheckNestedTargetShape(
        IPropertySymbol property, ITypeSymbol target,
        ImmutableArray<(string PropertyName, Diagnostic Diagnostic)>.Builder shapeDiagnostics)
    {
        Location location = property.Locations.FirstOrDefault() ?? Location.None;

        if (!HasAnyFormField(target))
        {
            shapeDiagnostics.Add((property.Name,
                Diagnostic.Create(FormModelDiagnostics.ZeroFieldsTarget, location, property.Name, target.Name)));
        }

        if (!HasAccessibleParameterlessConstructor(target))
        {
            shapeDiagnostics.Add((property.Name,
                Diagnostic.Create(FormModelDiagnostics.NoParameterlessConstructor, location, property.Name, target.Name)));
        }
    }

    private static bool HasAnyFormField(ITypeSymbol type)
    {
        foreach (ISymbol member in type.GetMembers())
        {
            if (member is IPropertySymbol { SetMethod: not null } property
                && (Find(property, FieldAttribute) is not null || HasDataAnnotations(property)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAccessibleParameterlessConstructor(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        foreach (IMethodSymbol ctor in named.InstanceConstructors)
        {
            if (ctor.Parameters.Length == 0 && ctor.DeclaredAccessibility == Accessibility.Public)
            {
                return true;
            }
        }

        return false;
    }

    // ---- DataAnnotations readers ----

    private static bool HasDataAnnotations(IPropertySymbol property)
    {
        foreach (AttributeData attribute in property.GetAttributes())
        {
            string? name = attribute.AttributeClass?.ToDisplayString();
            if (name is RequiredAttr or StringLengthAttr or MaxLengthAttr or MinLengthAttr or RangeAttr
                or RegexAttr or EmailAttr or DisplayAttr or DataTypeAttr or DisplayNameAttr)
            {
                return true;
            }
        }

        return false;
    }

    private static string? FieldLabel(AttributeData? field) =>
        field is { ConstructorArguments.Length: > 0 } && field.ConstructorArguments[0].Value is string l ? l : null;

    private static string? DisplayName(IPropertySymbol property)
    {
        AttributeData? display = Find(property, DisplayAttr);
        if (display is not null && ReadNamedString(display, "Name") is { } name)
        {
            return name;
        }

        AttributeData? displayName = Find(property, DisplayNameAttr);
        return displayName is { ConstructorArguments.Length: > 0 } && displayName.ConstructorArguments[0].Value is string d
            ? d
            : null;
    }

    private static string? DisplayProp(IPropertySymbol property, string named) =>
        Find(property, DisplayAttr) is { } display ? ReadNamedString(display, named) : null;

    private static int? DisplayOrder(IPropertySymbol property) =>
        Find(property, DisplayAttr) is { } display ? ReadNamedInt(display, "Order") : null;

    // [StringLength] gives both bounds; [MaxLength] and [MinLength] fill whichever it leaves unset.
    private static (int? Max, string? MaxMessage, int? Min, string? MinMessage) ReadLength(IPropertySymbol property, string label)
    {
        int? max = null;
        int? min = null;
        string? maxMessage = null;
        string? minMessage = null;
        if (Find(property, StringLengthAttr) is { ConstructorArguments.Length: > 0 } sl
            && sl.ConstructorArguments[0].Value is int slMax)
        {
            int slMin = ReadNamedInt(sl, "MinimumLength") ?? 0;
            string? message = Message(sl, label, slMax, slMin);
            if (slMax > 0)
            {
                (max, maxMessage) = (slMax, message);
            }

            if (slMin > 0)
            {
                (min, minMessage) = (slMin, message);
            }
        }

        if (max is null && Find(property, MaxLengthAttr) is { ConstructorArguments.Length: > 0 } ml
            && ml.ConstructorArguments[0].Value is int n and > 0)
        {
            (max, maxMessage) = (n, Message(ml, label, n));
        }

        if (min is null && Find(property, MinLengthAttr) is { ConstructorArguments.Length: > 0 } mn
            && mn.ConstructorArguments[0].Value is int m and > 0)
        {
            (min, minMessage) = (m, Message(mn, label, m));
        }

        return (max, maxMessage, min, minMessage);
    }

    private static (string? Pattern, string? Message) ReadPattern(IPropertySymbol property, string label)
    {
        if (Find(property, RegexAttr) is { ConstructorArguments.Length: > 0 } regex
            && regex.ConstructorArguments[0].Value is string pattern)
        {
            return (pattern, Message(regex, label, pattern));
        }

        return Find(property, EmailAttr) is { } email ? (EmailPattern, Message(email, label)) : (null, null);
    }

    private static (double? Min, double? Max, string? Message) ReadRange(IPropertySymbol property, string label)
    {
        AttributeData? range = Find(property, RangeAttr);
        if (range is { ConstructorArguments.Length: 2 }
            && AsDouble(range.ConstructorArguments[0]) is { } min
            && AsDouble(range.ConstructorArguments[1]) is { } max)
        {
            return (min, max, Message(range, label, range.ConstructorArguments[0].Value, range.ConstructorArguments[1].Value));
        }

        return (null, null, null);   // the (Type, string, string) overload: OtherRules runs it through DataAnnotations
    }

    // Every ValidationAttribute on the property that the checks above do not read, as C# that builds it with
    // the same arguments, so the generated Validate() can run it through DataAnnotations rather than drop it.
    private static ImmutableArray<string> OtherRules(IPropertySymbol property, bool rangeRead)
    {
        ImmutableArray<string>.Builder rules = ImmutableArray.CreateBuilder<string>();
        foreach (AttributeData attribute in property.GetAttributes())
        {
            string? name = attribute.AttributeClass?.ToDisplayString();
            if (name is RequiredAttr or StringLengthAttr or MaxLengthAttr or MinLengthAttr or RegexAttr or EmailAttr or DataTypeAttr
                || (name == RangeAttr && rangeRead)
                || !IsValidationAttribute(attribute.AttributeClass))
            {
                continue;
            }

            string arguments = string.Join(", ", attribute.ConstructorArguments.Select(Render));
            string named = string.Join(", ", attribute.NamedArguments.Select(a => $"{a.Key} = {Render(a.Value)}"));
            rules.Add($"new {attribute.AttributeClass!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}({arguments}) {{ {named} }}");
        }

        return rules.ToImmutable();
    }

    private static bool IsValidationAttribute(INamedTypeSymbol? type)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (type.ToDisplayString() == ValidationAttr)
            {
                return true;
            }
        }

        return false;
    }

    // An attribute argument as C#. ToCSharpString writes an array as "{ ... }", which is not an expression.
    private static string Render(TypedConstant value) => value.Kind == TypedConstantKind.Array && !value.IsNull
        ? $"new {value.Type!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)} {{ {string.Join(", ", value.Values.Select(Render))} }}"
        : value.ToCSharpString();

    // An attribute's ErrorMessage, filled in as ValidationAttribute.FormatErrorMessage fills it: {0} is the
    // field's display name, then the attribute's own values in its order. Null keeps the generator's text.
    private static string? Message(AttributeData attribute, string label, params object?[] values)
    {
        if (ReadNamedString(attribute, "ErrorMessage") is not { } format)
        {
            return null;
        }

        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, new object?[] { label }.Concat(values).ToArray());
        }
        catch (FormatException)
        {
            return format;   // DataAnnotations throws at validation time; the text as written serves better
        }
    }

    private static double? AsDouble(TypedConstant value) => value.Value switch
    {
        int i => i,
        double d => d,
        long l => l,
        _ => null,
    };

    private static bool IsMultilineDataType(IPropertySymbol property)
    {
        // [DataType(DataType.MultilineText)] → MultilineText is enum member value 9.
        return Find(property, DataTypeAttr) is { ConstructorArguments.Length: > 0 } dt
            && dt.ConstructorArguments[0].Value is int kind && kind == 9;
    }

    private static bool Has(IPropertySymbol property, string fqn) => Find(property, fqn) is not null;

    private static string Kind(ITypeSymbol underlying, bool isString, bool multiline)
    {
        if (isString)
        {
            return multiline ? "Multiline" : "Text";
        }

        if (underlying.TypeKind == TypeKind.Enum)
        {
            return "Enum";
        }

        if (underlying.SpecialType == SpecialType.System_Boolean)
        {
            return "Bool";
        }

        if (IsInteger(underlying))
        {
            return "Integer";
        }

        if (IsFloating(underlying))
        {
            return "Number";
        }

        string name = underlying.ToDisplayString();
        if (name is "System.DateTime" or "System.DateOnly" or "System.DateTimeOffset")
        {
            return "Date";
        }

        return "Text";
    }

    private static bool IsInteger(ITypeSymbol t) => t.SpecialType
        is SpecialType.System_Byte or SpecialType.System_SByte
        or SpecialType.System_Int16 or SpecialType.System_UInt16
        or SpecialType.System_Int32 or SpecialType.System_UInt32
        or SpecialType.System_Int64 or SpecialType.System_UInt64;

    private static bool IsFloating(ITypeSymbol t) => t.SpecialType
        is SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal;

    // Recognizes exactly List<T> (not T[]/IList<T>/ICollection<T>/etc. — see
    // IsOtherCollectionShape) so array fields support the simple "replace the whole
    // collection" mutation semantics ApplyArguments/rendering rely on.
    private static bool TryGetListElementType(ITypeSymbol type, out ITypeSymbol elementType)
    {
        if (type is INamedTypeSymbol { Name: "List", TypeArguments.Length: 1 } named
            && named.ContainingNamespace.ToDisplayString() == "System.Collections.Generic")
        {
            elementType = named.TypeArguments[0];
            return true;
        }

        elementType = null!;
        return false;
    }

    // A property typed as some other recognizable collection shape — reported as
    // DX2005 rather than silently misclassified as a scalar Text field.
    private static bool IsOtherCollectionShape(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            return false;
        }

        if (type is IArrayTypeSymbol)
        {
            return true;
        }

        return type is INamedTypeSymbol { IsGenericType: true } named
            && named.ContainingNamespace.ToDisplayString() == "System.Collections.Generic"
            && named.Name is "IList" or "ICollection" or "IReadOnlyList" or "IReadOnlyCollection"
                or "IEnumerable" or "ISet" or "HashSet" or "SortedSet" or "LinkedList" or "Queue" or "Stack";
    }

    // The FQN of a [DxFormModel] type's own generated descriptor class, matching
    // FormModelGenerator.Emit's naming convention ("{TypeName}FormModel" in the same
    // namespace). Computed from the symbol directly rather than string-split from a
    // FQN, since a nested/array-element type's own generator invocation runs
    // independently and this reference is resolved only at the compiler's final emit
    // pass (see the ADR/design notes) -- no dependency on that invocation's output.
    private static string DescriptorFqn(ITypeSymbol type) =>
        type.ContainingNamespace.IsGlobalNamespace
            ? $"global::{type.Name}FormModel"
            : $"global::{type.ContainingNamespace.ToDisplayString()}.{type.Name}FormModel";

    private static bool HasAttribute(ITypeSymbol type, string fqn)
    {
        foreach (AttributeData attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == fqn)
            {
                return true;
            }
        }

        return false;
    }

    // Same recognized-scalar categories as Kind()/Underlying(), but strict: returns
    // false instead of defaulting to "Text" for anything unrecognized, since a List<T>
    // element with no clear scalar shape and no [DxFormModel] tag is a real error
    // (DX2005), not something to render as plain text.
    /// <summary>
    /// An enum's per-member visible text, from <c>[Display(Name = ...)]</c>, positionally
    /// aligned with its Choices. Empty when no member declares one.
    /// </summary>
    /// <remarks>
    /// All-or-nothing on purpose: if any member carries a Name, every member contributes its
    /// label or falls back to its own identifier, so the two arrays stay the same length and the
    /// renderer can index one against the other without a length check at every option.
    /// </remarks>
    private static ImmutableArray<string> EnumChoiceLabels(ITypeSymbol underlying)
    {
        if (underlying.TypeKind != TypeKind.Enum)
        {
            return ImmutableArray<string>.Empty;
        }

        var members = underlying.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsConst).ToList();
        var labels = members.Select(m => DisplayName(m) ?? m.Name).ToImmutableArray();
        return labels.SequenceEqual(members.Select(m => m.Name)) ? ImmutableArray<string>.Empty : labels;
    }

    private static string? DisplayName(ISymbol member)
    {
        foreach (AttributeData a in member.GetAttributes())
        {
            if (a.AttributeClass?.Name is not ("DisplayAttribute" or "Display"))
            {
                continue;
            }

            foreach (KeyValuePair<string, TypedConstant> arg in a.NamedArguments)
            {
                if (arg.Key == "Name" && arg.Value.Value is string s && s.Length > 0)
                {
                    return s;
                }
            }
        }

        return null;
    }

    private static bool TryScalarKind(ITypeSymbol type, out string kind, out ImmutableArray<string> choices)
    {
        ITypeSymbol underlying = Underlying(type, out _);
        choices = ImmutableArray<string>.Empty;

        if (underlying.SpecialType == SpecialType.System_String)
        {
            kind = "Text";
            return true;
        }

        if (underlying.TypeKind == TypeKind.Enum)
        {
            kind = "Enum";
            choices = underlying.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsConst).Select(f => f.Name).ToImmutableArray();
            return true;
        }

        if (underlying.SpecialType == SpecialType.System_Boolean)
        {
            kind = "Bool";
            return true;
        }

        if (IsInteger(underlying))
        {
            kind = "Integer";
            return true;
        }

        if (IsFloating(underlying))
        {
            kind = "Number";
            return true;
        }

        string name = underlying.ToDisplayString();
        if (name is "System.DateTime" or "System.DateOnly" or "System.DateTimeOffset")
        {
            kind = "Date";
            return true;
        }

        kind = string.Empty;
        return false;
    }

    private static ITypeSymbol Underlying(ITypeSymbol type, out bool isNullableValue)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            isNullableValue = true;
            return nullable.TypeArguments[0];
        }

        isNullableValue = false;
        return type;
    }

    private static AttributeData? Find(ISymbol symbol, string fqn)
    {
        foreach (AttributeData attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == fqn)
            {
                return attribute;
            }
        }

        return null;
    }

    private static string? ReadNamedString(AttributeData? attribute, string name)
    {
        if (attribute is null)
        {
            return null;
        }

        foreach (KeyValuePair<string, TypedConstant> arg in attribute.NamedArguments)
        {
            if (arg.Key == name && arg.Value.Value is string s)
            {
                return s;
            }
        }

        return null;
    }

    private static bool ReadNamedBool(AttributeData? attribute, string name)
    {
        if (attribute is null)
        {
            return false;
        }

        foreach (KeyValuePair<string, TypedConstant> arg in attribute.NamedArguments)
        {
            if (arg.Key == name && arg.Value.Value is bool b)
            {
                return b;
            }
        }

        return false;
    }

    private static int? ReadNamedInt(AttributeData? attribute, string name)
    {
        if (attribute is null)
        {
            return null;
        }

        foreach (KeyValuePair<string, TypedConstant> arg in attribute.NamedArguments)
        {
            if (arg.Key == name && arg.Value.Value is int i)
            {
                return i;
            }
        }

        return null;
    }

    // An enum-typed named argument's TypedConstant.Value is the boxed underlying value
    // (e.g. an int for a plain enum) -- map it back to the member name by matching
    // against the enum type's own const fields, same technique ReadFields already uses
    // to extract an enum's Choices list.
    private static string? ReadNamedEnumMember(AttributeData? attribute, string name)
    {
        if (attribute is null)
        {
            return null;
        }

        foreach (KeyValuePair<string, TypedConstant> arg in attribute.NamedArguments)
        {
            if (arg.Key != name || arg.Value.Type is not { TypeKind: TypeKind.Enum } enumType)
            {
                continue;
            }

            foreach (IFieldSymbol member in enumType.GetMembers().OfType<IFieldSymbol>().Where(f => f.IsConst))
            {
                if (Equals(member.ConstantValue, arg.Value.Value))
                {
                    return member.Name;
                }
            }
        }

        return null;
    }

    private static double? ReadNamedDouble(AttributeData? attribute, string name)
    {
        if (attribute is null)
        {
            return null;
        }

        foreach (KeyValuePair<string, TypedConstant> arg in attribute.NamedArguments)
        {
            if (arg.Key == name && arg.Value.Value is double d && !double.IsNaN(d))
            {
                return d;
            }
        }

        return null;
    }

    private static string ToSnakeCase(string name)
    {
        System.Text.StringBuilder sb = new(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0)
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
