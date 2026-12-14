
namespace UnifiedPOS.Domain.Entities
{
    public class Register : Entity
    {
        public Guid LocationId { get; set; }
        public string Name { get; set; } = "";
        public bool IsActive { get; set; } = true;
        public DateTime? LastSeenAt { get; set; }
        // Descriptive device labels only; no terminal pairing or payment capability.
        public string ReceiptPrinter { get; set; } = "";
        public string Scanner { get; set; } = "";
        public string CardTerminalLabel { get; set; } = "";
    }
}
