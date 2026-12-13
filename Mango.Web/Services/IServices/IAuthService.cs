using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IAuthService
    {
        Task<ResponsesDto?> RegisterAsync(RegistrationRequestDto registrationRequestDto);
        Task<ResponsesDto?> AssignRoleAsync(RegistrationRequestDto registrationRequestDto);
        Task<ResponsesDto?> LoginAsync(LoginRequestDto loginRequestDto);
        Task<ResponsesDto?> ExternalLoginAsync(ExternalLoginRequestDto externalLoginRequestDto);
        
    }
}
