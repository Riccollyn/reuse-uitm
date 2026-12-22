namespace ReUseUiTM.Core;

public sealed class SharingRequest
{
    public int Id { get; set; }
    public int ListingId { get; set; }
    public bool IsDemo { get; set; }
    public int? OfferedItemId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid RequesterId { get; set; }
    public required string SharingType { get; set; }
    public string Status { get; set; } = "Pending";
    public string? CollectionPlan { get; set; }
    public DateTime? CollectionAtUtc { get; set; }
    public DateTime? ReturnDueAtUtc { get; set; }
    public DateTime? OwnerHandoverAtUtc { get; set; }
    public DateTime? RequesterHandoverAtUtc { get; set; }
    public int? Rating { get; set; }
    public int? OwnerRating { get; set; }
    public string? OwnerFeedback { get; set; }
    public decimal? EstimatedSavingsRm { get; set; }
    public string? Feedback { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
