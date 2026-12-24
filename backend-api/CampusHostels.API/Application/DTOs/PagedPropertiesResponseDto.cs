namespace CampusHostels.API.Application.DTOs;

public sealed class PagedPropertiesResponseDto : PagedResponseDto
{
    public IReadOnlyList<PropertyDto> Items { get; set; } = [];
}
