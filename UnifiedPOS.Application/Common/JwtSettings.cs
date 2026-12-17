using System.ComponentModel.DataAnnotations;

namespace UnifiedPOS.Application.Common
{
    public class JwtSettings
    {
        [Required, MinLength(32)] public string Key { get; set; } = "";
        [Required] public string Issuer { get; set; } = "";
        [Required] public string Audience { get; set; } = "";
        [Range(1, 30)] public int AccessMinutes { get; set; } = 15;
        [Range(1, 24)] public int SessionHours { get; set; } = 8;
        // Loyalty customers use their own token audience, so a customer token never opens staff endpoints and the reverse.
        [Required] public string CustomerAudience { get; set; } = "UnifiedPOS.Customer";
        [Range(5, 1440)] public int CustomerAccessMinutes { get; set; } = 60;
    }
}
