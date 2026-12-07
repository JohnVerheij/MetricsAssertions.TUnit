using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;

namespace MetricsAssertions.Tests;

/// <summary>
/// <see cref="MeasurementSet.Values"/> is built once per set, and <see cref="MeterCapture.InstrumentNames"/> hands out a
/// snapshot that a later <c>Add</c> leaves alone, while a replaced instrument keeps its place.
/// </summary>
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
        await Assert.That(set.Values).IsEquivalentTo([3d, 4d]);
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
    }
}
