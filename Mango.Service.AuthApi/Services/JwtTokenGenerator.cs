using Mango.Service.AuthApi.Models;
using Mango.Service.AuthApi.Services.IServices;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Mango.Service.AuthApi.Services
{
    public class JwtTokenGenerator : IJwtTokenGenerator
    {
        private readonly JwtOption _jtwOption;
        public JwtTokenGenerator(
           IOptions<JwtOption> jtwOption)
        {
            _jtwOption = jtwOption.Value;
        }
        public string GenerateToken(ApplicationUser applicationUser, IEnumerable<string> roles)
        {
            if (string.IsNullOrWhiteSpace(_jtwOption.Secret))
            {
                throw new InvalidOperationException(
                    "Configuration value 'ApiSetting:JwtOptions:Secret' must be configured via user-secrets or environment variables.");
            }

            // Membuat JWT Token handler dan simpan di variabel tokenHandler
            var tokenHandler = new JwtSecurityTokenHandler();
            //Membuat key dengan mengkonversi secret menjadi byte array agar bisa dibaca oleh algoritma signing
            var key = Encoding.ASCII.GetBytes(_jtwOption.Secret);

            // Membuat claim list untuk menyimpan informasi user dan di simpan di JWT token
            var claimList = new List<Claim>
            {
                //Simpan Data ID
                new Claim(JwtRegisteredClaimNames.Sub, applicationUser.Id),
                //Simpan Data Username
                new Claim(JwtRegisteredClaimNames.Name, applicationUser.UserName ?? string.Empty),
                //Simpan Data Email
                new Claim(JwtRegisteredClaimNames.Email, applicationUser.Email ?? string.Empty),
               
            };
            // Menambahkan role ke dalam claim list
            // Menggunakan ClaimTypes.Role untuk menandai bahwa ini adalah -> Standar ASP.NET
            //Ibarat Foreach Statement dimana setiap role yang ada di Roles akan di masukkan ke dalam Claim List -> dengan Pair nya claim Type Role dan Value Role {role : "Value"}
            //Note : roles disini bisa lebih dari satu makanya di gunakan AddRange
            claimList.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

            // Membuat token descriptor untuk mengatur informasi token
            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Issuer = _jtwOption.Issuer,
                Audience = _jtwOption.Audience,
                Subject = new ClaimsIdentity(claimList),
                Expires = DateTime.UtcNow.AddDays(7),
                // Mengatur algoritma signing dan keyz`
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
            };
            // Membuat token menggunakan token handler dan token descriptor yang telah dibuat
            var token = tokenHandler.CreateToken(tokenDescriptor);
            // Mengembalikan token dalam bentuk string
            return tokenHandler.WriteToken(token);
        }
    }
}
