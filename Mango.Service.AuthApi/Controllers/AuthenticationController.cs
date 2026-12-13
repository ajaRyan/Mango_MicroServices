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

        /// <summary>
        ///Mengambil data From body dengan model nya RegistrationRequestDto
        ///Call method Register dari _authService untuk mendaftarkan user baru
        /// </summary>
        /// <param name="registrationRequestDto">Ambil data from body dengan model RegistrationRequestDto -> model input di API akan menggikuti Model Parameter Endpoint.</param>
        /// <returns>Success response (200 OK) if user, otherwise returns error response (400 Bad Request).</returns>
        /// registration is successful; otherwise, returns a 400 Bad Request with error details.</returns>
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody]RegistrationRequestDto registrationRequestDto)
        {
            //Call method register
            var errorMessages = await _authService.Register(registrationRequestDto);
            //Jika String ErrorMessages tidak null atau kosong, maka return BadRequest
            if (!string.IsNullOrEmpty(errorMessages))
            {
                _responsesDto.IsSuccess = false;
                _responsesDto.Message = errorMessages;
                return BadRequest(_responsesDto);
            }
            //Jika berhasil Return string Kosong yang berarti berhasil
            return Ok(_responsesDto);
        }           

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequestDto loginRequestDto)
        {
            var loginResponse = await _authService.Login(loginRequestDto);
            if(loginResponse.User == null)
            {
                _responsesDto.IsSuccess = false;
                _responsesDto.Message = "Username or password is incorrect.";
                return BadRequest(_responsesDto);
            }

            // Wrap the LoginResponseDto inside ResponsesDto so clients expecting ResponsesDto can deserialize correctly
            _responsesDto.IsSuccess = true;
            _responsesDto.Result = loginResponse;
            _responsesDto.Message = string.Empty;
            return Ok(_responsesDto);
        }

        [HttpPost("external-login")]
        public async Task<IActionResult> ExternalLogin([FromBody] ExternalLoginRequestDto externalLoginRequestDto)
        {
            var loginResponse = await _authService.ExternalLogin(externalLoginRequestDto);
            if (loginResponse.User == null)
            {
                _responsesDto.IsSuccess = false;
                _responsesDto.Message = "External login failed.";
                return BadRequest(_responsesDto);
            }

            _responsesDto.IsSuccess = true;
            _responsesDto.Result = loginResponse;
            _responsesDto.Message = string.Empty;
            return Ok(_responsesDto);
        }

        [HttpPost("assignRole")]
        public async Task<IActionResult> AssignRole([FromBody] RegistrationRequestDto model)
        {
            //Asign Role ke user dengan Email yang sesuai dengan method AssignRole di AuthService
            var roleName = string.IsNullOrWhiteSpace(model.Role) ? "CUSTOMER" : model.Role.Trim().ToUpperInvariant();
            var assignRoleResult = await _authService.AssignRole(model.Email, roleName);
            //Jika gagal
            if (!assignRoleResult)
            {
                _responsesDto.IsSuccess = false;
                _responsesDto.Message = "Role assignment failed.";
                return BadRequest(_responsesDto);
            }
            //Jika Berhasil
            return Ok(_responsesDto);
        }
    }
}
