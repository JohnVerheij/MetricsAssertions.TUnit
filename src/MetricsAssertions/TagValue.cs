using System;
using System.Collections;
using System.Linq;

namespace MetricsAssertions;

/// <summary>
/// A tag value that matches only a tag of the same type and value. Pass it wherever a tag value is matched
/// (<see cref="MeasurementSet.Tagged(string, object?)"/>, each pair of <c>Tagged((key, value), ...)</c>,
/// <see cref="MeasurementSet.EveryMeasurementCarriesTag(string, object?)"/>, <c>HasMeasurementTagged</c>, and the <c>HasTaggedMeasurement</c> and <c>HasEveryMeasurementTagged</c> assertions) where the type of the tag is part
/// of the contract: <c>TagValue.Exactly(3)</c> matches the <see cref="int"/> 3, not the string <c>"3"</c> and not the
/// <see cref="long"/> 3, which a plain <c>3</c> matches, since a plain value compares by its invariant text. An exporter
/// writes an <see cref="int"/> tag as a number and a string tag as a string, so the two are different attributes.
/// </summary>
public sealed class TagValue
{
    /// <summary>Initializes the expected value.</summary>
    /// <param name="value">The expected value.</param>
    private TagValue(object? value) => Value = value;

    /// <summary>The expected value.</summary>
    private object? Value { get; }

    /// <summary>Returns a tag value that matches only a tag of the same runtime type that equals <paramref name="value"/>:
    /// a string by ordinal comparison; an array or other sequence of the same type (an array also of the same length in
    /// each dimension) whose elements are equal, in order, each by <see cref="object.Equals(object?, object?)"/> (so a
    /// nested array compares by reference); and
    /// <see langword="null"/> only a tag whose value is <see langword="null"/>.</summary>
    /// <param name="value">The expected value.</param>
    /// <returns>The tag value.</returns>
    public static TagValue Exactly(object? value) => value as TagValue ?? new(value);

    /// <summary>Returns whether <paramref name="actual"/>, the value of a captured tag, matches this value.</summary>
    /// <param name="actual">The captured value.</param>
    /// <returns><see langword="true"/> when it has the same type and an equal value.</returns>
    internal bool Matches(object? actual) => Value switch
    {
        null => actual is null,
        string text => actual is string captured && string.Equals(captured, text, StringComparison.Ordinal),
        IEnumerable sequence => SameSequence(sequence, actual),
        _ => actual is not null && actual.GetType() == Value.GetType() && Value.Equals(actual),
    };

    /// <summary>Returns whether <paramref name="actual"/> is a sequence of the same type as <paramref name="expected"/>
    /// with equal elements, in order.</summary>
    /// <param name="expected">The expected sequence, not a string.</param>
    /// <param name="actual">The captured value.</param>
    /// <returns><see langword="true"/> when it has the same type and equal elements.</returns>
    private static bool SameSequence(IEnumerable expected, object? actual)
        => actual is IEnumerable captured && captured.GetType() == expected.GetType() && SameShape(expected, captured)
            && captured.Cast<object?>().SequenceEqual(expected.Cast<object?>());

    /// <summary>Returns whether two sequences of one type have the same shape: a multi-dimensional array enumerates its
    /// elements flattened, so two of them must also have the same length in each dimension.</summary>
    /// <param name="expected">The expected sequence.</param>
    /// <param name="captured">The captured sequence, of the same type.</param>
    /// <returns><see langword="true"/> when the shapes are equal.</returns>
    private static bool SameShape(IEnumerable expected, IEnumerable captured)
        => string.Equals(Shape(expected), Shape(captured), StringComparison.Ordinal);

    /// <summary>Returns the lengths of a multi-dimensional array, such as <c>2x3</c>, or <see langword="null"/> for any
    /// other sequence, whose elements in order are its whole shape.</summary>
    /// <param name="sequence">The sequence.</param>
    /// <returns>The lengths, or <see langword="null"/>.</returns>
    private static string? Shape(IEnumerable sequence)
        => sequence is Array { Rank: > 1 } array
            ? string.Join('x', Enumerable.Range(0, array.Rank).Select(array.GetLength))
            : null;

    /// <summary>Returns the value as a failure message shows it: a string in double quotes, <see langword="null"/> as the
    /// word null, and anything else as its invariant text followed by its type, such as <c>3 (Int32)</c> or
    /// <c>[a, b] (String[])</c>.</summary>
    /// <returns>The text, on one line.</returns>
    public override string ToString() => Value switch
    {
        null => "null",
        string text => string.Concat("\"", MeasurementSet.EscapeLineBreaks(text).Replace("\"", "\\\"", StringComparison.Ordinal), "\""),
        _ => string.Concat(MeasurementSet.EscapeLineBreaks(MeasurementSet.TagText(Value)), " (", Value.GetType().Name, ")"),
    };
}
