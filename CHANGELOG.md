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

## [0.10.1] - 2026-12-25: failures keep the exception that caused them

### Changed

- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.92.1 to 1.95.10.

### Fixed

- **Every assertion** lost the exception of a source that threw, such as a delegate that returns the capture. The failure named only its type. It is now the inner exception of the failure, so the test output shows its message and stack trace.

## [0.10.0] - 2026-12-14: HasMeasurements, a capped captured dump

### Added

- **`HasMeasurements()`** on a **`MeasurementSet`** and an **`InstrumentCapture`**: passes when the set or capture holds at least one measurement, the positive counterpart of **`HasNoMeasurements()`**.

### Changed

- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.90.6 to 1.92.1.
- **`Microsoft.Extensions.Diagnostics.Testing`** minimum version raised from 11.0.1 to 11.1.0 on `net11.0`.
- The **`captured:`** dump under every metric failure lists at most 100 measurements, then **`... and N more`**, so a large capture no longer fills the failure with every line. **`MeasurementSet.Describe()`** is unchanged.

## [0.9.0] - 2026-12-09: typed tag values first in a failed exact match

### Changed

- **`HasEveryMeasurementTagged(tagKey, tagValue)`** with a `TagValue.Exactly(...)` value, on a `MeasurementSet` and an `InstrumentCapture`, now lists the values of the tag with their types (`values of process.id:` and `0 (Int32)` below it) right below the count of the measurements that break the rule, above their listing, so the type reads in the first lines of the failure. It listed them after the measurements: when 45 measurements break the rule, after the first 20 and `... and 25 more`. `HasTaggedMeasurement` already lists them above the captured measurements. A test that compares the whole failure text has to take the new order.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.90.2 to 1.90.6.
- **`MeasurementSet.Values`** builds its list on the first read and returns that same list on every read after it, also when the first reads come from several threads at once; it built a new list on each read.
- **`MeterCapture.InstrumentNames`** of a capture built with `Add` returns the names without copying them on each read; a list read earlier still stays as it was when an instrument is added later. A capture built with `AddAllInstruments()` still returns a copy, as its instruments keep arriving while it captures.

## [0.8.0] - 2026-12-02: every instrument of a meter, every measurement tagged with a value, exact tag types

### Added

- **`MeterCapture.AddAllInstruments()`** captures every instrument of the meter without naming each one: instruments of every value type (`byte`, `short`, `int`, `long`, `float`, `double`, `decimal`), the ones the meter has published and the ones it publishes later. It takes the place of a list of `Add` calls, so a budget such as `HasSeriesCountAtMost` on `Measurements` covers a new instrument without an edit to the test. `Contains(name)` holds every instrument the meter published, also one that recorded nothing, so `HasCounterTotal(name, 0)` fails, and `CounterTotal(name)` and the other reads by name throw `KeyNotFoundException`, for a name the meter never published. The indexer returns the capture of one instrument, the same one each time, for any name, so a wait can start before the code creates the instrument; its `WaitForAsync` counts that instrument only. `Measurements` keeps the arrival order across instruments, and `RecordObservable()` pulls every observable instrument of the meter. Call `InCurrentFlow()` before it. Calling `Add` after it, or it after `Add`, throws `InvalidOperationException`.
- **`MeterCapture.InstrumentNames`** returns the names of the instruments in the capture: those added, in the order they were added, or with `AddAllInstruments()` those the meter published.
- **`HasEveryMeasurementTagged(tagKey, tagValue)`** on a `MeasurementSet` and an `InstrumentCapture` asserts that every measurement carries the tag with the value, as in "every measurement carries `process.id` = 7". It fails on an empty set, and the failure lists the measurements that break the rule (the first 20). The value form takes precedence over the key-only form through `OverloadResolutionPriority`, which needs C# 13 or later: with an older `LangVersion`, a `string` or `null` value binds to the key-only form, so name the argument (`tagValue: "eu-1"`) or cast it to `object`.
- **`HasEveryMeasurementTagged(tagKey)`** on an `InstrumentCapture`, as on a `MeasurementSet`.
- **`MeasurementSet.EveryMeasurementCarriesTag(key, value)`** returns whether the set holds measurements and every one carries the tag with the value.
- **`TagValue.Exactly(value)`** is a tag value that matches only a tag of the same type and value, where a plain value compares by its invariant text: `TagValue.Exactly(7)` matches the `int` 7, not the string `"7"` or the `long` 7. It works wherever a tag value is matched (`Tagged`, each pair of the tuple form of `Tagged`, `HasTaggedMeasurement`, `HasEveryMeasurementTagged`, `HasMeasurementTagged`, `EveryMeasurementCarriesTag`), so exact and text matching mix per tag. A string matches by ordinal comparison, an array an array of the same type whose elements are equal one by one (an element that is itself an array, by reference), and `null` only a tag whose value is `null`. A failed exact match lists the values of the tag with their types, such as `7 (Int32)` and `"7"`.

### Changed

- **A wait still pending when a flow-scoped capture is disposed** now fails with `ObjectDisposedException`, where it never ended, as it does for the other captures.
- **`EveryMeasurementCarriesTag(key)`** throws `ArgumentNullException` for a `null` key on an empty set too, where it returned `false`; on a set with measurements it threw already.
- **`HasEveryMeasurementTagged(tagKey)`** on a `MeasurementSet` now lists the measurements without the tag (the first 20) in its failure, in place of "not all were", and says "it had no measurements" for an empty set.
- **An assertion on a `MeterCapture` that names an instrument not in the capture** now says "no instrument named X is in the capture" in place of "is bundled", and lists the instruments that are (or that the capture holds none, with the meter's name), so a misspelled name shows the real one.

## [0.7.0] - 2026-11-20: tag and series cardinality budgets

### Added

- **`HasTagCardinalityAtMost(tagKey, max)`** on an `InstrumentCapture` and a `MeasurementSet`, and **`HasTagCardinalityAtMost(instrumentName, tagKey, max)`** on a `MeterCapture`, assert that a tag has at most `max` distinct values: a budget that fails when a tag is fed from an unbounded source, such as an order id or a raw URL path in place of a route template. Measurements without the tag do not count, and values compare as invariant text, as `Tagged` compares them. The assertion fails when no measurement carries the tag, so a misspelled key or a capture that recorded nothing does not pass, and the failure lists the values (the first 20) above the captured measurements. A `max` below 1 throws `ArgumentOutOfRangeException`.
- **`HasSeriesCountAtMost(max)`** on an `InstrumentCapture` and a `MeasurementSet`, and **`HasSeriesCountAtMost(instrumentName, max)`** on a `MeterCapture`, assert that the measurements form at most `max` series. A series is a distinct combination of an instrument name and a tag set, what a metrics backend stores as one time series. The assertion fails when there are no measurements, and the failure lists the series (the first 20). A `max` below 1 throws `ArgumentOutOfRangeException`.
- **`MeasurementSet.DistinctTagValues(key)`** returns the distinct values of a tag as invariant text, in the order they were first captured.
- **`MeasurementSet.DistinctSeries()`** returns one entry per series, in the order each was first captured, written as a line of `ToSnapshotString()` without the value (`orders.placed {region=eu,tenant=a}`).

### Changed

- **README: the .NET 11 sample of `http.client.open_connections`.** On .NET 11 every `HttpClient` handler publishes its own `http.client.open_connections` and `http.client.active_requests` instruments on the one `System.Net.Http` meter, and a capture by name attaches to the first of them in the process, which in a test suite can be another test's client. The sample now gives the client a meter factory of the test's own and captures with that factory as the meter scope.
- **README: a comparison with `MetricCollector<T>`**, the capture Microsoft Learn recommends for metric tests: the same test written both ways, what the package adds, and when to stay with `MetricCollector<T>`. The README now also states that a flow-scoped capture uses its own `MeterListener` instead of `MetricCollector<T>`.

### Fixed

- **A tag whose value is an array** (`string[]`, `long[]`, or another sequence) read as its type name, `System.String[]`, so `Tagged(key, value)` and `HasTaggedMeasurement` matched any array of the same element type, and the failure dump, `Describe()` and `ToSnapshotString()` did not show the elements. Such a value now reads as its elements, `[a, b]`, each element by the rules of a single value, everywhere tag values are compared or written, including the new cardinality reads. A snapshot baseline with an array tag value has to be accepted again.

## [0.6.1] - 2026-11-17: ignored measurements of other flows in every failure message

### Changed

- **`MeasurementSet.Describe()`, and so every failure message, of a flow-scoped capture** (`InstrumentCapture.InCurrentFlow()`, `MeterCapture.InCurrentFlow()`) says how many measurements of other flows the capture ignored whenever there were any, on a last line after the measurements. Before, it said so only for an empty capture, so a capture that held its own measurement and ignored one of another flow failed with `but it was 1` and nothing on the other flow. `ToSnapshotString()` is unchanged: the count depends on what runs in parallel and stays out of baselines.

## [0.6.0] - 2026-11-16: flow-scoped single-instrument capture

### Added

- **`InstrumentCapture.InCurrentFlow()`** returns a capture of the same instrument that records only the measurements emitted in the async flow of the code that calls it, as `MeterCapture.InCurrentFlow()` does for a bundle, so a single-instrument capture of a static meter is isolated from tests running in parallel: `InstrumentCapture.OfName<long>(meter, "orders").InCurrentFlow()`. It works for every way an `InstrumentCapture` is created (`Of`, `OfObservable`, and the three `OfName` overloads) and attaches to every matching instrument, not the first one only. The capture it is called on is disposed, and what it recorded before the call is not carried over, so a test emitting in parallel while the capture is set up cannot make the call fail; it throws `InvalidOperationException` on a capture that is already flow-scoped.

### Fixed

- **`MeterCapture.InCurrentFlow().Add<T>(name)`** also enabled a same-named instrument of another value type on the captured meter (an observable `double` gauge next to a `long` counter), so every `RecordObservable()` ran that instrument's callback, and an exception there failed the pull. A flow-scoped capture now attaches only to instruments of `T`, as the capture without a flow scope does.

## [0.5.0] - 2026-11-15: flow-scoped capture, .NET 11, NaN and tolerance fixes

### Added

- **`MeterCapture.InCurrentFlow()`** makes a capture record only the measurements emitted in the async flow of the code that calls it, and in the flows started from it afterwards (after an `await`, in `Task.Run`, `Parallel.ForEachAsync`, `ThreadPool.QueueUserWorkItem` and timers). Call it right after `For` and before the first `Add`: `MeterCapture.For("MyCompany.Orders").InCurrentFlow().Add<long>("orders.placed")`. Capture by name is process-wide and a keyed `[NotInParallel]` does not keep out the tests that carry another key; a flow-scoped capture does, and it attaches to every matching instrument in the process instead of the first only, so a meter created per test is not missed. It does not record a capture created inside an awaited async method, in a constructor or in a `[Before(Test)]` / `[Before(Class)]` hook (the marker does not reach the test body), nor code that was already running before the capture was created, nor a thread started with `ExecutionContext.SuppressFlow()`. When such a capture is empty while other flows emitted to the same instruments, the failure message says so.
- **.NET 11 target.** Both packages target `net10.0;net11.0`; each target framework uses the `Microsoft.Extensions.Diagnostics.Testing` version of its own .NET release (10.11.0 and 11.0.0).

### Changed

- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.77.0 to 1.85.0: 1.83.0 is the first TUnit with a `net11.0` asset, and 1.85.0 keeps TUnit's OpenTelemetry and ASP.NET Core packages on OpenTelemetry 1.20.x for `net10.0`, so a project with one version for all its TUnit packages gets no .NET 11 packages there.
- **`HasAllSamplesInRange` and `HasSampleAverage`** now fail on a set with no samples, with a message that says so. They used to pass vacuously: nothing is in range of nothing, and the average of an empty set (reported as 0) matched an expected 0.
- **Failure messages.** Every assertion now has an expectation message, so the "Expected ..." line says what the assertion checks and the "but ..." line describes only what was found, instead of repeating the expectation. For example `HasMeasurementCount(2)` on a capture with one measurement now reads `Expected to have 2 measurement(s)` / `but it had 1` / the dump of the captured measurements. The sample assertions (`HasSamples`, `HasSamplesInAnyOrder`) show the expected samples on the "but" line. There is no API change.
- **README and XML documentation of capture isolation.** They now say that a keyed `[NotInParallel]` is not enough to isolate a test from a static meter (0.4.0 listed it as the remedy for that case) and put `InCurrentFlow()` first, then capture by `Meter` instance, a per-test `IMeterFactory` scope, a unique tag and an un-keyed `[NotInParallel]`.
- **Documentation.** The adapter README lists all 25 assertions and the family; the core README names the members of `MeterCapture` and `MeterInspector`; the READMEs state that values keep the unit of the instrument, that tag values compare as invariant text (a `null` tag value equals an empty string), that `HasCounterTotal` and `HasCounterTotalAtLeast` reject negative deltas while `HasUpDownCounterValue` does not, that an instrument that never existed reads as "nothing emitted" (check with `MeterInspector.IsPublished`), and that on .NET 11 the `http.client.open_connections` and `http.client.active_requests` metrics are observable instruments, so a capture of them needs `RecordObservable()`. The README sample that drives a capture with a fake clock now names the package that provides `FakeTimeProvider`, `Microsoft.Extensions.TimeProvider.Testing`.

### Fixed

- **`HasCounterTotal`, `HasCounterTotalAtLeast` and `HasUpDownCounterValue`** threw `OverflowException` when the values summed to something no `long` can hold (`NaN`, infinity, or a counter that recorded `long.MaxValue`). They now fail the assertion with a message that names the sum. `MeasurementSet.Total`, `InstrumentCapture.Total` and `MeterCapture.CounterTotal` still throw `OverflowException` for such a sum, now documented.
- **`InstrumentCapture.WaitForAsync`** on a disposed capture waited until its token was canceled, or forever without one. It now throws `ObjectDisposedException`, as every other read of a disposed capture does.
- **`MeasurementSet.SamplesEqual(expected, tolerance)`, `SamplesEquivalentTo(expected, tolerance)` and the tolerance assertions** matched a `NaN` sample against any expected value (the comparison was `difference > tolerance`, which is false for `NaN`), and an infinite sum, average or last value never matched the equal infinity in `HasSampleSum`, `HasSampleAverage` and `HasLastValue`. A `NaN` now never matches within a tolerance, and equal infinities match. This covers `HasSamples`, `HasSamplesInAnyOrder`, `HasSampleSum`, `HasSampleAverage` and `HasLastValue` with a tolerance.
- **`MeasurementSet.Describe()`, `ToSnapshotString()` and the failure messages** wrote a carriage return or line feed in an instrument name, tag key or tag value as it was, which split one measurement over several lines. It is now written as `\r` or `\n`, and a backslash as `\\`, so a snapshot tells a real line break from a backslash followed by `n`. Text without a line break or a backslash renders as before; a baseline with a backslash in a name or a tag value, such as a Windows path, has to be accepted again.
- **Failure messages of `HasMeasurementCount`, `HasNoMeasurements`, `HasLastValue`, `HasTaggedMeasurement` and `HasUpDownCounterValue`** read the count or value from one snapshot of the capture and listed the measurements from a second one, so a capture that kept receiving measurements could say `it had 3` above four lines. The claim and the listing now come from the same snapshot.
- **A tag value whose `ToString()` returns `null`** now compares as an empty string, as a `null` tag value does, so `Tagged(key, null)` and `Tagged(key, "")` match it; it matched neither.
- **`MeasurementSet.Tagged(key, value)`** threw `ArgumentNullException` for a null `key` only when the set was not empty. It now throws on an empty set too.

## [0.4.0] - 2026-11-01: the capture takes the clock; capture per Meter instance

Minor release. The clock moves from each instrument to the capture, a capture can target one `Meter` instance, and a clock or a meter passed as the meter scope now throws instead of capturing nothing. One breaking change: the clock parameter of `MeterCapture.Add` (see Upgrade).

### Added

- **`MeterCapture.For(string meterName, TimeProvider? timeProvider)`** and **`MeterCapture.For(string meterName, object? meterScope, TimeProvider? timeProvider)`** take the clock once for every instrument added to the capture. Until now `For(name, clock)` compiled to the scope overload, so the clock became the meter scope and the capture matched no meter.
- **`MeterCapture.For(Meter meter)`** and **`MeterCapture.For(Meter meter, TimeProvider? timeProvider)`** capture the instruments of that `Meter` instance only. Capture by name attaches to the first instrument in the process with that meter name, scope and instrument name, which can belong to a test running in parallel; capture by instance does not.
- **`InstrumentCapture.OfName<T>(Meter meter, string instrumentName, TimeProvider?)`** captures one instrument of that `Meter` instance.

### Changed

- **BREAKING:** **`MeterCapture.Add<T>(string)`** and **`MeterCapture.Add<T>(Instrument<T>)`** no longer take a `TimeProvider`; every instrument uses the capture's clock. Leaving the clock out of one `Add` no longer puts that instrument on the system clock, and analyzers that ask for a `TimeProvider` (such as Meziantou MA0166) no longer flag every `Add`.
- **`TUnit.Assertions`** and **`TUnit.Core`** minimum versions raised from 1.54.0 to 1.77.0.
- **`MeterCapture`** documentation (README and XML docs) now states that capture by meter name is process-wide and lists the ways to isolate a test: `MeterCapture.For(Meter)`, a per-test `IMeterFactory` passed as the scope, or a keyed `[NotInParallel]` for a static meter. The README previously said that each capture was isolated per test.
- **`TimeProvider` parameters** of `InstrumentCapture` and `MeterCapture`: the XML docs now say the clock stamps the measurements. They said it also drove waits, but `WaitForAsync` waits on a count and a cancellation token and never reads the clock.

### Fixed

- **`MeterCapture.For(string, object?)`** and **`InstrumentCapture.OfName<T>(object?, string, string, TimeProvider?)`** now throw `ArgumentException` when a `TimeProvider` or a `Meter` is passed as the meter scope, for example through a variable typed `object`. The capture previously matched no meter, and the empty result read as "the code emitted nothing". A meter whose `MeterOptions.Scope` really is a `TimeProvider` or a `Meter` (legal, but with no known use) is captured by instance with `MeterCapture.For(Meter)` or `InstrumentCapture.OfName<T>(Meter, ...)`.

**Upgrade:** move the clock from each `Add` to `For`: `MeterCapture.For(name, clock).Add<int>(a).Add<long>(b)`. A test that needs a different clock per instrument can capture that instrument with `InstrumentCapture.OfName<T>(..., clock)`. A literal `MeterCapture.For(null)` no longer compiles, because two overloads now take one reference-type argument; cast it to `string` or `Meter`.

## [0.3.0] - 2026-06-15: tolerance overloads on the value assertions

Minor release. Adds absolute-tolerance overloads to the value assertions, closing the asymmetry where the histogram aggregates (`HasSampleSum` / `HasSampleAverage`) accepted a tolerance but the value assertions compared doubles exactly. Purely additive; the `0.2.0` ApiCompat baseline is preserved.

### Added

- **`HasLastValue(double expected, double tolerance)`** on an `InstrumentCapture` asserts the most recent value within an absolute tolerance, the tolerant counterpart of `HasLastValue(double)` for gauges fed computed doubles (where `0.1 + 0.2 != 0.3` exact comparison flakes).
- **`HasSamples(IReadOnlyList<double> expected, double tolerance)`** and **`HasSamplesInAnyOrder(IReadOnlyList<double> expected, double tolerance)`** on a `MeasurementSet` assert the samples within an absolute per-sample tolerance, in order and order-independent respectively. The framework-agnostic core gains the matching `MeasurementSet.SamplesEqual(expected, tolerance)` / `SamplesEquivalentTo(expected, tolerance)` comparison primitives. Every tolerance overload rejects a non-finite or negative tolerance with `ArgumentOutOfRangeException`, so an invalid tolerance fails fast instead of silently matching everything (`NaN`) or nothing (negative).

### Changed

- **`MeasurementSet.Total`** now documents that the sum is rounded to a `long` with banker's rounding (round half to even), so a `Counter<double>` with a fractional total is evaluated as an integer. For an exact fractional total, compare `Sum` directly or use `HasSampleSum(expected, tolerance)`.

## [0.2.0] - 2026-06-12: capture meters created by an IMeterFactory

Minor release. Adds scope-aware capture so a meter created by an `IMeterFactory` (the standard ASP.NET Core DI metrics path) can be captured by name. Purely additive.

### Added

- **`InstrumentCapture.OfName<T>(object? meterScope, string meterName, string instrumentName, TimeProvider?)`** and **`MeterCapture.For(string meterName, object? meterScope)`** capture an instrument on a meter whose `Meter.Scope` equals `meterScope`. A meter created by an `IMeterFactory` carries the factory as its scope, so pass that factory to capture it; the existing no-scope overloads match only a meter created directly (`new Meter(name)`) and silently capture nothing from a factory-created one. The no-scope overloads now delegate to the scope-aware ones with a null scope, so existing behavior is unchanged. The by-reference `MeterCapture.Add(Instrument<T>)` now also requires the instrument's meter scope to match the bundle's scope (it already required the meter name to match), so an instrument from a same-named but differently-scoped meter is rejected.

## [0.1.0] - 2026-06-07: full assertion surface

The full surface: a queryable `MeasurementSet`, multi-instrument `MeterCapture`, meter-introspection
`MeterInspector`, baseline deltas, and the complete `Assert.That` assertion vocabulary across all three.

### Added

- **`MeasurementSet` (core):** an immutable, queryable set of captured measurements with counter-style
  (`Total`) and histogram-style (`Sum`/`Min`/`Max`/`Average`) aggregates, raw `Values`/`All`, ordered and
  order-insensitive sample comparisons, tag and instrument narrowing (`Tagged`/`ForInstrument`), range and
  tag predicates, and a deterministic `ToSnapshotString` projection.
- **`MeterCapture` (core):** a meter-wide bundle composed from per-instrument captures, built fluently
  with `For` + `Add`, queried per instrument or across all via `Measurements`, with `RecordObservable`
  for observable gauges.
- **`MeterInspector` (core):** discovers which instruments a meter publishes
  (`PublishedInstrumentNames`/`IsPublished`/`PublishesAll`) via a short-lived `MeterListener`.
- **`InstrumentCapture` (core):** expanded with `OfName`/`OfObservable` construction, `Total`/`LastValue`,
  tag queries (`Tagged`/`HasMeasurementTagged`), baseline deltas (`Snapshot`/`Since` + `MeasurementBaseline`),
  `RecordObservable`, and `WaitForAsync`.
- **`MetricsAssertions.TUnit` (adapter):** the full `Assert.That(...).Has*` vocabulary (counter and
  up-down-counter totals, measurement counts, emptiness, last value, histogram sum/average/range, exact and
  order-insensitive sample sets, and tag-consistency) over `InstrumentCapture`, `MeasurementSet`, and
  `MeterCapture`.
- **Failure diagnostics:** every assertion dumps the captured measurements (instrument, value, tags,
  timestamp) under the failure, so a mismatch shows what was actually recorded, not only the mismatched
  scalar.
- **Hardening:** tolerance arguments are validated (finite, non-negative), inverted range bounds are
  rejected, baselines are bound to their originating capture, duplicate `MeterCapture` instrument names
  dispose the prior capture, and unknown meter-capture instruments fail as assertions rather than throwing.

### Changed

- **BREAKING:** `InstrumentCapture.Measurements` now returns a `MeasurementSet` instead of
  `IReadOnlyList<CapturedMeasurement>`. Use `Measurements.All` for the underlying list, or the new query
  surface directly.

## [0.0.1] - 2026-06-07: foundation release

Foundation release. Reserves the package names and ships a real, minimal surface: single-instrument
capture and a first assertion. The full surface lands in 0.1.0.

### Added

- **`MetricsAssertions` (core):** `InstrumentCapture` captures the measurements a referenceable
  `Instrument<T>` records, built on the first-party `MetricCollector<T>` testing primitive.
  `Of<T>(Instrument<T>, TimeProvider?)` constructs a capture; `Measurements` is the projected
  snapshot and `Count` the measurement count. Each measurement is a `CapturedMeasurement`
  (instrument name, value projected to `double`, tags, timestamp).
- **`MetricsAssertions.TUnit` (adapter):** `Assert.That(capture).HasMeasurementCount(n)`, generated
  via TUnit's `[GenerateAssertion]` source generator.

[unreleased]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.10.1...HEAD
[0.10.1]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.10.0...v0.10.1
[0.10.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.9.0...v0.10.0
[0.9.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.6.1...v0.7.0
[0.6.1]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/compare/v0.0.1...v0.1.0
[0.0.1]: https://github.com/JohnVerheij/MetricsAssertions.TUnit/releases/tag/v0.0.1
