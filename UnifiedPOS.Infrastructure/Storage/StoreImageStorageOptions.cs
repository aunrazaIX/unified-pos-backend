using System.ComponentModel.DataAnnotations;

namespace UnifiedPOS.Infrastructure.Storage;

public sealed class StoreImageStorageOptions
{
    public const string SectionName = "StoreImages";

    [Required]
    public string RootPath { get; set; } = "UploadAttachments";
}
