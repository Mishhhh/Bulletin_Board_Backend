using System.ComponentModel.DataAnnotations;

namespace Bussiness_Layer.DTOs
{
    public sealed class RegisterUserRequestDto
    {
        [Required]
        public string Name { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;

        [StringLength(20)]
        public string PhoneNo { get; set; } = string.Empty;
    }
}
