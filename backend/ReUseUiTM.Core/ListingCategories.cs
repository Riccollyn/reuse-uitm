namespace ReUseUiTM.Core;

public static class ListingCategories
{
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[]
    {
        "Textbooks", "Calculators", "Stationery", "Lab Equipment",
        "Electronics", "Academic Attire", "Others"
    });

    public static string? Canonicalize(string? category) =>
        All.FirstOrDefault(value => string.Equals(value, category?.Trim(), StringComparison.OrdinalIgnoreCase));
}
