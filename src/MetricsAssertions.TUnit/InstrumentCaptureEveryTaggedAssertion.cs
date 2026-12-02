using System.Threading.Tasks;
using TUnit.Assertions.Core;

namespace MetricsAssertions.TUnit;

/// <summary>
/// The fluent <c>HasEveryMeasurementTagged(tagKey, tagValue)</c> on an <see cref="InstrumentCapture"/>: every
/// measurement carries the tag with the value, as
/// <see cref="InstrumentCaptureAssertions.HasEveryMeasurementTagged(InstrumentCapture, string, object?)"/> checks. Written
/// by hand for the same reason as <see cref="MeasurementSetEveryTaggedAssertion"/>.
/// </summary>
public sealed class InstrumentCaptureEveryTaggedAssertion : Assertion<InstrumentCapture>
{
    /// <summary>The tag key.</summary>
    private readonly string _tagKey;

    /// <summary>The value the tag must have.</summary>
    private readonly object? _tagValue;

    /// <summary>Initializes the assertion. Called by the hand-written <c>HasEveryMeasurementTagged(tagKey, tagValue)</c>
    /// extension.</summary>
    /// <param name="context">The assertion context supplied by TUnit.</param>
    /// <param name="tagKey">The tag key that must be present on every measurement.</param>
    /// <param name="tagValue">The value the tag must have: compared by its invariant text, or with
    /// <see cref="TagValue.Exactly"/> by type and value.</param>
    public InstrumentCaptureEveryTaggedAssertion(AssertionContext<InstrumentCapture> context, string tagKey, object? tagValue)
        : base(context)
    {
        _tagKey = tagKey;
        _tagValue = tagValue;
    }

    /// <inheritdoc/>
    protected override Task<AssertionResult> CheckAsync(EvaluationMetadata<InstrumentCapture> metadata)
        => Task.FromResult(EveryTaggedCheck.Decide(metadata.Exception, metadata.Value, value => value.HasEveryMeasurementTagged(_tagKey, _tagValue)));

    /// <inheritdoc/>
    protected override string GetExpectation() => EveryTaggedCheck.Expectation(_tagKey, _tagValue);
}
