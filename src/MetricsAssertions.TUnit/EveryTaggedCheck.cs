using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using TUnit.Assertions.Core;

namespace MetricsAssertions.TUnit;

/// <summary>What the two hand-written tag-value assertions share: the order of the checks of a generated assertion, and
/// the expectation text.</summary>
internal static class EveryTaggedCheck
{
    /// <summary>Fails for an exception or a <see langword="null"/> value, as a generated assertion does, and otherwise
    /// returns what <paramref name="check"/> gives.</summary>
    /// <typeparam name="T">The type of the value under assertion.</typeparam>
    /// <param name="exception">The exception the value's source threw, or <see langword="null"/>.</param>
    /// <param name="value">The value under assertion.</param>
    /// <param name="check">The check of a value that is there.</param>
    /// <returns>The outcome.</returns>
    internal static AssertionResult Decide<T>(Exception? exception, T? value, Func<T, AssertionResult> check)
        where T : class
    {
        if (exception is not null)
            return AssertionResult.Failed("threw " + exception.GetType().FullName);

        return value is null ? AssertionResult.Failed("Actual value is null") : check(value);
    }

    /// <summary>Returns the expectation text, <c>to have every measurement tagged key=value</c>, a
    /// <see langword="null"/> value written as the word null and a sequence as <c>[a, b]</c>, as the listings write it.</summary>
    /// <param name="tagKey">The tag key.</param>
    /// <param name="tagValue">The tag value.</param>
    /// <returns>The text.</returns>
    internal static string Expectation(string tagKey, object? tagValue)
        => "to have every measurement tagged " + tagKey + "=" + Text(tagValue);

    /// <summary>Returns the invariant text of a tag value: the word null, the items of a sequence in brackets, or the
    /// value's own text.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string Text(object? value) => value switch
    {
        null => "null",
        string text => text,
        IEnumerable items => "[" + string.Join(", ", items.Cast<object?>().Select(Text)) + "]",
        _ => string.Format(CultureInfo.InvariantCulture, "{0}", value),
    };
}
