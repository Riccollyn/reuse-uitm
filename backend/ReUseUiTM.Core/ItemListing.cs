namespace ReUseUiTM.Core;
public sealed class ItemListing
{
    public int Id { get; set; }
    public Guid? OwnerId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public required string Category { get; set; }
    public required string Condition { get; set; }
    public required string SharingType { get; set; }
    public required string OwnerName { get; set; }
    public required string Campus { get; set; }
    public required string ImageUrl { get; set; }
    public bool IsAvailable { get; set; } = true;
    public bool IsWithdrawn { get; set; }
    public bool IsDemo { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? EmbeddingJson { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? EmbeddingModel { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime? EmbeddedAtUtc { get; set; }
    public decimal? EstimatedValueRm { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
