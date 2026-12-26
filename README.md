# LogAssertions.TUnit

[![CI](https://github.com/JohnVerheij/LogAssertions.TUnit/actions/workflows/ci.yml/badge.svg)](https://github.com/JohnVerheij/LogAssertions.TUnit/actions/workflows/ci.yml)
[![CodeQL](https://github.com/JohnVerheij/LogAssertions.TUnit/actions/workflows/codeql.yml/badge.svg)](https://github.com/JohnVerheij/LogAssertions.TUnit/actions/workflows/codeql.yml)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/JohnVerheij/LogAssertions.TUnit/badge)](https://scorecard.dev/viewer/?uri=github.com/JohnVerheij/LogAssertions.TUnit)
[![OpenSSF Best Practices](https://www.bestpractices.dev/projects/16137/badge)](https://www.bestpractices.dev/projects/16137)
[![codecov](https://codecov.io/gh/JohnVerheij/LogAssertions.TUnit/branch/main/graph/badge.svg)](https://codecov.io/gh/JohnVerheij/LogAssertions.TUnit)
[![NuGet](https://img.shields.io/nuget/v/LogAssertions.TUnit.svg)](https://www.nuget.org/packages/LogAssertions.TUnit/)
[![Downloads](https://img.shields.io/nuget/dt/LogAssertions.TUnit.svg)](https://www.nuget.org/packages/LogAssertions.TUnit/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET](https://img.shields.io/badge/.NET-10.0%20%7C%2011.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Docs](https://img.shields.io/badge/docs-logassertions.dev-512BD4.svg)](https://logassertions.dev)

A TUnit-native fluent log-assertion DSL on top of `Microsoft.Extensions.Logging.Testing.FakeLogCollector`. Built using TUnit's `[AssertionExtension]` source generator, so the assertion entry points integrate directly into TUnit's `Assert.That(...)` pipeline with rich failure diagnostics.

> **Scope:** Test projects only. Not intended for production code.

> Part of the **[DotNetAssertions](https://dotnetassertions.dev)** family of assertion extensions for TUnit.

---

## Table of contents

- [Why this package](#why-this-package)
- [Install](#install)
  - [Setup: the test lifetime attribute (v0.14.0+)](#setup-the-test-lifetime-attribute-v0140)
  - [Upgrading to v0.14.0](#upgrading-to-v0140)
- [Package layout](#package-layout)
- [Namespaces (and a `GlobalUsings.cs` recommendation)](#namespaces-and-a-globalusingscs-recommendation)
- [Quick start](#quick-start)
- [Migrating from manual assertions](#migrating-from-manual-assertions)
- [Entry points](#entry-points)
  - [Waiting for background work: `WillLog` (v0.14.0+)](#waiting-for-background-work-willlog-v0140)
    - [`WillLog` with a fake clock](#willlog-with-a-fake-clock)
  - [Clocks (v0.14.0+)](#clocks-v0140)
  - [The log gate: `HasLoggedOnly` (v0.12.0+)](#the-log-gate-hasloggedonly-v0120)
  - [Shorthand entry points](#shorthand-entry-points)
- [Filter reference](#filter-reference)
  - [Level filters](#level-filters)
  - [Message filters](#message-filters)
  - [Exception filters](#exception-filters)
  - [Structured-state (property) filters](#structured-state-property-filters)
  - [Scope filters](#scope-filters)
  - [Identity filters (category, event)](#identity-filters-category-event)
  - [Typed definition filters (`Matching`, `MatchingCall`) (v0.11.0+)](#typed-definition-filters-matching-matchingcall-v0110)
    - [Generated definitions (v0.17.0+)](#generated-definitions-v0170)
    - [Where your `[LoggerMessage]` definitions must live](#where-your-loggermessage-definitions-must-live)
  - [Escape hatch](#escape-hatch)
  - [Combinator chain methods (`MatchingAny`, `MatchingAll`, `Not`, `WithFilter`)](#combinator-chain-methods-matchingany-matchingall-not-withfilter)
  - [Conditional configuration (`When`)](#conditional-configuration-when)
- [Terminators (`HasLogged` only)](#terminators-haslogged-only)
  - [Rate-limited records: `AtMostOncePer` (v0.14.0+)](#rate-limited-records-atmostonceper-v0140)
  - [Value-returning terminators (`GetMatch` / `GetMatches`)](#value-returning-terminators-getmatch--getmatches)
- [Sequence assertions: `HasLoggedSequence`](#sequence-assertions-hasloggedsequence)
  - [Concurrent steps: `ThenAnyOrder` (v0.4.0+)](#concurrent-steps-thenanyorder-v040)
- [Combining assertions with `.And` / `.Or`](#combining-assertions-with-and--or)
- [Batch assertions: `AssertAllAsync` and `Assert.Multiple` interop](#batch-assertions-assertallasync-and-assertmultiple-interop)
- [TUnit-native conveniences (`Because`, parallelism, Should)](#tunit-native-conveniences-because-parallelism-should)
- [Non-asserting inspection](#non-asserting-inspection)
  - [Dump verbosity (v0.4.0+)](#dump-verbosity-v040)
- [Failure diagnostics](#failure-diagnostics)
- [Analyzers](#analyzers)
- [Cookbook: common patterns](#cookbook-common-patterns)
- [Troubleshooting](#troubleshooting)
- [Design notes](#design-notes)
- [Stability intent (pre-1.0)](#stability-intent-pre-10)
- [Limitations and future work](#limitations-and-future-work)
- [Family compatibility](#family-compatibility)
- [Pair with](#pair-with)
  - [Compared with TUnit.Mocks.Logging](#compared-with-tunitmockslogging)
- [Background](#background)
- [Contributing](#contributing)
- [License](#license)

---

## Why this package

Asserting on log output during tests typically devolves into either:

- Manual `collector.GetSnapshot().Where(...).Count()` plumbing in every test, or
- Adding temporary `Console.WriteLine` calls during debugging because the assertion failure says "expected 1, got 3" without showing what was actually logged.

This library replaces both with a fluent DSL that integrates with TUnit's assertion pipeline and shows the captured records (including structured properties and scope content) in failure messages.

## Install

```
dotnet add package LogAssertions.TUnit
```

**Requirements:** TUnit 1.95.10 or later, .NET 10 or .NET 11. The package is AOT-compatible, trimmable, and uses no reflection in the assertion path.

### Setup: the test lifetime attribute (v0.14.0+)

Add one line to the test project, for example in `GlobalUsings.cs`:

```csharp
[assembly: LogAssertions.TUnit.LogAssertionsTestLifetime]
```

TUnit gives code inside a test no way to observe that test's end, so the package needs this opt-in. The attribute receives TUnit's start of each test (before its `[Before(Test)]` hooks) and end (after its `[After(Test)]` hooks), once per attempt of a retried test. It enables two things:

- [`DumpToTestOutputOnFailure()`](#write-the-logs-of-a-test-that-did-not-pass), which throws without it, with a message that names this line.
- Exact routing for the [test-output tee](#mirror-logs-into-the-test-report-createteed): a record is never written into a test that has ended. Without the attribute, the tee uses a coarser fallback (described there).

Apply it once in every test assembly (every test project), also when the package reaches a project only through another project: an assembly attribute is read from the assembly that holds the tests, so a test project without its own line behaves as if the attribute were missing. Everything else works without it. Without it, the first tee built in a test run writes one note to that test's output, naming this line.

### Upgrading to v0.14.0

v0.14.0 has three breaking changes. The first two fail at compile time, the third with a clear assertion failure. The tee also changes what it writes into the test report, without changing any outcome, and projects that run Meziantou's `TimeProvider` rules see a new diagnostic:

| Change | Migration |
|---|---|
| `LogCollectorBuilder.Create()` and `TestOutputLogCollectorBuilder.CreateTeed()` return a `LogCapture` instead of a `(Factory, Collector)` tuple. `var (factory, collector) = LogCollectorBuilder.Create();` fails to compile (`CS1061`: `LogCapture` has no `Deconstruct`; earlier the error named the new form). | `using var logs = LogCollectorBuilder.Create();`, then use `logs` as the `ILoggerFactory` and `logs.Collector` for assertions. `LogCapture` is also `IAsyncDisposable`: in async code write `await using var logs = ...` (analyzers such as Roslynator RCS1261 and Meziantou MA0042 report a plain `using` or an explicit `Dispose()` there). A field that holds the capture can be typed `LogCapture` (CA1859 asks for it) |
| A project with Meziantou MA0166 / MA0167 enabled (MA0167 is on in `all-warnings` mode) reports every `Create()` / `CreateTeed()` without a clock, since the `TimeProvider` overloads exist | pass the clock: the fake clock in scope (records then follow it), else `TimeProvider.System` |
| `AddTeedFakeLogging(builder, collector, level, teeProvider)` lost its `teeProvider` parameter | chain the provider: `.AddTeedFakeLogging(collector, level).AddProvider(provider)`; for TUnit's correlated output, `.AddFakeLogging(collector, level).AddCorrelatedTUnit(level)` |
| `HasLogged()...Never()`, `AtMost(n)`, `Exactly(0)` and `Between(0, n)` fail as vacuous when every level the chain targets sits below the collector's capture floor, as `HasNotLogged()` already did | assert at a captured level, or lower the floor (`LogCollectorBuilder.Create(minimumLevel)`) |
| The built-in tee no longer writes a record that no running test claims into a test that has ended; such a record is skipped and counted. See [where each record goes](#where-each-record-goes) | none; add the [lifetime attribute](#setup-the-test-lifetime-attribute-v0140) for exact routing |

## Package layout

This repo ships **two** NuGet packages:

| Package | Purpose | Depends on |
|---|---|---|
| [`LogAssertions`](https://www.nuget.org/packages/LogAssertions/) | Framework-agnostic core: `ILogRecordFilter` + `LogFilter` + `LogDefinition` and `LogCall` + the log-definition generator (`[assembly: GenerateLogDefinitions]`) + rendering (`LogSnapshotRenderer`, `LogContractRenderer`) + collector inspection extensions + event-driven waits (`WaitForLogAsync`) + `LogCollectorBuilder` and `LogCapture` | `Microsoft.Extensions.Diagnostics.Testing` |
| [`LogAssertions.TUnit`](https://www.nuget.org/packages/LogAssertions.TUnit/) | TUnit-specific entry points: `HasLogged()`, `HasNotLogged()`, `HasLoggedSequence()`, `HasLoggedOnly()`, `WillLog()` and shorthands; the test-output tee and the failure dump | `LogAssertions` + `TUnit.Assertions` + `TUnit.Core` |

You install `LogAssertions.TUnit`; `LogAssertions` comes transitively. Both are safe to reference from a shared test-support library (for example one that wires `AddTeedFakeLogging` for several test projects): `LogAssertions.TUnit` depends on `TUnit.Assertions` and `TUnit.Core`, not on the `TUnit` meta-package, so the library does not turn into a test project. Adapters for other test frameworks (NUnit, xUnit, MSTest) are not planned; the family targets TUnit.

## Namespaces (and a `GlobalUsings.cs` recommendation)

The two packages place types in two namespaces with deliberately-different scopes:

| Type / member | Namespace | Auto-imported? |
|---|---|---|
| `HasLogged()`, `HasNotLogged()`, `HasLoggedSequence()`, `HasLoggedOnly()`, `WillLog()` (the source-generated entry points) | `TUnit.Assertions.Extensions` | **Yes**: TUnit auto-imports this namespace |
| `HasLoggedOnce()`, `HasLoggedExactly()`, ... (shorthand entry points, since 0.2.2) | `TUnit.Assertions.Extensions` | **Yes**: same auto-import path |
| `LogCollectorBuilder.Create(...)` (returns a `LogCapture`), `LogCollectorBuilder.CreateDiscarding(...)` | `LogAssertions` | **No**: needs `using LogAssertions;` |
| `LogFilter.AtLevel(...)`, `ILogRecordFilter`, `Filter`/`CountMatching`/`DumpTo`/`WaitForLogAsync` extensions | `LogAssertions` | **No**: needs `using LogAssertions;` |
| `LogSnapshotRenderer`, `LogContractRenderer` | `LogAssertions.Render` | **No**: needs `using LogAssertions.Render;` |
| `TestOutputLogCollectorBuilder`, `AddFakeLogging`/`AddTeedFakeLogging`, `DumpToTestOutput`/`DumpToTestOutputOnFailure`, `AssertAllAsync(...)`, `LogAssertionsTestLifetimeAttribute` | `LogAssertions.TUnit` | **No**: needs `using LogAssertions.TUnit;` (the attribute line spells the namespace out) |

**Practical consequence:** test files that *only* call assertion entry points need no `using` from this package. Files that use `LogCollectorBuilder` or build composable filters via `LogFilter` need `using LogAssertions;`; files that use the TUnit helpers (the tee builders, `DumpToTestOutput*`, `AssertAllAsync`) also need `using LogAssertions.TUnit;`.

**Recommended:** put all four into a single `GlobalUsings.cs` in your test project so every test file sees them without ceremony:

```csharp
// tests/MyApp.Tests/GlobalUsings.cs
global using System;                                     // StringComparison
global using LogAssertions;                              // LogCollectorBuilder, LogFilter, etc.
global using Microsoft.Extensions.Logging;               // LogLevel
global using Microsoft.Extensions.Logging.Testing;       // FakeLogCollector, FakeLoggerProvider
```

`System` is included because every `Containing(...)` filter call requires `StringComparison`. Test projects that disable `<ImplicitUsings>enable</ImplicitUsings>` (common in strict-analysis codebases) won't get `System` for free, so this entry prevents a compile error on the first `Containing()` call.

This setup also eliminates the IDE0005 ("unnecessary using") chatter that otherwise appears in test files that don't directly use `LogCollectorBuilder` but live alongside ones that do.

## Quick start

```csharp
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

[Test]
public async Task Validation_failure_is_logged()
{
    await using var logs = LogCollectorBuilder.Create();
    var logger = logs.CreateLogger<MyValidator>();
    new MyValidator(logger).Validate(invalidInput);

    await Assert.That(logs.Collector)
        .HasLogged()
        .AtLevel(LogLevel.Warning)
        .Containing("validation failed", StringComparison.Ordinal)
        .WithCategory("MyApp.MyValidator")
        .Once();

    await Assert.That(logs.Collector).HasNotLogged().AtLevel(LogLevel.Error);
}
```

**Lifetime / disposal:** `LogCollectorBuilder.Create()` returns a `LogCapture` (v0.14.0+): the logger factory itself, so you can pass it wherever an `ILoggerFactory` is expected, plus its `Collector` for assertions. One `using` disposes the factory and its providers; in async code use `await using`, since it is also `IAsyncDisposable` and analyzers that prefer asynchronous disposal (Roslynator RCS1261, Meziantou MA0042) report a plain `using` there. Disposal does not stop capture: a logger created before keeps writing into the collector, so dispose at the end of the test, which `await using var` does. The collector keeps its records after disposal, so assertions can still run.

---

## Migrating from manual assertions

If you already use `FakeLogCollector` directly, the typical "before" pattern is to pull a snapshot, filter with LINQ, and write multiple assertions against the result:

```csharp
// Before: manual:
var records = collector.GetSnapshot();
var warnings = records.Where(r => r.Level == LogLevel.Warning).ToList();
await Assert.That(warnings).HasCount().EqualTo(1);
await Assert.That(warnings[0].Message).Contains("timeout", StringComparison.Ordinal);
```

The "after" with `LogAssertions.TUnit` is one fluent chain that reads as a single intent and produces a failure message with the captured records (including structured state and scope content) when the chain doesn't match:

```csharp
// After: LogAssertions.TUnit:
await Assert.That(collector)
    .HasLogged()
    .AtLevel(LogLevel.Warning)
    .Containing("timeout", StringComparison.Ordinal)
    .Once();
```

Two practical wins on top of the readability:

- **Failure diagnostics.** The "before" snippet's failure says *"expected 1, got 3"* (or *"expected to contain 'timeout'"*). The "after" snippet's failure renders the full captured-records snapshot: level, category, message, structured state, scope: so you can see *which* three records came through and why none matched, without adding `Console.WriteLine` calls.
- **Composability.** The same chain extends to scopes (`WithScopeProperty("RequestId", id)`), structured properties (`WithProperty("UserId", 42)`), exception types (`WithException<TimeoutException>()`), and combinator nodes (`MatchingAny(...)`, `Not(...)`) without restructuring the test.

See the [Cookbook](#cookbook-common-patterns) for the patterns this replaces in practice.

### Prefer structured matchers over substring matching

`.Containing("...")` couples a test to the *rendered* message text, so it silently rots when a `[LoggerMessage]` template is reworded. When the assertion is really about a structured field, an attached exception, or a scope value, the dedicated matcher is both more robust and more precise; reach for the substring form only when the rendered text itself is what the test is about.

| Instead of (substring) | Prefer (structured) |
|---|---|
| `.Containing("OrderId=42")` | `.WithProperty("OrderId", 42)` |
| `.Containing("failed")` on an `Error` line | `.WithException<TException>()` (or `.WithExceptionMessage(...)`) |
| `.Containing(requestId.ToString())` | `.WithScopeProperty("RequestId", requestId)` |
| `.Containing("retries=")` just to prove a key is present | `.WithScopeProperty("retries")` *(v0.7.0+)* |
| `.Containing("user created")` matching the template text | `.WithMessageTemplate("user created")` (value-independent) |
| multi-step "warn then debug then reconnected" via several asserts | `.HasLoggedSequence().Then(...).Then(...)` |
| any of the above pinning a specific `[LoggerMessage]` definition | `.Matching(definition)` *(v0.11.0+; see [typed definition filters](#typed-definition-filters-matching-matchingcall-v0110))* |

`.WithMessageTemplate` matches the original `[LoggerMessage]` template rather than the rendered values, so it survives a value change while still pinning intent. The structured matchers also keep the failure diagnostics: a `.WithProperty` miss lists the structured state actually captured, not just "substring not found". From v0.11.0, `.Matching(LogDefinition)` goes one step further: it references the definition itself, so the assertion holds no message text to keep in sync, and a renamed definition (or a change to its signature) breaks the capture at compile time. The rule [`LOGA007`](#loga007) *(v0.20.0+)* finds the text checks that a definition covers, and its code fix rewrites them.

---

## Entry points

Five core entry points are emitted by TUnit's source generator and surface as extension methods on `Assert.That(FakeLogCollector)`.

| Entry point | Default expectation | Terminators allowed |
|---|---|---|
| `HasLogged()` | At least 1 matching record | All count terminators and `AtMostOncePer` (see below) |
| `HasNotLogged()` | Zero matching records | None: fixed at zero |
| `HasLoggedSequence()` | An ordered series of matches; `Then()` separates steps, or `Step(definition)` *(v0.12.0+)* adds a typed step | None: each step's match is implicit |
| `HasLoggedOnly(floor)` *(v0.12.0+)* | Nothing at or above `floor` other than the definitions passed to `Allowing(...)` | None: `Allowing(...)` sets the allowlist |
| `WillLog(timeout, cancellationToken)` *(v0.14.0+)* | At least 1 matching record, waiting until it arrives | `Once()`, `Exactly(n)`, `AtLeast(n)`, `Between(min, max)` (counts of at least 1), `GetMatch()`, `GetMatches()` |

All but `HasLoggedOnly` accept the full filter chain. `HasLogged()` is the workhorse; `HasNotLogged()` is its inverse with cleaner failure semantics; `HasLoggedSequence()` is for multi-step traces (e.g. *"Started -> Validation failed -> Stopped"*); `WillLog()` waits for a record that background work logs later.

### Waiting for background work: `WillLog` (v0.14.0+)

```csharp
await Assert.That(collector).WillLog(TimeSpan.FromSeconds(5), cancellationToken)
    .AtLevel(LogLevel.Warning)
    .Containing("would collide", StringComparison.Ordinal)
    .Once();
```

`WillLog` is the event-driven form of `HasLogged()`: it waits on `FakeLogCollector.GetLogsAsync`, the stream `WaitForLogAsync` uses (no polling, no real-time delay). The count is read from the collector right after the minimum number of matching records has been captured. Records captured by then count, including ones logged before the assertion ran. A record that arrives after the assertion has passed isn't checked: to pin "no more than one", assert `HasLogged()...Once()` after the work has settled. The assertion fails when that count is above the maximum. When `timeout` or the token ends the wait, the records the collector holds at that moment decide *(v0.14.1+)*: enough matching records pass (also a record captured just before the timeout fired, or records already captured when the token was canceled before the assertion ran); otherwise it fails with the same diagnostics as `HasLogged()`: the expectation, the count, and the captured records. A chain whose levels all sit below the collector's capture floor fails at once, since no such record can arrive.

- The `timeout` is required and is the bound; the token is optional. It is real time, and it starts when the assertion runs (at `await`), not when the chain is built. Choose a timeout below the test's own `[Timeout]`, so the wait fails with its own diagnostics first.
- A wait proves that records arrived, not that no more follow, so there is no `Never()` or `AtMost(n)`. For absence, use `HasNotLogged()` after the work has finished.
- `GetMatch()` / `GetMatches()` run the assertion and return the matches, as on `HasLogged()`.

#### `WillLog` with a fake clock

When the background work waits on a fake clock, the wait must already run while the test advances the clock. Start the assertion, advance, then await it. With `AdvanceOnEachTimerUntilAsync` from [TimeAssertions](#pair-with) 0.11.0 or later, which awaits the task it is given, one line does it:

```csharp no-compile
await clock.AdvanceOnEachTimerUntilAsync(WaitForCollisionAsync(), step, cancellationToken);

async Task WaitForCollisionAsync() =>
    await Assert.That(logs.Collector).WillLog(TimeSpan.FromSeconds(5), cancellationToken)
        .AtLevel(LogLevel.Warning).Containing("would collide", StringComparison.Ordinal).Once();
```

Before TimeAssertions 0.11.0, `AdvanceOnEachTimerUntilAsync` advances until the task completes but does not observe its outcome, so a failed `WillLog` would be dropped and the test would pass. Await the task again:

```csharp no-compile
var logged = WaitForCollisionAsync();
await clock.AdvanceOnEachTimerUntilAsync(logged, step, cancellationToken);
await logged; // rethrows WillLog's failure message if the record did not come
```

- The chain sits in a local function that awaits it, because TUnit's analyzer (`TUnitAssertions0002`, an error) requires every `Assert.That(...)` to be awaited; storing the task of `.AssertAsync()` or `.GetMatch()` in a variable does not compile under it. For the record itself, make the local function return `Task<FakeLogRecord>` with `.Once().GetMatch()`.
- With a plain `FakeTimeProvider`, start the task, call `clock.Advance(...)`, then await the task.
- The `timeout` stays real time: it bounds how long the test waits, not how much fake time passes.

### Clocks (v0.14.0+)

Two clocks are involved, and each member says which one it reads. **Record timestamps** (`FakeLogRecord.Timestamp`) come from the collector's clock: the system clock, unless the capture is built with one, `LogCollectorBuilder.Create(timeProvider)` or `TestOutputLogCollectorBuilder.CreateTeed(timeProvider)` (or a `FakeLogCollector` created with `FakeLogCollectorOptions.TimeProvider` and passed to `AddFakeLogging`). `AtMostOncePer` and the times in `DumpToTestOutputOnFailure` read these timestamps, so they follow a fake clock. **`WillLog`'s `timeout`** is real time (`TimeProvider.System`) whatever the collector's clock: it bounds how long the test waits for real background work. A fake clock is `FakeTimeProvider` from the `Microsoft.Extensions.TimeProvider.Testing` package.

```csharp
using Microsoft.Extensions.Time.Testing;

var clock = new FakeTimeProvider();
await using var logs = LogCollectorBuilder.Create(clock);   // record timestamps follow the fake clock
```

### The log gate: `HasLoggedOnly` (v0.12.0+)

The other entry points assert that an *expected* record is present. The gate asserts that no **unexpected**
one is, which is the check most suites are missing:

```csharp
// "nothing at Warning-or-above escaped, except these two known-good events"
await Assert.That(collector).HasLoggedOnly(LogLevel.Warning)
    .Allowing(
        UpstreamContractViolated,   // deliberately emitted; flags an upstream bug
        StaleSessionDropped);      // benign post-restart close

// no allowlist: the clean-run check
await Assert.That(collector).HasLoggedOnly(LogLevel.Warning);
```

Every record **at or above the floor** must carry the identity of an allowed definition. Records
**below the floor are always permitted and never enumerated** - that is what makes the gate usable
on a real service, where the Debug/Trace volume (heartbeats, request bodies) is enormous but the
warning-and-above band is small enough to list.

Assert it once **per test class or fixture** (a TUnit `[After]` hook over the fixture's collector is
the natural home), not per test. Because it keys on definition identity rather than wording, a
reworded template cannot slip an unexpected record past it.

Guard against a false green: if the collector's **capture floor** sits above the gate's floor, the
records the gate claims to inspect were never captured, so the gate fails loudly as vacuous rather
than passing for the wrong reason (the same protection `HasNotLogged()` has).

**Expect it to fail the first time.** Added to an existing golden-path suite, the gate is an audit: it
lists every warning-or-above record the tests have been producing unnoticed. Each one is either a real
defect, a fixture gap (a missing setting, a stub that logs an error), or a known-good event that
belongs in `Allowing(...)`. Work through the list once; after that, a new entry means a regression.

The gate answers *what* escaped. For *how often* a known record may appear, pair it with a count on that
definition: `await Assert.That(collector).HasLogged().Matching(RetryScheduled).Exactly(3);`.

### Shorthand entry points

Wrappers that pre-configure the most common chains. Each returns the underlying assertion type so additional filters can still be appended.

| Shorthand | Equivalent to |
|---|---|
| `HasLoggedOnce()` | `HasLogged().Once()` |
| `HasLoggedExactly(int)` | `HasLogged().Exactly(int)` |
| `HasLoggedAtLeast(int)` | `HasLogged().AtLeast(int)` |
| `HasLoggedAtMost(int)` | `HasLogged().AtMost(int)` |
| `HasLoggedBetween(int, int)` | `HasLogged().Between(int, int)` |
| `HasLoggedNothing()` | `HasNotLogged()` (no filters: asserts the collector is empty) |
| `HasLoggedWarningOrAbove()` | `HasLogged().AtLevelOrAbove(LogLevel.Warning)` |
| `HasLoggedErrorOrAbove()` | `HasLogged().AtLevelOrAbove(LogLevel.Error)` |

```csharp
await Assert.That(collector).HasLoggedOnce().AtLevel(LogLevel.Warning).Containing("retry", StringComparison.Ordinal);
await Assert.That(collector).HasLoggedNothing();
await Assert.That(collector).HasLoggedErrorOrAbove();
```

---

## Filter reference

Filters chain freely. Within a single assertion (or within a single sequence step) every filter is **AND**-combined: a record matches only when every filter's predicate holds.

### Level filters

| Filter | Behavior |
|---|---|
| `AtLevel(LogLevel)` | Exact level match |
| `AtLevelOrAbove(LogLevel)` | `record.Level >= threshold` (e.g. *"any warning or worse"*) |
| `AtLevelOrBelow(LogLevel)` | `record.Level <= threshold` (e.g. *"only diagnostic-tier"*) |
| `AtAnyLevel(params LogLevel[])` | Match any level in the supplied set (e.g. *"Warning or Error but not Critical"*) |
| `NotAtLevel(LogLevel)` | Inverse of `AtLevel`: convenience over `Not(LogFilter.AtLevel(...))` |
| `ExcludingLevel(LogLevel)` | Alias for `NotAtLevel`, reads better in negative-filter chains |

```csharp
await Assert.That(collector).HasLogged().AtLevelOrAbove(LogLevel.Warning).AtLeast(1);
await Assert.That(collector).HasNotLogged().AtLevelOrAbove(LogLevel.Error);
await Assert.That(collector).HasLogged().AtAnyLevel(LogLevel.Warning, LogLevel.Error).AtLeast(1);
```

### Message filters

| Filter | Behavior |
|---|---|
| `Containing(string substring, StringComparison comparison)` | Formatted message contains substring (comparison **explicit by design**: no implicit culture) |
| `ContainingAll(StringComparison, params string[])` | Formatted message contains every one of the substrings |
| `ContainingAny(StringComparison, params string[])` | Formatted message contains at least one of the substrings |
| `Matching(Regex)` | Formatted message matches the regex |
| `WithMessage(Func<string, bool> predicate)` | Predicate over the formatted message |
| `WithMessageTemplate(string template)` | The pre-substitution template (e.g. `"Order {OrderId} processed"`) equals `template` exactly. Resolved from MEL's magic `{OriginalFormat}` structured-state entry |
| `NotContaining(string, StringComparison)` | Inverse of `Containing`: convenience over `Not(LogFilter.Containing(...))` |
| `ContainingAnywhere(string substring, StringComparison comparison)` *(v0.18.0+)* | The substring occurs anywhere in the record: the formatted message, a structured property value, a scope (its values, items, or text), or the message of the exception or of an exception it wraps. `Containing` searches the formatted message only |

`ContainingAnywhere` checks that a secret is in no text of the record the search reads (where a failure names `scope` for a hit in a scope's own text, such as the literal text of a template scope, the scope line shows the scope's pairs, not that text); what it does not read, the elements of a lazy query, a generator or a one-shot sequence that is not a scope of pairs, is listed below, so a pass does not cover a secret only there. A value logged as a property the template does not use, a scope value (a caller or request scope), or the message of an inner exception does not show in the formatted message, so `HasNotLogged().Containing(secret, ...)` passes while the secret is in the record:

```csharp
await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal);
```

It searches the formatted message; every structured property value except the template; and every scope and the record's exception chain, reading each value the same way: a text as it is; a key/value shape (pairs of `KeyValuePair<string, object?>` or `KeyValuePair<string, string?>`, such as a dictionary or a scope created from a message template, or any other dictionary that implements the non-generic `IDictionary`, such as a `Dictionary<string, string[]>`) by its values, the key `{OriginalFormat}` (a message template) left out; a tuple by its items; any other collection by its items (a `string[]`, say); and every value, collection or not, also by its own `ToString()` with the invariant culture, unless that is only its type name (a tuple's own text excepted, its items give it). Collections are read three levels deep, and a collection that contains itself once per path. Only materialized collections are enumerated: a non-generic `ICollection` (an array, a `List<T>`, a `Dictionary<TKey, TValue>`), an `IReadOnlyCollection<object?>` (a `HashSet<string>`, say), a tuple, and a collection of key/value pairs. A dictionary that implements only the generic `IDictionary<TKey, TValue>` (an `ExpandoObject`, say) is read by its own text, as is any other shape, and a `NameValueCollection`, which enumerates its keys, by those keys, not its values. Any other `IEnumerable` (a lazy LINQ query, a generator, an `IQueryable`, a one-shot or consuming sequence such as `BlockingCollection<T>.GetConsumingEnumerable()`) is read by its own text and never enumerated, and a collection that throws `InvalidOperationException` while it is read (changed by another thread meanwhile, or a default `ImmutableArray<T>`) is read by its text too, as is a value-typed set such as `HashSet<int>` (neither interface) and an array of pointers or function pointers (an `int*[]`), whose elements cannot be boxed *(v0.19.0+)*. A scope itself that is an `IEnumerable<KeyValuePair<string, object?>>`, the contract of a logging scope that providers and `WithScopeProperty` enumerate, is read as pairs also when it is not materialized, one pair at a time: the search stops at the first hit and holds no pairs. Such a scope is read up to 1,000,000 pairs: when the substring is found nowhere in the record and the scope goes on past them, the filter throws `InvalidOperationException` instead of reading on, since the rest could hold the substring and a scope can be endless, so the limit never makes `HasNotLogged` pass. Each read enumerates such a scope again, so a sequence that can be read only once is used up by the first read: a later assertion, and the location line of a failure, find no pairs in it. The collector holds a scope by reference, so it is read when the assertion runs: a list changed after the log call is read as it is then. Keys are not searched, nor are the category and the event name; only where an item of another shape (a `KeyValuePair<string, int>`, say) or a scope object without pairs is read by its own text can that text hold a name. The exception chain is the record's exception and every exception it wraps (`InnerException`, and each inner exception of an `AggregateException`), by their messages. A failure writes, under each listed record that holds the substring, where it was found (the first 20 places, then `... (N more)`), and the scope line shows each scope the way the search reads it (`t=[a, b]`, `Token=x`, `(a, 1234.5)`, at most 20 elements of a collection, then `... (N more)`), so a hit the record lines would not otherwise show (an inner exception, an unused property, a nested value) is visible:

```text
  [fail] Db: query failed
    exception: InvalidOperationException: outer
    found "hunter2" in: exception FormatException (inner, depth 1)
```

`WithMessageTemplate` is useful when you want to pin a specific call site without coupling to the substituted parameter values:

```csharp
// matches every "Order N processed" log regardless of N
await Assert.That(collector).HasLogged()
    .WithMessageTemplate("Order {OrderId} processed").AtLeast(1);
```

### Exception filters

| Filter | Behavior |
|---|---|
| `WithException<TException>()` | `record.Exception is TException` (assignable) |
| `WithException()` | Any record with a non-null `Exception`, regardless of type |
| `WithoutException()` *(v0.6.0+)* | `record.Exception is null`. The complement of `WithException()`: asserts the deliberate absence of an exception (for example a record logged at warning or error level with no exception attached). |
| `WithException(Func<Exception, bool> predicate)` | Predicate over the exception (predicate not invoked for null exception) |
| `WithExceptionMessage(string substring, StringComparison comparison)` *(explicit-comparison overload added in v0.4.0)* | `record.Exception?.Message` contains substring under the supplied comparison; records without an exception never match. The legacy single-arg `(string substring)` overload was `[Obsolete]` from v0.4.0 and was removed in v0.6.0; pass the comparison explicitly. |
| `WithInnerException<TInner>()` *(v0.4.0+)* | `record.Exception?.InnerException is TInner` (assignable). Walks one level only; deeper nesting is not searched. |
| `WithInnerExceptionMessage(string substring, StringComparison comparison)` *(v0.4.0+)* | `record.Exception?.InnerException?.Message` contains substring under the supplied comparison; records without an inner exception never match. |

```csharp
await Assert.That(collector).HasLogged()
    .WithException<TimeoutException>()
    .WithExceptionMessage("connection", StringComparison.Ordinal)
    .Once();

// gRPC / RPC pattern: transport exception (RpcException) wraps the underlying domain
// exception. Combine the outer-type filter with the inner-type filter on the same chain:
await Assert.That(collector).HasLogged()
    .WithException<RpcException>()
    .WithInnerException<TimeoutException>()
    .WithInnerExceptionMessage("upstream", StringComparison.Ordinal)
    .Once();
```

The `WithInnerException` filters walk only `Exception.InnerException` (one level). Deeper chains (`InnerException.InnerException...`) and `AggregateException.InnerExceptions` are not flattened: most logged exception graphs in MEL flows are one level deep, and one-level matching keeps the predicate fast and predictable. If you need deeper inspection, use `WithException(predicate)` and walk the chain yourself.

### Structured-state (property) filters

`Microsoft.Extensions.Logging` exposes structured properties on each record (the parameters captured by `LoggerMessage` source generators or by message-template logging calls).

| Filter | Behavior |
|---|---|
| `WithProperty(string key, string? value)` | Property's formatted string value equals `value` (ordinal) |
| `WithProperty(string key, Func<string?, bool> predicate)` | Predicate over the formatted string value (use for ranges, regex, or null-checks; a null-check on a key that the records of a matched definition never carry fails, see [below](#structured-state-property-filters)) |
| `WithProperty<T>(string key, T value)` *(v0.6.0+; `where T : IParsable<T>`)* | Matches when the stored text is the text the record stores for `value` (invariant culture, no format), or parses back (invariant culture) to a `T` equal, via `EqualityComparer<T>.Default`, to `value` or to `value` read back from that text *(v0.18.0+: as logged)*. A value therefore matches at the precision the record keeps: a `DateTimeOffset` without its fraction of a second, also in another offset (the same instant); a `DateTime` by its clock reading without its fraction of a second (the record keeps no kind); a `TimeOnly` without seconds; `TimeSpan`, `double`, `float`, `Half`, `decimal`, `DateOnly` and the integer types are exact. To compare the full value, log it as a text that keeps it, such as `at.ToString("O", CultureInfo.InvariantCulture)`, and compare that text with `WithProperty(key, string)`; a format in the template, such as `{At:O}`, formats the message, not the stored value. When the logged text loses part of the value, a failure shows both: `CanceledAt = 11/30/2026 14:05:06 +00:00 (logged form of 2026-11-30T14:05:06.1230000+00:00)`. An absent value never matches. A `Nullable<T>` argument does not compile (CS0313, `int?` is not `IParsable<int?>`): pass `.Value`, or `(string?)null` to match an absent or null value. |
| `WithProperty<T>(string key, Func<T, bool> predicate)` *(v0.6.0+; `where T : IParsable<T>`)* | Parses the stored string back to `T` (invariant culture) and applies the predicate to the typed value. The predicate sees the value at the logged precision. |

Note: `FakeLogRecord` exposes structured-state values as **strings** (the formatted form), so the `string?` predicate overload receives a `string?`. For a known parsable type, prefer the typed `WithProperty<T>` overloads (added in v0.6.0), which parse the stored string back to `T` for you using the invariant culture:

```csharp
using System.Globalization;

// Typed (v0.6.0+): the stored "1001" is parsed back to int before the predicate runs.
await Assert.That(collector).HasLogged()
    .WithProperty<int>("OrderId", n => n > 1000)
    .AtLeast(1);

// String form (still available) when you want raw-string control:
await Assert.That(collector).HasLogged()
    .WithProperty("OrderId", v =>
        int.TryParse(v, CultureInfo.InvariantCulture, out var n) && n > 1000)
    .AtLeast(1);
```

**A key the matched definitions' records do not carry fails (v0.18.0+).** When the chain also matches definitions (`Matching(definition)`, `MatchingAny(...)` or `MatchingCall(...)`), the collector holds records of them, and none of those records carries the `WithProperty` key, the check cannot test anything. It fails every record, or passes without testing anything: under `HasNotLogged()`, under a count that admits zero, or with an expected `null`, which also matches a record without the key. The assertion fails instead, whatever the order of the chain, and states what the records show:

```text
... but WithProperty key "OrderID" is carried by none of the 3 record(s) of the matched definition LogOrderShipped#1202 "Order {OrderId} shipped to {City}" (their keys: OrderId, City)
```

The check rests on the records alone. With no record of the definitions in the collector there is no check, and the chain counts as before; for `MatchingAny(...)`, also one nested in another, every listed definition needs a record, as a definition without records says nothing about the keys its records would carry (the verbose and the terse form of one event, only one of them logged, keep their own keys). A `MatchingAny(...)` that also lists a filter other than `Matching` or `MatchingCall`, such as `Containing(...)`, is not checked: a record it admits need not be of a listed definition. Nor is a `WithProperty` inside `Not(...)` or inside `MatchingAny(...)`: only the property checks of the chain itself, and of `All(...)` / `MatchingAll(...)` in it, are checked. A key the records do carry is no typo, also one an enricher adds or the message template's own `{OriginalFormat}`. It is made only for a definition whose records share their keys: every definition except one generated from, or captured from, a method that the logging generator of Microsoft.Extensions.Telemetry compiled, which can leave out a `[LogProperties]` property that is `null`, so its records can carry different keys. The test project's own `[LoggerMessage]` methods are such methods: Microsoft.Extensions.Diagnostics.Testing, which this package depends on, brings in that generator. An enricher that adds a key to some records only can make the check fail for a key the records it holds happen to lack; create that definition with `recordsShareKeys: false` to leave it out: `LogDefinition.Create(d.Id, d.Level, d.Template, d.PlaceholderNames, recordsShareKeys: false)`. In a `MatchingAny(...)` group, such a definition leaves the whole group unchecked, as its records may carry the key. `WillLog` makes the check when its wait ends, on the records held then: an earlier record without the key does not end a wait that a later record would pass, a typo costs the timeout (the failure names both), and a check that accepts a missing value (an expected `null`) ends the wait at the first record and fails there, as on `HasLogged`. Each step of a sequence, and each sub-step of `ThenAnyOrder`, is checked on its own. The check runs on a LogAssertions.TUnit chain; the core's `CountMatching`, `Filter` and `WaitForLogAsync` do not make it.

### Scope filters

Scopes are values pushed via `logger.BeginScope(...)`. They surround any log records emitted while the scope is active.

| Filter | Behavior |
|---|---|
| `WithScope<TScope>()` | A scope of type `TScope` was active when the record was emitted |
| `WithScopeProperty(string key, object? value)` | A scope contains a property `key` matching `value` (`object.Equals` semantics) |
| `WithScopeProperty(string key, Func<object?, bool> predicate)` | A scope contains a property `key` whose value satisfies the predicate |
| `WithScopeProperty(string key)` *(v0.7.0+)* | A scope contains a property `key`, regardless of its value (a `null` value still counts as present). For scope values set internally and unknown to the test, such as caller-info scopes. Pairs with `HasNotLogged().WithScopeProperty(key)`. |
| `WithScopeProperty<T>(string key, T value)` *(v0.6.0+)* | Typed match: the scope value is a `T` equal to `value` (compared via `EqualityComparer<T>.Default`). A scope value of a different runtime type never matches. |
| `WithScopeProperty<T>(string key, Func<T, bool> predicate)` *(v0.6.0+)* | Typed predicate: the scope value is a `T` satisfying the predicate. |
| `WithScopeProperties(IReadOnlyDictionary<string, object?> required)` *(v0.4.0+)* | Subset match across all active scopes: every key/value pair in `required` must match in some scope, but different pairs may match in different scopes. Empty dictionary matches every record (vacuous truth). |

"A scope" in this table is one the filter reads: a sequence of `KeyValuePair<string, object?>` pairs, such as a `Dictionary<string, object?>` or a scope from a message template, the shape that the OpenTelemetry OTLP exporter and the JSON console formatter export as properties. A `Dictionary<string, string>`, a `Hashtable` or another key/value shape is not read, so a key logged only in one never matches, and `HasNotLogged().WithScopeProperty(key)` passes over it. A failed assertion says so *(v0.19.0+)*: under each listed record that carries a `WithScopeProperty` key of the chain (of a sequence, of the step that did not match) in such a shape, a note per key names that type (every such type, when the record carries the key in more than one). On `HasLogged`, `WillLog` and `HasLoggedSequence`, a failure with too few matches counts those records per type, on a line of its own for each key that records carry so (each key once, in chain order): right after the headline on `HasLogged` and `WillLog`, and on `HasLoggedSequence` right after the lines of the step that did not match (`Step filters: ...`, or the sub-step lines of an any-order group, with the keys of all its sub-steps). Two failures given instead of the count (on `HasLoggedSequence`, instead of a step that did not match) add the same lines, right after their explanation: the one that names a `WithProperty` key no record of the matched definition carries (see [Structured-state (property) filters](#structured-state-property-filters)), when the count needs at least one match (not under a count that admits zero, such as `Never()`, so that it reads as `HasNotLogged()`, which gets no line; on `HasLoggedSequence`, with the keys of the step that names it), and the one a `WillLog` chain whose levels all sit below the capture floor gives at once. A `WithScopeProperty` inside `Not(...)` or inside `MatchingAny(...)` gets neither notes nor lines: only the scope checks of the chain itself, and of `All(...)` / `MatchingAll(...)` in it, do. Whether an assertion passes does not change. The notes and the lines state where the key is, never that a record would match, and they never throw: no filter or predicate of the chain runs for them, and no scope of the pairs `WithScopeProperty` reads is read for them (so a host's scopes, such as the one `ActivityTrackingOptions` adds or ASP.NET Core's request scope, make no difference). They read only key/value shapes of these types: an array of any rank and lower bound, a `List<T>`, an `ImmutableArray<T>` or an `ImmutableList<T>`, by their elements that are `KeyValuePair<string, string>` or `KeyValuePair<string, object?>` pairs, when the element type is one of those two, `object` or `ValueType` (a `byte[]` or a `List<int>` is not read at all; a collection of `KeyValuePair<string, object?>` pairs that `WithScopeProperty` reads, such as a `List<KeyValuePair<string, object?>>` or a one-dimensional `KeyValuePair<string, object?>[]`, is a pair scope, which they never read; `KeyValuePair<string, string>[,]` names an array of two dimensions, and `KeyValuePair<string, string>[*]` one of one dimension whose lower bound is not zero, a type C# cannot write); a `Dictionary<TKey, TValue>`, `SortedDictionary<TKey, TValue>`, `SortedList<TKey, TValue>`, `ConcurrentDictionary<TKey, TValue>`, `ImmutableDictionary<TKey, TValue>`, `ImmutableSortedDictionary<TKey, TValue>` or `FrozenDictionary<TKey, TValue>` (named by that public type); and a `Hashtable`. They compare keys ordinally, and of a dictionary only keys that are strings. The notes and the lines say a record may also carry the key as a pair; the lines also say what the exporters do (the OpenTelemetry OTLP exporter and the JSON console formatter export a scope as properties only when it is an `IEnumerable<KeyValuePair<string, object?>>`: the OTLP exporter leaves any other scope out, and the JSON console formatter writes it as one text value), as facts, not as the reason a failure happened. A record is silent when its key is only in a shape of another type (a collection type of your own, a subclass, a `ReadOnlyDictionary`, which reads the dictionary it wraps, or any other type not listed), under a key that is not a string, in a pair of another type (such as `KeyValuePair<string, int>`), or in a collection that throws `InvalidOperationException` while it is read.

Chaining `WithScopeProperty` calls matches each key independently across all active scopes: `.WithScopeProperty("a", 1).WithScopeProperty("b", 2)` accepts a record where `a=1` is in some scope **and** `b=2` is in some scope, not necessarily the same one. To require both on a single scope, push them in one `BeginScope(dictionary)`; to require a set of pairs as a subset across scopes, use `WithScopeProperties(dictionary)`.

Scope values keep their runtime type (unlike structured-state values, which are stored as strings), so the typed `WithScopeProperty<T>` overloads (added in v0.6.0) compare typed-to-typed without boxing boilerplate. They read cleanly when the scope value is a known type:

```csharp
// MessageId is a Guid in the scope; CallerLine is an int.
await Assert.That(collector).HasLogged().WithScopeProperty("MessageId", messageId).AtLeast(1);
await Assert.That(collector).HasLogged().WithScopeProperty<int>("CallerLine", line => line > 0).Once();
```

Scope-property filters recognize the two AOT-friendly idioms:

```csharp
// dictionary scope: the canonical structured pattern
using (logger.BeginScope(new Dictionary<string, object?> { ["OrderId"] = 42 }))
    DoWork();

await Assert.That(collector).HasLogged().WithScopeProperty("OrderId", 42).AtLeast(1);
```

```csharp
// formatted-template scope via LoggerMessage.DefineScope (avoids CA1848)
private static readonly Func<ILogger, int, IDisposable?> OrderScope =
    LoggerMessage.DefineScope<int>("Order {OrderId}");

using (OrderScope(logger, 42)) DoWork();

await Assert.That(collector).HasLogged().WithScopeProperty("OrderId", 42).AtLeast(1);
```

> **Anonymous-object scopes** (`logger.BeginScope(new { OrderId = 42 })`) are **not** recognized by `WithScopeProperty`: reading their fields requires reflection, which would compromise AOT-compatibility. Prefer dictionary or `LoggerMessage.DefineScope` form.

#### Subset match across multiple scopes: `WithScopeProperties` (v0.4.0+)

When a record is emitted under several nested scopes (e.g. an outer `RequestId` scope plus an inner `OrderId` scope), `WithScopeProperty` matches one key at a time and lives across the whole active-scope set. `WithScopeProperties` extends this to a *batch* match: pass a dictionary of required key/value pairs, and each pair must match in some scope (different pairs may match in different scopes: they don't have to share one scope).

```csharp
using (logger.BeginScope(new[] { new KeyValuePair<string, object?>("RequestId", "abc-123") }))
using (logger.BeginScope(new[] { new KeyValuePair<string, object?>("OrderId", 42) }))
{
    DoWork();
}

var required = new Dictionary<string, object?>(StringComparer.Ordinal)
{
    ["RequestId"] = "abc-123",
    ["OrderId"] = 42,
};
await Assert.That(collector).HasLogged().WithScopeProperties(required).AtLeast(1);
```

The dictionary is snapshotted on construction; mutating the input dictionary after the filter is created does not affect subsequent matches. Comparison is via `object.Equals` for values; keys are ordinal.

### Identity filters (category, event)

| Filter | Behavior |
|---|---|
| `WithCategory(string)` | Logger category equals string (ordinal) |
| `WithLoggerName(string)` | Alias for `WithCategory` |
| `ExcludingCategory(string)` | Inverse of `WithCategory` |
| `WithEventId(int)` | `EventId.Id` equals value |
| `WithEventIdIn(params int[] eventIds)` | `EventId.Id` is any of the listed values. At least one is required (an empty list throws `ArgumentException`); duplicates count once. The description reads `EventId in {1, 2}`, with braces, so it is not taken for a range |
| `WithEventIdInRange(int min, int max)` | `EventId.Id` is within the inclusive range |
| `WithEventName(string)` | `EventId.Name` equals string (ordinal) |

```csharp
await Assert.That(collector).HasLogged()
    .WithCategory("MyApp.Bootstrap")
    .WithEventName("Startup")
    .Once();

// One of several events
await Assert.That(collector).HasLogged().WithEventIdIn(1201, 1202).Exactly(2);
```

### Typed definition filters (`Matching`, `MatchingCall`) (v0.11.0+)

Assert that a specific `[LoggerMessage]` definition was emitted, by identity instead of by
matching rendered message text. Take the definitions from the generator
([Generated definitions](#generated-definitions-v0170)), or capture each one once (the capture lambda's argument
values are throwaway), store it in a `static readonly` field, and match it on any chain:

```csharp
private static readonly LogDefinition OrderShipped =
    LogDefinition.Capture(log => LogMessages.OrderShipped(log, 0, ""));

// identity: "the OrderShipped event fired", whatever the argument values
await Assert.That(collector).HasLogged().Matching(OrderShipped).Once();

// the workhorse composition: identity plus the placeholder values that matter
await Assert.That(collector).HasLogged()
    .Matching(OrderShipped).WithProperty("OrderId", 42).Once();

// exact call: every placeholder value and the exception must match
await Assert.That(collector).HasLogged()
    .MatchingCall(log => LogMessages.OrderShipped(log, 42, "NYC")).Once();
```

| Filter | Behavior |
|---|---|
| `Matching(LogDefinition)` | Record carries the definition's identity: equal `EventId.Id`, equal `EventId.Name`, equal message template |
| `MatchingAny(LogDefinition, ...)` *(v0.12.0+)* | Record carries the identity of **any** of the given definitions. For one logical event emitted by more than one definition (a verbose form that attaches the exception and a terse form that folds it into the message, chosen at run time by a flag) |
| `MatchingCall(Action<ILogger>)` | Identity plus every placeholder value (order-insensitive) plus the exception (both absent, or same runtime type and equal message) |

There is deliberately **no** "matching all definitions" counterpart: a record carries exactly one
identity, so requiring it to match two distinct definitions could never be satisfied. To narrow one
definition further, chain the level, property, and exception filters after `Matching(...)`.

#### Generated definitions (v0.17.0+)

Instead of capturing each definition by hand, let the package generate them. Name one type of each product assembly
once in the test project:

```csharp no-compile
[assembly: GenerateLogDefinitions(typeof(OrderService))]
```

For each type with `[LoggerMessage]` methods, the source generator adds an internal class to the test project, named
after the type with `LogDefinitions` appended and in the type's namespace, with one `LogDefinition` field per method.
The generator ships inside the LogAssertions package, so a project that references LogAssertions.TUnit has it:

```csharp
await Assert.That(collector).HasLogged().Matching(OrderServiceLogDefinitions.LogOrderShipped).Once();
await Assert.That(collector).HasNotLogged().Matching(OrderServiceLogDefinitions.LogOrderShipped);
```

**Make the log methods visible to the test project first.** The generator sees what the test project sees: `public` and
`protected` methods, and `internal` ones when the product names the test project in `[InternalsVisibleTo]`. A `private`
method is not in the reference assembly a test project compiles against, so it gets no definition; an assembly with no
visible `[LoggerMessage]` method at all gives warning `LOGA001`. Where a public method wraps the `[LoggerMessage]` method
(`LogOrderShipped` calls `LogOrderShippedCore`), the one with the attribute is the one to make `internal`. Move the log
methods of a generic type to a non-generic class (see
[Where your `[LoggerMessage]` definitions must live](#where-your-loggermessage-definitions-must-live)). The records of a
method that stays `private` match with `WithEventId(...)` or `WithEventName(...)`.

**Several test projects can share one set** *(v0.20.0+)*. When they reference a common test-utilities project, put the
attribute there too, and show its classes to the test projects:

```csharp no-compile
// in the test-utilities project
[assembly: GenerateLogDefinitions(typeof(OrderService))]
[assembly: InternalsVisibleTo("Shop.UnitTests")]
[assembly: InternalsVisibleTo("Shop.IntegrationTests")]
```

The helpers in that project can then use the definitions as well. Keep the attribute in each test project: its build
checks that the shared classes still match the product. The product names all three projects in its own
`[InternalsVisibleTo]`. The exact rules are in the list below.

- The class is in the namespace of its type: a test file with a using directive for the type needs no other one.
- It reads the attributes at compile time and writes each definition as literals: no capture call, no throwaway
  arguments, no reflection. A renamed method breaks the test at compile time, like a renamed capture call.
- A generated definition carries the identity the method's records carry, whichever of Microsoft's two logging
  generators compiled the product (the one in Microsoft.Extensions.Logging.Abstractions, or the one in
  Microsoft.Extensions.Telemetry, which replaces it where it is referenced). The event ID is the attribute's `EventId`,
  or the ID the logging generator derives when the attribute sets none, as each version derives it: a hash of the event
  name (Microsoft.Extensions.Logging.Abstractions 8.0 and later, Microsoft.Extensions.Telemetry 9.8 and later), -1
  (Abstractions before 8.0), 0 (Telemetry before 8.2), or a hash of the C# text for the name (Telemetry 8.2 to 9.7).
  The event name is the `EventName` as the record carries it (both generators paste it into their code as it is, so a
  backslash escape in it takes effect), or the method name when it is empty or whitespace. The template is the message
  as the record carries it: a method without a message has none (`null`), and with
  Microsoft.Extensions.Logging.Abstractions before 11.0 a backslash escape in the message takes effect too. The level
  is the attribute's; for a method that takes its level as a parameter, `Level` is `null`.
- The placeholder names are the ones the record carries, in its order, including the parameters the template does not
  use (for which Microsoft's generator reports SYSLIB1015 in the product); with Microsoft.Extensions.Telemetry a data-classified parameter is left out, as that generator logs it for
  redaction. A logger, level or exception parameter that the template names is a value too (an exception not with
  Microsoft.Extensions.Telemetry). Two limits, where the generated names show the parameter's own name: with
  Microsoft.Extensions.Telemetry, a parameter marked `[TagName]` or `[TagProvider]` is logged under other names, and
  those attributes are not compiled into the product, and one marked `[LogProperties]` is logged as the properties of
  its type, which the generator does not expand; with Microsoft.Extensions.Logging.Abstractions 8.0 and later, a
  parameter written with an `@` its name does not need (`@name`, unlike the keyword `@event`) can be logged under that
  `@` name, which a compiled assembly does not record. Matching is not affected; only `PlaceholderNames` and the
  contract line are, and a generated definition of a Microsoft.Extensions.Telemetry product is not checked for its
  `WithProperty` keys *(v0.18.0+)*.
- A test project that opts in its own assembly sees all of its own methods, `private` ones too.
- A nested type joins the names with `_` (`Outer_InnerLogDefinitions`); a generic type adds `_` and its number of type
  parameters (`Repository_1LogDefinitions`). Two methods of one type with the same name get no definition (warning
  `LOGA002`), neither do two types that would generate the same class (warning `LOGA003`), nor a type whose generated
  class name is taken, by a type the test project sees or by a namespace, or whose namespace (or an enclosing one) is
  the name of a type the test project sees, or a method named like the generated class (warning `LOGA004`). The warnings are reported at the
  `GenerateLogDefinitions` attribute, so a `#pragma warning disable` around it, `NoWarn`, or `.editorconfig` can
  silence them.
- Test projects that reference a shared test-utilities project can use the classes generated there *(v0.20.0+)*: when a
  referenced assembly opts in the same product assembly and names the test project in its `[InternalsVisibleTo]`, the
  test project uses those classes and generates only the ones that are not there. Info `LOGA006` at the attribute says
  which assembly they come from. A class there serves when it has the definitions that the test project would generate,
  no fewer and no more, so its `All` list is the same too. Another class of that name does not serve, and as the name is
  taken, the test project gets `LOGA004`. When the two projects see different methods, name both in the
  `[InternalsVisibleTo]` of the product; when the utilities were built against another build of the product, build them
  again. Keep the attribute in the test project, also when every class comes from the utilities: without it, no build of
  the test project checks that they still match the product. With it, each build checks the class of every type whose log
  methods the test project sees. A class whose type is gone from the product, or has no such method any more, is not
  checked: it stays in use until the utilities are built again.
- `LogContractRenderer.Render` takes generated definitions like captured ones.
- Each generated class has an `All` list *(v0.18.0+)*: every definition of the class, sorted by method name (ordinal),
  so `LogContractRenderer.Render(OrderServiceLogDefinitions.All)` is the [contract](#pin-the-log-contract) of the whole
  type and a new method joins it without a test change. The renderer sorts by event ID itself; for your own loop in that
  order, use `All.OrderBy(definition => definition.Id.Id)`. A method left out by `LOGA002` or `LOGA004` is not in it. A
  method named `All` takes that name for its own definition, so its class has no list (info `LOGA005`, reported only for a
  class the generator writes). It is an info, not a warning, so a build with warnings as errors does not break; silence it
  as the warnings: `#pragma warning disable LOGA005` around the attribute, `NoWarn`, or `.editorconfig`.

**Give each `[LoggerMessage]` method an explicit `EventId`.** Without one, Microsoft's generator derives the event ID
from the method name (or the `EventName`), so renaming the method changes the ID that dashboards and log queries see.
The generated definitions follow either way; an explicit ID keeps the event stable, and the test no longer depends on
how Microsoft computes the number, which is not a public API.

#### Where your `[LoggerMessage]` definitions must live

Typed capture calls the definition, so the definition must be **callable from the test project**:
`internal` (with `[InternalsVisibleTo]`) or `public`. Two rules follow, and the second one bites:

1. **Promote the `[LoggerMessage]` method itself, not just a wrapper.** Capture the generated
   definition; the record carries *its* identity.
2. **Do not host definitions you intend to assert on inside a generic type.** Roslynator's
   **RCS1158 - "Static member in generic type should use a type parameter"** ignores `private`
   members, so a `private static partial void LogXxxCore(...)` on a generic base compiles fine
   until you promote it to `internal` for typed capture, at which point the build breaks:

   ```csharp
   // MyProcessBase<TSettings, TClient>
   [LoggerMessage(Level = LogLevel.Warning, Message = "[{Name}] ping to {Uri} failed")]
   internal static partial void LogPingFailedCore(ILogger logger, string name, string uri); // RCS1158
   ```

   The fix is to move the definitions off the generic type into a **non-generic** static holder:

   ```csharp
   internal static partial class MyProcessLog     // non-generic
   {
       [LoggerMessage(Level = LogLevel.Warning, Message = "[{Name}] ping to {Uri} failed")]
       internal static partial void LogPingFailedCore(ILogger logger, string name, string uri);
   }
   ```

   Capture then reads far better too, since there is no generic to close at the call site:

   ```csharp no-compile
   // on a generic base: verbose and typo-prone
   LogDefinition.Capture(log => MyProcessBase<TOptions, TClient>.LogPingFailedCore(log, "n", "u"));

   // on a non-generic holder:
   LogDefinition.Capture(log => MyProcessLog.LogPingFailedCore(log, "n", "u"));
   ```

   (RCS1158 fires only where the whole Roslynator rule category is enabled, which is common in
   strict analyzer setups. The non-generic holder is the better shape regardless.)

#### Negative assertions gain the most

The benefit that is easy to miss: `HasNotLogged()` with a substring **silently passes** once the
wording drifts, which is exactly when you want it to fail. Keyed on identity it cannot:

```csharp
// rots silently: reword the template and this passes for the wrong reason
await Assert.That(collector).HasNotLogged().Containing("stale session", StringComparison.Ordinal);

// cannot rot: the definition either fired or it did not
await Assert.That(collector).HasNotLogged().Matching(StaleSessionDropped);
```

#### Typed definitions or a rendered snapshot?

They are complementary. Use **typed definitions** to assert that a specific event did (or did not)
occur, and to pin the handful of placeholder values that matter. Use `LogSnapshotRenderer` +
`MatchesSnapshot` when the *whole record sequence* is the contract and you want any change to
surface as a diff. Reach for the snapshot when you cannot enumerate what you care about; reach for
typed definitions when you can.

How it works: `LogDefinition.Capture` invokes the lambda once against a private probe
`FakeLogger` and records what it emitted. No reflection; the probe
collects every level, so `IsEnabled` gates inside generated code cannot suppress the capture. A
lambda that logs zero or multiple records fails fast with an explanatory `ArgumentException`.

What this buys:

- Wording edits to a template stop breaking tests: the test asserts intent (this event), not
  prose. Renaming the definition or changing its signature breaks the capture lambda at
  compile time (a positional capture call does not bind to a renamed or restructured method).
- Argument values and level are deliberately not part of identity. A definition taking
  `LogLevel` as a runtime parameter matches at every level; chain `AtLevel(...)` to narrow.
- Definitions behind wrapper methods work: the record carries the generated Core method's
  identity, so capture through the wrapper or the Core interchangeably. Prefer capturing the
  `[LoggerMessage]` method itself when it is accessible.
- Definitions hosted in generic classes capture fine (close the generic in the capture lambda,
  `log => MyHost<int>.Started(log, ...)`; identity is shared across closings), but a non-generic
  holder is the better shape: see [Where your definitions must live](#where-your-loggermessage-definitions-must-live).
- Plain `logger.LogInformation("template {X}", x)` calls capture too, keyed on the template
  with event ID zero. A call with a custom state object (not a key/value list) captures with no
  template and no properties *(v0.14.0+; it used to throw `InvalidCastException`)*.

Practical notes:

- A definition declared `private` in production code is not invocable from the test project, so
  `LogDefinition.Capture` cannot call it, and the generator cannot see it. Either match its records without the definition, by
  `WithEventId(int)` and `WithEventName(string)` on `HasLogged()` / `HasNotLogged()` (both are
  set by the `[LoggerMessage]` attribute and the method name), or promote it to `internal` and
  expose it via `[InternalsVisibleTo]` (production code never references this package: the
  capture executes the production logging method in the test process only). The
  `HasLoggedOnly` gate allows definitions, so a method you allow there must be `internal`.
- Identity matching is broader than a substring pinned to one specific value: on a collector
  shared across tests, correlate with `WithProperty(...)` or clear the collector between tests.
- Two definitions with the same method name and template (in different classes, both with
  generator-assigned event IDs) produce indistinguishable records; give one an explicit
  `EventId` when the distinction matters.
- `LogFilter.Matching(LogDefinition)` and `LogFilter.MatchingCall(LogCall)` expose the
  same matching as composable filter objects for `WithFilter(...)` and `LogFilter.All` /
  `Any` / `Not`. Capture the call for the exact-call filter with `LogCall.Capture(log => ...)`
  *(v0.17.0+; before, `LogDefinition.Capture`)*: a `LogCall` keeps the argument values and the
  exception, a `LogDefinition` only the identity.

### Escape hatch

| Filter | Behavior |
|---|---|
| `Where(Func<FakeLogRecord, bool> predicate)` | Arbitrary predicate over the full `FakeLogRecord` |

Use only when no other filter expresses the constraint cleanly: composing built-in filters is preferred for diagnostic clarity in failure messages.

### Combinator chain methods (`MatchingAny`, `MatchingAll`, `Not`, `WithFilter`)

The fluent chain is implicitly AND-combined. These four chain methods let you compose richer expressions inside the chain without dropping to `Where`:

| Method | Behavior |
|---|---|
| `MatchingAny(params ILogRecordFilter[])` | OR of the supplied filters as one composite filter on the chain. Empty array matches no record. |
| `MatchingAll(params ILogRecordFilter[])` | Explicit AND of the supplied filters. Empty array matches every record. |
| `Not(ILogRecordFilter)` | Negates the supplied filter. |
| `WithFilter(ILogRecordFilter)` | Adds a user-supplied or pre-built filter to the chain. |

```csharp
using System.Data.Common;

// "level == Warning AND (msg contains "a" OR msg contains "b")"
await Assert.That(collector).HasLogged()
    .AtLevel(LogLevel.Warning)
    .MatchingAny(
        LogFilter.Containing("a", StringComparison.Ordinal),
        LogFilter.Containing("b", StringComparison.Ordinal))
    .AtLeast(1);

// Reusable filter shared across many tests:
static readonly ILogRecordFilter CriticalDbError = LogFilter.All(
    LogFilter.AtLevel(LogLevel.Critical),
    LogFilter.WithException<DbException>());

await Assert.That(collector).HasLogged().WithFilter(CriticalDbError).AtLeast(1);
```

A filter may run more than once for the same record within one assertion or wait: `WillLog` checks each record as it arrives and again when it decides, and a canceled wait checks the collector's records again. Keep a custom filter free of side effects.

### Conditional configuration (`When`)

```csharp
// In a parameterized test, fold a boolean branch into the chain
// instead of duplicating the entire await:
await Assert.That(collector).HasLogged()
    .AtLevel(LogLevel.Warning)
    .When(expectRetry, b => b.Containing("retry", StringComparison.Ordinal))
    .AtLeast(1);
```

---

## Terminators (`HasLogged` only)

Terminators express the count expectation. Pick exactly one: chain it after all filters. `HasNotLogged` has no terminators (the expectation is fixed at zero matches). `WillLog` takes the counts of at least 1 ([see above](#waiting-for-background-work-willlog-v0140)).

| Terminator | Match count expectation |
|---|---|
| `Once()` | Exactly 1 |
| `Exactly(int count)` | Exactly N |
| `AtLeast(int count)` | At least N (inclusive) |
| `AtMost(int count)` | At most N (inclusive) |
| `Between(int min, int max)` | Inclusive range `[min, max]` |
| `Never()` | Exactly 0 (the same check as `HasNotLogged()`) |

```csharp
await Assert.That(collector).HasLogged().AtLevel(LogLevel.Warning).Between(1, 5);
await Assert.That(collector).HasLogged().WithEventId(42).Never();
```

**`Never()` vs `HasNotLogged()`: when to use which.** They check the same thing, including the capture-floor guard below; the only difference is reading order. **Prefer `HasNotLogged()`** when "this should not happen" is the primary intent of the test (the negative is the headline). **Use `.Never()`** when you've already started building a positive filter chain and only at the end realize you expect zero matches: saves rewriting the prefix. Don't agonize over the choice; either reads clearly to a future maintainer.

**Counts and the capture floor (v0.14.0+).** A count that admits zero (`Never()`, `AtMost(n)`, `Exactly(0)`, `Between(0, n)`) is an absence check. When every level the chain targets sits below the collector's capture floor, nothing at those levels was ever captured, so the check fails as vacuous instead of passing for the wrong reason, as `HasNotLogged()` does. A chain that needs a match names the floor in its failure for the same reason.

### Rate-limited records: `AtMostOncePer` (v0.14.0+)

A service that logs a recurring condition at most once per interval (a full queue once per minute) is checked from the records' timestamps, that is, the collector's [clock](#clocks-v0140) (a fake one when the capture is built with `LogCollectorBuilder.Create(timeProvider)`):

```csharp
await Assert.That(collector).HasLogged().Matching(QueueFull).AtMostOncePer(TimeSpan.FromMinutes(1));
```

Every gap between consecutive matching records, ordered by `FakeLogRecord.Timestamp`, must be at least the interval: two records exactly the interval apart pass, one tick less fails. The failure names the first pair that was too close, with both timestamps, the gap, and how many gaps were too short. `AtMostOncePer` constrains the spacing only: `HasLogged()` still needs at least one match, so combine it with a count that admits zero (`.AtMost(10).AtMostOncePer(...)`) when none is fine, or with any other count (`.AtLeast(2).AtMostOncePer(...)`), in either order.

### Value-returning terminators (`GetMatch` / `GetMatches`)

Two terminators on `HasLogged()` return the matched record(s) once the assertion passes, so a follow-up TUnit assertion can inspect them without a duplicate `collector.Filter(...)` call.

| Terminator | Returns | Required preceding terminator |
|---|---|---|
| `.GetMatch()` | `Task<FakeLogRecord>` | Any terminator that constrains the count to exactly one (typically `Once()` or `Exactly(1)`; `Between(1, 1)` also accepted) |
| `.GetMatches()` | `Task<IReadOnlyList<FakeLogRecord>>` | Any count terminator |

```csharp
// Get the single matched record and assert further on it:
FakeLogRecord match = await Assert.That(collector)
    .HasLogged()
    .AtLevel(LogLevel.Error)
    .WithException<TimeoutException>()
    .Once()
    .GetMatch();

await Assert.That(match.Exception!.Message).Contains("connection pool exhausted");

// Or get all matches (here: every retry) and assert on the collection:
IReadOnlyList<FakeLogRecord> retries = await Assert.That(collector)
    .HasLogged()
    .WithMessageTemplate("Retrying after {Delay}ms")
    .AtLeast(1)
    .GetMatches();

await Assert.That(retries).Count().IsEqualTo(3);
```

`.GetMatch()` throws `InvalidOperationException` upfront if the chain's count expectation doesn't constrain the match count to exactly one: fail-fast on a nonsensical "give me the single match" expectation against a chain that allows N matches.

The returned list from `.GetMatches()` is a defensive snapshot captured at evaluation time; it isn't bound to the live collector.

**A value from the record's scopes (v0.18.0+).** `record.GetScopeValue<T>(key)` returns the value under a key in the record's scopes, from the innermost scope that carries it, as the object the scope holds. It hands a value to an assertion on the value itself, such as a JSON payload logged in a scope: JsonAssertions.TUnit compares it as JSON, so the writer's escaping (`\u002B` for `+`) and the property order do not matter, and a failure names the first path that differs, which a `WithScopeProperty` predicate cannot say.

```csharp no-compile
FakeLogRecord record = await Assert.That(collector)
    .HasLogged()
    .Matching(OrderShipped)
    .WithScopeProperty("OrderJson")
    .Once()
    .GetMatch();

// IsEquivalentJsonTo comes from JsonAssertions.TUnit.
await Assert.That(record.GetScopeValue<string>("OrderJson")).IsEquivalentJsonTo(expectedJson);
```

It reads the scopes `WithScopeProperty` reads (each `IEnumerable<KeyValuePair<string, object?>>`, such as a `Dictionary<string, object?>` or a scope from a message template; a `Dictionary<string, string>` scope, which a failure shows as `Key=value`, is neither read by them nor matched by `WithScopeProperty`), but takes one value where that filter accepts any scope with the key: the innermost scope that carries the key gives it, and within one scope the first pair. A key that no readable pair scope carries throws `KeyNotFoundException`: when a scope of another shape (such as `Dictionary<string, string>`, one of the types the notes read, see [Scope filters](#scope-filters)) holds the key, the message names that scope type (`Dictionary<string, string>`; each, when there are more) and why it does not count *(v0.19.0+)*, otherwise it names the keys the pair scopes do carry, so a typo does not read as `null`; a value of another type throws `InvalidCastException`, naming both types as C# writes them (`int`, `long?`, `List<int>`, `(int, string)`, `Outer<int>.Inner`; before v0.19.0 `Int32`, `Int64?`, `List<Int32>`); and a scope that is not materialized is read up to 1,000,000 pairs, past which, with the key not found in it or in a scope inside it, the call throws `InvalidOperationException`.

Inside `Assert.Multiple()`, TUnit records a failed assertion instead of throwing it, so there is no match to return. `.GetMatch()` and `.GetMatches()` (also on `WillLog`) then throw `InvalidOperationException`, whose message names the failure; the scope still reports the original failure when it ends. A failed assertion on a value of the match is recorded the same way, but `GetScopeValue` itself is not an assertion: as the argument of `Assert.That`, it runs before the assertion does, so its exception (a missing key, a value of another type) leaves the scope at once, the assertions after it do not run, and when an assertion before it has already failed, the scope reports that failure in its place. Passed in a lambda, the lookup runs inside the assertion: TUnit records its exception as a failure (`but threw KeyNotFoundException`, with the exception itself as the inner exception) and goes on with the next assertion.

```csharp no-compile
using (Assert.Multiple())
{
    // Each lookup in a lambda: a missing key is recorded as a failure, and the next assertion still runs.
    await Assert.That(() => record.GetScopeValue<string>("Region")).IsEqualTo("NYC");
    await Assert.That(() => record.GetScopeValue<int>("OrderId")).IsEqualTo(42);
}
```

---

## Sequence assertions: `HasLoggedSequence`

For tests that need to verify a series of records appeared in order:

```csharp
await Assert.That(collector).HasLoggedSequence()
    .AtLevel(LogLevel.Information).Containing("Started",          StringComparison.Ordinal)
    .Then()
    .AtLevel(LogLevel.Warning)    .Containing("validation failed", StringComparison.Ordinal)
    .Then()
    .AtLevel(LogLevel.Information).Containing("Stopped",          StringComparison.Ordinal);
```

Semantics:

- The walk is **order-preserving but not contiguous**: records between matches are skipped.
- `Then()` commits the current step's filters and starts a new step.
- Each step's filters AND-combine, exactly like the single-match assertions.
- A step with no filters is a no-op: it neither matches nor consumes a record, so `.Then().Then()` acts as one separator.
- Failure diagnostics indicate which step failed and dump the full captured-records list (see [Failure diagnostics](#failure-diagnostics)).

### Concurrent steps: `ThenAnyOrder` (v0.4.0+)

`Then()` requires the next step's match to come *after* the previous step's match in the captured-records timeline. For workflows where several events must all occur in some window but the relative order between them isn't fixed (parallel work on a request, fan-out logging from multiple workers, completion notifications that race), use `ThenAnyOrder(...)` to commit a **concurrent group** of sub-steps. All sub-steps must match somewhere in the remaining records, but the order among them is unconstrained.

```csharp
await Assert.That(collector).HasLoggedSequence()
    .AtLevel(LogLevel.Information).Containing("Request received", StringComparison.Ordinal)
    .ThenAnyOrder(
        s => s.AtLevel(LogLevel.Information).Containing("Auth check passed", StringComparison.Ordinal),
        s => s.AtLevel(LogLevel.Information).Containing("Quota check passed", StringComparison.Ordinal),
        s => s.AtLevel(LogLevel.Information).Containing("Cache lookup completed", StringComparison.Ordinal))
    .Then()
    .AtLevel(LogLevel.Information).Containing("Response sent", StringComparison.Ordinal);
```

Semantics:

- Each sub-step is configured by a lambda that calls the same filter methods (`AtLevel`, `Containing`, `WithException<T>`, etc.) on the supplied assertion to build that sub-step's filter chain. An expression lambda as above binds to the `Func<HasLoggedSequenceAssertion, HasLoggedSequenceAssertion>` overload, so the awaitable assertion it returns is observed and analyzers that require that (Meziantou MA0134, VSTHRD110) stay quiet; a statement lambda binds to the `Action<HasLoggedSequenceAssertion>` overload. Mixing the two forms in one call binds the whole call to the `Action` overload, so write every sub-step as an expression lambda.
- All sub-steps must match in the remaining records before the group is satisfied. Records that match no sub-step are skipped.
- **Backtracking matcher:** sub-steps are matched against records via backtracking, so any order-independent valid assignment is found if one exists. Overlapping filters compose safely: a broad sub-step that matches many records will not starve a more specific sub-step that needs a particular record. Sub-step declaration order does not affect whether the group succeeds (it still affects the order filter descriptions appear in failure messages).
- **Sub-step configurators add filters only.** Calling `Then()` or recursive `ThenAnyOrder(...)` from within a sub-step configurator throws `InvalidOperationException`: outer-sequence structure must be expressed at the top level after `ThenAnyOrder(...)` returns.
- The chain re-enters strictly-ordered mode after `ThenAnyOrder(...)`: call `.Then()` to add a strictly-ordered next step, or end the chain.
- Failure diagnostics list every sub-step's filter description, so a missing match is easy to attribute.

> **Use `ThenAnyOrder` sparingly.** Most production logging IS strictly ordered (a single thread writes the records). Reach for `ThenAnyOrder` only when the workflow genuinely involves parallel work and the test would otherwise be brittle to reordering.

---

## Combining assertions with `.And` / `.Or`

Because the assertion types derive from TUnit's `Assertion<T>`, the standard TUnit chaining works. **`.And` is genuinely useful for log assertions**: chain a positive and a negative invariant in one expression:

```csharp
await Assert.That(collector)
    .HasLogged().AtLevel(LogLevel.Information).AtLeast(1)
    .And.HasNotLogged().AtLevel(LogLevel.Error);
```

For three-or-more conditions, prefer the dedicated [`AssertAllAsync`](#batch-assertions-assertallasync-and-assertmultiple-interop) batch terminator: it aggregates failures into a single message rather than failing fast on the first.

**`.Or` is rarely useful for log assertions.** "Either no errors were logged OR a specific recovery was logged" is a contrived shape; in practice tests want both, not either. The mechanism is available via TUnit if you need it, but the cookbook below shows no examples because the use case is genuinely uncommon. If you find yourself reaching for `.Or`, consider whether `MatchingAny(...)` (an OR of *filters*, not whole assertions) expresses the intent more clearly.

---

## Batch assertions: `AssertAllAsync` and `Assert.Multiple` interop

Two ways to run several invariants in one pass and see every violation, not just the first.

**`AssertAllAsync`: the log-specific batch terminator.** Aggregates failures from log-shape assertions against the same collector:

```csharp
using LogAssertions.TUnit;

await Assert.That(collector).AssertAllAsync(
    c => c.HasLogged().AtLevel(LogLevel.Information).AtLeast(1),
    c => c.HasNotLogged().AtLevel(LogLevel.Error),
    c => c.HasLoggedSequence()
        .Containing("Started", StringComparison.Ordinal)
        .Then().Containing("Stopped", StringComparison.Ordinal));
```

If two of three fail, the thrown exception's message lists both: not just the first. When exactly one fails, its own exception is rethrown as is.

The original overload (0.2.0) accepts the more verbose `async c => await c.HasLogged()...` form for cases where the lambda needs to mix in non-assertion async work between checks; the form shown above uses the overload added in 0.2.1. Pick whichever is clearer for the case at hand; both have identical failure-aggregation semantics.

**`Assert.Multiple`: TUnit's general-purpose batch.** Works cleanly with our chains too. Useful when a test mixes log assertions with non-log assertions (e.g. assert on the return value of the system-under-test AND on what it logged):

```csharp
using (Assert.Multiple())
{
    await Assert.That(result.Status).IsEqualTo(OperationStatus.Succeeded);
    await Assert.That(collector).HasLogged().AtLevel(LogLevel.Information).AtLeast(1);
    await Assert.That(collector).HasNotLogged().AtLevelOrAbove(LogLevel.Error);
}
```

All three failures (if all three are wrong) appear in the aggregated exception. **When to prefer which:** `AssertAllAsync` reads more naturally when every check is against the same collector (no `Assert.That(collector)` repeated); `Assert.Multiple` shines when mixing log and non-log assertions, or when the lambda form of `AssertAllAsync` would force a separate-statement layout anyway.

---

## TUnit-native conveniences (`Because`, parallelism, Should)

Because LogAssertions.TUnit's chains derive from TUnit's `Assertion<T>`, several TUnit core features just work without any LogAssertions-specific wiring. The patterns most worth knowing:

**`.Because("reason")`: annotate why the assertion matters.** Chains cleanly on any of our terminators and surfaces the justification in the failure message. Useful when the failure-message snapshot alone doesn't make the *intent* of the assertion obvious to whoever's reading the CI log:

```csharp
await Assert.That(collector)
    .HasNotLogged()
    .AtLevelOrAbove(LogLevel.Error)
    .Because("happy-path workflow must not log errors");
```

A failure renders both the captured-records snapshot AND the reason, so the next person to triage sees *what* happened and *why* it shouldn't have.

**`[NotInParallel]` and the `FakeLogCollector` lifetime model.** `FakeLogCollector` is **instance-scoped**: each test gets its own via `LogCollectorBuilder.Create()`: so tests using LogAssertions.TUnit DO NOT need `[NotInParallel]` for the collector itself. They run safely in parallel.

`[NotInParallel]` becomes necessary only when the test interacts with **global** logging state (e.g. NLog's `LogManager.Configuration`, Serilog's static `Log.Logger`, or any singleton logging configuration). In that case, give every test that touches the same global a single shared `[NotInParallel("global-logging-config")]` key: different keys do NOT serialize against each other, which is a subtle source of latent races.

**`Should()` style: currently deferred.** Upstream TUnit ships a separate `TUnit.Assertions.Should` package that adds `value.Should().BeEqualTo(...)` style on top of `TUnit.Assertions`. Hands-on verification against the LogAssertions.TUnit chain is pending the upstream package reaching stable; the rest of the chain works today via the canonical `Assert.That(collector).HasLogged(...)` form.

---

## Non-asserting inspection

Sometimes a test wants to inspect what was logged without asserting: for further calculations, debugging output, or cross-checking. The core package adds three extensions on `FakeLogCollector`; the TUnit adapter package adds two more bound to TUnit's per-test output writer.

| Method | Package | Returns |
|---|---|---|
| `Filter(params ILogRecordFilter[] filters)` | `LogAssertions` | The matching records as a defensive `IReadOnlyList<FakeLogRecord>` |
| `CountMatching(params ILogRecordFilter[] filters)` | `LogAssertions` | Just the match count (no list materialization) |
| `DumpTo(TextWriter writer)` | `LogAssertions` | Writes every captured record in the failure-message format (Default verbosity) |
| `DumpTo(TextWriter writer, DumpVerbosity verbosity)` *(v0.4.0+)* | `LogAssertions` | Verbosity-controlled dump. See [Dump verbosity](#dump-verbosity-v040). |
| `DumpToTestOutput()` | `LogAssertions.TUnit` | Same as `DumpTo`, targeting `TestContext.Current.Output.StandardOutput` |
| `DumpToTestOutput(DumpVerbosity verbosity)` *(v0.4.0+)* | `LogAssertions.TUnit` | Verbosity-controlled variant. |
| `DumpToTestOutputOnFailure()`, `DumpToTestOutputOnFailure(DumpVerbosity verbosity)` *(v0.14.0+)* | `LogAssertions.TUnit` | Writes the records captured since the call to the test's output, with timestamps, only when the test does not pass. Needs the [lifetime attribute](#setup-the-test-lifetime-attribute-v0140). See [the cookbook](#write-the-logs-of-a-test-that-did-not-pass). |

```csharp
using LogAssertions.TUnit;
using System.Data.Common;

// Inspect without asserting
var warnings = collector.Filter(LogFilter.AtLevel(LogLevel.Warning));
int errors = collector.CountMatching(
    LogFilter.AtLevelOrAbove(LogLevel.Error),
    LogFilter.WithException<DbException>());

// Print the entire snapshot to test output during development: TUnit-aware shorthand
// for the DumpTo(TextWriter) pattern. Records appear inline in the test report.
collector.DumpToTestOutput();

// Verbosity-controlled variants (v0.4.0+)
collector.DumpToTestOutput(DumpVerbosity.Compact);  // headlines only
collector.DumpToTestOutput(DumpVerbosity.Verbose);  // includes full exception ToString()
```

`DumpToTestOutput()` throws `InvalidOperationException` if called outside a TUnit test context (no `TestContext.Current`). For non-TUnit contexts or when you need the rendered text as a string, use the framework-agnostic `DumpTo(TextWriter)` overload from the core `LogAssertions` package.

### Dump verbosity (v0.4.0+)

The `DumpVerbosity` enum controls how much detail each record renders:

| Verbosity | Per-record output |
|---|---|
| `DumpVerbosity.Compact` | One line per record: `[lvl] category: message`. No properties, scopes, or exception details. Use when the captured-records list is only needed as an at-a-glance sanity check. |
| `DumpVerbosity.CompactWithException` | The `Compact` headline, plus one indented line (`exception: Type: message`) for a record that carries an exception. No properties and no scopes, so a dump stays about one line per record. Use when the records are a timeline and the failures in it matter. |
| `DumpVerbosity.Default` | The standard rendering used by failure messages: headline plus indented summary lines for structured state, scopes, and a one-line exception summary. The no-arg overloads of `DumpTo` / `DumpToTestOutput` use this. |
| `DumpVerbosity.Verbose` | Default rendering plus the full exception `ToString()` (stack trace + inner-exception chain). Use when an exception's stack is the diagnostic signal. |

```csharp
using LogAssertions.TUnit;

// Compact during early development: see what was logged at all
collector.DumpToTestOutput(DumpVerbosity.Compact);

// Headlines, plus one line for each exception
collector.DumpToTestOutput(DumpVerbosity.CompactWithException);

// Default: mirrors the failure-message format
collector.DumpToTestOutput();

// Verbose: full stack trace per logged exception
collector.DumpToTestOutput(DumpVerbosity.Verbose);
```

The exact text produced by each level is documented as **not stable** (consistent with the rest of the rendering surface); pin broad markers like `"[warn]"` rather than exact whitespace or punctuation.

---

## Failure diagnostics

On a failed count assertion (`HasLogged()`, `HasNotLogged()`, `WillLog()`) the `AssertionException` message includes:

1. The expectation (terminator + filter summary)
2. The actual match count
3. A snapshot of the captured records, with **4-character level abbreviation** (matching the `Microsoft.Extensions.Logging` console formatter), category, message, structured properties, active scopes, and exception details. Each record's text stays on its own line: a line break inside a message, category, property, scope, or exception message is written as a space. A scope is written as `ContainingAnywhere` reads it *(v0.18.0+)*: key/value pairs as `Key=value`, a materialized collection as `[a, b]` with at most 20 elements and then `... (N more)` (`... (more)` for a scope of pairs that is not materialized, read no further), a nested dictionary as `{Key=value}`, a tuple as `(a, b)`, values in their invariant-culture text, and any other enumerable by its own text, never enumerated. One text (a message, a property value, a scope value or text, an exception message) is written up to 2,000 characters, then `... (N more characters)` *(v0.18.0+)*; the search reads it all. Since v0.14.0 the snapshot shows the last 50 records, after one line `(N earlier record(s) not shown)` when there are more; a long run's collector can hold thousands, and the latest ones are the context of the failure. The explicit dumps (`DumpTo`, `DumpToTestOutput`, `DumpToTestOutputOnFailure`) write every record. When a `HasNotLogged()` match is older than those 50, the failure lists the matching records instead (`Matching records (N of M captured):`, capped the same way), so the offending record is always shown.

A count failure or an absence failure whose matching records are older than the last 50 lists the matching records themselves, capped the same way, after a line `Matching records (N of M captured):` *(count failures v0.18.0+)*, so a matching record is always visible. A sequence failure names the step that did not match instead of a count; a `HasLoggedOnly` failure lists the records that escaped the allowlist (capped the same way) and the allowlist; a capture-floor failure explains the floor instead of showing a snapshot.

Example failure output (the shape is real; the records are illustrative):

```
Expected exactly 1 log record(s) to have been logged matching: Level = Warning, Message contains "timeout" (Ordinal)
but 3 record(s) matched

Captured records (5 total):
  [info] MyApp.Worker: Started cycle 1
    props: cycle=1
    scope: RequestId=abc-123
  [warn] MyApp.Worker: timeout exceeded for cycle 1
    props: cycle=1, threshold=500
    scope: RequestId=abc-123
  [warn] MyApp.Worker: timeout exceeded for cycle 2
    props: cycle=2, threshold=500
    scope: RequestId=abc-123
  [warn] MyApp.Worker: timeout exceeded for cycle 3
    props: cycle=3, threshold=500
    scope: RequestId=abc-123
  [info] MyApp.Worker: Cycle batch finished
    scope: RequestId=abc-123
    exception: TimeoutException: Connection timed out

at Assert.That(collector).HasLogged().AtLevel(Warning).Containing("timeout", Ordinal).Once()
```

Level abbreviations: `trce`, `dbug`, `info`, `warn`, `fail`, `crit` (matching MEL's console formatter; `none` for `LogLevel.None`).

This eliminates the historical pattern of adding temporary `Console.WriteLine` calls to debug failing log assertions: every dimension you can filter on is also rendered in the failure message. A chain with `ContainingAnywhere` adds, under each listed record that holds the substring, a line that says where *(v0.18.0+)*: `found "hunter2" in: property Password, exception FormatException (inner, depth 1)`. A chain with `WithScopeProperty` adds, under each listed record that carries the key in a scope shape the filter does not read, a line that names that shape *(v0.19.0+)*: `scope key "Tenant" is carried in Dictionary<string, string>, which WithScopeProperty does not read; it may also be carried as a pair. Use Dictionary<string, object?> (or a list of KeyValuePair<string, object?> pairs) for the scope.`; for a sequence, the keys of the step that did not match.

---

## Analyzers

*(v0.20.0+)* The package has two analyzer rules for test code, the first one with a code fix. They are information: the IDE
shows them as suggestions, with a light bulb for the fix, they do not appear in build output, and they do not fail a build
that treats warnings as errors. Raise them in `.editorconfig` to enforce them (see
[Configuring the rules](#configuring-the-rules)). The diagnostics of the generator, `LOGA001` to `LOGA006`, are under [Generated definitions](#generated-definitions-v0170).

| Rule | Severity | Reports | Code fix |
|---|---|---|---|
| [`LOGA007`](#loga007) | Info | `Containing("...")` in a check that needs a match, when one or two `[LoggerMessage]` methods fit the check | `Matching(definition)`, or `MatchingAny(first, second)` |
| [`LOGA008`](#loga008) | Info | The same check when three or more methods fit it | None: only you know which one the test means |

### LOGA007

**A text check that a log definition covers** (Info). Reports `Containing`, `ContainingAll` or `ContainingAny` in a check
that needs a matching record, when the text is in the message template of a `[LoggerMessage]` method the test project
sees, and one or two methods fit the whole check:

```csharp
// Reported: "shipped to" is in the template "Order {OrderId} shipped to {City}" of OrderService.LogOrderShipped.
await Assert.That(collector).HasLogged().Containing("shipped to", StringComparison.Ordinal).Once();
```

The fix matches the [generated definition](#generated-definitions-v0170) of the method, and adds the using directive for
it where the file needs one:

```csharp
await Assert.That(collector).HasLogged().Matching(OrderServiceLogDefinitions.LogOrderShipped).Once();
```

The text check fails when the line is reworded, although the code still logs it, and it passes on any other line with the
text. The definition takes the records of that method, whatever they say.

What the rule reports:

- **A check that needs a match**: `HasLogged()` and its shorthands, `WillLog(...)`, and each step of
  `HasLoggedSequence()`, the steps in `ThenAnyOrder(...)` included. A count, when there is one, has a constant minimum
  above 0.
- **A text in one piece of the template**, between two placeholders: `"shipped to"`, not `"Order 42 shipped"`, which
  spans `{OrderId}`. The text is a constant, compared by `Ordinal` or `OrdinalIgnoreCase`. For `ContainingAll`, one
  method has every text; for `ContainingAny`, every text is in the template of a method that the rest of the check leaves,
  and the fix names those methods.
- **A check that one or two methods fit.** The other filters of the check count too. Each of these leaves out the methods
  that cannot log such a record:
  - another text of the check, also one of a `ContainingAll`, when a method that the filters below leave has it in its
    template. A text that none of them has is a value, such as `"NYC"`, and leaves out nothing. Nor does a code name, or a
    text without a letter or digit;
  - `WithProperty("OrderId", ...)`: the methods that log no value of that name. It leaves out nothing when a record without the
    key can pass, as with a value that can be `null` (any `string` that is not a constant, where nullable annotations are off)
    or a predicate on the text of the value, nor for a product that the logging generator of `Microsoft.Extensions.Telemetry`
    compiled, whose records can have more keys than the method shows;
  - `WithException(...)`, `WithExceptionMessage(...)` and the two for an inner exception: the methods without an exception
    parameter. The type of the exception is not compared;
  - a constant level filter, such as `AtLevel(LogLevel.Error)`: the methods that log at another level;
  - `NotContaining("...")` by `Ordinal` or `OrdinalIgnoreCase`: the methods whose template has that text.

  When two methods are left, the fix names both. Look at it: a test that means one of them is better with `Matching` and
  that one.
- **Methods of the assemblies the project opts in** with `GenerateLogDefinitions`, of the referenced ones that name it in
  `[InternalsVisibleTo]`, and of the ones whose generated classes a referenced test-utilities assembly shares. For an
  assembly without definitions the message asks for the attribute, and the fix is there once the definitions are. The
  fix can use a shared class without the attribute, but then no build of this project checks that the class still matches
  the product: add the attribute here too ([details](#generated-definitions-v0170)).

A check gets one report, on the text that the fewest methods fit. The fix also removes the other text checks of the same
check when every record of the definition passes them. It is not offered when it would remove a comment or a directive:
one between the parentheses, or in a text check that goes.

Left alone:

- a check that can pass without a match: `HasNotLogged()`, `Never()`, `AtMost(n)`, a count with a minimum of 0 or one that
  is not a constant. There the text also keeps out a line from another source, which a definition does not;
- a text check that compares by culture, also a `NotContaining`: its result depends on the culture of the test run;
- one code name, such as `"GetOrderStatus"`: a line often has it from a value (`{Operation} failed`), so the method that
  spells it out is another one; and a text without a letter or digit;
- a check with texts from different templates when no template has them all: one of them is in a value, and the check does
  not say which. The same for a `ContainingAny` with one text that a method left by the rest of the check has, and one that
  none of them has: `ContainingAny(StringComparison.Ordinal, "completed", "timed out")` also takes a line of another source;
- a check that matches by identity already (`Matching(definition)`, `MatchingCall`, `WithEventId`, `WithEventName`,
  `WithMessageTemplate`, `WithProperty("{OriginalFormat}", ...)`), or that has a filter the rule does not read
  (`MatchingAny`, `MatchingAll`, `Not`, `Where`, `WithMessage`, `WithFilter`, `When`);
- a check with a `WithProperty` that a record without the key can pass, such as `WithProperty("Batch", (string?)null)`, when
  no method that fits has the key, or the key is not a constant. Next to a definition without the key that check fails,
  because it tests nothing ([details](#structured-state-property-filters));
- a chain that is stored in a variable, passed on, returned by a method or a lambda, or continued with an extension member
  of the test: the rest of it is not in view. The lambdas of `AssertAllAsync` and `ThenAnyOrder` are read, one of
  `ThenAnyOrder` when it is a single chain;
- a text with a brace (`"{ready}"`) of a template without a placeholder: a method without parameters logs the doubled
  braces of its template (`{{ready}}`);
- a method that gets no definition (`LOGA002`, `LOGA003`, `LOGA004`).

The rule reads the templates, not the records of a test run, so a test can fail after the fix, for one of two reasons:

- No record matches the definition: the line has the text from a value after all, and another method logged it. Undo the
  fix, and check the value with `WithProperty`, or keep the text check.
- `WithProperty key "..." is carried by none of the ... record(s)`: a chain that matches a definition also checks its
  property keys ([details](#structured-state-property-filters)), and no record of the definition has this one. The message
  lists the keys they do have, so a different spelling shows. When the fix named two methods and you kept one, the other can
  be the one with the key. Otherwise another method logged the record, as above.

A test of the wording itself needs the text too: add the definition in front of it,
`.Matching(definition).Containing("...", StringComparison.Ordinal)`, and the rule leaves it alone.

### LOGA008

**A text check that several log methods fit** (Info). The same check as [`LOGA007`](#loga007), when three or more methods
fit all of it. The message says how many, and names three:

```csharp
// Reported: "completed" is in the template of four methods. Which line does the test wait for?
await Assert.That(collector).HasLogged().Containing("completed", StringComparison.Ordinal);
```

Any of those lines makes the test pass, also when the one it is about is missing. Name the definition the test means:

```csharp
await Assert.That(collector).HasLogged().Matching(OrderServiceLogDefinitions.LogExportCompleted);
```

`MatchingAny(first, second, third)` says that each of them is fine. There is no code fix, because only you know which one
the test means. A filter that the check can use anyway, such as `WithProperty("ExportId", 7)`, can bring it down to one or
two methods, and then `LOGA007` offers the fix.

What `LOGA007` leaves alone, this rule does too. It is also silent when fewer than three of the methods get a definition, and
when another filter of the check can say which line it is:

- one that the rule does not read: a regular expression (`Matching(regex)`), `ContainingAnywhere`, a category or a logger
  name, a scope, the type or the message of an exception (`WithException<TimeoutException>()`), or a predicate on the text
  of a value (`WithProperty("Operation", value => value is "Export")`);
- one with a text, a level or a key that is not a constant;
- a `WithProperty` for a value that is or can be `null`, which a line without the key passes, or for a value that the methods
  log as different types, such as an `int` and a `string`;
- a code name or a text without a letter or digit that some of the methods have, such as
  `Containing("GetOrderStatus", StringComparison.Ordinal)`, or a text that is compared by culture;
- `WithProperty` for a value on the records of a product that the logging generator of `Microsoft.Extensions.Telemetry`
  compiled, unless the message of every method names a value like that (`{Operation}`), of the same type. A value that a
  message does not name can have another key there (`[TagName]`).

### Configuring the rules

The severities go in an `.editorconfig`, as for any analyzer. A section path with a folder in it is relative to the folder
of the `.editorconfig` file, so this one belongs in the `.editorconfig` at the repository root:

```ini
# The root .editorconfig. Every test project: log lines are matched by definition.
[tests/**.cs]
dotnet_diagnostic.LOGA007.severity = warning
dotnet_diagnostic.LOGA008.severity = warning
```

In an `.editorconfig` in a test project's own folder, `[*.cs]` covers that project; `none` turns a rule off. A
`dotnet_analyzer_diagnostic.severity = warning` line makes every analyzer rule that is enabled by default and has no more
specific severity entry a warning, these two included, so `TreatWarningsAsErrors` then fails on them unless an entry such
as `dotnet_diagnostic.LOGA007.severity = suggestion` sets it back. A single intended text check takes a
`#pragma warning disable LOGA007` around it, with a comment that says why.

---

## Cookbook: common patterns

### Assert no errors were logged

```csharp
await Assert.That(collector).HasNotLogged().AtLevelOrAbove(LogLevel.Error);
```

### Assert a secret was never logged

`Containing` searches the formatted message, which leaves out a property the template does not use, a scope value, and the message of an inner exception. `ContainingAnywhere` (v0.18.0+) searches all of them ([details](#message-filters)):

```csharp
await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal);
```

### Wait for a log produced by background work

Background- or pump-driven logs (a `BackgroundService`, a timer, a fire-and-forget handler) can land after the call that triggered them returns, so a synchronous `HasLogged()` races the producer and flakes. Assert that the record **will** be logged (v0.14.0+):

```csharp
// Passes once a matching record is captured; already-logged records count.
await Assert.That(collector).WillLog(TimeSpan.FromSeconds(5), cancellationToken)
    .Containing("dead-lettered", StringComparison.OrdinalIgnoreCase)
    .Once();
```

`WillLog` takes the same filters as `HasLogged()` and fails with the same diagnostics when the wait ends ([details](#waiting-for-background-work-willlog-v0140)). It replaces polling the collector with TUnit's `Eventually`, and the `TimeSpan` bound of such a poll carries over: `Assert.That(() => collector).Eventually(c => c.HasLogged()...Once(), TimeSpan.FromSeconds(5), cancellationToken)` becomes `Assert.That(collector).WillLog(TimeSpan.FromSeconds(5), cancellationToken)...Once()`.

When the code needs the record rather than an assertion (to hand it to the next step, or as the condition of a fake-clock helper), wait for it with the core extension (v0.13.0+):

```csharp
var record = await collector.WaitForLogAsync(
    LogFilter.Containing("dead-lettered", StringComparison.OrdinalIgnoreCase),
    cancellationToken);
```

`WaitForLogAsync` takes any `ILogRecordFilter` (compose them with `LogFilter.All` / `Any` / `Not`) or a `Func<FakeLogRecord, bool>`, and `WaitForLogsAsync(filter, count, cancellationToken)` waits for several. Both waits are built on `FakeLogCollector.GetLogsAsync`, so they wake on each new record: no polling interval, no real-time delay, and no cost when the record is already there. Here the token is the only bound and is required; pass the test's token, or a linked source with a timeout. On cancellation the collector decides *(v0.14.1+)*: if it holds enough matching records (also ones captured just before the cancellation, or before the call with a token that was already canceled), the wait returns them; otherwise the `OperationCanceledException` says how many records the collector holds and how many of them match, and lists the collected records *(v0.18.0+)*: the last 50, after a line that counts the earlier ones, as a failed assertion does.

A wait proves that a record arrived; it cannot prove that one did not. For "has not logged", let the work finish first (await its completion, or wait for the log that marks the end of the step) and then assert `HasNotLogged()`.

### Assert a specific call site was hit

Anchored on the message template, not the substituted value:

```csharp
await Assert.That(collector).HasLogged()
    .WithMessageTemplate("Order {OrderId} processed").AtLeast(1);
```

### Assert a structured property is in a numeric range

```csharp
using System.Globalization;

await Assert.That(collector).HasLogged()
    .WithProperty("DurationMs", v =>
        int.TryParse(v, CultureInfo.InvariantCulture, out var ms) && ms < 1000)
    .AtLeast(1);
```

### Assert all logs in a request scope were warnings or below

```csharp
await Assert.That(collector).HasNotLogged()
    .WithScopeProperty("RequestId", "req-42")
    .AtLevelOrAbove(LogLevel.Error);
```

### Assert a specific exception flowed through a logger

```csharp
await Assert.That(collector).HasLogged()
    .AtLevel(LogLevel.Error)
    .WithException<DbUpdateConcurrencyException>()
    .Once();
```

### Assert a startup -> work -> shutdown sequence

```csharp
await Assert.That(collector).HasLoggedSequence()
    .WithEventName("Startup")
    .Then().AtLevel(LogLevel.Information).Containing("processed", StringComparison.Ordinal)
    .Then().WithEventName("Shutdown");
```

### Assert exactly N retries fired

```csharp
await Assert.That(collector).HasLogged()
    .AtLevel(LogLevel.Warning)
    .WithMessageTemplate("Retrying after {Delay}ms")
    .Exactly(3);
```

### Set up the collector in one line

```csharp
await using var logs = LogCollectorBuilder.Create();
new MyService(logs.CreateLogger("MyService")).DoWork();
await Assert.That(logs.Collector).HasLoggedOnce().Containing("done", StringComparison.Ordinal);
```

`Create(minimumLevel)` sets a capture floor. An absence check (`HasNotLogged()`, or a `HasLogged()` count that admits zero) whose level filters target only levels below that floor is rejected as vacuous (it would otherwise pass for the wrong reason, since nothing at that level was ever captured): the failure says so and names the floor. Assert at a captured level, or lower the floor.

### Mirror logs into the test report (`CreateTeed`)

`LogCollectorBuilder.Create()` captures into the collector but writes nothing to the test's output, so a passing unit test shows an empty log panel in the TUnit HTML report. `TestOutputLogCollectorBuilder.CreateTeed()` (in `LogAssertions.TUnit`) adds a tee that mirrors each record to the test's output as it is logged, while still capturing for assertions:

```csharp
using LogAssertions.TUnit;

await using var logs = TestOutputLogCollectorBuilder.CreateTeed();
new MyService(logs.CreateLogger("MyService")).DoWork();
await Assert.That(logs.Collector).HasLoggedOnce().Containing("done", StringComparison.Ordinal);
// The "done" line also appears inline in this test's report output.
```

The tee picks the test for each record when it is logged:

1. the test current at the log call (its own flow, including the thread-pool work it starts);
2. otherwise the test that was current when the tee was built (its *owner*), while that test runs, so a record logged on a thread with no test context still reaches the report;
3. otherwise no test: the record is not teed, and when the factory is disposed the tee writes one line, to the test current at that moment (if any), saying how many records it skipped, per level, and naming the first one *(v0.16.0+)*: `3 log record(s) were not teed to a test report (1 Information, 2 Debug; the first: [Information] Shop.Orders): ...`.

With the [lifetime attribute](#setup-the-test-lifetime-attribute-v0140) (v0.14.0+) a test counts as running until its `[After(Test)]` hooks have finished, and a record logged on the flow of a test that has ended is not teed (it does not fall back to the owner). The check and the write are one step, so a record whose test ends while it is being formatted is skipped and counted too *(v0.14.1+)*. Without the attribute, rule 2 ends when the owner has a result, and rule 1 has no end check. Keep the plain `Create()` for log-heavy soak tests where writing every record to the per-test output is undesirable.

The tee writes a record before the collector stores it *(v0.15.1+)*, so a record that a test has found in the collector, for example with `WaitForLogAsync`, is already in its report, also when another flow logged it and the test ends right after finding it.

TUnit disposes the test class after the test has ended, so a record logged in the test class's `DisposeAsync` is not teed (it is counted); log through `await using` in the test, or in an `[After(Test)]` hook. A retried test keeps one output across its attempts, so work left running by an earlier attempt logs into the same test's output.

#### Where each record goes

The tee picks the test from the logging code's own context: it cannot know that a record "belongs to" test 2 unless test 2's context is there. With the attribute, for a logger or host shared across tests:

| Record logged | Goes to |
|---|---|
| on test 2's own flow (test 2 calls the service, or awaits a task it started; also requests it makes) | test 2 (already so since 0.10.1) |
| by a loop or `BackgroundService` started inside test 1 | test 1 while test 1 runs; after test 1 has ended it is not teed, and the "N log record(s) were not teed" line counts it. **Never test 2.** |
| on a thread with no test context (timer, suppressed flow) | the test that built the tee, while it runs; after that not teed, counted |
| by a host started outside any test (inside `ExecutionContext.SuppressFlow()`) | its own loop records: not teed, counted; records from requests a test makes: that test |

So start a host shared across tests outside any test, and every record a test causes lands in that test. TUnit (1.81) runs the `[Before(Assembly)]`, `[Before(Class)]` and other hooks, and the initialization of shared fixtures, on the flow of the first test that needs them, so a host built and started there counts as started inside that test (the second row). Build and start it inside `Task.Run` within `ExecutionContext.SuppressFlow()` instead, and await it after the block. Suppressing the flow does not clear the calling thread's own context (it still has the first test as current), but work queued while the flow is suppressed starts without it. Never `await` inside the block: it must end on the thread that opened it.

```csharp
Task<SharedHost> started;
using (ExecutionContext.SuppressFlow())
{
    started = Task.Run(async () =>
    {
        var built = BuildHost();                        // its tee has no owning test
        await built.StartAsync(cancellationToken);      // its loops carry no test context
        return built;
    });
}
host = await started;
```

Requests a test makes reach that test when they run on the test's flow, as with an in-memory test server.

#### Wiring into a builder you already own

When the capture must live inside a logging builder you already configure (a host's `ConfigureLogging`, or any `LoggerFactory.Create` callback) rather than a self-contained factory, use `AddTeedFakeLogging` / `AddFakeLogging` (in `LogAssertions.TUnit`):

These extensions (like `CreateTeed`) live in the `LogAssertions.TUnit` namespace, which the recommended [`GlobalUsings.cs`](#namespaces-and-a-globalusingscs-recommendation) does not include, so add `using LogAssertions.TUnit;` (or a matching `global using`) in files that call them.

```csharp
using LogAssertions.TUnit;

var collector = new FakeLogCollector();
using var factory = LoggerFactory.Create(b => b.AddTeedFakeLogging(collector, LogLevel.Trace));
```

`AddTeedFakeLogging` adds the built-in tee with the routing above, owned by the test current when it runs. To add another provider, chain it on the builder; for TUnit's own correlated console output, use `AddCorrelatedTUnit` from the `TUnit.Logging.Microsoft` package (referenced by your test project), which creates its provider itself:

```csharp
using LogAssertions.TUnit;

b.AddTeedFakeLogging(collector).AddProvider(myProvider);
```

```csharp no-compile
// AddCorrelatedTUnit comes from the TUnit.Logging.Microsoft package
b.AddFakeLogging(collector, LogLevel.Trace).AddCorrelatedTUnit(LogLevel.Trace);
```

`AddFakeLogging` is the capture-only variant (no tee). Both set the builder's minimum level and register the capture floor, so the vacuous-absence guard applies the same as with `CreateTeed`.

**Pass the level to them, not to `SetMinimumLevel`.** `AddFakeLogging` and `AddTeedFakeLogging` call `SetMinimumLevel` with their `minimumLevel` argument (`Trace` when omitted). A `SetMinimumLevel` before them is overridden, so `b.SetMinimumLevel(LogLevel.Debug).AddTeedFakeLogging(collector)` captures at `Trace`; pass the level to them instead: `b.AddTeedFakeLogging(collector, LogLevel.Debug)`. A `SetMinimumLevel` after them changes what the builder passes on, while the capture floor stays at their argument: a higher level leaves records out that the floor says were captured, so an absence check at those levels passes without the floor guard naming it, and a lower level captures records below the floor, which the guard then calls never captured.

### Write the logs of a test that did not pass

A soak test or a test against a real broker logs too much to tee every record, but when it fails, its logs are what you need. Arm a dump once, in the test or in a `[Before(Test)]` hook (v0.14.0+; needs the [lifetime attribute](#setup-the-test-lifetime-attribute-v0140)):

```csharp
using LogAssertions.TUnit;

private static LogCapture Logs = null!;   // shared by the class, built in [Before(Class)]

[Before(Test)]
public void ArmLogDump() => Logs.Collector.DumpToTestOutputOnFailure();
```

A capture shared by tests that run at the same time holds all their records, so the dump of one of them also holds the records the others logged since its call: mark such a class `[NotInParallel]`, or give each test its own capture.

When the test ends without passing (it failed, timed out, or was canceled; a skipped test does not count), the records captured since the call are written to the test's output, one timestamp (UTC) per record:

```
Captured records since the dump was armed (3 of 120 total, times in UTC):
  08:47:12.345 [warn] Broker: connection lost
  ...
End of dump: 3 of 120 records.
```

A test that passes writes nothing. The time on each line is the record's timestamp, from the collector's [clock](#clocks-v0140). The start point is the collector's latest record at the time of the call, not a clock reading, so it is right whatever clock the collector uses; when the collector is cleared after the call, every record is written. The dump writes every record, and its last line repeats the summary *(v0.14.1+)*: TUnit keeps only the last ~786,000 characters of a test's output once it grows past about a million, so the report of a very large dump loses its start (the heading and the first records) but still ends with the summary. A retried test arms again in each attempt, and the heading and the last line name the attempt (`Captured records of attempt 1 since ...`, `End of dump of attempt 1: ...`). Without the attribute the call throws, with a message that names the line to add; called before TUnit has started the test (in a `[Before(Class)]` hook, the test class's constructor, or a fixture's initialization), it throws with a message that says so *(v0.14.1+)*.

### Don't use `NullLogger` for code under coverage

A service guarded by `if (logger.IsEnabled(LogLevel.Debug)) { ... }` needs an **enabled** logger under test, or the guard only ever takes its false branch and that branch's coverage silently drops. `NullLogger` and a provider-less factory both report `IsEnabled == false`. Use a real (enabled) logger. If a particular test does not assert on logs and you only need the guard to evaluate true, an enabled non-capturing factory avoids the unbounded growth of a long-lived `FakeLogCollector` (v0.13.0+):

```csharp
// Enabled at every level; IsEnabled-guarded log statements run, nothing is retained.
using var loggerFactory = LogCollectorBuilder.CreateDiscarding();
var service = new MyService(loggerFactory.CreateLogger<MyService>());

// Or enabled from Information up, to exercise the guard's other branch too:
using var quieter = LogCollectorBuilder.CreateDiscarding(LogLevel.Information);
```

`BeginScope` on these loggers returns a shared scope whose disposal does nothing, as `NullLogger` does, so code that requires a scope instance behaves as it does under a production logger. In v0.13.0 it returned `null`, which made such code throw (fixed in v0.13.1).

To keep nothing but still see the logs in the report, `TestOutputLogCollectorBuilder.CreateTeedDiscarding(minimumLevel)` (v0.14.0+, in `LogAssertions.TUnit`) returns the same enabled factory with the [test-output tee](#mirror-logs-into-the-test-report-createteed): the right shape for a fixture or a long-lived host whose logs nobody asserts on.

```csharp
using LogAssertions.TUnit;

using var loggerFactory = TestOutputLogCollectorBuilder.CreateTeedDiscarding();
```

Leave a factory in a `static readonly` field of a test class undisposed when a tool runs the tests more than once in one
process, as a mutation runner can: after an `[After(Class)]` hook that disposes it, the field is not set again, and
`CreateLogger` throws `ObjectDisposedException` in every later run. A factory that keeps nothing has nothing to release.

The `FakeLogCollector` itself grows without bound as records accumulate. Scope it per test (the `Create()` / `CreateTeed()` helpers return a fresh one each call); never hold one in a `static readonly` field shared across a reused host.

### Reuse a filter across many tests

```csharp
using System.Data.Common;

// Define once in a test base class:
private static readonly ILogRecordFilter CriticalDbError = LogFilter.All(
    LogFilter.AtLevel(LogLevel.Critical),
    LogFilter.WithException<DbException>());

// Use in many tests:
await Assert.That(collector).HasNotLogged().WithFilter(CriticalDbError);
await Assert.That(otherCollector).HasLoggedExactly(1).WithFilter(CriticalDbError);
```

### Assert several invariants and report all failures together

```csharp
using LogAssertions.TUnit;

await Assert.That(collector).AssertAllAsync(
    c => c.HasLogged().AtLevel(LogLevel.Information).AtLeast(1),
    c => c.HasNotLogged().AtLevelOrAbove(LogLevel.Error),
    c => c.HasLoggedSequence()
        .WithEventName("Startup")
        .Then().WithEventName("Shutdown"));
```

### Assert "Warning OR Error in this scope, but not Critical"

```csharp
await Assert.That(collector).HasLogged()
    .WithScopeProperty("RequestId", "req-42")
    .AtAnyLevel(LogLevel.Warning, LogLevel.Error)
    .AtLeast(1);
```

### Inspect what was actually logged during test development

```csharp
// Run your code-under-test, then dump everything to the test output:
using var writer = new StringWriter();
collector.DumpTo(writer);
Console.WriteLine(writer);

// Or get a typed handle on the matching records for further checks:
var retries = collector.Filter(
    LogFilter.AtLevel(LogLevel.Warning),
    LogFilter.Containing("retry", StringComparison.Ordinal));
```

### Pin the full log sequence as a snapshot

The `HasLogged().Containing(...)` chain pins individual records. To pin the *entire emitted sequence*, so a regression that reorders, drops, or inserts records is caught even when the per-record predicates still pass, render the collector to deterministic text and snapshot it:

```csharp
using LogAssertions.Render;

var rendered = LogSnapshotRenderer.Render(collector);
```

```csharp no-compile
await Assert.That(rendered).MatchesSnapshot();
```

`LogSnapshotRenderer` lives in the framework-agnostic `LogAssertions` core; `MatchesSnapshot()` is from the sibling [`SnapshotAssertions.TUnit`](https://github.com/JohnVerheij/SnapshotAssertions.TUnit) package. The two-line composition is deliberate: the renderer never takes a hard dependency on a snapshot framework.

The rendered text is verbatim and deterministic: LF line endings (a baseline committed on one OS stays valid on every other), capture order preserved, no baked-in scrubbing. Volatile values (GUIDs, timestamps, durations in message bodies) are the snapshot layer's concern: compose `SnapshotAssertions.Scrubbers` at the `MatchesSnapshot()` call site.

A recommended scrubber set for log snapshots: `Scrubbers.Common` (GUIDs in both forms, ISO-8601 timestamps, Unix epoch milliseconds, `NNNms` durations), plus a `Scrubbers.Pattern(...)` per volatile value your own messages carry, such as a port or a host name:

```csharp no-compile
await Assert.That(LogSnapshotRenderer.Render(collector))
    .MatchesSnapshot()
    .WithScrubber(Scrubbers.Common)
    .WithScrubber(Scrubbers.Pattern(@"localhost:\d+", "localhost:<port>"));
```

**Migrating from a hand-rolled renderer:** if your tests already flatten `collector.GetSnapshot()` into a string (with scrubbing inlined in the loop), replace the loop with `LogSnapshotRenderer.Render(collector, options)` and move each inline replacement into a scrubber on the `MatchesSnapshot()` chain. The first run rewrites every baseline once, because the line format changes; review that diff for content, not layout, and accept it. Keeping the scrubbing out of the renderer is deliberate: the same rendered text can then be inspected unscrubbed when a snapshot fails.

`LogSnapshotOptions` controls the rendering: level abbreviation vs full name, leaf vs full category, scope inclusion, and exception detail:

```csharp
using LogAssertions.Render;

var options = LogSnapshotOptions.Default with
{
    LevelStyle = LogLevelStyle.Full,
    ExceptionStyle = ExceptionStyle.StackTracePlaceholder,
};
var rendered = LogSnapshotRenderer.Render(collector, options);
```

```csharp no-compile
await Assert.That(rendered).MatchesSnapshot();
```

### Pin the log contract

When dashboards, log parsers, or analysis scripts read a service's structured log, its contract is the set of event IDs, names, levels, message templates, and placeholder names. Renaming a placeholder breaks every reader without failing a test. `LogContractRenderer.Render(definitions)` (v0.14.0+, in `LogAssertions.Render`) writes one deterministic line per [definition](#typed-definition-filters-matching-matchingcall-v0110), generated or captured; composed with `MatchesSnapshot()`, the contract becomes a reviewed baseline, and a renamed placeholder or a reworded template shows as a diff:

```csharp
using LogAssertions.Render;

var contract = LogContractRenderer.Render([OrderProcessed, OrderShipped, PaymentFailed]);
```

```csharp no-compile
await Assert.That(contract).MatchesSnapshot();
```

```text
1201 OrderProcessed Information "Order {OrderId} processed in {DurationMs} ms" OrderId,DurationMs
1202 OrderShipped Information "Order {OrderId} shipped to {City}" OrderId,City
1300 PaymentFailed Warning "Payment for order {OrderId} failed" OrderId
```

With generated definitions, a class's `All` list *(v0.18.0+)* is the contract of the whole type, and a `[LoggerMessage]` method added later is in the baseline diff without a test change (a class with a method named `All` has no list, as `All` names that method's definition: info `LOGA005`):

```csharp
using LogAssertions.Render;

var contract = LogContractRenderer.Render(OrderServiceLogDefinitions.All);
```

Each line is the event ID, the event name (`?` when there is none), the level (`?` for a definition without one: a generated definition whose method takes the level as a parameter, or one created without a level), the template in quotes (`<no template>` when there is none, an empty template included), and the placeholder names in template order. Lines are ordered by event ID, then name, template, and level, and then by the line itself, whatever the input order (so definitions that differ only in a placeholder the template does not contain keep a fixed order), and end in LF; there is no header line. In the template, the event name, and the placeholder names, `\`, `"`, CR, LF, and tab are escaped so each definition stays on one line. The renderer reads only the definitions' `Id`, `Level`, `Template`, and `PlaceholderNames`: no reflection.

### Pin the records other tools read

The contract above pins a whole set of [definitions](#typed-definition-filters-matching-matchingcall-v0110), captured or generated, as one reviewed baseline, with no values. It needs the definitions as `LogDefinition` values, so it cannot see a `private` `[LoggerMessage]` method of a product assembly the test project references (in its own assembly a test project sees all of its methods). For one such record, pin its event name and its message template with the filters, in the test that makes the code log:

```csharp
await Assert.That(collector).HasLogged()
    .WithEventName("StaleSessionDropped")
    .WithMessageTemplate("Dropped stale session {SessionId} after {IdleSeconds} s")
    .Once();
```

If a reader of the log (a dashboard, a parser) depends on that record, renaming the event or rewording the template now fails this test, and the failure lists the captured records so the new name or template is easy to see. The two approaches pin the same facts; use the contract renderer for the definitions you can reach, as one baseline for all of them, and the filter pair for the records you cannot reach, one test each. A repeated pair is worth a small helper in your test project, for example `AssertContract(collector, "StaleSessionDropped", "...")`.

---

## Troubleshooting

Issues that surface during adoption and upgrades. If you hit something not listed here, please open an issue on the GitHub repo: the FAQ is built from real adoption signal, not from speculation.

### "`var (factory, collector) = LogCollectorBuilder.Create();` no longer compiles"

**Symptom:** `error CS1061: 'LogCapture' does not contain a definition for 'Deconstruct' and no accessible extension method 'Deconstruct' accepting a first argument of type 'LogCapture' could be found`. (In 0.14.x the error was `CS0619`, with a message that named the new form.)

**Cause:** since v0.14.0, `Create()` and `CreateTeed()` return a `LogCapture`, not a tuple.

**Fix:** `using var logs = LogCollectorBuilder.Create();` (`await using var` in async code), then `logs` is the factory and `logs.Collector` the collector. See [Upgrading to v0.14.0](#upgrading-to-v0140).

### "`DumpToTestOutputOnFailure()` throws `InvalidOperationException`"

**Cause:** the test project does not apply the lifetime attribute, so the package cannot see the test end; the call ran before TUnit started the test (in a `[Before(Class)]` hook, the test class's constructor, or while a fixture or data source was initialized: TUnit runs these with the test already current, before the attribute sees it start); the call ran after the test had ended (for example from a background loop); or it ran where no test is current (`TestContext.Current` was `null`). Each case has its own message. In 0.14.0 a call before the start said the attribute was missing; since 0.14.1 it says the call came before the start.

**Fix:** add `[assembly: LogAssertions.TUnit.LogAssertionsTestLifetime]` once to the test project (the exception message names the line), and call the method in the test or a `[Before(Test)]` hook. See [Setup](#setup-the-test-lifetime-attribute-v0140).

### "Shorthands like `HasLoggedOnce()` don't resolve in my test file"

**Symptom:** `error CS1061: 'IAssertionSource<FakeLogCollector>' does not contain a definition for 'HasLoggedOnce'`.

**Cause:** you're on LogAssertions.TUnit 0.2.0 or 0.2.1, where the shorthand entry points lived in the `LogAssertions.TUnit` namespace and required an explicit `using LogAssertions.TUnit;` to discover.

**Fix:** upgrade to **0.2.2 or later**. From 0.2.2 the shorthands live in `TUnit.Assertions.Extensions` and auto-import alongside `Assert.That()`: no extra `using` needed. The repo's external-consumer smoke-test project (added in 0.3.0) now guards against this regression at build time, so the bug class can't ship again.

### "`LogCollectorBuilder` not found" or "The name `LogFilter` does not exist in the current context"

**Symptom:** `error CS0103: The name 'LogCollectorBuilder' does not exist in the current context` (or the same for `LogFilter`, `ILogRecordFilter`, `FakeLogCollectorInspectionExtensions`).

**Cause:** these types live in the framework-agnostic `LogAssertions` namespace (the core package). Unlike the assertion entry points, they do NOT auto-import: they need an explicit `using LogAssertions;`.

**Fix:** add `using LogAssertions;` at the top of the file, or: if many test files use them: add `global using LogAssertions;` to a `GlobalUsings.cs` per the [Namespaces](#namespaces-and-a-globalusingscs-recommendation) section. The recommended GlobalUsings snippet there covers the core namespaces; add `LogAssertions.TUnit` (the tee builders, `DumpToTestOutput*`, `AssertAllAsync`) and `LogAssertions.Render` (the renderers) where you use them.

### "`IDE0005: Using directive is unnecessary` on `using LogAssertions;` in some test files"

**Symptom:** strict-analysis projects (TreatWarningsAsErrors=true, IDE0005 promoted to error) fail to build because some test files don't reach for `LogCollectorBuilder` / `LogFilter`, only for the assertion entry points (which auto-import).

**Cause:** the `using LogAssertions;` is required in test files that reach for `LogCollectorBuilder` / `LogFilter`, but redundant in files that only call `await Assert.That(collector).HasLogged()...`. IDE0005 flags the redundant uses per file.

**Fix:** move `using LogAssertions;` (and the other recommended imports) into a single `GlobalUsings.cs` per the [Namespaces](#namespaces-and-a-globalusingscs-recommendation) section. Globals are exempt from IDE0005's per-file unused-import check: one declaration covers every file in the project, no analyzer noise.

---

## Design notes

- **Built on `[AssertionExtension]`** ([thomhurst/TUnit#5785](https://github.com/thomhurst/TUnit/pull/5785)): the entry-point methods are emitted by TUnit's source generator; the shorthands are thin hand-written wrappers over them.
- **No cross-package coupling.** This package depends on `TUnit.Assertions`, `TUnit.Core`, and (through the core) `Microsoft.Extensions.Diagnostics.Testing`. Neither TUnit nor the Microsoft testing package depends on the other; this library is the bridge.
- **AOT-compatible / trimmable.** `IsAotCompatible=true`, `IsTrimmable=true`, `EnableTrimAnalyzer=true`. No reflection in the assertion path. Scope-property matching uses interface casts only, never reflection.
- **TFM: every .NET version in support.** Targets `net10.0` and `net11.0` today, and drops a version on its end-of-life date (never long historical tails). A test project may target a higher TFM than the production code it references. See `CONVENTIONS.md` for the schedule.
- **Explicit `StringComparison`.** Every string-matching API requires the caller to pass a `StringComparison` (or uses `Ordinal` internally where unambiguous). No silent culture defaults.
- **Source Link + deterministic builds.** Both packages ship with [`Microsoft.SourceLink.GitHub`](https://github.com/dotnet/sourcelink), a separate `.snupkg` symbol package, and embedded sources (`EmbedUntrackedSources`). When a debugger steps into the assertion code, the source is fetched directly from this GitHub repo at the exact commit the package was built from: useful when you're investigating why a filter didn't match the record you expected. Builds are deterministic by default (the SDK's `<Deterministic>true</Deterministic>`).

---

## Stability intent (pre-1.0)

Per [SemVer](https://semver.org/), the `0.x` series is initial development: anything *may* change in any minor version, and there is no formal contract yet. The intent below documents what we *try* to keep stable so consumers can plan. A `1.0` release will turn this from intent into contract.

**Intended-stable (we will not break these without a CHANGELOG-flagged reason and a clear migration path):**

- The five entry-point methods on `IAssertionSource<FakeLogCollector>`: `HasLogged()`, `HasNotLogged()`, `HasLoggedSequence()`, `HasLoggedOnly(floor)`, and `WillLog(timeout, cancellationToken)`.
- The top-level shorthand entry points (`HasLoggedOnce`, `HasLoggedExactly`, `HasLoggedNothing`, `HasLoggedWarningOrAbove`, etc.) and `AssertAllAsync`.
- The fluent chain methods on `HasLoggedAssertion`, `HasNotLoggedAssertion`, `HasLoggedSequenceAssertion`, `HasLoggedOnlyAssertion`, and `WillLogAssertion`: every named filter (`AtLevel`, `Containing`, `WithCategory`, `WithException`, `WithInnerException`, `WithInnerExceptionMessage`, `WithScopeProperty`, `WithScopeProperties`, etc.), every terminator (`Once`, `Exactly`, `Between`, `AtMostOncePer`, `GetMatch`, `GetMatches`, etc.), the sequence-step combinators (`Then`, `ThenAnyOrder`, `Step`), and the combinator methods (`WithFilter`, `MatchingAny`, `MatchingAll`, `Not`, `When`).
- The `ILogRecordFilter` interface, the `LogFilter` static factory's public methods, `LogDefinition`, and `LogCall`.
- `GenerateLogDefinitionsAttribute` and what the generator writes: one internal class per type, named `<Type>LogDefinitions` in the type's namespace, with one `LogDefinition` field per `[LoggerMessage]` method named after the method and the `All` list of them *(v0.18.0+)*, and its diagnostic IDs `LOGA001` to `LOGA006`.
- The IDs of the [analyzer rules](#analyzers) `LOGA007` and `LOGA008`. What a rule reports can change in a minor release.
- `LogCapture` and the factories: `LogCollectorBuilder.Create` (with and without a `TimeProvider`) / `CreateDiscarding`, `TestOutputLogCollectorBuilder.CreateTeed` (with and without a `TimeProvider`) / `CreateTeedDiscarding`, and the `AddFakeLogging` / `AddTeedFakeLogging` builder extensions.
- The `LogAssertionsTestLifetime` attribute.
- The `FakeLogCollector` extension methods: `Filter`, `CountMatching`, `DumpTo`, `WaitForLogAsync`, `WaitForLogsAsync`, `DumpToTestOutput`, `DumpToTestOutputOnFailure`.
- The rendering types and their members: `LogSnapshotRenderer`, `LogContractRenderer`, `LogSnapshotOptions` and its style enums, `DumpVerbosity`, and the public methods of `LogAssertionRendering` (their names and signatures; the text that `LogAssertionRendering` writes is covered below).
- The output of `LogSnapshotRenderer` and `LogContractRenderer`: committed baselines depend on it, so any change to it is listed as breaking in the CHANGELOG.

**Explicitly unstable (will change without notice, do not depend on):**

- `LogAssertionBase<TSelf>` and its protected/internal members. The type is `public` only because the CRTP pattern requires it (C# does not allow public classes to inherit from internal); it is annotated `[EditorBrowsable(Never)]` and is **not** a supported derivation point. Treat it as a sealed implementation detail of the public assertion classes.
- The internal filter classes (`PredicateFilter`, `AndFilter`, `OrFilter`, `NotFilter`). These live behind `ILogRecordFilter` and the `LogFilter` factory.
- The exact format of failure-message snapshot text rendered by `LogAssertionRendering` and exposed via `DumpTo`, including how many records a failure message shows. The rendering may gain extra detail or change formatting in any release. **Do not pin exact failure-message text in tests**: pin filter match counts and broad markers (e.g. `Contains("[warn]")`) only.
- The `CompatibilitySuppressions.xml` file is a build artifact tracking baseline acceptance, not part of the API contract.

---

## Limitations and future work

The current surface covers the common cases: composable filters, count terminators, rate limits (`AtMostOncePer`), sequence assertions (strict and concurrent), scope-property matching, batch assertions, waits for background work (`WillLog`, `WaitForLogAsync`), and the `LogSnapshotRenderer` and `LogContractRenderer` for pinning a full log sequence or a log contract. Everything below is a demand-driven backlog; nothing is committed.

- **Filters:** time-based (`WithElapsedTime`, `WithTimestamp`, gaps between sequence steps), `DescribedAs` labels.
- **Sequence:** `ThenImmediately`, `NotInterleaved`, `InOrder`, `HasNotLoggedSequence`, cursor control (`FromNewest` / `SinceLastAssert`).
- **Bigger pieces:** `ToVerifyString()` golden files. Adapters for other test frameworks are not planned; the family targets TUnit.

Declined by design: silently injecting global usings via a package `.props` file. Out of scope for AOT: anonymous-object scope inspection and JSON matching (`GetScopeValue<T>` hands a JSON payload in a scope to JsonAssertions.TUnit instead).

[Open a feature request](https://github.com/JohnVerheij/LogAssertions.TUnit/issues/new?template=feature_request.yml) if you would use any of these.

## Family compatibility

The nine assertion-family packages: `LogAssertions.TUnit`, `TimeAssertions.TUnit`, `SnapshotAssertions.TUnit`, `MathAssertions.TUnit`, `JsonAssertions.TUnit`, `SseAssertions.TUnit`, `GrpcAssertions.TUnit`, `TracingAssertions.TUnit`, and `MetricsAssertions.TUnit`: release independently and target the same .NET versions at any moment (every version in Microsoft support, nothing end-of-life; see the [TFM policy in CONVENTIONS.md](CONVENTIONS.md#tfm-policy) for the schedule). **Mix versions freely.** Each package ships under SemVer with `EnablePackageValidation` strict-mode ApiCompat against its previous baseline, so binary breaks within a version line are caught at pack time.

For per-package release notes:
- [LogAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/LogAssertions.TUnit/blob/main/CHANGELOG.md)
- [TimeAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/TimeAssertions.TUnit/blob/main/CHANGELOG.md)
- [SnapshotAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/SnapshotAssertions.TUnit/blob/main/CHANGELOG.md)
- [MathAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/MathAssertions.TUnit/blob/main/CHANGELOG.md)
- [JsonAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/JsonAssertions.TUnit/blob/main/CHANGELOG.md)
- [SseAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/SseAssertions.TUnit/blob/main/CHANGELOG.md)
- [GrpcAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/GrpcAssertions.TUnit/blob/main/CHANGELOG.md)
- [TracingAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/TracingAssertions.TUnit/blob/main/CHANGELOG.md)
- [MetricsAssertions.TUnit CHANGELOG](https://github.com/JohnVerheij/MetricsAssertions.TUnit/blob/main/CHANGELOG.md)

## Pair with

- **[`TimeAssertions.TUnit`](https://www.nuget.org/packages/TimeAssertions.TUnit/)**: `FakeTimeProvider` state assertions, `TimeProvider`-aware `DateTimeOffset` recency / past / future checks, and the cross-cutting `.And.WithinTimeBudget(TimeSpan)` chain extension. Compose with `HasLogged()` to add a timing budget to log assertions. Its `AdvanceOnEachTimerUntilAsync` drives a fake clock while a `WillLog` assertion waits ([`WillLog` with a fake clock](#willlog-with-a-fake-clock)); neither package depends on the other.
- **[`SnapshotAssertions.TUnit`](https://www.nuget.org/packages/SnapshotAssertions.TUnit/)**: text-snapshot assertions for API-surface tests and similar deterministic-string scenarios. Use `MatchesSnapshot()` to pin the output of `LogSnapshotRenderer` (a log sequence) or `LogContractRenderer` (a log contract); the failure-message format of `DumpTo` is not stable, so don't pin it.
- **[`MathAssertions.TUnit`](https://www.nuget.org/packages/MathAssertions.TUnit/)**: tolerance-aware fluent assertions over numeric and geometric types (vectors, quaternions, matrices, planes, complex numbers, arrays).
- **[`JsonAssertions.TUnit`](https://www.nuget.org/packages/JsonAssertions.TUnit/)**: fluent JSON assertions over `System.Text.Json`, HTTP response bodies (including RFC 7807 ProblemDetails), and source-generated `JsonSerializerContext` registration.
- **[`SseAssertions.TUnit`](https://www.nuget.org/packages/SseAssertions.TUnit/)**: Server-Sent Events (SSE) wire-format assertions: event-count, field shape (`event:`, `data:`, `id:`, `retry:`), and stream content validation.
- **[`GrpcAssertions.TUnit`](https://www.nuget.org/packages/GrpcAssertions.TUnit/)**: fluent gRPC outcome assertions (`ThrowsGrpcException` with `StatusCode` shorthands and detail refinements) plus the `GrpcCallBuilder` test-double helper.
- **[`TracingAssertions.TUnit`](https://www.nuget.org/packages/TracingAssertions.TUnit/)**: fluent OpenTelemetry distributed-tracing (`Activity` / span) assertions: operation name, tags, status, kind, events, and parent/child, root and same-trace relationships, captured via a raw `ActivityListener` with no OpenTelemetry SDK dependency.
- **[`MetricsAssertions.TUnit`](https://www.nuget.org/packages/MetricsAssertions.TUnit/)**: fluent assertions over `System.Diagnostics.Metrics` instruments (counters, histograms, gauges), built on `MetricCollector`.

### Compared with TUnit.Mocks.Logging

Not a sibling, but often compared: [`TUnit.Mocks.Logging`](https://tunit.dev/docs/writing-tests/mocking/logging/) gives you a `MockLogger` to inject and verify calls on, mock-style. This package asserts on what real loggers wrote into a `FakeLogCollector`.

| | TUnit.Mocks.Logging | LogAssertions.TUnit |
|---|---|---|
| What the test gets | A `MockLogger` (an `ILogger`) to pass to the class under test by hand | A `FakeLogCollector` that every logger of an `ILoggerFactory`, a host or a `WebApplicationFactory` writes into |
| Categories | One per mock logger | Every category the code under test creates |
| Structured values | `LogEntry.Properties` and `WithProperty(key, value)` (TUnit 1.90.3+), compared with `object.Equals`: the `int` 3 does not match a logged `long` 3 | `WithProperty`, typed with `WithProperty<T>`, checked against the keys the matched definition's records carry |
| Scopes | `LogEntry.Scope` and `WithScopeProperty(key, value)` read each scope that is an `IEnumerable<KeyValuePair<string, object?>>` (merged, the inner scope wins); `MockLogger.Scopes` keeps every scope as passed (TUnit 1.90.3+) | `WithScopeProperty` and `WithScopeProperties` read the same scope shape; `WithScope<T>` matches a scope by its type |
| Filters | Exact level, message text, exception type | Level ranges, event ID and name, category, definitions (`Matching`, generated from `[LoggerMessage]`), regex, `ContainingAnywhere`, combinators |
| Waiting for background work | None | `WillLog`, `WaitForLogAsync` |
| Gate, order, contract | None | `HasLoggedOnly`, `HasLoggedSequence`, `LogContractRenderer` |
| Failure | `MockVerificationException` with the matching entries | A TUnit assertion failure with the expectation, the count and the captured records |
| Setup | `Mock.Logger<T>()` | `LogCollectorBuilder.Create()`, or `AddFakeLogging` / `AddTeedFakeLogging` on a builder |

Use the mock when the class under test takes one `ILogger<T>` you pass by hand and a level plus a text is the whole check; use the collector when the code logs through a factory or a host, or the test needs values, scopes, definitions or a wait.

---

## Background

The TUnit feature request that motivated this package was [thomhurst/TUnit#5627](https://github.com/thomhurst/TUnit/issues/5627), declined on architectural grounds (no cross-package coupling between `TUnit.Logging.Microsoft` and `TUnit.Assertions`). The user-space pattern was unblocked when [thomhurst/TUnit#5785](https://github.com/thomhurst/TUnit/pull/5785) shipped `[AssertionExtension]` infrastructure. This package implements the user-space pattern.

## Contributing

Issues and pull requests welcome. Before opening a PR:

- Run `dotnet build` and `dotnet test` locally; the CI pipeline enforces the same quality bar (zero warnings as errors, 90% line / 90% branch coverage minimum).
- Match the existing code style (`.editorconfig` is authoritative; `dotnet format` covers formatting).
- For new assertions, include a test for both the happy path and a representative failure case so the failure-message rendering is verified.

For larger ideas (new entry points, breaking changes, cross-cutting refactors), open a [Discussion](https://github.com/JohnVerheij/LogAssertions.TUnit/discussions) first to align on direction before investing implementation time.

See [CONTRIBUTING.md](CONTRIBUTING.md) for the full PR review checklist and API design principles, and [CONVENTIONS.md](CONVENTIONS.md) for the family-wide code conventions shared across `LogAssertions.TUnit`, `SnapshotAssertions.TUnit`, `TimeAssertions.TUnit`, `MathAssertions.TUnit`, `JsonAssertions.TUnit`, `SseAssertions.TUnit`, `GrpcAssertions.TUnit`, `TracingAssertions.TUnit`, and `MetricsAssertions.TUnit`.

## License

[MIT](LICENSE). Copyright (c) 2026 John Verheij.
