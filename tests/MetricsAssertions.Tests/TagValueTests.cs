using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;

namespace MetricsAssertions.Tests;

/// <summary>
/// Tests for <see cref="TagValue.Exactly"/> (v0.8.0): a tag value matched by type and value, where a plain value matches
/// by its invariant text; strict and text matches mixed in the tuple form of <c>Tagged</c>; the text a failure shows;
/// and <see cref="MeasurementSet.EveryMeasurementCarriesTag(string, object?)"/>.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class TagValueTests
{
    private static readonly string[] AB = ["a", "b"];
    private static readonly string[] ABCopy = ["a", "b"];
    private static readonly string[] AC = ["a", "c"];
    private static readonly int[] OneTwo = [1, 2];
    private static readonly long[] OneTwoLong = [1L, 2L];
    private static readonly int[] Three = [3];

    /// <summary>Captures one measurement per tag value.</summary>
    /// <param name="meterName">A meter name unique to the test.</param>
    /// <param name="tags">The tags, one measurement each.</param>
    /// <returns>The measurements.</returns>
    private static MeasurementSet Capture(string meterName, params KeyValuePair<string, object?>[][] tags)
    {
        using var meter = new Meter(meterName);
        var counter = meter.CreateCounter<long>("hits");
        using var capture = InstrumentCapture.Of(counter);
        foreach (var tagSet in tags)
            counter.Add(1, tagSet);
        return capture.Measurements;
    }

    /// <summary>Returns one tag.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <returns>The tag, as the only tag of a measurement.</returns>
    private static KeyValuePair<string, object?>[] Tag(string key, object? value) => [new(key, value)];

    [Test]
    public async Task Exactly_MatchesTheTypeAndTheValue(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var set = Capture(
            "MetricsAssertions.Tests.TagValue.Match",
            Tag("id", 3), Tag("id", "3"), Tag("id", 3L), Tag("id", null),
            Tag("ids", AB), Tag("ids", OneTwo), Tag("name", "Calib-3"));

        await Assert.That(set.Tagged("id", 3).Count).IsEqualTo(3);
        await Assert.That(set.Tagged("id", TagValue.Exactly(3)).Count).IsEqualTo(1);
        await Assert.That(set.Tagged("id", TagValue.Exactly(3L)).Count).IsEqualTo(1);
        await Assert.That(set.Tagged("id", TagValue.Exactly("3")).Count).IsEqualTo(1);
        await Assert.That(set.Tagged("id", TagValue.Exactly(null)).Count).IsEqualTo(1);
        await Assert.That(set.Tagged("id", TagValue.Exactly(4)).Count).IsEqualTo(0);
        await Assert.That(set.Tagged("id", TagValue.Exactly(Three)).Count).IsEqualTo(0);
        await Assert.That(set.Tagged("ids", TagValue.Exactly(ABCopy)).Count).IsEqualTo(1);
        await Assert.That(set.Tagged("ids", TagValue.Exactly(AC)).Count).IsEqualTo(0);
        await Assert.That(set.Tagged("ids", TagValue.Exactly(OneTwoLong)).Count).IsEqualTo(0);
        await Assert.That(set.Tagged("name", TagValue.Exactly("Calib-3")).Count).IsEqualTo(1);
        await Assert.That(set.Tagged("name", TagValue.Exactly("calib-3")).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Tagged_MixesExactAndTextValuesPerTag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        KeyValuePair<string, object?>[] intId = [new("name", "Calib-3"), new("id", 3)];
        KeyValuePair<string, object?>[] textId = [new("name", "Calib-3"), new("id", "3")];
        var set = Capture("MetricsAssertions.Tests.TagValue.Mixed", intId, textId);

        await Assert.That(set.Tagged(("name", "Calib-3"), ("id", 3)).Count).IsEqualTo(2);
        await Assert.That(set.Tagged(("name", "Calib-3"), ("id", TagValue.Exactly(3))).Count).IsEqualTo(1);
    }

    [Test]
    public async Task ToString_ShowsTheValueAndItsType(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        await Assert.That(TagValue.Exactly(3).ToString()).IsEqualTo("3 (Int32)");
        await Assert.That(TagValue.Exactly(1.5).ToString()).IsEqualTo("1.5 (Double)");
        await Assert.That(TagValue.Exactly("a\"b\nc").ToString()).IsEqualTo("\"a\\\"b\\nc\"");
        await Assert.That(TagValue.Exactly(null).ToString()).IsEqualTo("null");
        await Assert.That(TagValue.Exactly(AB).ToString()).IsEqualTo("[a, b] (String[])");
    }

    [Test]
    public async Task EveryMeasurementCarriesTag_WithAValue_ComparesAsTaggedDoes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var same = Capture("MetricsAssertions.Tests.TagValue.Every.Same", Tag("id", 3), Tag("id", 3));
        var mixed = Capture("MetricsAssertions.Tests.TagValue.Every.Mixed", Tag("id", 3), Tag("id", "3"));

        await Assert.That(same.EveryMeasurementCarriesTag("id", TagValue.Exactly(3))).IsTrue();
        await Assert.That(mixed.EveryMeasurementCarriesTag("id", 3)).IsTrue();
        await Assert.That(mixed.EveryMeasurementCarriesTag("id", TagValue.Exactly(3))).IsFalse();
        await Assert.That(mixed.EveryMeasurementCarriesTag("other", 3)).IsFalse();
        await Assert.That(MeasurementSet.Empty.EveryMeasurementCarriesTag("id", 3)).IsFalse();
        await Assert.That(() => same.EveryMeasurementCarriesTag(null!, 3)).Throws<ArgumentNullException>();
        await Assert.That(() => MeasurementSet.Empty.EveryMeasurementCarriesTag(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>A multi-dimensional array enumerates its elements flattened, so it matches only an array of the same
    /// shape: a 2 by 3 array does not match a 3 by 2 array with the same elements.</summary>
    [Test]
    public async Task Exactly_AnArray_MatchesOnlyTheSameShape(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var set = Capture(
            "MetricsAssertions.Tests.TagValue.Shape",
            Tag("grid", Grid(2, 3)), Tag("list", new List<int> { 1, 2 }));

        await Assert.That(set.Tagged("grid", TagValue.Exactly(Grid(2, 3))).Count).IsEqualTo(1);
        await Assert.That(set.Tagged("grid", TagValue.Exactly(Grid(3, 2))).Count).IsEqualTo(0);
        await Assert.That(set.Tagged("list", TagValue.Exactly(new List<int> { 1, 2 })).Count).IsEqualTo(1);
    }

    /// <summary>Returns a two-dimensional <see cref="int"/> array holding 1, 2, 3, ... row by row.</summary>
    /// <param name="rows">The number of rows.</param>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The array.</returns>
    private static Array Grid(int rows, int columns)
    {
        var grid = Array.CreateInstance(typeof(int), rows, columns);
        var next = 1;
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
                grid.SetValue(next++, row, column);
        }

        return grid;
    }

    /// <summary>An exact value of an exact value is that value: it matches as the inner one does.</summary>
    [Test]
    public async Task ExactlyOfAnExactValue_IsThatValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var inner = TagValue.Exactly(3);

        await Assert.That(TagValue.Exactly(inner)).IsSameReferenceAs(inner);
        await Assert.That(TagValue.Exactly(inner).ToString()).IsEqualTo("3 (Int32)");
    }
}
