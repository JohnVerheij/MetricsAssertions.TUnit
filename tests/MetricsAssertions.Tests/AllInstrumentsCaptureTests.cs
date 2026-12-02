using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;

namespace MetricsAssertions.Tests;

/// <summary>
/// Tests for <see cref="MeterCapture.AddAllInstruments"/> (v0.8.0): every instrument of the meter, of every value type, also
/// one published later; <see cref="MeterCapture.Contains"/> and <see cref="MeterCapture.InstrumentNames"/> for a published
/// instrument without measurements; the capture of one instrument (one per name, with its own count to wait for); the
/// scope of the capture (every matching meter by name, the instance alone); the flow scope; the rules against mixing it
/// with <c>Add</c>; and disposal.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class AllInstrumentsCaptureTests
{
    private static readonly double[] LatencySamples = [12.5d];
    private static readonly DateTimeOffset Instant = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task EveryValueType_AndALaterInstrument_AreCaptured(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Types");
        var bytes = meter.CreateCounter<byte>("b");
        var shorts = meter.CreateCounter<short>("s");
        var ints = meter.CreateUpDownCounter<int>("i");
        using var capture = MeterCapture.For(meter, new FixedTimeProvider(Instant)).AddAllInstruments();
        var longs = meter.CreateCounter<long>("l");
        var floats = meter.CreateHistogram<float>("f");
        var doubles = meter.CreateHistogram<double>("d");
        var decimals = meter.CreateHistogram<decimal>("m");

        bytes.Add(1);
        shorts.Add(2);
        ints.Add(-3);
        longs.Add(4);
        floats.Record(0.5f);
        doubles.Record(6.5);
        decimals.Record(7.25m);

        await Assert.That(string.Join(",", capture.InstrumentNames)).IsEqualTo("b,s,i,l,f,d,m");
        await Assert.That(capture.Measurements.SamplesEqual(1, 2, -3, 4, 0.5, 6.5, 7.25)).IsTrue();
        await Assert.That(capture.Measurements.All[0].Timestamp).IsEqualTo(Instant);
    }

    [Test]
    public async Task Measurements_KeepTheArrivalOrderAcrossInstruments(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Order");
        var a = meter.CreateCounter<long>("a");
        var b = meter.CreateCounter<long>("b");
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        a.Add(1);
        b.Add(2);
        a.Add(3);

        await Assert.That(capture.Measurements.SamplesEqual(1, 2, 3)).IsTrue();
    }

    [Test]
    public async Task OneInstrument_IsReadThroughTheIndexerAndTheAccessors(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Accessors");
        var orders = meter.CreateCounter<long>("orders");
        var latency = meter.CreateHistogram<double>("latency");
        meter.CreateCounter<long>("idle");
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        orders.Add(2, new KeyValuePair<string, object?>("route", "/a"));
        latency.Record(12.5);
        var baseline = capture["orders"].Snapshot();
        orders.Add(3);

        await Assert.That(capture.Contains("idle")).IsTrue();
        await Assert.That(capture["idle"].Count).IsEqualTo(0);
        await Assert.That(capture.Contains("missing")).IsFalse();
        await Assert.That(capture.CounterTotal("orders")).IsEqualTo(5L);
        await Assert.That(capture.MeasurementCount("orders")).IsEqualTo(2);
        await Assert.That(capture.Samples("latency")).IsEquivalentTo(LatencySamples);
        await Assert.That(capture.HasMeasurementTagged("orders", "route", "/a")).IsTrue();
        await Assert.That(capture["orders"]).IsSameReferenceAs(capture["orders"]);
        await Assert.That(capture["orders"].Since(baseline).Total).IsEqualTo(3L);
        await Assert.That(capture["missing"].Count).IsEqualTo(0);
        await Assert.That(capture.Contains("missing")).IsFalse();
        await Assert.That(() => capture.CounterTotal("missing")).Throws<KeyNotFoundException>()
            .WithMessageContaining("No instrument named 'missing' is in the capture", StringComparison.Ordinal);
        await Assert.That(() => capture.MeasurementCount("missing")).Throws<KeyNotFoundException>();
        await Assert.That(() => capture[null!]).Throws<ArgumentNullException>();
        await Assert.That(() => capture.Contains(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task WaitForAsync_OnOneInstrument_CountsThatInstrumentOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Wait");
        var a = meter.CreateCounter<long>("a");
        var b = meter.CreateCounter<long>("b");
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        var waitForA = capture["a"].WaitForAsync(1, ct);
        b.Add(1);
        var pendingAfterB = waitForA.IsCompleted;
        a.Add(1);
        await waitForA.WaitAsync(TimeSpan.FromSeconds(5), ct);

        await Assert.That(pendingAfterB).IsFalse();
        await Assert.That(capture["b"].WaitForAsync(1, ct).IsCompleted).IsTrue();
    }

    [Test]
    public async Task WaitForAsync_StartsBeforeTheInstrumentExists(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.WaitFirst");
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        var waitForLater = capture["later"].WaitForAsync(1, ct);
        var publishedBefore = capture.Contains("later");
        meter.CreateCounter<long>("later").Add(2);
        await waitForLater.WaitAsync(TimeSpan.FromSeconds(5), ct);

        await Assert.That(publishedBefore).IsFalse();
        await Assert.That(capture.Contains("later")).IsTrue();
        await Assert.That(capture["later"].Total).IsEqualTo(2L);
    }

    [Test]
    public async Task DisposingTheCaptureOfOneInstrument_DoesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.ViewDispose");
        var a = meter.CreateCounter<long>("a");
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        using (capture["a"])
        {
            // A using block, the habit for an IDisposable: the meter capture owns this one.
        }

        var wait = capture["a"].WaitForAsync(1, ct);
        a.Add(1);
        await wait.WaitAsync(TimeSpan.FromSeconds(5), ct);

        await Assert.That(capture["a"].Count).IsEqualTo(1);
    }

    [Test]
    public async Task OneNameWithTwoValueTypes_IsKeptUnderThatName(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.SameName");
        var whole = meter.CreateCounter<long>("x");
        var part = meter.CreateCounter<double>("x");
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        whole.Add(1);
        part.Add(0.5);

        await Assert.That(capture.InstrumentNames).HasSingleItem();
        await Assert.That(capture["x"].Measurements.SamplesEqual(1, 0.5)).IsTrue();
    }

    [Test]
    public async Task RecordObservable_PullsEveryObservableInstrument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Observable");
        meter.CreateObservableGauge("g.int", static () => 3);
        meter.CreateObservableGauge("g.double", static () => 1.5);
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        capture.RecordObservable();
        capture["g.int"].RecordObservable();

        await Assert.That(capture["g.int"].LastValue).IsEqualTo(3d);
        await Assert.That(capture.MeasurementCount("g.double")).IsEqualTo(2);
    }

    [Test]
    public async Task ByName_CapturesEveryMatchingMeter_AndNamesAnInstrumentOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const string Name = "MetricsAssertions.Tests.All.ByName";
        using var first = new Meter(Name);
        using var second = new Meter(Name);
        using var other = new Meter(Name + ".Other");
        var firstHits = first.CreateCounter<long>("hits");
        var secondHits = second.CreateCounter<long>("hits");
        var otherHits = other.CreateCounter<long>("hits");
        using var capture = MeterCapture.For(Name).AddAllInstruments();

        firstHits.Add(1);
        secondHits.Add(2);
        otherHits.Add(4);

        await Assert.That(capture.CounterTotal("hits")).IsEqualTo(3L);
        await Assert.That(capture.InstrumentNames).HasSingleItem();
    }

    [Test]
    public async Task ByInstance_CapturesThatMeterOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const string Name = "MetricsAssertions.Tests.All.ByInstance";
        using var mine = new Meter(Name);
        using var twin = new Meter(Name);
        var mineHits = mine.CreateCounter<long>("hits");
        var twinHits = twin.CreateCounter<long>("hits");
        using var capture = MeterCapture.For(mine).AddAllInstruments();

        mineHits.Add(1);
        twinHits.Add(10);

        await Assert.That(capture.CounterTotal("hits")).IsEqualTo(1L);
    }

    [Test]
    public async Task InCurrentFlow_RecordsTheFlowOfEveryInstrument_AndCountsTheOthers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Flow");
        var a = meter.CreateCounter<long>("a");
        var b = meter.CreateHistogram<double>("b");
        using var capture = MeterCapture.For(meter).InCurrentFlow().AddAllInstruments();

        // A thread started with the execution context suppressed does not carry the marker.
        using (ExecutionContext.SuppressFlow())
        {
            var other = new Thread(() =>
            {
                a.Add(100);
                b.Record(9);
                a.Add(100);
            });
            other.Start();
            other.Join();
        }

        a.Add(1);

        await Assert.That(capture.CounterTotal("a")).IsEqualTo(1L);
        await Assert.That(capture["b"].Measurements.Describe())
            .IsEqualTo("    (no measurements captured; 1 measurement(s) of the captured instruments were emitted by other flows and ignored, because this capture records only the flow that created it)");
        await Assert.That(capture.Measurements.Describe())
            .EndsWith("\n    (3 measurement(s) of the captured instruments were emitted by other flows and ignored, because this capture records only the flow that created it)");
    }

    [Test]
    public async Task AddAllInstruments_TakesThePlaceOfAdd(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Rules");
        var counter = meter.CreateCounter<long>("hits");
        using var all = MeterCapture.For(meter).AddAllInstruments();
        using var named = MeterCapture.For(meter).Add<long>("hits");

        await Assert.That(() => all.AddAllInstruments()).Throws<InvalidOperationException>()
            .WithMessageContaining("already records every instrument", StringComparison.Ordinal);
        await Assert.That(() => all.Add<long>("hits")).Throws<InvalidOperationException>()
            .WithMessageContaining("already records every instrument", StringComparison.Ordinal);
        await Assert.That(() => all.Add(counter)).Throws<InvalidOperationException>()
            .WithMessageContaining("already records every instrument", StringComparison.Ordinal);
        await Assert.That(() => all.InCurrentFlow()).Throws<InvalidOperationException>()
            .WithMessageContaining("before the first Add or AddAllInstruments", StringComparison.Ordinal);
        await Assert.That(() => named.AddAllInstruments()).Throws<InvalidOperationException>()
            .WithMessageContaining("takes the place of Add", StringComparison.Ordinal);
        await Assert.That(() => all["hits"].InCurrentFlow()).Throws<InvalidOperationException>()
            .WithMessageContaining("call InCurrentFlow on the MeterCapture", StringComparison.Ordinal);
    }

    [Test]
    public async Task Dispose_ReleasesTheRecorderAndEveryInstrument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.All.Dispose");
        meter.CreateCounter<long>("hits");
        using var capture = MeterCapture.For(meter).AddAllInstruments();
        var hits = capture["hits"];

        capture.Dispose();

        await Assert.That(() => capture.Measurements).Throws<ObjectDisposedException>();
        await Assert.That(() => hits.WaitForAsync(1, ct)).Throws<ObjectDisposedException>();
        await Assert.That(() => capture["fresh"].WaitForAsync(1, ct)).Throws<ObjectDisposedException>();
        await Assert.That(() => capture["fresh"].Count).Throws<ObjectDisposedException>()
            .WithMessageContaining("Object name: 'MetricsAssertions.MeterCapture'", StringComparison.Ordinal);
        await Assert.That(capture.RecordObservable).Throws<ObjectDisposedException>();
    }
}
