using System.ComponentModel.DataAnnotations;

namespace CampusHostels.API.Application.DTOs;

public class PropertyCreateDto
{
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    /// <summary>Mobile number shown on the property tile. Optional.</summary>
    public string? ContactPhone { get; set; }
    /// <summary>WhatsApp number shown on the property tile. Optional.</summary>
    public string? WhatsAppNumber { get; set; }
    /// <summary>Up to 10 images; the first is used as the cover image.</summary>
    public List<string>? ImageUrls { get; set; }
    public int? NoOfUnits { get; set; }
    public int? NoOfFloors { get; set; }
    public decimal? StartingPrice { get; set; }
    [Required]
    public Guid? OwnerManagerId { get; set; }
}
