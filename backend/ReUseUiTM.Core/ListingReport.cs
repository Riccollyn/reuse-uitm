namespace ReUseUiTM.Core;

public sealed class ListingReport
{
    public int Id { get; set; }
    public int ListingId { get; set; }
    public Guid ReporterId { get; set; }
    public required string Reason { get; set; }
    public string Status { get; set; } = "Open";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
}
