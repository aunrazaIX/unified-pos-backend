
namespace UnifiedPOS.Domain.Entities
{
    public class Organization : Entity
    {
        public string Name { get; set; } = "";
        public string Currency { get; set; } = "";
        // Manual cashier discounts above this share of the sale need a manager approval; 0 means every manual discount does.
        public int CashierManualDiscountLimitBasisPoints { get; set; }
        public long DiscountSettingsRevision { get; set; }
    }
}
