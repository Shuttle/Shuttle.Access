namespace Shuttle.Access;

public class TenantAccessOptions
{
    private static readonly IReadOnlyList<int> DefaultDurationHours = [4, 24, 72, 168];
    private static readonly IReadOnlyList<int> DefaultEmergencyDurationHours = [1, 2, 4];

    /// <summary>
    ///     The durations, in hours, that access may be given for.  4, 24, 72 and 168 when empty: configuration adds to a list
    ///     rather than replacing it, so the defaults cannot be the initial value.
    /// </summary>
    public List<int> DurationHours { get; set; } = [];

    /// <summary>
    ///     The durations, in hours, that emergency access may be given for.  1, 2 and 4 when empty.
    /// </summary>
    public List<int> EmergencyDurationHours { get; set; } = [];

    /// <summary>
    ///     The duration, in hours, of emergency access that is started because nobody else was available to approve it.
    /// </summary>
    public int UnapprovedDurationHours { get; set; } = 1;

    /// <summary>
    ///     A request that has not been decided on by then can no longer be approved.
    /// </summary>
    public TimeSpan RequestValidity { get; set; } = TimeSpan.FromDays(7);

    /// <summary>
    ///     The number of working days within which emergency access has to be reviewed once it has ended.
    /// </summary>
    public int ReviewWorkingDays { get; set; } = 5;

    public IReadOnlyList<int> GetDurationHours(TenantAccessGrantType type)
    {
        if (type == TenantAccessGrantType.Emergency)
        {
            return EmergencyDurationHours.Count > 0 ? EmergencyDurationHours : DefaultEmergencyDurationHours;
        }

        return DurationHours.Count > 0 ? DurationHours : DefaultDurationHours;
    }
}
