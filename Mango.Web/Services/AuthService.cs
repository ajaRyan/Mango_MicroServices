using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using static Mango.Web.Utility.SD;

namespace Mango.Web.Services
{
    public class AuthService : IAuthService
    {
        private readonly IBaseService _baseService;
        public AuthService(IBaseService baseService)
        {
            _baseService = baseService;
        }
        public async Task<ResponsesDto?> AssignRoleAsync(RegistrationRequestDto registrationRequestDto)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Data = registrationRequestDto,
                Url = SD.AuthApiBase + "/api/auth/assignRole"
            });
        }

        public async Task<ResponsesDto?> LoginAsync(LoginRequestDto loginRequestDto)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Data = loginRequestDto,
                Url = SD.AuthApiBase + "/api/auth/login"
            },withBearer : false);
        }

        public async Task<ResponsesDto?> ExternalLoginAsync(ExternalLoginRequestDto externalLoginRequestDto)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Data = externalLoginRequestDto,
                Url = SD.AuthApiBase + "/api/auth/external-login"
            }, withBearer: false);
        }

        public async Task<ResponsesDto?> RegisterAsync(RegistrationRequestDto registrationRequestDto)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Data = registrationRequestDto,
                Url = SD.AuthApiBase + "/api/auth/register"
            },withBearer : false);
        }
    }
}
