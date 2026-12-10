namespace Notes.API.Models.Configs;

public class MaintenanceConfig
{
    public int? IntervalInMinutes { get; set; }

    public int? KeepDeletedForDays { get; set; }

    public bool? Disable { get; set; }

    public void Validate()
    {
        if (IntervalInMinutes is <= 0)
            throw new InvalidOperationException("Maintenance:IntervalInMinutes must be a positive integer.");

        if (KeepDeletedForDays is <= 0)
            throw new InvalidOperationException("Maintenance:KeepDeletedForDays must be a positive integer.");
    }
}