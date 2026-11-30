using System.ComponentModel.DataAnnotations;

namespace NasimXray.Api.Models;

public class ReferringPhysician
{
    public const int MaxAddressLength = 300;

    public int Id { get; set; }

    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? ClinicName { get; set; }

    [MaxLength(30)]
    public string? PhoneNumber { get; set; }

    // Where the physician can be found (printed on the physician information sheet for patients).
    [MaxLength(MaxAddressLength)]
    public string? Address { get; set; }

    public bool IsActive { get; set; } = true;
}
