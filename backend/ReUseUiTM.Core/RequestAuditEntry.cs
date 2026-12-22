namespace ReUseUiTM.Core;

public sealed class RequestAuditEntry
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public Guid ActorId { get; set; }
    public required string Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
