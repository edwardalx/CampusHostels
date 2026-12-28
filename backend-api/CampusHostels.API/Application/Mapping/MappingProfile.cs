using System.Runtime.CompilerServices;
using AutoMapper;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Domain.Entities;

namespace CampusHostels.API.Application.Mapping;

public partial class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<Property, PropertyDto>()
            .ForMember(d => d.ImageUrls, opt => opt.MapFrom(s => GalleryFor(s.Images, s.ImageUrl)));
        CreateMap<PropertyCreateDto, Property>()
            .ForMember(d => d.Images, opt => opt.Ignore());
        CreateMap<InitializePaymentRequest, Payment>();
        ConfigureExtraMappings();
    }

    partial void ConfigureExtraMappings();

    /// <summary>Gallery images in upload order; records that only have the legacy single image still show it.</summary>
    internal static List<string> GalleryFor(IEnumerable<Image> images, string? legacyImageUrl)
    {
        var urls = images
            .Where(i => !string.IsNullOrWhiteSpace(i.PhotoUrl))
            .OrderBy(i => i.Id)
            .Select(i => i.PhotoUrl!)
            .ToList();

        if (urls.Count == 0 && !string.IsNullOrWhiteSpace(legacyImageUrl))
        {
            urls.Add(legacyImageUrl);
        }

        return urls;
    }
}
