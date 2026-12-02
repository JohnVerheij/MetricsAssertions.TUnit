using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace MetricsAssertions;

/// <summary>
/// A single-instrument measurement capture, built on the first-party <see cref="MetricCollector{T}"/>
/// primitive (strongly typed, with built-in async waiting and an injectable <see cref="TimeProvider"/>).
/// The generic value type is erased behind a uniform <see cref="MeasurementSet"/> surface so heterogeneous
/// instruments share one assertion vocabulary and bundle into a <see cref="MeterCapture"/>.
/// <para>
/// Construct via <see cref="Of{T}(Instrument{T}, TimeProvider?)"/> (when the instrument is referenceable),
/// <see cref="OfObservable{T}"/>, or <see cref="OfName{T}(string, string, TimeProvider?)"/> (by meter + instrument name - the primitive
/// attaches even to a plain static <see cref="Meter"/>). For observable instruments, call
/// <see cref="RecordObservable"/> before reading. Dispose to release.
/// </para>
/// </summary>
public sealed class InstrumentCapture : IDisposable
{
    private readonly IDisposable? _collector;
    private readonly Func<IReadOnlyList<CapturedMeasurement>> _rawSnapshot;
    private readonly Action _recordObservable;
    private readonly Func<int, CancellationToken, Task> _wait;
    private readonly Func<int> _ignoredFromOtherFlows;
    private readonly Func<object, InstrumentCapture>? _inFlow;
    private readonly string _notScopable;
    private readonly object _token = new();
    private bool _disposed;

    /// <summary>Gets the name of the captured instrument.</summary>
    public string InstrumentName { get; }

    private InstrumentCapture(
        string instrumentName,
        IDisposable? collector,
        Func<IReadOnlyList<CapturedMeasurement>> rawSnapshot,
        Action recordObservable,
        Func<int, CancellationToken, Task> wait,
        Func<int> ignoredFromOtherFlows,
        Func<object, InstrumentCapture>? inFlow,
        string notScopable = "The capture is already scoped to the current flow.")
    {
        InstrumentName = instrumentName;
        _collector = collector;
        _rawSnapshot = rawSnapshot;
        _recordObservable = recordObservable;
        _wait = wait;
        _ignoredFromOtherFlows = ignoredFromOtherFlows;
        _inFlow = inFlow;
        _notScopable = notScopable;
    }

    /// <summary>Captures the supplied (referenceable) instrument.</summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="instrument">The instrument to capture.</param>
    /// <param name="timeProvider">An optional clock for measurement timestamps; <see cref="WaitForAsync"/> does not use it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrument"/> is <see langword="null"/>.</exception>
    public static InstrumentCapture Of<T>(Instrument<T> instrument, TimeProvider? timeProvider = null) where T : struct
    {
        ArgumentNullException.ThrowIfNull(instrument);
        return Wrap(instrument.Name, new MetricCollector<T>(instrument, timeProvider),
            token => InFlow<T>(token, instrument.Name, i => ReferenceEquals(i, instrument), timeProvider));
    }

    /// <summary>Captures the supplied (referenceable) observable instrument.</summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="instrument">The observable instrument to capture.</param>
    /// <param name="timeProvider">An optional clock for measurement timestamps; <see cref="WaitForAsync"/> does not use it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrument"/> is <see langword="null"/>.</exception>
    public static InstrumentCapture OfObservable<T>(ObservableInstrument<T> instrument, TimeProvider? timeProvider = null) where T : struct
    {
        ArgumentNullException.ThrowIfNull(instrument);
        return Wrap(instrument.Name, new MetricCollector<T>(instrument, timeProvider),
            token => InFlow<T>(token, instrument.Name, i => ReferenceEquals(i, instrument), timeProvider));
    }

    /// <summary>
    /// Captures the instrument named <paramref name="instrumentName"/> on the meter named
    /// <paramref name="meterName"/> (no instrument reference required). The meter is matched with no
    /// scope, so this captures a meter created directly (<c>new Meter(name)</c>) but not one created by
    /// an <see cref="System.Diagnostics.Metrics.IMeterFactory"/> (whose meters carry a scope). For the
    /// DI path, use <see cref="OfName{T}(object?, string, string, TimeProvider?)"/>.
    /// </summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="meterName">The meter name.</param>
    /// <param name="instrumentName">The instrument name.</param>
    /// <param name="timeProvider">An optional clock for measurement timestamps; <see cref="WaitForAsync"/> does not use it.</param>
    public static InstrumentCapture OfName<T>(string meterName, string instrumentName, TimeProvider? timeProvider = null) where T : struct
        => OfName<T>(meterScope: null, meterName, instrumentName, timeProvider);

    /// <summary>
    /// Captures the instrument named <paramref name="instrumentName"/> on the meter named
    /// <paramref name="meterName"/> whose <see cref="System.Diagnostics.Metrics.Meter.Scope"/> equals
    /// <paramref name="meterScope"/>. A meter created by an
    /// <see cref="System.Diagnostics.Metrics.IMeterFactory"/> carries the factory as its scope (the
    /// standard ASP.NET Core DI metrics path), so pass that factory here; a null scope only matches a
    /// meter created directly and would silently capture nothing from a factory-created meter.
    /// </summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="meterScope">The meter scope to match: the <c>IMeterFactory</c> instance for a
    /// DI-created meter, or null for a meter created directly.</param>
    /// <param name="meterName">The meter name.</param>
    /// <param name="instrumentName">The instrument name.</param>
    /// <param name="timeProvider">An optional clock for measurement timestamps; <see cref="WaitForAsync"/> does not use it.</param>
    /// <exception cref="ArgumentException"><paramref name="meterScope"/> is a <see cref="TimeProvider"/> or a
    /// <see cref="Meter"/>, almost always passed there by mistake. Capture a meter whose scope really is one of these
    /// by instance with <see cref="OfName{T}(Meter, string, TimeProvider?)"/>.</exception>
    public static InstrumentCapture OfName<T>(object? meterScope, string meterName, string instrumentName, TimeProvider? timeProvider = null) where T : struct
    {
        MeterScopeGuard.ThrowIfNotAScope(meterScope, nameof(meterScope));
        return Wrap(instrumentName, new MetricCollector<T>(meterScope, meterName, instrumentName, timeProvider),
            token => InFlow<T>(token, instrumentName, i => string.Equals(i.Name, instrumentName, StringComparison.Ordinal)
                && string.Equals(i.Meter.Name, meterName, StringComparison.Ordinal) && Equals(i.Meter.Scope, meterScope),
                timeProvider));
    }

    /// <summary>
    /// Captures the instrument named <paramref name="instrumentName"/> on <paramref name="meter"/> itself.
    /// Unlike capture by meter name, an instrument of another meter with the same name and scope (for example
    /// one created by a test running in parallel) is not captured.
    /// </summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="meter">The meter instance whose instrument to capture.</param>
    /// <param name="instrumentName">The instrument name.</param>
    /// <param name="timeProvider">An optional clock for measurement timestamps; <see cref="WaitForAsync"/> does not use it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="meter"/> or <paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    public static InstrumentCapture OfName<T>(Meter meter, string instrumentName, TimeProvider? timeProvider = null) where T : struct
    {
        ArgumentNullException.ThrowIfNull(meter);
        ArgumentNullException.ThrowIfNull(instrumentName);
        return Wrap(instrumentName, new MetricCollector<T>(meter, instrumentName, timeProvider),
            token => InFlow<T>(token, instrumentName, i => string.Equals(i.Name, instrumentName, StringComparison.Ordinal)
                && ReferenceEquals(i.Meter, meter), timeProvider));
    }

    /// <summary>
    /// Returns a capture of the same instrument that records only the measurements emitted in the async flow of the
    /// code that calls this method: that flow, and the flows it starts afterwards (<see langword="await"/>
    /// continuations, <c>Task.Run</c>, <c>Parallel.ForEachAsync</c>, <c>ThreadPool.QueueUserWorkItem</c>, timers). A
    /// measurement of a test running in parallel is not recorded, even from the same static meter. This capture is
    /// disposed, and what it recorded before the call is not carried over (it is not scoped to the flow), so call it on
    /// the capture just created and keep the one it returns:
    /// <c>using var capture = InstrumentCapture.OfName&lt;long&gt;(meter, "orders").InCurrentFlow();</c>. The returned
    /// capture attaches to every matching instrument in the process, not the first one only, so a meter created per test
    /// is not missed.
    /// <para>
    /// The flow rule has the limits described at <see cref="MeterCapture.InCurrentFlow"/>: a capture created inside an
    /// awaited async method does not reach the caller, and measurements emitted by a thread started with
    /// <c>ExecutionContext.SuppressFlow()</c>, or by a service or thread that was already running before this call, are
    /// not recorded. If other flows emitted to the instrument, <see cref="MeasurementSet.Describe"/> (and so every
    /// failure message) says how many measurements the returned capture ignored.
    /// </para>
    /// </summary>
    /// <returns>A flow-scoped capture of the same instrument; this capture is disposed.</returns>
    /// <exception cref="ObjectDisposedException">The capture is disposed.</exception>
    /// <exception cref="InvalidOperationException">The capture is already flow-scoped, or it is an instrument of a
    /// <see cref="MeterCapture"/> that records every instrument (<see cref="MeterCapture.AddAllInstruments"/>), which is
    /// scoped with that capture.</exception>
    public InstrumentCapture InCurrentFlow()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        if (_inFlow is null)
            throw new InvalidOperationException(_notScopable);
        var scoped = _inFlow(FlowContext.Enter());
        Dispose();
        return scoped;
    }

    private static InstrumentCapture Wrap<T>(string name, MetricCollector<T> collector, Func<object, InstrumentCapture> inFlow) where T : struct
        => new(
            name,
            collector,
            rawSnapshot: () => [.. collector.GetMeasurementSnapshot().Select(m =>
                new CapturedMeasurement(name, Convert.ToDouble(m.Value, CultureInfo.InvariantCulture), m.Tags, m.Timestamp))],
            recordObservable: collector.RecordObservableInstruments,
            wait: collector.WaitForMeasurementsAsync,
            ignoredFromOtherFlows: static () => 0,
            inFlow: inFlow);

    /// <summary>
    /// Captures the named instrument of the matching meters, recording only the measurements emitted in the async flow
    /// identified by <paramref name="flowToken"/>. Every matching instrument is captured, not the first one only.
    /// </summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="flowToken">The token of the flow to record, from <see cref="FlowContext.Enter"/>.</param>
    /// <param name="instrumentName">The instrument name.</param>
    /// <param name="matches">Decides which published instruments are captured.</param>
    /// <param name="timeProvider">An optional clock for measurement timestamps.</param>
    /// <returns>The capture.</returns>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not a value type an instrument can have.</exception>
    internal static InstrumentCapture InFlow<T>(object flowToken, string instrumentName, Func<Instrument, bool> matches, TimeProvider? timeProvider)
        where T : struct
    {
        MeasurementRecorder.ThrowIfNoInstrumentType<T>();
        var recorder = new MeasurementRecorder(typeof(InstrumentCapture), flowToken, MeasurementRecorder.OfType<T>(matches), timeProvider);
        return new(
            instrumentName,
            recorder,
            rawSnapshot: () => recorder.Snapshot(instrumentName: null),
            recordObservable: recorder.RecordObservable,
            wait: (count, cancellationToken) => recorder.WaitAsync(instrumentName: null, count, cancellationToken),
            ignoredFromOtherFlows: () => recorder.IgnoredFromOtherFlows(instrumentName: null),
            inFlow: null);
    }

    /// <summary>
    /// Returns the capture of one instrument of a <see cref="MeterCapture"/> that records every instrument: a view of the
    /// measurements <paramref name="recorder"/> keeps under <paramref name="instrumentName"/>. The view does not own the
    /// recorder; the meter capture disposes it.
    /// </summary>
    /// <param name="recorder">The recorder of the whole meter.</param>
    /// <param name="instrumentName">The instrument name.</param>
    /// <returns>The view.</returns>
    internal static InstrumentCapture View(MeasurementRecorder recorder, string instrumentName)
        => new(
            instrumentName,
            collector: null,
            rawSnapshot: () => recorder.Snapshot(instrumentName),
            recordObservable: recorder.RecordObservable,
            wait: (count, cancellationToken) => recorder.WaitAsync(instrumentName, count, cancellationToken),
            ignoredFromOtherFlows: () => recorder.IgnoredFromOtherFlows(instrumentName),
            inFlow: null,
            notScopable: "An instrument of a MeterCapture that records every instrument is scoped with that capture: call InCurrentFlow on the MeterCapture, before AddAllInstruments.");

    /// <summary>Gets how many measurements of the captured instruments other flows emitted, which a flow-scoped capture ignores (0 otherwise).</summary>
    internal int IgnoredFromOtherFlows => _ignoredFromOtherFlows();

    /// <summary>Gets a snapshot of every captured measurement as a queryable, assertable set.</summary>
    public MeasurementSet Measurements => new(_rawSnapshot(), _ignoredFromOtherFlows());

    /// <summary>Returns the subset of captured measurements carrying a tag <paramref name="key"/>=<paramref name="value"/>.</summary>
    /// <param name="key">The tag key to match.</param>
    /// <param name="value">The tag value to match: by its invariant text, or with <see cref="TagValue.Exactly"/> by type
    /// and value.</param>
    public MeasurementSet Tagged(string key, object? value) => Measurements.Tagged(key, value);

    /// <summary>Gets the net total of all captured values (the running total of a counter / up-down counter).</summary>
    /// <exception cref="OverflowException">The values sum to something no <see cref="long"/> can hold; see
    /// <see cref="MeasurementSet.Total"/>.</exception>
    public long Total => Measurements.Total;

    /// <summary>Gets how many measurements were captured.</summary>
    public int Count => _rawSnapshot().Count;

    /// <summary>Gets the most recent captured value, or <see langword="null"/> when none were captured.</summary>
    public double? LastValue => Measurements.LastValue;

    /// <summary>Takes a baseline at the current point in the stream for a later <see cref="Since"/> delta.</summary>
    public MeasurementBaseline Snapshot() => new(_rawSnapshot().Count, _token);

    /// <summary>Returns only the measurements captured after <paramref name="baseline"/> was taken.</summary>
    /// <param name="baseline">A baseline previously returned by this capture's <see cref="Snapshot"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="baseline"/> was taken from a different capture.</exception>
    public MeasurementSet Since(MeasurementBaseline baseline)
    {
        if (!ReferenceEquals(baseline.Owner, _token))
            throw new ArgumentException("The baseline was taken from a different InstrumentCapture.", nameof(baseline));
        return new(_rawSnapshot().Skip(baseline.Count), _ignoredFromOtherFlows());
    }

    /// <summary>Pulls the current values of the instrument when it is observable (a gauge).</summary>
    public void RecordObservable() => _recordObservable();

    /// <summary>Waits until at least <paramref name="count"/> measurements have been captured.</summary>
    /// <param name="count">The minimum number of measurements to wait for.</param>
    /// <param name="cancellationToken">A token to cancel the wait.</param>
    /// <remarks>A wait that is still pending when the capture is disposed fails with <see cref="ObjectDisposedException"/>; pass a
    /// token to bound a wait in time.</remarks>
    /// <exception cref="ObjectDisposedException">The capture was disposed. Without this check the wait would never end,
    /// because a disposed capture records nothing more.</exception>
    public Task WaitForAsync(int count, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        return _wait(count, cancellationToken);
    }

    /// <summary>Returns whether at least one captured measurement carries a tag <paramref name="key"/>=<paramref name="value"/>.</summary>
    /// <param name="key">The tag key to match.</param>
    /// <param name="value">The tag value to match: by its invariant text, or with <see cref="TagValue.Exactly"/> by type
    /// and value.</param>
    public bool HasMeasurementTagged(string key, object? value) => Tagged(key, value).Count > 0;

    /// <summary>Releases the underlying collector. Reading the capture afterwards throws <see cref="ObjectDisposedException"/>;
    /// disposing it again does nothing. The capture of one instrument of a <see cref="MeterCapture"/> that records every
    /// instrument (<see cref="MeterCapture.AddAllInstruments"/>) is released with that capture, so disposing it does nothing.</summary>
    public void Dispose()
    {
        if (_collector is null)
            return;
        Volatile.Write(ref _disposed, true);
        _collector.Dispose();
    }
}
