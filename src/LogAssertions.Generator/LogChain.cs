using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace LogAssertions.Generator;

/// <summary>
/// The calls that decide which records one check of a log assertion takes: the whole chain of <c>HasLogged()</c> or
/// <c>WillLog()</c>, or one step of <c>HasLoggedSequence()</c>.
/// </summary>
internal static class LogChain
{
    /// <summary>The assembly of the assertions.</summary>
    internal const string AdapterAssembly = "LogAssertions.TUnit";

    /// <summary>TUnit's assertions assembly, whose <c>Because</c> can be in a chain.</summary>
    private const string TUnitAssertionsAssembly = "TUnit.Assertions";

    /// <summary>The assertion whose steps each need a match.</summary>
    private const string SequenceAssertion = "HasLoggedSequenceAssertion";

    /// <summary>The method whose lambdas each describe one step of a sequence.</summary>
    private const string AnyOrder = "ThenAnyOrder";

    /// <summary>The assertions that need a matching record unless a count admits zero.</summary>
    private static readonly ImmutableHashSet<string> PositiveAssertions =
        ImmutableHashSet.Create(StringComparer.Ordinal, "HasLoggedAssertion", "WillLogAssertion", SequenceAssertion);

    /// <summary>The key of the message template, which every record of a <c>[LoggerMessage]</c> method has.</summary>
    private const string TemplateKey = "{OriginalFormat}";

    /// <summary>The filters that already match by identity, and the ones that take a filter, a predicate over the record or
    /// its message, or a configurator, which can match by identity too.</summary>
    private static readonly ImmutableHashSet<string> IdentityOrOpaque = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "MatchingAny", "MatchingAll", "MatchingCall", "Step", "WithEventId", "WithEventIdIn", "WithEventIdInRange",
        "WithEventName", "WithMessageTemplate", "Not", "When", "Where", "WithFilter", "WithMessage");

    /// <summary>The counts that admit zero whatever their argument is.</summary>
    private static readonly ImmutableHashSet<string> UpperBounds =
        ImmutableHashSet.Create(StringComparer.Ordinal, "Never", "AtMost", "HasLoggedAtMost");

    /// <summary>The counts with a lower bound, their first count argument.</summary>
    private static readonly ImmutableHashSet<string> LowerBounds = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Exactly", "AtLeast", "Between", "HasLoggedExactly", "HasLoggedAtLeast", "HasLoggedBetween");

    /// <summary>Returns whether a call is to a method with the given name.</summary>
    /// <param name="call">The call.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> on a match.</returns>
    internal static bool Calls(IInvocationOperation call, string name)
        => string.Equals(call.TargetMethod.Name, name, StringComparison.Ordinal);

    /// <summary>Returns whether a member is one of the package's.</summary>
    /// <param name="member">The method or the property.</param>
    /// <returns><see langword="true"/> when LogAssertions.TUnit declares it.</returns>
    internal static bool IsFromAdapter(ISymbol member)
        => string.Equals(member.ContainingAssembly.Name, AdapterAssembly, StringComparison.Ordinal);

    /// <summary>
    /// Returns the calls of the check that <paramref name="filter"/> belongs to, in the order they are written, when the
    /// whole check is in view, needs a matching record and matches no record by identity yet; otherwise nothing.
    /// </summary>
    /// <param name="filter">A filter call of a log assertion.</param>
    /// <returns>The calls, <paramref name="filter"/> among them, or an empty list.</returns>
    internal static IReadOnlyList<IInvocationOperation> CheckOf(IInvocationOperation filter)
    {
        if (filter.Type is not { } assertion || !PositiveAssertions.Contains(assertion.Name))
            return [];

        var calls = new List<IInvocationOperation>();
        if (!ReadDown(filter, calls) || !ReadUp(filter, calls))
            return [];

        var check = string.Equals(assertion.Name, SequenceAssertion, StringComparison.Ordinal) ? StepOf(calls, filter) : calls;
        return check.Exists(static call => AdmitsZero(call) || IsIdentityOrOpaque(call)) ? [] : check;
    }

    /// <summary>Adds the calls from the entry point to <paramref name="filter"/>, which included.</summary>
    /// <param name="filter">The filter call.</param>
    /// <param name="calls">Receives the calls.</param>
    /// <returns>Whether the chain starts in view: at an entry point of the package, or at the parameter of a sub-step of
    /// <c>ThenAnyOrder</c>. A chain on a local, or on another parameter, can have filters and a count elsewhere, and a cast
    /// can hide them.</returns>
    private static bool ReadDown(IInvocationOperation filter, List<IInvocationOperation> calls)
    {
        IOperation? current = filter;
        while (current is IInvocationOperation call && IsPartOfChain(call.TargetMethod))
        {
            calls.Insert(0, call);
            if (call.Instance is null)
                return IsFromAdapter(call.TargetMethod);

            current = call.Instance;
        }

        return current is IParameterReferenceOperation parameter && IsSubStep(parameter);
    }

    /// <summary>Adds the calls after <paramref name="filter"/>.</summary>
    /// <param name="filter">The filter call.</param>
    /// <param name="calls">Receives the calls.</param>
    /// <returns>Whether the chain ends in view: it is awaited, continued with <c>And</c> or <c>Or</c>, or the result of a
    /// lambda for a method of the package. A chain that is stored, passed on or returned, also by another lambda, can get a
    /// count elsewhere, and so can one that an extension member of the test goes on with.</returns>
    private static bool ReadUp(IInvocationOperation filter, List<IInvocationOperation> calls)
    {
        IOperation current = filter;
        while (true)
        {
            var parent = current.Parent;
            if (parent is IConversionOperation)
            {
                current = parent;
            }
            else if (parent is IInvocationOperation call && call.Instance == current)
            {
                if (!IsPartOfChain(call.TargetMethod))
                    return !IsAssertion(current);

                calls.Add(call);
                current = call;
            }
            else
            {
                return EndsInView(parent, current);
            }
        }
    }

    /// <summary>Returns whether a chain ends where it is written, by the operation that takes it.</summary>
    /// <param name="parent">The operation, or <see langword="null"/> when none does.</param>
    /// <param name="chain">The chain.</param>
    /// <returns><see langword="true"/> for an <see langword="await"/>, for <c>And</c> or <c>Or</c>, for a property of
    /// anything but the assertion, and for the result of a lambda for a method of the package.</returns>
    private static bool EndsInView(IOperation? parent, IOperation chain) => parent switch
    {
        IAwaitOperation => true,
        IPropertyReferenceOperation { Property: var property } => IsPartOfChain(property) || !IsAssertion(chain),
        IReturnOperation or IExpressionStatementOperation => IsInLambdaOfPackage(parent),
        _ => false,
    };

    /// <summary>Returns whether a chain is still the assertion, also as one of its base classes, so that what comes next can add
    /// a filter or a count.</summary>
    /// <param name="chain">The chain.</param>
    /// <returns><see langword="false"/> for a task or a record, such as the result of <c>GetMatch()</c>.</returns>
    private static bool IsAssertion(IOperation chain) => IsPartOfChain(chain.Type!);

    /// <summary>Returns the calls of the step of a sequence that <paramref name="filter"/> is in.</summary>
    /// <param name="calls">The calls of the chain.</param>
    /// <param name="filter">The filter call.</param>
    /// <returns>The calls from the one that opens the step to the last before the next step.</returns>
    private static List<IInvocationOperation> StepOf(List<IInvocationOperation> calls, IInvocationOperation filter)
    {
        Predicate<IInvocationOperation> startsStep = StartsStep;
        var index = calls.IndexOf(filter);
        var start = calls.FindLastIndex(index, startsStep);
        var end = calls.FindIndex(index, startsStep);
        start = start < 0 ? 0 : start;
        return calls.GetRange(start, (end < 0 ? calls.Count : end) - start);
    }

    /// <summary>Returns whether a call starts a step of a sequence.</summary>
    /// <param name="call">The call.</param>
    /// <returns><see langword="true"/> for <c>Then</c>, <c>ThenAnyOrder</c> (which starts the step after its group) and
    /// <c>Step</c>.</returns>
    private static bool StartsStep(IInvocationOperation call) => Calls(call, "Then") || Calls(call, AnyOrder) || Calls(call, "Step");

    /// <summary>Returns whether a check with this call can pass without a matching record: the count admits zero, or it is
    /// not a constant.</summary>
    /// <param name="call">The call.</param>
    /// <returns><see langword="true"/> for such a count.</returns>
    private static bool AdmitsZero(IInvocationOperation call)
        => UpperBounds.Contains(call.TargetMethod.Name)
        || (LowerBounds.Contains(call.TargetMethod.Name)
            && ConstantOf(call, call.TargetMethod.IsExtensionMethod ? 1 : 0) is not > 0);

    /// <summary>Returns whether a call matches by identity already, or takes a filter the chain does not show. A
    /// <c>WithProperty</c> on the message template is a <c>WithMessageTemplate</c>; <c>Matching</c> with a regular expression is
    /// a text check.</summary>
    /// <param name="call">The call.</param>
    /// <returns><see langword="true"/> for such a call.</returns>
    private static bool IsIdentityOrOpaque(IInvocationOperation call)
        => IdentityOrOpaque.Contains(call.TargetMethod.Name)
        || (Calls(call, RecordFilter.PropertyFilter) && ConstantOf(call, 0) is string key && string.Equals(key, TemplateKey, StringComparison.Ordinal))
        || (Calls(call, "Matching") && string.Equals(call.TargetMethod.Parameters[0].Type.Name, "LogDefinition", StringComparison.Ordinal));

    /// <summary>Returns the value of an argument.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ordinal">The position of the parameter.</param>
    /// <returns>The value.</returns>
    internal static IOperation ArgumentOf(IInvocationOperation call, int ordinal)
        => call.Arguments.First(argument => SymbolEqualityComparer.Default.Equals(argument.Parameter, call.TargetMethod.Parameters[ordinal])).Value;

    /// <summary>Returns the constant value of an argument.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ordinal">The position of the parameter.</param>
    /// <returns>The value, or <see langword="null"/> for an argument that is not a constant.</returns>
    internal static object? ConstantOf(IInvocationOperation call, int ordinal)
        => ArgumentOf(call, ordinal).ConstantValue is { HasValue: true } constant ? constant.Value : null;

    /// <summary>Returns the elements of a <see langword="params"/> argument.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ordinal">The position of the parameter.</param>
    /// <returns>The elements, or none when the argument is an array the call does not show.</returns>
    internal static ImmutableArray<IOperation> ElementsOf(IInvocationOperation call, int ordinal) => Elements(ArgumentOf(call, ordinal));

    /// <summary>Returns the elements of an array or a collection expression.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The elements, or none for any other value.</returns>
    private static ImmutableArray<IOperation> Elements(IOperation value) => value switch
    {
        IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues,
        IConversionOperation conversion => Elements(conversion.Operand),
        ICollectionExpressionOperation collection => collection.Elements,
        _ => [],
    };

    /// <summary>Returns whether a member can be a link of a chain: the package declares it, or TUnit's assertions do
    /// (<c>Because</c>, <c>And</c>).</summary>
    /// <param name="member">The method or the property.</param>
    /// <returns><see langword="true"/> for such a member.</returns>
    private static bool IsPartOfChain(ISymbol member)
        => IsFromAdapter(member) || string.Equals(member.ContainingAssembly.Name, TUnitAssertionsAssembly, StringComparison.Ordinal);

    /// <summary>Returns whether an operation is the result of a lambda that is an argument of a method of the package, which
    /// takes the chain as it is.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> for such a lambda; <see langword="false"/> in a method or a local function.</returns>
    private static bool IsInLambdaOfPackage(IOperation operation)
        => Ancestors(operation).FirstOrDefault(static ancestor => ancestor is IAnonymousFunctionOperation or ILocalFunctionOperation)
            is IAnonymousFunctionOperation lambda
        && CallOf(lambda) is not null;

    /// <summary>Returns the call of a method of the package that a lambda is an argument of.</summary>
    /// <param name="lambda">The lambda.</param>
    /// <returns>The call, or <see langword="null"/> for a lambda given to another method, or to none.</returns>
    private static IInvocationOperation? CallOf(IAnonymousFunctionOperation lambda)
        => Ancestors(lambda).OfType<IInvocationOperation>().FirstOrDefault() is { } call && IsFromAdapter(call.TargetMethod) ? call : null;

    /// <summary>Returns whether a parameter is the one of a lambda given to <c>ThenAnyOrder</c>, and the lambda uses it
    /// once: with a second use, the sub-step has filters outside this chain.</summary>
    /// <param name="reference">The reference to the parameter.</param>
    /// <returns><see langword="true"/> for a sub-step in view.</returns>
    private static bool IsSubStep(IParameterReferenceOperation reference)
        => Ancestors(reference).OfType<IAnonymousFunctionOperation>().Any(lambda =>
            SymbolEqualityComparer.Default.Equals(lambda.Symbol, reference.Parameter.ContainingSymbol)
            && CallOf(lambda) is { } call
            && Calls(call, AnyOrder)
            && lambda.Descendants().OfType<IParameterReferenceOperation>()
                .Count(other => SymbolEqualityComparer.Default.Equals(other.Parameter, reference.Parameter)) is 1);

    /// <summary>Returns the operations around an operation, the innermost first.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>Its ancestors.</returns>
    private static IEnumerable<IOperation> Ancestors(IOperation operation)
    {
        for (var current = operation.Parent; current is not null; current = current.Parent)
        {
            yield return current;
        }
    }
}
