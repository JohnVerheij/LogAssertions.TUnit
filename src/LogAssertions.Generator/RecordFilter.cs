using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace LogAssertions.Generator;

/// <summary>The filters of a log assertion that leave out every record of a method, as far as the call shows it.</summary>
internal static class RecordFilter
{
    /// <summary>The type that declares the filters of every log assertion.</summary>
    private const string FilterType = "LogAssertionBase";

    /// <summary>The filter that asks for a property.</summary>
    internal const string PropertyFilter = "WithProperty";

    /// <summary>The filters that ask for an exception.</summary>
    private static readonly ImmutableHashSet<string> ExceptionFilters = ImmutableHashSet.Create(
        StringComparer.Ordinal, "WithException", "WithExceptionMessage", "WithInnerException", "WithInnerExceptionMessage");

    /// <summary>The filters that only ask whether there is an exception, in the form without a type or a predicate.</summary>
    private static readonly ImmutableHashSet<string> PresenceFilters = ImmutableHashSet.Create(StringComparer.Ordinal, "WithException", "WithoutException");

    /// <summary>Returns whether a record of a method can pass a call: <see langword="false"/> for a level the method does not
    /// log at, for a <c>NotContaining</c> with a text of its template, for a property key none of its records carries, and for
    /// a check on an exception when it takes none.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="template">The method.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns>Whether a record can pass.</returns>
    internal static bool Admits(IInvocationOperation call, TemplateDefinition template, CancellationToken cancellationToken)
        => LevelFilter.Admits(call, template.Level) && !TextCheck.Excludes(call, template) && AdmitsValues(call, template, cancellationToken);

    /// <summary>Returns whether <see cref="Admits"/> knows which methods a call leaves out: not for a filter it does not read,
    /// such as a category, a scope, a regular expression, or the type or the message of an exception, nor for a level, a text
    /// or a key that is not a constant, nor for a <c>ContainingAny</c> that only some of the methods pass by their
    /// templates, or a value that the methods do not all log as the same type.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="methods">The methods it does not leave out.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns><see langword="true"/> when it knows, also for a call that is no filter, such as a count.</returns>
    internal static bool Reads(IInvocationOperation call, List<TemplateDefinition> methods, CancellationToken cancellationToken)
        => !string.Equals(call.TargetMethod.ContainingType.Name, FilterType, StringComparison.Ordinal)
        || LevelFilter.Reads(call)
        || TextCheck.Reads(call, methods)
        || ReadsValues(call, methods, cancellationToken);

    /// <summary>Returns whether a call can stay next to the definitions of methods. A record without the key passes a
    /// <c>WithProperty</c> that expects <see langword="null"/>, but next to a definition that check fails when no record of the
    /// definition has the key, as it then tests nothing.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="methods">The methods whose definitions the check would match.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns><see langword="false"/> for a <c>WithProperty</c> that a record without the key can pass, when none of the
    /// methods has the key or the key is not a constant.</returns>
    internal static bool GoesWithDefinitions(IInvocationOperation call, List<TemplateDefinition> methods, CancellationToken cancellationToken)
        => !LogChain.Calls(call, PropertyFilter)
        || NeedsTheKey(call, cancellationToken)
        || (LogChain.ConstantOf(call, 0) is string key && !methods.TrueForAll(method => method.Lacks(key)));

    /// <summary>Returns whether a record of a method can have the property or the exception a call asks for.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="template">The method.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns>Whether a record can have it; <see langword="true"/> for a call that asks for neither.</returns>
    private static bool AdmitsValues(IInvocationOperation call, TemplateDefinition template, CancellationToken cancellationToken)
        => LogChain.Calls(call, PropertyFilter)
            ? LogChain.ConstantOf(call, 0) is not string key || template.CanCarry(key) || !NeedsTheKey(call, cancellationToken)
            : template.TakesException || !ExceptionFilters.Contains(call.TargetMethod.Name);

    /// <summary>Returns whether <see cref="AdmitsValues"/> knows what a call asks for.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="methods">The methods it does not leave out.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns><see langword="true"/> for a check that there is an exception, or none, and for a value that each of the
    /// methods logs as the same type. A value that fits the type of one method and not of another says which line it is, and
    /// so does one that a record without the key passes: the methods with the key can be left out then. A check on the type or
    /// the message of an exception can be about one of the methods too, so these give <see langword="false"/>.</returns>
    private static bool ReadsValues(IInvocationOperation call, List<TemplateDefinition> methods, CancellationToken cancellationToken)
        => LogChain.Calls(call, PropertyFilter)
            ? LogChain.ConstantOf(call, 0) is string key
                && methods[0].TypeOf(key) is { } type
                && methods.TrueForAll(method => SymbolEqualityComparer.Default.Equals(method.TypeOf(key), type))
                && NeedsTheKey(call, cancellationToken)
            : PresenceFilters.Contains(call.TargetMethod.Name) && call.TargetMethod is { IsGenericMethod: false, Parameters.IsEmpty: true };

    /// <summary>Returns whether a <c>WithProperty</c> takes only records with the key. The generic forms do: they parse the
    /// value of the record. One that expects the text <see langword="null"/> takes a record without the key too.</summary>
    /// <param name="call">The call.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns>Whether it does: <see langword="false"/> also when the call does not show it, for a text that can be
    /// <see langword="null"/>, also after a conversion to <see langword="string"/> (in code without nullable annotations, any
    /// text that is not a constant), and for a predicate on the text of the value, which gets <see langword="null"/> for a
    /// record without the key.</returns>
    private static bool NeedsTheKey(IInvocationOperation call, CancellationToken cancellationToken)
    {
        if (call.TargetMethod.IsGenericMethod)
            return true;

        var value = LogChain.ArgumentOf(call, 1);
        if (value.ConstantValue.HasValue)
            return value.ConstantValue.Value is not null;

        var model = value.SemanticModel!;
        return call.TargetMethod.Parameters[1].Type.SpecialType is SpecialType.System_String
            && model.GetNullableContext(value.Syntax.SpanStart).AnnotationsEnabled()
            && model.GetTypeInfo(value.Syntax, cancellationToken).ConvertedNullability.FlowState is NullableFlowState.NotNull;
    }
}
