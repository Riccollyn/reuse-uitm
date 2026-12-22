namespace ReUseUiTM.Core;

public sealed class AccountModeration
{
    public int Id { get; set; }
    public Guid AccountId { get; set; }
    public Guid AdminId { get; set; }
    public bool Suspended { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
