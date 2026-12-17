using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TUnit.Assertions.Exceptions;

namespace MetricsAssertions.TUnit.Tests;

/// <summary>
/// Pins the full failure text of every assertion: TUnit's "Expected ..." line from the assertion's expectation message,
/// the "but ..." line that describes only the actual value, and the dump of the captured measurements. Timestamps come from
/// a fixed clock. TUnit renders the placeholders of an expectation message with the current culture, so the tests run under the invariant culture.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class FailureMessageTests
{
    private const string Stamp = "2026-11-13T12:00:00.0000000+00:00";

    private static readonly TimeProvider Clock = new FixedTimeProvider(FixedTimeProvider.Instant);

    private static readonly double[] OffByOne = [1.5, 3d];
    private static readonly double[] Unordered = [3d, 1.5];

    /// <summary>Runs <paramref name="body"/> with the invariant culture, restoring the caller's culture afterwards.</summary>
    private static async Task InvariantAsync(Func<Task> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            await body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>A string or null tag value binds to the value form, not to the key-only one, whose generated
    /// caller-expression parameter is a string too, so a value that does not match fails; and a capture without
    /// instruments (a misspelled meter name) says so and names the meter.</summary>
    [Test]
    public async Task StringTagValueAndEmptyCapture_FailureTexts(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.TUnit.Tests.Messages.Binding");
        var tagged = meter.CreateCounter<long>("orders.tagged");
        using var taggedCapture = InstrumentCapture.Of(tagged, Clock);
        using var typo = MeterCapture.For("MetricsAssertions.TUnit.Tests.Messages.Typo").AddAllInstruments();
        tagged.Add(1, new KeyValuePair<string, object?>("process.id", "7"));

        await Assert.That(taggedCapture.Measurements).HasEveryMeasurementTagged("process.id", "7");
        await Assert.That(await MessageAsync(async () => await Assert.That(taggedCapture).HasEveryMeasurementTagged("process.id", "8")))
            .StartsWith("Expected to have every measurement tagged process.id=8\nbut 1 of 1 were not", StringComparison.Ordinal);
        await Assert.That(await MessageAsync(async () => await Assert.That(taggedCapture.Measurements).HasEveryMeasurementTagged("process.id", null)))
            .StartsWith("Expected to have every measurement tagged process.id=null\nbut 1 of 1 were not", StringComparison.Ordinal);
        await Assert.That(await MessageAsync(async () => await Assert.That(taggedCapture).HasEveryMeasurementTagged("process.id", Pair)))
            .StartsWith("Expected to have every measurement tagged process.id=[a, b]\nbut 1 of 1 were not", StringComparison.Ordinal);
        await Assert.That(await MessageAsync(async () => await Assert.That(taggedCapture).HasEveryMeasurementTagged("process.id", Looped())))
            .StartsWith("Expected to have every measurement tagged process.id=[a, [...]]\nbut 1 of 1 were not", StringComparison.Ordinal);
        await Assert.That(await MessageAsync(async () => await Assert.That(typo).HasCounterTotal("orders.placed", 0)))
            .Contains("but no instrument named orders.placed is in the capture\n  instruments: none (the capture holds no instrument of meter MetricsAssertions.TUnit.Tests.Messages.Typo: check the meter name, and that an instrument was added)", StringComparison.Ordinal);
    }

    /// <summary>The value form fails as a generated assertion does when the value is <see langword="null"/> or its
    /// source threw.</summary>
    [Test]
    public async Task ValueForm_NullOrThrowingSource_Fails(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string Expectation = "Expected to have every measurement tagged process.id=7\nbut ";

        await Assert.That(await MessageAsync(async () => await Assert.That(NoSet()).HasEveryMeasurementTagged("process.id", 7)))
            .StartsWith(Expectation + "Actual value is null", StringComparison.Ordinal);
        await Assert.That(await MessageAsync(async () => await Assert.That(NoCapture()).HasEveryMeasurementTagged("process.id", 7)))
            .StartsWith(Expectation + "Actual value is null", StringComparison.Ordinal);
        await Assert.That(await MessageAsync(async () => await Assert.That(() => ThrowingSet()).HasEveryMeasurementTagged("process.id", 7)))
            .StartsWith(Expectation + "threw System.InvalidOperationException", StringComparison.Ordinal);
        await Assert.That(await MessageAsync(async () => await Assert.That(() => ThrowingCapture()).HasEveryMeasurementTagged("process.id", 7)))
            .StartsWith(Expectation + "threw System.InvalidOperationException", StringComparison.Ordinal);

        var ofSet = await Assert.That(async () => await Assert.That(() => ThrowingSet()).HasEveryMeasurementTagged("process.id", 7)).Throws<AssertionException>();
        await Assert.That(ofSet!.InnerException).IsTypeOf<InvalidOperationException>();
        var ofCapture = await Assert.That(async () => await Assert.That(() => ThrowingCapture()).HasEveryMeasurementTagged("process.id", 7)).Throws<AssertionException>();
        await Assert.That(ofCapture!.InnerException).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>A sequence tag value, for the expectation text.</summary>
    private static readonly string[] Pair = ["a", "b"];

    /// <summary>Returns a sequence tag value that contains itself, for the expectation text.</summary>
    /// <returns>The sequence <c>[a, itself]</c>.</returns>
    private static object[] Looped()
    {
        var looped = new object[2];
        looped[0] = "a";
        looped[1] = looped;
        return looped;
    }

    /// <summary>Returns no measurement set.</summary>
    /// <returns><see langword="null"/>.</returns>
    private static MeasurementSet? NoSet() => null;

    /// <summary>Returns no instrument capture.</summary>
    /// <returns><see langword="null"/>.</returns>
    private static InstrumentCapture? NoCapture() => null;

    /// <summary>A source of a measurement set that throws.</summary>
    /// <returns>Never returns.</returns>
    /// <exception cref="InvalidOperationException">Always.</exception>
    private static MeasurementSet ThrowingSet() => throw new InvalidOperationException("no set");

    /// <summary>A source of an instrument capture that throws.</summary>
    /// <returns>Never returns.</returns>
    /// <exception cref="InvalidOperationException">Always.</exception>
    private static InstrumentCapture ThrowingCapture() => throw new InvalidOperationException("no capture");

    /// <summary>Returns the failure message of <paramref name="assertion"/> without TUnit's trailing call-site line.</summary>
    private static async Task<string> MessageAsync(Func<Task> assertion)
    {
        try
        {
            await assertion();
        }
        catch (AssertionException exception)
        {
            var text = exception.Message.ReplaceLineEndings("\n");
            var callSite = text.IndexOf("\n\nat ", StringComparison.Ordinal);
            return callSite < 0 ? text : text[..callSite];
        }

        return "(the assertion passed)";
    }

    [Test]
    public async Task InstrumentCapture_FailureTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            using var meter = new Meter("MetricsAssertions.TUnit.Tests.Messages.IC");
            var counter = meter.CreateCounter<long>("orders.placed");
            var upDown = meter.CreateUpDownCounter<long>("queue.depth");
            using var capture = InstrumentCapture.Of(counter, Clock);
            using var depth = InstrumentCapture.Of(upDown, Clock);
            using var empty = InstrumentCapture.Of(meter.CreateCounter<long>("orders.none"), Clock);
            counter.Add(3, new KeyValuePair<string, object?>("route", "/orders"));
            upDown.Add(-2);
            const string Dump = $"\n  captured:\n    orders.placed = 3 {{route=/orders}} @ {Stamp}";

            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasCounterTotal(5)))
                .IsEqualTo("Expected to have counter total 5\nbut it was 3" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(depth).HasCounterTotal(5)))
                .IsEqualTo($"Expected to have counter total 5\nbut the capture recorded a negative delta, which a counter never does\n  captured:\n    queue.depth = -2 @ {Stamp}");
            await Assert.That(await MessageAsync(async () => await Assert.That(depth).HasCounterTotalAtLeast(1)))
                .IsEqualTo($"Expected to have counter total of at least 1\nbut the capture recorded a negative delta, which a counter never does\n  captured:\n    queue.depth = -2 @ {Stamp}");
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasCounterTotalAtLeast(5)))
                .IsEqualTo("Expected to have counter total of at least 5\nbut it was 3" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasUpDownCounterValue(5)))
                .IsEqualTo("Expected to have up-down counter value 5\nbut it was 3" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasMeasurementCount(5)))
                .IsEqualTo("Expected to have 5 measurement(s)\nbut it had 1" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasNoMeasurements()))
                .IsEqualTo("Expected to have no measurements\nbut it had 1" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(empty).HasMeasurements()))
                .IsEqualTo("Expected to have measurements\nbut it had no measurements\n  captured:\n    (no measurements captured)");
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasLastValue(5.5)))
                .IsEqualTo("Expected to have last value 5.5\nbut it was 3" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasLastValue(5.5, 0.25)))
                .IsEqualTo("Expected to have last value 5.5 (within 0.25)\nbut it was 3" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(empty).HasLastValue(5.5)))
                .IsEqualTo("Expected to have last value 5.5\nbut it had no measurements\n  captured:\n    (no measurements captured)");
            await Assert.That(await MessageAsync(async () => await Assert.That(empty).HasLastValue(5.5, 0.25)))
                .IsEqualTo("Expected to have last value 5.5 (within 0.25)\nbut it had no measurements\n  captured:\n    (no measurements captured)");
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasTaggedMeasurement("route", "/missing")))
                .IsEqualTo("Expected to have a measurement tagged route=/missing\nbut none matched" + Dump);
        });
    }

    [Test]
    public async Task MeasurementSet_FailureTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            using var meter = new Meter("MetricsAssertions.TUnit.Tests.Messages.MS");
            var histogram = meter.CreateHistogram<double>("latency");
            using var capture = InstrumentCapture.Of(histogram, Clock);
            histogram.Record(1.5);
            histogram.Record(2.5);
            var set = capture.Measurements;
            const string Dump = $"\n  captured:\n    latency = 1.5 @ {Stamp}\n    latency = 2.5 @ {Stamp}";

            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasCounterTotal(9)))
                .IsEqualTo("Expected to have counter total 9\nbut it was 4" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasCounterTotalAtLeast(9)))
                .IsEqualTo("Expected to have counter total of at least 9\nbut it was 4" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasMeasurementCount(9)))
                .IsEqualTo("Expected to have 9 measurement(s)\nbut it had 2" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasNoMeasurements()))
                .IsEqualTo("Expected to have no measurements\nbut it had 2" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(MeasurementSet.Empty).HasMeasurements()))
                .IsEqualTo("Expected to have measurements\nbut it had no measurements\n  captured:\n    (no measurements captured)");
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasSampleSum(9.5, 0.5)))
                .IsEqualTo("Expected to have a sample sum of 9.5 (within 0.5)\nbut it was 4" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasSampleAverage(9.5, 0.5)))
                .IsEqualTo("Expected to have a sample average of 9.5 (within 0.5)\nbut it was 2" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasAllSamplesInRange(0.5, 2)))
                .IsEqualTo("Expected to have all samples within [0.5, 2]\nbut the samples were [1.5, 2.5]" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasSamples(1.5, 3)))
                .IsEqualTo("Expected to have the expected samples in order\nbut the samples were [1.5, 2.5], expected [1.5, 3]" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasSamples(OffByOne, 0.25)))
                .IsEqualTo("Expected to have the expected samples in order, each within 0.25\nbut the samples were [1.5, 2.5], expected [1.5, 3]" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasSamplesInAnyOrder(3, 1.5)))
                .IsEqualTo("Expected to have the expected samples in any order\nbut the samples were [1.5, 2.5], expected [3, 1.5]" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasSamplesInAnyOrder(Unordered, 0.25)))
                .IsEqualTo("Expected to have the expected samples in any order, each within 0.25\nbut the samples were [1.5, 2.5], expected [3, 1.5]" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasEveryMeasurementTagged("route")))
                .IsEqualTo($"Expected to have every measurement tagged with route\nbut 2 of 2 were not\n  measurements without the tag:\n    latency = 1.5 @ {Stamp}\n    latency = 2.5 @ {Stamp}" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasTaggedMeasurement("route", "/x")))
                .IsEqualTo("Expected to have a measurement tagged route=/x\nbut none matched" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(MeasurementSet.Empty).HasCounterTotal(1)))
                .IsEqualTo("Expected to have counter total 1\nbut it was 0\n  captured:\n    (no measurements captured)");
        });
    }

    [Test]
    public async Task MeterCapture_FailureTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            using var meter = new Meter("MetricsAssertions.TUnit.Tests.Messages.MC");
            var counter = meter.CreateCounter<long>("orders.placed");
            var upDown = meter.CreateUpDownCounter<long>("queue.depth");
            using var capture = MeterCapture.For(meter, Clock).Add<long>("orders.placed").Add<long>("queue.depth");
            counter.Add(3, new KeyValuePair<string, object?>("route", "/orders"));
            upDown.Add(-2);
            const string Dump = $"\n  captured:\n    orders.placed = 3 {{route=/orders}} @ {Stamp}\n    queue.depth = -2 @ {Stamp}";
            const string Missing = "no instrument named missing is in the capture\n  instruments:\n    orders.placed\n    queue.depth";

            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasCounterTotal("orders.placed", 5)))
                .IsEqualTo($"Expected to have counter orders.placed total 5\nbut it was 3\n  captured:\n    orders.placed = 3 {{route=/orders}} @ {Stamp}");
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasCounterTotal("queue.depth", 5)))
                .IsEqualTo($"Expected to have counter queue.depth total 5\nbut queue.depth recorded a negative delta, which a counter never does\n  captured:\n    queue.depth = -2 @ {Stamp}");
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasCounterTotal("missing", 5)))
                .IsEqualTo("Expected to have counter missing total 5\nbut " + Missing + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasUpDownCounterValue("queue.depth", 5)))
                .IsEqualTo("Expected to have up-down counter queue.depth value 5\nbut it was -2" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasUpDownCounterValue("missing", 5)))
                .IsEqualTo("Expected to have up-down counter missing value 5\nbut " + Missing + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasMeasurementCount("orders.placed", 5)))
                .IsEqualTo("Expected to have 5 measurement(s) for orders.placed\nbut it had 1" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasMeasurementCount("missing", 5)))
                .IsEqualTo("Expected to have 5 measurement(s) for missing\nbut " + Missing + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasTaggedMeasurement("orders.placed", "route", "/x")))
                .IsEqualTo("Expected to have a measurement for orders.placed tagged route=/x\nbut none matched" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasTaggedMeasurement("missing", "route", "/x")))
                .IsEqualTo("Expected to have a measurement for missing tagged route=/x\nbut " + Missing + Dump);
        });
    }

    [Test]
    public async Task EveryTaggedAndExactTags_FailureTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            using var meter = new Meter("MetricsAssertions.TUnit.Tests.Messages.Every");
            var counter = meter.CreateCounter<long>("orders.placed");
            var tagged = meter.CreateCounter<long>("orders.tagged");
            using var capture = InstrumentCapture.Of(counter, Clock);
            using var taggedCapture = InstrumentCapture.Of(tagged, Clock);
            using var empty = InstrumentCapture.Of(meter.CreateCounter<long>("orders.none"), Clock);
            using var bundle = MeterCapture.For(meter, Clock).Add<long>("orders.placed");
            counter.Add(1, new KeyValuePair<string, object?>("process.id", 7));
            counter.Add(2, new KeyValuePair<string, object?>("process.id", "7"));
            counter.Add(3);
            tagged.Add(1, new KeyValuePair<string, object?>("process.id", 7));
            var set = capture.Measurements;
            const string Dump = $"\n  captured:\n    orders.placed = 1 {{process.id=7}} @ {Stamp}\n    orders.placed = 2 {{process.id=7}} @ {Stamp}\n    orders.placed = 3 @ {Stamp}";
            const string Empty = "\n  captured:\n    (no measurements captured)";
            const string Untagged = $"\n    orders.placed = 3 @ {Stamp}";
            const string Typed = "\n  values of process.id:\n    7 (Int32)\n    \"7\"";

            await Assert.That(taggedCapture).HasEveryMeasurementTagged("process.id");
            await Assert.That(taggedCapture).HasEveryMeasurementTagged("process.id", TagValue.Exactly(7));
            await Assert.That(set.Tagged("process.id", 7)).HasEveryMeasurementTagged("process.id", 7);

            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasEveryMeasurementTagged("process.id", 7)))
                .IsEqualTo("Expected to have every measurement tagged process.id=7\nbut 1 of 3 were not\n  measurements not tagged so:" + Untagged + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasEveryMeasurementTagged("process.id", 7)))
                .IsEqualTo("Expected to have every measurement tagged process.id=7\nbut 1 of 3 were not\n  measurements not tagged so:" + Untagged + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasEveryMeasurementTagged("process.id", TagValue.Exactly(7))))
                .IsEqualTo($"Expected to have every measurement tagged process.id=7 (Int32)\nbut 2 of 3 were not" + Typed + $"\n  measurements not tagged so:\n    orders.placed = 2 {{process.id=7}} @ {Stamp}" + Untagged + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasEveryMeasurementTagged("process.id", TagValue.Exactly(7))))
                .IsEqualTo($"Expected to have every measurement tagged process.id=7 (Int32)\nbut 2 of 3 were not" + Typed + $"\n  measurements not tagged so:\n    orders.placed = 2 {{process.id=7}} @ {Stamp}" + Untagged + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasEveryMeasurementTagged("process.id")))
                .IsEqualTo("Expected to have every measurement tagged with process.id\nbut 1 of 3 were not\n  measurements without the tag:" + Untagged + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(empty).HasEveryMeasurementTagged("process.id")))
                .IsEqualTo("Expected to have every measurement tagged with process.id\nbut it had no measurements" + Empty);
            await Assert.That(await MessageAsync(async () => await Assert.That(empty).HasEveryMeasurementTagged("process.id", 7)))
                .IsEqualTo("Expected to have every measurement tagged process.id=7\nbut it had no measurements" + Empty);

            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasTaggedMeasurement("process.id", TagValue.Exactly(7L))))
                .IsEqualTo("Expected to have a measurement tagged process.id=7 (Int64)\nbut none matched" + Typed + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasTaggedMeasurement("process.id", TagValue.Exactly(7L))))
                .IsEqualTo("Expected to have a measurement tagged process.id=7 (Int64)\nbut none matched" + Typed + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(bundle).HasTaggedMeasurement("orders.placed", "process.id", TagValue.Exactly(7L))))
                .IsEqualTo("Expected to have a measurement for orders.placed tagged process.id=7 (Int64)\nbut none matched" + Typed + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasTaggedMeasurement("route", TagValue.Exactly("/x"))))
                .IsEqualTo("Expected to have a measurement tagged route=\"/x\"\nbut none matched" + Dump);
        });
    }

    [Test]
    public async Task AllInstruments_FailureTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            using var meter = new Meter("MetricsAssertions.TUnit.Tests.Messages.All");
            var orders = meter.CreateCounter<long>("orders.placed");
            meter.CreateCounter<long>("orders.failed");
            using var capture = MeterCapture.For(meter, Clock).AddAllInstruments();
            orders.Add(3);

            await Assert.That(capture).HasCounterTotal("orders.placed", 3);
            await Assert.That(capture).HasCounterTotal("orders.failed", 0);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasCounterTotal("orders.place", 0)))
                .IsEqualTo($"Expected to have counter orders.place total 0\nbut no instrument named orders.place is in the capture\n  instruments:\n    orders.placed\n    orders.failed\n  captured:\n    orders.placed = 3 @ {Stamp}");
        });
    }

    [Test]
    public async Task Cardinality_FailureTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            using var meter = new Meter("MetricsAssertions.TUnit.Tests.Messages.Cardinality");
            var counter = meter.CreateCounter<long>("orders.placed");
            var upDown = meter.CreateUpDownCounter<long>("queue.depth");
            using var capture = InstrumentCapture.Of(counter, Clock);
            using var empty = InstrumentCapture.Of(meter.CreateCounter<long>("orders.none"), Clock);
            using var bundle = MeterCapture.For(meter, Clock).Add<long>("orders.placed").Add<long>("queue.depth");
            counter.Add(1, new KeyValuePair<string, object?>("tenant", "a"));
            counter.Add(2, new KeyValuePair<string, object?>("tenant", "b"));
            counter.Add(3, new KeyValuePair<string, object?>("tenant", "a"));
            upDown.Add(-2);
            const string Dump = $"\n  captured:\n    orders.placed = 1 {{tenant=a}} @ {Stamp}\n    orders.placed = 2 {{tenant=b}} @ {Stamp}\n    orders.placed = 3 {{tenant=a}} @ {Stamp}";
            const string BundleDump = Dump + $"\n    queue.depth = -2 @ {Stamp}";
            const string Values = "\n  values:\n    \"a\"\n    \"b\"";
            const string Series = "\n  series:\n    orders.placed {tenant=a}\n    orders.placed {tenant=b}";
            const string Empty = "\n  captured:\n    (no measurements captured)";
            const string Missing = "no instrument named missing is in the capture\n  instruments:\n    orders.placed\n    queue.depth";

            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasTagCardinalityAtMost("tenant", 1)))
                .IsEqualTo("Expected to have at most 1 distinct value(s) of tag tenant\nbut it had 2" + Values + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasTagCardinalityAtMost("route", 1)))
                .IsEqualTo("Expected to have at most 1 distinct value(s) of tag route\nbut no measurement carried the tag" + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(empty).HasTagCardinalityAtMost("tenant", 1)))
                .IsEqualTo("Expected to have at most 1 distinct value(s) of tag tenant\nbut no measurement carried the tag" + Empty);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture).HasSeriesCountAtMost(1)))
                .IsEqualTo("Expected to have at most 1 series\nbut it had 2" + Series + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(empty).HasSeriesCountAtMost(1)))
                .IsEqualTo("Expected to have at most 1 series\nbut it had no measurements" + Empty);

            await Assert.That(await MessageAsync(async () => await Assert.That(capture.Measurements).HasTagCardinalityAtMost("tenant", 1)))
                .IsEqualTo("Expected to have at most 1 distinct value(s) of tag tenant\nbut it had 2" + Values + Dump);
            await Assert.That(await MessageAsync(async () => await Assert.That(capture.Measurements).HasSeriesCountAtMost(1)))
                .IsEqualTo("Expected to have at most 1 series\nbut it had 2" + Series + Dump);

            await Assert.That(await MessageAsync(async () => await Assert.That(bundle).HasTagCardinalityAtMost("orders.placed", "tenant", 1)))
                .IsEqualTo("Expected to have at most 1 distinct value(s) of tag tenant for orders.placed\nbut it had 2" + Values + BundleDump);
            await Assert.That(await MessageAsync(async () => await Assert.That(bundle).HasTagCardinalityAtMost("queue.depth", "tenant", 1)))
                .IsEqualTo("Expected to have at most 1 distinct value(s) of tag tenant for queue.depth\nbut no measurement carried the tag" + BundleDump);
            await Assert.That(await MessageAsync(async () => await Assert.That(bundle).HasTagCardinalityAtMost("missing", "tenant", 1)))
                .IsEqualTo("Expected to have at most 1 distinct value(s) of tag tenant for missing\nbut " + Missing + BundleDump);
            await Assert.That(await MessageAsync(async () => await Assert.That(bundle).HasSeriesCountAtMost("orders.placed", 1)))
                .IsEqualTo("Expected to have at most 1 series for orders.placed\nbut it had 2" + Series + BundleDump);
            await Assert.That(await MessageAsync(async () => await Assert.That(bundle).HasSeriesCountAtMost("missing", 1)))
                .IsEqualTo("Expected to have at most 1 series for missing\nbut " + Missing + BundleDump);
        });
    }

    [Test]
    public async Task Cardinality_ListsQuotedValues_TheFirstTwentyOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            var tricky = new MeasurementSet(
            [
                Measurement("k", null),
                Measurement("k", " say \"hi\" "),
                Measurement("k", "C:\\a\nb"),
            ]);
            await Assert.That(await MessageAsync(async () => await Assert.That(tricky).HasTagCardinalityAtMost("k", 1)))
                .StartsWith("Expected to have at most 1 distinct value(s) of tag k\nbut it had 3\n  values:\n    \"\"\n    \" say \\\"hi\\\" \"\n    \"C:\\\\a\\nb\"\n  captured:\n");

            var set = new MeasurementSet(Enumerable.Range(0, 25).Select(i => Measurement("id", i)));
            var twenty = new MeasurementSet(set.All.Take(20));
            var values = string.Concat(Enumerable.Range(0, 20).Select(i => $"\n    \"{i}\""));
            var series = string.Concat(Enumerable.Range(0, 20).Select(i => $"\n    x {{id={i}}}"));

            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasTagCardinalityAtMost("id", 3)))
                .StartsWith("Expected to have at most 3 distinct value(s) of tag id\nbut it had 25\n  values:" + values + "\n    ... and 5 more\n  captured:\n    x = 1 {id=0}");
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasSeriesCountAtMost(3)))
                .StartsWith("Expected to have at most 3 series\nbut it had 25\n  series:" + series + "\n    ... and 5 more\n  captured:\n    x = 1 {id=0}");
            await Assert.That(await MessageAsync(async () => await Assert.That(twenty).HasTagCardinalityAtMost("id", 3)))
                .StartsWith("Expected to have at most 3 distinct value(s) of tag id\nbut it had 20\n  values:" + values + "\n  captured:\n");
            var twentyOne = new MeasurementSet(set.All.Take(21));
            await Assert.That(await MessageAsync(async () => await Assert.That(twentyOne).HasSeriesCountAtMost(3)))
                .StartsWith("Expected to have at most 3 series\nbut it had 21\n  series:" + series + "\n    ... and 1 more\n  captured:\n");
        });
    }

    /// <summary>The typed values of the tag come above the listing of the measurements that break the rule, so the type
    /// reads in the first lines also when the listing stops after 20 entries.</summary>
    [Test]
    public async Task EveryTagged_TypedValuesComeFirst_AboveALongListing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            object[] ids = [0, 0L, "0"];
            var set = new MeasurementSet(Enumerable.Range(0, 45).Select(i => Measurement("process.id", ids[i % 3])));
            var listed = string.Concat(Enumerable.Range(0, 20).Select(_ => $"\n    x = 1 {{process.id=0}} @ {Stamp}"));
            const string Typed = "\n  values of process.id:\n    0 (Int32)\n    0 (Int64)\n    \"0\"";

            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasEveryMeasurementTagged("process.id", TagValue.Exactly((short)0))))
                .StartsWith("Expected to have every measurement tagged process.id=0 (Int16)\nbut 45 of 45 were not" + Typed
                    + "\n  measurements not tagged so:" + listed + "\n    ... and 25 more\n  captured:\n", StringComparison.Ordinal);
            await Assert.That(await MessageAsync(async () => await Assert.That(set).HasEveryMeasurementTagged("process.id", TagValue.Exactly(0L))))
                .StartsWith("Expected to have every measurement tagged process.id=0 (Int64)\nbut 30 of 45 were not" + Typed
                    + "\n  measurements not tagged so:" + listed + "\n    ... and 10 more\n  captured:\n", StringComparison.Ordinal);
        });
    }

    /// <summary>The <c>captured:</c> dump lists at most 100 measurements, then how many more there are.</summary>
    [Test]
    public async Task CapturedDump_ListsAtMostOneHundredMeasurements(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InvariantAsync(async () =>
        {
            var set = new MeasurementSet(Enumerable.Range(0, 105).Select(static i => Measurement("n", "id", i)));
            string message = await MessageAsync(async () => await Assert.That(set).HasMeasurementCount(0));
            await Assert.That(message).Contains("... and 5 more", StringComparison.Ordinal);
            int capturedLines = message.Split('\n').Count(line => line.StartsWith("    n = ", StringComparison.Ordinal));
            await Assert.That(capturedLines).IsEqualTo(100);
        });
    }

    /// <summary>Builds a measurement of instrument <c>x</c> with the value 1 and one tag, stamped with the fixed instant.</summary>
    private static CapturedMeasurement Measurement(string key, object? value)
        => new("x", 1, new Dictionary<string, object?>(StringComparer.Ordinal) { [key] = value }, FixedTimeProvider.Instant);

    private static CapturedMeasurement Measurement(string instrument, string key, object? value)
        => new(instrument, 1, new Dictionary<string, object?>(StringComparer.Ordinal) { [key] = value }, FixedTimeProvider.Instant);
}
