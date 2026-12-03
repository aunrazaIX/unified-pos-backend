namespace UnifiedPOS.Domain.Entities;

public sealed class StoreLocationImage : Entity
{
    public Guid StoreId { get; set; }
    public int DisplayOrder { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

// Empty contents marks local storage. Non-empty contents preserves legacy database images.
public sealed class StoreImageFile : Entity
{
    public byte[] Contents { get; set; } = [];
}
