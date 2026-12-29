namespace CampusHostels.API.Application.DTOs;

/// <summary>Editable details of an existing property. Null or blank contact numbers clear the stored value.</summary>
public class PropertyUpdateDto
{
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public int? NoOfFloors { get; set; }
    public decimal? StartingPrice { get; set; }
    public string? ContactPhone { get; set; }
    public string? WhatsAppNumber { get; set; }
}
