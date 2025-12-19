using Mango.Service.AuthApi.Models.DTO;

namespace Mango.Service.AuthApi.Services.IServices
{
    public interface IAuthService
    {
        Task<string> Register(RegistrationRequestDto registrationRequestDto);
        Task<LoginResponseDto> Login(LoginRequestDto loginRequestDto);
        Task<bool> AssignRole(string email, string role);
    }
}
