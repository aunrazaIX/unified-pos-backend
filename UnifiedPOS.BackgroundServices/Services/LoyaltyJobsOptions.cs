using System.ComponentModel.DataAnnotations;

namespace UnifiedPOS.BackgroundServices.Services;

/// <summary>Settings of the scheduled loyalty jobs (<c>Loyalty:Jobs</c>).</summary>
public sealed class LoyaltyJobsOptions
{
    public const string Section = "Loyalty:Jobs";
    public const int MaxPollMinutes = 1440;

    /// <summary>Turn off to run the jobs elsewhere, or by hand through <c>POST /api/v1/loyalty/admin/jobs/{name}/run</c>.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How often the scheduler checks which jobs are due.</summary>
    [Range(1, MaxPollMinutes)]
    public int PollMinutes { get; set; } = 15;
}
