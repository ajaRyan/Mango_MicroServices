using Mango.Service.AuthApi.Models;
using Mango.Service.AuthApi.Models.DTO;
using Mango.Service.AuthApi.Services.IServices;
using Mango.Service.CouponAPI.Data;
using Microsoft.AspNetCore.Identity;

namespace Mango.Service.AuthApi.Services
{
    public class AuthService : IAuthService
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        public AuthService(ApplicationDbContext dbContext, UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager)
        {
            _dbContext = dbContext;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        /// <summary>
        /// Mendaftarkan User baru dengan parameter RegistrationRequestDto
        /// </summary>
        /// <param name="registrationRequestDto">menerima Object RegistrationRequestDto yang berisikan Data properti registrasi 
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
            //Object ApplicationUser baru
            ApplicationUser user = new()
            {
                UserName = registrationRequestDto.Email,
                Email = registrationRequestDto.Email,
                NormalizedEmail = registrationRequestDto.Email.ToUpper(),
                Name = registrationRequestDto.Name,
                PhoneNumber = registrationRequestDto.PhoneNumber
            };

            //Coba
            try
            {
                //Daftarkan ApplicationUser object ke database beserta password baru
                var result = await _userManager.CreateAsync(user, registrationRequestDto.Password);
                //Jika Pendaftaran Berhasil
                if (result.Succeeded)
                {
                    //Cari kembali user nya di database
                    var userToReturn = _dbContext.Users.First(u => u.Email == registrationRequestDto.Email);
                    //Berdasarkan data user nya created UserDto baru
                    UserDto userDto = new()
                    {
                        Id = userToReturn.Id,
                        Email = userToReturn.Email,
                        Name = userToReturn.Name,
                        PhoneNumber = userToReturn.PhoneNumber
                    };
                    //return Empty string menandakan pendaftaran berhasil
                    return "";
                }
                else
                {
                    return result.Errors.FirstOrDefault().Description;
                }
            }
            //Jika ada error
            catch (Exception)
            {
                throw;
            }
            return "Error Encounter";

        }

        public Task<LoginResponseDto> Login(LoginRequestDto loginRequestDto)
        {
            throw new NotImplementedException();
        }
    }
}
