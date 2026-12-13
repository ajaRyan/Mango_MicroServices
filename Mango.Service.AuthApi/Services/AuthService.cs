using Mango.Service.AuthApi.Models;
using Mango.Service.AuthApi.Models.DTO;
using Mango.Service.AuthApi.Services.IServices;
using Mango.Service.CouponAPI.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Mango.Service.AuthApi.Services
{
    public class AuthService : IAuthService
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IJwtTokenGenerator _jwtTokenGenerator;
        public AuthService(ApplicationDbContext dbContext, UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager, IJwtTokenGenerator jwtTokenGenerator)
        {
            _dbContext = dbContext;
            _userManager = userManager;
            _roleManager = roleManager;
            _jwtTokenGenerator = jwtTokenGenerator;
        }

        /// <summary>
        /// Mendaftarkan User baru dengan parameter RegistrationRequestDto
        /// </summary>
        /// <param name="registrationRequestDto">menerima Object RegistrationRequestDto 
        /// Gak bisa null.</param>
        /// <returns>
        /// <Success>
        /// Mengembalikan Object UserDto yang berisikan Data properti User yang telah terdaftar.
        /// </Success>
        /// <fail>
        /// Mengembalikan Object UserDto kosong jika pendaftaran gagal.
        /// </fail>
        /// </returns>
        public async Task<string> Register(RegistrationRequestDto registrationRequestDto)
        {
            //Object ApplicationUser
            ApplicationUser user = new()
            {
                //Input dari parameter registrationRequestDto
                UserName = registrationRequestDto.Email,
                Email = registrationRequestDto.Email,
                NormalizedEmail = registrationRequestDto.Email.ToUpper(),
                Name = registrationRequestDto.Name,
                PhoneNumber = registrationRequestDto.PhoneNumber
            };

            //Setelah buat Object ApplicationUser Try
            try
            {
                //Daftarkan ApplicationUser object ke database beserta password baru
                var result = await _userManager.CreateAsync(user, registrationRequestDto.Password);
                //Jika Pendaftaran Berhasil
                if (result.Succeeded)
                {
                    return "";
                }
                else
                {
                    return result.Errors.FirstOrDefault()?.Description ?? "Registration failed.";
                }
            }
            //Jika ada error
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<LoginResponseDto> Login(LoginRequestDto loginRequestDto)
        {
            //Check Jika ada User dengan Username atau email yang cocok
            var usernameInput = loginRequestDto.Username.ToLower();
            var IsValidUser = _dbContext.Users.FirstOrDefault(u => u.UserName.ToLower() == usernameInput || (u.Email != null && u.Email.ToLower() == usernameInput));
            //Jika Tidak ada maka buat Response Login baru dengan user Null dan Tanpa Token
            if(IsValidUser == null)
            {
                LoginResponseDto NotFoundEmail = new()
                {
                    User = null,
                    Token = ""
                };
                return NotFoundEmail;
            }

            //Valid Email

            //Check Secara Asingkron apakah ada Pass Pada params loginRequestDto sama dengan IsValidUser
            bool checkPass = await _userManager.CheckPasswordAsync(IsValidUser, loginRequestDto.Password);
            //Jika Tidak
            if (checkPass == false)
            {
                //Jika Tidak ada maka buat Response Login baru dengan user Null dan Tanpa Token
                LoginResponseDto InValidResponse = new()
                {
                    User = null,
                    Token = ""
                };
                return InValidResponse;

            }
            //dapatkan list Role yang dimiliki Oleh User kemudian simpan ke variable roles
            var roles = await _userManager.GetRolesAsync(IsValidUser);
            var jwtToken = _jwtTokenGenerator.GenerateToken(IsValidUser, roles);

            //Jika Username Found dan Pass nya sama
            LoginResponseDto ValidresponseDto = new()
            {
                //Isi data Prop User sesuai dengan data pada IsValidUser
                User = new UserDto()
                {
                    Id = IsValidUser.Id,
                    Name = IsValidUser.Name,
                    Email = IsValidUser.Email,
                    PhoneNumber = IsValidUser.PhoneNumber
                },
                Token = jwtToken
            };
            //Return User dengan Data yang Berisi
            return ValidresponseDto;


        }

        public async Task<bool> AssignRole(string email, string role)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(role))
            {
                return false;
            }

            // Check jika user ada (case-insensitive)
            var user = await _dbContext.Users.FirstOrDefaultAsync(
                u => u.Email != null && u.Email.ToLower() == email.ToLower());
            if (user != null)
            {
                var checkRole = await _roleManager.RoleExistsAsync(role);
                if (!checkRole)
                {
                    await _roleManager.CreateAsync(new IdentityRole(role));
                }

                await _userManager.AddToRoleAsync(user, role);
                return true;
            }
            return false;
        }
    }
}
