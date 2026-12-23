using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>
/// The version of a generated definition: a hash of all it says, which the generator writes on its field as a
/// <c>[GeneratedCode]</c> attribute. The values of a field are not in the metadata of an assembly, but its attributes are:
/// so a test project can tell that a class of a referenced test assembly was generated from the product as it is, and not
/// from an older build of it, whose event IDs or templates its records no longer have.
/// </summary>
internal static class DefinitionVersion
{
    /// <summary>The namespace of the attribute.</summary>
    private const string AttributeNamespace = "System.CodeDom.Compiler";

    /// <summary>The name of the attribute.</summary>
    private const string AttributeName = "GeneratedCodeAttribute";

    /// <summary>Returns the attribute with the version of a definition, as C# writes it.</summary>
    /// <param name="type">The definitions of the type that declares the method.</param>
    /// <param name="method">The definition.</param>
    /// <returns>The attribute.</returns>
    internal static string Attribute(TypeDefinitions type, MethodDefinition method)
        => "[global::" + AttributeNamespace + "." + AttributeName + "(\"LogAssertions.Generator\", \"" + Of(type, method) + "\")]";

    /// <summary>Returns the version of a definition.</summary>
    /// <param name="type">The definitions of the type that declares the method.</param>
    /// <param name="method">The definition.</param>
    /// <returns>Eight hexadecimal digits.</returns>
    internal static string Of(TypeDefinitions type, MethodDefinition method)
    {
        string?[] parts =
        [
            method.EventId.ToString(CultureInfo.InvariantCulture),
            method.EventName,
            method.Level?.ToString(CultureInfo.InvariantCulture),
            method.Template,
            type.RecordsShareKeys ? "shared keys" : null,
            .. method.PlaceholderNames,
        ];
        return EventIdHash.Bits(string.Join("\0", parts)).ToString("x8", CultureInfo.InvariantCulture);
    }

    /// <summary>Returns the version on a member of a class.</summary>
    /// <param name="member">The member.</param>
    /// <returns>The version, or <see langword="null"/> for a member without one: only a generated definition has it, not the
    /// <c>All</c> list of a generated class.</returns>
    internal static string? On(ISymbol member)
        => member.GetAttributes()
            .Where(static attribute => LoggerMessageReader.IsAttribute(attribute.AttributeClass, AttributeNamespace, AttributeName))
            .Select(static attribute => attribute.ConstructorArguments.LastOrDefault().Value as string)
            .FirstOrDefault();
}
