namespace ReUseUiTM.Core;

public sealed class StoredListingPhoto
{
    public Guid Id { get; init; }
    public required byte[] Content { get; init; }
    public int ByteLength { get; init; }
}
