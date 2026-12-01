using System;
using System.Runtime.CompilerServices;
using MetricsAssertions;
using MetricsAssertions.TUnit;
using TUnit.Assertions.Core;

namespace TUnit.Assertions.Extensions;

/// <summary>
/// The extensions that TUnit generates for <see cref="MetricsAssertions.TUnit.InstrumentCaptureAssertions"/>, here joined by the one
/// written by hand: <c>HasEveryMeasurementTagged(tagKey, tagValue)</c>, which must take precedence over the generated
/// key-only <c>HasEveryMeasurementTagged(tagKey)</c> in the same class.
/// </summary>
public static partial class InstrumentCaptureAssertions
{
    /// <summary>
    /// Asserts every measurement carries the tag <paramref name="tagKey"/> with <paramref name="tagValue"/>. The priority
    /// makes a <see cref="string"/> or <see langword="null"/> value bind here, not to the optional caller-expression
    /// parameter of the generated key-only form, which would check the key alone.
    /// </summary>
    /// <param name="source">The assertion source.</param>
    /// <param name="tagKey">The tag key that must be present on every measurement.</param>
    /// <param name="tagValue">The value the tag must have: compared by its invariant text, or with
    /// <see cref="TagValue.Exactly"/> by type and value.</param>
    /// <param name="tagKeyExpression">The caller's expression for <paramref name="tagKey"/>.</param>
    /// <param name="tagValueExpression">The caller's expression for <paramref name="tagValue"/>.</param>
    /// <returns>The assertion.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    [OverloadResolutionPriority(1)]
    public static InstrumentCaptureEveryTaggedAssertion HasEveryMeasurementTagged(
        this IAssertionSource<InstrumentCapture> source,
        string tagKey,
        object? tagValue,
        [CallerArgumentExpression(nameof(tagKey))] string? tagKeyExpression = null,
        [CallerArgumentExpression(nameof(tagValue))] string? tagValueExpression = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.Context.ExpressionBuilder.Append(".HasEveryMeasurementTagged(").Append(tagKeyExpression).Append(", ").Append(tagValueExpression).Append(')');
        return new InstrumentCaptureEveryTaggedAssertion(source.Context, tagKey, tagValue);
    }
}
