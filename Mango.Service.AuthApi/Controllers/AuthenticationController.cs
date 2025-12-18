using Mango.Service.AuthApi.Models.DTO;
using Mango.Service.AuthApi.Services.IServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Mango.Service.AuthApi.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthenticationController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly ResponsesDto _responsesDto;

        public AuthenticationController(IAuthService authService)
        {
            _authService = authService;
            _responsesDto = new();
        }
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody]RegistrationRequestDto registrationRequestDto)
        {
            var errorMessages = await _authService.Register(registrationRequestDto);
            if (string.IsNullOrEmpty(errorMessages))
            {
                _responsesDto.IsSuccess = true;
                _responsesDto.Message = "Registration successful.";
                return Ok(_responsesDto);
            }

            _responsesDto.IsSuccess = false;
            _responsesDto.Message = errorMessages;
            return BadRequest(_responsesDto);
        }           

        [HttpPost("login")]
        public async Task<IActionResult> Login()
        {
            return Ok();
        }
    }
}
