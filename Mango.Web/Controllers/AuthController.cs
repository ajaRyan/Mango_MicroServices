using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Newtonsoft.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Mango.Web.Controllers
{
    public class AuthController : Controller
    {
        private readonly IAuthService _authService;
        private readonly ITokenProvider _tokenProvider;
        public AuthController(IAuthService authService, ITokenProvider tokenProvider)
        {
            _authService = authService;
            _tokenProvider = tokenProvider;
        }

        [HttpGet]
        public IActionResult Login()
        {
            LoginRequestDto loginRequest = new LoginRequestDto();
            return View(loginRequest);

        }

        [HttpPost]
        public async Task<IActionResult> Login(LoginRequestDto obj)
        {
            if (ModelState.IsValid)
            {
                ResponsesDto? responses = await _authService.LoginAsync(obj);
                if (responses is { IsSuccess: true, Result: not null })
                {
                    LoginResponseDto? LoginResponse = JsonConvert.DeserializeObject<LoginResponseDto>(Convert.ToString(responses.Result)!);
                    if (LoginResponse != null)
                    {
                        await SetSignInUser(LoginResponse);
                        _tokenProvider.SetToken(LoginResponse.Token);
                        TempData["Success"] = "Login Successful";
                        return RedirectToAction("Index", "Home");
                    }
                }

                TempData["Error"] = responses?.Message ?? "Login failed.";
                ModelState.AddModelError("CustomError", responses?.Message ?? "Login failed.");
                return View(obj);
            }
            else
            {
                TempData["Error"] = "Please enter valid login credentials.";
                return View(obj);
            }

        }
        [HttpGet]
        public IActionResult Register()
        {
            //Membuat List baru untuk menampung Role
            List<SelectListItem> ListRole = new()
            {
                //Isi text dan value pair dari list
                new() { Text = SD.RoleAdmin, Value = SD.RoleAdmin },
                new() { Text = SD.RoleCustomer, Value = SD.RoleCustomer }
            };
            //Simpan ListRole ke ViewBag dan akses di View Register dengan viewbag.ListRole
            ViewBag.ListRole = ListRole;
            return View();
        }
        [HttpPost]
        public async Task<IActionResult> Register(RegistrationRequestDto obj)
        {

            //Register User
            ResponsesDto register = await _authService.RegisterAsync(obj);
            //Jika Berhasil
            if (register != null && register.IsSuccess)
            {
                //Check Jika Input Role Di isi/Tidak
                //Jika tidak
                if (obj.Role == null)
                {
                    //Otomatis jadi Customer
                    obj.Role = SD.RoleCustomer;
                }
                //Register User baru dengan Role nya
                ResponsesDto? AssignRole = await _authService.AssignRoleAsync(obj);
                //Jika Success
                if (AssignRole != null && AssignRole.IsSuccess)
                {
                    TempData["Success"] = "Registration Successful";
                    return RedirectToAction(nameof(Login));
                }

            }
            else
            {
                TempData["Error"] = register.Message;
                //Membuat List baru untuk menampung Role
                List<SelectListItem> ListRole = new()
                {  //Isi text dan value pair dari list
                    new() { Text = SD.RoleAdmin, Value = SD.RoleAdmin },
                    new() { Text = SD.RoleCustomer, Value = SD.RoleCustomer }
                };
                //Simpan ListRole ke ViewBag dan akses di View Register dengan viewbag.ListRole
                ViewBag.ListRole = ListRole;
                
            }
            return View(obj);
        }

        public IActionResult Logout()
        {
            //Method SignOutAsync untuk SingOut User
            HttpContext.SignOutAsync();
            //Clear Token di TokenProvider 
            _tokenProvider.ClearToken();
            return RedirectToAction("index", "home");
        }

        /// <summary>
        /// Method untuk membuat Idenitity Coockie agar browser dapat membaca bahwa User Sudah Login -> ber Authorize
        /// </summary>
        /// <param name="loginResponse"></param>
        /// <returns></returns>
        private async Task SetSignInUser(LoginResponseDto loginResponse)
        {
            //Class untuk membaca JWT Token
            var handler = new JwtSecurityTokenHandler();
            //Baca Token pada params kemudian store ke Var JwtToken
            var jwtToken = handler.ReadJwtToken(loginResponse.Token);

            //Buat Identity Untuk browser simpan di Coockie
            var identity = new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme);

            //Tambahakan Beberapa data penting yang sudah di baca Handler ke dalam Identity
            //Data Email
            identity.AddClaim(new Claim(JwtRegisteredClaimNames.Email, jwtToken.Claims.FirstOrDefault(u => u.Type == JwtRegisteredClaimNames.Email).Value));
            //Data ID
            identity.AddClaim(new Claim(JwtRegisteredClaimNames.Sub, jwtToken.Claims.FirstOrDefault(u => u.Type == JwtRegisteredClaimNames.Sub).Value));
            //Data Name
            identity.AddClaim(new Claim(JwtRegisteredClaimNames.Name, jwtToken.Claims.FirstOrDefault(u => u.Type == JwtRegisteredClaimNames.Name).Value));


            //Note: Perbedaan paling penting JwtRegisteredClaimNames dan ClaimTypes adalah data utama
            //yang bisa di baca oleh ASP.NET dari ClaimTypes untuk keperluan seperti Authorize dan User.Identity -> menampilkan nama user yang login

            //Claim Spesial, Claim data yang di diambil dari MVC bukan dari JWT, dan digunakan oleh MVC untuk menggenali user
            //Data Email
            identity.AddClaim(new Claim(ClaimTypes.Name, jwtToken.Claims.FirstOrDefault(u => u.Type == JwtRegisteredClaimNames.Email).Value));
            //Data Role
            identity.AddClaim(new Claim(ClaimTypes.Role, jwtToken.Claims.FirstOrDefault(u => u.Type == "role").Value));

            //Data yang sudah di Store di identitiy di ubah jadi Claims Principal -> User JADI
            var principal = new ClaimsPrincipal(identity);

            //Sign in user ke Coockie denga CookieAuthenticationDefaults dan data nya
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
        }
    }
}
