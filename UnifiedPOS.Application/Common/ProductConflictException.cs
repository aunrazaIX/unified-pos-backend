namespace UnifiedPOS.Application.Common;

public sealed class ProductConflictException(object similarProducts) : PosException(409, "Similar product names require explicit review.")
{
    public object SimilarProducts { get; } = similarProducts;
}
