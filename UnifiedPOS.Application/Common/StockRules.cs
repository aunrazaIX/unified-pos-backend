namespace UnifiedPOS.Application.Common;

// Products without a stock row in a store are untracked, never reported as out of stock.
public static class StockRules
{
    public const string Untracked = "untracked";
    public const string OutOfStock = "out";
    public const string Low = "low";
    public const string InStock = "in-stock";

    public static string Status(decimal? onHand, int reorderLevel) => onHand switch
    {
        null => Untracked,
        <= 0 => OutOfStock,
        _ when onHand <= reorderLevel => Low,
        _ => InStock
    };
}
