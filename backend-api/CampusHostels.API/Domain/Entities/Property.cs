using System.Collections.Generic;

namespace CampusHostels.API.Domain.Entities;

public class Property
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    /// <summary>Public contact number for enquiries, stored in international format (e.g. +233241234567).</summary>
    public string? ContactPhone { get; set; }
    /// <summary>Public WhatsApp number for enquiries, stored in international format.</summary>
    public string? WhatsAppNumber { get; set; }
    public int? NoOfUnits { get; set; }
    public int? NoOfFloors { get; set; }
    public decimal? StartingPrice { get; set; } = 120;  // Default starting price per month
    public Guid? OwnerManagerId { get; set; }
    public Manager? OwnerManager { get; set; }
    public bool Availability { get; set; } = true;
    public List<User> LikedByUsers { get; set; } = [];
    public ICollection<Rating> Ratings { get; set; } = [];
    // public ICollection<Review> Reviews { get; set; } = [];
    public double AverageRating { get; set; } = 0;
    public ICollection<Unit> Units { get; set; } = [];
    public ICollection<Image> Images { get; set; } = [];
    public void UpdateAverageRating(IEnumerable<Rating> ratings)
    {
        AverageRating = ratings.Any()
            ? ratings.Average(r => r.Score)
            : 0;
    }

};
