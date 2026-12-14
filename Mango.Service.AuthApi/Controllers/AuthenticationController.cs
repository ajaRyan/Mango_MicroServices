using Mango.Service.AuthApi.Models.DTO;
using Mango.Service.AuthApi.Services.IServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Cryptography;
using System.Text;

namespace Mango.Service.AuthApi.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthenticationController : ControllerBase
    {
        private const string InternalApiKeyHeader = "X-Internal-Api-Key";
        private readonly IAuthService _authService;
        private readonly IConfiguration _configuration;
        private readonly ResponsesDto _responsesDto;

        public AuthenticationController(IAuthService authService, IConfiguration configuration)
        {
            _authService = authService;
            _configuration = configuration;
            _responsesDto = new();
        }

        private bool HasValidInternalApiKey()
        {
            var configuredKey = _configuration["InternalApi:Key"];
            if (string.IsNullOrWhiteSpace(configuredKey))
            {
                return false;
            }

            if (!Request.Headers.TryGetValue(InternalApiKeyHeader, out var providedValues))
            {
                return false;
            }

            var providedKey = providedValues.ToString();
            if (string.IsNullOrWhiteSpace(providedKey))
            {
                return false;
            }

            var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
            var providedBytes = Encoding.UTF8.GetBytes(providedKey);
            return expectedBytes.Length == providedBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
        }

        /// <summary>
        ///Mengambil data From body dengan model nya RegistrationRequestDto
        ///Call method Register dari _authService untuk mendaftarkan user baru
        /// </summary>
        /// <param name="registrationRequestDto">Ambil data from body dengan model RegistrationRequestDto -> model input di API akan menggikuti Model Parameter Endpoint.</param>
        /// <returns>Success response (200 OK) if user, otherwise returns error response (400 Bad Request).</returns>
        /// registration is successful; otherwise, returns a 400 Bad Request with error details.</returns>
        [HttpPost("register")]
        [EnableRateLimiting("auth-endpoints")]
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
        [EnableRateLimiting("auth-endpoints")]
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
            if (!HasValidInternalApiKey())
            {
                _responsesDto.IsSuccess = false;
                _responsesDto.Message = "Forbidden: external login requires a valid internal service key.";
                return StatusCode(StatusCodes.Status403Forbidden, _responsesDto);
            }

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
            // Protect role assignment on public URLs: require either an ADMIN JWT or the shared internal service key
            var isAdminCaller = User.Identity?.IsAuthenticated == true && User.IsInRole("ADMIN");
            if (!isAdminCaller && !HasValidInternalApiKey())
            {
                _responsesDto.IsSuccess = false;
                _responsesDto.Message = "Forbidden: role assignment requires ADMIN authorization or a valid internal service key.";
                return StatusCode(StatusCodes.Status403Forbidden, _responsesDto);
            }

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
