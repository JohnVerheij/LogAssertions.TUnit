using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>Reads the <c>[LoggerMessage]</c> attribute of a method through Roslyn symbols.</summary>
internal static class LoggerMessageReader
{
    /// <summary>The namespace of Microsoft's logging attribute.</summary>
    private const string LoggingNamespace = "Microsoft.Extensions.Logging";

    /// <summary>Returns a method's <c>[LoggerMessage]</c> attribute, or <see langword="null"/> when it has none.</summary>
    /// <param name="method">The method.</param>
    /// <returns>The attribute, or <see langword="null"/>.</returns>
    internal static AttributeData? AttributeOf(IMethodSymbol method)
        => method.GetAttributes().FirstOrDefault(static a => IsAttribute(a.AttributeClass, LoggingNamespace, "LoggerMessageAttribute"));

    /// <summary>Reads the event ID, event name, level, and message a <c>[LoggerMessage]</c> attribute sets, through its
    /// constructor or as named arguments; each is <see langword="null"/> when the attribute does not set it.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The values the attribute sets.</returns>
    internal static (int? EventId, string? EventName, int? Level, string? Message) Arguments(AttributeData attribute)
    {
        int? eventId = null;
        string? eventName = null;
        int? level = null;
        string? message = null;

        // A constructor that does not bind (an error in source the project opts in itself) has no arguments to read.
        var parameters = attribute.AttributeConstructor?.Parameters ?? [];
        for (var i = 0; i < attribute.ConstructorArguments.Length && i < parameters.Length; i++)
        {
            Apply(parameters[i].Name, attribute.ConstructorArguments[i].Value, ref eventId, ref eventName, ref level, ref message);
        }

        foreach (var named in attribute.NamedArguments)
        {
            Apply(named.Key, named.Value.Value, ref eventId, ref eventName, ref level, ref message);
        }

        return (eventId, eventName, level, message);
    }

    /// <summary>Returns whether a class is the attribute with the given namespace and name. An attribute class the
    /// compilation cannot resolve is no match: its arguments would read as absent, and the definition would be wrong.</summary>
    /// <param name="attributeClass">The attribute class, when it resolved.</param>
    /// <param name="ns">The namespace.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> on a match.</returns>
    internal static bool IsAttribute(INamedTypeSymbol? attributeClass, string ns, string name)
        => attributeClass is { TypeKind: not TypeKind.Error }
        && string.Equals(attributeClass.Name, name, StringComparison.Ordinal)
        && string.Equals(attributeClass.ContainingNamespace.ToDisplayString(), ns, StringComparison.Ordinal);

    /// <summary>Applies one attribute argument to the definition being read. The name matches a constructor parameter
    /// (<c>eventId</c>, <c>level</c>, <c>message</c>) or a property (<c>EventId</c>, <c>EventName</c>, <c>Level</c>,
    /// <c>Message</c>); any other argument is ignored.</summary>
    /// <param name="name">The parameter or property name.</param>
    /// <param name="value">The argument value.</param>
    /// <param name="eventId">The event ID read so far.</param>
    /// <param name="eventName">The event name read so far.</param>
    /// <param name="level">The level read so far.</param>
    /// <param name="message">The message read so far.</param>
    private static void Apply(string name, object? value, ref int? eventId, ref string? eventName, ref int? level, ref string? message)
    {
        switch (name.ToUpperInvariant())
        {
            case "EVENTID":
                eventId = Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "EVENTNAME":
                eventName = value as string;
                break;
            case "LEVEL":
                level = Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
            case "MESSAGE":
                message = value as string;
                break;
        }
    }
}
