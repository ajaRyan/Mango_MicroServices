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

        public async Task<LoginResponseDto> Login(LoginRequestDto loginRequestDto)
        {
            //Check Jika ada User dengan Username dan email yang sama
            var IsValidUser = _dbContext.Users.FirstOrDefault(u => u.UserName.ToLower() == loginRequestDto.Username.ToLower());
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

        public Task<bool> AssignRole(string email, string role)
        {            
            //Check Jika Usernya ada
            var user = _dbContext.Users.FirstOrDefault(u => u.Email == email);
            if (user != null)
            {
                //Check jika Role nya ada
                var CheckRole = _roleManager.RoleExistsAsync(role).GetAwaiter().GetResult();
                //Jika Role tidak ada
                if (!CheckRole)
                {
                    //Buat Role baru
                    _roleManager.CreateAsync(new IdentityRole(role)).GetAwaiter().GetResult();
                }

                //Assign Role ke User
                _userManager.AddToRoleAsync(user, role).GetAwaiter().GetResult();
                //Return True
                return Task.FromResult(true);
            }
            //Return False
            return Task.FromResult(false);
        }
    }
}
