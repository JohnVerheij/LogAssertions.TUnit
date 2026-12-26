# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

> *History note:* All version sections were reformatted on 2026-07-05 for one-time
> [CONVENTIONS &sect;CHANGELOG](CONVENTIONS.md) conformance: forbidden sub-headers folded into
> the six Keep a Changelog headers, non-user-facing content removed (internal refactors, test
> counts, coverage numbers, CI and build hygiene, governance churn, roadmap notes), bullets
> kept in past-tense active voice with code-formatted API leads. The nuget.org Release Notes
> tab and the GitHub Release for each shipped version are unchanged. A CI `family-lint` gate
> keeps future sections conforming; each is frozen per Rule 7 once shipped.

## [Unreleased]

## [0.20.0] - 2026-12-26: analyzer rules for checks on the text of a log method

This section describes the whole change since 0.19.0. Compared with 0.20.0-preview.1, `LOGA007` looks at every filter of the check, `LOGA008` is new, and the TUnit minimum went from 1.95.9 to 1.95.10.

### Added

- **`HasLogged().Containing("shipped to", StringComparison.Ordinal)`** on the text of a log method gets a suggestion, the analyzer rule `LOGA007` (info), to match the method's generated definition instead, and a code fix that writes it: `HasLogged().Matching(OrderServiceLogDefinitions.LogOrderShipped)`, or `MatchingAny(first, second)` when two methods fit the check, with the using directive where the file needs one. It reports `Containing`, `ContainingAll` and `ContainingAny` in a check that needs a match (`HasLogged()` and its shorthands, `WillLog(...)`, each step of `HasLoggedSequence()`), on a constant text, compared by `Ordinal` or `OrdinalIgnoreCase`, that is in the message template of a `[LoggerMessage]` method the project sees. The other filters of the check count too: a second text, a `WithProperty` key, an exception filter, a level and a `NotContaining` each leave out the methods that cannot log such a record. It leaves alone `HasNotLogged()`, every count that admits zero, and one code name such as `"GetOrderStatus"`, which a line often has from a value.
- **`LOGA008`** (info) reports the same check when three or more log methods fit all of it, because it also passes when the line the test is about is missing and another of them is logged. The message says how many methods fit and names three. It has no code fix: only the author of the test knows which line it means. It is silent when another filter of the check, such as a category or a regular expression, can say which line it is.
- **The severity of both rules** is a suggestion in the IDE that is not in build output. A `dotnet_analyzer_diagnostic.severity = warning` line makes them warnings, so a project with that line and `TreatWarningsAsErrors` fails on them until they are fixed or set back in `.editorconfig` (`dotnet_diagnostic.LOGA007.severity = suggestion`, and the same for `LOGA008`).
- **`[assembly: GenerateLogDefinitions(typeof(OrderService))]`** in a test project that references a test-utilities assembly with the same attribute uses the classes generated there, when the utilities name the test project in `[InternalsVisibleTo]`, and generates only the ones that are not there. Info `LOGA006` at the attribute says which assembly they come from. Before, each such class gave warning `LOGA004`. A class there with other definitions than this project would generate still does: the utilities see other methods of the product, or were built against another build of it. Each build of the test project checks that for the types whose log methods it sees, so keep the attribute there. A class whose type is gone, or has no such method any more, is not checked.

### Changed

- **Generator warning `LOGA001`** says what to do about a method that stays `private`: match its records with `WithEventId`.
- **The file names of the generated classes** have a hash of the namespace instead of the namespace (`OrderLogLogDefinitions.338709ac.g.cs`, before `Shop.Orders.OrderLogLogDefinitions.g.cs`), so that with `EmitCompilerGeneratedFiles` a long namespace no longer makes a path longer than the 260 characters many Windows tools take. The classes and their namespaces are the same.
- **README: Analyzers** describes `LOGA007` and `LOGA008`, what they leave alone, when to undo the fix, and how to change their severity in `.editorconfig`.
- **README: Generated definitions** says first which methods the generator sees, shows how several test projects share one set of definitions, and names the namespace of the generated classes and the order of `All`.
- **README:** the section on loggers that keep nothing says why a factory in a `static readonly` field is not disposed in `[After(Class)]` when a tool runs the tests more than once in one process.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.92.1 to 1.95.10.

### Fixed

- **Failure messages and dumps** threw the exception of a scope's own code, such as its enumerator or its `ToString()`, instead of reporting the failure when a listed record had such a scope. The scope line now names the type and the exception: `scope: QueryScope (not readable: NotSupportedException)`.

## [0.20.0-preview.1] - 2026-12-23: a definition suggested for a check on the text of a log method

### Added

- **`HasLogged().Containing("shipped to", StringComparison.Ordinal)`** on the text of a log method gets a suggestion, the analyzer rule `LOGA007` (info), to match the method's generated definition instead, and a code fix that writes it: `HasLogged().Matching(OrderServiceLogDefinitions.LogOrderShipped)`, or `MatchingAny(first, second)` when two methods have the text, with the using directive where the file needs one. It reports `Containing`, `ContainingAll` and `ContainingAny` in a check that needs a match (`HasLogged()` and its shorthands, `WillLog(...)`, each step of `HasLoggedSequence()`), on a constant text, compared by `Ordinal` or `OrdinalIgnoreCase`, that is in the message template of one or two `[LoggerMessage]` methods the project sees. It leaves alone `HasNotLogged()` and every count that admits zero, a text that three or more methods share, and one code name such as `"GetOrderStatus"`, which a line often has from a value. The IDE shows it as a suggestion and it is not in build output; a `dotnet_analyzer_diagnostic.severity = warning` line makes it a warning, so a project with that line and `TreatWarningsAsErrors` fails on it until it is fixed or set back in `.editorconfig` (`dotnet_diagnostic.LOGA007.severity = suggestion`).
- **`[assembly: GenerateLogDefinitions(typeof(OrderService))]`** in a test project that references a test-utilities assembly with the same attribute uses the classes generated there, when the utilities name the test project in `[InternalsVisibleTo]`, and generates only the ones that are not there. Info `LOGA006` at the attribute says which assembly they come from. Before, each such class gave warning `LOGA004`. A class there with other definitions than this project would generate still does: the utilities see other methods of the product, or were built against another build of it. Each build of the test project checks that for the types whose log methods it sees, so keep the attribute there. A class whose type is gone, or has no such method any more, is not checked.

### Changed

- **Generator warning `LOGA001`** says what to do about a method that stays `private`: match its records with `WithEventId`.
- **The file names of the generated classes** have a hash of the namespace instead of the namespace (`OrderLogLogDefinitions.338709ac.g.cs`, before `Shop.Orders.OrderLogLogDefinitions.g.cs`), so that with `EmitCompilerGeneratedFiles` a long namespace no longer makes a path longer than the 260 characters many Windows tools take. The classes and their namespaces are the same.
- **README: Analyzers** describes `LOGA007`, what it leaves alone, when to undo its fix, and how to change its severity in `.editorconfig`.
- **README: Generated definitions** says first which methods the generator sees, and names the namespace of the generated classes and the order of `All`.
- **README:** the section on loggers that keep nothing says why a factory in a `static readonly` field is not disposed in `[After(Class)]` when a tool runs the tests more than once in one process.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.92.1 to 1.95.9.

### Fixed

- **Failure messages and dumps** threw the exception of a scope's own code, such as its enumerator or its `ToString()`, instead of reporting the failure when a listed record had such a scope. The scope line now names the type and the exception: `scope: QueryScope (not readable: NotSupportedException)`.

## [0.19.0] - 2026-12-15: failures note scope keys carried in scope shapes WithScopeProperty does not read

### Changed

- **`WithScopeProperty`** failure messages note, under each listed record that carries the key in a scope shape the filter does not read (such as `Dictionary<string, string>` or `Hashtable`, rather than a sequence of `KeyValuePair<string, object?>` pairs), that scope type (each such type, when the record carries the key in more than one) and the advice to log `Dictionary<string, object?>` instead; a `HasLoggedSequence` failure notes the keys of the step that did not match. Matching is unchanged: such scopes are still not read, and no assertion passes or fails differently.
- **`HasLogged`**, **`WillLog`** and **`HasLoggedSequence`** failures with too few matches add a line for each `WithScopeProperty` key that captured records carry in such a shape (each key once, in chain order), which counts those records per scope type (a record with the key in more than one such scope once, under all their types together) and says that a record may also carry the key as a pair, and what the exporters do (the OpenTelemetry OTLP exporter and the JSON console formatter export a scope as properties only when it is an `IEnumerable<KeyValuePair<string, object?>>`; the OTLP exporter leaves any other scope out, and the JSON console formatter writes it as one text value). The lines come right after the headline on `HasLogged` and `WillLog`, and on `HasLoggedSequence` right after the lines of the step that did not match (`Step filters: ...`, or the sub-step lines of an any-order group, with the keys of all its sub-steps). Two failures given instead of the count (on `HasLoggedSequence`, instead of a step that did not match) add the same lines, right after their explanation: the one that names a `WithProperty` key no record of the matched definition carries, when the count needs at least one match (not under a count that admits zero, such as `Never()`, so that it reads as `HasNotLogged()`, which gets no line; on `HasLoggedSequence`, with the keys of the step that names it), and the one a `WillLog` chain whose levels all sit below the capture floor gives at once. A `WithScopeProperty` inside `Not(...)` or inside `MatchingAny(...)` gets neither notes nor lines: only the scope checks of the chain itself, and of `All(...)` / `MatchingAll(...)` in it, do. The lines and the notes state where the key is, never that a record would match, and never throw: no filter or predicate of the chain runs for them, and no pair scope (the shape `WithScopeProperty` reads) is read for them, so host scopes (`ActivityTrackingOptions`, ASP.NET Core's request scope) make no difference. They read only key/value shapes of these types: an array of any rank and lower bound, a `List<T>`, an `ImmutableArray<T>` or an `ImmutableList<T>`, by their elements that are `KeyValuePair<string, string>` or `KeyValuePair<string, object?>` pairs, when the element type is one of those two, `object` or `ValueType` (a `byte[]` or a `List<int>` is not read at all; a collection of `KeyValuePair<string, object?>` pairs that `WithScopeProperty` reads, such as a one-dimensional `KeyValuePair<string, object?>[]`, is a pair scope, which they never read); a `Dictionary<TKey, TValue>`, `SortedDictionary<TKey, TValue>`, `SortedList<TKey, TValue>`, `ConcurrentDictionary<TKey, TValue>`, `ImmutableDictionary<TKey, TValue>`, `ImmutableSortedDictionary<TKey, TValue>` or `FrozenDictionary<TKey, TValue>` (named by that public type); and a `Hashtable`, comparing keys ordinally, and of a dictionary only keys that are strings. A record is silent when its key is only in a shape of another type (a collection type of the test's own, a subclass, a `ReadOnlyDictionary`, or any other type not listed), under a key that is not a string, in a pair of another type (such as `KeyValuePair<string, int>`), or in a collection that throws `InvalidOperationException` while it is read.
- **`GetScopeValue`**: when no pair scope carries the key but a scope of another shape does, the `KeyNotFoundException` names that scope type (each, when there are more) and why it does not count, instead of listing the keys the pair scopes carry.
- **`GetScopeValue`**: the `InvalidCastException` names types as C# writes them (`int`, `string`, `long?`, `List<int>`, `(int, string)`, `Outer<int>.Inner`) instead of their .NET names (`Int32`, `String`, `Int64?`, `List<Int32>`).
- **README:** the scope filter table says which scopes `WithScopeProperty` reads, and that `HasNotLogged().WithScopeProperty(key)` passes over a key logged only in another shape.
- **README:** the `GetScopeValue` section documents that inside `Assert.Multiple()` a `GetScopeValue` exception leaves the scope unless the lookup is passed in a lambda, which TUnit records as a failure.
- **README:** the "Compared with TUnit.Mocks.Logging" table covers TUnit 1.90.3, whose `MockLogger` keeps structured values and scopes.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.90.0 to 1.92.1.
- **`Microsoft.Extensions.Diagnostics.Testing`** minimum version raised from 11.0.1 to 11.1.0 on `net11.0`.

### Fixed

- **Failure messages and dumps** threw `NotSupportedException` instead of reporting the failure when a listed record had a scope that is an array of pointers or function pointers (an `int*[]`), or such an array as a value or an item in a scope. The array is now written by its text (`System.Int32*[]`), and `ContainingAnywhere`, which threw the same exception for it, reads it as a value that is not a collection.

## [0.18.0] - 2026-12-01: property keys checked against the records, an All list per generated class, ContainingAnywhere, values compared as logged

### BREAKING

- **`WithProperty` on a chain that matches definitions** (`Matching(definition)`, `MatchingAny(...)` or `MatchingCall(...)`, on `HasLogged`, `HasNotLogged`, `WillLog`, and each step of `HasLoggedSequence`) fails when the collector holds records of those definitions and none of them carries the property's key, whatever the order of the chain: `WithProperty key "Typo" is carried by none of the 3 record(s) of the matched definition Shipped#1 "Order {OrderId} shipped" (their keys: OrderId, env)`. Such a check failed every record, or passed without testing anything (under `HasNotLogged()`, under a count that admits zero, or with an expected `null`); such an assertion used to pass. The check rests on the records: with no record of the definitions there is none (for `MatchingAny`, also one nested in another, every listed definition needs a record; a `MatchingAny` that also lists a filter other than `Matching` or `MatchingCall`, such as `Containing(...)`, is not checked, as a record it admits need not be of a listed definition; nor is a `WithProperty` inside `Not(...)` or `MatchingAny(...)`), and a key the records carry (an enricher's, `{OriginalFormat}`) is no typo. It is not made for a definition generated from, or captured from, a method that the logging generator of Microsoft.Extensions.Telemetry compiled, whose records can carry different keys; that includes a test project's own `[LoggerMessage]` methods. `WillLog` checks when its wait ends, on the records held then: an earlier record without a conditional enricher's key does not end a wait that a later record passes, a typo costs the timeout, as before, and the failure names it, and a check that accepts a missing value (an expected `null`) ends the wait at the first record and fails there, as on `HasLogged`. Migration: use a key the failure lists. When an enricher adds a key to some records only, leave that definition out of the check: `LogDefinition.Create(d.Id, d.Level, d.Template, d.PlaceholderNames, recordsShareKeys: false)`.
- **`WithProperty<T>(key, value)`** compares as logged: a record matches when its stored text is the text the record stores for `value` (invariant culture, no format), or when the stored text parses back to a value equal to `value` (as before) or to `value` read back from that text. A record keeps a `DateTimeOffset` or `DateTime` without its fraction of a second (a `DateTime` also without its kind) and a `TimeOnly` without seconds, so a value with milliseconds, such as one from `TimeProvider.GetUtcNow()`, now matches the record logged in the same second, also in another offset; it never matched before. A `DateTime` compares its clock reading. More records can match, so a `HasNotLogged()` chain, or a count that admits zero, with such a value can start failing. `TimeSpan`, `double`, `float`, `Half`, `decimal`, `DateOnly` and the integer types are stored exactly and match as before. Migration: compare at the precision the record keeps; to pin the full value, log it as a text that keeps it, such as `at.ToString("O", CultureInfo.InvariantCulture)`, and compare that text with `WithProperty(key, string)`. A format in the template, such as `{At:O}`, formats the message, not the stored value.

### Added

- **`All`** on every generated `<Type>LogDefinitions` class: an `IReadOnlyList<LogDefinition>` of every definition of the class, in field order (by method name), so `LogContractRenderer.Render(OrderServiceLogDefinitions.All)` is the contract baseline of the whole type, and a `[LoggerMessage]` method added later joins it without a test change. A method left out by `LOGA002` or `LOGA004` is not in it.
- **Generator info `LOGA005`**, reported at the `GenerateLogDefinitions` attribute for a class the generator writes: a `[LoggerMessage]` method is named `All`, so its definition keeps that name and its class gets no `All` list. An info, not a warning, so a build with warnings as errors does not break.
- **`ContainingAnywhere(string substring, StringComparison comparison)`** on every filter chain (`HasLogged`, `HasNotLogged`, `HasLoggedSequence` steps, `WillLog`), and **`LogFilter.ContainingAnywhere`**: records that carry the substring anywhere: the formatted message, a structured property value (the template excluded), a scope, or the message of the record's exception or of an exception it wraps (`InnerException`, and each inner exception of an `AggregateException`). A scope and each value in it are read the same way: a key/value shape (key/value pairs, or a non-generic `IDictionary`, such as a `Dictionary<string, string[]>`) by its values, the key `{OriginalFormat}` (a message template) left out, a tuple by its items, a materialized collection by its items, three levels deep and a self-containing collection once per path, and each also by its own invariant-culture `ToString()` unless that is only its type name. Only materialized collections are enumerated (a non-generic `ICollection`, an `IReadOnlyCollection<object?>`, a tuple, a key/value collection), and a scope that is an `IEnumerable<KeyValuePair<string, object?>>`, the contract of a logging scope, also when it is not materialized, one pair at a time up to the first hit (each read enumerates it again, so a sequence that can be read only once is used up by the first read), and up to 1,000,000 pairs: when the substring is found nowhere in the record and such a scope goes on past them, the filter throws `InvalidOperationException` instead of reading on, as the rest could hold the substring; any other enumerable (a lazy query, a generator, or a one-shot or consuming sequence that is not such a scope) is read by its own text, and so is a value-typed set such as `HashSet<int>` (neither interface), and a collection that throws `InvalidOperationException` while it is read (changed by another thread, or a default `ImmutableArray<T>`) by its text too. A scope is read when the assertion runs, as the collector holds it by reference. Keys, the category, and the event name are not searched. `Containing` searches the formatted message only, so `HasNotLogged().ContainingAnywhere(secret, StringComparison.Ordinal)` checks that a secret logged as a property, in a scope, or in an inner exception is in no text of the record the search reads; the elements of any other lazy query, generator or one-shot sequence are not read (only its own text is), so a pass does not cover a secret only there. A failure writes, under each listed record that holds the substring, where it was found (the first 20 places): `found "hunter2" in: exception FormatException (inner, depth 1)`.
- **`FakeLogRecordScopeExtensions.GetScopeValue<T>(this FakeLogRecord record, string key)`**: the value under a key in the record's scopes, from the innermost scope that carries it, as the object the scope holds, typically on the record `GetMatch()` returns. It hands a value to an assertion on the value itself: a JSON payload logged in a scope, compared as JSON by JsonAssertions.TUnit, whatever the writer's escaping and property order, with a failure that names the first path that differs. A key no scope carries throws `KeyNotFoundException` naming the keys the scopes carry, a value of another type `InvalidCastException`; a scope that is not materialized is read up to 1,000,000 pairs.
- **`LogDefinition.Create(EventId, LogLevel?, string?, IEnumerable<string>, bool recordsShareKeys)`**: creates a definition whose records can carry different keys (`false`), so that the property-key check is not made for it; in a `MatchingAny` group it leaves the whole group unchecked, as its records may carry the key. The generated definitions of a product compiled by the logging generator of Microsoft.Extensions.Telemetry use it.

### Changed

- **`WaitForLogAsync` and `WaitForLogsAsync`**: the `OperationCanceledException` of a wait that the token ends lists the collected records after its first line, the last 50 after a line that counts the earlier ones, as an assertion failure does.
- **Failure messages and dumps** (`DumpTo`, `DumpToTestOutput`, `DumpToTestOutputOnFailure`, the captured records of a failure) write each scope as `ContainingAnywhere` reads it: a materialized collection as `[a, b]` instead of its type name, with at most 20 elements and then `... (N more)` (`... (more)` for a scope of pairs that is not a materialized collection, which is read no further, also when none of its pairs came yet), the pairs of a non-generic `IDictionary` or of a `KeyValuePair<string, object?>` or `KeyValuePair<string, string?>` collection as `Key=value` (an empty one as `{}`), a nested key/value value as `{Key=value}`, a tuple as `(a, b)`, a cycle or a fourth level as `...`, and a value that is `IFormattable` with the invariant culture, so they read the same on every machine. A scope that is an `IEnumerable<KeyValuePair<string, object?>>` is written as its pairs, as before; any other enumerable that is not a materialized collection (a lazy query, a generator, a one-shot or consuming sequence) is written by its own text and never enumerated, as in 0.17.0, so a failure never runs, drains or re-evaluates it. The output of `LogSnapshotRenderer` and `LogContractRenderer` is unchanged.
- **Capture-floor failures** name every call that sets the floor: `Lower the capture floor (the minimum level passed to LogCollectorBuilder.Create, CreateTeed, AddFakeLogging or AddTeedFakeLogging)`, also in `HasLoggedOnly`.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.87.0 to 1.90.0, the TUnit version the assertion family builds on. On `net10.0`, TUnit 1.90.0 keeps its OpenTelemetry and ASP.NET Core packages on OpenTelemetry 1.20.x, so a project with one version for all its TUnit packages still gets no .NET 11 packages there.
- **`Microsoft.Extensions.Diagnostics.Testing`** minimum versions raised to 10.11.1 for `net10.0` and 11.0.1 for `net11.0`.
- **`AddFakeLogging` and `AddTeedFakeLogging` documentation**: a `SetMinimumLevel` on the builder before them is overridden (they set the minimum level to their own argument); one after them changes what the builder passes on while the capture floor stays at their argument, which the floor guard then misreads. In their XML remarks and the README.
- **README:** a "Compared with TUnit.Mocks.Logging" table, a cookbook entry for a secret that must never be logged, and the `All` list in "Pin the log contract".

### Fixed

- **Failure messages and dumps** wrote a long text whole, so a 5 MB string in a scope gave a 5 MB failure message. Each text (a message, a property value, a scope value or text, an exception message) is now written up to 2,000 characters, then `... (N more characters)`. The search reads every character; `LogSnapshotRenderer`, `LogContractRenderer` and the full exception text of a `Verbose` dump are unchanged.
- **Failure messages and dumps** threw `NullReferenceException` for a pair with a `null` key in a scope or in the record's state; the key now reads `null`.
- **`WithScopeProperty` and `LogSnapshotRenderer.Render`** read a scope of pairs that is not materialized to its end, so an endless one hung the filter and grew the snapshot until memory ran out. Both now read such a scope up to 1,000,000 pairs and throw `InvalidOperationException` when it goes on, the filter only when no scope of the record matches; `WithScopeProperty` also reads each scope once, where a scope without a match was read twice.
- **A `HasLogged` count failure** (`Once()`, `Exactly(n)`, `Never()` and the other counts) showed only the last 50 captured records, so a matching record older than those was invisible. When a matching record is older, the failure lists the matching records themselves, as a `HasNotLogged` failure does: `Matching records (N of M captured):`.
- **`WithProperty(key, (string?)null)`** read `key = ""` in a failure and `.WithProperty("key", "")` in its expression text, as if it expected an empty text; both now read `null`.
- **Capture-floor failures** read "but ... but" after TUnit's own "but": `... but this assertion only matches records at level Debug or below, but the collector's capture floor is Information`. The second is now "while".
- **Expression text of `Matching(definition)` and `MatchingCall(...)`** escaped the definition's own quotes (`.Matching(Shipped#1 \"Order {OrderId}\")`); it now writes them as they are, line breaks still escaped.
- **Expression text of `ThenAnyOrder(...)`** wrote the sub-steps' filters into the outer chain (`.Matching(A).WithProperty(...).Matching(B).ThenAnyOrder(2 sub-steps)`); it now writes each sub-step as its lambda: `.ThenAnyOrder(s => s.Matching(A).WithProperty(...), s => s.Matching(B))`.

## [0.17.0] - 2026-11-24: log definitions generated from [LoggerMessage]

### BREAKING

- **`LogDefinition.Properties`** was removed: a definition is the identity of a log call, and the argument values of a capture moved to `LogCall.Properties`. Migration: capture with `LogCall.Capture(...)` and read `call.Properties`; for the placeholder names alone, read `LogDefinition.PlaceholderNames`.
- **`LogDefinition.Exception`** was removed, for the same reason. Migration: `LogCall.Capture(...)`, then `call.Exception`.
- **`LogDefinition.Level`** changed from `LogLevel` to `LogLevel?`: a generated definition has no level when its method takes the level as a parameter. A captured definition still holds the level of the capture call. Migration: `definition.Level ?? ...`, or `definition.Level!.Value` where the definition is captured.
- **`LogDefinition.Template`** is `null` for an empty template: an empty template is no template. `LogDefinition.Capture` of a `[LoggerMessage]` method without a message used to return `""` (Microsoft.Extensions.Logging.Abstractions writes an empty template; Microsoft.Extensions.Telemetry writes none), and `LogContractRenderer.Render` and `LogDefinition.ToString()` wrote `""` for it; it now returns `null`, and both write `<no template>`. `Matching` treats an empty template and none alike. Migration: regenerate a contract baseline that holds such a method, and review the diff.
- **`LogFilter.MatchingCall`** takes a `LogCall` instead of a `LogDefinition`. A generated definition has no argument values, so passing one to the exact-call filter is a build error now, not a filter that never matches. The chain's `MatchingCall(log => ...)` is unchanged. Migration: `LogFilter.MatchingCall(LogDefinition.Capture(...))` becomes `LogFilter.MatchingCall(LogCall.Capture(...))`.

### Added

- **`[assembly: GenerateLogDefinitions(typeof(T))]`**: a source generator, shipped in the LogAssertions package, writes a `LogDefinition` for each `[LoggerMessage]` method of the assembly that contains `T`, at compile time and without reflection. For each type it adds an internal class `<Type>LogDefinitions` in the type's namespace with one field per method, so a test writes `HasLogged().Matching(OrderServiceLogDefinitions.LogOrderShipped)` without a capture lambda or throwaway arguments. A generated definition carries the identity the method's records carry, whichever of Microsoft's two logging generators compiled the product (Microsoft.Extensions.Logging.Abstractions or Microsoft.Extensions.Telemetry): the attribute's event ID, or, when it sets none, the ID the product's logging generator derives, as each version derives it (a hash of the event name; -1 before Microsoft.Extensions.Logging.Abstractions 8.0; 0 before Microsoft.Extensions.Telemetry 8.2; a hash of the C# text for the name in Telemetry 8.2 to 9.7); the event name as the record carries it (a backslash escape in it takes effect, with either generator), or the method name when it is empty or whitespace; the template as the record carries it (with Microsoft.Extensions.Logging.Abstractions before 11.0 a backslash escape in the message takes effect); and the placeholder names in the record's order, including the parameters the template does not use (with Microsoft.Extensions.Telemetry, not a data-classified one). With Microsoft.Extensions.Telemetry, a `[TagName]`, `[TagProvider]` or `[LogProperties]` parameter keeps its own name in `PlaceholderNames` (the first two are not compiled into the product, and the generator does not expand the properties of the third), and so, with Microsoft.Extensions.Logging.Abstractions 8.0 and later, does a parameter of a referenced assembly written with an `@` its name does not need (a compiled assembly does not record it); matching is not affected. A project that references only LogAssertions.TUnit gets the generator too. The generator sees public and protected methods, and internal ones when the product names the test project in `InternalsVisibleTo`; a private method is not in the reference assembly a test project compiles against, and the generator applies the same rule to a project reference in an IDE, so the editor and the build agree.
- **`GenerateLogDefinitionsAttribute`** (with `TypeInAssembly`): the assembly attribute that opts a product assembly in, named by any type in it; apply it once per product assembly.
- **Generator warnings `LOGA001` to `LOGA004`**, reported at the `GenerateLogDefinitions` attribute: an opted-in assembly has no `[LoggerMessage]` method the test project can see; two methods of a type share a name, so neither gets a definition; two types would generate the same class, so neither does; a generated name is taken (a type the test project sees, or a namespace, already has the class's full name, a type the test project sees has the full name of one of its namespaces, or a method is named like the class), so it is left out.
- **`LogDefinition.Create(EventId, LogLevel?, string?)`**: builds a definition from its parts, reading the placeholder names from the template, for a record whose logging code a test cannot call.
- **`LogDefinition.Create(EventId, LogLevel?, string?, IEnumerable<string>)`**: the same with the placeholder names as given. The generated definitions use it.
- **`LogDefinition.PlaceholderNames`**: the names of the placeholder values a record of the definition carries.
- **`LogCall`**: one captured log call, `LogCall.Capture(log => ...)`, with its `Definition`, `Properties`, and `Exception`, for `LogFilter.MatchingCall`.

### Changed

- **`LogContractRenderer.Render`** writes `?` as the level of a definition without one (a generated definition whose method takes the level as a parameter). Lines of captured definitions are unchanged.
- **README:** a section on the generated definitions, and the recommendation to give each `[LoggerMessage]` method an explicit `EventId`, so a renamed method keeps its event ID.

## [0.16.0] - 2026-11-17: the not-teed line names its records

### Changed

- **The tee's "N log record(s) were not teed" line** names the levels of the records it skipped, most severe first, and the first one's level and category: `3 log record(s) were not teed to a test report (1 Information, 2 Debug; the first: [Information] Shop.Orders): ...`. A reader can tell whether a lost record matters without a rerun.
- **`WaitForLogAsync` and `WaitForLogsAsync` documentation** points to `WillLog(timeout, cancellationToken)` for a bounded wait that fails with the captured records.

## [0.15.1] - 2026-11-17: a record a test has seen is in its report

### Fixed

- **`AddTeedFakeLogging` and `TestOutputLogCollectorBuilder.CreateTeed()`: a record that a test had seen could be missing from its report.** The collector stored a record before the tee wrote it. A test that waited for a record logged on another flow could see it, pass and end while the tee was still formatting it, and the tee then skipped it as a record of an ended test. The tee now writes a record before the collector stores it.
- **`AddTeedFakeLogging` with a null collector** registered the tee before it threw `ArgumentNullException`. It now checks both arguments first and leaves the builder unchanged.

## [0.15.0] - 2026-11-15: event ID allowlist, compact dumps with exceptions, .NET 11

### BREAKING

- **`LogCapture.Deconstruct`** was removed, as 0.14.0 announced. It only turned `var (factory, collector) = LogCollectorBuilder.Create();` into a build error that named the new form; that line now fails with the compiler's own error (`CS1061`, no `Deconstruct` on `LogCapture`). Source that compiled against 0.14.x never contained the call, so this changes binary compatibility only. Migration: `using var logs = LogCollectorBuilder.Create();`, then `logs.Collector` (`await using var` in async code).
- **`LogContractRenderer.Render`** output changed in two cases. Definitions that tie on event ID, name, template, and level used to keep their input order, so the same set could render in two orders; they are now ordered by their rendered line as well. The event name and the placeholder names are now escaped like the template (`\\`, `\"`, CR, LF, and tab), so a name with a line break no longer splits its line. A committed contract baseline changes only if it held such a tie or such a name. Migration: regenerate the baseline and review the diff.

### Added

- **Targets `net10.0` and `net11.0`.** Each target framework resolves its own `Microsoft.Extensions.Diagnostics.Testing` (10.11.0 for `net10.0`, 11.0.0 for `net11.0`).
- **`WithEventIdIn(params int[] eventIds)`** on every assertion chain (`HasLogged`, `HasNotLogged`, `HasLoggedSequence` steps, `WillLog`) and **`LogFilter.WithEventIdIn(params int[] eventIds)`**: records whose event ID is any of the listed IDs, in place of `LogFilter.Any(LogFilter.WithEventId(a), LogFilter.WithEventId(b))`. Duplicates count once. An empty list throws `ArgumentException`, because a filter that accepts nothing is almost always a mistake and would make `HasNotLogged()` pass for no reason. The failure text names the call with its distinct IDs and describes the filter as `EventId in {1, 2}`, with braces, so it is not taken for the range of `WithEventIdInRange`.
- **`DumpVerbosity.CompactWithException`** (value 3, appended after `Verbose`; the values of the other members did not change): the `Compact` headline of each record plus one `exception: Type: message` line for a record that carries an exception, with no properties and no scopes. It works with `DumpTo`, `DumpToTestOutput`, and both `DumpToTestOutputOnFailure` overloads; a dump of 46 records, three of them with an exception, is 49 lines.

### Changed

- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.81.10 to 1.85.0: 1.83.0 is the first TUnit with a `net11.0` asset, and 1.85.0 keeps TUnit's OpenTelemetry and ASP.NET Core packages on OpenTelemetry 1.20.x for `net10.0`, so a project with one version for all its TUnit packages gets no .NET 11 packages there.
- **README:** the shared-host recipe (build and start a host that outlives a test inside `Task.Run` within `ExecutionContext.SuppressFlow()` and await it after the block, because suppressing the flow does not clear the calling thread's own context) is in the TUnit adapter README and in the remarks of `AddTeedFakeLogging` as well; the lifetime attribute is needed once in every test assembly, also when the package arrives through another project; a new cookbook entry, "Pin the records other tools read", shows `WithEventName(...).WithMessageTemplate(...)` for a record the contract renderer cannot reach; the troubleshooting entry for the removed `Deconstruct` names the new error; every C# sample compiles against the packed packages.

### Fixed

- **Dumps and failure messages** (`DumpTo`, `DumpToTestOutput`, `DumpToTestOutputOnFailure`, and the captured records in an assertion failure) wrote an exception message with line breaks as several lines, the later ones without indentation. The `exception:` line now shows the message on one line, each line break replaced by a space; `Verbose` still writes the full exception text below it.
- **Captured records in failure messages and dumps** wrote a captured message, category, property key or value, or scope text that held a line break as several lines, the later ones without indentation, so they could be mistaken for records or detail lines of their own. Each now stays on one line, each line break replaced by a space, as the exception message does. `LogSnapshotRenderer` is unchanged: it writes the captured text verbatim, as documented.
- **Filter descriptions and the allowlist** (the `matching:` and `Step filters:` clauses of a failure, the filter named by a canceled wait, and the `Allowed definitions:` lines of `HasLoggedOnly`) wrote a substring, key, template, or event name that held a line break as several lines. Each line break is now one space.
- **Expression text of a failure** (`.Containing(...)`, `.WithProperty(...)`, `.WithCategory(...)`, and the other chain methods that take a string, a value, or a definition) wrote the caller's argument raw, so a line break in it split the expression line and a quote or backslash made it ambiguous. The text now reads as a C# string literal does: `\`, `"`, CR, and LF are written as `\\`, `\"`, `\r`, and `\n`, and the other line breaks the failure text recognizes (form feed, NEL, LS, and PS) as `\f`, `\u0085`, `\u2028`, and `\u2029`.
- **`HasNotLogged()` failure** showed only the last 50 captured records, so a matching record older than that was not in the message. When an older match would be hidden, the message now lists the matching records themselves (`Matching records (N of M captured):`, capped at the latest 50 after a line that counts the earlier ones). When the last 50 captured records hold every match, the message is unchanged.

## [0.14.1] - 2026-11-09: tee, failure dump, and waits fixed at their edges

Patch release, no API change. The test-output tee keeps each record with its exception text and never writes into a test that ended while the record was being formatted; a dump armed or a tee built before TUnit starts the test no longer claims the lifetime attribute is missing; a failure dump ends with its summary; a wait whose token or timeout ends it returns the matching records the collector already holds.

### Changed

- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.80.0 to 1.81.10.
- **README:** a record logged in a test class's `DisposeAsync` is not teed, since TUnit disposes the class after the test has ended (log in the test or an `[After(Test)]` hook); a retried test keeps one output across its attempts; a capture shared by tests that run at the same time puts each test's records in the others' dumps; the dump section describes how much of a test's output TUnit keeps.

### Fixed

- **The built-in test-output tee** (`CreateTeed`, `CreateTeedDiscarding`, `AddTeedFakeLogging`) wrote a record into a test that ended while the record was being formatted, and did not count it. A record that races the end of its test is now skipped and counted, never written into the ended test.
- **The built-in test-output tee** wrote a record and its exception text as two writes, so a record logged on another thread at the same moment could land between them and the stack trace showed under the wrong record. Each record is now written together with its exception text.
- **`DumpToTestOutputOnFailure()`** in a `[Before(Class)]` hook, a test class's constructor, or a fixture's initialization threw "needs the LogAssertionsTestLifetime attribute" in a project that applies it, because TUnit runs these before it starts the test. It now throws a message that says the call came before TUnit started the test. A tee built there no longer writes the "this test project does not apply the LogAssertionsTestLifetime attribute" note into the report.
- **`DumpToTestOutputOnFailure()`**: TUnit keeps only the last ~786,000 characters of a test's output, so the report of a very large dump lost its heading. The dump now ends with a line that repeats the summary (`End of dump: 3 of 120 records.`), and every record is still written.
- **`WillLog(...)`** failed when its timeout fired just after the matching record was captured, or when its token was already canceled while the matching records were there, with a contradictory message such as "the wait was canceled with 1 record(s) matched" under `Once()`. The records the collector holds when the wait ends now decide.
- **`FakeLogCollector.WaitForLogAsync`** and **`WaitForLogsAsync`** threw `OperationCanceledException` when the token was canceled while the collector already held the matching records, and the message counted none. They now return those records, and the message of a canceled wait counts the records the collector holds and the matching ones among them. To decide, a canceled wait runs the filter again over the collector's records, so a filter may run more than once for the same record; the README and the `ILogRecordFilter` docs now say so (keep custom filters free of side effects).

## [0.14.0] - 2026-11-06: one log capture, a wait with diagnostics, failure dumps, and a tee that respects the test's lifetime

Minor release with breaking changes. `LogCollectorBuilder.Create()` returns a `LogCapture`; `WillLog(...)` waits for background work and fails with the standard diagnostics; an opt-in assembly attribute lets the package see each test's end, which enables a dump of the captured records when a test does not pass and keeps the test-output tee out of finished tests. Also: a rate-limit terminator, a log contract renderer, a teed factory that keeps nothing, and a fix for records with custom state.

### BREAKING

- **`LogCollectorBuilder.Create(LogLevel)`** and **`TestOutputLogCollectorBuilder.CreateTeed(LogLevel)`** return a `LogCapture` instead of a `(Factory, Collector)` tuple, so `var (factory, collector) = LogCollectorBuilder.Create();` and `.Factory` member access no longer compile (`.Collector` still does), and code compiled against 0.13 must be recompiled. The deconstruction fails with a build error that names the new form. Migration: `using var logs = LogCollectorBuilder.Create();`, then use `logs` as the `ILoggerFactory` and `logs.Collector` for assertions. `LogCapture` is also `IAsyncDisposable`, so in async code write `await using var logs = ...`; analyzers such as Roslynator RCS1261 and Meziantou MA0042 report a plain `using` or an explicit `Dispose()` call there.
- **`FakeLoggingBuilderExtensions.AddTeedFakeLogging`** lost its `ILoggerProvider? teeProvider` parameter, including calls that pass it by name. Passing a new provider there raised CA2000 at every call site, and the logging factory never disposed it. Migration: chain the provider, `.AddTeedFakeLogging(collector, level).AddProvider(provider)`; for TUnit's correlated console output, `.AddFakeLogging(collector, level).AddCorrelatedTUnit(level)` from `TUnit.Logging.Microsoft`.
- **`HasLogged()` counts that admit zero** (`Never()`, `AtMost(n)`, `Exactly(0)`, `Between(0, n)`, and the `HasLoggedAtMost(n)` / `HasLoggedExactly(0)` / `HasLoggedBetween(0, n)` shorthands) fail as vacuous when every level the chain targets sits below the collector's capture floor, as `HasNotLogged()` already did. Such an assertion used to pass because nothing at those levels was captured. Migration: assert at a captured level, or lower the floor (`LogCollectorBuilder.Create(minimumLevel)`).
- **The built-in test-output tee** (`CreateTeed`, `AddTeedFakeLogging`) no longer writes a record that no running test claims into a test that has ended; the record is skipped and counted (see Changed). This changes test output only, not assertion outcomes.

### Added

- **`LogCapture`** (core): the logger factory and its `FakeLogCollector` in one disposable object. It implements `ILoggerFactory` (pass it wherever a factory is expected) and `IAsyncDisposable`; disposing it disposes the factory and its providers, including one added with `AddProvider`, and the collector keeps its records. Disposal does not stop capture: a logger created before keeps writing into the collector.
  - Its `Deconstruct` exists only to turn the 0.13 tuple form into a build error that names the new form; it is hidden from IntelliSense, cannot be called, and is removed in a later minor version.
- **`LogCollectorBuilder.Create(TimeProvider timeProvider, LogLevel minimumLevel = LogLevel.Trace)`** and **`TestOutputLogCollectorBuilder.CreateTeed(TimeProvider timeProvider, LogLevel minimumLevel = LogLevel.Trace)`**: the collector stamps each record with `timeProvider`'s time, so `AtMostOncePer` and the times in a failure dump follow a fake clock. Without a clock, timestamps come from the system clock, as before. A project that runs Meziantou MA0166 / MA0167 now gets a diagnostic at each call without a clock: pass the fake clock in scope, else `TimeProvider.System`.
- **`[assembly: LogAssertions.TUnit.LogAssertionsTestLifetime]`**: an opt-in attribute, applied once per test project, that receives TUnit's start (before the `[Before(Test)]` hooks) and end (after the `[After(Test)]` hooks) of every test, once per attempt of a retried test. TUnit offers no public way for code inside a test to observe its end. The attribute enables `DumpToTestOutputOnFailure()` and makes the tee's routing exact. All its state is static and keyed weakly by the test's `TestContext`. Without it, the first built-in tee built in a test run writes one note to that test's output, naming the line to add.
- **`Assert.That(collector).WillLog(TimeSpan timeout, CancellationToken cancellationToken = default)`** (`WillLogAssertion`): the event-driven form of `HasLogged()`, built on `WaitForLogsAsync`.
  - It waits on the collector's stream of records, with no polling and no real-time delay. The count is read from the collector right after the minimum number of matching records has been captured; records captured by then count, including ones logged before the assertion ran, and a record that arrives after the assertion has passed isn't checked.
  - It fails when that count exceeds the maximum, and at once when the chain's levels all sit below the capture floor.
  - When the `timeout` or the token ends the wait, it fails with the expectation, the count, and the captured records, not a bare cancellation. The `timeout` is required and real time, whatever the collector's clock, and starts when the assertion runs, not when the chain is built.
  - Terminators: `Once()`, `Exactly(n)`, `AtLeast(n)`, `Between(min, max)` with counts of at least 1, plus `GetMatch()` and `GetMatches()`, which run the assertion; inside `Assert.Multiple()`, after a failed wait they throw `InvalidOperationException` naming the failure. There is no `Never()` or `AtMost(n)`, since a wait cannot prove absence.
- **`HasLogged()...AtMostOncePer(TimeSpan interval)`**: every gap between consecutive matching records, ordered by `FakeLogRecord.Timestamp` (the collector's clock), must be at least `interval`: two records exactly `interval` apart pass, one tick less fails. The failure names the first pair that was too close, with timestamps, the gap, and the number of short gaps. It constrains spacing only: `HasLogged()` still needs at least one match unless a count that admits zero is set, in either order.
- **`FakeLogCollector.DumpToTestOutputOnFailure()`** and **`DumpToTestOutputOnFailure(DumpVerbosity)`**, called in a test or a `[Before(Test)]` hook (needs the lifetime attribute):
  - When the test ends without passing (failed, timed out, or canceled; not skipped), every record captured since the call is written to its output, with its timestamp (UTC, from the collector's clock). A test that passes writes nothing.
  - The start point is the collector's latest record at the call, not a clock reading, so it is right with a fake clock; if the collector is cleared, every record is written.
  - A retried test arms again in each attempt, and the heading names the attempt.
  - Without the attribute it throws `InvalidOperationException` with the line to add.
- **`TestOutputLogCollectorBuilder.CreateTeedDiscarding(LogLevel minimumLevel = LogLevel.Trace)`**: an enabled `ILoggerFactory` that keeps no records and tees every record to the test report, for fixtures and long-lived hosts whose logs nobody asserts on.
- **`LogContractRenderer.Render(IEnumerable<LogDefinition>)`** (core, `LogAssertions.Render`): one deterministic line per definition, for example `1201 OrderProcessed Information "Order {OrderId} processed in {DurationMs} ms" OrderId,DurationMs`.
  - Placeholder names are in template order. Lines are ordered by event ID, then name, template, and level, and end in LF, with no header.
  - Templates are escaped to stay on one line.
  - Composed with `MatchesSnapshot()`, the log contract becomes a reviewed baseline.

### Changed

- **The built-in test-output tee** picks the test for each record when it is logged:
  - the test current at the log call;
  - otherwise the test current when the tee was built, while that test runs;
  - otherwise no test.
  With the lifetime attribute a test counts as running until its `[After(Test)]` hooks finish, and a record on the flow of a test that has ended is not teed either. Without the attribute the fallback ends when the owning test has a result. Records that reach no test are counted, and disposing the factory writes the count to the test current then. The tee is now registered so that the logging container disposes it.
- **Failure messages** of every assertion (`HasLogged()`, `HasNotLogged()`, `HasLoggedSequence()`, `HasLoggedOnly()`, `WillLog()`) show the last 50 captured records, after one line `(N earlier record(s) not shown)` when there are more. A long run's collector can hold thousands of records. The explicit dumps (`DumpTo`, `DumpToTestOutput`, `DumpToTestOutputOnFailure`) still write every record.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.77.0 to 1.80.0.
- **README and XML docs** (all three READMEs):
  - **Setup and upgrade:** a Setup section for the lifetime attribute and an upgrade table for 0.14.0.
  - **Background work:** uses `WillLog` instead of polling with `Eventually`, with a recipe for background work on a fake clock (start the assertion, advance the clock, then await it).
  - **Clocks:** each member that reads time says which clock: record timestamps come from the collector's clock, and `WillLog`'s timeout is real time.
  - **Shared hosts:** a table of where each record goes. A background loop keeps the context of the test that started it, so build and start a shared host inside `ExecutionContext.SuppressFlow()`: TUnit runs hooks such as `[Before(Class)]` and shared-fixture initialization on the flow of the first test that needs them.
  - **Private `[LoggerMessage]` methods:** matched by `WithEventId` / `WithEventName`, without making them `internal`.
  - **Corrected claims:**
    - disposing the factory does not stop capture;
    - `AssertAllAsync` needs `using LogAssertions.TUnit;`, and with exactly one failure rethrows that exception as is;
    - an empty sequence step is a no-op;
    - `WithScopeProperties` takes an `IReadOnlyDictionary`;
    - `WithProperty(key, null)` also matches a record without that key;
    - the failure-message sample now shows the real format;
    - the `AddTeedFakeLogging` remarks describe per-call routing, not a binding at configuration time.
  - **Other test frameworks:** adapters for them are not planned.

### Fixed

- **`WithProperty`, `WithProperty<T>`, and `WithMessageTemplate`** (on the chains and on `LogFilter`), **`Matching(LogDefinition)` / `MatchingCall`**, and **`LogDefinition.Capture`** threw `InvalidCastException` on a record whose state is not a key/value list (a custom `TState` passed to `ILogger.Log`). A single such record made every property assertion on the collector throw. Such a record now has no properties and no template, and a custom-state call can be captured as a definition.
- **`HasLogged().GetMatch()`** and **`GetMatches()`** inside `Assert.Multiple()` after a failed assertion: `GetMatches()` returned an empty list and `GetMatch()` threw `ArgumentOutOfRangeException`. Both now throw `InvalidOperationException`, whose message names the failure, and the scope still reports the original failure.

## [0.13.1] - 2026-11-02: discarding loggers return a scope

Patch release. `LogCollectorBuilder.CreateDiscarding` loggers now return a scope from `BeginScope`, as `NullLogger` and the other common loggers do.

### Fixed

- **`LogCollectorBuilder.CreateDiscarding`** loggers returned `null` from `BeginScope`. The `ILogger` contract allows that, but `NullLogger` and the common production loggers return a scope, so code that requires a scope instance passed in production and threw under a discarding logger. `BeginScope` now returns a shared scope whose disposal does nothing.

## [0.13.0] - 2026-11-01: wait for a log from background work, a discarding logger factory

Minor release. Event-driven waits return once background work has logged a matching record, without polling; `LogCollectorBuilder.CreateDiscarding` gives an enabled logger that keeps nothing; the sequence and `When` configurators take expression lambdas. One source-breaking edge (see Changed).

### Added

- **`FakeLogCollector.WaitForLogAsync(ILogRecordFilter filter, CancellationToken cancellationToken)`** waits until the collector holds a record that matches the filter and returns it. It is built on `FakeLogCollector.GetLogsAsync`, so it wakes on each new record, with no polling interval and no real-time delay; records logged before the call count. On cancellation the `OperationCanceledException` says how many records arrived and how many matched.
- **`FakeLogCollector.WaitForLogAsync(Func<FakeLogRecord, bool> predicate, CancellationToken cancellationToken)`** is the predicate form.
- **`FakeLogCollector.WaitForLogsAsync(ILogRecordFilter filter, int count, CancellationToken cancellationToken)`** waits for `count` matching records and returns them in the order they were logged.
- **`LogCollectorBuilder.CreateDiscarding(LogLevel minimumLevel = LogLevel.Trace)`** returns an `ILoggerFactory` whose loggers are enabled at `minimumLevel` and above but keep nothing, so code guarded by `logger.IsEnabled(...)` runs its logging branch under coverage without a collector that grows in a long-lived host. It replaces the discarding provider the README used to show.
- **`HasLoggedSequence().ThenAnyOrder(params Func<HasLoggedSequenceAssertion, HasLoggedSequenceAssertion>[])`** and **`When(bool, Func<TSelf, TSelf>)`** (on every `HasLogged` / `HasNotLogged` / `HasLoggedSequence` chain) take configurators that return the assertion, which is what an expression lambda such as `s => s.Containing("x", StringComparison.Ordinal)` does. Such lambdas now bind to these overloads, so the awaitable assertion they return is observed instead of discarded, and analyzers that require awaitables to be observed (Meziantou.Analyzer MA0134 from 3.0.318, Microsoft.VisualStudio.Threading.Analyzers VSTHRD110 from 18.12) no longer report every configurator. Statement-lambda configurators keep binding to the existing `Action` overloads, with the same semantics. A `ThenAnyOrder` call that mixes a statement lambda with expression lambdas binds as a whole to the `Action` overload, so its expression lambdas still discard their result; write every sub-step of such a call as an expression lambda.

### Changed

- **BREAKING:** `ThenAnyOrder()` with no argument no longer compiles; pass `Array.Empty<Action<HasLoggedSequenceAssertion>>()` instead. `ThenAnyOrder(null)` and `When(condition, null)` with a bare `null` need a cast to the `Action` or `Func` type to choose an overload. Calls that pass lambdas are unaffected.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.58.0 to 1.77.0, and **`Microsoft.Extensions.Diagnostics.Testing`** from 10.7.0 to 10.11.0 (`GetLogsAsync`, which the waits build on, needs 10.9.0 or later).
- **README:** waiting for a log from background work uses `WaitForLogAsync` instead of polling with `Eventually`; the `HasLoggedOnly` section frames the gate as an audit that is expected to fail the first time and points to counts; the snapshot section recommends a scrubber set and explains migrating from a hand-rolled renderer; `TUnit.Mocks.Logging` is compared with collector capture.

## [0.12.0] - 2026-07-11: gate a run on its log output

Minor release. Adds the assertion the rest of the DSL was missing: `HasLogged()` and friends assert that an expected record is present, while the new gate asserts that no unexpected one is. Additive; no existing API changed.

### Added

- **`Assert.That(collector).HasLoggedOnly(floor).Allowing(definitions)`** asserts that every captured record at or above `floor` carries the identity of an allowed `[LoggerMessage]` definition. Records below the floor are always permitted and are never enumerated, which is what makes the gate usable on a service whose Debug and Trace volume (heartbeats, request bodies) is large while its warning-and-above band is small enough to list. With no `Allowing(...)` call the gate is the clean-run check: nothing was logged at or above the floor at all. Because it keys on definition identity rather than rendered text, a reworded template cannot slip an unexpected record past it. Assert it once per test class or fixture (a TUnit `[After]` hook over the fixture's collector) rather than per test. When the collector's capture floor sits above the gate's floor the records it claims to inspect were never captured, so the gate fails as vacuous rather than passing for the wrong reason, matching the guard `HasNotLogged()` already had.
- **`MatchingAny(LogDefinition, params LogDefinition[])`** on the assertion chains, and **`LogFilter.MatchingAny(LogDefinition, params LogDefinition[])`** in the framework-agnostic core, filter to records carrying the identity of any of the given definitions. This covers one logical event that is emitted by more than one definition, such as a verbose form that attaches the exception and a terse form that folds the exception text into the message, selected at run time by a flag. There is deliberately no conjunction counterpart: a record carries exactly one identity, so requiring it to match two distinct definitions could never be satisfied.
- **`Step(LogDefinition)`** on `HasLoggedSequence()` adds a strictly-ordered typed step, so a flow reads as one call per event (`.Step(OrderReceived).Step(PaymentCaptured).Step(OrderShipped)`) instead of alternating `Matching(...)` and `Then()`. Further filters chain onto the step just opened.

### Changed

- Documented **where `[LoggerMessage]` definitions must live** to be assertable: `internal` (with `[InternalsVisibleTo]`) or `public`, and **not on a generic type**. Roslynator's `RCS1158` ignores private members, so a private definition on a generic base compiles until it is promoted to `internal` for typed capture, at which point the build breaks; hosting definitions in a non-generic `static partial class` resolves it and reads better at the capture site. Also documented that negative assertions gain the most from typed definitions (a substring `HasNotLogged()` silently passes once the wording drifts; an identity-keyed one cannot), and when to reach for a rendered `LogSnapshotRenderer` snapshot instead.

## [0.11.0] - 2026-07-11: typed assertions against log definitions

Minor release. A `[LoggerMessage]` definition (or any other log call) becomes a reusable assertion value: capture it once, then assert it was logged by identity instead of matching rendered message text. Wording edits to a template no longer break tests that assert intent; renaming a definition or changing its signature breaks the capture lambda at compile time. Binary-compatible and additive; one source-level compatibility note is listed under Changed. Built against TUnit 1.58; pin TUnit at or above that version when adopting.

### Added

- **`LogDefinition.Capture(Action<ILogger>)`** (core) invoked a logging delegate once against a private probe logger and returned the captured call shape: event ID (numeric ID plus name), level, message template, formatted placeholder values, and exception. The probe collects every level, so an `IsEnabled` gate inside generated logging code cannot suppress the capture. A lambda that logs zero or multiple records fails fast with an explanatory `ArgumentException`. Argument values in the capture lambda are throwaway; store definitions in `static readonly` fields.
- **`Matching(LogDefinition)`** on the `HasLogged()` / `HasNotLogged()` / `HasLoggedSequence()` chains filtered to records carrying the definition's identity: equal event ID, event name, and message template. Argument values and level are deliberately not part of identity: chain `WithProperty(...)` to pin placeholder values and `AtLevel(...)` when the level matters. Works for definitions behind wrapper methods (the record carries the generated Core's identity), definitions with generator-assigned event IDs, and definitions hosted in generic classes (close the generic in the capture lambda).
- **`MatchingCall(Action<ILogger>)`** on the same chains matched a log call exactly: the definition's identity plus every placeholder value (formatted strings, order-insensitive, culture-invariant) plus the exception (both absent, or same runtime type and equal message). The lambda is invoked once against the probe at chain-build time with the exact argument values expected.
- **`LogFilter.Matching(LogDefinition)`** and **`LogFilter.MatchingCall(LogDefinition)`** exposed the same matching as composable `ILogRecordFilter` factories for reuse via `WithFilter(...)` and `LogFilter.All` / `Any` / `Not`.

### Changed

- **`LogFilter.Matching(null!)`** call sites became ambiguous between the `Regex` and `LogDefinition` overloads; a null-literal argument needs a cast to pick one. Compiled code is unaffected.

## [0.10.1] - 2026-06-26: correct shared-host tee routing

Patch release. The built-in test-output tee now prefers the test resolved at emit time and uses the captured writer only as a per-test fallback, so a tee reused across many tests routes each test's records to its own report. No public API change.

### Fixed

- **`TestOutputLogCollectorBuilder.CreateTeed` and `FakeLoggingBuilderExtensions.AddTeedFakeLogging`** built-in tee preferred its construction-captured writer over the test resolved at emit time, so a tee built once and reused across tests (a host shared across many tests using the built-in tee) routed every test's records to the first test's report. It now prefers the emit-time test and falls back to the captured writer only when no test is current, so a background-thread record is still teed in the per-test case while a reused provider routes each test correctly.

## [0.10.0] - 2026-06-26: drop-free per-test test-output tee

Minor release. The built-in test-output tee now mirrors background-thread records to the per-test report instead of dropping them. No public API change; additive and behavior-improving. Built against TUnit 1.56; pin TUnit at or above that version when adopting so an older runtime does not mismatch.

### Changed

- **`TestOutputLogCollectorBuilder.CreateTeed` and `FakeLoggingBuilderExtensions.AddTeedFakeLogging`** built-in tee now binds to the owning test's output writer, captured when it is configured on the test's own thread, so a record logged on a background thread is mirrored to the per-test report rather than dropped. A logging host shared across many tests, where no single owning test can be captured, still passes its own correlation-aware tee provider and keeps emit-time resolution. No API change.
- Documented polling the collector with TUnit's `Eventually` / `WaitsFor` to assert on logs produced by background or pump-driven work, and that a previously hand-rolled `AddTeedFakeLogging` extension should be removed to avoid an ambiguous-call collision.

## [0.9.0] - 2026-06-15: ILoggingBuilder tee helpers with a pluggable tee provider

Minor release. Adds `ILoggingBuilder` extensions that wire a `FakeLogCollector` into a logging builder you already own, with a seam to plug in your own display or correlation provider. Additive; the existing API is unchanged.

### Added

- **`FakeLoggingBuilderExtensions.AddTeedFakeLogging(this ILoggingBuilder, FakeLogCollector, LogLevel, ILoggerProvider?)`** (in `LogAssertions.TUnit`) registers the capture provider, sets the builder's minimum level, records the capture floor so the vacuous-`HasNotLogged()` guard applies, and adds a tee provider: the supplied `teeProvider` when given, otherwise the built-in `TestOutputLoggerProvider`. Supplying a provider lets a host wire its own background-thread-correlating tee (for example TUnit's `CorrelatedTUnitLoggerProvider`) without this package taking a dependency on it. Use it when the self-contained `CreateTeed` tuple does not fit because the capture must live inside an existing builder, such as an ASP.NET Core test host.
- **`FakeLoggingBuilderExtensions.AddFakeLogging(this ILoggingBuilder, FakeLogCollector, LogLevel)`** registers the capture provider and capture floor without a tee, for builders that do not mirror to the test report.

### Changed

- **`TestOutputLogCollectorBuilder.CreateTeed`** now delegates to `AddTeedFakeLogging` internally, so the tuple-shaped and builder-shaped helpers share one wiring definition. Behavior is unchanged.

## [0.8.0] - 2026-06-14: capture-floor guard and live test-output tee

Minor release. Adds a guard against a vacuous below-floor `HasNotLogged()`, a live tee into the TUnit test report, and documentation for logging code under coverage. Additive.

### Added

- **`TestOutputLogCollectorBuilder.CreateTeed(LogLevel)`** (in `LogAssertions.TUnit`) returns the same wired `(factory, collector)` as `LogCollectorBuilder.Create`, plus a provider that mirrors each record to `TestContext.Current.Output` as it is logged, so a test's logs appear inline in the TUnit HTML report instead of an empty panel. Records logged on a background thread (where `TestContext.Current` does not flow) are still captured but not teed. Use the plain `LogCollectorBuilder.Create` for log-heavy soak tests where buffering every record in the per-test output is undesirable.

### Changed

- Added guidance not to use `NullLogger` (or a provider-less factory) for services whose log statements are guarded by `if (logger.IsEnabled(...))` under coverage: the guard then only ever takes its false branch and that branch's coverage silently drops. Includes a copy-pasteable enabled, non-capturing `DiscardingLoggerProvider`.
- Documented that chained `WithScopeProperty` filters match each key independently across all active scopes (not necessarily the same scope), with the single-scope and subset alternatives.
- Noted that `FakeLogCollector` grows without bound; scope it per test and never hold one in a shared `static readonly` field.
- Bumped `PackageValidationBaselineVersion` from `0.6.3` to `0.7.0` on both packages so ApiCompat strict-mode validates `0.8.0` against the most recently published baseline.

### Fixed

- **`HasNotLogged()` no longer passes vacuously below the capture floor.** `LogCollectorBuilder.Create(minimumLevel)` sets the floor on the logger factory, but the collector did not know it, so `HasNotLogged().AtLevel(Trace)` (or any level filter restricted to levels below the floor) passed for the wrong reason: nothing at that level was ever captured. The collector's floor is now recorded, and such an assertion fails with a message naming the floor and the level it targeted. Assertions at or above the floor, and collectors not built by `LogCollectorBuilder`, are unaffected.

## [0.7.0] - 2026-06-11: key-existence scope-property assertion

Minor release. Adds a key-only `WithScopeProperty(string key)` overload for asserting a scope property is present without asserting its value. Purely additive.

### Added

- **`WithScopeProperty(string key)`** on `LogFilter` and on the `HasLogged()` / `HasNotLogged()` chain asserts that a record carried a scope property at `key`, regardless of its value (a `null` value still counts as present). The existing two-argument overloads assert a value; this one asserts only presence. It covers the common case of a scope whose value is set at the production log site and is not visible to the test, such as a caller-info scope (`CallerFile` / `CallerLine` / `CallerMember` from `[CallerFilePath]` / `[CallerLineNumber]` / `[CallerMemberName]`). Pairs with `HasNotLogged().WithScopeProperty(key)` to assert a scope key was never attached.

### Changed

- README adds a **"Prefer structured matchers over substring matching"** guide under the migration section: a table mapping common `.Containing("...")` shapes to the structured matcher that is more resilient (`.WithProperty`, `.WithException<T>`, `.WithScopeProperty`, `.WithMessageTemplate`, `HasLoggedSequence`), with the rationale that substring matching couples a test to rendered message text that rots when a template is reworded.
- Bumped `PackageValidationBaselineVersion` from `0.6.1` to `0.6.3` on both packages so ApiCompat strict-mode validates `0.7.0` against the most recently published baseline. The new overload is recorded as an additive difference in `CompatibilitySuppressions.xml`.

## [0.6.3] - 2026-06-06: release notes sourced from the CHANGELOG

Tooling release. No library API or behavior change.

### Changed

- The release workflow now publishes the matching `CHANGELOG.md` section as the GitHub release body (`body_path`), so release notes carry the full hand-written detail instead of GitHub's auto-generated commit summary.

## [0.6.2] - 2026-06-05: documentation refresh

Documentation-only release. No API or behavior change.

### Changed

- Refreshed the README (plain-ASCII punctuation) and rewrote the shared `CONVENTIONS.md`: removed the version-history preamble so it reads as a conventions document, not a changelog.

## [0.6.1] - 2026-06-04: README roadmap and family-roster documentation

### Changed

- **README roadmap label corrected**: the "Possible v0.6.0+ (longer horizon, no commitment)" backlog heading was renamed to "Possible v0.7.0+" now that v0.6.0 has shipped.
- **README "Shipped in v0.6.0" section added**: documents the v0.6.0 surfaces (`WithoutException()`, the typed `WithProperty<T>` overloads, the typed `WithScopeProperty<T>` overloads) and the removal of the obsolete single-arg `WithExceptionMessage(string)`, matching the existing "Shipped in v0.5.0 / v0.4.0 / v0.3.0" entries.
- **README family roster completed**: the package-family enumerations in the root and adapter READMEs were brought to the full seven-package roster.

## [0.6.0] - 2026-06-02: WithoutException, typed property and scope filters, obsolete-overload removal

### BREAKING

- The single-arg `WithExceptionMessage(string substring)` overload (on `LogFilter` and on the `HasLoggedAssertion` / `HasNotLoggedAssertion` / `HasLoggedSequenceAssertion` chain), `[Obsolete]` since v0.4.0, has been removed. Append `, StringComparison.Ordinal` to existing call sites to keep the previous behavior, or pass a different comparison for case-insensitive / culture-aware matching. See `### Removed` below.

### Added

- **`LogFilter.WithoutException()`** and the matching **`WithoutException()`** chain method on `HasLoggedAssertion` / `HasNotLoggedAssertion` / `HasLoggedSequenceAssertion`: matched records whose `Exception` is `null`. The complement of `WithException()`. Lets a test assert the deliberate absence of an exception (for example a record logged at warning or error level with no exception object attached) without the `.Where(r => r.Exception is null)` escape hatch.
- **`LogFilter.WithScopeProperty<T>(string key, T value)`** and **`LogFilter.WithScopeProperty<T>(string key, Func<T, bool> predicate)`** plus the matching chain methods: typed scope-property filters. Scope values keep their runtime type, so the value form compares typed-to-typed via `EqualityComparer<T>.Default` and the predicate form receives the typed value; a scope value whose runtime type is not `T` never matches. Removes the object-boxing boilerplate of the existing object-typed overloads when the scope value is a known type such as `Guid` or `int`.
- **`LogFilter.WithProperty<T>(string key, T value)`** and **`LogFilter.WithProperty<T>(string key, Func<T, bool> predicate)`** (`where T : IParsable<T>`) plus the matching chain methods: typed structured-state filters. `FakeLogRecord` stores structured-state values as their formatted strings, so the stored string is parsed back to `T` via `IParsable<T>.TryParse` using `CultureInfo.InvariantCulture` before comparing (value form) or applying the predicate; an absent or non-parsable value never matches. Removes the manual `int.TryParse(...)` boilerplate at the call site. The `IParsable<T>` constraint keeps the round-trip reflection-free and AOT-safe.

### Changed

- **`TUnit`** / **`TUnit.Assertions`** / **`TUnit.Core`** dependency bumped `1.44.0` -> `1.48.6`. Taken for family lockstep; the sibling adapters are on the same pin.

### Removed

- **`LogFilter.WithExceptionMessage(string substring)`** and the matching single-arg `WithExceptionMessage(string)` chain method on `HasLoggedAssertion` / `HasNotLoggedAssertion` / `HasLoggedSequenceAssertion`: the implicit-`Ordinal` overloads, `[Obsolete]` since v0.4.0, are gone. The explicit-comparison overload `WithExceptionMessage(string substring, StringComparison comparison)` is unchanged. Migrate by appending `, StringComparison.Ordinal` to existing call sites. Removing a public member is a source-and-binary breaking change; see `### BREAKING` above.

## [0.5.0] - 2026-05-14: log snapshot renderer and rendering options

### Added

- **`LogAssertions.Render.LogSnapshotRenderer.Render(FakeLogCollector, LogSnapshotOptions?)`**: rendered every captured record as deterministic multi-line text suitable for snapshot comparison. Each record renders as a `[NN] level category "message"` header followed by optional indented `state:`, `scope:`, and `exception:` detail lines; records are separated by a single blank line; an empty collector renders as `string.Empty`. Lines are terminated with the literal LF byte (never `Environment.NewLine`) so a baseline committed on one OS stays valid for test runs on every other. Output is a stable, pin-able contract, unlike `LogAssertionRendering` whose output is explicitly *not* stable. The renderer emits captured text verbatim; volatile values are the snapshot layer's concern, composed via `SnapshotAssertions.Scrubbers` at the `MatchesSnapshot()` call site.
- **`LogAssertions.Render.LogSnapshotOptions`**: controlled rendering via `LevelStyle` (`Abbreviation` / `Full`), `CategoryStyle` (`LeafOnly` / `Full`), `ScopeStyle` (`Include` / `Exclude`), `ExceptionStyle` (`TypeAndMessage` / `StackTracePlaceholder` / `Full`). `LogSnapshotOptions.Default` exposed the all-default instance.
- **`LogAssertions.Render.LogLevelStyle`, `CategoryStyle`, `ScopeStyle`, `ExceptionStyle`**: enums backing the options above.

### Changed

- **Dependency refresh** to bring pins back into lockstep with the rest of the assertion family (`TimeAssertions` v0.4.0 moved the baseline forward on 2026-05-13):
  - `DotNetProjectFile.Analyzers` 1.13.1 -> 1.14.0
  - `Meziantou.Analyzer` 3.0.78 -> 3.0.84
  - `Microsoft.Extensions.Diagnostics.Testing` 10.5.0 -> 10.6.0
  - `Microsoft.SourceLink.GitHub` 10.0.203 -> 10.0.300
- **`README.md`**: added a "Pin the full log sequence as a snapshot" cookbook section showing the two-line `Assert.That(LogSnapshotRenderer.Render(collector)).MatchesSnapshot()` composition and the `LogSnapshotOptions` surface.

## [0.4.1] - 2026-05-12: dependency refresh and source-style ratchet

### Changed

- **Dependency refresh** to the family-lockstep versions:
  - `TUnit` / `TUnit.Assertions` / `TUnit.Core` 1.43.11 -> 1.44.0
  - `Microsoft.CodeAnalysis.BannedApiAnalyzers` 3.3.4 -> 4.14.0
  - `Meziantou.Analyzer` 3.0.72 -> 3.0.78
  - `SnapshotAssertions.TUnit` 0.2.0 -> 0.3.0
- **Production-code source style ratcheted** via `MeziantouAnalysisMode=all-warnings` for `src/` projects (path-conditional via the normalized `Replace('\\','/').Contains('/tests/')` predicate). Test projects retain Meziantou defaults. Findings surfaced and fixed at source: CRTP self-cast pattern centralized via an `Unsafe.As<TSelf>(this)` helper property; discrete-value equality comparisons modernized to pattern-matching form (`is 0`, `is SequenceStepKind.Simple`); trailing-`null` constructor arguments given explicit `AnyOrderSubSteps:` named-argument form; culture-sensitive string concatenations switched to `string.Create(CultureInfo.InvariantCulture, ...)`.
- **`BannedSymbols.txt`**: collapsed bare `#` comment lines into adjacent text-bearing lines so the file parses cleanly under the stricter `BannedApiAnalyzers` 4.x grammar.

## [0.4.0] - 2026-05-07: inner-exception filters, ThenAnyOrder, DumpVerbosity, banned-API enforcement

### Added

- **`LogFilter.WithInnerException<TInner>()` and `LogFilter.WithInnerExceptionMessage(string substring, StringComparison comparison)`**: matched records whose `Exception.InnerException` is assignable to `TInner` (or whose inner-exception message contains a substring under the supplied comparison). Walks one level only; designed for the gRPC / RPC pattern where a transport exception wraps the underlying domain exception once.
- **`LogFilter.WithExceptionMessage(string substring, StringComparison comparison)`** overload: explicit-comparison variant of the legacy `WithExceptionMessage(string)`. The single-arg overload is now `[Obsolete]` and removed in v0.6.0; see `### Deprecated` below.
- **`LogFilter.WithScopeProperties(IDictionary<string, object?>)`**: subset match across all active scopes for the record. Each key/value pair must match in some scope; different pairs may match in different scopes. The dictionary is snapshotted on construction; mutating the input afterwards does not affect the filter.
- **`DumpVerbosity` enum + `DumpTo(TextWriter, DumpVerbosity)` overload**: three levels: `Compact` (headlines only), `Default` (existing one-liner detail), `Verbose` (`Default` plus full exception `ToString()` including stack trace). The no-arg overload is unchanged (`Default`).
- **`HasLoggedAssertion.WithInnerException<TInner>()` and `WithInnerExceptionMessage(string substring, StringComparison comparison)`**: chain methods on `HasLoggedAssertion` / `HasNotLoggedAssertion` / `HasLoggedSequenceAssertion`. Compose with the existing `WithException<T>()` filter via the chain (no `LogFilter.All(...)` boilerplate needed).
- **`HasLoggedAssertion.WithExceptionMessage(string substring, StringComparison comparison)`**: chain-method overload on the same assertion classes; paired with the same overload on `LogFilter`.
- **`HasLoggedAssertion.WithScopeProperties(IDictionary<string, object?>)`**: chain method on the same assertion classes.
- **`FakeLogCollectorTUnitInspectionExtensions.DumpToTestOutput(DumpVerbosity)`** overload: the no-arg overload now delegates to this with `DumpVerbosity.Default`.
- **`HasLoggedSequence.ThenAnyOrder(params Action<HasLoggedSequenceAssertion>[])`**: concurrent step group. All sub-steps must match somewhere in the remaining records, but the order among them is unconstrained. Records that match no sub-step are skipped. Sub-steps are matched via backtracking, so an order-independent valid assignment is found if one exists: broad filters never starve more specific filters. Sub-step configurators must add filters only; calls to `Then()` or nested `ThenAnyOrder()` from within a configurator throw `InvalidOperationException`. The `Then()` chain still works for strictly-ordered next steps before / after a `ThenAnyOrder` group.
- **`Microsoft.CodeAnalysis.BannedApiAnalyzers`** wired into both `src/` projects with a shared `BannedSymbols.txt` at the repo root, codifying the no-reflection convention from `CONVENTIONS.md` as a build-time error (RS0030 + `TreatWarningsAsErrors=true`). Test projects do not reference the banned-symbols file so reflection-using helpers (e.g. `PublicApiGenerator`) stay usable in tests.

### Changed

- **Dependency refresh** to latest stable for every direct and analyzer dependency:
  - `TUnit` / `TUnit.Assertions` / `TUnit.Core` 1.43.2 -> 1.43.11
  - `Microsoft.Extensions.Diagnostics.Testing` 10.0.0 -> 10.5.0
  - `PublicApiGenerator` 11.4.6 -> 11.5.4
  - `Microsoft.Sbom.Targets` 3.0.1 -> 4.1.5
  - `Microsoft.SourceLink.GitHub` 8.0.0 -> 10.0.203
  - `DotNetProjectFile.Analyzers` 1.12.2 -> 1.13.1
  - `Meziantou.Analyzer` 2.0.219 -> 3.0.72
  - `Microsoft.VisualStudio.Threading.Analyzers` 17.13.61 -> 17.14.15
  - `Roslynator.Analyzers` 4.13.1 -> 4.15.0
  - `SonarAnalyzer.CSharp` 10.24.0.138807 -> 10.25.0.139117
- **`CONVENTIONS.md`** upgraded to v0.2: codified family-wide rules (trailing `CancellationToken ct = default` on every new async API, `Task.Delay(TimeSpan, TimeProvider, ct)` for polling loops, the 100/200/400/800/1000ms exponential schedule for time-based polls, the `# <Package> snapshot v<N>` header convention for `ToSnapshotString()`, TFM policy, and the "Verify is not promoted" stance).
- **`README.md`**: added a "Pair with" section cross-referencing `TimeAssertions.TUnit` and `SnapshotAssertions.TUnit`; added the `> **Scope:** Test projects only. Not intended for production code.` blockquote at the top of the per-package short README.

### Deprecated

- **`LogFilter.WithExceptionMessage(string substring)`** and the corresponding chain method on `HasLoggedAssertion`: single-arg overloads now carry `[Obsolete(error: false)]`. They default to `StringComparison.Ordinal` and delegate to the new explicit-comparison overload. Will be removed in v0.6.0 (two-minor cycle). Migrate by appending `, StringComparison.Ordinal` to existing call sites, or pick a different comparison if you want case-insensitive / culture-aware behavior.

## [0.3.0] - 2026-05-02: GetMatch/GetMatches terminators and DumpToTestOutput

### Added

- **`HasLoggedAssertion.GetMatch()` / `GetMatches()`**: value-returning terminators on the `HasLogged()` chain. Eliminated the duplicate `collector.Filter(...)` call after asserting: hand the matched record(s) directly to a follow-up TUnit assertion. `GetMatch()` requires the chain's count expectation to constrain the match count to exactly one (typically via `Once()` or `Exactly(1)`, but any terminator with both bounds equal to one is accepted, including `Between(1, 1)`); throws `InvalidOperationException` upfront for any other expectation. `GetMatches()` accepts any terminator and returns the matched records as a defensive `IReadOnlyList<FakeLogRecord>` snapshot captured at evaluation time.
- **`FakeLogCollectorTUnitInspectionExtensions.DumpToTestOutput()`**: TUnit-aware variant of the framework-agnostic `DumpTo(TextWriter)` that routes captured records to `TestContext.Current.Output.StandardOutput`. Eliminated the `using var sw = new StringWriter(); collector.DumpTo(sw); Console.WriteLine(sw)` boilerplate during test development. Throws `InvalidOperationException` with a clear diagnostic if called outside a TUnit test context.

### Changed

- **`TUnit`** dependency bumped `1.41.0` -> `1.43.2` (latest stable). Adds `TUnit.Core` as a direct `PackageReference` to `LogAssertions.TUnit` (needed for `TestContext.Current` in `DumpToTestOutput`). The published `LogAssertions.TUnit.nupkg` therefore declares `TUnit.Core 1.43.2` and `TUnit.Assertions 1.43.2` as direct dependencies; consumers who pin a lower TUnit version will see the standard NuGet upgrade prompt on install.
- **`README.md`**: added a "TUnit-native conveniences" section documenting `Because("reason")` (the correct reason-annotation API; `.WithMessage(...)` is a separate predicate-on-failure-message feature for negative-testing patterns), `Assert.Multiple()` aggregating failures from our chains, `[NotInParallel]` guidance (`FakeLogCollector` is instance-scoped: tests using `LogAssertions.TUnit` do NOT need `[NotInParallel]` for the collector itself), `Should()` interop (deferred pending the upstream `TUnit.Assertions.Should` package reaching stable), and a Troubleshooting section covering shorthand resolution failures on pre-0.2.2 versions, `LogCollectorBuilder` not found (missing `using LogAssertions;`), and `IDE0005` noise on per-file imports under strict-analysis projects.
- **`README.md`**: corrected v0.2.4 typos in the "Migrating from manual assertions" section: `InScope("RequestId", id)` -> `WithScopeProperty("RequestId", id)`, `WithExceptionOfType<TimeoutException>()` -> `WithException<TimeoutException>()`.

## [0.2.4] - 2026-05-02: README disposal and migration guidance

### Changed

- **`README.md`**: `GlobalUsings.cs` recommendation extended with `global using System;` so the first `.Containing(text, StringComparison.X)` call in a project that does not enable `<ImplicitUsings>` compiles without an extra per-file import.
- **`README.md`**: Quick Start gained a "Lifetime / disposal" paragraph clarifying what the `IDisposable` returned from `LogCollectorBuilder.Create()` owns. Disposing the `factory` stops new records from being captured but the records already gathered into the `collector` snapshot remain valid: the collector can be queried after the `using` block exits. Both block-form (`using (factory) { ... }`) and declaration-form (`using ILoggerFactory factory = ...`) are explicitly endorsed.
- **`README.md`**: new "Migrating from manual assertions" section with a side-by-side before / after pairing a manual `collector.GetSnapshot()` + LINQ filter + multiple separate assertions against one fluent chain, calling out the two non-obvious wins on top of readability (failure message renders the full captured-records snapshot; the same chain extends to scopes, structured properties, exception types, and combinator nodes without restructuring the test).

## [0.2.3] - 2026-05-01: README namespaces and terminator guidance

### Changed

- **`README.md`**: new "Namespaces" section explaining the asymmetric `using` situation: the assertion entry points (`HasLogged`, `HasLoggedOnce`, `AssertAllAsync`, ...) live in `TUnit.Assertions.Extensions` and auto-import via TUnit's mechanism, while `LogCollectorBuilder`, `LogFilter`, `ILogRecordFilter`, and the `FakeLogCollector` inspection extensions live in `LogAssertions` and require an explicit `using LogAssertions;`. Includes a recommended `GlobalUsings.cs` snippet that consolidates both for any consuming test project.
- **`README.md`**: `AssertAllAsync` cookbook example updated to use the v0.2.1 sync overload (`c => c.HasLogged()...`) as the primary form. The verbose `async c => await c.HasLogged()...` form is mentioned as a fallback for cases that mix non-assertion async work between checks.
- **`README.md`**: `.And` / `.Or` section rewritten. Confirms `.And` is useful for chaining a positive + negative invariant in one expression, and explicitly says `.Or` is rarely useful for log assertions (consider `MatchingAny(...)` over filters instead). Recommends `AssertAllAsync` for three-or-more conditions.
- **`README.md`**: `Never()` vs `HasNotLogged()` clarification added to the terminators section: prefer `HasNotLogged()` when "this should not happen" is the test's primary intent; use `.Never()` when an existing positive filter chain ends up needing a zero-count expectation.

## [0.2.2] - 2026-05-01: shorthand extensions moved to TUnit.Assertions.Extensions

### Changed

- **BREAKING:** **`HasLoggedShorthandExtensions`** (the `HasLoggedOnce`, `HasLoggedExactly`, `HasLoggedAtLeast`, `HasLoggedAtMost`, `HasLoggedBetween`, `HasLoggedNothing`, `HasLoggedWarningOrAbove`, `HasLoggedErrorOrAbove` entry points) moved from namespace `LogAssertions.TUnit` to namespace `TUnit.Assertions.Extensions`. The shipped assembly (`LogAssertions.TUnit.dll`), package ID, and method signatures are unchanged. Only the public namespace of the static class moved. Consumers that used the shorthands as the extension methods they were meant to be require no code change: the methods now resolve via TUnit's auto-imported `TUnit.Assertions.Extensions` namespace, so any file that already calls `HasLogged()` will also pick up `HasLoggedOnce()` etc. without changes. Migration for fully-qualified call sites: replace `LogAssertions.TUnit.HasLoggedShorthandExtensions.HasLoggedOnce(source)` with `TUnit.Assertions.Extensions.HasLoggedShorthandExtensions.HasLoggedOnce(source)`.

## [0.2.1] - 2026-05-01: sync AssertAllAsync overload

### Added

- **`AssertAllExtensions.AssertAllAsync`** new overload accepting `Func<IAssertionSource<TActual>, Assertion<FakeLogCollector>>` (sync return) instead of `Func<IAssertionSource<TActual>, Task>` (awaited delegate). Drops the `async` / `await` boilerplate from every entry. The compiler picks the right overload based on the lambda's return type: `Assertion<T>` for the new sync form, `Task` for the existing async form. Failure-aggregation semantics are identical between the two overloads. The existing overload remains for cases where the lambda needs to mix in non-assertion async work.

### Changed

- **`PackageValidationBaselineVersion`** pinned to `0.2.0` on both packages (was `0.1.0` for `LogAssertions.TUnit`; not previously set on `LogAssertions` because 0.2.0 was its first release). ApiCompat baseline checks now compare against the previous shipped version of each package.

## [0.2.0] - 2026-05-01: framework-agnostic core package and filter combinators

### Added

- **`LogAssertions`** new framework-agnostic core package, first published at 0.2.0. Contains `ILogRecordFilter`, the `LogFilter` factory, the four internal filter primitives (`PredicateFilter`, `AndFilter`, `OrFilter`, `NotFilter`), `LogAssertionRendering` (failure-snapshot rendering), `LogCollectorBuilder.Create`, and the `FakeLogCollector` inspection extensions (`Filter`, `CountMatching`, `DumpTo`). `LogAssertions.TUnit` now declares a transitive dependency on `LogAssertions`. Existing v0.1.0 consumers need no migration: `LogAssertions.TUnit` is still the package to install; `LogAssertions` comes transitively.
- **`ILogRecordFilter`** interface + **`LogFilter`** static factory: composable filter primitives. Every built-in chain method (`AtLevel`, `Containing`, etc.) creates one of these internally; users can build reusable filters and inject them via the new `WithFilter(ILogRecordFilter)` chain method.
- **`WithFilter`, `MatchingAny`, `MatchingAll`, `Not`**: combinator chain methods accepting `ILogRecordFilter` (or `params ILogRecordFilter[]`). The `LogFilter` factory exposes the same as `LogFilter.All`, `LogFilter.Any`, `LogFilter.Not`.
- **`AtAnyLevel(params LogLevel[])`**: matched any level in the supplied set.
- **`Matching(Regex)`**: regex match against the formatted message.
- **`ContainingAll(StringComparison, params string[])` and `ContainingAny(StringComparison, params string[])`**.
- **`WithException()` (parameterless: any non-null exception) and `WithException(Func<Exception, bool>)`** (predicate).
- **`WithEventIdInRange(int min, int max)`**: inclusive range match.
- **`WithLoggerName(string)`**: alias for `WithCategory`.
- **`NotContaining(string, StringComparison)`, `NotAtLevel(LogLevel)`, `ExcludingCategory(string)`, `ExcludingLevel(LogLevel)`**: negation shortcuts.
- **`When(bool condition, Action<TSelf> apply)`**: conditional sub-chain configuration for parameterised tests.
- **`HasLoggedOnce()`, `HasLoggedExactly(int)`, `HasLoggedAtLeast(int)`, `HasLoggedAtMost(int)`, `HasLoggedBetween(int, int)`, `HasLoggedNothing()`, `HasLoggedWarningOrAbove()`, `HasLoggedErrorOrAbove()`**: top-level shorthand entry points wrapping the equivalent `HasLogged()...X()` chain.
- **`AssertAllExtensions.AssertAllAsync(...)`**: batch terminator that runs N independent assertions against the same collector and aggregates failures into a single `AssertionException` (analogous to TUnit's `Assert.Multiple`, scoped to log assertions).
- **`LogCollectorBuilder.Create(LogLevel)`**: one-line factory returning a wired `(ILoggerFactory, FakeLogCollector)` tuple. Replaced the 3-4 lines of boilerplate every test would otherwise need.
- **`FakeLogCollector.Filter(params ILogRecordFilter[])`, `CountMatching(params ILogRecordFilter[])`, `DumpTo(TextWriter)`**: inspection extensions.
- **`LogAssertionRendering`**: public static class exposing the failure-snapshot rendering helpers (`AppendCapturedRecords`, `LevelAbbreviation`) so users can build their own diagnostic surfaces with the same format. Format itself is *not* stable (see README "Stability promise").

### Changed

- **BREAKING:** **`LogAssertionBase<TSelf>`** annotated `[EditorBrowsable(Never)]` and documented as not for external derivation. The CRTP + sealed-derived-classes pattern requires the type to remain `public` (C# does not allow public classes to inherit from internal classes), so this is the strongest signal we can send while keeping the source generator working. The README "Stability promise" section spells out which surfaces are stable vs implementation detail.

### Removed

- **BREAKING:** **`LogAssertionBase<TSelf>.AddPredicate(Func<FakeLogRecord, bool>, string)`**: removed. Replaced by `protected virtual void AddFilter(ILogRecordFilter)` as part of the internal refactor. Only matters for consumers that were deriving from `LogAssertionBase` (which was already documented as unsupported).

## [0.1.0] - 2026-05-01: initial release, log assertions for TUnit

### Added

- **`HasLogged()`**: positive assertion entry point on `FakeLogCollector`, defaults to "at least 1 matching record".
- **`HasNotLogged()`**: negative assertion entry point on `FakeLogCollector`, fixed at "zero matching records".
- **`HasLoggedSequence()`**: order-preserving sequence-matching entry point with `Then()` step terminator.
- **`AtLevel(LogLevel)`, `AtLevelOrAbove(LogLevel)`, `AtLevelOrBelow(LogLevel)`**: level filters chained on the assertion entry points.
- **`Containing(string, StringComparison)`** (comparison explicit by design), **`WithMessage(Func<string, bool>)`**, **`WithMessageTemplate(string)`** (matches the pre-substitution template via `Microsoft.Extensions.Logging`'s `{OriginalFormat}` entry): message filters.
- **`WithException<TException>()`, `WithExceptionMessage(string)`**: exception filters. (`WithExceptionMessage(string, StringComparison)` overload added in v0.4.0; legacy single-arg overload `[Obsolete]` until v0.6.0.)
- **`WithProperty(string key, string? value)`** (ordinal), **`WithProperty(string key, Func<string?, bool> predicate)`** (predicate over formatted value): structured-state filters.
- **`WithScope<TScope>()`** (by scope type), **`WithScopeProperty(string key, object? value)`** (`object.Equals` on scope-property value), **`WithScopeProperty(string key, Func<object?, bool> predicate)`**: scope filters. Recognizes dictionary scopes and `LoggerMessage.DefineScope` scopes; anonymous-object scopes intentionally not supported (would require reflection, breaking AOT).
- **`WithCategory(string)`, `WithEventId(int)`, `WithEventName(string)`**: identity filters.
- **`Where(Func<FakeLogRecord, bool>)`**: escape-hatch filter.
- **`Once()`, `Exactly(int)`, `AtLeast(int)`, `AtMost(int)`, `Between(int, int)`, `Never()`**: six terminators on `HasLogged()`.
- **Failure-message snapshot rendering** with 4-character level abbreviations matching the `Microsoft.Extensions.Logging` console formatter (`trce`, `dbug`, `info`, `warn`, `fail`, `crit`, `none`), indented `props:` line listing each record's structured properties (excluding the `{OriginalFormat}` entry, already implied by the message line), indented `scope:` line rendering each active scope's content as `key=value` pairs (or `ToString()` for opaque scopes), and indented `exception:` line with type name and message.
- **`.And` / `.Or`** chaining via TUnit's `Assertion<T>` base class.

[unreleased]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.20.0...HEAD
[0.20.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.19.0...v0.20.0
[0.20.0-preview.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.19.0...v0.20.0-preview.1
[0.19.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.18.0...v0.19.0
[0.18.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.17.0...v0.18.0
[0.17.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.16.0...v0.17.0
[0.16.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.15.1...v0.16.0
[0.15.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.15.0...v0.15.1
[0.15.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.14.1...v0.15.0
[0.14.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.14.0...v0.14.1
[0.14.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.13.1...v0.14.0
[0.13.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.13.0...v0.13.1
[0.13.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.12.0...v0.13.0
[0.12.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.11.0...v0.12.0
[0.11.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.10.1...v0.11.0
[0.10.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.10.0...v0.10.1
[0.10.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.9.0...v0.10.0
[0.9.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.6.3...v0.7.0
[0.6.3]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.6.2...v0.6.3
[0.6.2]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.6.1...v0.6.2
[0.6.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.4.1...v0.5.0
[0.4.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.2.4...v0.3.0
[0.2.4]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.2.3...v0.2.4
[0.2.3]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.2.2...v0.2.3
[0.2.2]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.2.1...v0.2.2
[0.2.1]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/JohnVerheij/LogAssertions.TUnit/releases/tag/v0.1.0
