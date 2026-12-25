namespace Bussiness_Layer.DTOs
{
    public sealed class UserResponseDto
    {
        public int UID { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PhoneNo { get; set; } = string.Empty;
        public int IsActive { get; set; }
        public string Role { get; set; } = "Member";
    }
}
