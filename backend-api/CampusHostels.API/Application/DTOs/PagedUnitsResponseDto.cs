namespace CampusHostels.API.Application.DTOs;

public sealed class PagedUnitsResponseDto : PagedResponseDto
{
    public IReadOnlyList<UnitDto> Items { get; set; } = [];
    public int AvailableCount { get; set; }
}
