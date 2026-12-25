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
    private const string PropertyFilter = "WithProperty";

    /// <summary>The filters that ask for an exception.</summary>
    private static readonly ImmutableHashSet<string> ExceptionFilters = ImmutableHashSet.Create(
        StringComparer.Ordinal, "WithException", "WithExceptionMessage", "WithInnerException", "WithInnerExceptionMessage");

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
    /// such as a category, a scope or a regular expression, nor for a level, a text or a key that is not a constant.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="methods">The methods it does not leave out.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns><see langword="true"/> when it knows, also for a call that is no filter, such as a count.</returns>
    internal static bool Reads(IInvocationOperation call, List<TemplateDefinition> methods, CancellationToken cancellationToken)
        => !string.Equals(call.TargetMethod.ContainingType.Name, FilterType, StringComparison.Ordinal)
        || LevelFilter.Reads(call)
        || TextCheck.Reads(call)
        || ReadsValues(call, methods, cancellationToken);

    /// <summary>Returns whether a record of a method can have the property or the exception a call asks for.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="template">The method.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns>Whether a record can have it; <see langword="true"/> for a call that asks for neither.</returns>
    private static bool AdmitsValues(IInvocationOperation call, TemplateDefinition template, CancellationToken cancellationToken)
        => string.Equals(call.TargetMethod.Name, PropertyFilter, StringComparison.Ordinal)
            ? LogChain.ConstantOf(call, 0) is not string key || template.CanCarry(key) || NeedsTheKey(call, cancellationToken) is not true
            : template.TakesException || !ExceptionFilters.Contains(call.TargetMethod.Name);

    /// <summary>Returns whether <see cref="AdmitsValues"/> knows what a call asks for.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="methods">The methods it does not leave out.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns><see langword="true"/> for a check on an exception, and for a property when it is known which of the methods
    /// have it, or when a record can do without.</returns>
    private static bool ReadsValues(IInvocationOperation call, List<TemplateDefinition> methods, CancellationToken cancellationToken)
        => string.Equals(call.TargetMethod.Name, PropertyFilter, StringComparison.Ordinal)
            ? LogChain.ConstantOf(call, 0) is string key
                && NeedsTheKey(call, cancellationToken) is { } needed
                && (!needed || methods.TrueForAll(method => method.Carries(key)))
            : ExceptionFilters.Contains(call.TargetMethod.Name) || string.Equals(call.TargetMethod.Name, "WithoutException", StringComparison.Ordinal);

    /// <summary>Returns whether a <c>WithProperty</c> takes only records with the key. One that expects
    /// <see langword="null"/> takes a record without it too.</summary>
    /// <param name="call">The call.</param>
    /// <param name="cancellationToken">A token to cancel the lookup of a value's type.</param>
    /// <returns>Whether it does, or <see langword="null"/> when the call does not show it: a value that can be
    /// <see langword="null"/>, or a predicate on the text of the value, which gets <see langword="null"/> for a record without
    /// the key. A predicate on a parsed value is not asked about such a record.</returns>
    private static bool? NeedsTheKey(IInvocationOperation call, CancellationToken cancellationToken)
    {
        if (call.TargetMethod.Parameters[1].Type.TypeKind is TypeKind.Delegate)
            return call.TargetMethod.IsGenericMethod ? true : null;

        var value = LogChain.ArgumentOf(call, 1);
        if (value.ConstantValue.HasValue)
            return value.ConstantValue.Value is not null;

        return value.SemanticModel!.GetTypeInfo(value.Syntax, cancellationToken).Nullability.FlowState is NullableFlowState.MaybeNull ? null : true;
    }
}
