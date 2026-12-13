namespace Mango.Service.AuthApi.Models.DTO
{
    public class ExternalLoginRequestDto
    {
        public string Provider { get; set; } = string.Empty;
        public string ProviderKey { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Name { get; set; }
    }
}

