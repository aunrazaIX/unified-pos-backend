
namespace UnifiedPOS.Domain.Entities
{
    public class Customer : Entity
    {
        public Guid OrganizationId { get; set; }
        public string Name { get; set; } = "";
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string Notes { get; set; } = "";
        public long Revision { get; set; } = 1;
        // Soft delete: completed sales keep their customer snapshot and reference.
        public DateTime? DeletedOn { get; set; }
    }
}
