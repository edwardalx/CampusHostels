using AutoMapper;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Domain.Entities;

namespace CampusHostels.API.Application.Mapping;

public partial class MappingProfile
{
    partial void ConfigureExtraMappings()
    {
        // Unit mappings
        CreateMap<Unit, UnitDto>()
            .ForMember(d => d.UnitType, opt => opt.MapFrom(s => s.UnitType.ToString()))
            .ForMember(d => d.ImageUrls, opt => opt.MapFrom(s => GalleryFor(s.Images, s.ImageUrl)));
        CreateMap<UnitCreateDto, Unit>()
            .ForMember(d => d.Images, opt => opt.Ignore())
            .ForMember(d => d.UnitType, opt => opt.MapFrom(s => Enum.Parse<UnitType>(s.UnitType)));

        // Tenancy mapping
        CreateMap<TenancyCreateDto, TenancyAgreement>();
    }
}
