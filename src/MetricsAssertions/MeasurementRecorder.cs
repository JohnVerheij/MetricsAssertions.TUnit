using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MetricsAssertions;

/// <summary>
/// Records the measurements of the matching instruments with an own <see cref="MeterListener"/>, for every value type an
/// instrument can have (<see cref="byte"/>, <see cref="short"/>, <see cref="int"/>, <see cref="long"/>,
/// <see cref="float"/>, <see cref="double"/>, <see cref="decimal"/>), and every matching instrument, not the first one
/// only, also one published after the recording started. With a flow token it records only the measurements emitted in
/// that async flow (see <see cref="FlowContext"/>): the listener's callback runs synchronously on the recording thread
/// inside its execution context, so the flow marker is readable there, and measurements of other flows are dropped and
/// counted. Every measurement is kept under the name of its instrument, so one recorder can serve a whole meter.
/// </summary>
internal sealed class MeasurementRecorder : IDisposable
{
    private readonly Type _owner;
    private readonly object? _flowToken;
    private readonly TimeProvider _timeProvider;
    private readonly MeterListener _listener = new();
    private readonly Lock _gate = new();
    private readonly List<CapturedMeasurement> _measurements = [];
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _ignored = new(StringComparer.Ordinal);
    private readonly List<string> _published = [];
    private readonly HashSet<string> _publishedNames = new(StringComparer.Ordinal);
    private readonly List<Waiter> _waiters = [];
    private bool _disposed;

    /// <summary>Starts recording.</summary>
    /// <param name="owner">The public capture type that owns the recorder, named when a read or a wait meets a disposed
    /// recorder.</param>
    /// <param name="flowToken">The token of the flow to record, from <see cref="FlowContext.Enter"/>, or
    /// <see langword="null"/> to record every flow.</param>
    /// <param name="matches">Decides which published instruments are recorded.</param>
    /// <param name="timeProvider">The clock for the measurement timestamps, or <see langword="null"/> for the system clock.</param>
    internal MeasurementRecorder(Type owner, object? flowToken, Func<Instrument, bool> matches, TimeProvider? timeProvider)
    {
        _owner = owner;
        _flowToken = flowToken;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (!matches(instrument))
                return;
            lock (_gate)
            {
                if (_publishedNames.Add(instrument.Name))
                    _published.Add(instrument.Name);
            }

            listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<byte>(OnMeasurement);
        _listener.SetMeasurementEventCallback<short>(OnMeasurement);
        _listener.SetMeasurementEventCallback<int>(OnMeasurement);
        _listener.SetMeasurementEventCallback<long>(OnMeasurement);
        _listener.SetMeasurementEventCallback<float>(OnMeasurement);
        _listener.SetMeasurementEventCallback<double>(OnMeasurement);
        _listener.SetMeasurementEventCallback<decimal>(OnMeasurement);
        _listener.Start();
    }

    /// <summary>Returns a test that matches only the instruments of value type <typeparamref name="T"/> that
    /// <paramref name="matches"/> accepts: a same-named instrument of another value type is not recorded, and its
    /// observable callback does not run on <see cref="RecordObservable"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="matches">The test to narrow.</param>
    /// <returns>The narrowed test.</returns>
    internal static Func<Instrument, bool> OfType<T>(Func<Instrument, bool> matches) where T : struct
        => instrument => instrument is Instrument<T> or ObservableInstrument<T> && matches(instrument);

    /// <summary>Throws when <typeparamref name="T"/> is not a value type an instrument can have, as a
    /// <c>MetricCollector</c> and a <see cref="MeterListener"/> do: no instrument of it exists, so a capture of it would
    /// stay empty and a zero-count assertion would pass.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not <see cref="byte"/>, <see cref="short"/>,
    /// <see cref="int"/>, <see cref="long"/>, <see cref="float"/>, <see cref="double"/> or <see cref="decimal"/>.</exception>
    internal static void ThrowIfNoInstrumentType<T>() where T : struct
    {
        if (typeof(T) != typeof(byte) && typeof(T) != typeof(short) && typeof(T) != typeof(int) && typeof(T) != typeof(long)
            && typeof(T) != typeof(float) && typeof(T) != typeof(double) && typeof(T) != typeof(decimal))
        {
            throw new InvalidOperationException(
                typeof(T).Name + " is not a value type an instrument can have (byte, short, int, long, float, double or decimal), so no instrument of it can be captured.");
        }
    }

    /// <summary>Returns the names of the recorded instruments, each once, in the order they were published.</summary>
    /// <returns>The names.</returns>
    internal IReadOnlyList<string> PublishedNames()
    {
        lock (_gate)
            return [.. _published];
    }

    /// <summary>Returns whether an instrument named <paramref name="instrumentName"/> is recorded.</summary>
    /// <param name="instrumentName">The instrument name.</param>
    /// <returns><see langword="true"/> when a matching instrument of that name was published.</returns>
    internal bool IsPublished(string instrumentName)
    {
        lock (_gate)
            return _publishedNames.Contains(instrumentName);
    }

    /// <summary>Returns how many measurements were ignored because another flow emitted them.</summary>
    /// <param name="instrumentName">The instrument to count for, or <see langword="null"/> for all.</param>
    /// <returns>The count, 0 when the recorder records every flow.</returns>
    internal int IgnoredFromOtherFlows(string? instrumentName)
    {
        lock (_gate)
            return instrumentName is null ? _ignored.Values.Sum() : _ignored.GetValueOrDefault(instrumentName);
    }

    /// <summary>Returns a copy of the measurements recorded so far, in arrival order.</summary>
    /// <param name="instrumentName">The instrument to return the measurements of, or <see langword="null"/> for all.</param>
    /// <returns>The recorded measurements.</returns>
    /// <exception cref="ObjectDisposedException">The recorder was disposed, as reading a disposed <c>MetricCollector</c> does.</exception>
    internal IReadOnlyList<CapturedMeasurement> Snapshot(string? instrumentName)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, _owner);
            return instrumentName is null
                ? [.. _measurements]
                : [.. _measurements.Where(m => string.Equals(m.InstrumentName, instrumentName, StringComparison.Ordinal))];
        }
    }

    /// <summary>Pulls the current values of the recorded observable instruments, in the calling flow.</summary>
    /// <exception cref="ObjectDisposedException">The recorder was disposed.</exception>
    internal void RecordObservable()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), _owner);
        _listener.RecordObservableInstruments();
    }

    /// <summary>Waits until at least <paramref name="count"/> measurements were recorded.</summary>
    /// <param name="instrumentName">The instrument to count for, or <see langword="null"/> for all.</param>
    /// <param name="count">The minimum number of recorded measurements.</param>
    /// <param name="cancellationToken">A token to cancel the wait.</param>
    /// <returns>A task that completes when the count is reached, or is canceled with the token.</returns>
    /// <exception cref="ObjectDisposedException">The recorder was disposed: it records nothing more, so the wait would never
    /// end.</exception>
    internal Task WaitAsync(string? instrumentName, int count, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = new Waiter(instrumentName, count, completion, cancellationToken);

        // Register before an emitter can see the waiter, so the registration an emitter removes is always the real one. A
        // token that is already canceled runs Cancel here, which completes the wait as canceled.
        if (cancellationToken.CanBeCanceled)
            waiter.Registration = cancellationToken.Register(() => Cancel(waiter));

        // The disposed check is under the gate, as Dispose sets the flag and takes the pending waits under it: a wait is
        // either refused here or faulted there, never left pending.
        bool disposed;
        bool reached;
        lock (_gate)
        {
            disposed = _disposed;
            reached = !disposed && CountOf(instrumentName) >= count;
            if (!disposed && !reached && !completion.Task.IsCompleted)
            {
                _waiters.Add(waiter);
                return completion.Task;
            }
        }

        waiter.Registration.Unregister();
        ObjectDisposedException.ThrowIf(disposed, _owner);
        return reached ? Task.CompletedTask : completion.Task;
    }

    /// <summary>Stops the listener: no measurement is recorded after this call, and a wait still pending fails with
    /// <see cref="ObjectDisposedException"/>, as it could not end otherwise.</summary>
    public void Dispose()
    {
        List<Waiter> pending;
        lock (_gate)
        {
            _disposed = true;
            pending = [.. _waiters];
            _waiters.Clear();
        }

        foreach (var waiter in pending)
        {
            waiter.Registration.Unregister();
            waiter.Completion.TrySetException(new ObjectDisposedException(_owner.FullName, "The capture was disposed before the wait ended."));
        }

        _listener.Dispose();
    }

    /// <summary>Returns how many measurements were recorded; called under the gate.</summary>
    /// <param name="instrumentName">The instrument to count for, or <see langword="null"/> for all.</param>
    /// <returns>The count.</returns>
    private int CountOf(string? instrumentName)
        => instrumentName is null ? _measurements.Count : _counts.GetValueOrDefault(instrumentName);

    /// <summary>Removes a pending wait and cancels it.</summary>
    /// <param name="waiter">The wait whose token was canceled.</param>
    private void Cancel(Waiter waiter)
    {
        // Under the gate, so a wait canceled while WaitAsync registers is never added to the pending list.
        lock (_gate)
        {
            _waiters.Remove(waiter);
            waiter.Completion.TrySetCanceled(waiter.Token);
        }
    }

    /// <summary>Records one measurement of a matching instrument, or counts it as ignored when another flow emitted it.</summary>
    /// <typeparam name="T">The value type of the instrument.</typeparam>
    /// <param name="instrument">The instrument.</param>
    /// <param name="measurement">The value.</param>
    /// <param name="tags">The tags.</param>
    /// <param name="state">The listener state (unused).</param>
    private void OnMeasurement<T>(Instrument instrument, T measurement, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
        where T : struct
    {
        if (_flowToken is not null && !FlowContext.Contains(_flowToken))
        {
            lock (_gate)
                _ignored[instrument.Name] = _ignored.GetValueOrDefault(instrument.Name) + 1;
            return;
        }

        var tagMap = new Dictionary<string, object?>(tags.Length, StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> tag in tags)
            tagMap[tag.Key] = tag.Value;

        Record(new CapturedMeasurement(
            instrument.Name,
            Convert.ToDouble(measurement, CultureInfo.InvariantCulture),
            tagMap,
            _timeProvider.GetUtcNow()));
    }

    /// <summary>Keeps <paramref name="captured"/> and completes the waits whose count it reaches, outside the gate.</summary>
    /// <param name="captured">The measurement to keep.</param>
    private void Record(CapturedMeasurement captured)
    {
        List<Waiter>? ready = null;
        lock (_gate)
        {
            _measurements.Add(captured);
            _counts[captured.InstrumentName] = _counts.GetValueOrDefault(captured.InstrumentName) + 1;
            for (int i = _waiters.Count - 1; i >= 0; i--)
            {
                if (_waiters[i].Count > CountOf(_waiters[i].InstrumentName))
                    continue;
                (ready ??= []).Add(_waiters[i]);
                _waiters.RemoveAt(i);
            }
        }

        foreach (Waiter waiter in ready ?? [])
        {
            waiter.Registration.Unregister();
            waiter.Completion.TrySetResult();
        }
    }

    /// <summary>A pending <see cref="WaitAsync"/>: the instrument and count it waits for, its completion and its cancellation.</summary>
    /// <param name="instrumentName">The instrument the wait counts for, or <see langword="null"/> for all.</param>
    /// <param name="count">The measurement count that completes the wait.</param>
    /// <param name="completion">The completion of the wait.</param>
    /// <param name="token">The token that cancels the wait.</param>
    private sealed class Waiter(string? instrumentName, int count, TaskCompletionSource completion, CancellationToken token)
    {
        /// <summary>Gets the instrument the wait counts for, or <see langword="null"/> for all.</summary>
        internal string? InstrumentName { get; } = instrumentName;

        /// <summary>Gets the measurement count that completes the wait.</summary>
        internal int Count { get; } = count;

        /// <summary>Gets the completion of the wait.</summary>
        internal TaskCompletionSource Completion { get; } = completion;

        /// <summary>Gets the token that cancels the wait.</summary>
        internal CancellationToken Token { get; } = token;

        /// <summary>Gets or sets the registration that cancels the wait with the caller's token.</summary>
        internal CancellationTokenRegistration Registration { get; set; }
    }
}
