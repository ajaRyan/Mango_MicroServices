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
        public string GenerateToken(ApplicationUser applicationUser)
        {
            // Membuat JWT Token handler dan simpan di variabel tokenHandler
            var tokenHandler = new JwtSecurityTokenHandler();
            //Membuat key dengan mengkonversi secret menjadi byte array
            var key = Encoding.ASCII.GetBytes(_jtwOption.Secret);

            // Membuat claim list untuk menyimpan informasi user
            var claimList = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, applicationUser.Id),
                new Claim(JwtRegisteredClaimNames.Name, applicationUser.UserName),
                new Claim(JwtRegisteredClaimNames.Email, applicationUser.Email),
               
            };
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
