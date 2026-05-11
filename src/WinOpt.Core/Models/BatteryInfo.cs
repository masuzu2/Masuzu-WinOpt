namespace WinOpt.Core.Models;

public sealed record BatteryInfo(
    string Name,
    string? Manufacturer,
    int DesignCapacityMwh,
    int FullChargeCapacityMwh,
    int EstimatedChargeRemainingPct,
    string? Chemistry,
    int? CycleCount)
{
    /// <summary>0..1 ratio of remaining capacity vs design — useful for adaptive battery decisions.</summary>
    public double HealthRatio => DesignCapacityMwh > 0
        ? Math.Clamp((double)FullChargeCapacityMwh / DesignCapacityMwh, 0, 1)
        : 1;
}
