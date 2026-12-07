using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace MetricsAssertions;

/// <summary>
/// A meter-wide measurement capture: a bundle of per-instrument <see cref="InstrumentCapture"/> (each backed by a
/// <see cref="MetricCollector{T}"/>), or with <see cref="AddAllInstruments"/> every instrument of the meter through one
/// listener. Built fluently
/// for a known instrument set - strongly typed at construction, uniform to query and assert - for tests
/// that need to assert across several instruments of one meter at once (e.g. an observable-gauge scrape).
/// <para>
/// Build with <c>For</c> + <c>Add*</c>, or with <see cref="AddAllInstruments"/> for every instrument of the meter without
/// naming each; query per instrument via the indexer or
/// <see cref="CounterTotal"/> / <see cref="Samples"/> / <see cref="MeasurementCount"/>, or across all via
/// <see cref="Measurements"/>. Call <see cref="RecordObservable"/> before reading observable gauges. A clock
/// passed to <c>For</c> applies to every bundled instrument.
/// </para>
/// <para>
/// Capture by meter name is process-wide: each bundled instrument attaches to the first instrument in the
/// process with that meter name, scope and instrument name (a capture of every instrument, to every such instrument of
/// every meter with that name and scope), and records every measurement that instrument receives,
/// whichever test or thread emits it. With a static meter, that is the instrument every test emits to, so the
/// measurements of a test running in parallel land in this capture too. A keyed <c>[NotInParallel]</c> does not
/// prevent that: it only serializes the tests that carry the same key, and any other test that emits to the meter
/// keeps running. With a meter created per test, the capture can attach to another test's instrument and miss
/// this test's measurements.
/// </para>
/// <para>
/// For isolation, scope the capture to the async flow of the test with <see cref="InCurrentFlow"/> (the first remedy for a
/// static meter), capture the <see cref="Meter"/> instance itself with <see cref="For(Meter)"/>, create the
/// meter through a per-test <see cref="IMeterFactory"/> and pass it as the scope, or serialize every test that emits to
/// the meter with an un-keyed <c>[NotInParallel]</c>.
/// </para>
/// </summary>
public sealed class MeterCapture : IDisposable
{
    private readonly Dictionary<string, InstrumentCapture> _instruments = new(StringComparer.Ordinal);

    /// <summary>The names of the bundled instruments, in the order they were added. Replaced, not changed, when an
    /// instrument is added, so <see cref="InstrumentNames"/> hands out a snapshot without copying on every read.</summary>
    private IReadOnlyList<string> _names = [];
    private readonly object? _meterScope;
    private readonly Meter? _meter;
    private readonly TimeProvider? _timeProvider;
    private object? _flowToken;
    private AllInstruments? _all;

    /// <summary>Gets the meter name this capture is scoped to.</summary>
    public string MeterName { get; }

    private MeterCapture(string meterName, object? meterScope, Meter? meter, TimeProvider? timeProvider)
    {
        MeterName = meterName;
        _meterScope = meterScope;
        _meter = meter;
        _timeProvider = timeProvider;
    }

    /// <summary>Begins building a capture for the meter named <paramref name="meterName"/> created
    /// directly (<c>new Meter(name)</c>, no scope), on the system clock. For a meter created by an
    /// <see cref="IMeterFactory"/>, use <see cref="For(string, object?)"/>.</summary>
    /// <param name="meterName">The meter name to capture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="meterName"/> is <see langword="null"/>.</exception>
    public static MeterCapture For(string meterName)
        => Create(meterName, meterScope: null, timeProvider: null);

    /// <summary>Begins building a capture for the meter named <paramref name="meterName"/> created
    /// directly (<c>new Meter(name)</c>, no scope), with <paramref name="timeProvider"/> as the clock for
    /// every instrument added to it.</summary>
    /// <param name="meterName">The meter name to capture.</param>
    /// <param name="timeProvider">The clock for the measurement timestamps of every bundled instrument,
    /// or <see langword="null"/> for the system clock.</param>
    /// <exception cref="ArgumentNullException"><paramref name="meterName"/> is <see langword="null"/>.</exception>
    public static MeterCapture For(string meterName, TimeProvider? timeProvider)
        => Create(meterName, meterScope: null, timeProvider);

    /// <summary>Begins building a capture for the meter named <paramref name="meterName"/> whose
    /// <see cref="Meter.Scope"/> equals <paramref name="meterScope"/>, on the system clock. Pass the
    /// <see cref="IMeterFactory"/> instance for a DI-created meter; a null scope only matches a
    /// directly-created meter and would capture nothing from a factory-created one.</summary>
    /// <param name="meterName">The meter name to capture.</param>
    /// <param name="meterScope">The meter scope to match (the <c>IMeterFactory</c> instance, or null).</param>
    /// <exception cref="ArgumentNullException"><paramref name="meterName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="meterScope"/> is a <see cref="TimeProvider"/>
    /// or a <see cref="Meter"/>, almost always passed there by mistake. Capture a meter whose scope really is one
    /// of these by instance with <see cref="For(Meter)"/>.</exception>
    public static MeterCapture For(string meterName, object? meterScope)
        => Create(meterName, meterScope, timeProvider: null);

    /// <summary>Begins building a capture for the meter named <paramref name="meterName"/> whose
    /// <see cref="Meter.Scope"/> equals <paramref name="meterScope"/>, with
    /// <paramref name="timeProvider"/> as the clock for every instrument added to it.</summary>
    /// <param name="meterName">The meter name to capture.</param>
    /// <param name="meterScope">The meter scope to match (the <c>IMeterFactory</c> instance, or null).</param>
    /// <param name="timeProvider">The clock for the measurement timestamps of every bundled instrument,
    /// or <see langword="null"/> for the system clock.</param>
    /// <exception cref="ArgumentNullException"><paramref name="meterName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="meterScope"/> is a <see cref="TimeProvider"/>
    /// or a <see cref="Meter"/>, almost always passed there by mistake. Capture a meter whose scope really is one
    /// of these by instance with <see cref="For(Meter)"/>.</exception>
    public static MeterCapture For(string meterName, object? meterScope, TimeProvider? timeProvider)
        => Create(meterName, meterScope, timeProvider);

    /// <summary>Begins building a capture for the instruments of <paramref name="meter"/> itself, on the
    /// system clock. Unlike capture by name, another meter with the same name and scope (for example one
    /// created by a test running in parallel) is not captured.</summary>
    /// <param name="meter">The meter instance to capture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="meter"/> is <see langword="null"/>.</exception>
    public static MeterCapture For(Meter meter) => For(meter, timeProvider: null);

    /// <summary>Begins building a capture for the instruments of <paramref name="meter"/> itself, with
    /// <paramref name="timeProvider"/> as the clock for every instrument added to it. Unlike capture by
    /// name, another meter with the same name and scope is not captured.</summary>
    /// <param name="meter">The meter instance to capture.</param>
    /// <param name="timeProvider">The clock for the measurement timestamps of every bundled instrument,
    /// or <see langword="null"/> for the system clock.</param>
    /// <exception cref="ArgumentNullException"><paramref name="meter"/> is <see langword="null"/>.</exception>
    public static MeterCapture For(Meter meter, TimeProvider? timeProvider)
    {
        ArgumentNullException.ThrowIfNull(meter);
        return new MeterCapture(meter.Name, meter.Scope, meter, timeProvider);
    }

    private static MeterCapture Create(string meterName, object? meterScope, TimeProvider? timeProvider)
    {
        ArgumentNullException.ThrowIfNull(meterName);
        MeterScopeGuard.ThrowIfNotAScope(meterScope, nameof(meterScope));
        return new MeterCapture(meterName, meterScope, meter: null, timeProvider);
    }

    /// <summary>Adds the named instrument (typically a counter / up-down counter / histogram) to the bundle,
    /// on the capture's clock.</summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="instrumentName">The instrument name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The capture records every instrument (<see cref="AddAllInstruments"/>),
    /// or <typeparamref name="T"/> is not a value type an instrument can have (<see cref="byte"/>, <see cref="short"/>,
    /// <see cref="int"/>, <see cref="long"/>, <see cref="float"/>, <see cref="double"/>, <see cref="decimal"/>).</exception>
    public MeterCapture Add<T>(string instrumentName) where T : struct
    {
        ArgumentNullException.ThrowIfNull(instrumentName);
        ThrowIfAllInstruments();
        if (_flowToken is not null)
        {
            Replace(instrumentName, InstrumentCapture.InFlow<T>(_flowToken, instrumentName, MatchesNamedInstrument(instrumentName), _timeProvider));
            return this;
        }

        Replace(instrumentName, _meter is null
            ? InstrumentCapture.OfName<T>(_meterScope, MeterName, instrumentName, _timeProvider)
            : InstrumentCapture.OfName<T>(_meter, instrumentName, _timeProvider));
        return this;
    }

    /// <summary>Adds the referenceable instrument to the bundle, on the capture's clock.</summary>
    /// <typeparam name="T">The instrument's value type.</typeparam>
    /// <param name="instrument">The instrument to capture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrument"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="instrument"/> belongs to a different meter than the
    /// captured one.</exception>
    /// <exception cref="InvalidOperationException">The capture records every instrument (<see cref="AddAllInstruments"/>).</exception>
    public MeterCapture Add<T>(Instrument<T> instrument) where T : struct
    {
        ArgumentNullException.ThrowIfNull(instrument);
        ThrowIfAllInstruments();
        if (!IsCapturedMeter(instrument.Meter))
            throw new ArgumentException(
                _meter is null
                    ? $"Instrument '{instrument.Name}' belongs to meter '{instrument.Meter.Name}', not the captured meter '{MeterName}' with the matching scope; the meter name and scope must both match."
                    : $"Instrument '{instrument.Name}' belongs to a different Meter instance than the captured meter '{MeterName}'; a capture created from a Meter only accepts instruments of that instance.",
                nameof(instrument));
        Replace(instrument.Name, _flowToken is null
            ? InstrumentCapture.Of(instrument, _timeProvider)
            : InstrumentCapture.InFlow<T>(_flowToken, instrument.Name, i => ReferenceEquals(i, instrument), _timeProvider));
        return this;
    }

    /// <summary>
    /// Makes this capture record only the measurements emitted in the async flow of the code that calls this method:
    /// that flow, and the flows it starts afterwards (<see langword="await"/> continuations, <c>Task.Run</c>,
    /// <c>Parallel.ForEachAsync</c>, <c>ThreadPool.QueueUserWorkItem</c>, timers). A measurement of a test running in
    /// parallel is not recorded, even from the same static meter. Call it right after <c>For</c>, before the first
    /// <c>Add</c>. Every instrument added afterwards attaches to every matching instrument in the process, not the first
    /// one only, so a meter created per test is not missed.
    /// <para>
    /// What the flow rule does not cover: a capture created inside an awaited async method does not reach the caller
    /// (the marker does not flow back up), so create it in the test method or in a synchronous helper; measurements
    /// emitted by a thread started with <c>ExecutionContext.SuppressFlow()</c>, or by a service or thread that was already
    /// running before this call, are not recorded. When such an emission is the one under test, use capture by
    /// <see cref="For(Meter)"/> or a serialized test instead. If other flows emitted to the same instruments, a
    /// flow-scoped capture's <see cref="MeasurementSet.Describe"/> (and so every failure message) says how many
    /// measurements it ignored.
    /// </para>
    /// </summary>
    /// <returns>This capture.</returns>
    /// <exception cref="InvalidOperationException">The capture is already flow-scoped, or an instrument was already added
    /// (also by <see cref="AddAllInstruments"/>).</exception>
    public MeterCapture InCurrentFlow()
    {
        if (_flowToken is not null)
            throw new InvalidOperationException("The capture is already scoped to the current flow.");
        if (_instruments.Count > 0 || _all is not null)
            throw new InvalidOperationException("InCurrentFlow must be called before the first Add or AddAllInstruments: an instrument that was added earlier is not scoped to the flow.");
        _flowToken = FlowContext.Enter();
        return this;
    }

    /// <summary>
    /// Makes this capture record every instrument of the captured meter, of any value type, without naming each: the
    /// instruments the meter has published, and those it publishes later. Use it in place of a list of <c>Add</c> calls,
    /// so a new instrument is captured without an edit, and a budget such as <c>HasSeriesCountAtMost</c> on
    /// <see cref="Measurements"/> covers every instrument by construction. Call <see cref="InCurrentFlow"/> before it to
    /// scope the capture to the async flow of the test.
    /// <para>
    /// <see cref="Contains"/> is true, and <see cref="InstrumentNames"/> holds a name, for every instrument the meter
    /// published, also one that recorded nothing yet. An assertion by name on this capture fails, and
    /// <see cref="CounterTotal"/>, <see cref="Samples"/>, <see cref="MeasurementCount"/> and <see cref="HasMeasurementTagged"/>
    /// throw, for a name the meter never published. The indexer returns the capture of one instrument, which the meter
    /// capture owns, for any name, so a wait can start before the code under test creates the instrument; for a name the
    /// meter never publishes, it reads as empty. Captured by meter name, the published names are those of every meter with
    /// the name and scope in the process, also under <see cref="InCurrentFlow"/>; capture the <see cref="Meter"/> instance
    /// to hold only its own. Two instruments of one name with different value types are kept under that one name.
    /// <see cref="Measurements"/> keeps the arrival order
    /// across instruments. <see cref="RecordObservable"/>, on this capture or on one of its instruments, pulls every
    /// observable instrument of the meter. Unlike a capture by name built with <c>Add</c>, which attaches to the first
    /// matching instrument in the process, every matching instrument is recorded, as by a flow-scoped capture.
    /// </para>
    /// </summary>
    /// <returns>This capture.</returns>
    /// <exception cref="InvalidOperationException">The capture already records every instrument, or an instrument was
    /// already added with <c>Add</c>.</exception>
    public MeterCapture AddAllInstruments()
    {
        ThrowIfAllInstruments();
        if (_instruments.Count > 0)
            throw new InvalidOperationException("AddAllInstruments takes the place of Add, and an instrument was already added: capture every instrument, or name each one.");
        _all = new AllInstruments(_flowToken, instrument => IsCapturedMeter(instrument.Meter), _timeProvider);
        return this;
    }

    /// <summary>Throws when the capture records every instrument, so a further <c>Add</c> has nothing to add.</summary>
    /// <exception cref="InvalidOperationException">The capture records every instrument.</exception>
    private void ThrowIfAllInstruments()
    {
        if (_all is not null)
            throw new InvalidOperationException("The capture already records every instrument of the meter (AddAllInstruments).");
    }

    private Func<Instrument, bool> MatchesNamedInstrument(string instrumentName)
        => instrument => string.Equals(instrument.Name, instrumentName, StringComparison.Ordinal) && IsCapturedMeter(instrument.Meter);

    private bool IsCapturedMeter(Meter meter)
        => _meter is null
            ? string.Equals(meter.Name, MeterName, StringComparison.Ordinal) && Equals(meter.Scope, _meterScope)
            : ReferenceEquals(meter, _meter);

    /// <summary>Gets the per-instrument capture for <paramref name="instrumentName"/>. For a capture of every instrument
    /// (<see cref="AddAllInstruments"/>), any name has one, also before the meter publishes the instrument, so a
    /// <see cref="InstrumentCapture.WaitForAsync"/> can start before the code under test creates it; a name the meter
    /// never publishes reads as empty there, and <see cref="Contains"/> and the assertions by name tell it apart.</summary>
    /// <param name="instrumentName">The instrument name added to the bundle, or, for a capture of every instrument, any
    /// instrument name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">The capture names its instruments with <c>Add</c>, and none named
    /// <paramref name="instrumentName"/> was added; see <see cref="Contains"/>.</exception>
    public InstrumentCapture this[string instrumentName]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(instrumentName);
            return _all is null ? _instruments[instrumentName] : _all.View(instrumentName);
        }
    }

    /// <summary>Returns whether an instrument named <paramref name="instrumentName"/> is in the capture: added to the
    /// bundle, or, for a capture of every instrument, published by the meter.</summary>
    /// <param name="instrumentName">The instrument name to look for.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    public bool Contains(string instrumentName)
    {
        ArgumentNullException.ThrowIfNull(instrumentName);
        return _all?.Recorder.IsPublished(instrumentName) ?? _instruments.ContainsKey(instrumentName);
    }

    /// <summary>Gets the names of the instruments in the capture: those added to the bundle, in the order they were added,
    /// or, for a capture of every instrument, those the meter published, in the order it published them.</summary>
    public IReadOnlyList<string> InstrumentNames => _all?.Recorder.PublishedNames() ?? _names;

    /// <summary>Gets every captured measurement across all bundled instruments as a queryable, assertable set. The
    /// measurements are grouped by instrument, in the order the instruments were added, and in arrival order within an
    /// instrument; the set does not interleave instruments by time. Each instrument is read in its own snapshot, so
    /// measurements that arrive while the set is built can show in one instrument and not in another. A capture of every
    /// instrument (<see cref="AddAllInstruments"/>) keeps the arrival order across instruments, in one snapshot.</summary>
    public MeasurementSet Measurements
        => _all is null
            ? new(_instruments.Values.SelectMany(static i => i.Measurements.All), _instruments.Values.Sum(static i => i.IgnoredFromOtherFlows))
            : new(_all.Recorder.Snapshot(instrumentName: null), _all.Recorder.IgnoredFromOtherFlows(instrumentName: null));

    /// <summary>Pulls the current values of all bundled observable instruments (gauges).</summary>
    public void RecordObservable()
    {
        if (_all is not null)
        {
            _all.Recorder.RecordObservable();
            return;
        }

        foreach (InstrumentCapture instrument in _instruments.Values)
            instrument.RecordObservable();
    }

    /// <summary>Gets the net total for a bundled counter / up-down counter.</summary>
    /// <param name="instrumentName">The instrument name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No instrument named <paramref name="instrumentName"/> is in the capture: none
    /// was added, or the meter of a capture of every instrument never published one.</exception>
    /// <exception cref="OverflowException">The values sum to something no <see cref="long"/> can hold; see
    /// <see cref="MeasurementSet.Total"/>.</exception>
    public long CounterTotal(string instrumentName) => InCapture(instrumentName).Total;

    /// <summary>Gets the samples for a bundled histogram.</summary>
    /// <param name="instrumentName">The instrument name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No instrument named <paramref name="instrumentName"/> is in the capture.</exception>
    public IReadOnlyList<double> Samples(string instrumentName) => InCapture(instrumentName).Measurements.Values;

    /// <summary>Gets the measurement count for a bundled instrument.</summary>
    /// <param name="instrumentName">The instrument name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No instrument named <paramref name="instrumentName"/> is in the capture.</exception>
    public int MeasurementCount(string instrumentName) => InCapture(instrumentName).Count;

    /// <summary>Returns whether a bundled instrument has a measurement tagged <paramref name="tagKey"/>=<paramref name="tagValue"/>.</summary>
    /// <param name="instrumentName">The instrument name.</param>
    /// <param name="tagKey">The tag key to match.</param>
    /// <param name="tagValue">The tag value to match: by its invariant text, or with <see cref="TagValue.Exactly"/> by type
    /// and value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No instrument named <paramref name="instrumentName"/> is in the capture.</exception>
    public bool HasMeasurementTagged(string instrumentName, string tagKey, object? tagValue)
        => InCapture(instrumentName).HasMeasurementTagged(tagKey, tagValue);

    /// <summary>Returns the capture of an instrument that is in the capture, for the reads by name: a capture of every
    /// instrument throws for a name its meter never published, as a bundle does for a name never added.</summary>
    /// <param name="instrumentName">The instrument name.</param>
    /// <returns>The capture of the instrument.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="instrumentName"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No instrument named <paramref name="instrumentName"/> is in the capture.</exception>
    private InstrumentCapture InCapture(string instrumentName)
        => Contains(instrumentName)
            ? this[instrumentName]
            : throw new KeyNotFoundException($"No instrument named '{instrumentName}' is in the capture of meter '{MeterName}'.");

    /// <summary>Adds a capture under <paramref name="instrumentName"/>, disposing any capture it replaces.</summary>
    private void Replace(string instrumentName, InstrumentCapture capture)
    {
        if (_instruments.TryGetValue(instrumentName, out InstrumentCapture? existing))
            existing.Dispose();
        else
            _names = [.. _names, instrumentName];
        _instruments[instrumentName] = capture;
    }

    /// <summary>Releases every bundled collector, or the recorder of a capture of every instrument.</summary>
    public void Dispose()
    {
        foreach (InstrumentCapture instrument in _instruments.Values)
            instrument.Dispose();
        _all?.Dispose();
    }

    /// <summary>The recording of a capture of every instrument: one recorder for the whole meter, and the capture of each
    /// instrument that was asked for, one per name, so a baseline taken from one is accepted by the next.</summary>
    /// <param name="flowToken">The token of the flow to record, or <see langword="null"/> to record every flow.</param>
    /// <param name="matches">Decides which published instruments belong to the captured meter.</param>
    /// <param name="timeProvider">The clock for the measurement timestamps, or <see langword="null"/> for the system clock.</param>
    private sealed class AllInstruments(object? flowToken, Func<Instrument, bool> matches, TimeProvider? timeProvider) : IDisposable
    {
        private readonly ConcurrentDictionary<string, InstrumentCapture> _views = new(StringComparer.Ordinal);

        /// <summary>Gets the recorder of the whole meter.</summary>
        internal MeasurementRecorder Recorder { get; } = new(typeof(MeterCapture), flowToken, matches, timeProvider);

        /// <summary>Returns the capture of the instrument named <paramref name="instrumentName"/>, the same one each time.</summary>
        /// <param name="instrumentName">The instrument name, published by the meter or not (yet).</param>
        /// <returns>The capture.</returns>
        internal InstrumentCapture View(string instrumentName)
            => _views.GetOrAdd(instrumentName, static (name, recorder) => InstrumentCapture.View(recorder, name), Recorder);

        /// <summary>Disposes the recorder, which every capture of one instrument reads, so those throw
        /// <see cref="ObjectDisposedException"/> afterwards too.</summary>
        public void Dispose() => Recorder.Dispose();
    }
}
