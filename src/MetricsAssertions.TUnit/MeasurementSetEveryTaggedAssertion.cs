using System.Threading.Tasks;
using TUnit.Assertions.Core;

namespace MetricsAssertions.TUnit;

/// <summary>
/// The fluent <c>HasEveryMeasurementTagged(tagKey, tagValue)</c> on a <see cref="MeasurementSet"/>: every measurement
/// carries the tag with the value, as <see cref="MeasurementSetAssertions.HasEveryMeasurementTagged(MeasurementSet, string, object?)"/>
/// checks. Written by hand, not generated, so that it takes precedence over the key-only
/// <c>HasEveryMeasurementTagged(tagKey)</c>: the generated form of that one has an optional caller-expression
/// <see cref="string"/> parameter, which a <see cref="string"/> or <see langword="null"/> tag value would otherwise bind to,
/// so that only the key was checked.
/// </summary>
public sealed class MeasurementSetEveryTaggedAssertion : Assertion<MeasurementSet>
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
    public MeasurementSetEveryTaggedAssertion(AssertionContext<MeasurementSet> context, string tagKey, object? tagValue)
        : base(context)
    {
        _tagKey = tagKey;
        _tagValue = tagValue;
    }

    /// <inheritdoc/>
    protected override Task<AssertionResult> CheckAsync(EvaluationMetadata<MeasurementSet> metadata)
        => Task.FromResult(EveryTaggedCheck.Decide(metadata.Exception, metadata.Value, value => value.HasEveryMeasurementTagged(_tagKey, _tagValue)));

    /// <inheritdoc/>
    protected override string GetExpectation() => EveryTaggedCheck.Expectation(_tagKey, _tagValue);
}
