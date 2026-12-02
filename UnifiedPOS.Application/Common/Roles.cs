
namespace UnifiedPOS.Application.Common
{
    public static class Roles
    {
        public const string Administrators = "Owner,Admin";
        public const string CatalogReviewers = "Owner,Admin,Manager,PlatformAdmin";
        public const string Managers = "Owner,Admin,Manager";
    }
}
