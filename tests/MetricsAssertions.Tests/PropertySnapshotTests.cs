using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TUnit.Assertions.Enums;

namespace MetricsAssertions.Tests;

/// <summary>
/// <see cref="MeasurementSet.Values"/> is built once per set, and <see cref="MeterCapture.InstrumentNames"/> hands out a
/// snapshot that a later <c>Add</c> leaves alone, while a replaced instrument keeps its place.
/// </summary>
[Timeout(10_000)]
internal sealed class PropertySnapshotTests
{
    [Test]
    public async Task Values_ReturnsTheSameListOnEveryRead(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.PropertySnapshot.Values");
        var counter = meter.CreateCounter<long>("hits");
        using var capture = InstrumentCapture.Of(counter);
        counter.Add(3);
        counter.Add(4);
        var set = capture.Measurements;

        await Assert.That(set.Values).IsSameReferenceAs(set.Values);
        await Assert.That(set.Values).IsEquivalentTo([3d, 4d], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Values_FirstReadsFromSeveralThreads_GetOneList(CancellationToken cancellationToken)
    {
        const int Readers = 4;
        using var meter = new Meter("MetricsAssertions.Tests.PropertySnapshot.ValuesRace");
        var counter = meter.CreateCounter<long>("hits");
        using var capture = InstrumentCapture.Of(counter);
        counter.Add(3);
        IReadOnlyList<CapturedMeasurement> measurements = capture.Measurements.All;
        var rounds = 0;
        var roundsWithOneList = 0;

        for (; rounds < 100; rounds++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var set = new MeasurementSet(measurements);
            var lists = new IReadOnlyList<double>[Readers];
            using var start = new Barrier(Readers);
            var readers = new Task[Readers];
            for (var i = 0; i < Readers; i++)
            {
                var reader = i;
                // A long-running task gets a thread of its own, so the readers meet at the barrier also when the thread
                // pool is busy, and an exception, such as a cancellation, fails this test instead of the test host.
                readers[i] = Task.Factory.StartNew(
                    () =>
                    {
                        start.SignalAndWait(cancellationToken);
                        lists[reader] = set.Values;
                    },
                    cancellationToken,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            }

            await Task.WhenAll(readers);
            if (lists.Distinct(ReferenceEqualityComparer.Instance).Count() is 1)
                roundsWithOneList++;
        }

        await Assert.That(roundsWithOneList).IsEqualTo(rounds);
    }

    [Test]
    public async Task InstrumentNames_IsASnapshot_ThatALaterAddLeavesAlone(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.PropertySnapshot.Names");
        using var capture = MeterCapture.For(meter).Add<long>("hits");
        var before = capture.InstrumentNames;

        capture.Add<long>("misses").Add<long>("hits");

        await Assert.That(string.Join(",", before)).IsEqualTo("hits");
        await Assert.That(string.Join(",", capture.InstrumentNames)).IsEqualTo("hits,misses");
        await Assert.That(capture.InstrumentNames).IsSameReferenceAs(capture.InstrumentNames);
    }
}
