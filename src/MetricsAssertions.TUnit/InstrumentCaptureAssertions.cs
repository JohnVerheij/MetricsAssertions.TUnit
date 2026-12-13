using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using MetricsAssertions;
using TUnit.Assertions.Attributes;
using TUnit.Assertions.Core;

namespace MetricsAssertions.TUnit;

/// <summary>
/// TUnit-native fluent <c>Assert.That(capture).Has*</c> assertions over a single-instrument
/// <see cref="InstrumentCapture"/>: counter and up-down-counter totals, measurement counts, last value,
/// tag presence, and tag and series cardinality budgets. Generated via the TUnit <c>[GenerateAssertion]</c> source
/// generator (AOT-clean).
/// </summary>
public static class InstrumentCaptureAssertions
{
    /// <summary>Asserts the net total of the captured counter equals <paramref name="expected"/>.</summary>
    /// <param name="value">The instrument capture, as the receiver of the fluent assertion.</param>
    /// <param name="expected">The expected net total.</param>
    /// <remarks>A counter never decrements, so the assertion fails when a negative delta was recorded; use <c>HasUpDownCounterValue</c> for an up-down counter. It also fails, with a message, when the values sum to something no <see cref="long"/> can hold (not a number, infinite, or beyond the range of a long). A capture that recorded nothing has a total of 0, so a total of 0 passes on an empty capture; <see cref="MeterInspector"/> tells "nothing was emitted" from "the instrument does not exist".</remarks>
    /// <returns>A passing assertion when the total matches; otherwise a failing one naming both values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have counter total {expected}", InlineMethodBody = false)]
    public static AssertionResult HasCounterTotal(this InstrumentCapture value, long expected)
    {
        ArgumentNullException.ThrowIfNull(value);
        MeasurementSet set = value.Measurements;
        if (set.Min < 0)
            return MeasurementDiagnostics.Failed(set,
                "the capture recorded a negative delta, which a counter never does");
        if (MeasurementDiagnostics.TotalOutOfRange(set) is { } outOfRange)
            return outOfRange;
        return set.Total == expected
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, string.Concat("it was ", set.Total.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Asserts the net total of the captured counter is at least <paramref name="expected"/>.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="expected">The minimum expected net total.</param>
    /// <remarks>A counter never decrements, so the assertion fails when a negative delta was recorded; use <c>HasUpDownCounterValue</c> for an up-down counter. It also fails, with a message, when the values sum to something no <see cref="long"/> can hold (not a number, infinite, or beyond the range of a long). A capture that recorded nothing has a total of 0, so a total of 0 passes on an empty capture; <see cref="MeterInspector"/> tells "nothing was emitted" from "the instrument does not exist".</remarks>
    /// <returns>A passing assertion when the total is at least the expected; otherwise a failing one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have counter total of at least {expected}", InlineMethodBody = false)]
    public static AssertionResult HasCounterTotalAtLeast(this InstrumentCapture value, long expected)
    {
        ArgumentNullException.ThrowIfNull(value);
        MeasurementSet set = value.Measurements;
        if (set.Min < 0)
            return MeasurementDiagnostics.Failed(set,
                "the capture recorded a negative delta, which a counter never does");
        if (MeasurementDiagnostics.TotalOutOfRange(set) is { } outOfRange)
            return outOfRange;
        return set.Total >= expected
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, string.Concat("it was ", set.Total.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Asserts the net value of the captured up-down counter equals <paramref name="expected"/>.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="expected">The expected net value.</param>
    /// <remarks>Unlike the counter assertions, negative deltas are part of the value. The assertion fails, with a message, when the values sum to something no <see cref="long"/> can hold.</remarks>
    /// <returns>A passing assertion when the value matches; otherwise a failing one naming both values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have up-down counter value {expected}", InlineMethodBody = false)]
    public static AssertionResult HasUpDownCounterValue(this InstrumentCapture value, long expected)
    {
        ArgumentNullException.ThrowIfNull(value);
        MeasurementSet set = value.Measurements;
        if (MeasurementDiagnostics.TotalOutOfRange(set) is { } outOfRange)
            return outOfRange;
        return set.Total == expected
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, string.Concat("it was ", set.Total.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Asserts that exactly <paramref name="expected"/> measurements were captured.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="expected">The expected number of captured measurements.</param>
    /// <returns>A passing assertion when the count matches; otherwise a failing one naming both counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have {expected} measurement(s)", InlineMethodBody = false)]
    public static AssertionResult HasMeasurementCount(this InstrumentCapture value, int expected)
    {
        ArgumentNullException.ThrowIfNull(value);
        MeasurementSet set = value.Measurements;
        return set.Count == expected
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, string.Concat("it had ", set.Count.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Asserts that no measurements were captured.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <returns>A passing assertion when the capture is empty; otherwise a failing one naming the count.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have no measurements", InlineMethodBody = false)]
    public static AssertionResult HasNoMeasurements(this InstrumentCapture value)
    {
        ArgumentNullException.ThrowIfNull(value);
        MeasurementSet set = value.Measurements;
        return set.IsEmpty
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, string.Concat("it had ", set.Count.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Asserts that at least one measurement was captured.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <returns>A passing assertion when the capture is not empty; otherwise a failing one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have measurements", InlineMethodBody = false)]
    public static AssertionResult HasMeasurements(this InstrumentCapture value)
    {
        ArgumentNullException.ThrowIfNull(value);
        MeasurementSet set = value.Measurements;
        return set.IsEmpty
            ? MeasurementDiagnostics.Failed(set, "it had no measurements")
            : AssertionResult.Passed;
    }

    /// <summary>Asserts the most recently captured value equals <paramref name="expected"/>.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="expected">The expected last value.</param>
    /// <returns>A passing assertion when the last value matches; otherwise a failing one (also failing when
    /// no measurements were captured).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    [SuppressMessage(
        "Major Bug",
        "S1244:Do not check floating point equality with exact values",
        Justification = "Exact equality is the documented contract of this assertion: the caller supplies the value to match. A tolerance would pass measurements the caller did not ask for, with no way to opt out.")]
    [GenerateAssertion(ExpectationMessage = "to have last value {expected}", InlineMethodBody = false)]
    public static AssertionResult HasLastValue(this InstrumentCapture value, double expected)
    {
        ArgumentNullException.ThrowIfNull(value);
        MeasurementSet set = value.Measurements;
        return set.LastValue is { } last && last.Equals(expected)
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, LastValueActual(set));
    }

    /// <summary>Asserts the most recently captured value equals <paramref name="expected"/> within
    /// <paramref name="tolerance"/> (absolute), the tolerant counterpart of
    /// <see cref="HasLastValue(InstrumentCapture, double)"/> for gauges fed computed doubles.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="expected">The expected last value.</param>
    /// <param name="tolerance">The allowed absolute difference, in the unit of the captured instrument.</param>
    /// <returns>A passing assertion when the last value is within tolerance; otherwise a failing one
    /// (also failing when no measurements were captured).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <remarks>A last value that is not a number never matches; an infinite last value matches an equal infinity.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is negative or
    /// non-finite.</exception>
    [GenerateAssertion(ExpectationMessage = "to have last value {expected} (within {tolerance})", InlineMethodBody = false)]
    public static AssertionResult HasLastValue(this InstrumentCapture value, double expected, double tolerance)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!double.IsFinite(tolerance) || tolerance < 0)
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "Tolerance must be a finite, non-negative number.");
        MeasurementSet set = value.Measurements;
        return set.LastValue is { } last && MeasurementDiagnostics.WithinTolerance(last, expected, tolerance)
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, LastValueActual(set));
    }

    /// <summary>Describes the last value of a snapshot for a failure message.</summary>
    /// <param name="set">The snapshot the assertion ran on, the same one the failure lists.</param>
    /// <returns>The last value, or a statement that nothing was captured.</returns>
    private static string LastValueActual(MeasurementSet set)
        => set.LastValue is { } last
            ? string.Concat("it was ", last.ToString(CultureInfo.InvariantCulture))
            : "it had no measurements";

    /// <summary>Asserts at least one captured measurement carries a tag <paramref name="tagKey"/> equal to
    /// <paramref name="tagValue"/>.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="tagKey">The tag key to match.</param>
    /// <param name="tagValue">The tag value to match: compared by its invariant text, or with
    /// <see cref="TagValue.Exactly"/> by type and value.</param>
    /// <returns>A passing assertion when a matching measurement exists; otherwise a failing one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="tagKey"/> is
    /// <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have a measurement tagged {tagKey}={tagValue}", InlineMethodBody = false)]
    public static AssertionResult HasTaggedMeasurement(this InstrumentCapture value, string tagKey, object? tagValue)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(tagKey);
        MeasurementSet set = value.Measurements;
        return set.Tagged(tagKey, tagValue).Count > 0
            ? AssertionResult.Passed
            : MeasurementDiagnostics.Failed(set, MeasurementDiagnostics.NoneTagged(set, tagKey, tagValue));
    }

    /// <summary>Asserts every captured measurement carries a tag with key <paramref name="tagKey"/>.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="tagKey">The tag key that must be present on every measurement.</param>
    /// <remarks>The assertion fails when the capture recorded nothing, and a failure lists the measurements without the tag (the first 20).</remarks>
    /// <returns>A passing assertion when every measurement is tagged; otherwise a failing one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="tagKey"/> is
    /// <see langword="null"/>.</exception>
    [GenerateAssertion(ExpectationMessage = "to have every measurement tagged with {tagKey}", InlineMethodBody = false)]
    public static AssertionResult HasEveryMeasurementTagged(this InstrumentCapture value, string tagKey)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(tagKey);
        return MeasurementDiagnostics.EveryCarriesTag(value.Measurements, tagKey);
    }

    /// <summary>Asserts every captured measurement carries a tag <paramref name="tagKey"/> equal to
    /// <paramref name="tagValue"/>.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="tagKey">The tag key that must be present on every measurement.</param>
    /// <param name="tagValue">The value the tag must have: compared by its invariant text, or with
    /// <see cref="TagValue.Exactly"/> by type and value.</param>
    /// <remarks>The assertion fails when the capture recorded nothing, and a failure lists the measurements that break the rule (the first 20); for a <see cref="TagValue"/> the typed values of the tag come first, above that listing.</remarks>
    /// <returns>A passing assertion when every measurement carries the tag with the value; otherwise a failing one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="tagKey"/> is
    /// <see langword="null"/>.</exception>
    public static AssertionResult HasEveryMeasurementTagged(this InstrumentCapture value, string tagKey, object? tagValue)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(tagKey);
        return MeasurementDiagnostics.EveryTagged(value.Measurements, tagKey, tagValue);
    }

    /// <summary>Asserts the tag <paramref name="tagKey"/> of the captured measurements has at most <paramref name="max"/>
    /// distinct values, a budget on the tag's cardinality: a tag fed from an unbounded source (an id, a raw path) fails it.</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="tagKey">The tag key whose distinct values are counted.</param>
    /// <param name="max">The most distinct values allowed (at least 1).</param>
    /// <remarks>Measurements without the tag do not count, and values compare as invariant text, as in <see cref="MeasurementSet.DistinctTagValues"/>. The assertion fails when no measurement carries the tag, so a misspelled key or a capture that recorded nothing does not pass. A failure lists the values, the first 20 of them.</remarks>
    /// <returns>A passing assertion when the tag has at most <paramref name="max"/> distinct values; otherwise a failing one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="tagKey"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="max"/> is less than 1.</exception>
    [GenerateAssertion(ExpectationMessage = "to have at most {max} distinct value(s) of tag {tagKey}", InlineMethodBody = false)]
    public static AssertionResult HasTagCardinalityAtMost(this InstrumentCapture value, string tagKey, int max)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(tagKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(max);
        MeasurementSet set = value.Measurements;
        return MeasurementDiagnostics.TagCardinalityAtMost(set, set, tagKey, max);
    }

    /// <summary>Asserts the captured measurements form at most <paramref name="max"/> series, a budget on the instrument's
    /// series cardinality. A series is a distinct tag set (see <see cref="MeasurementSet.DistinctSeries"/>).</summary>
    /// <param name="value">The instrument capture.</param>
    /// <param name="max">The most series allowed (at least 1).</param>
    /// <remarks>The assertion fails when the capture recorded nothing, so an instrument that emitted nothing does not pass. A failure lists the series, the first 20 of them.</remarks>
    /// <returns>A passing assertion when the measurements form at most <paramref name="max"/> series; otherwise a failing one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="max"/> is less than 1.</exception>
    [GenerateAssertion(ExpectationMessage = "to have at most {max} series", InlineMethodBody = false)]
    public static AssertionResult HasSeriesCountAtMost(this InstrumentCapture value, int max)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(max);
        MeasurementSet set = value.Measurements;
        return MeasurementDiagnostics.SeriesCountAtMost(set, set, max);
    }
}
