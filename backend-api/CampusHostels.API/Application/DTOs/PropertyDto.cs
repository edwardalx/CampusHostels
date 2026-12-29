namespace CampusHostels.API.Application.DTOs;

public class PropertyDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public decimal? StartingPrice { get; set; } = 120;  // Default starting price per month
    public Guid? OwnerManagerId { get; set; }
    public string? ImageUrl { get; set; }
    public string? ContactPhone { get; set; }
    public string? WhatsAppNumber { get; set; }
    /// <summary>All images for the property, in display order (the first is the cover image).</summary>
    public List<string> ImageUrls { get; set; } = [];
    public int? NoOfUnits { get; set; }
    public int? NoOfFloors { get; set; }
    public double AverageRating { get; set; }
    public bool Availability { get; set; }
}
