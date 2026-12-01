namespace LogAssertions.TUnit.Tests;

/// <summary>A value logged as properties by Microsoft.Extensions.Telemetry's generator.</summary>
internal sealed class PlacedOrder
{
    /// <summary>The order ID.</summary>
    public int Id { get; set; }

    /// <summary>The customer, left out of the record when <see langword="null"/>.</summary>
    public string? Customer { get; set; }

    /// <summary>An order without a customer, so its record leaves the customer out.</summary>
    public static PlacedOrder WithoutCustomer { get; } = new() { Id = 1 };
}
