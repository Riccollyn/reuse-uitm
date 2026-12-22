namespace ReUseUiTM.Core;

public sealed class StudentAccount
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public string PasswordHash { get; set; } = "";
    public bool IsSuspended { get; set; }
    public int SessionVersion { get; set; }
}
