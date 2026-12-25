using System.ComponentModel.DataAnnotations;

namespace Bussiness_Layer.DTOs
{
    public sealed class UpdateUserRequestDto
    {
        public int? UID { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        public string? Password { get; set; }

        [StringLength(20)]
        public string PhoneNo { get; set; } = string.Empty;
    }
}
