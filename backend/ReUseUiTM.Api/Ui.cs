using ReUseUiTM.Core;

namespace ReUseUiTM.Api;

/// <summary>Formatting shared by the Razor views.</summary>
public static class Ui
{
    public static string Money(decimal value) => $"RM {value:N2}";

    /// <summary>Stored times are UTC. Campus time is UTC+8 all year.</summary>
    public static string CampusTime(DateTime utc) => utc.AddHours(8).ToString("d MMM yyyy, h:mm tt") + " MYT";

    /// <summary>First day of the campus month that contains a stored UTC time.</summary>
    public static DateTime CampusMonth(DateTime utc) => new(utc.AddHours(8).Year, utc.AddHours(8).Month, 1);

    public static string TypeIcon(string type) => type switch
    {
        "Donate" => "bi-gift",
        "Exchange" => "bi-arrow-left-right",
        _ => "bi-arrow-repeat"
    };

    public static string ConditionLabel(string condition) => ListingConditions.LabelFor(condition) ?? condition;

    /// <summary>Turns a request or report status into its badge class, such as badge-collection-accepted.</summary>
    public static string StatusClass(string status) => "badge-" + status.ToLowerInvariant().Replace(' ', '-');

    public static string Stars(int score) => new string('★', score) + new string('☆', 5 - score);
}
