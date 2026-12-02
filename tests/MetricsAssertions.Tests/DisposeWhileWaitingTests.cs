using System;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;

namespace MetricsAssertions.Tests;

/// <summary>
/// Pins what a pending wait does when its capture is disposed (v0.8.0): it fails with
/// <see cref="ObjectDisposedException"/> instead of never ending, for a capture of every instrument, for a flow-scoped
/// capture of one instrument, and for a capture of one instrument; a wait started after the dispose throws at once.
/// </summary>
[Timeout(10_000)]
internal sealed class DisposeWhileWaitingTests
{
    /// <summary>A wait on an instrument of a capture of every instrument, pending at the dispose, fails; a wait after it
    /// throws.</summary>
    [Test]
    public async Task AllInstruments_PendingWait_FailsOnDispose(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.Dispose.All");
        var capture = MeterCapture.For(meter).AddAllInstruments();
        var pending = capture["orders.placed"].WaitForAsync(1, cancellationToken);

        capture.Dispose();

        await Assert.That(() => pending.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken)).Throws<ObjectDisposedException>()
            .WithMessageContaining("Object name: 'MetricsAssertions.MeterCapture'", StringComparison.Ordinal);
        await Assert.That(() => capture["orders.placed"].WaitForAsync(1, cancellationToken)).Throws<ObjectDisposedException>()
            .WithMessageContaining("Object name: 'MetricsAssertions.MeterCapture'", StringComparison.Ordinal);
    }

    /// <summary>A wait on a flow-scoped capture of one instrument, pending at the dispose, fails.</summary>
    [Test]
    public async Task FlowScoped_PendingWait_FailsOnDispose(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.Dispose.Flow");
        var counter = meter.CreateCounter<long>("orders.placed");
        var capture = InstrumentCapture.Of(counter).InCurrentFlow();
        var pending = capture.WaitForAsync(1, cancellationToken);

        capture.Dispose();

        await Assert.That(() => pending.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken)).Throws<ObjectDisposedException>();
    }

    /// <summary>A wait on a capture of one instrument, pending at the dispose, fails as well.</summary>
    [Test]
    public async Task OneInstrument_PendingWait_FailsOnDispose(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var meter = new Meter("MetricsAssertions.Tests.Dispose.One");
        var counter = meter.CreateCounter<long>("orders.placed");
        var capture = InstrumentCapture.Of(counter);
        var pending = capture.WaitForAsync(1, cancellationToken);

        capture.Dispose();

        await Assert.That(() => pending.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken)).Throws<ObjectDisposedException>();
    }
}
