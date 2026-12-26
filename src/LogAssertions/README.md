# LogAssertions

[![NuGet](https://img.shields.io/nuget/v/LogAssertions.svg)](https://www.nuget.org/packages/LogAssertions/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET](https://img.shields.io/badge/.NET-10.0%20%7C%2011.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Docs](https://img.shields.io/badge/docs-logassertions.dev-512BD4.svg)](https://logassertions.dev)

> **Scope:** Test projects only. Not intended for production code.

> Part of the **[DotNetAssertions](https://dotnetassertions.dev)** family. This is the framework-agnostic core; the TUnit assertions live in the matching `.TUnit` package.

Framework-agnostic core for fluent log assertions over `Microsoft.Extensions.Logging.Testing.FakeLogCollector`.

> **Most users want [`LogAssertions.TUnit`](https://www.nuget.org/packages/LogAssertions.TUnit/), not this package directly.** This is the shared engine; framework-specific adapter packages add the assertion entry points your test framework expects.

---

## What's in this package

- **`ILogRecordFilter`**: composable filter interface (`Matches(FakeLogRecord)` + `Description`).
- **`LogFilter`**: static factory for every built-in filter shape (`AtLevel`, `Containing`, `WithMessageTemplate`, `WithException`, `WithoutException` *(v0.6.0+)*, `WithInnerException` *(v0.4.0+)*, `WithInnerExceptionMessage` *(v0.4.0+)*, `WithProperty`, `WithProperty<T>` *(v0.6.0+)*, `WithCategory`, `WithEventId`, `WithScope`, `WithScopeProperty`, `WithScopeProperty<T>` *(v0.6.0+)*, `WithScopeProperties` *(v0.4.0+)*, `Matching(LogDefinition)` / `MatchingCall(LogCall)` *(v0.11.0+; `LogCall` v0.17.0+)*, `ContainingAnywhere` *(v0.18.0+: the substring in the message, a property value, a scope (the values of a non-generic `IDictionary` or key/value scope, the items of a tuple or materialized collection, and the own text of a value unless that is only its type name; keys not searched; an enumerable that is not materialized is read by its text, never enumerated, except a scope of `KeyValuePair<string, object?>` pairs, read one pair at a time up to the first hit; when the substring is nowhere in the record and such a scope goes on past 1,000,000 pairs, it throws instead of reading on), or an exception message of the chain, values in their invariant-culture text)*, `Where`, etc.) plus combinators (`All`, `Any`, `Not`).
- **`LogDefinition`** *(v0.11.0+)*: the identity of one log definition (event ID, name, template, placeholder names, level), a reusable assertion value for `LogFilter.Matching`. **`[assembly: GenerateLogDefinitions(typeof(OrderService))]`** *(v0.17.0+)* generates one per `[LoggerMessage]` method of that type's assembly at compile time, without reflection: `OrderServiceLogDefinitions.LogOrderShipped`. The generator ships in this package; it sees public and protected methods, and internal ones through `InternalsVisibleTo`. `LogDefinition.Capture(log => LogMessages.OrderShipped(log, 0, ""))` captures one by calling the method once against a private probe logger. Each generated class lists its definitions in `All` *(v0.18.0+)*, for `LogContractRenderer.Render(OrderServiceLogDefinitions.All)`; a class with a `[LoggerMessage]` method named `All` has no list, as `All` then names that method's definition (info `LOGA005`). A class that a referenced test-utilities assembly already has is used from there *(v0.20.0+; info `LOGA006`)*.
- **Analyzer rules [`LOGA007`](https://logassertions.dev/#loga007) and [`LOGA008`](https://logassertions.dev/#loga008)** *(v0.20.0+)*: a text check of LogAssertions.TUnit (`HasLogged().Containing("shipped to", ...)`) that one or two `[LoggerMessage]` methods fit can match their definitions instead, with a code fix, and one that more methods fit does not say which line the test means. Both are an info: a suggestion in the IDE, not in build output.
- **`LogCall`** *(v0.17.0+)*: one captured log call, `LogCall.Capture(log => LogMessages.OrderShipped(log, 42, "NYC"))`: the definition plus the placeholder values and the exception, for `LogFilter.MatchingCall`.
- **`FakeLogRecordScopeExtensions.GetScopeValue<T>(key)`** *(v0.18.0+)*: the value under a key in a record's scopes, from the innermost scope that carries it, for an assertion on the value itself (a JSON payload, compared as JSON by JsonAssertions.TUnit); a missing key throws `KeyNotFoundException` naming the keys the pair scopes carry, or when another scope shape holds the key, why that shape does not count *(v0.19.0+)*.
- **`LogAssertionRendering`**: failure-snapshot rendering (4-character level abbreviation, props line, scopes line, exception line) with `DumpVerbosity`-controlled detail level *(v0.4.0+: `Compact` / `Default` / `Verbose`)*. Used by adapter packages and by the `DumpTo` extension below.
- **`LogCollectorBuilder.Create(LogLevel)`**: one-line factory returning a **`LogCapture`** *(v0.14.0+; before, a `(Factory, Collector)` tuple, and `var (factory, collector) = ...` no longer compiles: use `using var logs = ...` and `logs.Collector`)*: the logger factory itself plus its `Collector`, so one `using` disposes everything, including providers added with `AddProvider` (also `IAsyncDisposable`). Disposal does not stop capture: a logger created before keeps writing into the collector. Record timestamps come from the system clock; **`LogCollectorBuilder.Create(TimeProvider, LogLevel)`** *(v0.14.0+)* stamps them with the given clock, a fake one in tests. **`LogCollectorBuilder.CreateDiscarding(LogLevel)`** *(v0.13.0+)* returns an enabled `ILoggerFactory` that keeps nothing, so `IsEnabled`-guarded code runs under coverage without a growing collector. Its `BeginScope` returns a shared scope whose disposal does nothing, never `null` *(v0.13.1+)*.
- **`LogSnapshotRenderer`** and **`LogContractRenderer`** *(v0.14.0+)* in `LogAssertions.Render`: deterministic text for `MatchesSnapshot()` baselines. `LogSnapshotRenderer.Render(collector)` writes the captured records; `LogContractRenderer.Render(definitions)` writes one line per log definition (`1201 OrderProcessed Information "Order {OrderId} processed in {DurationMs} ms" OrderId,DurationMs`), ordered by event ID, so a renamed placeholder or a reworded template shows as a diff.
- **Event-driven waits on `FakeLogCollector`** *(v0.13.0+)*: `WaitForLogAsync(ILogRecordFilter, CancellationToken)`, `WaitForLogAsync(Func<FakeLogRecord, bool>, CancellationToken)`, and `WaitForLogsAsync(ILogRecordFilter, int, CancellationToken)` return once background work has logged the matching records, built on `FakeLogCollector.GetLogsAsync`: no polling, no real-time delay, and records already collected count. They read no clock: the token is the only bound. When the token ends a wait first, its `OperationCanceledException` counts the records and the matches and lists the records, the last 50 *(v0.18.0+)*. In a TUnit test that asserts on the record, LogAssertions.TUnit's `Assert.That(collector).WillLog(timeout, cancellationToken)` is the bounded wait: it fails with the captured records when the timeout runs out.
- **Inspection extensions on `FakeLogCollector`:** `Filter(params ILogRecordFilter[])` returns matching records, `CountMatching(params ILogRecordFilter[])` returns the count, `DumpTo(TextWriter)` and `DumpTo(TextWriter, DumpVerbosity)` *(v0.4.0+)* write the captured-records snapshot.

## Test-framework adapters

| Package | Test framework | Status |
|---|---|---|
| [`LogAssertions.TUnit`](https://www.nuget.org/packages/LogAssertions.TUnit/) | TUnit | Available now |

Adapters for other test frameworks (NUnit, xUnit, MSTest) are not planned; the family targets TUnit.

## Installation

```
dotnet add package LogAssertions.TUnit
```

`LogAssertions` comes transitively. You don't need to install it directly unless you're building your own adapter package. **Requirements:** .NET 10 and .NET 11; the TUnit adapter needs TUnit 1.95.10 or later, and this core package does not depend on TUnit.

## Direct use

If you're building a custom adapter or want non-asserting access to filtered records, the public surface lets you compose filters and inspect the collector without going through any test-framework's assertion type:

```csharp
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

using var logs = LogCollectorBuilder.Create();
var logger = logs.CreateLogger("MyCategory");
logger.LogWarning("validation failed: TimeoutMs out of range");

// Compose a reusable filter:
ILogRecordFilter validationWarning = LogFilter.All(
    LogFilter.AtLevel(LogLevel.Warning),
    LogFilter.Containing("validation", StringComparison.Ordinal));

// Inspect without asserting:
int count = logs.Collector.CountMatching(validationWarning);                 // 1
var matches = logs.Collector.Filter(validationWarning);                      // IReadOnlyList<FakeLogRecord>
using var writer = new StringWriter();
logs.Collector.DumpTo(writer);                                               // print the captured-records snapshot
```

## Building a custom adapter

A test-framework adapter package needs to:

1. Reference `LogAssertions`.
2. Provide entry-point methods that surface a fluent chain over the framework's assertion type.
3. Use `LogFilter` factory methods to build the filter chain.
4. Use `LogAssertionRendering.AppendCapturedRecords(...)` for the snapshot of captured records (so the format stays consistent across adapters). It writes every record; `LogAssertions.TUnit`'s own failure messages show only the last 50.

`LogAssertions.TUnit` is the reference implementation: see its source for the pattern.

## Stability

- The public surfaces above (`ILogRecordFilter`, `LogFilter`, `LogDefinition`, `LogCall`, `LogAssertionRendering`, `LogCollectorBuilder`, `LogCapture`, the renderers, the extension methods on `FakeLogCollector`), `GenerateLogDefinitionsAttribute` with the names the generator writes (`<Type>LogDefinitions`, one field per method, and the `All` list *(v0.18.0+)*) and its diagnostic IDs `LOGA001` to `LOGA006`, and the rule IDs `LOGA007` and `LOGA008`, are intended to stay stable. Before 1.0 a minor version can break them; every break is listed under **BREAKING** in the CHANGELOG with its migration.
- The output of `LogSnapshotRenderer` and `LogContractRenderer` is a pin-able contract: a change to it is listed as breaking.
- The exact text format of failure-message snapshots rendered by `LogAssertionRendering` is **not stable**. May gain extra detail or change formatting in any release. Pin filter match counts and broad markers in tests, not exact failure text.

## License

[MIT](https://github.com/JohnVerheij/LogAssertions.TUnit/blob/main/LICENSE). Copyright (c) 2026 John Verheij.
