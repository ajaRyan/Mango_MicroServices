using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace Mango.Service.ShoppingCartApi.Extention
{
    public static class WebApplicationBuilderExtention
    {
        public static void AddAuthentication(this WebApplicationBuilder builder)
        {
            var settingSection = builder.Configuration.GetSection("ApiSetting");
            //Add JWT Authentication
            //Simpan data JWT ke dalam variable yang akan digunakan untuk Authentication
            var secret = settingSection.GetValue<string>("Secret");
            var issuer = settingSection.GetValue<string>("Issuer");
            var audience = settingSection.GetValue<string>("Audience");

            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException(
                    "Configuration value 'ApiSetting:Secret' must be configured via user-secrets or environment variables.");
            }

            //Ubah secret menjadi byte array agar bisa dibaca oleh SymmetricSecurityKey
            //Tipe Encoding bisa diganti sesuai kebutuhan, tapi harus sama dengan Tipe Encoding saat generate token
            var key = Encoding.ASCII.GetBytes(secret);

            //Tambahkan Authentication dan Authorization
            builder.Services.AddAuthentication(x =>
            {
                //Set Default Authentication Scheme menjadi JwtBearer
                x.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                x.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;

                //Tambahkan JwtBearer
            }).AddJwtBearer(options =>
            {
                options.SaveToken = true;
                //Set Parameter Validasi Token -> apa saja yang di cek dan apa dari mana perbandingan tokennya
                options.TokenValidationParameters = new TokenValidationParameters()
                {
                    //Cek Validasi Signing Key
                    ValidateIssuerSigningKey = true,
                    //Bandingkan Signing Key dengan key yang sudah di generate
                    IssuerSigningKey = new SymmetricSecurityKey(key),
                    //Cek Issuer
                    ValidateIssuer = true,
                    //Bandingkan Issuer dengan issuer yang sudah di set
                    ValidIssuer = issuer,
                    //Cek Audience
                    ValidateAudience = true,
                    //Bandingkan Audience dengan audience yang sudah di set
                    ValidAudience = audience
                };
            });
            //Tambahkan Authorization
            builder.Services.AddAuthorization();
        }
    }
}
