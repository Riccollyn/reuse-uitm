namespace ReUseUiTM.Core;

public static class ListingConditions
{
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[]
    {
        "Like New", "Excellent", "Good", "Fair", "Poor"
    });

    public static string? LabelFor(string? condition)
    {
        var value = condition?.Trim();
        const string suffix = " condition";
        if (value is not null && value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            value = value[..^suffix.Length];
        return All.FirstOrDefault(label => string.Equals(label, value, StringComparison.OrdinalIgnoreCase));
    }

    public static string? Canonicalize(string? condition) => LabelFor(condition) switch
    {
        null => null,
        "Like New" => "Like new condition",
        var label => $"{label} condition"
    };
}
