using Mango.Service.AuthApi.Models.DTO;
using Mango.Service.AuthApi.RabbitMQSender;
using Mango.Service.AuthApi.Services.IServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualBasic;

namespace Mango.Service.AuthApi.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthenticationController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly ResponsesDto _responsesDto;
        private readonly IRabbitMQAuthMessageSender _messageBus;
        private readonly IConfiguration _Conf;

        public AuthenticationController(IAuthService authService, IRabbitMQAuthMessageSender rabbitMQAuthMessageSender, IConfiguration configuration)
        {
            _authService = authService;
            _responsesDto = new();
            _messageBus = rabbitMQAuthMessageSender;
            _Conf = configuration;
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
            await _messageBus.SendAuthMessage(registrationRequestDto.Email, _Conf.GetValue<string>("TopicAndQueueName:RegisterUser"));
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

        [HttpPost("assignRole")]
        public async Task<IActionResult> AssignRole([FromBody] RegistrationRequestDto model)
        {
            //Asign Role ke user dengan Email yang sesuai dengan method AssignRole di AuthService
            var assignRoleResult = await _authService.AssignRole(model.Email, model.Role.ToUpper());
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
