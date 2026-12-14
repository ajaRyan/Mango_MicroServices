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
                    if (!await _roleManager.RoleExistsAsync("CUSTOMER"))
                    {
                        await _roleManager.CreateAsync(new IdentityRole("CUSTOMER"));
                    }
                    await _userManager.AddToRoleAsync(user, "CUSTOMER");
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
            // Query indexed NormalizedUserName / NormalizedEmail columns asynchronously without change tracking
            var normalizedInput = (loginRequestDto.Username ?? string.Empty).Trim().ToUpperInvariant();
            var IsValidUser = await _dbContext.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u =>
                    u.NormalizedUserName == normalizedInput ||
                    u.NormalizedEmail == normalizedInput);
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

            // Lookup by indexed NormalizedEmail
            var normalizedEmail = email.Trim().ToUpperInvariant();
            var user = await _dbContext.Users.FirstOrDefaultAsync(
                u => u.NormalizedEmail == normalizedEmail);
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

        public async Task<LoginResponseDto> ExternalLogin(ExternalLoginRequestDto externalLoginRequestDto)
        {
            if (string.IsNullOrWhiteSpace(externalLoginRequestDto.Provider) ||
                string.IsNullOrWhiteSpace(externalLoginRequestDto.ProviderKey) ||
                string.IsNullOrWhiteSpace(externalLoginRequestDto.Email))
            {
                return new LoginResponseDto { User = null, Token = string.Empty };
            }

            var provider = externalLoginRequestDto.Provider.Trim();
            var providerKey = externalLoginRequestDto.ProviderKey.Trim();
            var email = externalLoginRequestDto.Email.Trim();

            var user = await _userManager.FindByLoginAsync(provider, providerKey);
            if (user == null)
            {
                user = await _userManager.FindByEmailAsync(email);
                if (user == null)
                {
                    user = new ApplicationUser
                    {
                        UserName = email,
                        Email = email,
                        NormalizedEmail = email.ToUpperInvariant(),
                        NormalizedUserName = email.ToUpperInvariant(),
                        Name = string.IsNullOrWhiteSpace(externalLoginRequestDto.Name) ? email : externalLoginRequestDto.Name.Trim(),
                        PhoneNumber = string.Empty,
                        EmailConfirmed = true
                    };

                    var createResult = await _userManager.CreateAsync(user);
                    if (!createResult.Succeeded)
                    {
                        return new LoginResponseDto { User = null, Token = string.Empty };
                    }

                    if (!await _roleManager.RoleExistsAsync("CUSTOMER"))
                    {
                        await _roleManager.CreateAsync(new IdentityRole("CUSTOMER"));
                    }

                    await _userManager.AddToRoleAsync(user, "CUSTOMER");
                }

                var existingLogins = await _userManager.GetLoginsAsync(user);
                if (!existingLogins.Any(l => l.LoginProvider == provider && l.ProviderKey == providerKey))
                {
                    await _userManager.AddLoginAsync(user, new UserLoginInfo(provider, providerKey, provider));
                }
            }

            var roles = await _userManager.GetRolesAsync(user);
            if (roles.Count == 0)
            {
                if (!await _roleManager.RoleExistsAsync("CUSTOMER"))
                {
                    await _roleManager.CreateAsync(new IdentityRole("CUSTOMER"));
                }
                await _userManager.AddToRoleAsync(user, "CUSTOMER");
                roles = await _userManager.GetRolesAsync(user);
            }

            var jwtToken = _jwtTokenGenerator.GenerateToken(user, roles);

            return new LoginResponseDto
            {
                User = new UserDto
                {
                    Id = user.Id,
                    Name = user.Name,
                    Email = user.Email,
                    PhoneNumber = user.PhoneNumber
                },
                Token = jwtToken
            };
        }
    }
}
