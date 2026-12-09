using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using TUnit.Assertions.Exceptions;

namespace MetricsAssertions.TUnit.Tests;

/// <summary>
/// Real-use pass for v0.8.0: a capture of every instrument of a static meter that tests running in parallel share, scoped
/// to each test's flow, with the checks a suite writes for it (every measurement carries the test's own
/// <c>process.id</c> as an <see cref="int"/>, a zero total for a real instrument, a series budget); an instrument the code
/// creates on first use; observable gauges of three value types; a wait for a measurement recorded on the thread pool;
/// and the failure when the code tags the id as text.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class AllInstrumentsRealUseTests
{
    /// <summary>Runs one cycle of the shared process service per test, the four tests at once when TUnit runs them in
    /// parallel, and always next to a cycle of another flow that the test starts itself: each capture holds only its own
    /// cycle and says it ignored the other.</summary>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task ParallelTests_OnAStaticMeter_EachSeeTheirOwnCycle(int processId, CancellationToken ct)
    {
        using var capture = MeterCapture.For(ProcessService.MeterName).InCurrentFlow().AddAllInstruments();

        // A cycle in another flow, as a service started earlier would run one.
        Task other;
        using (ExecutionContext.SuppressFlow())
            other = Task.Run(() => ProcessService.RunCycleAsync(processId + 100, retry: false, textId: false, CancellationToken.None), ct);
        await other;
        await ProcessService.RunCycleAsync(processId, retry: false, textId: false, ct);

        await Assert.That(capture.Measurements.Describe()).Contains("emitted by other flows and ignored", StringComparison.Ordinal);
        await Assert.That(capture).HasCounterTotal("process.cycles.completed", 1);
        await Assert.That(capture).HasCounterTotal("process.cycles.failed", 0);
        await Assert.That(capture).HasMeasurementCount("process.cycle.duration", 1);
        await Assert.That(capture.Measurements).HasEveryMeasurementTagged("process.id", TagValue.Exactly(processId));
        await Assert.That(capture.Measurements).HasSeriesCountAtMost(2);
    }

    /// <summary>An instrument the service creates on its first retry, after the capture was set up, is captured, and a
    /// misspelled name fails with the published names.</summary>
    [Test]
    public async Task AnInstrumentCreatedOnFirstUse_IsCaptured_AndATypoFails(CancellationToken ct)
    {
        using var capture = MeterCapture.For(ProcessService.MeterName).InCurrentFlow().AddAllInstruments();

        await ProcessService.RunCycleAsync(processId: 11, retry: true, textId: false, ct);

        await Assert.That(capture).HasCounterTotal("process.cycles.retried", 1);
        var typo = await CatchAsync(async () => await Assert.That(capture).HasCounterTotal("process.cycles.retired", 0));
        await Assert.That(typo!.Message).Contains("no instrument named process.cycles.retired is in the capture", StringComparison.Ordinal);
        await Assert.That(typo.Message).Contains("    process.cycles.retried", StringComparison.Ordinal);
    }

    /// <summary>The service tags the id as text by mistake: the exact check fails and shows the type right below the line
    /// that counts the measurements, above their listing, where the text check would pass.</summary>
    [Test]
    public async Task AnIdTaggedAsText_FailsTheExactCheck_WithTheTypedValues(CancellationToken ct)
    {
        using var capture = MeterCapture.For(ProcessService.MeterName).InCurrentFlow().AddAllInstruments();

        await ProcessService.RunCycleAsync(processId: 12, retry: false, textId: true, ct);

        await Assert.That(capture.Measurements).HasEveryMeasurementTagged("process.id", 12);
        var exact = await CatchAsync(async () => await Assert.That(capture.Measurements).HasEveryMeasurementTagged("process.id", TagValue.Exactly(12)));
        await Assert.That(exact!.Message).Contains("process.id=12 (Int32)", StringComparison.Ordinal);
        await Assert.That(exact.Message).Contains(" were not\n  values of process.id:\n    \"12\"\n  measurements not tagged so:", StringComparison.Ordinal);
    }

    /// <summary>A wait on one instrument, started before the cycle, ends when the thread pool records the measurement.</summary>
    [Test]
    public async Task AWaitOnOneInstrument_EndsWhenTheThreadPoolRecordsIt(CancellationToken ct)
    {
        using var capture = MeterCapture.For(ProcessService.MeterName).InCurrentFlow().AddAllInstruments();
        using var start = new SemaphoreSlim(0);

        var cycle = Task.Run(async () =>
        {
            await start.WaitAsync(ct);
            await ProcessService.RunCycleAsync(processId: 13, retry: false, textId: false, ct);
        }, ct);
        var wait = capture["process.cycles.completed"].WaitForAsync(1, ct);
        var pendingBeforeTheCycle = wait.IsCompleted;
        start.Release();
        await wait.WaitAsync(TimeSpan.FromSeconds(5), ct);
        await cycle;

        await Assert.That(pendingBeforeTheCycle).IsFalse();
        await Assert.That(capture).HasCounterTotal("process.cycles.completed", 1);
    }

    /// <summary>Observable gauges of three value types on a meter the test owns, read without naming one of them.</summary>
    [Test]
    public async Task ObservableGauges_OfThreeValueTypes_AreReadWithoutNamingThem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.TUnit.Tests.RealUse.Runtime");
        meter.CreateObservableGauge("runtime.uptime", static () => 90d);
        meter.CreateObservableGauge("runtime.collections", static () => 4L);
        meter.CreateObservableGauge("runtime.threads", static () => 12);
        using var capture = MeterCapture.For(meter).AddAllInstruments();

        capture.RecordObservable();

        await Assert.That(capture.InstrumentNames.Count).IsEqualTo(3);
        await Assert.That(capture["runtime.uptime"]).HasLastValue(90);
        await Assert.That(capture["runtime.collections"]).HasLastValue(4);
        await Assert.That(capture["runtime.threads"]).HasLastValue(12);
    }

    /// <summary>Runs <paramref name="run"/> and returns the <see cref="AssertionException"/> it threw, or
    /// <see langword="null"/>.</summary>
    /// <param name="run">The assertion.</param>
    /// <returns>The exception, or <see langword="null"/>.</returns>
    private static async Task<AssertionException?> CatchAsync(Func<Task> run)
    {
        try
        {
            await run();
            return null;
        }
        catch (AssertionException exception)
        {
            return exception;
        }
    }

    /// <summary>A service with a static meter that every test of the process shares, as production code has.</summary>
    private static class ProcessService
    {
        /// <summary>The name of the shared meter.</summary>
        internal const string MeterName = "MetricsAssertions.TUnit.Tests.RealUse.Process";

        private static readonly Meter Meter = new(MeterName);
        private static readonly Counter<long> Completed = Meter.CreateCounter<long>("process.cycles.completed");
        private static readonly Counter<long> Failed = Meter.CreateCounter<long>("process.cycles.failed");
        private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("process.cycle.duration");
        private static readonly Lazy<Counter<long>> Retried = new(() => Meter.CreateCounter<long>("process.cycles.retried"));

        /// <summary>Runs one cycle: the duration on the thread pool, then the completion, each tagged with the process id.</summary>
        /// <param name="processId">The id of the process.</param>
        /// <param name="retry">Whether the cycle retries once, which creates the retry counter on first use.</param>
        /// <param name="textId">Whether the id is tagged as text, the mistake an exact check catches.</param>
        /// <param name="ct">A token to cancel the cycle.</param>
        /// <returns>A task that completes when the cycle is done.</returns>
        internal static async Task RunCycleAsync(int processId, bool retry, bool textId, CancellationToken ct)
        {
            KeyValuePair<string, object?> id = new("process.id", textId ? processId.ToString(System.Globalization.CultureInfo.InvariantCulture) : processId);
            await Task.Yield();
            if (retry)
                Retried.Value.Add(1, id);
            await Task.Run(() => Duration.Record(0.25, id), ct);
            if (processId < 0)
                Failed.Add(1, id);
            else
                Completed.Add(1, id);
        }
    }
}
