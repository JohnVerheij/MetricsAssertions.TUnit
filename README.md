# MetricsAssertions.TUnit

[![CI](https://github.com/JohnVerheij/MetricsAssertions.TUnit/actions/workflows/ci.yml/badge.svg)](https://github.com/JohnVerheij/MetricsAssertions.TUnit/actions/workflows/ci.yml)
[![CodeQL](https://github.com/JohnVerheij/MetricsAssertions.TUnit/actions/workflows/codeql.yml/badge.svg)](https://github.com/JohnVerheij/MetricsAssertions.TUnit/actions/workflows/codeql.yml)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/JohnVerheij/MetricsAssertions.TUnit/badge)](https://scorecard.dev/viewer/?uri=github.com/JohnVerheij/MetricsAssertions.TUnit)
[![OpenSSF Best Practices](https://www.bestpractices.dev/projects/16141/badge)](https://www.bestpractices.dev/projects/16141)
[![codecov](https://codecov.io/gh/JohnVerheij/MetricsAssertions.TUnit/branch/main/graph/badge.svg)](https://codecov.io/gh/JohnVerheij/MetricsAssertions.TUnit)
[![NuGet](https://img.shields.io/nuget/v/MetricsAssertions.TUnit.svg)](https://www.nuget.org/packages/MetricsAssertions.TUnit/)
[![Downloads](https://img.shields.io/nuget/dt/MetricsAssertions.TUnit.svg)](https://www.nuget.org/packages/MetricsAssertions.TUnit/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET](https://img.shields.io/badge/.NET-10.0%20%7C%2011.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet)

TUnit-native assertions over `System.Diagnostics.Metrics` instruments for .NET tests. Fluent entry points over TUnit's `Assert.That(...)` pipeline for asserting on captured measurements, with a framework-agnostic core (`MetricsAssertions`) underneath. Targets .NET 10 and .NET 11. AOT-compatible, trimmable, no runtime reflection in the assertion path. Capture is built on the first-party `MetricCollector` testing primitive (a flow-scoped capture and a capture of every instrument use their own `MeterListener`): no OpenTelemetry SDK or exporter pipeline.

> **Scope:** Test projects only. Not intended for production code.

> Part of the **[DotNetAssertions](https://dotnetassertions.dev)** family of assertion extensions for TUnit.

---

## Table of contents

- [Why this package](#why-this-package)
- [Compared with `MetricCollector<T>`](#compared-with-metriccollectort)
- [Install](#install)
- [Package layout](#package-layout)
- [Namespaces](#namespaces)
- [Quick start](#quick-start)
- [Entry points](#entry-points)
- [Every instrument of a meter](#every-instrument-of-a-meter)
- [Tag values: by text or by type](#tag-values-by-text-or-by-type)
- [Tag and series cardinality](#tag-and-series-cardinality)
- [Failure diagnostics](#failure-diagnostics)
- [Design notes](#design-notes)
- [Observable instruments and .NET 11](#observable-instruments-and-net-11)
- [Stability intent (pre-1.0)](#stability-intent-pre-10)
- [Roadmap](#roadmap)
- [Family compatibility](#family-compatibility)
- [Pair with](#pair-with)
- [Contributing](#contributing)
- [License](#license)

## Why this package

`System.Diagnostics.Metrics` (`Counter<T>`, `Histogram<T>`, `Gauge<T>`, and friends) is how modern .NET code emits metrics. A test wants to assert "the pipeline recorded two `orders.placed` measurements", "the counter total is 5", "a measurement carried `route = /orders`". The BCL ships the capture machinery (`MetricCollector<T>` in `Microsoft.Extensions.Diagnostics.Testing`), but asserting on it is manual: construct a collector, pull a measurement snapshot, then hand-roll the count-and-compare against `Assert`. Every project that does this re-invents the same capture-and-query helper.

`MetricsAssertions.TUnit` absorbs that boilerplate into a reusable capture type and a fluent assertion surface:

- A disposable, per-test `InstrumentCapture` that wraps `MetricCollector<T>` over an instrument and projects its measurements to a uniform `CapturedMeasurement` shape, exposed as a queryable `MeasurementSet`.
- A full TUnit `Assert.That(...).Has*` vocabulary over captures, measurement sets, and multi-instrument `MeterCapture` bundles, source-generated via `[GenerateAssertion]`.

The framework-agnostic `MetricsAssertions` core ships separately so non-TUnit consumers can reuse the capture and query surface.

## Compared with `MetricCollector<T>`

`MetricCollector<T>` (in `Microsoft.Extensions.Diagnostics.Testing`) is the capture Microsoft Learn recommends for testing metrics, and this package builds on it. It records the measurements of one instrument; the test reads a snapshot and checks it by hand:

```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

using var meter = new Meter("MyCompany.Orders");
var placed = meter.CreateCounter<long>("orders.placed");
using var collector = new MetricCollector<long>(placed);

var tenantA = new TagList { { "tenant", "a" } };
placed.Add(2, tenantA);
placed.Add(3, tenantA);

var snapshot = collector.GetMeasurementSnapshot();
await Assert.That(snapshot.Count).IsEqualTo(2);
await Assert.That(snapshot.Sum(m => m.Value)).IsEqualTo(5);
await Assert.That(snapshot.All(m => Equals(m.Tags["tenant"], "a"))).IsTrue();
```

The same test with this package:

```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;
using MetricsAssertions;

using var meter = new Meter("MyCompany.Orders");
var placed = meter.CreateCounter<long>("orders.placed");
using var capture = InstrumentCapture.Of(placed);

var tenantA = new TagList { { "tenant", "a" } };
placed.Add(2, tenantA);
placed.Add(3, tenantA);

await Assert.That(capture).HasMeasurementCount(2);
await Assert.That(capture).HasCounterTotal(5);
await Assert.That(capture.Tagged("tenant", "a")).HasMeasurementCount(2);
```

What the package adds:

- **Assertions with the evidence.** Every `Has*` assertion lists the captured measurements under its failure, where a check on the snapshot reports only the mismatched number.
- **A meter at a time.** `MeterCapture` bundles several instruments of a meter; `MetricCollector<T>` takes one instrument.
- **One query surface.** `MeasurementSet` gives totals, sums, averages, ordered and unordered samples (with a tolerance), tag narrowing, the delta since a baseline (`Snapshot` / `Since`), and [tag and series cardinality](#tag-and-series-cardinality), for every value type, because values are projected to `double`.
- **Isolation from tests running in parallel.** A capture by name attaches to the first matching instrument in the process, in both. `InCurrentFlow()` records only the async flow of the test, and capture by `Meter` instance or by meter scope keeps a same-named meter of another test out (see [Capture lifetime and isolation](#capture-lifetime-and-isolation)).

Stay with `MetricCollector<T>` when a test needs the typed value: a `long` above 2^53 or a `decimal` compared exactly, which a `double` cannot always hold (see [Values are projected to `double`](#values-are-projected-to-double)).

## Install

```bash
# TUnit consumers install the adapter; the core is pulled transitively:
dotnet add package MetricsAssertions.TUnit

# Framework-agnostic consumers (rare in test projects) can pull the core directly:
dotnet add package MetricsAssertions
```

**Requirements:** TUnit 1.95.10 or later, .NET 10 or .NET 11. AOT-compatible, trimmable.

## Package layout

| Package | Purpose | Depends on |
|---|---|---|
| [`MetricsAssertions`](https://www.nuget.org/packages/MetricsAssertions/) | Framework-agnostic core: the `InstrumentCapture` / `MeterCapture` capture types, the queryable `MeasurementSet`, `MeterInspector`, and the `CapturedMeasurement` record | `Microsoft.Extensions.Diagnostics.Testing` |
| [`MetricsAssertions.TUnit`](https://www.nuget.org/packages/MetricsAssertions.TUnit/) | TUnit adapter: fluent `Assert.That(...)` assertions over captures, measurement sets, and meter bundles | `MetricsAssertions` + `TUnit.Assertions` + `TUnit.Core` |

Install `MetricsAssertions.TUnit` for TUnit test projects; `MetricsAssertions` comes transitively.

## Namespaces

| Type / member | Namespace | Auto-imported? |
|---|---|---|
| Fluent entry points (`HasCounterTotal`, `HasMeasurementCount`, ...) | `TUnit.Assertions.Extensions` | Yes (TUnit auto-imports) |
| Core types (`InstrumentCapture`, `MeasurementSet`, `MeterCapture`, `MeterInspector`, `CapturedMeasurement`) | `MetricsAssertions` | No - needs `using MetricsAssertions;` |

A `GlobalUsings.cs` in your test project:

```csharp
global using MetricsAssertions;
```

makes the core namespace available everywhere. The fluent entry points are auto-imported via `TUnit.Assertions.Extensions`, so they need no `using` of their own.

## Quick start

```csharp
using System.Diagnostics.Metrics;
using MetricsAssertions;

using var meter = new Meter("MyCompany.Orders");
var placed = meter.CreateCounter<long>("orders.placed");

// Capture the instrument's measurements for the duration of a test.
using var capture = InstrumentCapture.Of(placed);

placed.Add(2);
placed.Add(3);

await Assert.That(capture).HasCounterTotal(5);
await Assert.That(capture).HasMeasurementCount(2);
```

`InstrumentCapture.Of(instrument)` wraps a `MetricCollector<T>` over the instrument and collects every measurement it records. Create one per test with `using`; disposing it releases the collector.

### A workflow, end to end

A test that runs a piece of code and checks the counter and the histogram it records, on a fake clock (`FakeTimeProvider` comes from the separate `Microsoft.Extensions.TimeProvider.Testing` package):

```csharp
using System.Diagnostics.Metrics;
using MetricsAssertions;
using Microsoft.Extensions.Time.Testing;

[Test]
public async Task PlacingAnOrder_CountsItAndRecordsTheLatency()
{
    var clock = new FakeTimeProvider();
    using var meter = new Meter("MyCompany.Orders");      // the meter the code under test receives
    var orders = new OrderService(meter, clock);

    // One capture for the meter instance; the clock applies to every instrument added to it.
    using var capture = MeterCapture.For(meter, clock)
        .Add<long>("orders.placed")
        .Add<double>("orders.latency");

    await orders.PlaceAsync("A-1");

    await Assert.That(capture).HasCounterTotal("orders.placed", 1);
    await Assert.That(capture).HasMeasurementCount("orders.latency", 1);
    await Assert.That(capture["orders.latency"].Measurements).HasAllSamplesInRange(0, 500);
}
```

`MeterCapture.For(meter, ...)` captures that `Meter` instance only, so a test running in parallel with its own `Meter("MyCompany.Orders")` doesn't end up in this capture. See [Capture lifetime and isolation](#capture-lifetime-and-isolation) for meters the test doesn't own, such as a static meter of the code under test.

## Entry points

Assertions on `Assert.That(capture)` where `capture` is an `InstrumentCapture`:

| Assertion | Description |
|---|---|
| `HasCounterTotal(n)` | The net total of the captured values equals `n`. |
| `HasCounterTotalAtLeast(n)` | The net total is at least `n`. |
| `HasUpDownCounterValue(n)` | The net up-down-counter value equals `n`. |
| `HasMeasurementCount(n)` | Exactly `n` measurements were captured. |
| `HasNoMeasurements()` / `HasMeasurements()` *(v0.10.0+)* | No measurements were captured / at least one was. |
| `HasLastValue(v)` / `HasLastValue(v, tolerance)` | The most recently captured value equals `v` (exactly, or within an absolute tolerance for computed doubles). |
| `HasTaggedMeasurement(key, value)` | At least one measurement carries the tag `key = value`. The value compares by its invariant text; `TagValue.Exactly(value)` *(v0.8.0+)* compares the type too (see [Tag values](#tag-values-by-text-or-by-type)). |
| `HasEveryMeasurementTagged(key)` / `HasEveryMeasurementTagged(key, value)` *(v0.8.0+)* | Every measurement carries a tag with the key / the tag `key = value`. Fails when nothing was captured, and lists the measurements that break the rule. |
| `HasTagCardinalityAtMost(key, max)` *(v0.7.0+)* | The tag `key` has at most `max` distinct values. Fails when no measurement carries the tag. See [Tag and series cardinality](#tag-and-series-cardinality). |
| `HasSeriesCountAtMost(max)` *(v0.7.0+)* | The measurements form at most `max` series (distinct tag sets). Fails when nothing was captured. |

Assertions on `Assert.That(set)` where `set` is a `MeasurementSet` (e.g. `capture.Measurements`, `capture.Tagged(...)`, `capture.Since(...)`):

| Assertion | Description |
|---|---|
| `HasCounterTotal(n)` / `HasCounterTotalAtLeast(n)` | The net total equals / is at least `n`. |
| `HasMeasurementCount(n)` / `HasNoMeasurements()` / `HasMeasurements()` *(v0.10.0+)* | The set holds exactly `n` measurements / is empty / is not empty. |
| `HasSampleSum(v, tolerance?)` / `HasSampleAverage(v, tolerance?)` | The histogram sample sum / mean equals `v` within an optional tolerance. `HasSampleAverage` fails on an empty set (the average of nothing is undefined). |
| `HasAllSamplesInRange(min, max)` | Every sample lies within the inclusive range. Fails on an empty set. |
| `HasSamples(...)` / `HasSamplesInAnyOrder(...)` | The samples equal the expected values, in order / in any order. A `(IReadOnlyList<double> expected, double tolerance)` overload of each compares within an absolute per-sample tolerance. |
| `HasEveryMeasurementTagged(key)` / `HasEveryMeasurementTagged(key, value)` *(value form v0.8.0+)* | Every measurement carries a tag with the key / the tag `key = value`, as in "every measurement carries `process.id` = 7". Fails on an empty set, and lists the measurements that break the rule (since 0.8.0). |
| `HasTaggedMeasurement(key, value)` | At least one measurement carries the tag `key = value`. |
| `HasTagCardinalityAtMost(key, max)` *(v0.7.0+)* | The tag `key` has at most `max` distinct values. Fails when no measurement carries the tag. |
| `HasSeriesCountAtMost(max)` *(v0.7.0+)* | The set holds at most `max` series (distinct combinations of instrument name and tag set). Fails on an empty set. |

Assertions on `Assert.That(meter)` where `meter` is a multi-instrument `MeterCapture`, addressing one bundled instrument by name:

| Assertion | Description |
|---|---|
| `HasCounterTotal(name, n)` / `HasUpDownCounterValue(name, n)` | The named counter's net total / value equals `n`. |
| `HasMeasurementCount(name, n)` | The named instrument captured exactly `n` measurements. |
| `HasTaggedMeasurement(name, key, value)` | The named instrument has a measurement tagged `key = value`. |
| `HasTagCardinalityAtMost(name, key, max)` / `HasSeriesCountAtMost(name, max)` *(v0.7.0+)* | The tag `key` of the named instrument has at most `max` distinct values / the named instrument's measurements form at most `max` series. Each fails when there is nothing to count. |

The `MetricsAssertions` core exposes the capture and query surface for reading measurements without an assertion:

| Member | Description |
|---|---|
| `InstrumentCapture.Of<T>` / `OfObservable<T>` / `OfName<T>` | Captures a referenceable, observable, or by-name instrument via `MetricCollector<T>`. |
| `InstrumentCapture.OfName<T>(meterScope, ...)` / `MeterCapture.For(name, meterScope)` *(v0.2.0+)* | Capture a meter created by an `IMeterFactory` (the ASP.NET Core DI metrics path): pass the factory as `meterScope`. The no-scope overloads match only a directly-created meter (`new Meter(name)`) and would capture nothing from a factory-created one. |
| `InstrumentCapture.Measurements` | The captured measurements as a queryable `MeasurementSet`. |
| `InstrumentCapture.Total` / `Count` / `LastValue` / `Tagged` / `HasMeasurementTagged` | Convenience reads over the capture. |
| `InstrumentCapture.Snapshot` / `Since` | Take a `MeasurementBaseline` and query only the measurements recorded after it (an action's delta). |
| `InstrumentCapture.RecordObservable` / `WaitForAsync` | Pull observable-gauge values; await a measurement count. |
| `MeasurementSet` | An immutable, queryable set: `Total`/`Sum`/`Min`/`Max`/`Average`/`Values`, `Tagged`/`ForInstrument`, sample comparisons, and `ToSnapshotString`. |
| `MeasurementSet.EveryMeasurementCarriesTag(key)` / `EveryMeasurementCarriesTag(key, value)` *(value form v0.8.0+)* | Whether the set holds measurements and every one carries the tag / the tag with the value. |
| `TagValue.Exactly(value)` *(v0.8.0+)* | A tag value that matches only a tag of the same type and value, wherever a tag value is matched. |
| `MeasurementSet.DistinctTagValues(key)` / `DistinctSeries()` *(v0.7.0+)* | The distinct values of a tag, as invariant text, and the distinct series, each in the order first captured. |
| `MeterCapture.For` + `Add` | Build a meter-wide bundle and query per instrument or across all via `Measurements`. |
| `MeterCapture.AddAllInstruments()` *(v0.8.0+)* | Capture every instrument of the meter, of any value type, also one it publishes later, in place of a list of `Add` calls. See [Every instrument of a meter](#every-instrument-of-a-meter). |
| `MeterCapture[name]` / `Contains(name)` / `InstrumentNames` *(names v0.8.0+)* | The `InstrumentCapture` of an instrument in the capture, whether one is, and the names of all of them. |
| `MeterCapture.CounterTotal(name)` / `Samples(name)` / `MeasurementCount(name)` / `HasMeasurementTagged(name, key, value)` | Per-instrument reads without an assertion. |
| `MeterCapture.Measurements` / `RecordObservable()` | Every measurement across the bundle as one `MeasurementSet`; pull the values of the bundled observable instruments. |
| `MeterCapture.InCurrentFlow()` | Record only the measurements emitted in the async flow of the test that calls it, even from a static meter. See [Capture lifetime and isolation](#capture-lifetime-and-isolation). |
| `InstrumentCapture.InCurrentFlow()` *(v0.6.0+)* | The same for one instrument: returns a flow-scoped capture of the instrument and disposes the one it is called on. |
| `MeterCapture.For(name, clock)` / `For(name, meterScope, clock)` *(v0.4.0+)* | Set the clock once for every bundled instrument; `Add` takes no clock. |
| `MeterCapture.For(meter)` / `InstrumentCapture.OfName<T>(meter, name)` *(v0.4.0+)* | Capture one `Meter` instance only, so a same-named meter of a test running in parallel is not captured. |
| `MeterInspector` | Discover a meter's published instruments (`PublishedInstrumentNames` / `IsPublished` / `PublishesAll`). |
| `CapturedMeasurement` | A captured measurement: instrument name, value projected to `double`, tags, and timestamp. |

## Every instrument of a meter

*(v0.8.0+)* `AddAllInstruments()` captures every instrument of the meter without naming each one:

```csharp
using System.Diagnostics.Metrics;
using MetricsAssertions;

using var meter = new Meter("MyCompany.Orders");
var orders = new OrderService(meter, TimeProvider.System);

// Every instrument of the meter, also one the code creates later, in the flow of this test.
using var capture = MeterCapture.For(meter).InCurrentFlow().AddAllInstruments();

await orders.PlaceAsync("A-1");

await Assert.That(capture).HasCounterTotal("orders.placed", 1);
await Assert.That(capture).HasCounterTotal("orders.failed", 0);
await Assert.That(capture.Measurements).HasEveryMeasurementTagged("tenant", "eu-1");
await Assert.That(capture.Measurements).HasSeriesCountAtMost(10);
```

- It records instruments of every value type (`byte`, `short`, `int`, `long`, `float`, `double`, `decimal`), the ones the meter has published and the ones it publishes later. A budget such as `HasSeriesCountAtMost` on `capture.Measurements` covers an instrument added to the code without an edit to the test.
- `Contains(name)` and `InstrumentNames` hold every instrument the meter published, also one that recorded nothing. A zero total therefore passes only for a real instrument: `HasCounterTotal("orders.failed", 0)` fails when the meter never published `orders.failed`, and the failure lists the names it did publish; the reads by name (`CounterTotal(name)` and the like) throw `KeyNotFoundException` for it. Captured by meter name, the names are those of every meter with the name and scope in the process, also under `InCurrentFlow()`; capture the `Meter` instance to hold only its own.
- `capture[name]` returns the capture of one instrument, the same one each time, so `Snapshot()` and `Since()` pair up, and its `WaitForAsync(n)` counts that instrument only. It has one for any name, also before the meter publishes the instrument, so a wait can start before the code under test creates it; for a name the meter never publishes it reads as empty. Two instruments of one name with different value types are kept under that one name.
- `Measurements` keeps the arrival order across instruments. `RecordObservable()`, on the capture or on one of its instruments, pulls every observable instrument of the meter.
- It takes the place of `Add`: calling `Add` after it, or it after `Add`, throws `InvalidOperationException`. Call `InCurrentFlow()` before it.
- Like a flow-scoped capture, it attaches to every matching instrument in the process. By meter name, that is every meter with the name and scope, so scope it with `InCurrentFlow()` or capture the `Meter` instance (see [Capture lifetime and isolation](#capture-lifetime-and-isolation)).

## Tag values: by text or by type

A tag value compares by its invariant text, so the `int` 7, the `long` 7 and the string `"7"` all match `7`. Where the type is part of the contract (an exporter writes an `int` tag as a number and a string tag as a string), pass *(v0.8.0+)* `TagValue.Exactly(value)`: it matches only a tag of the same type and value.

```csharp
await Assert.That(capture.Measurements).HasEveryMeasurementTagged("process.id", TagValue.Exactly(7));

// Exact and text matching mix per tag.
await Assert.That(capture.Measurements.Tagged(("process.name", "calib-7"), ("process.id", TagValue.Exactly(7))))
    .HasMeasurementCount(1);
```

`TagValue.Exactly` works wherever a tag value is matched: `Tagged`, `HasTaggedMeasurement`, `HasEveryMeasurementTagged`, `HasMeasurementTagged` and `EveryMeasurementCarriesTag`. A string matches by ordinal comparison, an array an array of the same type whose elements are equal one by one (an element that is itself an array, by reference), and `null` only a tag whose value is `null`. The listings show a tag by its text, so a failed exact match also lists the values of the tag with their types. For `HasEveryMeasurementTagged` they come right below the count, above the listing, so the type reads in the first lines however many measurements follow *(v0.9.0+)*; `HasTaggedMeasurement` and `HasMeasurementTagged` list them above the captured measurements:

```
Expected to have every measurement tagged process.id=7 (Int32)
but 1 of 2 were not
  values of process.id:
    7 (Int32)
    "7"
  measurements not tagged so:
    process.pings = 1 {process.id=7} @ 2026-12-01T19:30:00.0000000+00:00
  captured:
    process.pings = 1 {process.id=7} @ 2026-12-01T19:30:00.0000000+00:00
    process.pings = 1 {process.id=7} @ 2026-12-01T19:30:00.0000000+00:00
```

The value form `HasEveryMeasurementTagged(tagKey, tagValue)` takes precedence over the key-only form through `OverloadResolutionPriority`, which needs C# 13 or later (the default from .NET 9 on). With an older `LangVersion`, a `string` or `null` value binds to the key-only form, which then checks the key alone: name the argument (`tagValue: "eu-1"`) or cast it (`(object)"eu-1"`), which keeps the text match, or pass `TagValue.Exactly(...)` for an exact one.

## Tag and series cardinality

A metrics backend stores one time series per distinct tag set of an instrument. A tag fed from an unbounded source, such as an order id, a user id or a raw URL path in place of a route template, makes the number of series grow with the traffic, and with it the memory and the cost of the backend. A test can put a budget on both:

```csharp
using System.Diagnostics.Metrics;
using MetricsAssertions;

using var meter = new Meter("MyCompany.Orders");
var orders = new OrderService(meter, TimeProvider.System);
using var capture = MeterCapture.For(meter).Add<long>("orders.placed");

for (var i = 0; i < 5; i++)
    await orders.PlaceAsync($"A-{i}");

// Tenants are a closed set, and each tenant has at most two statuses.
await Assert.That(capture).HasTagCardinalityAtMost("orders.placed", "tenant", 3);
await Assert.That(capture).HasSeriesCountAtMost("orders.placed", 6);
```

- `HasTagCardinalityAtMost(key, max)` counts the distinct values of one tag. Measurements without the tag do not count.
- `HasSeriesCountAtMost(max)` counts the series: the distinct tag sets of the instrument (on a `MeasurementSet` that spans instruments, the distinct combinations of instrument name and tag set). The order of the tags does not matter, and a measurement without a tag is in another series than one with it.
- Both fail when there is nothing to count: no measurement carries the tag, or nothing was captured. A misspelled tag key or an instrument that emitted nothing does not pass.
- Values compare as invariant text, as `Tagged` compares them: the `int` 200 and the string `"200"` are one value, a `null` value is the empty string, and an array value (`string[]`, `long[]`) reads as its elements, `[a, b]`.
- The failure lists the values or the series above the captured measurements; after 20 entries it says how many more there are (`... and 30 more`). The `captured:` dump under every failure lists at most 100 measurements the same way *(v0.10.0+)*.

If the service puts the order id in the `tenant` tag, the first assertion fails with:

```
Expected to have at most 3 distinct value(s) of tag tenant for orders.placed
but it had 5
  values:
    "A-0"
    "A-1"
    "A-2"
    "A-3"
    "A-4"
  captured:
    orders.placed = 1 {status=placed,tenant=A-0} @ 2026-11-19T19:30:00.0000000+00:00
    orders.placed = 1 {status=placed,tenant=A-1} @ 2026-11-19T19:30:00.0000000+00:00
    orders.placed = 1 {status=placed,tenant=A-2} @ 2026-11-19T19:30:00.0000000+00:00
    orders.placed = 1 {status=placed,tenant=A-3} @ 2026-11-19T19:30:00.0000000+00:00
    orders.placed = 1 {status=placed,tenant=A-4} @ 2026-11-19T19:30:00.0000000+00:00
```

Without an assertion, `MeasurementSet.DistinctTagValues(key)` and `DistinctSeries()` return the values and the series in the order they were first captured. For an exact list, use TUnit's collection assertions on them:

```csharp
await Assert.That(capture.Measurements.DistinctTagValues("tenant")).IsEquivalentTo(new[] { "eu-1", "eu-2" });
```

## Failure diagnostics

Every assertion dumps the captured measurements (instrument, value, tags, timestamp) under the failure, so a mismatch shows what was actually recorded rather than only the mismatched scalar. The "Expected" line names what the assertion checks; the "but" line describes only the actual value:

```
Expected to have 2 measurement(s)
but it had 1
  captured:
    orders.placed = 3 {route=/orders} @ 2026-06-07T10:15:00.0000000+00:00

at Assert.That(capture).HasMeasurementCount(2)
```

When a [flow-scoped capture](#capture-lifetime-and-isolation) ignored measurements that other tests emitted to the same instruments, the dump says how many: on a last line after the measurements, or, when the capture holds none, in place of the bare "no measurements captured":

```
    (no measurements captured; 3 measurement(s) of the captured instruments were emitted by other flows and ignored, because this capture records only the flow that created it)
```

TUnit writes the numbers in the "Expected" line with the current culture; the "but" line and the dump always use the invariant culture.

Every assertion also accepts `.Because(reason)` to attach a domain explanation to the failure, the same as any other TUnit assertion (it is inherited from the base assertion type):

```csharp
await Assert.That(capture).HasMeasurementCount(2).Because("each retry records one measurement");
```

## Design notes

### Why `MetricCollector<T>`, not a raw `MeterListener`

Capture is built on the first-party `MetricCollector<T>` from `Microsoft.Extensions.Diagnostics.Testing`, not a hand-rolled `MeterListener`. `MetricCollector<T>` is the BCL's purpose-built measurement-capture primitive: strongly typed, with built-in measurement snapshots and an injectable `TimeProvider`. Building on it keeps the capture small and correct, at the cost of one NuGet runtime dependency (`Microsoft.Extensions.Diagnostics.Testing`, a Microsoft-shipped package). No OpenTelemetry SDK or exporter pipeline is involved.

A flow-scoped capture (`InCurrentFlow()`) and a capture of every instrument (`AddAllInstruments()`) are the exceptions. A flow-scoped capture has to see each measurement on the thread that records it, to tell the test's own flow from the others, and to attach to every matching instrument instead of the first; a capture of every instrument has to find instruments it was not told about, of any value type. `MetricCollector<T>` offers neither, so these use their own `MeterListener`, one for the whole meter in a capture of every instrument.

### Capture lifetime and isolation

`InstrumentCapture` and `MeterCapture` are `using`-scoped handles: a capture attaches its collector when it is created and releases it on `Dispose`, with a fresh measurement stream per instance. That bounds the collection to the test, but it does not isolate the test from other tests running in parallel. Reading a capture after it was disposed throws `ObjectDisposedException`, and so does `WaitForAsync`; disposing it again does nothing.

- **Capture by meter name is process-wide.** Each captured instrument attaches to the first instrument in the process with that meter name, scope and instrument name (`MetricCollector<T>` stops looking after that), and records every measurement that instrument receives, whichever test or thread emits it. With a static meter, that is the instrument every test emits to, so every capture sees the measurements of every test; with a meter created per test, a capture can attach to another test's instrument and miss its own test's measurements.
- **A keyed `[NotInParallel("meter:...")]` is not enough.** It serializes only the tests that carry the same key. Any other test class that emits to the same meter keeps running in parallel and lands in the capture. Serialize every test that emits to the meter with an un-keyed `[NotInParallel]` (which serializes the whole suite), or use one of the remedies below.
- **Scope the capture to the test's async flow (static meter):** `MeterCapture.For(name).InCurrentFlow()`, or for one instrument `InstrumentCapture.OfName<T>(meterName, name).InCurrentFlow()`, records only the measurements emitted by the code that runs in the flow of the test, and drops the rest (see [the flow rules](#flow-scoped-capture)).
- **Isolate by instance:** when the test creates or receives the `Meter`, capture it with `MeterCapture.For(meter)` or `InstrumentCapture.OfName<T>(meter, name)`. A meter with the same name elsewhere is not captured.
- **Isolate by scope:** create the meter through a per-test `IMeterFactory` (for example from the test host's DI container) and pass the factory as the scope: `MeterCapture.For(name, factory)`.
- **Isolate by tag:** emit a value that is unique per test (an id, a tenant) and narrow with `Tagged(key, value)`. That needs the code under test to put such a tag on the measurement.

#### Flow-scoped capture

```csharp
[Test]
public async Task CountsOnlyThisTestsOrder()
{
    // The code under test emits to a static meter that every test of the process shares.
    using var capture = MeterCapture.For("MyCompany.Orders").InCurrentFlow()
        .Add<long>("orders.placed");

    await orders.PlaceAsync("A-1");

    await Assert.That(capture).HasCounterTotal("orders.placed", 1);
}
```

For one instrument, call `InCurrentFlow()` on the `InstrumentCapture` just created: it returns a flow-scoped capture of the same instrument and disposes the one it is called on, so keep the capture it returns. What the first capture recorded before the call is not carried over.

```csharp
[Test]
public async Task CountsOnlyThisTestsOrder_OneInstrument()
{
    using var capture = InstrumentCapture.OfName<long>("MyCompany.Orders", "orders.placed").InCurrentFlow();

    await orders.PlaceAsync("A-1");

    await Assert.That(capture).HasCounterTotal(1);
}
```

`InCurrentFlow()` marks the async flow of the code that calls it, before the first `Add` (on an `InstrumentCapture`, right after creating it). The capture then records a measurement when the code that emits it runs in that flow, or in a flow started from it afterwards: after an `await`, in `Task.Run`, `Parallel.ForEachAsync`, `ThreadPool.QueueUserWorkItem`, or a `Timer` started in the test. It attaches to every matching instrument in the process (not only the first), so a meter created per test is not missed. `RecordObservable()` called in the flow records the observable instruments in that flow.

What it does not record, and what to do about it:

- **A capture created inside an awaited async method does not reach the caller**, because the marker does not flow back up. Create it in the test method, or in a synchronous helper that the test method calls.
- **A capture created in a constructor, a `[Before(Test)]` hook or a `[Before(Class)]` hook does not reach the test body** (measured on TUnit): it records nothing of the test. Create it in the test method.
- **Emissions from code that was already running before the capture was created** (a background service, a thread, a hosted service started earlier), and emissions from a thread started with `ExecutionContext.SuppressFlow()`, are not recorded. When that emission is what the test checks, use capture by instance or by scope, or serialize.
- When other flows emitted to the same instruments, a flow-scoped capture says how many of their measurements it ignored, in the failure message and in `MeasurementSet.Describe()`: in place of the measurements when it holds none, on a last line after them otherwise.

### Values are projected to `double`

Every measurement's value is projected to `double` (via `Convert.ToDouble`) so heterogeneous instrument types share one query and assertion surface. `double` represents integers exactly only up to 2^53 and cannot represent every decimal exactly, so an exact-equality assertion on a very large `long` counter, or on a `decimal` (for example money-as-metric) histogram, can surprise. For counts and durations this is a non-issue; for non-integer values, prefer the tolerance overloads, which take an explicit absolute tolerance: `HasSampleSum` / `HasSampleAverage`, and (since 0.3.0) `HasLastValue(v, tolerance)`, `HasSamples(expected, tolerance)`, and `HasSamplesInAnyOrder(expected, tolerance)`.

Values keep the unit of the instrument (seconds for `http.client.request.duration`, bytes for a size histogram): the capture converts nothing, and tolerances, sums and ranges are in that unit.

Counter totals are evaluated as integers: `MeasurementSet.Total` (and the `HasCounterTotal` assertions over it) round the sum to a `long` with banker's rounding, so a `Counter<double>` with a fractional total is compared as an integer. For an exact fractional total, compare `Sum` directly or use `HasSampleSum(expected, tolerance)`. A sum that no `long` can hold (not a number, infinite, or from a counter that recorded `long.MaxValue`, which sums to 2^63 as a `double`) makes `Total` throw `OverflowException`; the `HasCounterTotal*` and `HasUpDownCounterValue` assertions fail with a message instead.

Tolerance comparisons never match a value that is not a number (a `NaN` sample, sum, average or last value fails whatever is expected), and an infinite value matches only the equal infinity. The exact `HasSamples(...)` and `HasLastValue(v)` compare with `double.Equals`, so `NaN` equals `NaN` there.

A carriage return or line feed inside an instrument name, tag key or tag value is written as `\r` or `\n` in the failure dump, `MeasurementSet.Describe()` and `ToSnapshotString()`, so every measurement stays on one line.

Tag values are compared as invariant text: for a tag whose value is the `bool` `true`, `Tagged("ok", true)` and `Tagged("ok", "True")` match and `Tagged("ok", "true")` does not, and a `null` tag value equals an empty string, as does a value whose `ToString()` returns `null`. An array tag value (`string[]`, `long[]`, ...) reads as its elements, `[a, b]`, in comparisons, in the failure dump and in `ToSnapshotString()`. Where the type matters, `TagValue.Exactly(value)` *(v0.8.0+)* compares by type and value instead (see [Tag values](#tag-values-by-text-or-by-type)).

### Assertions are kind-named, not kind-checked

The capture is typed by the instrument's value type (`T`), not its kind, and every value is projected to `double`, so the assertion surface is uniform across counters, histograms, and gauges. The kind-named terminators (`HasCounterTotal`, `HasSampleSum`, `HasLastValue`) signal intent but do not enforce it: calling `HasSampleSum` on a counter capture, or `HasCounterTotal` on a histogram, computes a defined but meaningless number rather than refusing to apply. Metric tests are normally written by whoever created the instrument, so this is a deliberate simplicity-over-safety tradeoff. As a partial guard, `HasCounterTotal` and `HasCounterTotalAtLeast` reject negative deltas, since a true counter never decrements; `HasUpDownCounterValue` does not, because an up-down counter does. Enforcing kind end to end (a capture that remembers its instrument kind) is a post-1.0 consideration.

### An instrument that never existed reads as "nothing emitted"

A capture by name attaches to nothing when the meter or instrument name has a typo, or the instrument is created later and never. It then holds no measurements, exactly like an instrument that emitted nothing, so `HasCounterTotal("name", 0)` and `HasMeasurementCount("name", 0)` pass. When a zero is the point of the test, check that the instrument exists as well: `MeterInspector.IsPublished(meterName, instrumentName)`, or capture with `AddAllInstruments()` *(v0.8.0+)*, which holds every instrument the meter published, so an assertion by name on the capture (`Assert.That(capture).HasCounterTotal("name", 0)`) fails for a name it never published. `capture["name"]` still reads as empty for such a name, so assert on the capture, not on the indexer. A check on all measurements at once, such as `HasNoMeasurements()` on `capture.Measurements`, still passes when the meter name has a typo, as such a capture holds no instrument: check `capture.InstrumentNames` is not empty as well.

## Observable instruments and .NET 11

An observable instrument (`ObservableGauge<T>`, `ObservableCounter<T>`, `ObservableUpDownCounter<T>`) reports a value only when something asks for it. A capture asks when you call `RecordObservable()`, on an `InstrumentCapture` or a `MeterCapture`; until then the capture holds nothing for it.

On .NET 11 the `System.Net.Http` metrics `http.client.open_connections` and `http.client.active_requests` are observable instruments (on .NET 10 they are up-down counters, whose measurements arrive as the connections and requests change), so a capture of them needs `RecordObservable()`. Calling it on .NET 10 does no harm.

On .NET 11 every `HttpClient` handler also publishes its own instrument of each on the one `System.Net.Http` meter, and a capture by name attaches to the first of them in the process, which in a test suite can be another test's client. Give the client a meter factory of the test's own and capture with that factory as the meter scope:

```csharp
// meterFactory: an IMeterFactory of the test's own, for example from services.AddMetrics().
using var handler = new SocketsHttpHandler { MeterFactory = meterFactory };
using var client = new HttpClient(handler);
using var capture = MeterCapture.For("System.Net.Http", meterFactory)
    .Add<long>("http.client.open_connections");

await client.GetStringAsync(url);
capture.RecordObservable();

await Assert.That(capture.CounterTotal("http.client.open_connections")).IsEqualTo(1);
```

## Stability intent (pre-1.0)

This is a 0.x release and the public API may evolve.

- **Additive changes** (new entry points, new chain methods) ship in any patch without breaking ApiCompat.
- **Breaking changes** to existing signatures bump the minor version (0.X.0) and are called out in the [CHANGELOG](CHANGELOG.md).
- From 0.1.0, `PackageValidationBaselineVersion` pins to the previous shipped version so ApiCompat catches binary breaks at pack time; `CompatibilitySuppressions.xml` records accepted differences.

The 1.0 milestone signals API stability.

## Roadmap

The [CHANGELOG](CHANGELOG.md) lists what each release added. Further assertions and capture conveniences are demand-driven; open a feature request or [Discussion](https://github.com/JohnVerheij/MetricsAssertions.TUnit/discussions) if you hit a gap. No fixed timeline.

## Family compatibility

The nine assertion-family packages: `LogAssertions.TUnit`, `TimeAssertions.TUnit`, `SnapshotAssertions.TUnit`, `MathAssertions.TUnit`, `JsonAssertions.TUnit`, `SseAssertions.TUnit`, `GrpcAssertions.TUnit`, `TracingAssertions.TUnit`, and `MetricsAssertions.TUnit`: release independently and target the same .NET versions at any moment: every .NET version in Microsoft support, nothing end-of-life (`net10.0;net11.0` today; see the [TFM policy in CONVENTIONS.md](CONVENTIONS.md#tfm-policy) for the schedule). **Mix versions freely.** Each package ships under SemVer with `EnablePackageValidation` strict-mode ApiCompat against its previous baseline, so binary breaks within a version line are caught at pack time.

## Pair with

- **[`TracingAssertions.TUnit`](https://www.nuget.org/packages/TracingAssertions.TUnit/)**: fluent assertions over `System.Diagnostics.Activity` spans, the other half of OpenTelemetry signals.
- **[`LogAssertions.TUnit`](https://www.nuget.org/packages/LogAssertions.TUnit/)**: fluent log assertions over `Microsoft.Extensions.Logging.Testing.FakeLogCollector`. Completes the logs / metrics / traces trio.
- **[`TimeAssertions.TUnit`](https://www.nuget.org/packages/TimeAssertions.TUnit/)**: `TimeProvider`-aware time assertions and cross-cutting `.WithinTimeBudget(...)` chain methods.
- **[`SnapshotAssertions.TUnit`](https://www.nuget.org/packages/SnapshotAssertions.TUnit/)**: text-snapshot assertions for API-surface tests and similar deterministic-string scenarios.
- **[`MathAssertions.TUnit`](https://www.nuget.org/packages/MathAssertions.TUnit/)**: tolerance-aware fluent assertions over numeric and geometric types.
- **[`JsonAssertions.TUnit`](https://www.nuget.org/packages/JsonAssertions.TUnit/)**: fluent JSON assertions over `System.Text.Json` and HTTP response bodies.
- **[`SseAssertions.TUnit`](https://www.nuget.org/packages/SseAssertions.TUnit/)**: fluent Server-Sent Events wire-format assertions.
- **[`GrpcAssertions.TUnit`](https://www.nuget.org/packages/GrpcAssertions.TUnit/)**: fluent gRPC outcome assertions plus the `GrpcCallBuilder` test-double helper.

## Contributing

Issues and pull requests welcome. Before opening a PR:

- Run `dotnet build` and `dotnet test` locally; the CI pipeline enforces the same quality bar (zero warnings as errors, 90% line / 90% branch coverage minimum).
- Match the existing code style (`.editorconfig` is authoritative; `dotnet format` covers formatting).
- For new assertions, include a test for both the happy path and a representative failure case.

For larger ideas, open a [Discussion](https://github.com/JohnVerheij/MetricsAssertions.TUnit/discussions) first to align on direction before investing implementation time.

See [CONTRIBUTING.md](CONTRIBUTING.md) for the full PR review checklist, and [CONVENTIONS.md](CONVENTIONS.md) for the family-wide code conventions shared across the assertion family.

## License

[MIT](LICENSE). Copyright (c) 2026 John Verheij.
